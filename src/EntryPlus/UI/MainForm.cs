using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using EntryPlus.Core;

namespace EntryPlus.UI
{
    /// <summary>
    /// Window: header, state bar, page list on the left, page in the middle, complete log at the bottom (same layout and
    /// theme as NBT Companion). Every page: title, description, content, action buttons at the bottom left in a fixed order.
    /// </summary>
    public sealed partial class MainForm : Form
    {
        private readonly Settings _settings;
        private EntryUnit? _unit;
        private DiscoveryResult? _disc;
        private string _password = "";
        private bool _sshOpen;
        private List<GhRelease> _releases = new List<GhRelease>();
        private List<GhRelease> _cpReleases = new List<GhRelease>();   // deathwalker80/entry-carplay
        private UnitStatus? _status;
        private bool _busy;

        private readonly List<Button> _actions = new List<Button>();
        private readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();
        private readonly List<NavItem> _navButtons = new List<NavItem>();
        private string _currentPage = "connect";

        private Panel _host = null!;
        private LogView _log = null!;
        private StatusTile _stNet = null!;
        private StatusTile _stUnit = null!;
        private StatusTile _stSsh = null!;
        private StatusTile _stAa = null!;
        private StatusTile _stCp = null!;
        private StatusTile _stLatest = null!;
        private Label _stBusy = null!;
        private BusyBar _busyBar = null!;

        public MainForm()
        {
            _settings = Settings.Load();
            L.English = _settings.Language == "en";
            Text = AppInfo.Name + " " + AppInfo.Version + " by DeathWalkeR";
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            MinimumSize = new Size(1100, 760);
            Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 900);
            Size = new Size(Math.Max(1100, Math.Min(1560, work.Width * 9 / 10)), Math.Max(760, Math.Min(1040, work.Height * 9 / 10)));
            StartPosition = FormStartPosition.CenterScreen;
            Theme.DarkTitleBar(this);
            try
            {
                if (Environment.ProcessPath != null)
                {
                    Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                }
            }
            catch (Exception)
            {
                // default icon
            }
            Log.Line += OnLogLine;
            BuildUi();
            Log.Write(AppInfo.Name + " " + AppInfo.Version + " avviato. Log completo: " + Log.FilePath);
            StartAutoConnect();
            Shown += (s, e) => RunTask(L.T("Controllo online di Android Auto e di Entry Plus", "Online check of Android Auto and Entry Plus"), () =>
            {
                try
                {
                    LoadReleases();
                }
                catch (StepException ex)
                {
                    Log.Write("Elenco di EntryNav2 Android Auto non disponibile: " + ex.Message.Split('\n')[0]);
                }
                CheckSelfUpdate(false);
            }, false, false);
            FormClosing += (s, e) =>
            {
                _settings.Save();
                if (_unit != null)
                {
                    try
                    {
                        _unit.CleanStage();
                    }
                    catch (Exception)
                    {
                        // unit gone
                    }
                    _unit.Dispose();
                }
                Log.ClearSecrets();
            };
        }

        // ------------------------------------------------------------------ layout

