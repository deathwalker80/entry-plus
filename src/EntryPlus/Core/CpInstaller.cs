using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Text;

namespace EntryPlus.Core
{
    /// <summary>What of the wired CarPlay the head unit has (read-only).</summary>
    public sealed class CpStatus
    {
        public bool Installed { get; set; }
        public bool Partly { get; set; }
        public bool Active { get; set; }
        public string Version { get; set; } = "";
        public string Oem { get; set; } = "";

        public string Summary()
        {
            if (!Installed)
            {
                return Partly ? L.T("installazione incompleta", "incomplete install") : L.T("non installato", "not installed");
            }
            return (Version.Length > 0 ? Version : L.T("versione non indicata", "version not given")) + (Active ? L.T(", acceso", ", running") : L.T(", spento", ", stopped"))
                + (Oem.Length > 0 ? L.T(", icona ", ", icon ") + Oem.ToUpperInvariant() : "");
        }
    }

    /// <summary>
    /// A release archive of deathwalker80/entry-carplay (entry-carplay-VERSION-armhf.tar): one top folder, the three files
    /// at the paths they take on the head unit, MD5SUMS of them, VERSION, licence and notices. Checked on the PC before
    /// anything reaches the car: layout, MD5SUMS, the receiver an ARM 32-bit ELF program, nothing else on the unit's paths.
    /// </summary>
    public sealed class CpArchive
    {
        public const string ProgramPath = "opt/entry-carplay/entry_carplay";
        public const string SupervisorPath = "opt/entry-carplay/entry-carplay-supervisor";
        public const string UnitPath = "etc/systemd/system/entry-carplay.service";
        public static readonly string[] Payload = { ProgramPath, SupervisorPath, UnitPath };
        private static readonly string[] Extras = { "MD5SUMS", "VERSION", "LICENSE-GPL-3.0.txt", "NOTICE.md" };

