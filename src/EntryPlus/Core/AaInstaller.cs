using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EntryPlus.Core
{
    /// <summary>What the head unit is and what of EntryNav2 Android Auto it has (read-only).</summary>
    public sealed class UnitStatus
    {
        public Dictionary<string, string> Raw { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        public string Get(string key)
        {
            return Raw.TryGetValue(key, out string? v) ? v.Trim() : "";
        }

        public string Os { get { return Get("uname"); } }
        public string SwVersion { get { return Get("version"); } }
        public bool IsLinux { get { return Os.StartsWith("Linux", StringComparison.Ordinal); } }
        public bool IsQnx { get { return Os.StartsWith("QNX", StringComparison.OrdinalIgnoreCase); } }

        /// <summary>The EntryNav2 (EntryEvo) layout the upstream installation is written for.</summary>
        public bool IsEntryEvo
        {
            get { return IsLinux && Get("ld") == "yes" && Get("hmiro") == "yes" && SwVersion.Length > 0 && Get("hmi").Length > 0; }
        }

        public bool Installed { get { return Get("aad") == "yes" && Get("sup") == "yes" && Get("plugin") == "yes"; } }
        public bool PartlyInstalled { get { return !Installed && (Get("aad") == "yes" || Get("sup") == "yes" || Get("plugin") == "yes"); } }
        public string Running { get { return Get("running"); } }
        public bool AaRunning { get { return Running.Length > 0; } }
        public bool PluginLoaded { get { return int.TryParse(Get("loaded"), out int n) && n > 0; } }
        public bool RootReadOnly { get { return Get("rootopts").Split(',').Contains("ro"); } }
        public string InstalledVersion { get; set; } = "";
        public string Md5 { get { return Get("aadmd5"); } }

        public long FreeKb
        {
            get { return AaInstaller.DfAvailableKb(Get("dfroot")); }
        }

        public HashSet<string> DataFiles
        {
            get { return new HashSet<string>(Get("data").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal); }
        }

        public bool HasWlan
        {
            get { return Get("net").Split(' ').Any(n => n.StartsWith("wlan", StringComparison.Ordinal)); }
        }

        public string Summary()
        {
            if (!Installed)
            {
                return PartlyInstalled ? L.T("installazione incompleta", "incomplete install") : L.T("non installato", "not installed");
            }
            return (InstalledVersion.Length > 0 ? InstalledVersion : L.T("build non riconosciuta", "unknown build"))
                + (AaRunning ? L.T(", in esecuzione", ", running") : "")
                + (PluginLoaded ? "" : L.T(", app iDrive non caricata", ", iDrive app not loaded"));
        }
    }

    /// <summary>Result of the dry-run check (step 2 of the upstream INSTALLATION.md).</summary>
    public sealed class CheckResult
    {
        public bool Md5Ok { get; set; }
        public long FreeKb { get; set; } = -1;
        public List<string> LdProblems { get; } = new List<string>();
        public List<string> Ok { get; } = new List<string>();
        public List<string> Warn { get; } = new List<string>();
        public List<string> Block { get; } = new List<string>();
        public List<string> Info { get; } = new List<string>();

        /// <summary>@block on alps, uuid or spp marked "wireless only": Bluetooth unusable, USB mode still possible (COMPATIBILITE.md).</summary>
        public List<string> WirelessOnly { get; } = new List<string>();
        public bool CompatRan { get; set; }

        public bool UsbOnly
        {
            get { return WirelessOnly.Count > 0; }
        }
        public string SwVersion { get; set; } = "";

        public bool CanInstall
        {
            get { return Md5Ok && FreeKb >= AaInstaller.MinFreeKb && LdProblems.Count == 0 && CompatRan && Block.Count == 0; }
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine(L.T("Software della testata (/etc/version): ", "Head unit software (/etc/version): ") + (SwVersion.Length > 0 ? SwVersion : "-"));
            sb.AppendLine("MD5SUMS " + L.T("sulla testata: ", "on the head unit: ") + (Md5Ok ? "OK" : L.T("NON superato", "FAILED")));
            sb.AppendLine(L.T("Spazio libero in /: ", "Free space in /: ") + (FreeKb >= 0 ? (FreeKb / 1024.0).ToString("0.0") + " MB" : "?")
                + (FreeKb >= AaInstaller.MinFreeKb ? " (OK)" : L.T(" (servono almeno 16 MB)", " (at least 16 MB needed)")));
            sb.AppendLine(L.T("Librerie e funzioni (caricatore della testata): ", "Libraries and functions (head unit loader): ")
                + (LdProblems.Count == 0 ? L.T("tutte presenti", "all present") : LdProblems.Count + L.T(" mancanti", " missing")));
            foreach (string l in LdProblems)
            {
                sb.AppendLine("   " + l);
            }
            sb.AppendLine("aa-supervisor --compat: " + (CompatRan
                ? Ok.Count + " ok, " + Warn.Count + " warn, " + (Block.Count + WirelessOnly.Count) + " block, " + Info.Count + " info"
                : L.T("non eseguito o senza risposta", "not run or no answer")));
            foreach (string l in Block)
            {
                sb.AppendLine("   BLOCK  " + l);
            }
            foreach (string l in WirelessOnly)
            {
                sb.AppendLine("   BLOCK  " + l + L.T("   (solo senza fili)", "   (wireless only)"));
            }
            foreach (string l in Warn)
            {
                sb.AppendLine("   warn   " + l);
            }
            foreach (string l in Info)
            {
                sb.AppendLine("   info   " + l);
            }
            foreach (string l in Ok)
            {
                sb.AppendLine("   ok     " + l);
            }
            sb.AppendLine();
            sb.AppendLine(!CanInstall
                ? L.T("ESITO: NON installare su questa testata.", "RESULT: do NOT install on this head unit.")
                : UsbOnly
                    ? L.T("ESITO: installabile solo in modalita' USB (il Bluetooth di questa testata non e' supportato: niente senza fili).",
                        "RESULT: installable in USB mode only (this head unit's Bluetooth is not supported: no wireless).")
                    : Warn.Count == 0
                        ? L.T("ESITO: compatibile.", "RESULT: compatible.")
                        : L.T("ESITO: installabile, con punti dubbi (warn).", "RESULT: installable, with doubtful points (warn)."));
            return sb.ToString();
        }
    }

    /// <summary>
    /// Install, update, removal and settings of Jiraiya43/EntryNav2-Android-Auto, done exactly as its docs/INSTALLATION.md
    /// and docs/MAINTENANCE.md describe: archive in /tmp (RAM), MD5SUMS, loader check, aa-supervisor --compat, then
    /// / read-write only while the two folders are copied, md5sum -c of what was written. The app never stops Android
    /// Auto itself (it is stopped from its iDrive menu, which gives Bluetooth back to iDrive) and never reboots without
    /// asking.
    /// </summary>
    public static class AaInstaller
    {
        public const string Repo = "Jiraiya43/EntryNav2-Android-Auto";
        public const string DataDir = "/var/local/data/AA";
        public const long MinFreeKb = 16 * 1024;
        private const string PluginsCreatedMarker = DataDir + "/.entry-plus-plugins-created";

        /// <summary>Flag files of /var/local/data/AA (MAINTENANCE.md); present = on.</summary>
        public static readonly string[] Flags = { "autostart", "usb", "entry-direct", "kombi-off", "kombi-single-maneuver", "gps-telephone", "maintenance" };

        // Only commands the upstream INSTALLATION.md / MAINTENANCE.md already use on the car (head, md5sum, pidof, grep,
        // df, ls) plus sh builtins: numbers are taken apart on the PC, not with awk/cut/tr/sed.
        private const string StatusScript = @"
echo ""uname=$(uname -s) $(uname -r) $(uname -m)""
echo ""version=$(head -n 1 /etc/version 2>/dev/null)""
[ -e /lib/ld-linux-armhf.so.3 ] && echo ld=yes
[ -d /opt/hmi/data/ro ] && echo hmiro=yes
[ -d /opt/hmi/data/ro/Plugins ] && echo plugins=yes
[ -f /opt/aa/entry-aad ] && echo aad=yes
[ -f /opt/aa/aa-supervisor ] && echo sup=yes
[ -f /opt/hmi/data/ro/Plugins/EntryAad/libEntryAad.so ] && echo plugin=yes
[ -f /opt/aa/.installed-by-entryaad ] && echo marker=yes
if [ -f /opt/aa/entry-aad ]; then set -- $(md5sum /opt/aa/entry-aad); echo ""aadmd5=$1""; fi
echo running= $(pidof aa-supervisor entry-aad)
set -- $(pidof HmiMain3D)
H=$1
echo ""hmi=$H""
[ -n ""$H"" ] && echo ""loaded=$(grep -c libEntryAad /proc/$H/maps 2>/dev/null)""
echo dfroot= $(df -k / 2>/dev/null)
grep ' / ' /proc/mounts | while read dev mnt fs opts rest; do echo ""rootopts=$opts""; done
echo data= $(ls -A /var/local/data/AA 2>/dev/null)
echo net= $(ls /sys/class/net 2>/dev/null)
";

        private const string CheckScript = @"
D=""$1""
A=""$2""
cd /tmp/entry-plus || { echo EP-ERROR stage; exit 1; }
rm -rf ""$D""
tar -xf ""$A"" || { echo EP-ERROR extract; exit 1; }
cd ""$D"" || { echo EP-ERROR nodir; exit 1; }
if md5sum -c MD5SUMS; then echo EP-MD5 OK; else echo EP-MD5 FAIL; fi
echo ""EP-VERSION $(head -n 1 /etc/version 2>/dev/null)""
echo EP-DF $(df -k / 2>/dev/null)
L=/usr/local/lib:/opt/hmi/lib:/usr/lib:/lib
for f in opt/aa/entry-aad opt/aa/aa-supervisor opt/hmi/data/ro/Plugins/EntryAad/libEntryAad.so; do
    LD_TRACE_LOADED_OBJECTS=1 LD_WARN=yes LD_BIND_NOW=yes LD_LIBRARY_PATH=$L /lib/ld-linux-armhf.so.3 ./$f 2>&1 |
        grep -E 'not found|undefined symbol|not defined in file' | while read l; do echo ""EP-LD $f: $l""; done
done
echo EP-COMPAT-BEGIN
LD_LIBRARY_PATH=$L XDG_RUNTIME_DIR=/run/system/0 WAYLAND_DISPLAY=wayland-0 HOME=/tmp \
    busybox timeout -t 60 ./opt/aa/aa-supervisor --compat
echo ""EP-COMPAT-END $?""
";

        private const string InstallScript = @"
D=/tmp/entry-plus/""$1""
cd ""$D"" || { echo EP-ERROR nodir; exit 1; }
if pidof aa-supervisor entry-aad >/dev/null; then echo EP-ERROR running; exit 1; fi
mkdir -p /var/local/data/AA
if [ ! -d /opt/hmi/data/ro/Plugins ]; then touch /var/local/data/AA/.entry-plus-plugins-created; echo EP-PLUGINS-NEW; fi
mount -o remount,rw / || { echo EP-ERROR remount-rw; exit 1; }
ok=1
mkdir -p /opt/hmi/data/ro/Plugins/EntryAad /opt/aa || ok=0
if [ $ok = 1 ]; then rm -f /opt/hmi/data/ro/Plugins/EntryAad/* /opt/aa/* || ok=0; fi
if [ $ok = 1 ]; then cp opt/hmi/data/ro/Plugins/EntryAad/* /opt/hmi/data/ro/Plugins/EntryAad/ || ok=0; fi
if [ $ok = 1 ]; then cp opt/aa/* /opt/aa/ || ok=0; fi
if [ $ok = 1 ]; then chmod 755 /opt/aa/entry-aad /opt/aa/aa-supervisor /opt/hmi/data/ro/Plugins/EntryAad/libEntryAad.so || ok=0; fi
if [ $ok = 1 ]; then touch /opt/aa/.installed-by-entryaad /opt/hmi/data/ro/Plugins/EntryAad/.installed-by-entryaad || ok=0; fi
sync
mount -o remount,ro / || echo EP-WARN remount-ro
[ $ok = 1 ] || { echo EP-ERROR copy; exit 2; }
cd / && md5sum -c ""$D/MD5SUMS"" || { echo EP-ERROR verify; exit 3; }
echo EP-INSTALLED
";

        private const string RemoveScript = @"
if pidof aa-supervisor entry-aad >/dev/null; then echo EP-ERROR running; exit 1; fi
created=no
[ -f /var/local/data/AA/.entry-plus-plugins-created ] && created=yes
mount -o remount,rw / || { echo EP-ERROR remount-rw; exit 1; }
rm -rf /opt/hmi/data/ro/Plugins/EntryAad /opt/aa
if [ $created = yes ]; then rmdir /opt/hmi/data/ro/Plugins 2>/dev/null && echo EP-PLUGINS-REMOVED; fi
sync
mount -o remount,ro / || echo EP-WARN remount-ro
if [ ""$1"" = purge ]; then rm -rf /var/local/data/AA; echo EP-SETTINGS-REMOVED; else rm -f /var/local/data/AA/.entry-plus-plugins-created; fi
if [ -e /opt/aa ] || [ -e /opt/hmi/data/ro/Plugins/EntryAad ]; then echo EP-ERROR still-there; exit 2; fi
echo EP-REMOVED
";

        // ------------------------------------------------------------------ status

        public static UnitStatus ReadStatus(EntryUnit u, IEnumerable<GhRelease> releases)
        {
            CmdResult r = u.RunScript("status.sh", StatusScript, "", 60);
            var s = new UnitStatus();
            foreach (string line in r.Text.Replace("\r\n", "\n").Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq > 0)
                {
                    s.Raw[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
            }
            if (s.Get("aad") == "yes")
            {
                byte[]? bin = u.Download("/opt/aa/entry-aad");
                if (bin != null)
                {
                    List<string> tokens = AaArchive.VersionTokens(bin);
                    var known = new HashSet<string>(releases.Select(x => TagVersion(x.Tag)), StringComparer.Ordinal);
                    s.InstalledVersion = tokens.FirstOrDefault(t => known.Contains(t)) ?? "";
                    Log.Write("entry-aad installato: md5 " + s.Md5 + ", numeri di versione dentro: " + string.Join(", ", tokens)
                        + (s.InstalledVersion.Length > 0 ? " -> " + s.InstalledVersion : " (nessuno corrisponde a una pubblicazione nota)"));
                }
            }
            return s;
        }

        /// <summary>
        /// "Available" column of  df -k PATH  (BusyBox or GNU), from the whole output joined or not: the last 6 tokens are
        /// filesystem, size, used, available, use%, mount point (a long filesystem name on its own line changes nothing).
        /// -1 if the output is not a df table.
        /// </summary>
        public static long DfAvailableKb(string dfOutput)
        {
            string[] t = dfOutput.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int on = Array.LastIndexOf(t, "on");
            if (on < 0 || t.Length - on - 1 < 5)
            {
                return -1;
            }
            string avail = t[t.Length - 3];
            string pct = t[t.Length - 2];
            return pct.EndsWith("%", StringComparison.Ordinal) && long.TryParse(avail, out long kb) ? kb : -1;
        }

        public static string TagVersion(string tag)
        {
            string t = tag.Trim();
            return t.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? t.Substring(1) : t;
        }

        /// <summary>Release asset of the archive: new name first, then the name used up to 0.12.0-rc.6.</summary>
        public static GhAsset? ArchiveAsset(GhRelease rel)
        {
            string v = TagVersion(rel.Tag);
            return rel.Asset("entrynav2-android-auto-" + v + "-armhf.tar") ?? rel.Asset("entry-aad-" + v + "-armhf.tar")
                ?? rel.Assets.FirstOrDefault(a => a.Name.EndsWith("-armhf.tar", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Downloads a release archive and checks it against GitHub's SHA-256 and the published .sha256 file.</summary>
        public static AaArchive DownloadRelease(GhRelease rel)
        {
            GhAsset? tar = ArchiveAsset(rel);
            if (tar == null)
            {
                throw new StepException(L.T("Questa pubblicazione non ha l'archivio -armhf.tar.", "This release has no -armhf.tar archive."));
            }
            byte[] data = GitHub.DownloadAsset(rel, tar, true);
            string sha = Hash.Sha256(data);
            GhAsset? side = rel.Asset(tar.Name + ".sha256");
            if (side != null)
            {
                string text = Encoding.UTF8.GetString(GitHub.Download(side.Url)).Trim();
                string published = text.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "";
                if (published != sha)
                {
                    throw new StepException(tar.Name + L.T(": SHA-256 diverso da quello del file .sha256 pubblicato (", ": SHA-256 differs from the published .sha256 file (") + published + " / " + sha + ")");
                }
                Log.Write(tar.Name + ": SHA-256 uguale al file " + side.Name + " pubblicato da Jiraiya43");
            }
            else if (tar.Sha256.Length == 0)
            {
                throw new StepException(tar.Name + L.T(": ne' GitHub ne' un file .sha256 danno lo SHA-256: non lo uso.", ": neither GitHub nor a .sha256 file gives its SHA-256: not used."));
            }
            return AaArchive.Parse(tar.Name, data);
        }

        // ------------------------------------------------------------------ checks

        public static void RequireEntryEvo(UnitStatus s)
        {
            if (s.IsQnx)
            {
                throw new StepException(L.T("Questa e' una testata QNX (NBT EVO): Entry Plus e' solo per EntryNav2 / Entry Evo. Per NBT EVO usa NBT Companion.",
                    "This is a QNX head unit (NBT EVO): Entry Plus is for EntryNav2 / Entry Evo only. For NBT EVO use NBT Companion."));
            }
            if (!s.IsEntryEvo)
            {
                throw new StepException(L.T("La testata non ha la struttura di una EntryNav2 / Entry Evo (Linux, /lib/ld-linux-armhf.so.3, /opt/hmi/data/ro, /etc/version, HmiMain3D in esecuzione). Non installo nulla.",
                    "The head unit does not have the layout of an EntryNav2 / Entry Evo (Linux, /lib/ld-linux-armhf.so.3, /opt/hmi/data/ro, /etc/version, HmiMain3D running). Nothing will be installed."));
            }
        }

        public static void RequireStopped(UnitStatus s)
        {
            if (s.AaRunning)
            {
                throw new StepException(L.T("Android Auto e' in esecuzione (processi " + s.Running + "). Fermalo dal suo menu dell'iDrive (Media > Android Auto > Arrêter / Stop) e riprova: cosi' il Bluetooth torna all'iDrive come previsto. L'app non lo ferma da sola.",
                    "Android Auto is running (processes " + s.Running + "). Stop it from its iDrive menu (Media > Android Auto > Arrêter / Stop) and try again: that gives Bluetooth back to iDrive as intended. The app does not stop it by itself."));
            }
        }

        /// <summary>Step 2 of INSTALLATION.md: nothing is written outside /tmp/entry-plus.</summary>
        public static CheckResult Check(EntryUnit u, AaArchive a)
        {
            string tarPath = EntryUnit.Stage + "/" + a.Top + ".tar";
            CmdResult space = u.Run("df -k /tmp", 30);
            long tmpKb = DfAvailableKb(space.Text);
            if (tmpKb >= 0 && tmpKb * 1024 < (long)a.Data.Length * 3)
            {
                throw new StepException(L.T("Poco spazio in /tmp sulla testata: ", "Little space in /tmp on the head unit: ") + tmpKb + " KB");
            }
            u.Upload(a.Data, tarPath);
            CmdResult r = u.RunScript("check.sh", CheckScript, a.Top + " " + tarPath, 150);
            var c = new CheckResult();
            bool inCompat = false;
            foreach (string raw in r.Text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("EP-ERROR", StringComparison.Ordinal))
                {
                    throw new StepException(L.T("Controllo interrotto sulla testata: ", "Check stopped on the head unit: ") + line);
                }
                if (line == "EP-MD5 OK")
                {
                    c.Md5Ok = true;
                }
                else if (line.StartsWith("EP-VERSION ", StringComparison.Ordinal))
                {
                    c.SwVersion = line.Substring(11).Trim();
                }
                else if (line.StartsWith("EP-DF ", StringComparison.Ordinal))
                {
                    c.FreeKb = DfAvailableKb(line.Substring(6));
                }
                else if (line.StartsWith("EP-LD ", StringComparison.Ordinal))
                {
                    c.LdProblems.Add(line.Substring(6));
                }
                else if (line == "EP-COMPAT-BEGIN")
                {
                    inCompat = true;
                }
                else if (line.StartsWith("EP-COMPAT-END", StringComparison.Ordinal))
                {
                    inCompat = false;
                }
                else if (inCompat && line.StartsWith("@", StringComparison.Ordinal))
                {
                    c.CompatRan = true;
                    if (line.StartsWith("@block|", StringComparison.Ordinal))
                    {
                        string rest = line.Substring(7);
                        bool bluetooth = rest.StartsWith("alps|", StringComparison.Ordinal) || rest.StartsWith("uuid|", StringComparison.Ordinal)
                            || rest.StartsWith("spp|", StringComparison.Ordinal);
                        if (bluetooth && rest.Contains("wireless only", StringComparison.Ordinal))
                        {
                            c.WirelessOnly.Add(rest);
                        }
                        else
                        {
                            c.Block.Add(rest);
                        }
                    }
                    else if (line.StartsWith("@info|", StringComparison.Ordinal))
                    {
                        c.Info.Add(line.Substring(6));
                    }
                    else if (line.StartsWith("@warn|", StringComparison.Ordinal))
                    {
                        c.Warn.Add(line.Substring(6));
                    }
                    else if (line.StartsWith("@ok|", StringComparison.Ordinal))
                    {
                        c.Ok.Add(line.Substring(4));
                    }
                    else
                    {
                        // unknown kind of line: treated as blocking, never as fine
                        c.Block.Add(line);
                    }
                }
            }
            Log.Write(c.Report());
            return c;
        }

        // ------------------------------------------------------------------ backup on the PC

        /// <summary>
        /// Before an update: the files of /opt/aa and of the EntryAad plugin are read from the car (md5 checked) and kept
        /// on the PC as an archive in the release layout. At most 2 backups per car are kept.
        /// </summary>
        public static string? BackupInstalled(EntryUnit u, UnitStatus s, string carId)
        {
            if (!s.Installed && !s.PartlyInstalled)
            {
                return null;
            }
            var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string dir in new[] { "/" + AaArchive.AaDir, "/" + AaArchive.PluginDir })
            {
                CmdResult ls = u.Run("ls -1 " + dir + " 2>/dev/null", 30, null, true);
                foreach (string name in ls.Text.Replace("\r\n", "\n").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith(".")))
                {
                    if (!Regex.IsMatch(name, "^[A-Za-z0-9._-]+$"))
                    {
                        Log.Write("Backup: salto il nome non previsto " + dir + "/" + name);
                        continue;
                    }
                    byte[]? data = u.Download(dir + "/" + name);
                    if (data != null)
                    {
                        files[dir.Substring(1) + "/" + name] = data;
                    }
                }
            }
            if (files.Count == 0)
            {
                return null;
            }
            string ver = s.InstalledVersion.Length > 0 ? s.InstalledVersion : "unknown";
            string top = "entrynav2-android-auto-backup-" + ver + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            byte[] tar = AaArchive.Build(top, files);
            string folder = Path.Combine(AppPaths.Backup, SafeName(carId));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, top + ".tar");
            File.WriteAllBytes(path, tar);
            Log.Write("Backup sul PC di quanto c'era sulla testata (" + files.Count + " file): " + path);
            foreach (string old in Directory.GetFiles(folder, "*.tar").OrderByDescending(File.GetLastWriteTimeUtc).Skip(2))
            {
                File.Delete(old);
                Log.Write("Backup piu' vecchio rimosso (se ne tengono 2): " + old);
            }
            return path;
        }

        public static string? LatestBackup(string carId)
        {
            string folder = Path.Combine(AppPaths.Backup, SafeName(carId));
            if (!Directory.Exists(folder))
            {
                return null;
            }
            return Directory.GetFiles(folder, "*.tar").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        }

        public static string SafeName(string s)
        {
            string t = s.Trim().Length > 0 ? s.Trim() : "unknown";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                t = t.Replace(c, '_');
            }
            return t;
        }

        // ------------------------------------------------------------------ install / remove

        /// <summary>Step 3 of INSTALLATION.md, after a passed Check in the same session (archive already in /tmp).</summary>
        public static void Install(EntryUnit u, AaArchive a)
        {
            CmdResult r = u.RunScript("install.sh", InstallScript, a.Top, 180);
            string text = r.Text;
            if (text.Contains("EP-ERROR running"))
            {
                throw new StepException(L.T("Android Auto e' partito nel frattempo: fermalo dal suo menu e riprova. Nulla e' stato scritto.",
                    "Android Auto started in the meantime: stop it from its menu and try again. Nothing was written."));
            }
            if (text.Contains("EP-ERROR remount-rw"))
            {
                throw new StepException(L.T("mount -o remount,rw / non riuscito: nulla e' stato scritto.", "mount -o remount,rw / failed: nothing was written."));
            }
            if (text.Contains("EP-WARN remount-ro"))
            {
                Log.Write("ATTENZIONE: / non e' tornato in sola lettura; torna in sola lettura al riavvio della testata.");
            }
            if (text.Contains("EP-ERROR copy"))
            {
                throw new StepException(L.T("Copia dei file non riuscita (il sistema e' tornato in sola lettura). NON riavviare: usa \"Ripristina precedente\" o reinstalla, poi riavvia.",
                    "File copy failed (the system went back to read-only). Do NOT reboot: use \"Restore previous\" or install again, then reboot."));
            }
            if (text.Contains("EP-ERROR verify") || !text.Contains("EP-INSTALLED"))
            {
                throw new StepException(L.T("La rilettura (md5sum -c) dei file installati NON e' tutta OK. NON riavviare: reinstalla o usa \"Ripristina precedente\".",
                    "The read-back (md5sum -c) of the installed files is NOT all OK. Do NOT reboot: install again or use \"Restore previous\"."));
            }
            Log.Write("OK: installato " + a.Top + " e riletto con md5sum -c (tutti i file OK).");
        }

        public static void Remove(EntryUnit u, bool purgeSettings)
        {
            CmdResult r = u.RunScript("remove.sh", RemoveScript, purgeSettings ? "purge" : "keep", 120);
            string text = r.Text;
            if (text.Contains("EP-ERROR running"))
            {
                throw new StepException(L.T("Android Auto e' in esecuzione: fermalo dal suo menu dell'iDrive e riprova.", "Android Auto is running: stop it from its iDrive menu and try again."));
            }
            if (text.Contains("EP-ERROR remount-rw"))
            {
                throw new StepException(L.T("mount -o remount,rw / non riuscito: nulla e' stato tolto.", "mount -o remount,rw / failed: nothing was removed."));
            }
            if (text.Contains("EP-WARN remount-ro"))
            {
                Log.Write("ATTENZIONE: / non e' tornato in sola lettura; torna in sola lettura al riavvio della testata.");
            }
            if (!text.Contains("EP-REMOVED"))
            {
                throw new StepException(L.T("Rimozione non completa: /opt/aa o il plugin EntryAad sono ancora presenti.", "Removal not complete: /opt/aa or the EntryAad plugin are still there."));
            }
            Log.Write("OK: Android Auto rimosso" + (purgeSettings ? ", impostazioni comprese." : "; impostazioni in /var/local/data/AA tenute."));
        }

        /// <summary>
        /// Reboot: sync over SSH (data written to flash), then ECUReset 11 01 over diagnostics. A plain "reboot" over SSH
        /// stops the services of the EntryNav2 on the bench but does not restart it; 11 01 does (tested on the bench).
        /// </summary>
        public static void Reboot(EntryUnit u, IEnumerable<string> diagHosts)
        {
            Log.Write("Riavvio della testata: sync via SSH, poi ECUReset 11 01 via diagnosi (porta 6801)");
            CmdResult r = u.Run("sync", 60);
            if (!r.Ok)
            {
                throw new StepException(L.T("sync non riuscito, riavvio non inviato: ", "sync failed, reboot not sent: ") + r.All.Trim());
            }
            string host = Hsfz.EcuReset(diagHosts, 0x63);
            Log.Write("11 01 accettato da " + host + ": la testata si riavvia");
        }

        // ------------------------------------------------------------------ settings (MAINTENANCE.md)

        public sealed class Prefs
        {
            public Dictionary<string, bool> Flags { get; } = new Dictionary<string, bool>(StringComparer.Ordinal);
            public string Model { get; set; } = "";
            public string Year { get; set; } = "";
            public List<string> OtherVehicleLines { get; } = new List<string>();
            public bool Guard { get; set; }
            public bool Disabled { get; set; }
            public string UsbContent { get; set; } = "";
        }

        /// <summary>USB mode as in docs/USB.md (touch /var/local/data/AA/usb); a file already there is left as it is.</summary>
        public static void EnableUsb(EntryUnit u)
        {
            var r = u.Run("mkdir -p " + DataDir + " && { [ -e " + DataDir + "/usb ] || touch " + DataDir + "/usb; } && ls " + DataDir + "/usb", 30);
            if (!r.Ok)
            {
                throw new StepException(L.T("File usb non creato: ", "usb file not created: ") + r.All.Trim());
            }
            Log.Write("Modalita' USB attiva: " + DataDir + "/usb");
        }

        public static Prefs ReadPrefs(EntryUnit u)
        {
            var p = new Prefs();
            CmdResult ls = u.Run("ls -A " + DataDir + " 2>/dev/null", 30);
            var present = new HashSet<string>(ls.Text.Split(new[] { '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
            foreach (string f in Flags)
            {
                p.Flags[f] = present.Contains(f);
            }
            p.Guard = present.Contains("app-guard");
            p.Disabled = present.Contains("app.disable");
            if (present.Contains("usb"))
            {
                p.UsbContent = u.Run("cat " + DataDir + "/usb", 20).Text.Trim();
            }
            if (present.Contains("vehicle"))
            {
                foreach (string raw in u.Run("cat " + DataDir + "/vehicle", 20).Text.Replace("\r\n", "\n").Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("model=", StringComparison.Ordinal))
                    {
                        p.Model = line.Substring(6);
                    }
                    else if (line.StartsWith("year=", StringComparison.Ordinal))
                    {
                        p.Year = line.Substring(5);
                    }
                    else if (line.Length > 0)
                    {
                        p.OtherVehicleLines.Add(line);
                    }
                }
            }
            return p;
        }

        public static string? ValidateVehicle(string model, string year)
        {
            if (model.Length > 0 && !Regex.IsMatch(model, "^[A-Za-z0-9 ._-]{1,24}$"))
            {
                return L.T("Modello: al massimo 24 caratteri tra lettere senza accento, cifre, spazio, - . _",
                    "Model: at most 24 characters among unaccented letters, digits, space, - . _");
            }
            if (year.Length > 0 && !Regex.IsMatch(year, "^(19|20)[0-9]{2}$"))
            {
                return L.T("Anno: 4 cifre (es. 2019).", "Year: 4 digits (e.g. 2019).");
            }
            return null;
        }

        /// <summary>Writes the flag files and the vehicle file; everything else in /var/local/data/AA is left as it is.</summary>
        public static void WritePrefs(EntryUnit u, Prefs p)
        {
            string? bad = ValidateVehicle(p.Model, p.Year);
            if (bad != null)
            {
                throw new StepException(bad);
            }
            var cmds = new List<string> { "mkdir -p " + DataDir };
            foreach (KeyValuePair<string, bool> f in p.Flags)
            {
                if (!Flags.Contains(f.Key))
                {
                    continue;
                }
                // a present file is left untouched (the usb file may hold the name of the only port to watch)
                cmds.Add(f.Value ? "[ -e " + DataDir + "/" + f.Key + " ] || touch " + DataDir + "/" + f.Key : "rm -f " + DataDir + "/" + f.Key);
            }
            var lines = new List<string>();
            if (p.Model.Length > 0)
            {
                lines.Add("model=" + p.Model);
            }
            if (p.Year.Length > 0)
            {
                lines.Add("year=" + p.Year);
            }
            lines.AddRange(p.OtherVehicleLines);
            CmdResult r = u.Run(string.Join(" && ", cmds), 30);
            if (!r.Ok)
            {
                throw new StepException(L.T("Scrittura delle impostazioni non riuscita: ", "Writing the settings failed: ") + r.All.Trim());
            }
            if (lines.Count > 0)
            {
                u.UploadText(string.Join("\n", lines) + "\n", EntryUnit.Stage + "/vehicle");
                CmdResult v = u.Run("cp " + EntryUnit.Stage + "/vehicle " + DataDir + "/vehicle && rm -f " + EntryUnit.Stage + "/vehicle", 30);
                if (!v.Ok)
                {
                    throw new StepException(L.T("Scrittura del file vehicle non riuscita.", "Writing the vehicle file failed."));
                }
            }
            else
            {
                u.Run("rm -f " + DataDir + "/vehicle", 30);
            }
            Log.Write("OK: impostazioni scritte in " + DataDir + " (valgono al prossimo avvio di Android Auto dal suo menu).");
        }

        public static void ResetGuard(EntryUnit u)
        {
            CmdResult r = u.Run("rm -f " + DataDir + "/app.disable " + DataDir + "/app-guard", 30);
            if (!r.Ok)
            {
                throw new StepException(r.All.Trim());
            }
            Log.Write("OK: app.disable e app-guard tolti; l'app dell'iDrive riparte al prossimo riavvio della testata.");
        }

        public static void SetLogging(EntryUnit u, bool on)
        {
            CmdResult r = on
                ? u.Run("mkdir -p " + DataDir + " && touch " + DataDir + "/maintenance", 30)
                : u.Run("rm -f " + DataDir + "/maintenance " + DataDir + "/app.log " + DataDir + "/app.old.log /tmp/entry-aa-service.log", 30);
            if (!r.Ok)
            {
                throw new StepException(r.All.Trim());
            }
            Log.Write(on ? "OK: log attivati (file maintenance). Riprodurre il problema, poi creare lo ZIP di diagnostica."
                : "OK: log disattivati e cancellati (maintenance, app.log, app.old.log, entry-aa-service.log).");
        }
    }
}
