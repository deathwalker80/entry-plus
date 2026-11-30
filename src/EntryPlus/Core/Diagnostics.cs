using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace EntryPlus.Core
{
    /// <summary>Read-only ZIP with what is useful to understand a problem: state, settings, logs of the app and of the service.</summary>
    public static class Diagnostics
    {
        private static readonly (string name, string command)[] Commands =
        {
            ("etc-version.txt", "cat /etc/version"),
            ("uname.txt", "uname -a"),
            ("df.txt", "df -k"),
            ("mounts.txt", "cat /proc/mounts"),
            ("processes.txt", "ps"),
            ("aa-processes.txt", "pidof aa-supervisor entry-aad HmiMain3D"),
            ("hmi-loaded.txt", "set -- $(pidof HmiMain3D); [ -n \"$1\" ] && grep libEntryAad /proc/$1/maps"),
            ("ls-opt-aa.txt", "ls -la /opt/aa"),
            ("ls-plugin.txt", "ls -la /opt/hmi/data/ro/Plugins /opt/hmi/data/ro/Plugins/EntryAad"),
            ("ls-data-aa.txt", "ls -la /var/local/data/AA"),
            ("md5-installed.txt", "md5sum /opt/aa/* /opt/hmi/data/ro/Plugins/EntryAad/*"),
            ("net.txt", "ls /sys/class/net; ifconfig -a"),
            ("dmesg-tail.txt", "dmesg | tail -n 300"),
        };

        private static readonly string[] Files =
        {
            "/var/local/data/AA/app.log",
            "/var/local/data/AA/app.old.log",
            "/tmp/entry-aa-service.log",
            "/var/local/data/AA/app-guard",
            "/var/local/data/AA/vehicle",
            "/var/local/data/AA/usb",
        };

        public static string Collect(EntryUnit u, string vin)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string path = Path.Combine(AppPaths.Diagnostics, "entry-plus-diag-" + (vin.Length > 0 ? vin + "-" : "") + stamp + ".zip");
            using (FileStream fs = File.Create(path))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach ((string name, string command) in Commands)
                {
                    CmdResult r = u.Run(command + " 2>&1", 60, null, true);
                    Add(zip, "unit/" + name, Encoding.UTF8.GetBytes("$ " + command + "\n" + r.All + "\n(exit " + (r.Exit?.ToString() ?? "?") + ")\n"));
                }
                foreach (string f in Files)
                {
                    byte[]? data = u.Download(f);
                    Add(zip, "files" + f, data ?? Encoding.UTF8.GetBytes("(" + L.T("assente", "missing") + ")\n"));
                }
                Add(zip, "entry-plus.log", File.ReadAllBytes(Log.FilePath));
            }
            Log.Write("OK: ZIP di diagnostica creato: " + path);
            return path;
        }

        private static void Add(ZipArchive zip, string name, byte[] data)
        {
            ZipArchiveEntry e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using Stream s = e.Open();
            s.Write(data, 0, data.Length);
        }
    }
}
