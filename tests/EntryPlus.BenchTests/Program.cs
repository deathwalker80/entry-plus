using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using EntryPlus.Core;

/// <summary>Runs the SSH page (BenchProbe) and the reboot against tests/fake_hsfz.py, which answers like the bench capture.</summary>
internal static class Program
{
    private static int _fail;
    private static int _pass;

    private static void Check(bool ok, string what)
    {
        if (ok) { _pass++; Console.WriteLine("PASS  " + what); }
        else { _fail++; Console.WriteLine("FAIL  " + what); }
    }

    private static List<string> Run(string mode, Action<Action<string>> work, out string? error)
    {
        var p = Process.Start(new ProcessStartInfo("python3", "/home/claude/entry-plus/tests/fake_hsfz.py " + mode) { RedirectStandardOutput = true })!;
        p.StandardOutput.ReadLine();
        var lines = new List<string>();
        error = null;
        try { work(l => { lines.Add(l); Console.WriteLine("      | " + l); }); }
        catch (StepException ex) { error = ex.Message; Console.WriteLine("      ! " + ex.Message); }
        finally { p.Kill(); p.WaitForExit(); }
        Thread.Sleep(300);
        return lines;
    }

    private static int Main()
    {
        L.English = true;
        System.IO.File.Delete("/tmp/fake_hsfz_seen.txt");
        Check(Hsfz.Allowed.Keys.OrderBy(k => k).SequenceEqual(new[] { "11 01", "22 F1 01", "22 F1 86", "22 F1 8C", "22 F1 90", "31 01 A0 FC", "31 03 A0 FD" }),
            "whitelist: reads, SSH state, SSH closing, reset only");
        Check(!Hsfz.Allowed.Keys.Any(k => k.StartsWith("27") || k.StartsWith("2E") || k.StartsWith("34") || k.StartsWith("36") || k.Contains("A0 B0") || k.Contains("FD EE") || k.StartsWith("10")),
            "no security access, writes, downloads, opening routine A0B0, FD EE, session changes");

        // gateway first: the first address does not answer, the second does
        var hosts = new[] { "127.0.0.9", "127.0.0.1" };
        string? err;
        List<string> o = Run("ok", e => BenchProbe.ReadState(hosts, 0x63, "127.0.0.3", e), out err);
        Check(err == null && o.Any(l => l.Contains("via 127.0.0.1")), "read state: first address down, second used");
        Check(o.Any(l => l.Contains("WMWXR31060TEST123")), "VIN decoded (ack echo, other-unit and 0x0012 frames skipped)");
        Check(o.Any(l => l.StartsWith("31 03 A0 FD: POSITIVE 71 03 A0 FD 01") && l.Contains("SSH state 01")), "SSH state 01 read with 31 03 A0 FD");
        o = Run("closed", e => BenchProbe.ReadState(hosts, 0x63, "127.0.0.3", e), out err);
        Check(o.Any(l => l.StartsWith("31 03 A0 FD: POSITIVE 71 03 A0 FD 00") && l.Contains("not 01")), "other SSH state shown as not 01");

        o = Run("ok", e => BenchProbe.Close(hosts, 0x63, e), out err);
        Check(err == null && o.Any(l => l.StartsWith("31 01 A0 FC: POSITIVE 71 01 A0 FC")) && o.Last().Contains("cannot open it again"),
            "close: responsePending then 71 01 A0 FC, warning that it cannot be opened again");
        o = Run("refuse", e => BenchProbe.Close(hosts, 0x63, e), out err);
        Check(err == null && o.Last().Contains("closing refused"), "close refused shown");

        o = Run("silent", e => BenchProbe.ReadState(hosts, 0x63, "127.0.0.4", e), out err);
        Check(err != null && err.Contains("No answer") && o.Count == 5, "no answer: sequence stops at 22 F1 01");

        o = Run("ok", e => BenchProbe.Reset(hosts, 0x63, e), out err);
        Check(err == null && o.Last() == "11 01: POSITIVE 51 01", "reset answered");

        try
        {
            using Hsfz h = Hsfz.OpenFirst(new[] { "127.0.0.9", "127.0.0.1" }, 0x63);
            Check(false, "no server -> error");
        }
        catch (StepException ex) { Check(ex.Message.Contains("6801"), "no server -> " + ex.Message); }

        var p = Process.Start(new ProcessStartInfo("python3", "/home/claude/entry-plus/tests/fake_hsfz.py ok") { RedirectStandardOutput = true })!;
        p.StandardOutput.ReadLine();
        try
        {
            using Hsfz h = Hsfz.Open("127.0.0.1", 0x63);
            foreach (string bad in new[] { "31 01 A0 B0", "31 03 A0 B0", "27 15", "31 01 FD EE 38", "10 4F", "31 01 10 0E" })
            {
                try { h.Request(bad); Check(false, bad + " refused"); }
                catch (StepException ex) { Check(ex.Message.Contains("non ammessa"), bad + " refused before sending"); }
            }
        }
        finally { p.Kill(); p.WaitForExit(); }
        string sent = System.IO.File.ReadAllText("/tmp/fake_hsfz_seen.txt");
        Check(!sent.Contains("A0 B0") && !sent.Contains(" 27 ") && !sent.Contains("FD EE") && !sent.Contains(" 10 4F") && !sent.Contains("10 0E"),
            "server never received A0B0, 27, FD EE, 10 4F, 100E");

        Console.WriteLine();
        Console.WriteLine(_pass + " passed, " + _fail + " failed");
        return _fail == 0 ? 0 : 1;
    }
}
