using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace EntryPlus.Core
{
    /// <summary>
    /// DeathWalkeR's colour Android Auto icon in the Media menu in place of the road of Jiraiya43's plugin:
    /// in the archive's EntryAad_ALL_Images.zip only the row icon (55001.png, 63x54) and the content preview
    /// (55002.png, 549x484) change, and only when both are there at those sizes (else the archive is left as it is).
    /// The zip is written member by member as the project's make_db.py writes it (Python zipfile: deflated, fixed date,
    /// no extra fields, no data descriptor), everything else as it was. The archive is then rebuilt with its MD5SUMS.
    /// </summary>
    public static class AaIcon
    {
        public const string ImagesPath = AaArchive.PluginDir + "/EntryAad_ALL_Images.zip";
        private static readonly Dictionary<string, (string res, int w, int h)> Replaced = new Dictionary<string, (string, int, int)>(StringComparer.Ordinal)
        {
            ["55001.png"] = ("aa_row_icon_63x54.png", 63, 54),
            ["55002.png"] = ("aa_content_preview_549x484.png", 549, 484),
        };

        /// <summary>The archive with the two images replaced, or the same archive when it does not have them as expected.</summary>
        public static AaArchive Apply(AaArchive a)
        {
            if (!a.Files.TryGetValue(ImagesPath, out byte[]? zip))
            {
                Log.Write("Icona di Android Auto: " + ImagesPath + " non c'e' in questo archivio, lasciato com'e'.");
                return a;
            }
            byte[]? patched = Patch(zip);
            if (patched == null)
            {
                return a;
            }
            var files = new SortedDictionary<string, byte[]>(a.Files, StringComparer.Ordinal) { [ImagesPath] = patched };
            AaArchive b = AaArchive.Parse(a.FileName, AaArchive.Build(a.Top, files));
            Log.Write("Icona di Android Auto: righe 55001 e 55002 del menu Media sostituite (icona a colori di DeathWalkeR); gli altri file di " + a.Top + " sono quelli di Jiraiya43.");
            return b;
        }

        public static byte[]? Patch(byte[] zip)
        {
            var members = new List<(string name, byte[] data, uint attr)>();
            using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    using var s = e.Open();
                    using var m = new MemoryStream();
                    s.CopyTo(m);
                    members.Add((e.FullName, m.ToArray(), (uint)e.ExternalAttributes));
                }
            }
            foreach (KeyValuePair<string, (string res, int w, int h)> r in Replaced)
            {
                int i = members.FindIndex(x => x.name == r.Key);
                if (i < 0 || PngSize(members[i].data) != (r.Value.w, r.Value.h))
                {
                    Log.Write("Icona di Android Auto: " + r.Key + " non c'e' o non e' " + r.Value.w + "x" + r.Value.h + " in questa versione: immagini lasciate com'erano.");
                    return null;
                }
            }
            for (int i = 0; i < members.Count; i++)
            {
                if (Replaced.TryGetValue(members[i].name, out var r))
                {
                    members[i] = (members[i].name, CpInstaller.Resource(r.res), members[i].attr);
                }
            }
            return Write(members);
        }

        public static (int, int) PngSize(byte[] p)
        {
            if (p.Length < 24 || p[0] != 0x89 || p[1] != (byte)'P' || p[12] != (byte)'I' || p[13] != (byte)'H')
            {
                return (-1, -1);
            }
            return ((p[16] << 24) | (p[17] << 16) | (p[18] << 8) | p[19], (p[20] << 24) | (p[21] << 16) | (p[22] << 8) | p[23]);
        }

        private const ushort DosTime = 0;                                   // 00:00:00
        private const ushort DosDate = ((2026 - 1980) << 9) | (11 << 5) | 2;   // 2026-11-02, make_db.py's FIXED_DATE

        private static byte[] Write(List<(string name, byte[] data, uint attr)> members)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms, Encoding.ASCII, true);
            var central = new List<(string name, uint crc, uint csize, uint usize, uint attr, uint offset)>();
            foreach (var m in members)
            {
                byte[] packed = Deflate(m.data);
                uint crc = Crc32(m.data);
                uint offset = (uint)ms.Position;
                byte[] name = Encoding.ASCII.GetBytes(m.name);
                w.Write(0x04034b50u);
                w.Write((ushort)20);
                w.Write((ushort)0);
                w.Write((ushort)8);
                w.Write(DosTime);
                w.Write(DosDate);
                w.Write(crc);
                w.Write((uint)packed.Length);
                w.Write((uint)m.data.Length);
                w.Write((ushort)name.Length);
                w.Write((ushort)0);
                w.Write(name);
                w.Write(packed);
                central.Add((m.name, crc, (uint)packed.Length, (uint)m.data.Length, m.attr, offset));
            }
            uint cdStart = (uint)ms.Position;
            foreach (var c in central)
            {
                byte[] name = Encoding.ASCII.GetBytes(c.name);
                w.Write(0x02014b50u);
                w.Write((ushort)0x0314);   // made by Unix, 2.0
                w.Write((ushort)20);
                w.Write((ushort)0);
                w.Write((ushort)8);
                w.Write(DosTime);
                w.Write(DosDate);
                w.Write(c.crc);
                w.Write(c.csize);
                w.Write(c.usize);
                w.Write((ushort)name.Length);
                w.Write((ushort)0);
                w.Write((ushort)0);
                w.Write((ushort)0);
                w.Write((ushort)0);
                w.Write(c.attr);
                w.Write(c.offset);
                w.Write(name);
            }
            uint cdSize = (uint)ms.Position - cdStart;
            w.Write(0x06054b50u);
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)central.Count);
            w.Write((ushort)central.Count);
            w.Write(cdSize);
            w.Write(cdStart);
            w.Write((ushort)0);
            w.Flush();
            return ms.ToArray();
        }

        private static byte[] Deflate(byte[] data)
        {
            using var ms = new MemoryStream();
            using (var d = new DeflateStream(ms, CompressionLevel.Optimal, true))
            {
                d.Write(data, 0, data.Length);
            }
            return ms.ToArray();
        }

        private static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
        {
            uint c = (uint)n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            return c;
        }).ToArray();

        public static uint Crc32(byte[] data)
        {
            uint c = 0xFFFFFFFFu;
            foreach (byte b in data)
            {
                c = Table[(c ^ b) & 0xFF] ^ (c >> 8);
            }
            return c ^ 0xFFFFFFFFu;
        }
    }
}
