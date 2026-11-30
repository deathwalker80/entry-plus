using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;

namespace EntryPlus.Core
{
    /// <summary>
    /// BMW HSFZ diagnostics over TCP 6801 (frame: u32 length of [source][target][UDS], u16 control word, payload),
    /// used only by the bench page. Only the UDS requests listed in <see cref="Allowed"/> can be sent: no security
    /// access, no writing, no flashing, no 31 01 FD EE 38 (it clears the V850 data).
    /// </summary>
    public sealed class Hsfz : IDisposable
    {
        public const int Port = 6801;
        public const byte Tester = 0xF4;
        public const double P2Seconds = 2.0;
        public const double P2StarSeconds = 6.5;
        public const double HardSeconds = 30.0;

        private static readonly Dictionary<string, string> Nrc = new Dictionary<string, string>
        {
            ["10"] = "generalReject",
            ["11"] = "serviceNotSupported",
            ["12"] = "subFunctionNotSupported",
            ["13"] = "incorrectMessageLengthOrInvalidFormat",
            ["21"] = "busyRepeatRequest",
            ["22"] = "conditionsNotCorrect",
            ["24"] = "requestSequenceError",
            ["31"] = "requestOutOfRange",
            ["33"] = "securityAccessDenied",
            ["35"] = "invalidKey",
            ["72"] = "generalProgrammingFailure",
            ["78"] = "responsePending",
            ["7E"] = "subFunctionNotSupportedInActiveSession",
            ["7F"] = "serviceNotSupportedInActiveSession",
        };

        /// <summary>
        /// The only requests this class sends, by their hex spelling. Seen on an EntryNav2 (bench capture of
        /// 19/11/2026, tester F4, unit 63 through the gateway): 31 01 A0 FC closes SSH without security access and the
        /// unit restarts; 31 03 A0 FD gives the SSH state (01 after opening). Opening is 31 01 A0 B0 after security
        /// access 27 15/16 (RSA signature): not here, Entry Plus has no key.
        /// </summary>
        public static readonly Dictionary<string, string> Allowed = new Dictionary<string, string>
        {
            ["22 F1 90"] = "ReadDataByIdentifier: VIN",
            ["22 F1 86"] = "ReadDataByIdentifier: active diagnostic session",
            ["22 F1 8C"] = "ReadDataByIdentifier: ECU serial number",
            ["22 F1 01"] = "ReadDataByIdentifier: SVK (software versions)",
            ["31 03 A0 FD"] = "RoutineControl results: SSH state (status only)",
            ["31 01 A0 FC"] = "RoutineControl start: close SSH (the unit restarts)",
            ["11 01"] = "ECUReset: hard reset (reboot of the head unit)",
        };

        private readonly TcpClient _tcp;
        private readonly NetworkStream _s;

        public string Host { get; }
        public byte Target { get; }

        private Hsfz(string host, byte target, TcpClient tcp)
        {
            Host = host;
            Target = target;
            _tcp = tcp;
            _s = tcp.GetStream();
        }

        public static Hsfz Open(string host, byte target)
        {
            var tcp = new TcpClient { NoDelay = true };
            try
            {
                if (!tcp.ConnectAsync(host, Port).Wait(TimeSpan.FromSeconds(5)) || !tcp.Connected)
                {
                    throw new StepException(L.T("HSFZ: nessuna risposta su ", "HSFZ: no answer on ") + host + ":" + Port);
                }
            }
            catch (AggregateException ex)
            {
                tcp.Dispose();
                throw new StepException(L.T("HSFZ: collegamento a ", "HSFZ: connection to ") + host + ":" + Port + L.T(" non riuscito: ", " failed: ") + ex.InnerException?.Message);
            }
            Log.Write("HSFZ: collegato a " + host + ":" + Port + ", tester 0x" + Tester.ToString("X2") + " -> unita' 0x" + target.ToString("X2"));
            return new Hsfz(host, target, tcp);
        }

        public void Dispose()
        {
            try
            {
                _s.Dispose();
            }
            catch (Exception)
            {
                // closed
            }
            _tcp.Dispose();
        }

        public static string Hex(byte[] b)
        {
            return string.Join(" ", b.Select(x => x.ToString("X2")));
        }

        public static byte[] Parse(string hex)
        {
            return hex.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(h => Convert.ToByte(h, 16)).ToArray();
        }

        public static string Describe(byte[] resp)
        {
            if (resp.Length >= 3 && resp[0] == 0x7F)
            {
                string code = resp[2].ToString("X2");
                return L.T("NEGATIVA", "NEGATIVE") + " 7F " + resp[1].ToString("X2") + " " + code + " (" + (Nrc.TryGetValue(code, out string? n) ? n : "?") + ")";
            }
            return L.T("POSITIVA", "POSITIVE") + " " + Hex(resp);
        }

        public static bool IsNegative(byte[] resp, out byte code)
        {
            code = resp.Length >= 3 && resp[0] == 0x7F ? resp[2] : (byte)0;
            return resp.Length >= 1 && resp[0] == 0x7F;
        }

