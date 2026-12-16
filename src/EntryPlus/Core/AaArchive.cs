using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EntryPlus.Core
{
    /// <summary>
    /// A release archive of Jiraiya43/EntryNav2-Android-Auto (entrynav2-android-auto-VERSION-armhf.tar, before
    /// 0.12.0-rc.12 entry-aad-VERSION-armhf.tar): one top folder, the files at the paths they take on the car
    /// (opt/aa/..., opt/hmi/data/ro/Plugins/EntryAad/...), MD5SUMS, INSTALLATION.md. Everything is checked on the PC
    /// before anything reaches the car: layout, MD5SUMS, ELF ARM 32-bit programs, nothing outside the two folders.
    /// </summary>
    public sealed class AaArchive
    {
        public const string AaDir = "opt/aa";
        public const string PluginDir = "opt/hmi/data/ro/Plugins/EntryAad";
        public static readonly string[] Programs = { "opt/aa/entry-aad", "opt/aa/aa-supervisor", PluginDir + "/libEntryAad.so" };
        // UPDATE and UPDATE.sig (from 1.0.0): the manifest and signature of the update from a USB stick, not installed
        private static readonly string[] Extras = { "MD5SUMS", "INSTALLATION.md", "LICENSE.md", "UPDATE", "UPDATE.sig" };

        public string FileName { get; private set; } = "";
        public string Top { get; private set; } = "";
        public string Version { get; private set; } = "";
        public byte[] Data { get; private set; } = Array.Empty<byte>();
        public string Md5 { get; private set; } = "";
        public string Sha256 { get; private set; } = "";

        /// <summary>Files of the payload (opt/...), path relative to / without the top folder.</summary>
        public SortedDictionary<string, byte[]> Files { get; } = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);

        public static AaArchive Parse(string fileName, byte[] tar)
        {
            var a = new AaArchive
            {
                FileName = fileName,
                Data = tar,
                Md5 = Hash.Md5(tar),
                Sha256 = Hash.Sha256(tar),
            };
            var others = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var tops = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                using var ms = new MemoryStream(tar);
                using var reader = new TarReader(ms);
                TarEntry? e;
                while ((e = reader.GetNextEntry()) != null)
                {
                    string name = e.Name.Replace('\\', '/');
                    if (name.StartsWith("./", StringComparison.Ordinal))
                    {
                        name = name.Substring(2);
                    }
                    name = name.TrimEnd('/');
                    if (name.Length == 0)
                    {
                        continue;
                    }
                    if (name.StartsWith("/", StringComparison.Ordinal) || name.Split('/').Any(p => p == ".." || p == "."))
                    {
                        throw new StepException(L.T("Archivio rifiutato: percorso non valido ", "Archive refused: invalid path ") + name);
                    }
                    int slash = name.IndexOf('/');
                    string top = slash < 0 ? name : name.Substring(0, slash);
                    tops.Add(top);
                    if (e.EntryType == TarEntryType.Directory)
                    {
                        continue;
                    }
                    if (e.EntryType != TarEntryType.RegularFile && e.EntryType != TarEntryType.V7RegularFile)
                    {
                        throw new StepException(L.T("Archivio rifiutato: elemento non regolare (", "Archive refused: non-regular entry (") + e.EntryType + ") " + name);
                    }
                    if (slash < 0)
                    {
                        throw new StepException(L.T("Archivio rifiutato: file fuori dalla cartella principale ", "Archive refused: file outside the top folder ") + name);
                    }
                    string rel = name.Substring(slash + 1);
                    byte[] content;
                    using (var buf = new MemoryStream())
                    {
                        e.DataStream?.CopyTo(buf);
                        content = buf.ToArray();
                    }
                    if (rel.StartsWith(AaDir + "/", StringComparison.Ordinal) || rel.StartsWith(PluginDir + "/", StringComparison.Ordinal))
                    {
                        string leaf = rel.Substring(rel.LastIndexOf('/') + 1);
                        if (rel.Count(c => c == '/') != (rel.StartsWith(AaDir + "/", StringComparison.Ordinal) ? 2 : 6) || leaf.Length == 0
                            || !Regex.IsMatch(leaf, "^[A-Za-z0-9._-]+$"))
                        {
                            throw new StepException(L.T("Archivio rifiutato: file non previsto ", "Archive refused: unexpected file ") + rel);
                        }
                        a.Files[rel] = content;
                    }
                    else if (Extras.Contains(rel))
                    {
                        others[rel] = content;
                    }
                    else
                    {
                        throw new StepException(L.T("Archivio rifiutato: file fuori da opt/aa e dal plugin EntryAad: ", "Archive refused: file outside opt/aa and the EntryAad plugin: ") + rel);
                    }
                }
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is EndOfStreamException || ex is FormatException || ex is ArgumentException || ex is OverflowException)
            {
                throw new StepException(L.T("Il file non e' un archivio tar valido: ", "The file is not a valid tar archive: ") + ex.Message);
            }
            if (tops.Count != 1)
            {
                throw new StepException(L.T("Archivio rifiutato: deve avere una sola cartella principale, ne ha ", "Archive refused: it must have one top folder, it has ") + tops.Count);
            }
            a.Top = tops.First();
            if (!Regex.IsMatch(a.Top, "^[A-Za-z0-9._-]+$"))
            {
                throw new StepException(L.T("Archivio rifiutato: nome della cartella principale non valido ", "Archive refused: invalid top folder name ") + a.Top);
            }
            Match m = Regex.Match(a.Top, "^(?:entrynav2-android-auto|entry-aad)-(.+)$");
            a.Version = m.Success ? m.Groups[1].Value : "";

            foreach (string p in Programs)
            {
                if (!a.Files.ContainsKey(p))
                {
                    throw new StepException(L.T("Archivio incompleto, manca ", "Incomplete archive, missing ") + p
                        + L.T(" (le versioni prima della 0.11, con evo-trial, non si installano da qui: segui la loro INSTALLATION.md).",
                            " (versions before 0.11, with evo-trial, are not installed from here: follow their INSTALLATION.md)."));
                }
                if (!IsArm32Elf(a.Files[p]))
                {
                    throw new StepException(p + L.T(": non e' un programma ELF ARM 32 bit.", ": not an ARM 32-bit ELF program."));
                }
            }
            if (!others.TryGetValue("MD5SUMS", out byte[]? sums))
            {
                throw new StepException(L.T("Archivio senza MD5SUMS.", "Archive without MD5SUMS."));
            }
            Dictionary<string, string> listed = ParseMd5Sums(Encoding.UTF8.GetString(sums));
            if (listed.Count != a.Files.Count || a.Files.Keys.Any(k => !listed.ContainsKey(k)))
            {
                throw new StepException(L.T("MD5SUMS non elenca esattamente i file dell'archivio.", "MD5SUMS does not list exactly the files of the archive."));
            }
            foreach (KeyValuePair<string, byte[]> f in a.Files)
            {
                if (Hash.Md5(f.Value) != listed[f.Key])
                {
                    throw new StepException(L.T("MD5 diverso da MD5SUMS: ", "MD5 differs from MD5SUMS: ") + f.Key);
                }
            }
            string embedded = string.Join(", ", VersionTokens(a.Files["opt/aa/entry-aad"]));
            Log.Write("Archivio " + fileName + ": cartella " + a.Top + ", " + a.Files.Count + " file, MD5SUMS verificato sul PC, programmi ELF ARM 32 bit; sha256 " + a.Sha256
                + "; numeri di versione dentro entry-aad: " + (embedded.Length > 0 ? embedded : "-"));
            return a;
        }

        public static Dictionary<string, string> ParseMd5Sums(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0)
                {
                    continue;
                }
                Match m = Regex.Match(line, "^([0-9a-fA-F]{32})\\s+\\*?(.+)$");
                if (!m.Success)
                {
                    throw new StepException(L.T("Riga di MD5SUMS non valida: ", "Invalid MD5SUMS line: ") + line);
                }
                d[m.Groups[2].Value.Trim()] = m.Groups[1].Value.ToLowerInvariant();
            }
            return d;
        }

        public static bool IsArm32Elf(byte[] b)
        {
            // ELF magic, 32-bit class, little endian, e_machine 40 (ARM)
            return b.Length > 20 && b[0] == 0x7f && b[1] == (byte)'E' && b[2] == (byte)'L' && b[3] == (byte)'F'
                && b[4] == 1 && b[5] == 1 && b[18] == 40 && b[19] == 0;
        }

        /// <summary>NUL-delimited strings that look like a version number (entry-aad holds its own, e.g. 0.13.0-rc.4).</summary>
        public static List<string> VersionTokens(byte[] binary)
        {
            var list = new List<string>();
            int start = 0;
            for (int i = 0; i <= binary.Length; i++)
            {
                if (i == binary.Length || binary[i] == 0)
                {
                    int len = i - start;
                    if (len >= 5 && len <= 40)
                    {
                        string t = Encoding.Latin1.GetString(binary, start, len);
                        if (Regex.IsMatch(t, "^\\d+\\.\\d+\\.\\d+(-[0-9A-Za-z.]+)?$") && !list.Contains(t))
                        {
                            list.Add(t);
                        }
                    }
                    start = i + 1;
                }
            }
            return list;
        }

        /// <summary>
        /// Builds an archive in the release layout from files read on the car (backup before an update), so that a
        /// restore goes through the same checks and the same install as a release.
        /// </summary>
        public static byte[] Build(string top, SortedDictionary<string, byte[]> files)
        {
            var sums = new StringBuilder();
            foreach (KeyValuePair<string, byte[]> f in files)
            {
                sums.Append(Hash.Md5(f.Value)).Append("  ").Append(f.Key).Append('\n');
            }
            var all = new SortedDictionary<string, byte[]>(files, StringComparer.Ordinal)
            {
                ["MD5SUMS"] = Encoding.UTF8.GetBytes(sums.ToString()),
            };
            var folders = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string name in all.Keys)
            {
                string dir = name;
                while (dir.Contains('/'))
                {
                    dir = dir.Substring(0, dir.LastIndexOf('/'));
                    folders.Add(dir);
                }
            }
            using var ms = new MemoryStream();
            using (var w = new TarWriter(ms, TarEntryFormat.Ustar, true))
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                var root = new UstarTarEntry(TarEntryType.Directory, top + "/") { Mode = (UnixFileMode)0b111_101_101, ModificationTime = now, UserName = "root", GroupName = "root" };
                w.WriteEntry(root);
                foreach (string d in folders)
                {
                    w.WriteEntry(new UstarTarEntry(TarEntryType.Directory, top + "/" + d + "/") { Mode = (UnixFileMode)0b111_101_101, ModificationTime = now, UserName = "root", GroupName = "root" });
                }
                foreach (KeyValuePair<string, byte[]> f in all)
                {
                    bool exe = f.Value.Length > 4 && f.Value[0] == 0x7f && f.Value[1] == (byte)'E' && f.Value[2] == (byte)'L' && f.Value[3] == (byte)'F';
                    var e = new UstarTarEntry(TarEntryType.RegularFile, top + "/" + f.Key)
                    {
                        Mode = exe ? (UnixFileMode)0b111_101_101 : (UnixFileMode)0b110_100_100,
                        ModificationTime = now,
                        UserName = "root",
                        GroupName = "root",
                        DataStream = new MemoryStream(f.Value),
                    };
                    w.WriteEntry(e);
                }
            }
            return ms.ToArray();
        }
    }
}
