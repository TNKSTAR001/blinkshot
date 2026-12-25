using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// Reads a .unitypackage and writes its files at once. The editor's own import is asynchronous and never finishes in a command line build that
    /// quits after one method. The format is a gzipped tar with one folder per asset: "guid/pathname", "guid/asset" and "guid/asset.meta".
    /// </summary>
    public static class UnityPackageArchive
    {
        const int Block = 512;

        /// <summary>Unpacks below projectFolder every asset that wanted accepts and that does not exist yet. Returns the paths written, relative to the project.</summary>
        public static List<string> Unpack(string packageFile, string projectFolder, Func<string, bool> wanted)
        {
            var paths = new SortedDictionary<string, string>(StringComparer.Ordinal); var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal); var written = new List<string>();
            using (FileStream file = File.OpenRead(packageFile)) using (var tar = new GZipStream(file, CompressionMode.Decompress))
                foreach ((string name, byte[] data) in Entries(tar))
                {
                    string[] parts = name.TrimStart('.', '/').Split('/'); if (parts.Length != 2) continue;
                    if (parts[1] == "pathname") paths[parts[0]] = Encoding.UTF8.GetString(data).Split('\n')[0].Trim(); else if (parts[1] == "asset" || parts[1] == "asset.meta") contents[name.TrimStart('.', '/')] = data;
                }
            string root = Path.GetFullPath(projectFolder) + Path.DirectorySeparatorChar;
            foreach (KeyValuePair<string, string> entry in paths)
            {
                string path = entry.Value, target = Path.GetFullPath(Path.Combine(projectFolder, path));
                if (!target.StartsWith(root + "Assets", StringComparison.Ordinal)) throw new InvalidDataException("The package wants to write outside Assets: " + path);
                if (!wanted(path)) continue;
                bool isFile = contents.TryGetValue(entry.Key + "/asset", out byte[] asset), exists = isFile ? File.Exists(target) : Directory.Exists(target); if (exists) continue;
                if (isFile) { Directory.CreateDirectory(Path.GetDirectoryName(target)); File.WriteAllBytes(target, asset); } else Directory.CreateDirectory(target);
                if (contents.TryGetValue(entry.Key + "/asset.meta", out byte[] meta)) File.WriteAllBytes(target + ".meta", meta);
                written.Add(path);
            }
            return written;
        }

        static IEnumerable<(string, byte[])> Entries(Stream tar)
        {
            var header = new byte[Block]; string longName = null;
            while (Fill(tar, header) && header[0] != 0)
            {
                long size = Octal(header, 124, 12); var data = new byte[size]; if (!Fill(tar, data)) throw new EndOfStreamException("The package ends in the middle of a file.");
                int rest = (int)((Block - size % Block) % Block); if (rest > 0) Fill(tar, new byte[rest]);
                char kind = (char)header[156]; string prefix = Ascii(header, 345, 155), name = longName ?? (prefix.Length > 0 && Ascii(header, 257, 5) == "ustar" ? prefix + "/" : "") + Ascii(header, 0, 100);
                if (kind == 'L') { longName = Encoding.UTF8.GetString(data).TrimEnd('\0'); continue; }
                longName = null; if (kind == '0' || kind == '\0') yield return (name, data);
            }
        }

        static bool Fill(Stream s, byte[] buffer)
        {
            int at = 0; while (at < buffer.Length) { int n = s.Read(buffer, at, buffer.Length - at); if (n == 0) return false; at += n; }
            return true;
        }
        static string Ascii(byte[] b, int at, int length) { int n = 0; while (n < length && b[at + n] != 0) n++; return Encoding.UTF8.GetString(b, at, n); }
        static long Octal(byte[] b, int at, int length) { long v = 0; for (int i = at; i < at + length; i++) if (b[i] >= '0' && b[i] <= '7') v = v * 8 + (b[i] - '0'); return v; }
    }
}
