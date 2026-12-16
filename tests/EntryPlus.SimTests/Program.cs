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

        Console.WriteLine("== 13 Android Auto 1.0.0 (UPDATE and UPDATE.sig in the archive: USB-stick update only, not installed)");
        var v100 = Rel("v1.0.0", false, "789ff7b1cfdafc2ad8d1a0705bb5d33717774b706aba948ec1bb147a948559fa", "");
        v100.Assets[0].Size = 1044480;
        AaArchive a100 = AaInstaller.DownloadRelease(v100);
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

    private static byte[] Tamper(byte[] tar, string path, Func<byte[], byte[]> f)
    {
        return Rewrite(tar, (n, d) => n.EndsWith("/" + path) ? f(d) : null);
    }

    private static byte[] AddFile(byte[] tar, string name)
    {
        return Rewrite(tar, (n, d) => null, name);
    }
}
