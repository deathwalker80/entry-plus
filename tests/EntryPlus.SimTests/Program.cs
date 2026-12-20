using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Text;
using EntryPlus.Core;

// Tests of Entry Plus Core against a simulated EntryNav2 (chrooted sshd + static BusyBox, see run-sim.sh).
// The real release archives of Jiraiya43 are used; aa-supervisor --compat, the ARM loader, mount and reboot are simulated.
internal static class Program
{
    private const string J = "/srv/hu";
    private static int _fail;
    private static int _pass;

    private static void Check(bool ok, string what)
    {
        if (ok) { _pass++; Console.WriteLine("  PASS " + what); }
        else { _fail++; Console.WriteLine("  FAIL " + what); }
    }

    private static void Expect<T>(Action a, string contains, string what) where T : Exception
    {
        try { a(); Check(false, what + " (no exception)"); }
        catch (T ex) { Check(ex.Message.Contains(contains), what + " -> " + ex.Message.Split('\n')[0]); }
    }

    private static GhRelease Rel(string tag, bool pre, string tarSha, string sidecarSha)
    {
        string v = tag.Substring(1);
        string name = "entrynav2-android-auto-" + v + "-armhf.tar";
        string url = "https://github.com/Jiraiya43/EntryNav2-Android-Auto/releases/download/" + tag + "/";
        var r = new GhRelease { Tag = tag, Name = tag, Prerelease = pre, Published = DateTime.UtcNow };
        r.Assets.Add(new GhAsset { Name = name, Url = url + name, Sha256 = tarSha, Size = 645120 });
        r.Assets.Add(new GhAsset { Name = name + ".sha256", Url = url + name + ".sha256", Sha256 = sidecarSha, Size = 111 });
        return r;
    }

    private static string Sim(string file) { string p = J + "/sim/" + file; return File.Exists(p) ? File.ReadAllText(p) : ""; }
    private static void SimSet(string file, string text) { File.WriteAllText(J + "/sim/" + file, text); }
    private static void SimDel(string file) { File.Delete(J + "/sim/" + file); }

