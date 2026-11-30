using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace EntryPlus.Core
{
    public sealed class CmdResult
    {
        public int? Exit { get; set; }
        public byte[] Output { get; set; } = Array.Empty<byte>();
        public string Error { get; set; } = "";
        public bool TimedOut { get; set; }

        public string Text
        {
            get { return Encoding.UTF8.GetString(Output); }
        }

        public string All
        {
            get
            {
                string t = Text;
                if (Error.Length > 0)
                {
                    t += (t.Length > 0 && !t.EndsWith("\n") ? "\n" : "") + Error;
                }
                return t;
            }
        }

        public bool Ok
        {
            get { return !TimedOut && Exit == 0; }
        }
    }

    /// <summary>
    /// SSH session with an EntryNav2 (EntryEvo) head unit: Linux, BusyBox, one system. Files go through the standard
    /// input of  cat  into /tmp/entry-plus (RAM, emptied at every start of the unit) and are checked with md5sum on the
    /// unit against the MD5 computed on the PC.
    /// </summary>
    public sealed class EntryUnit : IDisposable
    {
        public const string Stage = "/tmp/entry-plus";

        /// <summary>
        /// Default root password shared by EntryNav2 units, pre-filled in the connection page (editable, never saved).
        /// Upstream SECURITY.md: "EntryNav2 units are known to share a default root password".
        /// </summary>
        public const string DefaultPassword = "Entry0?Evo!1";

        private readonly SshClient _client;

        public string Host { get; }

        private EntryUnit(string host, SshClient client)
        {
            Host = host;
            _client = client;
        }

        public static EntryUnit Connect(string host, string password)
        {
            Log.AddSecret(password);
            var pwd = new PasswordAuthenticationMethod("root", password);
            var kbd = new KeyboardInteractiveAuthenticationMethod("root");
            kbd.AuthenticationPrompt += (s, e) =>
            {
                foreach (AuthenticationPrompt p in e.Prompts)
                {
                    p.Response = password;
                }
            };
            var info = new ConnectionInfo(host, 22, "root", pwd, kbd)
            {
                Timeout = TimeSpan.FromSeconds(15),
            };
            var client = new SshClient(info);
            client.HostKeyReceived += (s, e) =>
            {
                Log.Write("SSH host key " + e.HostKeyName + " " + e.FingerPrintSHA256);
                e.CanTrust = true;
            };
            client.KeepAliveInterval = TimeSpan.FromSeconds(10);
            try
            {
                client.Connect();
            }
            catch (SshAuthenticationException)
            {
                client.Dispose();
                throw new StepException(L.T("Password SSH rifiutata dalla testata.", "SSH password rejected by the head unit."), true);
            }
            catch (Exception ex)
            {
                client.Dispose();
                throw new StepException(L.T("Collegamento SSH a " + host + " non riuscito: ", "SSH connection to " + host + " failed: ") + ex.Message);
            }
            Log.Write("SSH: collegato a " + host + " (" + client.ConnectionInfo.CurrentServerEncryption + ", "
                + client.ConnectionInfo.CurrentServerHmacAlgorithm + ", " + client.ConnectionInfo.CurrentHostKeyAlgorithm + ")");
            return new EntryUnit(host, client);
        }

        public bool Connected
        {
            get { return _client.IsConnected; }
        }

        public void Dispose()
        {
            try
            {
                _client.Disconnect();
            }
            catch (Exception)
            {
                // already closed
            }
            _client.Dispose();
        }

        public CmdResult Run(string command, int timeoutSec = 60, byte[]? stdin = null, bool quiet = false)
        {
            if (!quiet)
            {
                Log.Write("$ " + command + (stdin != null ? "   [" + stdin.Length + " byte su stdin]" : ""));
            }
            var r = new CmdResult();
            using SshCommand cmd = _client.CreateCommand(command);
            IAsyncResult ar = cmd.BeginExecute();
            // stdout is read while the command runs (binary safe); EndExecute would turn it into text.
            var buffer = new MemoryStream();
            Stream output = cmd.OutputStream;
            Task reader = Task.Run(() =>
            {
                var chunk = new byte[65536];
                try
                {
                    int n;
                    while ((n = output.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        buffer.Write(chunk, 0, n);
                    }
                }
                catch (ObjectDisposedException)
                {
                    // stream closed with the channel
                }
            });
            if (stdin != null)
            {
                using (Stream input = cmd.CreateInputStream())
                {
                    input.Write(stdin, 0, stdin.Length);
                    input.Flush();
                }
            }
            DateTime end = DateTime.Now.AddSeconds(timeoutSec);
            while (!ar.IsCompleted)
            {
                if (DateTime.Now > end)
                {
                    r.TimedOut = true;
                    try
                    {
                        cmd.CancelAsync();
                    }
                    catch (Exception)
                    {
                        // channel already gone
                    }
                    break;
                }
                ar.AsyncWaitHandle.WaitOne(200);
            }
            if (!reader.Wait(TimeSpan.FromSeconds(10)))
            {
                output.Dispose();
                reader.Wait(TimeSpan.FromSeconds(2));
            }
            try
            {
                cmd.EndExecute(ar);
            }
            catch (Exception ex)
            {
                if (!r.TimedOut)
                {
                    r.Error = ex.Message;
                }
            }
            r.Output = buffer.ToArray();
            r.Error = (r.Error + cmd.Error).Trim();
            r.Exit = cmd.ExitStatus;
            if (!quiet)
            {
                string shown = r.All.TrimEnd();
                if (shown.Length > 0)
                {
                    Log.Write(shown);
                }
                Log.Write(r.TimedOut
                    ? "(fermato dopo " + timeoutSec + " s senza risposta)"
                    : "(uscita " + (r.Exit?.ToString() ?? "?") + ", " + r.Output.Length + " byte)");
            }
            return r;
        }

        /// <summary>md5 of a file on the unit, or "" if it cannot be read.</summary>
        public string Md5(string path)
        {
            CmdResult r = Run("md5sum " + path, 60, null, true);
            if (!r.Ok)
            {
                return "";
            }
            string first = r.Text.Trim().Split(' ', '\t')[0].ToLowerInvariant();
            return first.Length == 32 ? first : "";
        }

        /// <summary>Copies bytes into a file of the unit's RAM (/tmp) and checks it with md5sum.</summary>
        public void Upload(byte[] data, string path)
        {
            if (!path.StartsWith(Stage + "/", StringComparison.Ordinal))
            {
                throw new ArgumentException("uploads go to " + Stage + " only");
            }
            string md5 = Hash.Md5(data);
            Log.Write("-> " + path + " (" + data.Length + " byte, md5 " + md5 + ")");
            CmdResult w = Run("mkdir -p " + Stage + " && cat > " + path, 300, data, true);
            if (!w.Ok)
            {
                throw new StepException(L.T("Copia non riuscita: ", "Copy failed: ") + path + " " + w.All.Trim());
            }
            string back = Md5(path);
            if (back != md5)
            {
                throw new StepException(L.T("Il file copiato sulla testata non e' identico all'originale (md5 ", "The file copied to the head unit differs from the original (md5 ")
                    + (back.Length > 0 ? back : "?") + " / " + md5 + "): " + path);
            }
            Log.Write("   md5 verificato sulla testata");
        }

        public void UploadText(string text, string path)
        {
            Upload(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")), path);
        }

        /// <summary>Reads a regular file of the unit, checked with md5sum. Null if it does not exist.</summary>
        public byte[]? Download(string path)
        {
            CmdResult t = Run("test -f " + path + " && echo YES", 20, null, true);
            if (!t.Text.Contains("YES"))
            {
                return null;
            }
            CmdResult r = Run("cat " + path, 300, null, true);
            if (!r.Ok)
            {
                throw new StepException(L.T("Lettura non riuscita: ", "Read failed: ") + path);
            }
            string md5 = Md5(path);
            if (md5.Length > 0 && md5 != Hash.Md5(r.Output))
            {
                throw new StepException(L.T("Lettura non integra (md5 diverso): ", "Corrupted read (md5 differs): ") + path);
            }
            Log.Write("<- " + path + " (" + r.Output.Length + " byte, md5 " + Hash.Md5(r.Output) + ")");
            return r.Output;
        }

        /// <summary>Uploads a script to /tmp/entry-plus and runs it with sh, stderr merged into stdout.</summary>
        public CmdResult RunScript(string name, string script, string args, int timeoutSec)
        {
            string path = Stage + "/" + name;
            UploadText(script, path);
            return Run("sh " + path + (args.Length > 0 ? " " + args : "") + " 2>&1", timeoutSec);
        }

        public void CleanStage()
        {
            Run("rm -rf " + Stage, 60, null, true);
        }
    }
}
