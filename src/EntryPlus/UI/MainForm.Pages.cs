using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using EntryPlus.Core;

namespace EntryPlus.UI
{
    public sealed partial class MainForm
    {
        // connection
        private TextBox _tHost = null!;
        private TextBox _tPassword = null!;
        private TextBox _connectInfo = null!;

        // install
        private ListView _relList = null!;
        private TextBox _relNotes = null!;
        private CheckBox _cPre = null!;
        private Label _lInstalled = null!;
        private Label _lBackup = null!;

        // preferences
        private readonly Dictionary<string, CheckBox> _flagBoxes = new Dictionary<string, CheckBox>(StringComparer.Ordinal);
        private TextBox _tModel = null!;
        private TextBox _tYear = null!;
        private Label _lGuard = null!;
        private AaInstaller.Prefs? _prefs;

        // diagnostics
        private Label _lDiag = null!;

        // maintenance
        private CheckBox _cPurge = null!;

        // updates
        private TextBox _updOut = null!;

        private readonly ToolTip _tips = new ToolTip();

        // bench
        private TextBox _tBenchHsfz = null!;
        private TextBox _tBenchTarget = null!;
        private TextBox _tBenchIp = null!;
        private TextBox _benchOut = null!;

        /// <summary>Rows of a page: height 0 = as tall as the content, otherwise a share of the free height.</summary>
        private static TableLayoutPanel Grid(params (Control control, float share)[] rows)
        {
            var t = new TableLayoutPanel { ColumnCount = 1, RowCount = rows.Length, BackColor = Theme.Panel };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < rows.Length; i++)
            {
                t.RowStyles.Add(rows[i].share <= 0 ? new RowStyle(SizeType.AutoSize) : new RowStyle(SizeType.Percent, rows[i].share));
                Control c = rows[i].control is TextBox || rows[i].control is ListView ? new Frame(rows[i].control) : rows[i].control;
                c.Dock = DockStyle.Fill;
                if (c is Frame)
                {
                    c.Margin = new Padding(0, 2, 0, 8);
                }
                t.Controls.Add(c, 0, i);
            }
            return t;
        }

        private Button Act(string text, Action onClick, bool primary = false)
        {
            Button b = Theme.Button(text, primary);
            b.Click += (s, e) => onClick();
            return b;
        }