    private static int Main()
    {
        Log.Line += s => Console.Write("    | " + s.Replace("\n", "\n    | ").TrimEnd(' ', '|'));
        var rc4 = Rel("v0.13.0-rc.4", true, "d324d0f40209679d11d866babc369cd12c7a5ef85f2dbc0f910fcaf09c1ee333", "2b1c3633e446d6af74cb8ef84644a03c3d9684df2560438d43e00523aab4be1c");
        var rc3 = Rel("v0.13.0-rc.3", true, "e4f699095c826f95afb7655d57c2a1f1b0dca0a733f14fbcef62134678a9df4e", "6b89ebc51028d5628cefaf5ddc8f9a9590693b5b3de246ea82b066dcca5c0e9a");
        var releases = new List<GhRelease> { rc4, rc3 };

        Console.WriteLine("== 1 archive download and parse");
        AaArchive a4 = AaInstaller.DownloadRelease(rc4);
        Check(a4.Version == "0.13.0-rc.4" && a4.Files.Count == 7, "rc.4 parsed, 7 files, version " + a4.Version);
        AaArchive a3 = AaInstaller.DownloadRelease(rc3);
        Check(a3.Version == "0.13.0-rc.3", "rc.3 parsed");
        var bad = Rel("v0.13.0-rc.4", true, new string('0', 64), "");
        Expect<StepException>(() => AaInstaller.DownloadRelease(bad), "SHA-256", "wrong GitHub digest refused");

        Console.WriteLine("== 2 archive validation");
        Expect<StepException>(() => AaArchive.Parse("x.tar", Tamper(a4.Data, "opt/aa/entry-aad", b => { b[100] ^= 1; return b; })), "MD5", "tampered binary refused");
        Expect<StepException>(() => AaArchive.Parse("x.tar", AddFile(a4.Data, a4.Top + "/etc/passwd")), "fuori da opt/aa", "file outside opt/aa refused");
        Expect<StepException>(() => AaArchive.Parse("x.tar", AddFile(a4.Data, a4.Top + "/../evil")), "percorso", "path traversal refused");
        Expect<StepException>(() => AaArchive.Parse("x.tar", Encoding.UTF8.GetBytes("not a tar at all, just text padding padding padding")), "", "garbage refused");
        Check(AaArchive.VersionTokens(a4.Files["opt/aa/entry-aad"]).Contains("0.13.0-rc.4"), "version token found in entry-aad");
        Check(AaInstaller.DfAvailableKb("Filesystem 1K-blocks Used Available Use% Mounted on /dev/root 524288 483328 40960 92% /") == 40960, "df one line");
        Check(AaInstaller.DfAvailableKb("Filesystem           1K-blocks      Used Available Use% Mounted on\n/dev/disk/by-partlabel/very-long-name\n                        524288    483328     40960  92% /\n") == 40960, "df wrapped line");
        Check(AaInstaller.DfAvailableKb("df: /: can't find mount point") == -1 && AaInstaller.DfAvailableKb("") == -1, "df error -> -1");

        Console.WriteLine("== 3 connect and status (fresh unit)");
        Expect<StepException>(() => EntryUnit.Connect("127.0.0.1", "wrong"), "rifiutata", "wrong password refused");
        using EntryUnit u = EntryUnit.Connect("127.0.0.1", EntryUnit.DefaultPassword);
        UnitStatus s = AaInstaller.ReadStatus(u, releases);
        Check(s.IsEntryEvo, "recognised as EntryEvo (" + s.Os + ", " + s.SwVersion + ")");
        Check(!s.Installed && !s.PartlyInstalled, "not installed");
        Check(s.SwVersion == "202111011321", "first line of /etc/version");
        Check(s.HasWlan, "wlan seen");
        Check(s.FreeKb > 16 * 1024, "free space read " + s.FreeKb);

        Console.WriteLine("== 4 check only (nothing written)");
        File.Delete(J + "/sim/calls.log");
        CheckResult c = AaInstaller.Check(u, a4);
        Check(c.CanInstall && c.Ok.Count == 3 && c.Md5Ok, "compatible");
        Check(!Sim("calls.log").Contains("remount"), "no remount during the check");
        Check(Sim("calls.log").Contains("XDG=/run/system/0 WAYLAND=wayland-0") && Sim("calls.log").Contains("cwd=/tmp/entry-plus/" + a4.Top), "--compat run with the upstream environment in the extracted folder");
        Check(!Directory.Exists(J + "/opt/aa"), "/opt/aa not created by the check");
        u.CleanStage();

        Console.WriteLine("== 5 refusals");
        SimSet("compat.txt", "@ok|video|1280x480\n@block|bluetooth|library layout unknown\n");
        CheckResult cb = AaInstaller.Check(u, a4);
        Check(!cb.CanInstall && cb.Block.Count == 1, "@block -> not installable");
        SimSet("compat.txt", "@ok|video|1280x480\nsomething odd\n@what|x|y\n");
        CheckResult cu = AaInstaller.Check(u, a4);
        Check(!cu.CanInstall, "unknown @ line treated as block");
        // real 0.13.0-rc.5 output of a G21 unit (202402191339): hotspot unavailable is information, not a block
        SimSet("compat.txt", "@ok|abi|\n@ok|vmost|\n@ok|mic|\n@ok|video|800x480\n@ok|alps|\n@ok|uuid|0300000000decafadedecadeafdecacaff0300000000decafadedecadeafdecacafe\n@ok|spp|\n@info|hotspot|\n@ok|gps|\n");
        CheckResult ci = AaInstaller.Check(u, a4);
        Check(ci.CanInstall && !ci.UsbOnly && ci.Info.Count == 1 && ci.Ok.Count == 8 && ci.Block.Count == 0, "@info|hotspot| is information: installable");
        SimSet("compat.txt", "@ok|abi|\n@ok|video|1280x480\n@block|alps|alps tables not found; wireless only, USB mode does not use Bluetooth\n@ok|uuid|00\n@ok|spp|\n");
        CheckResult cw = AaInstaller.Check(u, a4);
        Check(cw.CanInstall && cw.UsbOnly && cw.Block.Count == 0 && cw.Report().Contains("USB"), "@block on alps marked wireless only -> USB mode only");
        SimSet("compat.txt", "@ok|abi|\n@block|alps|alps tables not found\n");
        CheckResult cw2 = AaInstaller.Check(u, a4);
        Check(!cw2.CanInstall && !cw2.UsbOnly, "@block on alps without 'wireless only' (older release) -> not installable");
        SimSet("compat.txt", "@ok|abi|\n@block|video|panel: layer or surface; wireless only\n");
        CheckResult cw3 = AaInstaller.Check(u, a4);
        Check(!cw3.CanInstall, "'wireless only' on a non-Bluetooth point stays blocking");
        AaInstaller.EnableUsb(u);
        Check(File.Exists("/srv/hu/var/local/data/AA/usb") && new FileInfo("/srv/hu/var/local/data/AA/usb").Length == 0, "USB mode switched on (empty usb file)");
        File.WriteAllText("/srv/hu/var/local/data/AA/usb", "3-1\n");
        AaInstaller.EnableUsb(u);
        Check(File.ReadAllText("/srv/hu/var/local/data/AA/usb") == "3-1\n", "existing usb file with a port left as it is");
        File.Delete("/srv/hu/var/local/data/AA/usb");
        SimSet("compat.txt", "");
        CheckResult cn = AaInstaller.Check(u, a4);
        Check(!cn.CanInstall && !cn.CompatRan, "no --compat answer -> not installable");
        SimSet("compat.txt", "@ok|video|1280x480\n@ok|bluetooth|slot free\n@ok|wifi|wlan0\n");
        SimSet("ld.txt", "\tlibfoo.so.1 => not found\n");
        CheckResult cl = AaInstaller.Check(u, a4);
        Check(!cl.CanInstall && cl.LdProblems.Count == 3, "missing library -> not installable (" + cl.LdProblems.Count + " lines)");
        SimDel("ld.txt");
        u.CleanStage();
        var proc = System.Diagnostics.Process.Start("/bin/sh", "-c \"cp /bin/sleep /tmp/aa-supervisor && exec /tmp/aa-supervisor 30\"");
        System.Threading.Thread.Sleep(500);
        UnitStatus sr = AaInstaller.ReadStatus(u, releases);
        Expect<StepException>(() => AaInstaller.RequireStopped(sr), "in esecuzione", "running AA refused");
        proc.Kill(); proc.WaitForExit();
        System.Threading.Thread.Sleep(300);

        Console.WriteLine("== 6 install rc.4");
        File.Delete(J + "/sim/calls.log");
        CheckResult c2 = AaInstaller.Check(u, a4);
        Check(c2.CanInstall, "check ok");
        AaInstaller.Install(u, a4);
        Check(File.Exists(J + "/opt/aa/entry-aad") && File.Exists(J + "/opt/hmi/data/ro/Plugins/EntryAad/libEntryAad.so"), "files in place");
        Check(Hash.Md5(File.ReadAllBytes(J + "/opt/aa/entry-aad")) == Hash.Md5(a4.Files["opt/aa/entry-aad"]), "entry-aad identical");
        Check(File.Exists(J + "/opt/aa/.installed-by-entryaad"), "upstream marker");
        Check(File.Exists(J + "/var/local/data/AA/.entry-plus-plugins-created"), "Plugins-created marker (Plugins did not exist)");
        Check((Convert.ToInt32(new FileInfo(J + "/opt/aa/aa-supervisor").UnixFileMode) & 0x40) != 0, "aa-supervisor executable");
        string calls = Sim("calls.log");
        Check(calls.IndexOf("remount,rw") >= 0 && calls.IndexOf("remount,ro") > calls.IndexOf("remount,rw"), "rw then ro");
        Check(Sim("rootstate").Trim() == "ro", "root back to ro");
        u.CleanStage();
        UnitStatus s2 = AaInstaller.ReadStatus(u, releases);
        Check(s2.Installed && s2.InstalledVersion == "0.13.0-rc.4", "installed version recognised: " + s2.InstalledVersion);

        Console.WriteLine("== 7 update to rc.3 with backup, then restore");
        string? backup = AaInstaller.BackupInstalled(u, s2, "TESTVIN0000000001");
        Check(backup != null && File.Exists(backup), "backup on the PC " + backup);
        AaArchive b = AaArchive.Parse(Path.GetFileName(backup!), File.ReadAllBytes(backup!));
        Check(b.Files.Count == 7 && b.Files.Keys.All(k => a4.Files.ContainsKey(k) && Hash.Md5(a4.Files[k]) == Hash.Md5(b.Files[k])), "backup holds exactly the rc.4 files");
        File.WriteAllText(J + "/opt/aa/stray-file", "x");
        Check(AaInstaller.Check(u, a3).CanInstall, "rc.3 check ok");
        AaInstaller.Install(u, a3);
        u.CleanStage();
        Check(!File.Exists(J + "/opt/aa/stray-file"), "old files emptied before copy (rm -f /opt/aa/*)");
        Check(AaInstaller.ReadStatus(u, releases).InstalledVersion == "0.13.0-rc.3", "rc.3 installed");
        Check(AaInstaller.Check(u, b).CanInstall, "backup archive passes the same check");
        AaInstaller.Install(u, b);
        u.CleanStage();
        Check(AaInstaller.ReadStatus(u, releases).InstalledVersion == "0.13.0-rc.4", "restored rc.4 from the backup");
        for (int i = 0; i < 3; i++) { System.Threading.Thread.Sleep(1100); AaInstaller.BackupInstalled(u, s2, "TESTVIN0000000001"); }
        Check(Directory.GetFiles(Path.GetDirectoryName(backup!)!, "*.tar").Length == 2, "at most 2 backups kept");

        Console.WriteLine("== 8 remount failure");
        SimSet("fail-remount", "1");
        Check(AaInstaller.Check(u, a3).CanInstall, "check still fine");
        Expect<StepException>(() => AaInstaller.Install(u, a3), "remount", "remount failure -> nothing written");
        SimDel("fail-remount");
        u.CleanStage();
        Check(AaInstaller.ReadStatus(u, releases).InstalledVersion == "0.13.0-rc.4", "still rc.4");

        Console.WriteLine("== 9 preferences");
        File.WriteAllText(J + "/var/local/data/AA/usb", "1-1\n");
        File.WriteAllText(J + "/var/local/data/AA/vehicle", "model=Old\nyear=2018\nseries=F60\n");
        AaInstaller.Prefs p = AaInstaller.ReadPrefs(u);
        Check(p.Flags["usb"] && !p.Flags["autostart"] && p.Model == "Old" && p.UsbContent == "1-1" && p.OtherVehicleLines.Contains("series=F60"), "read flags, usb port, vehicle");
        p.Flags["autostart"] = true; p.Flags["kombi-off"] = true; p.Model = "Cooper D"; p.Year = "2019";
        AaInstaller.WritePrefs(u, p);
        Check(File.Exists(J + "/var/local/data/AA/autostart") && File.Exists(J + "/var/local/data/AA/kombi-off"), "flags written");
        Check(File.ReadAllText(J + "/var/local/data/AA/usb") == "1-1\n", "usb content untouched");
        Check(File.ReadAllText(J + "/var/local/data/AA/vehicle") == "model=Cooper D\nyear=2019\nseries=F60\n", "vehicle written, other lines kept");
        p.Flags["kombi-off"] = false; p.Model = ""; p.Year = ""; p.OtherVehicleLines.Clear();
        AaInstaller.WritePrefs(u, p);
        Check(!File.Exists(J + "/var/local/data/AA/kombi-off") && !File.Exists(J + "/var/local/data/AA/vehicle"), "flag and vehicle removed");
        p.Model = "Bad;rm -rf /";
        Expect<StepException>(() => AaInstaller.WritePrefs(u, p), "Modello", "invalid model refused");
        File.WriteAllText(J + "/var/local/data/AA/app-guard", "3"); File.WriteAllText(J + "/var/local/data/AA/app.disable", "");
        Check(AaInstaller.ReadPrefs(u).Guard, "guard seen");
        AaInstaller.ResetGuard(u);
        Check(!File.Exists(J + "/var/local/data/AA/app-guard") && !File.Exists(J + "/var/local/data/AA/app.disable"), "guard reset");
        AaInstaller.SetLogging(u, true);
        Check(File.Exists(J + "/var/local/data/AA/maintenance"), "logs on");
        File.WriteAllText(J + "/var/local/data/AA/app.log", "log line");
        File.WriteAllText(J + "/tmp/entry-aa-service.log", "service log");

        Console.WriteLine("== 10 diagnostics");
        string zip = Diagnostics.Collect(u, "TESTVIN0000000001");
        using (var z = System.IO.Compression.ZipFile.OpenRead(zip))
        {
            Check(z.Entries.Any(e => e.FullName == "files/var/local/data/AA/app.log") && z.Entries.Any(e => e.FullName == "files/tmp/entry-aa-service.log") && z.Entries.Count >= 18, "zip with logs (" + z.Entries.Count + " entries)");
        }
        AaInstaller.SetLogging(u, false);
        Check(!File.Exists(J + "/var/local/data/AA/maintenance") && !File.Exists(J + "/var/local/data/AA/app.log") && !File.Exists(J + "/tmp/entry-aa-service.log"), "logs off and cleared");

        Console.WriteLine("== 11 remove");
        AaInstaller.Remove(u, false);
        Check(!Directory.Exists(J + "/opt/aa") && !Directory.Exists(J + "/opt/hmi/data/ro/Plugins"), "removed, Plugins created by us removed too");
        Check(File.Exists(J + "/var/local/data/AA/autostart") && !File.Exists(J + "/var/local/data/AA/.entry-plus-plugins-created"), "settings kept, our marker gone");
        Directory.CreateDirectory(J + "/opt/hmi/data/ro/Plugins/Other");
        Check(AaInstaller.Check(u, a4).CanInstall, "check before reinstall");
        AaInstaller.Install(u, a4);
        u.CleanStage();
        Check(!File.Exists(J + "/var/local/data/AA/.entry-plus-plugins-created"), "existing Plugins folder: no marker");
        AaInstaller.Remove(u, true);
        Check(Directory.Exists(J + "/opt/hmi/data/ro/Plugins/Other") && !Directory.Exists(J + "/var/local/data/AA"), "pre-existing Plugins kept, settings purged");
        Directory.Delete(J + "/opt/hmi/data/ro/Plugins", true);

        Console.WriteLine("== 12 reboot");
        File.Delete(J + "/sim/calls.log");
        File.Delete("/tmp/fake_hsfz_seen.txt");
        try
        {
            AaInstaller.Reboot(u, new[] { "127.0.0.9", "127.0.0.1" });
            Check(false, "no diagnostics server -> error");
        }
        catch (StepException ex)
        {
            Check(ex.Message.Contains("6801") && !File.Exists(J + "/sim/calls.log"), "no diagnostics server -> error, plain reboot never called: " + ex.Message);
        }
        var fake = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("python3", "/home/claude/entry-plus/tests/fake_hsfz.py ok") { RedirectStandardOutput = true })!;
        fake.StandardOutput.ReadLine();
        try
        {
            AaInstaller.Reboot(u, new[] { "127.0.0.9", "127.0.0.1" });
        }
        finally
        {
            fake.Kill();
            fake.WaitForExit();
        }
        Check(File.ReadAllText("/tmp/fake_hsfz_seen.txt").Contains("ok 11 01") && !File.Exists(J + "/sim/calls.log"),
            "reboot = sync over SSH + 11 01 over diagnostics (first address down, second used); plain reboot never called");

