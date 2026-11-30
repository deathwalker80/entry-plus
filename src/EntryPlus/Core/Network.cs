using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace EntryPlus.Core
{
    public sealed class DiscoveryResult
    {
        public string Gateway { get; set; } = "";
        public string Vin { get; set; } = "";
        public string LocalAddress { get; set; } = "";
        public string RawIdent { get; set; } = "";
    }

    /// <summary>Diagnostic network: link-local adapters, HSFZ vehicle announcement (UDP 6811), TCP port probe.</summary>
    public static class DiagNet
    {
        public const int AnnouncePort = 6811;

        /// <summary>EntryNav2 head unit address on the ENET cable (Jiraiya43's reference car and all reports so far).</summary>
        public const string DefaultHost = "169.254.1.0";

        private static bool _adapterErrorLogged;

        public static List<IPAddress> LinkLocalAddresses()
        {
            var list = new List<IPAddress>();
            NetworkInterface[] all;
            try
            {
                all = NetworkInterface.GetAllNetworkInterfaces();
            }
            catch (NetworkInformationException ex)
            {
                if (!_adapterErrorLogged)
                {
                    _adapterErrorLogged = true;
                    Log.Write("Elenco delle schede di rete non leggibile: " + ex.Message);
                }
                return list;
            }
            foreach (NetworkInterface ni in all)
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }
                    byte[] b = ua.Address.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254)
                    {
                        list.Add(ua.Address);
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// HSFZ identification: 6 bytes (length 0, control word 0x0011) broadcast to 169.254.255.255:6811 from every
        /// link-local address. The answer comes from the car's gateway and holds "...BMWVIN" + 17 characters of VIN.
        /// </summary>
        public static DiscoveryResult? Discover(int timeoutMs)
        {
            byte[] request = { 0x00, 0x00, 0x00, 0x00, 0x00, 0x11 };
            foreach (IPAddress local in LinkLocalAddresses())
            {
                try
                {
                    using var udp = new UdpClient(new IPEndPoint(local, 0));
                    udp.EnableBroadcast = true;
                    udp.Client.ReceiveTimeout = timeoutMs;
                    udp.Send(request, request.Length, new IPEndPoint(IPAddress.Parse("169.254.255.255"), AnnouncePort));
                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] answer = udp.Receive(ref remote);
                    var r = ParseIdent(answer);
                    r.Gateway = remote.Address.ToString();
                    r.LocalAddress = local.ToString();
                    return r;
                }
                catch (SocketException)
                {
                    // no answer on this adapter
                }
            }
            return null;
        }

        public static DiscoveryResult ParseIdent(byte[] answer)
        {
            var r = new DiscoveryResult();
            if (answer.Length > 6)
            {
                string ident = Encoding.Latin1.GetString(answer, 6, answer.Length - 6);
                r.RawIdent = ident;
                int i = ident.IndexOf("BMWVIN", StringComparison.Ordinal);
                if (i >= 0 && ident.Length >= i + 6 + 17)
                {
                    r.Vin = ident.Substring(i + 6, 17);
                }
            }
            return r;
        }

        public static bool PortOpen(string host, int port, int timeoutMs)
        {
            try
            {
                using var c = new TcpClient();
                Task t = c.ConnectAsync(host, port);
                return t.Wait(timeoutMs) && c.Connected;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// First address with SSH port 22 open: the one of page 1, then 169.254.1.0. The HSFZ gateway is not tried:
        /// on EntryNav2 cars it is the central gateway, not the head unit.
        /// </summary>
        public static string? FindSsh(string configured, int timeoutMs)
        {
            var hosts = new List<string>();
            if (!string.IsNullOrWhiteSpace(configured))
            {
                hosts.Add(configured.Trim());
            }
            hosts.Add(DefaultHost);
            foreach (string h in hosts.Distinct())
            {
                if (PortOpen(h, 22, timeoutMs))
                {
                    return h;
                }
            }
            return null;
        }
    }
}