        /// <summary>Label of a form row, vertically centred on its field, bold.</summary>
        private static Label FormLabel(string text)
        {
            Label l = Theme.Label(text, Theme.Bold, Theme.Dim);
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, 0, 18, 8);
            return l;
        }

        private static TextBox Output()
        {
            TextBox t = Theme.TextBox(true, true);
            t.ReadOnly = true;
            t.BackColor = Theme.Back;
            return t;
        }

        private string CarId
        {
            get { return _disc != null && _disc.Vin.Length > 0 ? _disc.Vin : _unit?.Host ?? "unknown"; }
        }

        // ================================================================== 1. connection

        private Panel PageConnect()
        {
            _tHost = Theme.TextBox();
            _tHost.Width = 220;
            _tHost.Text = _settings.Host.Length > 0 ? _settings.Host : DiagNet.DefaultHost;
            _tPassword = Theme.TextBox();
            _tPassword.Width = 220;
            _tPassword.UseSystemPasswordChar = true;
            _tPassword.Text = _password.Length > 0 ? _password : EntryUnit.DefaultPassword;
            _connectInfo = Output();

            var form = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Theme.Panel };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.Controls.Add(FormLabel(L.T("Indirizzo EntryNav2", "EntryNav2 address")), 0, 0);
            form.Controls.Add(Row(_tHost, Theme.Label(L.T("predefinito 169.254.1.0, modificabile", "default 169.254.1.0, editable"), Theme.Small, Theme.Dim)), 1, 0);
            form.Controls.Add(FormLabel(L.T("Password root", "root password")), 0, 1);
            form.Controls.Add(Row(_tPassword, Theme.Label(L.T("predefinita delle EntryNav2, modificabile; mai salvata ne' scritta nei log",
                "EntryNav2 default, editable; never saved nor written to the logs"), Theme.Small, Theme.Dim)), 1, 1);

            Control content = Grid((form, 0), (Theme.Label(L.T("Esito", "Result"), Theme.Bold, Theme.Dim), 0), (_connectInfo, 100));
            return Page(L.T("Collegamento", "Connection"),
                L.T("Cavo ENET dall'OBD al PC, scheda di rete in automatico (169.254.x.x), quadro acceso. L'SSH delle EntryNav2 e' chiuso di fabbrica: serve una testata con la porta 22 gia' aperta (Entry Plus per ora non la apre). L'app legge il telaio, entra come root e legge solo lo stato (non scrive nulla).",
                    "ENET cable from the OBD port to the PC, network adapter on automatic (169.254.x.x), ignition on. EntryNav2 SSH is closed from the factory: the head unit needs port 22 already open (Entry Plus does not open it for now). The app reads the VIN, logs in as root and only reads the state (writes nothing)."),
                content,
                Act(L.T("Collega", "Connect"), DoConnect, true),
                Act(L.T("Rileggi stato", "Read state again"), () => RunTask(L.T("Lettura dello stato", "Reading the state"), ReadState)),
                Act(L.T("Scollega", "Disconnect"), DoDisconnect));
        }

        private void DoConnect()
        {
            _autoOff = false;
            ConnectTo(false);
        }

        private void ConnectTo(bool auto)
        {
            string configured = _tHost.Text.Trim();
            string pw = _tPassword.Text;
            if (!auto)
            {
                _settings.Host = configured;
                _settings.Save();
            }
            RunTask(auto ? L.T("Collegamento automatico", "Automatic connection") : L.T("Collegamento", "Connection"), () =>
            {
                List<System.Net.IPAddress> ll = DiagNet.LinkLocalAddresses();
                if (ll.Count == 0)
                {
                    throw new StepException(L.T("Nessuna scheda di rete con indirizzo 169.254.x.x: collega il cavo ENET, accendi il quadro e aspetta che Windows assegni l'indirizzo.",
                        "No network adapter with a 169.254.x.x address: plug the ENET cable, switch the ignition on and wait for Windows to assign the address."));
                }
                Log.Write("Schede 169.254: " + string.Join(", ", ll));
                DiscoveryResult? d = DiagNet.Discover(3000);
                if (d != null)
                {
                    _disc = d;
                }
                Log.Write(d != null ? "Annuncio HSFZ dal gateway " + d.Gateway + ", telaio " + (d.Vin.Length > 0 ? d.Vin : "(non letto)")
                    : "Nessun annuncio HSFZ sulla porta 6811 (non serve per l'SSH, serve solo per leggere il telaio)");
                string? host = DiagNet.FindSsh(configured, 1500);
                _sshOpen = host != null;
                if (host == null)
                {
                    throw new StepException(L.T("La porta SSH 22 non risponde su " + configured + " ne' su " + DiagNet.DefaultHost + ". Controlla cavo, quadro acceso e indirizzo. L'SSH delle EntryNav2 e' chiuso di fabbrica e per ora Entry Plus non lo apre.",
                        "SSH port 22 does not answer on " + configured + " nor on " + DiagNet.DefaultHost + ". Check cable, ignition on and address. EntryNav2 SSH is closed from the factory and Entry Plus does not open it for now."));
                }
                if (_unit != null)
                {
                    _unit.Dispose();
                    _unit = null;
                }
                try
                {
                    _unit = EntryUnit.Connect(host, pw);
                }
                catch (StepException ex) when (ex.AuthRejected)
                {
                    _autoOff = true;
                    throw new StepException(ex.Message + L.T(" Collegamento automatico fermato: correggi la password e premi \"Collega\".",
                        " Automatic connection stopped: correct the password and press \"Connect\"."));
                }
                _password = pw;
                if (_releases.Count == 0)
                {
                    try
                    {
                        LoadReleases();
                    }
                    catch (StepException ex)
                    {
                        Log.Write("Elenco online non disponibile: " + ex.Message.Split('\n')[0]);
                    }
                }
                ReadState();
            }, false, !auto);
        }

        /// <summary>Reads the state of the unit (read-only) and writes it on page 1.</summary>
        private void ReadState()
        {
            _status = AaInstaller.ReadStatus(_unit!, _releases);
            UnitStatus s = _status;
            string kind = s.IsEntryEvo ? "EntryNav2 / Entry Evo (Linux)"
                : s.IsQnx ? L.T("QNX: e' una NBT EVO, usa NBT Companion", "QNX: this is an NBT EVO, use NBT Companion")
                : L.T("NON riconosciuta come EntryNav2 (", "NOT recognised as EntryNav2 (") + s.Os + ")";
            var dataFiles = s.DataFiles;
            string flags = string.Join(", ", AaInstaller.Flags.Where(dataFiles.Contains));
            string text = L.T("Telaio: ", "VIN: ") + (_disc != null && _disc.Vin.Length > 0 ? _disc.Vin : "-") + "\r\n"
                + L.T("Gateway (annuncio HSFZ): ", "Gateway (HSFZ announcement): ") + (_disc?.Gateway ?? "-") + "\r\n"
                + L.T("Collegato come root a ", "Logged in as root on ") + _unit!.Host + "\r\n"
                + L.T("Unita': ", "Unit: ") + kind + "\r\n"
                + L.T("Software (/etc/version): ", "Software (/etc/version): ") + (s.SwVersion.Length > 0 ? s.SwVersion : "-") + "\r\n"
                + L.T("Sistema: ", "System: ") + s.Os + "\r\n"
                + "Wi-Fi: " + (s.HasWlan ? L.T("scheda wlan presente (Android Auto senza fili possibile)", "wlan interface present (wireless Android Auto possible)")
                    : L.T("nessuna scheda wlan: serve il cavo USB (preferenza \"usb\")", "no wlan interface: the USB cable is needed (\"usb\" preference)")) + "\r\n"
                + L.T("Spazio libero in /: ", "Free space in /: ") + (s.FreeKb >= 0 ? (s.FreeKb / 1024.0).ToString("0.0") + " MB" : "?") + "\r\n"
                + L.T("/ in sola lettura: ", "/ read-only: ") + (s.RootReadOnly ? L.T("si", "yes") : L.T("NO (torna in sola lettura al riavvio)", "NO (back to read-only at the next reboot)")) + "\r\n"
                + "Android Auto: " + s.Summary() + (s.Md5.Length > 0 ? "  (entry-aad md5 " + s.Md5 + ")" : "") + "\r\n"
                + L.T("Processi Android Auto: ", "Android Auto processes: ") + (s.AaRunning ? s.Running : L.T("nessuno", "none")) + "\r\n"
                + L.T("App dell'iDrive caricata da HmiMain3D: ", "iDrive app loaded by HmiMain3D: ") + (s.PluginLoaded ? L.T("si", "yes") : "no") + "\r\n"
                + L.T("Preferenze attive: ", "Active preferences: ") + (flags.Length > 0 ? flags : "-") + "\r\n"
                + (dataFiles.Contains("app.disable") || dataFiles.Contains("app-guard")
                    ? L.T("Guardia: app.disable / app-guard presenti (l'app dell'iDrive puo' essere spenta: pagina 3)\r\n", "Guard: app.disable / app-guard present (the iDrive app may be off: page 3)\r\n")
                    : "");
            Log.Write(text.TrimEnd());
            Ui(() => _connectInfo.Text = text);
            if (!s.IsEntryEvo)
            {
                Log.Write("ATTENZIONE: questa testata non e' una EntryNav2 / Entry Evo come quelle supportate da Jiraiya43/EntryNav2-Android-Auto: nessuna installazione sara' permessa.");
            }
        }

        private void DoDisconnect()
        {
            if (_unit == null)
            {
                return;
            }
            EntryUnit u = _unit;
            _autoOff = true;
            RunTask(L.T("Scollegamento", "Disconnection"), () =>
            {
                u.CleanStage();
                u.Dispose();
                _unit = null;
                _status = null;
                Log.Write("Scollegato. File temporanei in /tmp/entry-plus rimossi.");
            });
        }

        // ================================================================== 2. install / update

        private Panel PageAa()
        {
            _relList = Theme.List();
            _relList.Columns.Add(L.T("Versione", "Version"), 170);
            _relList.Columns.Add(L.T("Tipo", "Type"), 110);
            _relList.Columns.Add(L.T("Data (UTC)", "Date (UTC)"), 140);
            _relList.Columns.Add(L.T("Archivio", "Archive"), 330);
            _relList.SelectedIndexChanged += (s, e) =>
            {
                GhRelease? r = SelectedRelease();
                _relNotes.Text = r == null ? "" : (r.Body.Length > 0 ? r.Body.Replace("\r\n", "\n").Replace("\n", "\r\n") : L.T("(nessuna nota)", "(no notes)"));
            };
            _relNotes = Output();
            _cPre = Theme.Check(L.T("Mostra anche le pre-release (provate solo su PC e QEMU finche' non diventano release)", "Also show pre-releases (only tested on a PC and under QEMU until they become a release)"), _settings.ShowPrereleases);
            _cPre.CheckedChanged += (s, e) =>
            {
                _settings.ShowPrereleases = _cPre.Checked;
                _settings.Save();
                FillReleaseList();
            };
            _lInstalled = Theme.Label("", Theme.Bold);
            _lBackup = Theme.Label("", Theme.Small, Theme.Dim);
            Control content = Grid(
                (Row(_cPre), 0),
                (_relList, 60),
                (Theme.Label(L.T("Note di rilascio (Jiraiya43)", "Release notes (Jiraiya43)"), Theme.Bold, Theme.Dim), 0),
                (_relNotes, 40),
                (_lInstalled, 0),
                (_lBackup, 0));
            FillReleaseList();
            return Page(L.T("Installa / aggiorna Android Auto", "Install / update Android Auto"),
                L.T("Release e pre-release di Jiraiya43/EntryNav2-Android-Auto, come la sua INSTALLATION.md: SHA-256 di GitHub e del .sha256, archivio in /tmp, md5sum -c, controllo delle librerie, aa-supervisor --compat (nessuna riga @block), " +
                    "copia di quanto c'e' adesso sul PC, poi / in scrittura solo durante la copia e rilettura md5sum -c. Android Auto va fermato prima dal suo menu dell'iDrive.",
                    "Releases and pre-releases of Jiraiya43/EntryNav2-Android-Auto, as in its INSTALLATION.md: GitHub and .sha256 SHA-256, archive in /tmp, md5sum -c, library check, aa-supervisor --compat (no @block line), " +
                    "copy of what is there now on the PC, then / writable only during the copy and md5sum -c read-back. Android Auto must be stopped first from its iDrive menu."),
                content,
                Act(L.T("Aggiorna elenco", "Refresh list"), () => RunTask(L.T("Controllo online di Android Auto", "Online check of Android Auto"), LoadReleases, false)),
                Act(L.T("Controlla compatibilita'", "Check compatibility"), DoCheckSelected),
                Act(L.T("Installa / aggiorna", "Install / update"), DoInstallSelected, true),
                Act(L.T("Archivio .tar locale...", "Local .tar archive..."), DoInstallLocal),
                Act(L.T("Ripristina precedente", "Restore previous"), DoRestorePrevious));
        }

        private GhRelease? SelectedRelease()
        {
            return _relList.SelectedItems.Count == 1 ? _relList.SelectedItems[0].Tag as GhRelease : null;
        }

        private void FillReleaseList()
        {
            if (_relList == null || _relList.IsDisposed)
            {
                return;
            }
            string? keep = SelectedRelease()?.Tag;
            _relList.BeginUpdate();
            _relList.Items.Clear();
            foreach (GhRelease r in _releases.Where(x => _settings.ShowPrereleases || !x.Prerelease))
            {
                GhAsset? a = AaInstaller.ArchiveAsset(r);
                var it = new ListViewItem(new[]
                {
                    AaInstaller.TagVersion(r.Tag),
                    r.Prerelease ? "pre-release" : "release",
                    r.Published.ToString("yyyy-MM-dd HH:mm"),
                    a != null ? a.Name + "  (" + (a.Size / 1024.0).ToString("0") + " KB)" : "-",
                })
                {
                    Tag = r,
                    ForeColor = r.Prerelease ? Theme.Warn : Theme.Text,
                };
                _relList.Items.Add(it);
                if (r.Tag == keep)
                {
                    it.Selected = true;
                }
            }
            _relList.EndUpdate();
            RefreshState();
        }

        private void DoCheckSelected()
        {
            GhRelease? rel = SelectedRelease();
            if (rel == null)
            {
                Warn(L.T("Seleziona una versione nell'elenco.", "Select a version in the list."));
                return;
            }
            RunTask(L.T("Controllo di compatibilita' di ", "Compatibility check of ") + AaInstaller.TagVersion(rel.Tag), () =>
            {
                AaArchive a = AaInstaller.DownloadRelease(rel);
                CheckOnly(a);
            });
        }

        private void DoInstallSelected()
        {
            GhRelease? rel = SelectedRelease();
            if (rel == null)
            {
                Warn(L.T("Seleziona una versione nell'elenco.", "Select a version in the list."));
                return;
            }
            InstallRelease(rel);
        }

        private void InstallRelease(GhRelease rel)
        {
            string v = AaInstaller.TagVersion(rel.Tag);
            string text = L.T("Installo Android Auto ", "Install Android Auto ") + v + (rel.Prerelease
                    ? L.T(" (PRE-RELEASE: provata da Jiraiya43 solo su PC e sotto QEMU, non ancora in auto)", " (PRE-RELEASE: tested by Jiraiya43 only on a PC and under QEMU, not in a car yet)")
                    : "") + "\n\n"
                + L.T("Prima: controllo completo (nulla viene scritto) e copia sul PC di quanto c'e' adesso.\nPoi: copia in /opt/aa e nel plugin EntryAad, rilettura md5sum -c.\nAlla fine ti chiedo se riavviare la testata.\n\nProcedo?",
                    "First: full check (nothing is written) and copy on the PC of what is there now.\nThen: copy to /opt/aa and the EntryAad plugin, md5sum -c read-back.\nAt the end I ask whether to reboot the head unit.\n\nGo on?");
            if (!Confirm(text))
            {
                return;
            }
            RunTask(L.T("Installazione di Android Auto ", "Install of Android Auto ") + v, () =>
            {
                AaArchive a = AaInstaller.DownloadRelease(rel);
                InstallFlow(a);
            });
        }

        private void DoInstallLocal()
        {
            string path;
            using (var d = new OpenFileDialog
            {
                Filter = "EntryNav2 Android Auto (*-armhf.tar;*.tar)|*.tar",
                Title = L.T("Archivio di EntryNav2 Android Auto", "EntryNav2 Android Auto archive"),
                InitialDirectory = AppPaths.Downloads,
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                path = d.FileName;
            }
            if (!Confirm(L.T("Installo l'archivio locale\n", "Install the local archive\n") + path + "\n\n"
                + L.T("Un file locale non e' confrontato con GitHub: usalo solo se sai da dove viene. Il controllo completo viene fatto lo stesso. Procedo?",
                    "A local file is not compared with GitHub: use it only if you know where it comes from. The full check is done anyway. Go on?")))
            {
                return;
            }
            RunTask(L.T("Installazione da archivio locale", "Install from a local archive"), () =>
            {
                AaArchive a = AaArchive.Parse(Path.GetFileName(path), File.ReadAllBytes(path));
                InstallFlow(a);
            });
        }

        private void DoRestorePrevious()
        {
            string? backup = AaInstaller.LatestBackup(CarId);
            if (backup == null)
            {
                Warn(L.T("Nessuna copia sul PC per questa auto (" + CarId + "): la copia si fa da sola prima di ogni aggiornamento fatto con Entry Plus.",
                    "No copy on the PC for this car (" + CarId + "): the copy is made by itself before every update done with Entry Plus."));
                return;
            }
            if (!Confirm(L.T("Rimetto sulla testata la copia fatta prima dell'ultimo aggiornamento:\n", "Put back on the head unit the copy made before the last update:\n") + backup
                + L.T("\n\nStessi controlli e stessa installazione di una release. Procedo?", "\n\nSame checks and same install as a release. Go on?")))
            {
                return;
            }
            RunTask(L.T("Ripristino della versione precedente", "Restore of the previous version"), () =>
            {
                AaArchive a = AaArchive.Parse(Path.GetFileName(backup), File.ReadAllBytes(backup));
                InstallFlow(a);
            });
        }

        /// <summary>Refreshes the state and refuses a unit that is not an EntryNav2 or with Android Auto running.</summary>
        private void Preflight()
        {
            ReadState();
            AaInstaller.RequireEntryEvo(_status!);
            AaInstaller.RequireStopped(_status!);
            if (_status!.FreeKb >= 0 && _status.FreeKb < AaInstaller.MinFreeKb)
            {
                throw new StepException(L.T("Meno di 16 MB liberi in / sulla testata: non installo.", "Less than 16 MB free in / on the head unit: not installed."));
            }
        }

        private void CheckOnly(AaArchive a)
        {
            Preflight();
            try
            {
                CheckResult c = AaInstaller.Check(_unit!, a);
                InfoFromTask(c.Report());
            }
            finally
            {
                _unit!.CleanStage();
            }
        }

        private void InstallFlow(AaArchive a)
        {
            Preflight();
            try
            {
                CheckResult c = AaInstaller.Check(_unit!, a);
                if (!c.CanInstall)
                {
                    throw new StepException(L.T("Controllo NON superato, nulla e' stato scritto:\n\n", "Check FAILED, nothing was written:\n\n") + c.Report());
                }
                if (c.UsbOnly)
                {
                    if (!ConfirmFromTask(c.Report() + "\n" + L.T(
                        "Il Bluetooth di questa testata non e' supportato: Android Auto puo' funzionare solo col cavo USB (docs/USB.md).\n" +
                        "Attivo la modalita' USB (touch /var/local/data/AA/usb) e ripeto il controllo?",
                        "This head unit's Bluetooth is not supported: Android Auto can work only with the USB cable (docs/USB.md).\n" +
                        "Switch USB mode on (touch /var/local/data/AA/usb) and run the check again?")))
                    {
                        throw new StepException(L.T("Installazione annullata dopo il controllo: nulla e' stato scritto.", "Install cancelled after the check: nothing was written."));
                    }
                    AaInstaller.EnableUsb(_unit!);
                    c = AaInstaller.Check(_unit!, a);
                    if (!c.CanInstall || c.UsbOnly)
                    {
                        throw new StepException(L.T("Secondo controllo NON superato, Android Auto non e' stato installato (resta solo il file usb):\n\n",
                            "Second check FAILED, Android Auto was not installed (only the usb file stays):\n\n") + c.Report());
                    }
                }
                if (c.Warn.Count > 0 && !ConfirmFromTask(c.Report() + "\n" + L.T("Ci sono punti dubbi (warn). Installo lo stesso?", "There are doubtful points (warn). Install anyway?")))
                {
                    throw new StepException(L.T("Installazione annullata dopo il controllo: nulla e' stato scritto.", "Install cancelled after the check: nothing was written."));
                }
                string? backup = AaInstaller.BackupInstalled(_unit!, _status!, CarId);
                Log.Write(backup != null ? "Copia di sicurezza sul PC: " + backup : "Nessuna installazione precedente da copiare");
                AaInstaller.Install(_unit!, a);
            }
            finally
            {
                _unit!.CleanStage();
            }
            ReadState();
            bool reboot = ConfirmFromTask(L.T("Installato e riletto: tutti i file OK.\n\nL'iDrive carica l'app solo all'avvio: riavvio adesso la testata?\n(Poi: Media > Android Auto > Démarrer / Start.)",
                "Installed and read back: all files OK.\n\niDrive loads the app only at start: reboot the head unit now?\n(Then: Media > Android Auto > Démarrer / Start.)"));
            if (reboot)
            {
                RebootNow();
            }
            else
            {
                Log.Write("Riavvio rimandato: la nuova versione parte al prossimo riavvio della testata.");
            }
        }

        private void RebootNow()
        {
            AaInstaller.Reboot(_unit!, new[] { _unit!.Host, DiagNet.DefaultHost, _disc?.Gateway ?? "" });
            _unit!.Dispose();
            _unit = null;
            _status = null;
            _autoRetryAt = DateTime.Now.AddSeconds(60);
            Log.Write("Testata in riavvio: il collegamento automatico riprova tra un minuto.");
        }

        // ================================================================== 3. preferences

        private Panel PagePrefs()
        {
            _flagBoxes.Clear();
            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Theme.Panel, Dock = DockStyle.Top };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            (string flag, string it, string en, string dit, string den)[] items =
            {
                ("autostart", "Avvio automatico", "Start automatically", "Android Auto parte con l'iDrive.", "Android Auto starts with iDrive."),
                ("usb", "Cavo USB", "USB cable", "Al posto del senza fili (unita' senza Wi-Fi o telefoni senza AA wireless).", "Instead of wireless (units without Wi-Fi or phones without wireless AA)."),
                ("entry-direct", "Apertura diretta", "Open directly", "La voce Android Auto apre subito Android Auto, non il suo menu.", "The Android Auto entry opens Android Auto, not its menu."),
                ("kombi-off", "Niente frecce su quadro/HUD", "No arrows on cluster/HUD", "Nulla viene inviato al quadro ne' all'HUD.", "Nothing is sent to the cluster nor to the HUD."),
                ("kombi-single-maneuver", "Una manovra alla volta", "One maneuver at a time", "Per i quadri che rifiutano il percorso completo (errore 0x26).", "For clusters that refuse the full route (error 0x26)."),
                ("gps-telephone", "GPS del telefono", "Phone GPS", "Il GPS dell'auto non viene passato al telefono.", "The car's GPS is not passed to the phone."),
                ("maintenance", "Log di manutenzione", "Maintenance logs", "app.log e entry-aa-service.log (anche dalla pagina 4).", "app.log and entry-aa-service.log (also from page 4)."),
            };
            int row = 0;
            for (int i = 0; i < items.Length; i++)
            {
                var cell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 18, 10), BackColor = Theme.Panel };
                CheckBox cb = Theme.Check(L.T(items[i].it, items[i].en), false);
                cb.Font = Theme.Bold;
                cb.Enabled = false;
                Label d = Theme.Label(L.T(items[i].dit, items[i].den) + "  (" + items[i].flag + ")", Theme.Small, Theme.Dim);
                d.Margin = new Padding(20, 0, 0, 0);
                d.MaximumSize = new Size(420, 0);
                cell.Controls.Add(cb);
                cell.Controls.Add(d);
                grid.Controls.Add(cell, i % 2, row);
                if (i % 2 == 1)
                {
                    row++;
                }
                _flagBoxes[items[i].flag] = cb;
            }
            _tModel = Theme.TextBox();
            _tModel.Width = 200;
            _tModel.MaxLength = 24;
            _tYear = Theme.TextBox();
            _tYear.Width = 80;
            _tYear.MaxLength = 4;
            _lGuard = Theme.Label("", Theme.Body, Theme.Dim);
            var vehicle = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Theme.Panel, Dock = DockStyle.Top };
            vehicle.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            vehicle.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            vehicle.Controls.Add(FormLabel(L.T("Modello mostrato al telefono", "Model shown to the phone")), 0, 0);
            vehicle.Controls.Add(Row(_tModel, Theme.Label(L.T("es. 320d, Cooper S; vuoto = \"iDrive\"", "e.g. 320d, Cooper S; empty = \"iDrive\""), Theme.Small, Theme.Dim)), 1, 0);
            vehicle.Controls.Add(FormLabel(L.T("Anno", "Year")), 0, 1);
            vehicle.Controls.Add(Row(_tYear, Theme.Label(L.T("vuoto = 2019; la marca BMW/MINI viene dalla codifica dell'iDrive", "empty = 2019; the BMW/MINI brand comes from iDrive's coding"), Theme.Small, Theme.Dim)), 1, 1);
            Control content = Grid((grid, 0), (vehicle, 0), (_lGuard, 0), (new Panel { BackColor = Theme.Panel }, 100));
            return Page(L.T("Preferenze di Android Auto", "Android Auto preferences"),
                L.T("File in /var/local/data/AA (partizione dati: niente scrittura su /). Valgono al prossimo avvio di Android Auto dal suo menu (Arrêter / Démarrer). Prima leggi, poi cambia e salva.",
                    "Files in /var/local/data/AA (data partition: nothing written to /). They apply at the next start of Android Auto from its menu (Arrêter / Démarrer). Read first, then change and save."),
                content,
                Act(L.T("Leggi dalla testata", "Read from the head unit"), DoReadPrefs),
                Act(L.T("Salva sulla testata", "Save to the head unit"), DoSavePrefs, true),
                Act(L.T("Riattiva l'app (guardia)", "Re-enable the app (guard)"), DoResetGuard));
        }

        private void DoReadPrefs()
        {
            RunTask(L.T("Lettura delle preferenze", "Reading the preferences"), () =>
            {
                AaInstaller.Prefs p = AaInstaller.ReadPrefs(_unit!);
                _prefs = p;
                Ui(() =>
                {
                    ShowPrefs(p);
                    return 0;
                });
            });
        }

        private void ShowPrefs(AaInstaller.Prefs p)
        {
            foreach (KeyValuePair<string, CheckBox> f in _flagBoxes)
            {
                f.Value.Checked = p.Flags.TryGetValue(f.Key, out bool on) && on;
                f.Value.Enabled = true;
            }
            _tModel.Text = p.Model;
            _tYear.Text = p.Year;
            _lGuard.Text = (p.Disabled || p.Guard
                    ? L.T("Guardia: ", "Guard: ") + (p.Disabled ? "app.disable " : "") + (p.Guard ? "app-guard " : "")
                        + L.T("presenti. \"Riattiva l'app\" li toglie (poi riavvio).", "present. \"Re-enable the app\" removes them (then reboot).")
                    : L.T("Guardia: nessun blocco attivo.", "Guard: no block active."))
                + (p.UsbContent.Length > 0 ? L.T("   File usb con porta: ", "   usb file with port: ") + p.UsbContent + L.T(" (lasciato com'e')", " (left as it is)") : "")
                + (p.OtherVehicleLines.Count > 0 ? L.T("   Altre righe in vehicle tenute: ", "   Other vehicle lines kept: ") + string.Join(", ", p.OtherVehicleLines) : "");
        }

        private void DoSavePrefs()
        {
            if (_prefs == null)
            {
                Warn(L.T("Prima premi \"Leggi dalla testata\".", "Press \"Read from the head unit\" first."));
                return;
            }
            string model = _tModel.Text.Trim();
            string year = _tYear.Text.Trim();
            string? bad = AaInstaller.ValidateVehicle(model, year);
            if (bad != null)
            {
                Warn(bad);
                return;
            }
            var p = new AaInstaller.Prefs { Model = model, Year = year, UsbContent = _prefs.UsbContent };
            p.OtherVehicleLines.AddRange(_prefs.OtherVehicleLines);
            foreach (KeyValuePair<string, CheckBox> f in _flagBoxes)
            {
                p.Flags[f.Key] = f.Value.Checked;
            }
            RunTask(L.T("Salvataggio delle preferenze", "Saving the preferences"), () =>
            {
                AaInstaller.WritePrefs(_unit!, p);
                AaInstaller.Prefs back = AaInstaller.ReadPrefs(_unit!);
                _prefs = back;
                Ui(() =>
                {
                    ShowPrefs(back);
                    return 0;
                });
                ReadState();
            });
        }

        private void DoResetGuard()
        {
            if (!Confirm(L.T("Tolgo app.disable e app-guard: l'app dell'iDrive torna a caricarsi al prossimo riavvio. Fallo solo dopo aver capito perche' l'iDrive si riavviava. Procedo?",
                "Remove app.disable and app-guard: the iDrive app loads again at the next reboot. Do it only after finding why iDrive kept restarting. Go on?")))
            {
                return;
            }
            RunTask(L.T("Riattivazione dell'app dell'iDrive", "Re-enabling the iDrive app"), () =>
            {
                AaInstaller.ResetGuard(_unit!);
                AaInstaller.Prefs back = AaInstaller.ReadPrefs(_unit!);
                _prefs = back;
                Ui(() =>
                {
                    ShowPrefs(back);
                    return 0;
                });
            });
        }

        // ================================================================== 4. diagnostics

        private Panel PageDiag()
        {
            _lDiag = Theme.Label("", Theme.Body, Theme.Dim);
            var notes = Theme.Label(L.T(
                "Log di Android Auto (MAINTENANCE.md): senza il file maintenance non viene scritto nulla. Per un problema: attiva i log, riproducilo in auto, crea lo ZIP, poi disattiva e cancella. " +
                "Lo ZIP (solo lettura) contiene: /etc/version, uname, df, mount, processi, elenchi e md5 di /opt/aa e del plugin, /var/local/data/AA, rete, dmesg, app.log, app.old.log, entry-aa-service.log, app-guard, vehicle, usb e il log completo di questa app.",
                "Android Auto logs (MAINTENANCE.md): without the maintenance file nothing is written. For a problem: switch the logs on, reproduce it in the car, create the ZIP, then switch them off and clear them. " +
                "The ZIP (read only) holds: /etc/version, uname, df, mounts, processes, listings and md5 of /opt/aa and the plugin, /var/local/data/AA, network, dmesg, app.log, app.old.log, entry-aa-service.log, app-guard, vehicle, usb and the complete log of this app."),
                Theme.Body, Theme.Dim);
            notes.MaximumSize = new Size(880, 0);
            Control content = Grid((notes, 0), (_lDiag, 0), (new Panel { BackColor = Theme.Panel }, 100));
            return Page(L.T("Diagnostica", "Diagnostics"),
                L.T("ZIP salvato in Documenti\\Entry-Plus, da allegare per intero alle segnalazioni (issue di Jiraiya43).",
                    "ZIP saved in Documents\\Entry-Plus, to attach in full to reports (Jiraiya43's issues)."),
                content,
                Act(L.T("Attiva i log", "Switch logs on"), () => RunTask(L.T("Attivazione dei log", "Switching logs on"), () => AaInstaller.SetLogging(_unit!, true))),
                Act(L.T("Crea ZIP diagnostica", "Create diagnostics ZIP"), () => RunTask(L.T("Diagnostica", "Diagnostics"), () =>
                {
                    string path = Diagnostics.Collect(_unit!, _disc?.Vin ?? "");
                    Ui(() => _lDiag.Text = path);
                }), true),
                Act(L.T("Disattiva e cancella i log", "Switch off and clear logs"), () => RunTask(L.T("Cancellazione dei log", "Clearing the logs"), () => AaInstaller.SetLogging(_unit!, false))),
                Act(L.T("Apri cartella", "Open folder"), () => OpenFolder(AppPaths.Diagnostics)));
        }

        // ================================================================== 5. reboot and removal

        private Panel PageMaint()
        {
            _cPurge = Theme.Check(L.T("Togli anche le impostazioni (/var/local/data/AA)", "Also remove the settings (/var/local/data/AA)"), false);
            var notes = Theme.Label(L.T(
                "Riavvio: sync via SSH, poi reset 11 01 via diagnosi (porta 6801): il solo reboot via SSH ferma i servizi delle EntryNav2 ma non le riavvia. Se non risponde neanche la diagnosi: tasto di accensione dell'iDrive premuto per circa 30 secondi.\n\n" +
                "Rimozione (INSTALLATION.md, \"Désinstaller\"): ferma prima Android Auto dal suo menu; / in scrittura solo per togliere /opt/aa e il plugin EntryAad, poi di nuovo in sola lettura. " +
                "La cartella Plugins viene tolta solo se l'aveva creata Entry Plus ed e' vuota. Alla fine serve un riavvio.",
                "Reboot: sync over SSH, then 11 01 reset over diagnostics (port 6801): reboot alone over SSH stops the EntryNav2 services but does not restart it. If diagnostics do not answer either: hold iDrive's power button for about 30 seconds.\n\n" +
                "Removal (INSTALLATION.md, \"Désinstaller\"): stop Android Auto from its menu first; / writable only to remove /opt/aa and the EntryAad plugin, then read-only again. " +
                "The Plugins folder is removed only if Entry Plus created it and it is empty. A reboot is needed at the end."),
                Theme.Body, Theme.Dim);
            notes.MaximumSize = new Size(880, 0);
            Control content = Grid((notes, 0), (Row(_cPurge), 0), (new Panel { BackColor = Theme.Panel }, 100));
            return Page(L.T("Riavvio e rimozione", "Reboot and removal"),
                L.T("Operazioni che cambiano lo stato della testata: ognuna chiede conferma.", "Operations that change the state of the head unit: each one asks for confirmation."),
                content,
                Act(L.T("Riavvia la testata", "Reboot the head unit"), DoReboot, true),
                Act(L.T("Rimuovi Android Auto", "Remove Android Auto"), DoRemove));
        }

        private void DoReboot()
        {
            if (!Confirm(L.T("Riavvio adesso la testata (sync via SSH, poi reset 11 01 via diagnosi)? Lo schermo si spegne e la testata riparte.",
                "Reboot the head unit now (sync over SSH, then 11 01 reset over diagnostics)? The screen goes off and the unit starts again.")))
            {
                return;
            }
            RunTask(L.T("Riavvio della testata", "Head unit reboot"), RebootNow);
        }

        private void DoRemove()
        {
            bool purge = _cPurge.Checked;
            if (!Confirm(L.T("Rimuovo Android Auto (/opt/aa e plugin EntryAad)", "Remove Android Auto (/opt/aa and the EntryAad plugin)")
                + (purge ? L.T(" e le sue impostazioni", " and its settings") : L.T("; le impostazioni restano", "; the settings stay"))
                + L.T(".\nPrima ne faccio una copia sul PC (\"Ripristina precedente\" la rimette). Procedo?", ".\nA copy is made on the PC first (\"Restore previous\" puts it back). Go on?")))
            {
                return;
            }
            RunTask(L.T("Rimozione di Android Auto", "Removal of Android Auto"), () =>
            {
                ReadState();
                AaInstaller.RequireEntryEvo(_status!);
                AaInstaller.RequireStopped(_status!);
                if (!_status!.Installed && !_status.PartlyInstalled)
                {
                    throw new StepException(L.T("Android Auto non e' installato su questa testata.", "Android Auto is not installed on this head unit."));
                }
                string? backup = AaInstaller.BackupInstalled(_unit!, _status, CarId);
                Log.Write(backup != null ? "Copia di sicurezza sul PC: " + backup : "Nessun file da copiare");
                AaInstaller.Remove(_unit!, purge);
                _unit!.CleanStage();
                ReadState();
                if (ConfirmFromTask(L.T("Rimosso. Riavvio adesso la testata?", "Removed. Reboot the head unit now?")))
                {
                    RebootNow();
                }
            });
        }

        // ================================================================== 6. updates

        private Panel PageUpdates()
        {
            _updOut = Output();
            Control content = Grid((_updOut, 100));
            return Page(L.T("Aggiornamenti", "Updates"),
                L.T("Entry Plus si aggiorna dalle release di " + SelfUpdate.Repo + " (SHA-256 di GitHub, versione dentro l'exe). Android Auto: confronto tra la versione sulla testata e le pubblicazioni di Jiraiya43.",
                    "Entry Plus updates itself from the releases of " + SelfUpdate.Repo + " (GitHub SHA-256, version inside the exe). Android Auto: the version on the head unit against Jiraiya43's releases."),
                content,
                Act(L.T("Controlla", "Check"), () => RunTask(L.T("Controllo degli aggiornamenti", "Update check"), CheckAllUpdates, false), true),
                Act(L.T("Aggiorna Android Auto", "Update Android Auto"), DoUpdateAa));
        }

        private void CheckAllUpdates()
        {
            LoadReleases();
            GhRelease? latest = _releases.FirstOrDefault();
            GhRelease? latestRel = _releases.FirstOrDefault(r => !r.Prerelease);
            string installed = _status == null ? L.T("testata non collegata", "head unit not connected") : _status.Summary();
            string text = "Entry Plus " + AppInfo.Version + "\r\n\r\n"
                + L.T("Android Auto sulla testata: ", "Android Auto on the head unit: ") + installed + "\r\n"
                + L.T("Ultima release: ", "Latest release: ") + (latestRel != null ? AaInstaller.TagVersion(latestRel.Tag) + "  (" + latestRel.Published.ToString("yyyy-MM-dd") + ")" : "-") + "\r\n"
                + L.T("Ultima pubblicazione: ", "Latest publication: ") + (latest != null ? AaInstaller.TagVersion(latest.Tag) + (latest.Prerelease ? " pre-release" : "") + "  (" + latest.Published.ToString("yyyy-MM-dd HH:mm") + " UTC)" : "-") + "\r\n";
            Ui(() => _updOut.Text = text);
            CheckSelfUpdate(true);
        }

        /// <summary>Latest release, or latest publication when pre-releases are shown; never older than what is installed.</summary>
        private void DoUpdateAa()
        {
            GhRelease? target = _settings.ShowPrereleases ? _releases.FirstOrDefault() : _releases.FirstOrDefault(r => !r.Prerelease);
            if (target == null)
            {
                Warn(L.T("Elenco online non letto: premi \"Controlla\".", "Online list not read: press \"Check\"."));
                return;
            }
            if (_status != null && _status.InstalledVersion == AaInstaller.TagVersion(target.Tag))
            {
                Warn(L.T("Sulla testata c'e' gia' ", "The head unit already has ") + _status.InstalledVersion + ".");
                return;
            }
            if (_status != null && _status.InstalledVersion.Length > 0)
            {
                GhRelease? cur = _releases.FirstOrDefault(r => AaInstaller.TagVersion(r.Tag) == _status.InstalledVersion);
                if (cur != null && cur.Published > target.Published)
                {
                    Warn(L.T("Sulla testata c'e' ", "The head unit has ") + _status.InstalledVersion + L.T(", piu' recente di ", ", newer than ") + AaInstaller.TagVersion(target.Tag)
                        + L.T(": non torno indietro da qui (usa la pagina 2 se vuoi).", ": not going back from here (use page 2 if you want)."));
                    return;
                }
            }
            InstallRelease(target);
        }

        // ================================================================== 7. SSH: state and closing

        private Panel PageBench()
        {
            _tBenchHsfz = Theme.TextBox();
            _tBenchHsfz.Width = 220;
            _tBenchHsfz.Text = "";
            _tBenchTarget = Theme.TextBox();
            _tBenchTarget.Width = 60;
            _tBenchTarget.Text = "63";
            _tBenchIp = Theme.TextBox();
            _tBenchIp.Width = 220;
            _tBenchIp.Text = DiagNet.DefaultHost;
            _benchOut = Output();

            var form = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Theme.Panel };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.Controls.Add(FormLabel(L.T("Indirizzo HSFZ", "HSFZ address")), 0, 0);
            form.Controls.Add(Row(_tBenchHsfz, Theme.Label(L.T("vuoto = automatico: gateway trovato in rete, poi la testata", "empty = automatic: gateway found on the network, then the head unit"), Theme.Small, Theme.Dim)), 1, 0);
            form.Controls.Add(FormLabel(L.T("Indirizzo diagnosi", "Diagnostic address")), 0, 1);
            form.Controls.Add(Row(_tBenchTarget, Theme.Label(L.T("esadecimale, 63 = head unit", "hexadecimal, 63 = head unit"), Theme.Small, Theme.Dim)), 1, 1);
            form.Controls.Add(FormLabel(L.T("IP della testata", "Head unit IP")), 0, 2);
            form.Controls.Add(Row(_tBenchIp, Theme.Label(L.T("dove controllare le porte 22, 23 e 8000", "where ports 22, 23 and 8000 are checked"), Theme.Small, Theme.Dim)), 1, 2);

            var notes = Theme.Label(L.T(
                "Richieste UDS che il tool puo' mandare, e solo queste (viste su una EntryNav2 al banco, tester F4, testata 63 attraverso il gateway): " +
                "22 F1 90 / F1 86 / F1 8C / F1 01 (lettura), 31 03 A0 FD (stato SSH), 31 01 A0 FC (chiusura SSH: la testata si riavvia), 11 01 (riavvio). " +
                "Niente security access, scritture ne' flash. Ogni richiesta e risposta finisce nel log.\n\n" +
                "Apertura dell'SSH: IN ARRIVO. Sulle EntryNav2 l'apertura (31 01 A0 B0) richiede il security access con una chiave che Entry Plus non ha: " +
                "per ora Entry Plus non puo' aprire l'SSH, quindi dopo la chiusura non potra' riaprirlo.",
                "UDS requests the tool can send, and only these (seen on an EntryNav2 on the bench, tester F4, unit 63 through the gateway): " +
                "22 F1 90 / F1 86 / F1 8C / F1 01 (reading), 31 03 A0 FD (SSH state), 31 01 A0 FC (SSH closing: the unit restarts), 11 01 (reboot). " +
                "No security access, writes nor flashing. Every request and answer goes to the log.\n\n" +
                "Opening SSH: COMING. On EntryNav2 opening (31 01 A0 B0) needs security access with a key Entry Plus does not have: " +
                "for now Entry Plus cannot open SSH, so after closing it cannot open it again."),
                Theme.Body, Theme.Dim);
            notes.MaximumSize = new Size(880, 0);

            Control content = Grid((form, 0), (notes, 0), (Theme.Label(L.T("Esito", "Result"), Theme.Bold, Theme.Dim), 0), (_benchOut, 100));
            var open = Theme.Button(L.T("Apri SSH (in arrivo)", "Open SSH (coming)"));
            open.Enabled = false;
            Panel page = Page(L.T("SSH: stato e chiusura", "SSH: state and closing"),
                L.T("Stato e chiusura dell'SSH via diagnosi HSFZ (cavo ENET). Attenzione: dopo la chiusura Entry Plus per ora NON puo' riaprire l'SSH.",
                    "SSH state and closing over HSFZ diagnostics (ENET cable). Warning: after closing, Entry Plus CANNOT open SSH again for now."),
                content,
                Act(L.T("Leggi stato", "Read state"), () => DoBench(0), true),
                Act(L.T("Chiudi SSH", "Close SSH"), () => DoBench(2)),
                Act(L.T("Riavvia unita'", "Reboot unit"), () => DoBench(3)));
            // not among the actions: it stays disabled after every task
            foreach (Control c in page.Controls[0].Controls)
            {
                if (c is FlowLayoutPanel bar)
                {
                    open.Margin = new Padding(0, 0, 12, 10);
                    bar.Controls.Add(open);
                    bar.Controls.SetChildIndex(open, 1);
                }
            }
            return page;
        }

        /// <summary>0 read state, 2 close, 3 reboot.</summary>
        private void DoBench(int action)
        {
            string hsfz = _tBenchHsfz.Text.Trim();
            string ip = _tBenchIp.Text.Trim();
            if ((hsfz.Length > 0 && !System.Net.IPAddress.TryParse(hsfz, out _)) || !System.Net.IPAddress.TryParse(ip, out _))
            {
                Warn(L.T("Indirizzo HSFZ o IP della testata non valido.", "HSFZ address or head unit IP not valid."));
                return;
            }
            if (!byte.TryParse(_tBenchTarget.Text.Trim(), System.Globalization.NumberStyles.HexNumber, null, out byte target))
            {
                Warn(L.T("Indirizzo diagnosi non valido (esadecimale, es. 63).", "Diagnostic address not valid (hexadecimal, e.g. 63)."));
                return;
            }
            if (action == 2 && !ConfirmWord(L.T(
                    "Mando 31 01 A0 FC: l'SSH della testata si chiude e la testata si riavvia da sola (circa 2-3 minuti).\n\n" +
                    "ATTENZIONE: per ora Entry Plus NON puo' riaprire l'SSH. Per riaprirlo servira' un servizio esterno o un codice Feature Installer.",
                    "Sending 31 01 A0 FC: the head unit's SSH closes and the unit restarts by itself (about 2-3 minutes).\n\n" +
                    "WARNING: for now Entry Plus CANNOT open SSH again. Opening it again will need an external service or a Feature Installer code."), "CHIUDI"))
            {
                return;
            }
            if (action == 3 && !ConfirmWord(L.T("Mando 11 01: la testata si riavvia subito.", "Sending 11 01: the head unit reboots at once."), "RIAVVIA"))
            {
                return;
            }
            string title = action switch
            {
                2 => L.T("SSH: chiusura", "SSH: closing"),
                3 => L.T("SSH: riavvio unita'", "SSH: unit reboot"),
                _ => L.T("SSH: lettura stato", "SSH: reading state"),
            };
            var hosts = hsfz.Length > 0 ? new List<string> { hsfz } : new List<string> { _disc?.Gateway ?? "", ip };
            _benchOut.Clear();
            void Emit(string line)
            {
                Log.Write(line);
                Ui(() =>
                {
                    _benchOut.AppendText(line + "\r\n");
                    return 0;
                });
            }
            RunTask(title, () =>
            {
                Emit(title + "  -  HSFZ " + string.Join(L.T(" poi ", " then "), hosts.Where(x => x.Length > 0)) + ", 0x" + Hsfz.Tester.ToString("X2") + " -> 0x" + target.ToString("X2") + ", IP " + ip);
                try
                {
                    switch (action)
                    {
                        case 2:
                            BenchProbe.Close(hosts, target, Emit);
                            break;
                        case 3:
                            BenchProbe.Reset(hosts, target, Emit);
                            break;
                        default:
                            BenchProbe.ReadState(hosts, target, ip, Emit);
                            break;
                    }
                }
                catch (StepException ex)
                {
                    Emit(L.T("FERMATO: ", "STOPPED: ") + ex.Message);
                    throw;
                }
            }, false);
        }

        // ================================================================== state of the pages

        private void UpdatePageState()
        {
            if (_lInstalled != null && !_lInstalled.IsDisposed)
            {
                _lInstalled.Text = L.T("Sulla testata: ", "On the head unit: ") + (_status != null ? _status.Summary() : L.T("non letto (collega la testata)", "not read (connect the head unit)"));
            }
            if (_lBackup != null && !_lBackup.IsDisposed)
            {
                string? b = _unit != null || _disc != null ? AaInstaller.LatestBackup(CarId) : null;
                _lBackup.Text = L.T("Copia per \"Ripristina precedente\": ", "Copy for \"Restore previous\": ")
                    + (b != null ? Path.GetFileName(b) + L.T("  (cartella backup\\", "  (folder backup\\") + Path.GetFileName(Path.GetDirectoryName(b)) + ")" : L.T("nessuna", "none"));
                _tips.SetToolTip(_lBackup, b ?? "");
            }
        }
    }
}