        /// <summary>Sends one allowed request and waits for the head unit's answer (acks and responsePending skipped).</summary>
        public byte[] Request(string hex)
        {
            if (!Allowed.ContainsKey(hex))
            {
                throw new StepException("Richiesta non ammessa dal tool: " + hex);
            }
            byte[] uds = Parse(hex);
            var payload = new byte[2 + uds.Length];
            payload[0] = Tester;
            payload[1] = Target;
            Array.Copy(uds, 0, payload, 2, uds.Length);
            var frame = new byte[6 + payload.Length];
            WriteU32(frame, 0, (uint)payload.Length);
            frame[4] = 0x00;
            frame[5] = 0x01;
            Array.Copy(payload, 0, frame, 6, payload.Length);
            Log.Write("UDS -> 0x" + Target.ToString("X2") + ": " + hex + "   [" + Allowed[hex] + "]");
            _s.Write(frame, 0, frame.Length);
            _s.Flush();
            var clock = Stopwatch.StartNew();
            double window = P2Seconds;
            while (true)
            {
                double left = Math.Min(window, HardSeconds) - clock.Elapsed.TotalSeconds;
                if (left <= 0)
                {
                    throw new StepException(L.T("Nessuna risposta dalla testata entro il tempo UDS (", "No answer from the head unit within the UDS time (") + hex + ")");
                }
                (ushort ctrl, byte src, byte tgt, byte[] data) = ReadFrame(left);
                if (ctrl == 0x0002)
                {
                    continue;
                }
                if (ctrl != 0x0001)
                {
                    Log.Write("HSFZ: controllo 0x" + ctrl.ToString("X4") + " ignorato");
                    continue;
                }
                if (src != Target || data.Length == 0)
                {
                    continue;
                }
                if (data.Length >= 3 && data[0] == 0x7F && data[2] == 0x78)
                {
                    Log.Write("UDS <- responsePending");
                    window = clock.Elapsed.TotalSeconds + P2StarSeconds;
                    continue;
                }
                Log.Write("UDS <- " + Describe(data));
                return data;
            }
        }

        private (ushort ctrl, byte src, byte tgt, byte[] data) ReadFrame(double seconds)
        {
            _tcp.ReceiveTimeout = Math.Max(50, (int)(seconds * 1000));
            byte[] head = ReadN(6);
            uint len = (uint)(head[0] << 24 | head[1] << 16 | head[2] << 8 | head[3]);
            ushort ctrl = (ushort)(head[4] << 8 | head[5]);
            if (len > 1 << 20)
            {
                throw new StepException("HSFZ: lunghezza di trama non valida " + len);
            }
            byte[] body = ReadN((int)len);
            if (body.Length < 2)
            {
                return (ctrl, 0, 0, Array.Empty<byte>());
            }
            return (ctrl, body[0], body[1], body.Skip(2).ToArray());
        }

        private byte[] ReadN(int n)
        {
            var buf = new byte[n];
            int got = 0;
            try
            {
                while (got < n)
                {
                    int r = _s.Read(buf, got, n - got);
                    if (r <= 0)
                    {
                        throw new StepException(L.T("HSFZ: collegamento chiuso dalla testata.", "HSFZ: connection closed by the head unit."));
                    }
                    got += r;
                }
            }
            catch (IOException ex) when (ex.InnerException is SocketException se && se.SocketErrorCode == SocketError.TimedOut)
            {
                throw new StepException(L.T("Nessuna risposta dalla testata entro il tempo UDS.", "No answer from the head unit within the UDS time."));
            }
            return buf;
        }

        private static void WriteU32(byte[] b, int at, uint v)
        {
            b[at] = (byte)(v >> 24);
            b[at + 1] = (byte)(v >> 16);
            b[at + 2] = (byte)(v >> 8);
            b[at + 3] = (byte)v;
        }

        /// <summary>Opens the first address in order that answers on 6801 (gateway first, then the head unit).</summary>
        public static Hsfz OpenFirst(IEnumerable<string> hosts, byte target)
        {
            StepException? last = null;
            foreach (string h in hosts.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
            {
                try
                {
                    return Open(h, target);
                }
                catch (StepException ex)
                {
                    last = ex;
                }
            }
            throw last ?? new StepException(L.T("Nessun indirizzo per la diagnosi.", "No address for diagnostics."));
        }

        /// <summary>
        /// ECUReset 11 01 to the head unit: tries each address in order (head unit first, then the gateway) and uses
        /// the first one that answers on 6801. A negative answer is an error; no answer after sending means the unit
        /// may already be restarting (written to the log).
        /// </summary>
        public static string EcuReset(IEnumerable<string> hosts, byte target)
        {
            StepException? last = null;
            foreach (string h in hosts.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
            {
                Hsfz hs;
                try
                {
                    hs = Open(h, target);
                }
                catch (StepException ex)
                {
                    last = ex;
                    continue;
                }
                using (hs)
                {
                    byte[] r;
                    try
                    {
                        r = hs.Request("11 01");
                    }
                    catch (StepException ex)
                    {
                        Log.Write("11 01 inviato a " + h + ", nessuna risposta (" + ex.Message + "): la testata puo' essere gia' in riavvio");
                        return h;
                    }
                    if (IsNegative(r, out _))
                    {
                        throw new StepException(L.T("Riavvio rifiutato dalla testata: ", "Reboot refused by the head unit: ") + Describe(r));
                    }
                    return h;
                }
            }
            throw last ?? new StepException(L.T("Nessun indirizzo per la diagnosi.", "No address for diagnostics."));
        }

        /// <summary>Open TCP ports among 22 (SSH), 23 (telnet), 8000 on an address.</summary>
        public static string Ports(string host)
        {
            var open = new List<string>();
            foreach (int p in new[] { 22, 23, 8000 })
            {
                if (DiagNet.PortOpen(host, p, 800))
                {
                    open.Add(p.ToString());
                }
            }
            return open.Count > 0 ? string.Join(", ", open) : L.T("nessuna", "none");
        }
    }
}
