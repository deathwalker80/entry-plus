using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using EntryPlus.Core;

namespace EntryPlus.UI
{
    /// <summary>
    /// Automatic connection: every few seconds, while nothing else is running and no unit is connected, the app looks
    /// for a 169.254.x.x adapter, reads the VIN from the HSFZ announcement, tries port 22 on the address of page 1 and on
    /// 169.254.1.0, and connects with the password of page 1. Only read-only steps (the connection reads the state of
    /// the unit and changes nothing). It never touches what the user is typing.
    /// </summary>
    public partial class MainForm
    {
        private const int AutoIntervalMs = 4000;
        private const int AutoPortTimeoutMs = 400;
        private const int AutoDiscoverEverySeconds = 20;
        private const int AutoRetrySeconds = 30;

        private System.Windows.Forms.Timer? _autoTimer;
        /// <summary>Off after a manual disconnection or a refused password; on again with "Connect" or a new cable link.</summary>
        private volatile bool _autoOff;
        private volatile bool _autoProbing;
        private bool _autoHadLink;
        private bool _autoClosedLogged;
        private DateTime _autoLastDiscover = DateTime.MinValue;
        private DateTime _autoRetryAt = DateTime.MinValue;

        private void StartAutoConnect()
        {
            _autoTimer = new System.Windows.Forms.Timer { Interval = AutoIntervalMs };
            _autoTimer.Tick += (s, e) => AutoConnectTick();
            _autoTimer.Start();
        }

        private void AutoConnectTick()
        {
            if (_busy || _autoProbing || (_unit != null && _unit.Connected) || DateTime.Now < _autoRetryAt)
            {
                return;
            }
            // the user is writing the address or the password: wait
            if (_tHost == null || _tPassword == null || _tHost.Focused || _tPassword.Focused)
            {
                return;
            }
            string configured = _tHost.Text.Trim();
            if (_tPassword.Text.Length == 0)
            {
                return;
            }
            _autoProbing = true;
            Task.Run(() =>
            {
                try
                {
                    AutoProbe(configured);
                }
                catch (Exception ex)
                {
                    Log.Write("Collegamento automatico: " + ex.Message);
                }
                finally
                {
                    _autoProbing = false;
                }
            });
        }

        private void AutoProbe(string configured)
        {
            List<IPAddress> ll = DiagNet.LinkLocalAddresses();
            if (ll.Count == 0)
            {
                if (_autoHadLink)
                {
                    // cable unplugged: a new link starts from scratch, automatic connection on again
                    _autoHadLink = false;
                    _autoOff = false;
                    _autoClosedLogged = false;
                    _disc = null;
                    _sshOpen = false;
                    RefreshState();
                }
                return;
            }
            if (!_autoHadLink)
            {
                _autoHadLink = true;
                _autoOff = false;
                _autoLastDiscover = DateTime.MinValue;
                Log.Write("Collegamento automatico: scheda 169.254 presente (" + string.Join(", ", ll) + "), cerco la testata");
                RefreshState();
            }
            if (_autoOff)
            {
                return;
            }
            if ((DateTime.Now - _autoLastDiscover).TotalSeconds >= AutoDiscoverEverySeconds)
            {
                _autoLastDiscover = DateTime.Now;
                DiscoveryResult? d = DiagNet.Discover(1500);
                if (d != null && (_disc == null || _disc.Gateway != d.Gateway || _disc.Vin != d.Vin))
                {
                    _disc = d;
                    Log.Write("Collegamento automatico: annuncio HSFZ dal gateway " + d.Gateway + ", telaio " + (d.Vin.Length > 0 ? d.Vin : "(non letto)"));
                    RefreshState();
                }
            }
            string? host = DiagNet.FindSsh(configured, AutoPortTimeoutMs);
            if (host == null)
            {
                if (_disc != null && !_autoClosedLogged)
                {
                    _autoClosedLogged = true;
                    Log.Write("Collegamento automatico: auto trovata ma la porta SSH 22 non risponde su " + configured + " ne' su " + DiagNet.DefaultHost);
                }
                return;
            }
            _sshOpen = true;
            BeginInvoke(new Action(() =>
            {
                if (_autoOff || _busy || (_unit != null && _unit.Connected) || _tHost.Focused || _tPassword.Focused)
                {
                    return;
                }
                Log.Write("Collegamento automatico: porta SSH 22 aperta su " + host);
                _autoRetryAt = DateTime.Now.AddSeconds(AutoRetrySeconds);
                ConnectTo(true);
            }));
        }
    }
}