        public string FileName { get; private set; } = "";
        public string Top { get; private set; } = "";
        public string Version { get; private set; } = "";
        public Dictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>(StringComparer.Ordinal);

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
                if (!Payload.Contains(f) && !Extras.Contains(f))
                {
                    throw new StepException(L.T("Archivio di CarPlay rifiutato: file inatteso ", "CarPlay archive refused: unexpected file ") + f);
                }
            }
            foreach (string f in Payload.Concat(new[] { "MD5SUMS", "VERSION" }))
            {
                if (!all.ContainsKey(f))
                {
                    throw new StepException(L.T("Archivio di CarPlay incompleto: manca ", "CarPlay archive incomplete: missing ") + f);
                }
            }
            Dictionary<string, string> sums = AaArchive.ParseMd5Sums(Encoding.UTF8.GetString(all["MD5SUMS"]));
            foreach (string f in Payload)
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
    /// nbt_carplay), from the releases of deathwalker80/entry-carplay. Installed as in Entry CarPlay Test:
    /// /opt/entry-carplay (the program and its supervisor), entry-carplay.service in /etc/systemd/system wanted by
    /// multi-user.target, its data in /var/local/data/EntryCarPlay (pairing, car icon, last logs); / writable only while
    /// the files are copied. CarPlay starts by itself when an iPhone is plugged in. No factory file is changed.
    /// </summary>
    public static class CpInstaller
    {
        public const string Repo = "deathwalker80/entry-carplay";
        public const string Dir = "/opt/entry-carplay";
        public const string Program = Dir + "/entry_carplay";
        public const string Supervisor = Dir + "/entry-carplay-supervisor";
        public const string Mark = Dir + "/.installed-by-entry-carplay";
        public const string VersionFile = Dir + "/VERSION";
        public const string UnitFile = "/etc/systemd/system/entry-carplay.service";
        public const string WantsLink = "/etc/systemd/system/multi-user.target.wants/entry-carplay.service";
        public const string Service = "entry-carplay.service";
        public const string DataDir = "/var/local/data/EntryCarPlay";
        public const string RamLogs = "/tmp/entry-carplay";
        public const long MinFreeKb = 4 * 1024;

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
                + "[ -L " + WantsLink + " ] && echo LINK; echo \"STATE $(systemctl is-active " + Service + " 2>/dev/null)\"; "
                + "echo \"OEM $(cat " + DataDir + "/oem 2>/dev/null)\"; echo \"VERSION $(cat " + VersionFile + " 2>/dev/null)\"; true", 30, null, true);
            string t = r.Text.Replace("\r", "");
            var s = new CpStatus();
            bool mark = t.Contains("MARK\n"), prog = t.Contains("PROGRAM\n"), unit = t.Contains("UNIT\n"), link = t.Contains("LINK\n");
            s.Installed = mark && prog && unit && link;
            s.Partly = !s.Installed && (mark || prog || unit || link);
            s.Active = t.Contains("STATE active\n");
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
        /// Nothing written: free space, the program run from /tmp (does it start on this unit?) and the Apple
        /// authentication chip it needs (i2c-0, 0x10, as on the EntryEvo bench).
        /// </summary>
        public static void Check(EntryUnit u, CpArchive a, long freeKb)
        {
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

        public static void Install(EntryUnit u, CpArchive a, string oem)
        {
            u.Upload(a.Files[CpArchive.ProgramPath], EntryUnit.Stage + "/entry_carplay");
            u.Upload(a.Files[CpArchive.SupervisorPath], EntryUnit.Stage + "/entry-carplay-supervisor");
            u.Upload(a.Files[CpArchive.UnitPath], EntryUnit.Stage + "/entry-carplay.service");
            u.UploadText(a.Version + "\n", EntryUnit.Stage + "/VERSION");
            string s = EntryUnit.Stage;
            CmdResult r = u.Run("[ -f " + UnitFile + " ] && systemctl stop " + Service + "; "
                + "mount -o remount,rw / || { echo CP-ERROR remount-rw; exit 1; }; ok=1; "
                + "mkdir -p " + Dir + " /etc/systemd/system/multi-user.target.wants || ok=0; "
                + "rm -f " + Program + " " + Supervisor + " " + VersionFile + "; "
                + "cp " + s + "/entry_carplay " + s + "/entry-carplay-supervisor " + s + "/VERSION " + Dir + "/ || ok=0; "
                + "chmod 755 " + Program + " " + Supervisor + " || ok=0; "
                + "cp " + s + "/entry-carplay.service " + UnitFile + " && chmod 644 " + UnitFile + " || ok=0; "
                + "rm -f " + WantsLink + "; ln -s " + UnitFile + " " + WantsLink + " || ok=0; "
                + "touch " + Mark + " || ok=0; sync; "
                + "mount -o remount,ro / || echo CP-WARN remount-ro; "
                + "if [ $ok = 1 ]; then echo CP-COPIED; else " + RemoveFilesScript() + "; echo CP-ERROR copy; fi", 180);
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
            CmdResult d = u.Run("mkdir -p " + DataDir + "/state " + DataDir + "/logs && echo " + (oem == "mini" ? "mini" : "bmw") + " > " + DataDir + "/oem && sync && "
                + "systemctl daemon-reload; echo CP-DATA-OK", 60);
            if (!d.Text.Contains("CP-DATA-OK"))
            {
                throw new StepException(L.T("Dati di CarPlay non scritti: ", "CarPlay data not written: ") + d.All.Trim());
            }
            foreach ((string path, string file) in new[] { (Program, CpArchive.ProgramPath), (Supervisor, CpArchive.SupervisorPath), (UnitFile, CpArchive.UnitPath) })
            {
                if (u.Md5(path) != Hash.Md5(a.Files[file]))
                {
                    throw new StepException(L.T("Rilettura di CarPlay non OK: ", "CarPlay read-back not OK: ") + path);
                }
            }
            Log.Write("OK: CarPlay " + a.Version + " installato e riletto (md5): parte con la testata, appena colleghi l'iPhone.");
        }

        /// <summary>The files taken away (the caller makes / writable); the unit's own files are not touched.</summary>
        private static string RemoveFilesScript()
        {
            return "mount -o remount,rw / && { rm -f " + WantsLink + " " + UnitFile + "; rm -rf " + Dir + "; sync; mount -o remount,ro /; }";
        }

        /// <summary>
        /// CarPlay taken away: the service stopped (it gives the iPhone back to the unit), its files, its data; and what
        /// a killed run could leave in RAM (the unit's 99-ipod.rules, our udev rules, the touchscreen's firewall rule).
        /// </summary>
        public static void Remove(EntryUnit u)
        {
            CmdResult r = u.Run("[ -f " + UnitFile + " ] && systemctl stop " + Service + "; "
                + "mount -o remount,rw / || { echo CP-ERROR remount-rw; exit 1; }; "
                + "rm -f " + WantsLink + " " + UnitFile + "; rm -rf " + Dir + "; sync; "
                + "mount -o remount,ro / || echo CP-WARN remount-ro; systemctl daemon-reload; rm -rf " + DataDir + " " + RamLogs + "; "
                + "grep -q ' /etc/udev/rules.d/99-ipod.rules ' /proc/mounts && umount /etc/udev/rules.d/99-ipod.rules; "
                + "rm -f /run/udev/rules.d/10-entry-carplay-hold.rules /run/udev/rules.d/99-zz-entry-carplay-guard.rules /tmp/entry-cp/udev-hold; "
                + "udevadm control --reload-rules; "
                + "command -v iptables >/dev/null && iptables -S INPUT 2>/dev/null | grep -e '--dport 30567 -j DROP' | while read l; do iptables -D ${l#-A }; done; "
                + "[ -e " + Dir + " ] || [ -e " + UnitFile + " ] && echo CP-ERROR still-there || echo CP-REMOVED", 120);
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