        private void BuildUi()
        {
            SuspendLayout();
            Controls.Clear();
            _actions.Clear();
            _pages.Clear();
            _navButtons.Clear();

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Theme.Back,
                Padding = new Padding(0),
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 3));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // header: icon, name, version, author, subtitle and running task, buttons on the right
            var header = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Margin = new Padding(0) };
            var logo = new PictureBox
            {
                Size = new Size(50, 50),
                Location = new Point(18, 12),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = AppIconImage(),
            };
            header.Controls.Add(logo);
            var title = Theme.Label(AppInfo.Name, Theme.Heading);
            title.Location = new Point(78, 11);
            header.Controls.Add(title);
            var version = Theme.Label(AppInfo.Version + "  by DeathWalkeR", Theme.Small, Theme.Dim);
            version.Location = new Point(80, 42);
            header.Controls.Add(version);
            int textLeft = 78 + Math.Max(title.PreferredWidth, version.PreferredWidth) + 40;
            var sub = Theme.Label(L.T("BMW / MINI EntryNav2 (Entry Evo) - Android Auto di Jiraiya43 e CarPlay, via cavo ENET",
                "BMW / MINI EntryNav2 (Entry Evo) - Jiraiya43's Android Auto and CarPlay, over the ENET cable"), Theme.Small, Theme.Dim);
            sub.AutoSize = false;
            sub.AutoEllipsis = true;
            sub.Location = new Point(textLeft, 16);
            sub.Height = 20;
            header.Controls.Add(sub);
            _stBusy = Theme.Label("", Theme.Bold, Theme.Accent);
            _stBusy.AutoSize = false;
            _stBusy.AutoEllipsis = true;
            _stBusy.Location = new Point(textLeft, 40);
            _stBusy.Height = 22;
            _stBusy.Visible = false;
            header.Controls.Add(_stBusy);
            var lang = Theme.Button(L.English ? "Italiano" : "English");
            lang.MinimumSize = new Size(110, 38);
            lang.Click += (s, e) =>
            {
                if (_busy)
                {
                    return;
                }
                L.English = !L.English;
                _settings.Language = L.English ? "en" : "it";
                _settings.Save();
                var logLines = new List<(string text, Color color)>(_log.Lines);
                BuildUi();
                _log.SetLines(logLines);
            };
            header.Controls.Add(lang);
            var upd = Theme.Button(L.T("Aggiornamenti", "Updates"));
            upd.MinimumSize = new Size(140, 38);
            upd.Click += (s, e) =>
            {
                ShowPage("upd");
                RunTask(L.T("Controllo degli aggiornamenti", "Update check"), CheckAllUpdates, false);
            };
            header.Controls.Add(upd);
            _actions.Add(upd);
            header.Resize += (s, e) =>
            {
                lang.Location = new Point(header.Width - lang.Width - 20, 18);
                upd.Location = new Point(lang.Left - upd.Width - 10, 18);
                int w = Math.Max(80, upd.Left - textLeft - 20);
                sub.Width = w;
                _stBusy.Width = w;
            };
            root.Controls.Add(header, 0, 0);

            _busyBar = new BusyBar { Dock = DockStyle.Fill, Margin = new Padding(0) };
            root.Controls.Add(_busyBar, 0, 1);

            // state tiles: five equal columns over the whole width
            var state = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 6,
                RowCount = 1,
                BackColor = Theme.Back,
                Padding = new Padding(18, 14, 8, 12),
                Margin = new Padding(0),
            };
            state.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14));
            state.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            state.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15));
            state.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
            state.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
            state.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17));
            state.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _stNet = new StatusTile { Title = L.T("Rete", "Network"), Dock = DockStyle.Fill };
            _stUnit = new StatusTile { Title = L.T("Testata", "Head unit"), Dock = DockStyle.Fill };
            _stSsh = new StatusTile { Title = "SSH", Dock = DockStyle.Fill };
            _stAa = new StatusTile { Title = "Android Auto", Dock = DockStyle.Fill };
            _stCp = new StatusTile { Title = "CarPlay", Dock = DockStyle.Fill };
            _stLatest = new StatusTile { Title = L.T("Ultime versioni online", "Latest versions online"), Dock = DockStyle.Fill };
            state.Controls.Add(_stNet, 0, 0);
            state.Controls.Add(_stUnit, 1, 0);
            state.Controls.Add(_stSsh, 2, 0);
            state.Controls.Add(_stAa, 3, 0);
            state.Controls.Add(_stCp, 4, 0);
            state.Controls.Add(_stLatest, 5, 0);
            root.Controls.Add(state, 0, 2);

            // body: page list and page above, complete log below; the divider can be dragged
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                FixedPanel = FixedPanel.Panel2,
                BackColor = Theme.Back,
                SplitterWidth = 8,
                Margin = new Padding(0),
            };
            split.Panel1.BackColor = Theme.Back;
            split.Panel2.BackColor = Theme.Back;
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Back,
                Margin = new Padding(0),
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 272));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // page list
            var nav = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Panel,
                Padding = new Padding(12, 14, 12, 12),
                Margin = new Padding(0),
            };
            AddNav(nav, "connect", "1", L.T("Collegamento", "Connection"));
            AddNav(nav, "aa", "2", L.T("Installa / aggiorna", "Install / update"));
            AddNav(nav, "prefs", "3", L.T("Preferenze", "Preferences"));
            AddNav(nav, "diag", "4", L.T("Diagnostica", "Diagnostics"));
            AddNav(nav, "maint", "5", L.T("Riavvio e rimozione", "Reboot and removal"));
            AddNav(nav, "upd", "6", L.T("Aggiornamenti", "Updates"));
            AddNav(nav, "bench", "7", L.T("SSH: stato e chiusura", "SSH: state and closing"));
            body.Controls.Add(nav, 0, 0);

            // page host
            _host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back, Padding = new Padding(26, 14, 26, 6), Margin = new Padding(0) };
            body.Controls.Add(_host, 1, 0);
            split.Panel1.Controls.Add(body);

            // log
            var logOuter = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back, Padding = new Padding(18, 0, 18, 14), Margin = new Padding(0) };
            var logCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 16, 12) };
            _log = new LogView { Dock = DockStyle.Fill };
            var logBar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 50, ColumnCount = 2, BackColor = Theme.Panel };
            logBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            logBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var logTitle = Theme.Label(L.T("Log completo", "Complete log"), Theme.Bold, Theme.Dim);
            logTitle.Anchor = AnchorStyles.Left;
            logBar.Controls.Add(logTitle, 0, 0);
            var openLog = Theme.Button(L.T("Apri cartella dei log", "Open log folder"));
            openLog.Click += (s, e) => OpenFolder(AppPaths.Logs);
            var clear = Theme.Button(L.T("Pulisci finestra", "Clear window"));
            clear.Click += (s, e) => _log.ClearLines();
            var logButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(0, 4, 0, 0) };
            logButtons.Controls.Add(openLog);
            logButtons.Controls.Add(clear);
            logBar.Controls.Add(logButtons, 1, 0);
            var logFrame = new Frame(_log) { Dock = DockStyle.Fill };
            logCard.Controls.Add(logFrame);
            logCard.Controls.Add(logBar);
            logOuter.Controls.Add(logCard);
            split.Panel2.Controls.Add(logOuter);
            root.Controls.Add(split, 0, 3);
            // log 210 px high at the start; minimum sizes only once the container is big enough (WinForms refuses
            // minimum sizes larger than the container)
            bool placed = false;
            split.SizeChanged += (s, e) =>
            {
                if (placed || split.Height < 380 + 120 + split.SplitterWidth)
                {
                    return;
                }
                placed = true;
                split.SplitterDistance = split.Height - 210 - split.SplitterWidth;
                split.Panel1MinSize = 380;
                split.Panel2MinSize = 120;
            };

            Controls.Add(root);

            _pages["connect"] = PageConnect();
            _pages["aa"] = PageAa();
            _pages["prefs"] = PagePrefs();
            _pages["diag"] = PageDiag();
            _pages["maint"] = PageMaint();
            _pages["upd"] = PageUpdates();
            _pages["bench"] = PageBench();
            ShowPage(_currentPage);
            RefreshState();
            ResumeLayout(true);
        }

        /// <summary>Logo for the header, from the PNG embedded at build time (Assets/EntryPlus.png).</summary>
        private static Image? AppIconImage()
        {
            using System.IO.Stream? s = typeof(MainForm).Assembly.GetManifestResourceStream("EntryPlus.png");
            if (s == null)
            {
                return null;
            }
            using var src = Image.FromStream(s);
            return new Bitmap(src);
        }

        private void AddNav(FlowLayoutPanel nav, string key, string number, string text)
        {
            var b = new NavItem
            {
                Text = text,
                Number = number,
                Tag = key,
                Width = 248,
                Height = 48,
                Margin = new Padding(0, 0, 0, 6),
            };
            b.Click += (s, e) => ShowPage(key);
            nav.Controls.Add(b);
            _navButtons.Add(b);
        }

        private void ShowPage(string key)
        {
            _currentPage = key;
            _host.Controls.Clear();
            _host.Controls.Add(_pages[key]);
            foreach (NavItem b in _navButtons)
            {
                b.Selected = (string?)b.Tag == key;
            }
        }

        /// <summary>Page frame: title, description, content in a card (fills), action bar.</summary>
        private Panel Page(string title, string description, Control content, params Button[] actions)
        {
            var t = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Theme.Back,
            };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var head = Theme.Label(title, Theme.Heading);
            head.Margin = new Padding(0, 0, 0, 4);
            t.Controls.Add(head, 0, 0);
            var desc = Theme.Label(description, Theme.Body, Theme.Dim);
            desc.Margin = new Padding(0, 0, 0, 14);
            t.Controls.Add(desc, 0, 1);
            t.SizeChanged += (s, e) => desc.MaximumSize = new Size(Math.Max(300, t.ClientSize.Width - 10), 0);
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0) };
            Control inner = content is TextBox || content is ListView ? new Frame(content) : content;
            inner.Dock = DockStyle.Fill;
            card.Controls.Add(inner);
            t.Controls.Add(card, 0, 2);
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Padding = new Padding(0, 14, 0, 4),
                Margin = new Padding(0),
                BackColor = Theme.Back,
            };
            foreach (Button b in actions)
            {
                b.Margin = new Padding(0, 0, 12, 10);
                bar.Controls.Add(b);
                _actions.Add(b);
            }
            t.Controls.Add(bar, 0, 3);
            var p = new Panel { Dock = DockStyle.Fill };
            p.Controls.Add(t);
            return p;
        }

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 8), Dock = DockStyle.Top };
            foreach (Control c in controls)
            {
                f.Controls.Add(c is TextBox ? new Frame(c) { Margin = new Padding(0, 0, 12, 0) } : c);
            }
            return f;
        }

        // ------------------------------------------------------------------ state and log

        private void OnLogLine(string block)
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(OnLogLine), block);
                return;
            }
            if (_log == null || _log.IsDisposed)
            {
                return;
            }
            bool bad = block.Contains("ERRORE") || block.Contains("ERROR") || block.Contains("FALLIT") || block.Contains("FAILED") || block.Contains("BLOCK ");
            bool good = block.Contains("  OK") || block.Contains(" OK:") || block.Contains(": OK");
            Color color = bad ? Theme.Bad : good ? Theme.Good : block.Contains("ATTENZIONE") || block.Contains(" warn ") ? Theme.Warn : Theme.Text;
            _log.BeginUpdate();
            foreach (string line in block.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
            {
                _log.AddLine(line, color);
            }
            _log.EndUpdate();
        }

        private void RefreshState()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(RefreshState));
                return;
            }
            List<System.Net.IPAddress> ll = DiagNet.LinkLocalAddresses();
            _stNet.Value = ll.Count > 0 ? string.Join(", ", ll) : L.T("nessun 169.254.x.x", "no 169.254.x.x");
            _stNet.Accent = ll.Count > 0 ? Theme.Good : Theme.Warn;
            bool linked = _unit != null && _unit.Connected;
            string unitText = linked && _status != null ? (_status.IsEntryEvo ? "EntryNav2 " + _status.SwVersion : _status.IsQnx ? "QNX (NBT EVO?)" : L.T("non EntryNav2", "not EntryNav2")) : "";
            if (_disc != null && _disc.Vin.Length > 0)
            {
                unitText += (unitText.Length > 0 ? "\n" : "") + L.T("telaio ", "VIN ") + _disc.Vin;
            }
            _stUnit.Value = unitText.Length > 0 ? unitText : L.T("non collegata", "not connected");
            _stUnit.Accent = linked && _status != null && !_status.IsEntryEvo ? Theme.Warn : linked || _disc != null ? Theme.Good : Theme.Dim;
            if (linked)
            {
                _stSsh.Value = L.T("collegato a ", "connected to ") + _unit!.Host;
                _stSsh.Accent = Theme.Good;
            }
            else
            {
                _stSsh.Value = _sshOpen ? L.T("aperto, non collegato", "open, not connected") : L.T("non trovato", "not found");
                _stSsh.Accent = _sshOpen ? Theme.Warn : Theme.Dim;
            }
            _stAa.Value = _status != null ? _status.Summary() : L.T("non letto", "not read");
            _stAa.Accent = _status != null && _status.Installed ? (_status.AaRunning ? Theme.Accent : Theme.Good) : Theme.Dim;
            GhRelease? latest = _releases.FirstOrDefault();
            GhRelease? latestRel = _releases.FirstOrDefault(r => !r.Prerelease);
            GhRelease? cpLatest = _cpReleases.FirstOrDefault();
            _stCp.Value = _cpStatus != null ? _cpStatus.Summary() : L.T("non letto", "not read");
            _stCp.Accent = _cpStatus != null && _cpStatus.Installed ? (_cpStatus.Active ? Theme.Accent : Theme.Good) : Theme.Dim;
            _stLatest.Value = latest == null && cpLatest == null ? L.T("non controllato", "not checked")
                : "Android Auto " + (latest == null ? "-" : AaInstaller.TagVersion(latest.Tag) + (latest.Prerelease ? " (pre)" : ""))
                    + (latestRel != null && latestRel != latest ? ", release " + AaInstaller.TagVersion(latestRel.Tag) : "")
                    + "\nCarPlay " + (cpLatest == null ? "-" : AaInstaller.TagVersion(cpLatest.Tag) + (cpLatest.Prerelease ? " (pre)" : ""));
            _stLatest.Accent = latest == null && cpLatest == null ? Theme.Dim : Theme.Accent;
            UpdatePageState();
        }

        /// <summary>Runs work off the UI thread; buttons are disabled until it ends; errors are written in clear.</summary>
        private void RunTask(string title, Action work, bool needsUnit = true, bool popupOnError = true)
        {
            if (_busy)
            {
                return;
            }
            if (needsUnit && (_unit == null || !_unit.Connected))
            {
                Warn(L.T("Prima collega la testata (pagina 1).", "Connect the head unit first (page 1)."));
                return;
            }
            _busy = true;
            foreach (Button b in _actions)
            {
                b.Enabled = false;
            }
            _busyBar.Running = true;
            _stBusy.Text = L.T("In corso: ", "Running: ") + title;
            _stBusy.Visible = true;
            UseWaitCursor = true;
            Log.Section(title);
            Task.Run(() =>
            {
                string? error = null;
                try
                {
                    work();
                    Log.Write("ESITO: " + title + " - " + L.T("completato", "done"));
                }
                catch (StepException ex)
                {
                    error = ex.Message;
                    Log.Write("ERRORE: " + ex.Message);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Log.Write("ERRORE imprevisto: " + ex);
                }
                BeginInvoke(new Action(() =>
                {
                    _busy = false;
                    foreach (Button b in _actions)
                    {
                        b.Enabled = true;
                    }
                    _busyBar.Running = false;
                    _stBusy.Visible = false;
                    UseWaitCursor = false;
                    RefreshState();
                    if (error != null && popupOnError)
                    {
                        MessageBox.Show(this, error, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }));
            });
        }

        private void Warn(string text)
        {
            MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private bool Confirm(string text)
        {
            return MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        /// <summary>Confirmation asked from inside a running task (UI thread).</summary>
        private bool ConfirmFromTask(string text)
        {
            return Ui(() => Confirm(text));
        }

        private void InfoFromTask(string text)
        {
            Ui(() =>
            {
                MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            });
        }

        /// <summary>Asks to type a word, for the bench steps that send routines to the head unit.</summary>
        private bool ConfirmWord(string text, string word)
        {
            using var f = new Form
            {
                Text = AppInfo.Name,
                BackColor = Theme.Back,
                ForeColor = Theme.Text,
                Font = Theme.Body,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ClientSize = new Size(640, 330),
            };
            Theme.DarkTitleBar(f);
            var msg = Theme.Label(text + "\n\n" + L.T("Per confermare scrivi: ", "To confirm type: ") + word);
            msg.MaximumSize = new Size(600, 0);
            msg.Location = new Point(20, 18);
            var box = Theme.TextBox();
            box.Width = 220;
            var boxFrame = new Frame(box) { Location = new Point(20, 226) };
            var ok = Theme.Button(L.T("Conferma", "Confirm"), true);
            ok.Location = new Point(20, 275);
            ok.DialogResult = DialogResult.OK;
            var no = Theme.Button(L.T("Annulla", "Cancel"));
            no.Location = new Point(160, 275);
            no.DialogResult = DialogResult.Cancel;
            f.Controls.AddRange(new Control[] { msg, boxFrame, ok, no });
            f.AcceptButton = ok;
            f.CancelButton = no;
            return f.ShowDialog(this) == DialogResult.OK && box.Text.Trim() == word;
        }

        private static void OpenFolder(string path)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        }

        private T Ui<T>(Func<T> f)
        {
            return InvokeRequired ? (T)Invoke(f) : f();
        }

        /// <summary>Looks for a newer Entry Plus; asks before installing it. Only at the end of a task (one task at a time).</summary>
        private void CheckSelfUpdate(bool userAsked)
        {
            SelfUpdate.Available? up;
            try
            {
                up = SelfUpdate.Check();
            }
            catch (StepException ex)
            {
                Log.Write("Controllo aggiornamenti di Entry Plus non riuscito: " + ex.Message.Split('\n')[0]);
                if (userAsked)
                {
                    throw new StepException(L.T("Controllo aggiornamenti non riuscito (repository " + SelfUpdate.Repo + " non raggiungibile o privato).",
                        "Update check failed (repository " + SelfUpdate.Repo + " not reachable or private)."));
                }
                return;
            }
            if (up == null)
            {
                Log.Write("Entry Plus " + AppInfo.Version + ": nessuna versione piu' nuova pubblicata");
                return;
            }
            Log.Write("Entry Plus " + up.Version + " disponibile (" + up.Release.Published.ToString("yyyy-MM-dd") + ")");
            bool yes = Ui(() => MessageBox.Show(this,
                L.T("E' disponibile Entry Plus ", "Entry Plus ") + up.Version + L.T(" (in uso: ", " is available (running: ") + AppInfo.Version + ").\n\n"
                + (up.Release.Body.Length > 0 ? up.Release.Body + "\n\n" : "")
                + L.T("Scarico, controllo lo SHA-256 e riavvio il programma aggiornato?", "Download, check the SHA-256 and restart the updated program?"),
                AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) == DialogResult.Yes);
            if (!yes)
            {
                Log.Write("Aggiornamento rimandato dall'utente");
                return;
            }
            SelfUpdate.Apply(up);
            BeginInvoke(new Action(Close));
        }

        private void LoadReleases()
        {
            _releases = GitHub.Releases(AaInstaller.Repo);
            GhRelease? latest = _releases.FirstOrDefault();
            GhRelease? latestRel = _releases.FirstOrDefault(r => !r.Prerelease);
            Log.Write("EntryNav2 Android Auto online (" + AaInstaller.Repo + "): " + _releases.Count + " pubblicazioni. Ultima uscita: "
                + (latest != null ? latest.Tag + (latest.Prerelease ? " (pre-release)" : "") + ", " + latest.Published.ToString("yyyy-MM-dd HH:mm") + " UTC" : "-")
                + (latestRel != null && latestRel != latest ? "; ultima release: " + latestRel.Tag + ", " + latestRel.Published.ToString("yyyy-MM-dd HH:mm") + " UTC" : ""));
            // CarPlay's own list: a failure there does not take Android Auto's list away
            try
            {
                _cpReleases = GitHub.Releases(CpInstaller.Repo);
                GhRelease? cp = _cpReleases.FirstOrDefault();
                Log.Write("CarPlay online (" + CpInstaller.Repo + "): " + _cpReleases.Count + " pubblicazioni. Ultima: "
                    + (cp != null ? cp.Tag + (cp.Prerelease ? " (pre-release)" : "") + ", " + cp.Published.ToString("yyyy-MM-dd HH:mm") + " UTC" : "-"));
            }
            catch (Exception ex)
            {
                Log.Write("CarPlay online (" + CpInstaller.Repo + "): elenco non letto: " + ex.Message);
            }
            BeginInvoke(new Action(FillReleaseList));
        }
    }
}
