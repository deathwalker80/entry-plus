using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace EntryPlus.Core
{
    /// <summary>What of the wired CarPlay the head unit has (read-only).</summary>
    public sealed class CpStatus
    {
        public bool Installed { get; set; }
        public bool Partly { get; set; }
        public bool Active { get; set; }
        public bool Menu { get; set; }        // the "Apple CarPlay" row of the Media menu (iDrive plugin EntryCarPlayDW)
        public bool MenuOff { get; set; }     // its crash guard turned it off (app.disable)
        public bool Hud { get; set; }         // the HUD arrows on: their program there and the file hud
        public string Version { get; set; } = "";
        public string Oem { get; set; } = "";

        public string Summary()
        {
            if (!Installed)
            {
                return Partly ? L.T("installazione incompleta", "incomplete install") : L.T("non installato", "not installed");
            }
            return (Version.Length > 0 ? Version : L.T("versione non indicata", "version not given")) + (Active ? L.T(", acceso", ", running") : L.T(", spento", ", stopped"))
                + (Menu ? (MenuOff ? L.T(", voce Media spenta dalla sua guardia", ", Media row off by its guard") : L.T(", voce Media", ", Media row"))
                    : L.T(", senza voce Media", ", no Media row"))
                + (Hud ? L.T(", frecce HUD", ", HUD arrows") : "")
                + (Oem.Length > 0 ? L.T(", marca ", ", brand ") + Oem.ToUpperInvariant() : "");
        }
    }

    /// <summary>
    /// A release archive of deathwalker80/entry-carplay (entry-carplay-VERSION-armhf.tar, from 0.1.15): one top folder,
    /// the program, its supervisor and service, the iDrive plugin of the Media menu's "Apple CarPlay" row, at the paths
    /// they take on the head unit, MD5SUMS of them, VERSION, licences and notices. Checked on the PC before anything
    /// reaches the car: layout, MD5SUMS, the receiver and the plugin ARM 32-bit ELF, nothing else on the unit's paths.
    /// From 0.1.17 also the HUD arrows' program (a separate program, PolyForm Noncommercial, NOTICE-HUD.md), checked the
    /// same way when it is there; it runs only with the HUD box ticked.
    /// </summary>
    public sealed class CpArchive
    {
        public const string ProgramPath = "opt/entry-carplay/entry_carplay";
        public const string SupervisorPath = "opt/entry-carplay/entry-carplay-supervisor";
        public const string UnitPath = "etc/systemd/system/entry-carplay.service";
        public const string PluginPath = "opt/hmi/data/ro/Plugins/EntryCarPlayDW";
        public const string PluginLib = PluginPath + "/libEntryCarPlayDW.so";
        public static readonly string[] PluginFiles =
        {
            "libEntryCarPlayDW.so", "EntryCarPlayDW.manifest", "EntryCarPlayDW.xml", "EntryCarPlayDW_ALL_Texts.zip", "EntryCarPlayDW_ALL_Images.zip",
        };
        public static readonly string[] Payload = new[] { ProgramPath, SupervisorPath, UnitPath }.Concat(PluginFiles.Select(f => PluginPath + "/" + f)).ToArray();
        public const string HudPath = "opt/entry-carplay/entryevo-guidance-forwarder";   // from 0.1.17, optional
        private static readonly string[] Extras = { "MD5SUMS", "VERSION", "LICENSE-GPL-3.0.txt", "LICENSE-PolyForm-Noncommercial.md", "NOTICE.md", "NOTICE-HUD.md" };

        public string FileName { get; private set; } = "";
        public string Top { get; private set; } = "";
        public string Version { get; private set; } = "";
        public Dictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public bool HasHud => Files.ContainsKey(HudPath);

        /// <param name="requireArm">false only for the simulated head unit's tests, whose fake receiver is a script.</param>
        public static CpArchive Parse(string fileName, byte[] tar, bool requireArm = true)
        {
            var a = new CpArchive { FileName = fileName };
            var all = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            try
            {
                using var reader = new TarReader(new MemoryStream(tar));
                TarEntry? e;
                while ((e = reader.GetNextEntry()) != null)
                {
                    string name = e.Name.Replace('\\', '/').TrimEnd('/');
                    if (name.StartsWith("/", StringComparison.Ordinal) || name.Split('/').Any(x => x == ".." || x == "."))
                    {
                        throw new StepException(L.T("Archivio di CarPlay rifiutato: percorso non valido ", "CarPlay archive refused: invalid path ") + name);
                    }
                    if (e.EntryType == TarEntryType.Directory)
                    {
                        continue;
                    }
                    if (e.EntryType != TarEntryType.RegularFile && e.EntryType != TarEntryType.V7RegularFile)
                    {
                        throw new StepException(L.T("Archivio di CarPlay rifiutato: elemento non regolare ", "CarPlay archive refused: non-regular entry ") + name);
                    }
                    int slash = name.IndexOf('/');
                    string top = slash < 0 ? "" : name.Substring(0, slash);
                    if (top.Length == 0 || (a.Top.Length > 0 && top != a.Top))
                    {
                        throw new StepException(L.T("Archivio di CarPlay rifiutato: piu' cartelle principali", "CarPlay archive refused: more than one top folder"));
                    }
                    a.Top = top;
                    using var m = new MemoryStream();
                    e.DataStream?.CopyTo(m);
                    all[name.Substring(slash + 1)] = m.ToArray();
                }
            }
            catch (StepException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new StepException(L.T("Archivio di CarPlay non leggibile: ", "CarPlay archive not readable: ") + ex.Message);
            }
            foreach (string f in all.Keys)
            {
                if (!Payload.Contains(f) && f != HudPath && !Extras.Contains(f))
                {
                    throw new StepException(L.T("Archivio di CarPlay rifiutato: file inatteso ", "CarPlay archive refused: unexpected file ") + f);
                }
            }
            if (!all.ContainsKey(PluginLib))
            {
                throw new StepException(L.T("Archivio di CarPlay senza la voce del menu Media (versioni prima della 0.1.15): scegli la 0.1.15 o successiva.",
                    "CarPlay archive without the Media menu row (versions before 0.1.15): choose 0.1.15 or later."));
            }
            foreach (string f in Payload.Concat(new[] { "MD5SUMS", "VERSION" }))
            {
                if (!all.ContainsKey(f))
                {
                    throw new StepException(L.T("Archivio di CarPlay incompleto: manca ", "CarPlay archive incomplete: missing ") + f);
                }
            }
            Dictionary<string, string> sums = AaArchive.ParseMd5Sums(Encoding.UTF8.GetString(all["MD5SUMS"]));
            foreach (string f in Payload.Concat(all.ContainsKey(HudPath) ? new[] { HudPath } : new string[0]))
            {
                if (!sums.TryGetValue(f, out string? md5) || md5 != Hash.Md5(all[f]))
                {
                    throw new StepException(L.T("Archivio di CarPlay rifiutato: MD5 diverso da MD5SUMS per ", "CarPlay archive refused: MD5 differs from MD5SUMS for ") + f);
                }
                a.Files[f] = all[f];
            }
            if (requireArm && !AaArchive.IsArm32Elf(all[ProgramPath]))
            {
                throw new StepException(L.T("Archivio di CarPlay rifiutato: il ricevitore non e' un programma ARM a 32 bit", "CarPlay archive refused: the receiver is not an ARM 32-bit program"));
            }
            if (requireArm && !AaArchive.IsArm32Elf(all[PluginLib]))
            {
                throw new StepException(L.T("Archivio di CarPlay rifiutato: il plugin del menu non e' una libreria ARM a 32 bit", "CarPlay archive refused: the menu plugin is not an ARM 32-bit library"));
            }
            if (requireArm && all.ContainsKey(HudPath) && !AaArchive.IsArm32Elf(all[HudPath]))
            {
                throw new StepException(L.T("Archivio di CarPlay rifiutato: il programma delle frecce HUD non e' un programma ARM a 32 bit",
                    "CarPlay archive refused: the HUD arrows' program is not an ARM 32-bit program"));
            }
            a.Version = Encoding.UTF8.GetString(all["VERSION"]).Trim();
            if (a.Version.Length == 0 || a.Version.Length > 32 || a.Version.Any(c => !(char.IsLetterOrDigit(c) || c == '.' || c == '-')))
            {
                throw new StepException(L.T("Archivio di CarPlay rifiutato: VERSION non valido", "CarPlay archive refused: invalid VERSION"));
            }
            return a;
        }
    }

    /// <summary>
    /// The wired CarPlay of the EntryEvo (entry_carplay, GPL-3.0-only, DeathWalkeR, a port of Valentin Radu's
    /// nbt_carplay), from the releases of deathwalker80/entry-carplay; beta. Installed as Entry CarPlay Test installs it
    /// on Lino's bench: /opt/entry-carplay (the program and its supervisor), entry-carplay.service in /etc/systemd/system
    /// wanted by multi-user.target, the "Apple CarPlay" row of the Media menu (iDrive plugin EntryCarPlayDW, with its own
    /// crash guard), its data in /var/local/data/EntryCarPlay (pairing, brand and screen coding read by the plugin, last
    /// logs); / writable only while the files are copied. CarPlay starts by itself when an iPhone is plugged in. No
    /// factory file is changed. Not on units with Wi-Fi (factory CarPlay possible there: not tried), nor next to another
    /// CarPlay (oguzkarcan's EntryNav2-CarPlay).
    /// </summary>
    public static class CpInstaller
    {
        public const string Repo = "deathwalker80/entry-carplay";
        public const string Dir = "/opt/entry-carplay";
        public const string Program = Dir + "/entry_carplay";
        public const string Supervisor = Dir + "/entry-carplay-supervisor";
        public const string HudProgram = Dir + "/entryevo-guidance-forwarder";   // the HUD arrows (from 0.1.17)
        public const string Mark = Dir + "/.installed-by-entry-carplay";
        public const string VersionFile = Dir + "/VERSION";
        public const string UnitFile = "/etc/systemd/system/entry-carplay.service";
        public const string WantsLink = "/etc/systemd/system/multi-user.target.wants/entry-carplay.service";
        public const string Service = "entry-carplay.service";
        public const string DataDir = "/var/local/data/EntryCarPlay";
        public const string HudFlag = DataDir + "/hud";   // the supervisor runs the HUD arrows only with it
        public const string RamLogs = "/tmp/entry-carplay";
        public const long MinFreeKb = 4 * 1024;
        public const string Plugins = "/opt/hmi/data/ro/Plugins";
        public const string Plugin = Plugins + "/EntryCarPlayDW";
        // oguzkarcan's EntryNav2-CarPlay has Plugins/EntryCarPlay; Entry CarPlay Test 0.1.2 put ours there too: taken
        // away only when our mark is in it
        public const string PluginOld = Plugins + "/EntryCarPlay";
        public const string PluginMark = ".installed-by-entry-carplay";
        public const string PluginsCreated = DataDir + "/.plugins-created";
        private const int HmiUpSec = 120;      // iDrive back after the reboot
        private const int HmiSteadySec = 30;   // the same HmiMain3D for so long: not restarted again and again

        /// <summary>Images inside the exe (the original Android Auto icon of the Media menu).</summary>
        public static byte[] Resource(string name)
        {
            using Stream? s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (s == null)
            {
                throw new StepException(L.T("Risorsa mancante nell'exe: ", "Resource missing in the exe: ") + name);
            }
            using var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }

        public static CpStatus ReadStatus(EntryUnit u)
        {
            CmdResult r = u.Run("[ -f " + Mark + " ] && echo MARK; [ -f " + Program + " ] && echo PROGRAM; [ -f " + UnitFile + " ] && echo UNIT; "
                + "[ -L " + WantsLink + " ] && echo LINK; [ -f " + Plugin + "/libEntryCarPlayDW.so ] && echo MENU; [ -f " + DataDir + "/app.disable ] && echo MENUOFF; "
                + "[ -f " + HudFlag + " ] && [ -x " + HudProgram + " ] && echo HUD; "
                + "echo \"STATE $(systemctl is-active " + Service + " 2>/dev/null)\"; "
                + "echo \"OEM $(cat " + DataDir + "/oem 2>/dev/null)\"; echo \"VERSION $(cat " + VersionFile + " 2>/dev/null)\"; true", 30, null, true);
            string t = r.Text.Replace("\r", "");
            var s = new CpStatus();
            bool mark = t.Contains("MARK\n"), prog = t.Contains("PROGRAM\n"), unit = t.Contains("UNIT\n"), link = t.Contains("LINK\n");
            s.Installed = mark && prog && unit && link;
            s.Partly = !s.Installed && (mark || prog || unit || link || t.Contains("MENU\n"));
            s.Active = t.Contains("STATE active\n");
            s.Menu = t.Contains("MENU\n");
            s.MenuOff = t.Contains("MENUOFF\n");
            s.Hud = t.Contains("HUD\n");
            foreach (string line in t.Split('\n'))
            {
                if (line.StartsWith("OEM ", StringComparison.Ordinal))
                {
                    s.Oem = line.Substring(4).Trim();
                }
                if (line.StartsWith("VERSION ", StringComparison.Ordinal))
                {
                    s.Version = line.Substring(8).Trim();
                }
            }
            return s;
        }

        public static GhAsset? ArchiveAsset(GhRelease rel)
        {
            return rel.Asset("entry-carplay-" + AaInstaller.TagVersion(rel.Tag) + "-armhf.tar")
                ?? rel.Assets.FirstOrDefault(a => a.Name.EndsWith("-armhf.tar", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Downloads a release archive and checks it against GitHub's SHA-256 and the published .sha256 file.</summary>
        public static CpArchive DownloadRelease(GhRelease rel)
        {
            GhAsset? tar = ArchiveAsset(rel);
            if (tar == null)
            {
                throw new StepException(L.T("Questa versione di CarPlay non ha l'archivio -armhf.tar.", "This CarPlay version has no -armhf.tar archive."));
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
                Log.Write(tar.Name + ": SHA-256 uguale al file " + side.Name + " pubblicato");
            }
            else if (tar.Sha256.Length == 0)
            {
                throw new StepException(tar.Name + L.T(": ne' GitHub ne' un file .sha256 danno lo SHA-256: non lo uso.", ": neither GitHub nor a .sha256 file gives its SHA-256: not used."));
            }
            return CpArchive.Parse(tar.Name, data);
        }

        /// <summary>
        /// Nothing written: no Wi-Fi (beta: tried on units without it only), no other CarPlay, free space, the program
        /// run from /tmp (does it start on this unit?) and the Apple authentication chip it needs (i2c-0, 0x10).
        /// </summary>
        public static void Check(EntryUnit u, CpArchive a, long freeKb, bool hasWlan)
        {
            if (hasWlan)
            {
                throw new StepException(L.T("Questa testata ha il Wi-Fi: CarPlay (beta) per ora si installa solo sulle EntryEvo senza Wi-Fi. "
                    + "Con il Wi-Fi c'e' il CarPlay di fabbrica (attivabile con l'FSC) e il nostro non e' ancora provato accanto a lui: non installato.",
                    "This head unit has Wi-Fi: CarPlay (beta) is installed for now only on EntryEvo units without Wi-Fi. "
                    + "With Wi-Fi there is the factory CarPlay (enabled with the FSC) and ours is not tried next to it yet: not installed."));
            }
            // another CarPlay (oguzkarcan's EntryNav2-CarPlay: Plugins/EntryCarPlay without our mark, his files in
            // /opt/carplay and /var/local/data/CarPlay, carplayd): the two would fight over the iPhone. Nothing of it is
            // touched. /var/local/data/CarPlay by itself is not his: the firmware has it, empty.
            CmdResult o = u.Run("[ -d " + PluginOld + " ] && [ ! -f " + PluginOld + "/" + PluginMark + " ] && echo \"OTHER " + PluginOld + "\"; "
                + "for f in /opt/carplay/carplayd /opt/carplay/.installed-by-entrycarplay /var/local/data/CarPlay/.install-backup /var/local/data/CarPlay/carplay.conf; do "
                + "[ -e $f ] && echo \"OTHER $f\"; done; [ -n \"$(pidof carplayd)\" ] && echo 'OTHER carplayd'; true", 30, null, true);
            var others = o.Text.Replace("\r", "").Split('\n').Where(l => l.StartsWith("OTHER ", StringComparison.Ordinal)).Select(l => l.Substring(6)).ToList();
            if (others.Count > 0)
            {
                throw new StepException(L.T("Sulla testata c'e' gia' un altro CarPlay (EntryNav2-CarPlay di oguzkarcan: ", "The head unit already has another CarPlay (oguzkarcan's EntryNav2-CarPlay: ")
                    + string.Join(", ", others) + L.T("): i due si contenderebbero l'iPhone. Non installato e il suo non e' toccato: va tolto prima con il suo uninstall.sh.",
                    "): the two would fight over the iPhone. Not installed and his is not touched: remove it first with its uninstall.sh."));
            }
            if (freeKb >= 0 && freeKb < MinFreeKb)
            {
                throw new StepException(L.T("Meno di 4 MB liberi in / sulla testata: CarPlay non installato.", "Less than 4 MB free in / on the head unit: CarPlay not installed."));
            }
            u.Upload(a.Files[CpArchive.ProgramPath], EntryUnit.Stage + "/entry_carplay");
            CmdResult r = u.Run("chmod 755 " + EntryUnit.Stage + "/entry_carplay && LD_LIBRARY_PATH=/usr/lib:/usr/local/lib " + EntryUnit.Stage
                + "/entry_carplay --stop-after acp --acp-bus 0 --acp-addr 0x10 --state " + EntryUnit.Stage + "/cp-state 2>&1", 90);
            Log.Write(r.All.Trim());
            if (!r.Text.Contains("the chip answers"))
            {
                throw new StepException(L.T("Il chip Apple della testata non risponde (i2c-0, 0x10): CarPlay non partirebbe, non installato.",
                    "The head unit's Apple chip does not answer (i2c-0, 0x10): CarPlay would not start, not installed."));
            }
            Log.Write("CarPlay: il chip Apple risponde.");
        }

        /// <summary>
        /// The files copied with / writable only for the copy (read-only again whatever happened), then read back by md5.
        /// The brand (car icon) and the screen's coding are written by the plugin from iDrive's coding at each start;
        /// until then the brand stays as it was, BMW when there was none. The plugin's crash guard and app.disable of an
        /// earlier install are taken away: a new install starts it again. hud: the HUD arrows on (the file hud, the
        /// supervisor runs their program); off, or an archive without them (before 0.1.17), takes the file away.
        /// </summary>
        public static void Install(EntryUnit u, CpArchive a, bool hud)
        {
            string s = EntryUnit.Stage;
            bool withHud = hud && a.HasHud;
            u.Upload(a.Files[CpArchive.ProgramPath], s + "/entry_carplay");
            if (a.HasHud)
            {
                u.Upload(a.Files[CpArchive.HudPath], s + "/entryevo-guidance-forwarder");
            }
            u.Upload(a.Files[CpArchive.SupervisorPath], s + "/entry-carplay-supervisor");
            u.Upload(a.Files[CpArchive.UnitPath], s + "/entry-carplay.service");
            u.UploadText(a.Version + "\n", s + "/VERSION");
            CmdResult m = u.Run("rm -rf " + s + "/menu && mkdir -p " + s + "/menu && echo CP-STAGE-OK", 30, null, true);
            if (!m.Text.Contains("CP-STAGE-OK"))
            {
                throw new StepException(L.T("Cartella temporanea non creata sulla testata: ", "Temporary folder not created on the head unit: ") + m.All.Trim());
            }
            foreach (string f in CpArchive.PluginFiles)
            {
                u.Upload(a.Files[CpArchive.PluginPath + "/" + f], s + "/menu/" + f);
            }
            CmdResult r = u.Run("[ -f " + UnitFile + " ] && systemctl stop " + Service + "; "
                + "mkdir -p " + DataDir + "; [ -d " + Plugins + " ] || touch " + PluginsCreated + "; "
                + "mount -o remount,rw / || { echo CP-ERROR remount-rw; exit 1; }; ok=1; "
                + "mkdir -p " + Dir + " /etc/systemd/system/multi-user.target.wants || ok=0; "
                + "rm -f " + Program + " " + Supervisor + " " + VersionFile + " " + HudProgram + "; "
                + "cp " + s + "/entry_carplay " + s + "/entry-carplay-supervisor " + s + "/VERSION " + Dir + "/ || ok=0; "
                + "chmod 755 " + Program + " " + Supervisor + " || ok=0; "
                + (a.HasHud ? "cp " + s + "/entryevo-guidance-forwarder " + HudProgram + " && chmod 755 " + HudProgram + " || ok=0; " : "")
                + "cp " + s + "/entry-carplay.service " + UnitFile + " && chmod 644 " + UnitFile + " || ok=0; "
                + "rm -f " + WantsLink + "; ln -s " + UnitFile + " " + WantsLink + " || ok=0; "
                + "touch " + Mark + " || ok=0; "
                + "if [ -f " + PluginOld + "/" + PluginMark + " ]; then rm -rf " + PluginOld + " || ok=0; fi; "
                + "mkdir -p " + Plugin + " || ok=0; "
                + "if [ $ok = 1 ]; then rm -f " + Plugin + "/* && cp " + s + "/menu/* " + Plugin + "/ || ok=0; fi; "
                + "if [ $ok = 1 ]; then chmod 755 " + Plugin + "/libEntryCarPlayDW.so && chmod 644 " + Plugin + "/EntryCarPlayDW.* " + Plugin + "/*.zip "
                + "&& touch " + Plugin + "/" + PluginMark + " || ok=0; fi; sync; "
                + "mount -o remount,ro / || echo CP-WARN remount-ro; "
                + "if [ $ok = 1 ]; then echo CP-COPIED; else " + RemoveFilesScript() + "; " + MenuRemoveScript() + "; echo CP-ERROR copy; fi", 180);
            Log.Write(r.All.Trim());
            if (r.Text.Contains("CP-ERROR remount-rw"))
            {
                throw new StepException(L.T("mount -o remount,rw / non riuscito: CarPlay non installato.", "mount -o remount,rw / failed: CarPlay not installed."));
            }
            if (!r.Text.Contains("CP-COPIED"))
            {
                throw new StepException(L.T("Copia di CarPlay non riuscita: tolto quello che era stato copiato.", "CarPlay copy failed: what had been copied was taken away."));
            }
            if (r.Text.Contains("CP-WARN remount-ro"))
            {
                Log.Write("ATTENZIONE: / non e' tornato in sola lettura; torna in sola lettura al riavvio della testata.");
            }
            CmdResult d = u.Run("mkdir -p " + DataDir + "/state " + DataDir + "/logs && { [ -s " + DataDir + "/oem ] || echo bmw > " + DataDir + "/oem; } && "
                + "rm -f " + DataDir + "/app.disable " + DataDir + "/app-guard && " + (withHud ? "touch " : "rm -f ") + HudFlag
                + " && sync && systemctl daemon-reload; echo CP-DATA-OK", 60);
            if (!d.Text.Contains("CP-DATA-OK"))
            {
                throw new StepException(L.T("Dati di CarPlay non scritti: ", "CarPlay data not written: ") + d.All.Trim());
            }
            var check = new List<(string path, string file)> { (Program, CpArchive.ProgramPath), (Supervisor, CpArchive.SupervisorPath), (UnitFile, CpArchive.UnitPath) };
            check.AddRange(CpArchive.PluginFiles.Select(f => (Plugin + "/" + f, CpArchive.PluginPath + "/" + f)));
            if (a.HasHud)
            {
                check.Add((HudProgram, CpArchive.HudPath));
            }
            foreach ((string path, string file) in check)
            {
                if (u.Md5(path) != Hash.Md5(a.Files[file]))
                {
                    u.Run(RemoveFilesScript() + "; " + MenuRemoveScript(), 120);
                    throw new StepException(L.T("Rilettura di CarPlay non OK (", "CarPlay read-back not OK (") + path
                        + L.T("): tolto quello che era stato copiato, NON riavviare prima di aver reinstallato.", "): what had been copied was taken away, do NOT reboot before installing again."));
                }
            }
            Log.Write("OK: CarPlay " + a.Version + " installato e riletto (md5), con la voce Apple CarPlay nel menu Media: dopo il riavvio parte quando colleghi l'iPhone.");
            Log.Write(withHud ? "Frecce di navigazione sull'HUD: accese (" + HudFlag + ")."
                : hud ? "Frecce di navigazione sull'HUD: questa versione di CarPlay non le ha (dalla 0.1.17), restano spente."
                : "Frecce di navigazione sull'HUD: spente.");
        }

        /// <summary>The program's files taken away inside a writable window of their own; the unit's own files are not touched.</summary>
        private static string RemoveFilesScript()
        {
            return "mount -o remount,rw / && { rm -f " + WantsLink + " " + UnitFile + "; rm -rf " + Dir + "; sync; mount -o remount,ro /; }";
        }

        /// <summary>The plugin taken away inside a writable window of its own (also when it was never there); Plugins/ too if we made it.</summary>
        private static string MenuRemoveScript()
        {
            return "created=no; [ -f " + PluginsCreated + " ] && created=yes; old=no; [ -f " + PluginOld + "/" + PluginMark + " ] && old=yes; "
                + "if [ -d " + Plugin + " ] || [ $old = yes ]; then mount -o remount,rw / || { echo CP-ERROR menu-remount-rw; exit 1; }; "
                + "rm -rf " + Plugin + "; [ $old = yes ] && rm -rf " + PluginOld + "; [ $created = yes ] && rmdir " + Plugins + " 2>/dev/null; "
                + "sync; mount -o remount,ro / || echo CP-WARN remount-ro; fi; rm -f " + PluginsCreated + "; echo CP-MENU-REMOVED";
        }

        /// <summary>
        /// After the reboot that follows an install: iDrive (HmiMain3D) running and steady for 30 s within 2 minutes.
        /// Not running, or started again and again: the Media row taken away over SSH (which works without iDrive) and
        /// the unit rebooted; CarPlay itself stays. True when iDrive is steady.
        /// </summary>
        public static bool MenuAfterReboot(EntryUnit u, IEnumerable<string> diagHosts)
        {
            Log.Write("Controllo dopo il riavvio: iDrive deve restare su per " + HmiSteadySec + " s entro " + HmiUpSec + " s, altrimenti tolgo la voce Apple CarPlay.");
            DateTime end = DateTime.Now.AddSeconds(HmiUpSec), since = DateTime.Now;
            string pid = "";
            var pids = new List<string>();
            while (DateTime.Now < end)
            {
                string p = u.Run("pidof HmiMain3D; true", 15, null, true).Text.Trim();
                if (p != pid)
                {
                    pid = p;
                    since = DateTime.Now;
                    if (p.Length > 0)
                    {
                        pids.Add(p);
                    }
                }
                if (pid.Length > 0 && (DateTime.Now - since).TotalSeconds >= HmiSteadySec)
                {
                    string loaded = u.Run("grep -c libEntryCarPlayDW /proc/" + pid.Split(' ')[0] + "/maps 2>/dev/null; true", 15, null, true).Text.Trim();
                    Log.Write("OK: iDrive su e stabile (HmiMain3D " + pid + "), voce Apple CarPlay "
                        + (loaded.Length == 0 || loaded == "0" ? "non caricata (guarda app.log in " + DataDir + ")" : "caricata") + ".");
                    return true;
                }
                Thread.Sleep(3000);
            }
            Log.Write("iDrive non e' rimasto su dopo il riavvio (HmiMain3D: " + (pids.Count == 0 ? "mai partito" : string.Join(", ", pids))
                + "): tolgo la voce Apple CarPlay e riavvio.");
            CmdResult r = u.Run("[ -f " + UnitFile + " ] && systemctl stop " + Service + "; " + MenuRemoveScript(), 120);
            Log.Write(r.All.Trim());
            if (!r.Text.Contains("CP-MENU-REMOVED"))
            {
                throw new StepException(L.T("iDrive non resta su e la voce Apple CarPlay non si e' potuta togliere: ", "iDrive does not stay up and the Apple CarPlay row could not be taken away: ")
                    + r.All.Trim());
            }
            AaInstaller.Reboot(u, diagHosts);
            return false;
        }

        /// <summary>
        /// CarPlay taken away: the service stopped (it gives the iPhone back to the unit), its files, the Media row, its data; and what
        /// a killed run could leave in RAM (the unit's 99-ipod.rules, our udev rules, the touchscreen's firewall rule).
        /// </summary>
        public static void Remove(EntryUnit u)
        {
            CmdResult r = u.Run("[ -f " + UnitFile + " ] && systemctl stop " + Service + "; "
                + "created=no; [ -f " + PluginsCreated + " ] && created=yes; old=no; [ -f " + PluginOld + "/" + PluginMark + " ] && old=yes; "
                + "mount -o remount,rw / || { echo CP-ERROR remount-rw; exit 1; }; "
                + "rm -f " + WantsLink + " " + UnitFile + "; rm -rf " + Dir + " " + Plugin + "; [ $old = yes ] && rm -rf " + PluginOld + "; "
                + "[ $created = yes ] && rmdir " + Plugins + " 2>/dev/null; sync; "
                + "mount -o remount,ro / || echo CP-WARN remount-ro; systemctl daemon-reload; rm -rf " + DataDir + " " + RamLogs + "; "
                + "grep -q ' /etc/udev/rules.d/99-ipod.rules ' /proc/mounts && umount /etc/udev/rules.d/99-ipod.rules; "
                + "rm -f /run/udev/rules.d/10-entry-carplay-hold.rules /run/udev/rules.d/99-zz-entry-carplay-guard.rules /tmp/entry-cp/udev-hold; "
                + "udevadm control --reload-rules; "
                + "command -v iptables >/dev/null && iptables -S INPUT 2>/dev/null | grep -e '--dport 30567 -j DROP' | while read l; do iptables -D ${l#-A }; done; "
                + "[ -e " + Dir + " ] || [ -e " + UnitFile + " ] || [ -e " + Plugin + " ] && echo CP-ERROR still-there || echo CP-REMOVED", 120);
            Log.Write(r.All.Trim());
            if (r.Text.Contains("CP-ERROR remount-rw"))
            {
                throw new StepException(L.T("mount -o remount,rw / non riuscito: CarPlay non rimosso.", "mount -o remount,rw / failed: CarPlay not removed."));
            }
            if (!r.Text.Contains("CP-REMOVED"))
            {
                throw new StepException(L.T("CarPlay non rimosso del tutto: ", "CarPlay not removed completely: ") + r.All.Trim());
            }
        }
    }
}