        Console.WriteLine("== 13 CarPlay (beta): archive, checks, install with the Media row, status, iDrive after the reboot, removal");
        File.Delete(J + "/sim/calls.log");
        SimSet("scenario", "ok");
        // the release archives of deathwalker80/entry-carplay (built by its tools/package_release.py)
        byte[] oldTar = File.ReadAllBytes("/home/claude/entryevo-carplay/dist/entry-carplay-0.0.17-armhf.tar");
        Expect<StepException>(() => CpArchive.Parse("entry-carplay-0.0.17-armhf.tar", oldTar), "0.1.15", "release 0.0.17 (no Media row) refused, says which version to choose");
        byte[] cpTar = File.ReadAllBytes("/home/claude/rel-0.1.15/entry-carplay-0.1.15-armhf.tar");
        CpArchive real = CpArchive.Parse("entry-carplay-0.1.15-armhf.tar", cpTar);
        Check(real.Version == "0.1.15" && real.Files.Count == 8 && AaArchive.IsArm32Elf(real.Files[CpArchive.ProgramPath])
            && AaArchive.IsArm32Elf(real.Files[CpArchive.PluginLib]), "release 0.1.15 parsed: eight files, ARM receiver and plugin");
        string ect = "/home/claude/entry-carplay-test/src/EntryCarPlayTest/Assets/";
        if (!Directory.Exists(ect))
        {
            Console.WriteLine("SKIP: Entry CarPlay Test's sources are not on this PC (" + ect + "): its eight files not compared");
        }
        else Check(Hash.Md5(real.Files[CpArchive.ProgramPath]) == Hash.Md5(File.ReadAllBytes(ect + "entry_carplay"))
            && Hash.Md5(real.Files[CpArchive.SupervisorPath]) == Hash.Md5(File.ReadAllBytes(ect + "entry-carplay-supervisor"))
            && Hash.Md5(real.Files[CpArchive.UnitPath]) == Hash.Md5(File.ReadAllBytes(ect + "entry-carplay.service"))
            && CpArchive.PluginFiles.All(f => Hash.Md5(real.Files[CpArchive.PluginPath + "/" + f]) == Hash.Md5(File.ReadAllBytes(ect + "cp-menu/" + f))),
            "the eight files are byte for byte those of Entry CarPlay Test 0.1.15 (tried on Lino's bench)");
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(cpTar, (n, d) => n.EndsWith("/entry-carplay-supervisor") ? d.Concat(new byte[] { 0x20 }).ToArray() : null)), "MD5", "tampered supervisor refused");
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(cpTar, (n, d) => n.EndsWith("/EntryCarPlayDW_ALL_Images.zip") ? d.Concat(new byte[] { 0x20 }).ToArray() : null)), "MD5", "tampered Media row images refused");
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(cpTar, (n, d) => null, "entry-carplay-0.1.15/etc/passwd")), "inatteso", "unexpected file refused");
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(cpTar, (n, d) => null, "entry-carplay-0.1.15/opt/hmi/data/ro/Plugins/EntryCarPlayDW/extra.so")), "inatteso", "unexpected file in the plugin folder refused");
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(cpTar, (n, d) => n.EndsWith("/entry_carplay") ? File.ReadAllBytes("fake_entry_carplay.sh") : null)), "MD5", "receiver swapped refused");
        // the same archive with the simulator's fake receiver (a script: the simulated unit does not run ARM)
        byte[] fakeRx = File.ReadAllBytes("fake_entry_carplay.sh");
        byte[] simTar = Rewrite(cpTar, (n, d) => n.EndsWith("/entry_carplay") ? fakeRx
            : n.EndsWith("/MD5SUMS") ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(d).Replace(Hash.Md5(real.Files[CpArchive.ProgramPath]), Hash.Md5(fakeRx))) : null);
        Expect<StepException>(() => CpArchive.Parse("x.tar", simTar), "ARM", "a receiver that is not an ARM program refused");
        byte[] libSwapped = Rewrite(cpTar, (n, d) => n.EndsWith("/libEntryCarPlayDW.so") ? fakeRx
            : n.EndsWith("/MD5SUMS") ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(d).Replace(Hash.Md5(real.Files[CpArchive.PluginLib]), Hash.Md5(fakeRx))) : null);
        Expect<StepException>(() => CpArchive.Parse("x.tar", libSwapped), "plugin", "a Media row plugin that is not an ARM library refused");
        CpArchive ca = CpArchive.Parse("sim.tar", simTar, false);
        CpStatus cs = CpInstaller.ReadStatus(u);
        Check(!cs.Installed && !cs.Partly && !cs.Menu, "CarPlay not installed");
        long free = AaInstaller.ReadStatus(u, releases).FreeKb;
        Expect<StepException>(() => CpInstaller.Check(u, ca, free, true), "Wi-Fi", "a unit with Wi-Fi refused (beta: only without Wi-Fi)");
        Directory.CreateDirectory(J + "/opt/carplay");
        File.WriteAllText(J + "/opt/carplay/carplayd", "x");
        Expect<StepException>(() => CpInstaller.Check(u, ca, free, false), "oguzkarcan", "oguzkarcan's CarPlay on the unit: refused, his files untouched");
        Check(File.Exists(J + "/opt/carplay/carplayd"), "his carplayd still there");
        Directory.Delete(J + "/opt/carplay", true);
        Directory.CreateDirectory(J + "/opt/hmi/data/ro/Plugins/EntryCarPlay");
        File.WriteAllText(J + "/opt/hmi/data/ro/Plugins/EntryCarPlay/libEntryCarPlay.so", "his");
        Expect<StepException>(() => CpInstaller.Check(u, ca, free, false), "EntryCarPlay", "Plugins/EntryCarPlay without our mark (his): refused");
        File.WriteAllText(J + "/opt/hmi/data/ro/Plugins/EntryCarPlay/.installed-by-entry-carplay", "");
        CpInstaller.Check(u, ca, free, false);
        Check(!Sim("calls.log").Contains("remount") && Sim("calls.log").Contains("--stop-after acp --acp-bus 0 --acp-addr 0x10"),
            "check (Plugins/EntryCarPlay with our mark: an early Entry CarPlay Test): only the chip read, nothing written");
        Expect<StepException>(() => CpInstaller.Check(u, ca, 1000, false), "4 MB", "too little space refused");
        CpInstaller.Install(u, ca, false);
        u.CleanStage();
        string pd = J + "/opt/hmi/data/ro/Plugins/EntryCarPlayDW/";
        Check(File.Exists(J + "/opt/entry-carplay/entry_carplay") && File.Exists(J + "/opt/entry-carplay/entry-carplay-supervisor")
            && File.Exists(J + "/etc/systemd/system/entry-carplay.service")
            && new FileInfo(J + "/etc/systemd/system/multi-user.target.wants/entry-carplay.service").LinkTarget == "/etc/systemd/system/entry-carplay.service",
            "installed: program, supervisor, service, start link");
        Check(CpArchive.PluginFiles.All(f => File.Exists(pd + f) && Hash.Md5(File.ReadAllBytes(pd + f)) == Hash.Md5(ca.Files[CpArchive.PluginPath + "/" + f]))
            && File.Exists(pd + ".installed-by-entry-carplay") && !Directory.Exists(J + "/opt/hmi/data/ro/Plugins/EntryCarPlay"),
            "Media row installed (five files, our mark); the early Plugins/EntryCarPlay with our mark taken away");
        Check(File.ReadAllText(J + "/var/local/data/EntryCarPlay/oem").Trim() == "bmw", "no brand before: BMW until the plugin reads iDrive's coding");
        Check(Sim("calls.log").Contains("remount,rw") && Sim("rootstate").Trim() == "ro", "/ writable only for the copy");
        File.WriteAllText(J + "/var/local/data/EntryCarPlay/oem", "mini\n");
        File.WriteAllText(J + "/var/local/data/EntryCarPlay/app.disable", "");
        CpInstaller.Install(u, ca, false);
        u.CleanStage();
        Check(File.ReadAllText(J + "/var/local/data/EntryCarPlay/oem").Trim() == "mini" && !File.Exists(J + "/var/local/data/EntryCarPlay/app.disable"),
            "installed again: the brand the plugin read (MINI) kept, the plugin's guard off file taken away");
        cs = CpInstaller.ReadStatus(u);
        Check(cs.Installed && cs.Menu && !cs.MenuOff && cs.Version == "0.1.15" && cs.Oem == "mini" && cs.Summary().Contains("voce Media"), "status: " + cs.Summary());
        Check(CpInstaller.MenuAfterReboot(u, new[] { "127.0.0.1" }) && Directory.Exists(pd), "after the reboot: iDrive up and steady for 30 s, the Media row kept");
        // iDrive not coming back: the row taken away over SSH, the unit rebooted (11 01 over diagnostics), CarPlay kept
        System.Diagnostics.Process.Start("pkill", "-x HmiMain3D")!.WaitForExit();
        File.Delete(J + "/sim/calls.log");
        var fake13 = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("python3", "/home/claude/entry-plus/tests/fake_hsfz.py ok") { RedirectStandardOutput = true })!;
        fake13.StandardOutput.ReadLine();
        bool up;
        try
        {
            up = CpInstaller.MenuAfterReboot(u, new[] { "127.0.0.1" });
        }
        finally
        {
            fake13.Kill();
            fake13.WaitForExit();
            System.Diagnostics.Process.Start("sh", "-c \"cp /bin/sleep /tmp/HmiMain3D; (setsid /tmp/HmiMain3D 100000 >/dev/null 2>&1 &)\"")!.WaitForExit();
        }
        Check(!up && !Directory.Exists(pd) && File.Exists(J + "/opt/entry-carplay/entry_carplay") && File.ReadAllText("/tmp/fake_hsfz_seen.txt").Contains("ok 11 01")
            && Sim("rootstate").Trim() == "ro", "iDrive not up within 2 min: the Media row taken away, CarPlay kept, the unit rebooted, / read-only");
        CpInstaller.Install(u, ca, false);
        u.CleanStage();
        CpInstaller.Remove(u);
        Check(!Directory.Exists(J + "/opt/entry-carplay") && !File.Exists(J + "/etc/systemd/system/entry-carplay.service")
            && !File.Exists(J + "/etc/systemd/system/multi-user.target.wants/entry-carplay.service") && !Directory.Exists(J + "/var/local/data/EntryCarPlay")
            && !Directory.Exists(pd) && Sim("rootstate").Trim() == "ro", "removed with its Media row, / read-only");
        Check(!CpInstaller.ReadStatus(u).Installed && !CpInstaller.ReadStatus(u).Partly && !CpInstaller.ReadStatus(u).Menu, "status after removal: not installed");

        Console.WriteLine("== 13b CarPlay 0.1.17: the HUD arrows' program in the archive, off by default, on with the box");
        byte[] hudTar = File.ReadAllBytes("/home/claude/rel-0.1.17/entry-carplay-0.1.17-armhf.tar");
        CpArchive r17 = CpArchive.Parse("entry-carplay-0.1.17-armhf.tar", hudTar);
        Check(r17.Version == "0.1.17" && r17.Files.Count == 9 && r17.HasHud && AaArchive.IsArm32Elf(r17.Files[CpArchive.HudPath]) && !real.HasHud,
            "release 0.1.17 parsed: nine files, the HUD arrows' program ARM; 0.1.15 has none");
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(hudTar, (n, d) => n.EndsWith("/entryevo-guidance-forwarder") ? d.Concat(new byte[] { 0x20 }).ToArray() : null)), "MD5", "tampered HUD program refused");
        byte[] fakeHud = Encoding.UTF8.GetBytes("#!/bin/sh\nexit 0\n");
        string md5Hud = Hash.Md5(r17.Files[CpArchive.HudPath]), md5Rx17 = Hash.Md5(r17.Files[CpArchive.ProgramPath]);
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(hudTar, (n, d) => n.EndsWith("/entryevo-guidance-forwarder") ? fakeHud
            : n.EndsWith("/MD5SUMS") ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(d).Replace(md5Hud, Hash.Md5(fakeHud))) : null)), "HUD", "a HUD program that is not an ARM program refused");
        Expect<StepException>(() => CpArchive.Parse("x.tar", Rewrite(hudTar, (n, d) => null, "entry-carplay-0.1.17/opt/entry-carplay/other-forwarder")), "inatteso", "another program next to it refused");
        CpArchive c17 = CpArchive.Parse("sim17.tar", Rewrite(hudTar, (n, d) => n.EndsWith("/entry_carplay") ? fakeRx : n.EndsWith("/entryevo-guidance-forwarder") ? fakeHud
            : n.EndsWith("/MD5SUMS") ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(d).Replace(md5Rx17, Hash.Md5(fakeRx)).Replace(md5Hud, Hash.Md5(fakeHud))) : null), false);
        string hudProg = J + "/opt/entry-carplay/entryevo-guidance-forwarder", hudFlag = J + "/var/local/data/EntryCarPlay/hud";
        CpInstaller.Check(u, c17, free, false);
        CpInstaller.Install(u, c17, false);
        u.CleanStage();
        cs = CpInstaller.ReadStatus(u);
        Check(File.Exists(hudProg) && Hash.Md5(File.ReadAllBytes(hudProg)) == Hash.Md5(fakeHud) && !File.Exists(hudFlag) && cs.Installed && !cs.Hud
            && !cs.Summary().Contains("HUD") && Sim("rootstate").Trim() == "ro", "0.1.17 with the box off: the HUD program installed, not turned on: " + cs.Summary());
        CpInstaller.Install(u, c17, true);
        u.CleanStage();
        cs = CpInstaller.ReadStatus(u);
        Check(File.Exists(hudFlag) && cs.Hud && cs.Summary().Contains("frecce HUD"), "0.1.17 with the box on: the file hud written: " + cs.Summary());
        CpInstaller.Install(u, c17, false);
        u.CleanStage();
        Check(!File.Exists(hudFlag) && !CpInstaller.ReadStatus(u).Hud, "installed again with the box off: the file hud taken away");
        CpInstaller.Install(u, c17, true);
        u.CleanStage();
        CpInstaller.Install(u, ca, true);
        u.CleanStage();
        cs = CpInstaller.ReadStatus(u);
        Check(!File.Exists(hudProg) && !File.Exists(hudFlag) && cs.Installed && !cs.Hud && cs.Version == "0.1.15",
            "0.1.15 (no HUD program) over 0.1.17 with the box on: the HUD program and the file hud taken away");
        CpInstaller.Install(u, c17, true);
        u.CleanStage();
        CpInstaller.Remove(u);
        Check(!File.Exists(hudProg) && !File.Exists(hudFlag) && !Directory.Exists(J + "/opt/entry-carplay") && !CpInstaller.ReadStatus(u).Partly,
            "removed: the HUD program and the file hud gone with the rest");

        Console.WriteLine("== 14 DeathWalkeR's colour Android Auto icon in the Media menu");
        var v100 = Rel("v1.0.0", false, "789ff7b1cfdafc2ad8d1a0705bb5d33717774b706aba948ec1bb147a948559fa", "");
        v100.Assets[0].Size = 1044480;
        AaArchive a100 = AaInstaller.DownloadRelease(v100);
        AaArchive p100 = AaIcon.Apply(a100);
        byte[] ours = p100.Files[AaIcon.ImagesPath];
        string pyRef = "/home/claude/aa-icon-work/EntryAad_ALL_Images-aa-icon-colour.zip";
        if (!File.Exists(pyRef))
        {
            Console.WriteLine("SKIP: the reference zip made with Python is not on this PC (" + pyRef + "): images zip not compared");
        }
        else Check(SameZip(ours, File.ReadAllBytes(pyRef)), "images zip as make_db.py writes it, the same members and bytes as the reference made with Python");
        Check(p100.Files.Where(f => f.Key != AaIcon.ImagesPath).All(f => a100.Files[f.Key].SequenceEqual(f.Value)) && p100.Files.Count == a100.Files.Count,
            "every other file of the release unchanged");
        Check(AaIcon.Apply(a4) == a4 || a4.Files.ContainsKey(AaIcon.ImagesPath), "an archive without the images (or other sizes) is left as it is");
        Check(AaInstaller.Check(u, p100).Md5Ok, "patched archive passes md5sum -c on the unit");
        u.CleanStage();

        Console.WriteLine("== 15 Android Auto 1.0.0 (UPDATE and UPDATE.sig in the archive: USB-stick update only, not installed)");
        Check(a100.Version == "1.0.0" && a100.Files.Count == 7 && a100.Files.Keys.All(k => k.StartsWith("opt/", StringComparison.Ordinal)),
            "1.0.0 parsed: the 7 files of opt/aa and EntryAad, version " + a100.Version);
        Expect<StepException>(() => AaArchive.Parse("x.tar", AddFile(a100.Data, a100.Top + "/UPDATE.old")), "fuori da opt/aa", "a file outside the two folders still refused");
        Check(AaInstaller.Check(u, a4).CanInstall, "rc.4 check before 1.0.0");
        AaInstaller.Install(u, a4);
        u.CleanStage();
        Check(AaInstaller.Check(u, a100).CanInstall, "1.0.0 check on a unit with rc.4");
        AaInstaller.Install(u, a100);
        u.CleanStage();
        Check(a100.Files.All(f => File.Exists(J + "/" + f.Key) && File.ReadAllBytes(J + "/" + f.Key).SequenceEqual(f.Value)),
            "1.0.0 installed over rc.4, every file as in the archive");
        Check(Directory.GetFiles(J + "/opt", "UPDATE*", SearchOption.AllDirectories).Length == 0 && Sim("rootstate").Trim() == "ro",
            "UPDATE and UPDATE.sig not written to the unit, / read-only again");
        AaInstaller.Remove(u, true);

        Console.WriteLine();
        Console.WriteLine("RESULT: " + _pass + " passed, " + _fail + " failed");
        return _fail == 0 ? 0 : 1;
    }

    private static byte[] Rewrite(byte[] tar, Func<string, byte[], byte[]?> edit, string? addName = null)
    {
        using var input = new MemoryStream(tar);
        using var reader = new TarReader(input);
        using var output = new MemoryStream();
        using (var w = new TarWriter(output, TarEntryFormat.Ustar, true))
        {
            TarEntry? e;
            while ((e = reader.GetNextEntry(true)) != null)
            {
                if (e.EntryType == TarEntryType.Directory) { w.WriteEntry(new UstarTarEntry(TarEntryType.Directory, e.Name)); continue; }
                var ms = new MemoryStream(); e.DataStream?.CopyTo(ms);
                byte[] data = edit(e.Name, ms.ToArray()) ?? ms.ToArray();
                w.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, e.Name) { DataStream = new MemoryStream(data), Mode = e.Mode });
            }
            if (addName != null) w.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, addName) { DataStream = new MemoryStream(new byte[] { 1 }) });
        }
        return output.ToArray();
    }

    /// <summary>Two zips with the same members, in the same order, the same contents, CRC, date, attributes and headers.</summary>
    private static bool SameZip(byte[] x, byte[] y)
    {
        using var zx = new System.IO.Compression.ZipArchive(new MemoryStream(x));
        using var zy = new System.IO.Compression.ZipArchive(new MemoryStream(y));
        if (zx.Entries.Count != zy.Entries.Count) return false;
        for (int i = 0; i < zx.Entries.Count; i++)
        {
            var ex = zx.Entries[i]; var ey = zy.Entries[i];
            if (ex.FullName != ey.FullName || ex.Crc32 != ey.Crc32 || ex.Length != ey.Length || ex.ExternalAttributes != ey.ExternalAttributes
                || ex.LastWriteTime != ey.LastWriteTime) return false;
            using var sx = ex.Open(); using var sy = ey.Open(); var mx = new MemoryStream(); var my = new MemoryStream();
            sx.CopyTo(mx); sy.CopyTo(my);
            if (!mx.ToArray().SequenceEqual(my.ToArray())) return false;
        }
        // local and central headers: version, flags, method, no extra fields
        return x[4] == y[4] && x[6] == y[6] && x[8] == y[8] && x[28] == y[28];
    }

    private static byte[] Tamper(byte[] tar, string path, Func<byte[], byte[]> f)
    {
        return Rewrite(tar, (n, d) => n.EndsWith("/" + path) ? f(d) : null);
    }

    private static byte[] AddFile(byte[] tar, string name)
    {
        return Rewrite(tar, (n, d) => null, name);
    }
}
