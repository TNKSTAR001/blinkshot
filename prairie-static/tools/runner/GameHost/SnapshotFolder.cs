using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;

namespace PrairieStatic.Runner.Host
{
    /// <summary>
    /// Worlds from earlier runs, on disk. A world is only good for the very simulation that made it, so everything is filed under the identity of the simulation assembly, then under the chase, then by
    /// tick. Several hosts may use one folder at once: files appear whole or not at all.
    /// </summary>
    public sealed class SnapshotFolder : ISnapshotShelf
    {
        /// <summary>Simulations whose worlds are kept. Everybody's edits make a new one, so old ones pile up.</summary>
        const int KeepBuilds = 6;
        readonly string _home; public int Found, Kept;

        public SnapshotFolder(string root)
        {
            _home = Path.Combine(root, Build()); Directory.CreateDirectory(_home); Directory.SetLastWriteTimeUtc(_home, DateTime.UtcNow); Trim(root);
        }
        static string Build() => typeof(SimContext).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 16);

        string Folder(string chase) { using (var h = SHA256.Create()) return Path.Combine(_home, Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(chase))).Substring(0, 16).ToLowerInvariant()); }

        public SaveNode Find(string chase, int tick, out SaveNode pilot)
        {
            pilot = null; string folder = Folder(chase); if (!Directory.Exists(folder)) return null; string[] files = Directory.GetFiles(folder, "*.world"); Array.Sort(files, StringComparer.Ordinal);
            for (int i = files.Length - 1; i >= 0; i--)
            {
                if (!int.TryParse(Path.GetFileNameWithoutExtension(files[i]), out int at) || at > tick) continue;
                try { using (var f = File.OpenRead(files[i])) using (var z = new GZipStream(f, CompressionMode.Decompress)) using (var r = new StreamReader(z, Encoding.UTF8)) { SaveNode n = SaveNode.Parse(r.ReadToEnd()); if (n.Has("pilot")) pilot = n["pilot"]; Found = at; return n["world"]; } }
                catch (Exception e) when (e is IOException || e is FormatException || e is InvalidDataException) { }
            }
            return null;
        }

        public void Keep(string chase, int tick, SaveNode world, SaveNode pilot)
        {
            string folder = Folder(chase), file = Path.Combine(folder, tick.ToString("0000000") + ".world"); if (File.Exists(file)) return; Directory.CreateDirectory(folder); string name = Path.Combine(folder, "chase.txt"); if (!File.Exists(name)) File.WriteAllText(name, chase + "\n");
            string part = file + "." + Environment.ProcessId + ".part"; using (var f = File.Create(part)) using (var z = new GZipStream(f, CompressionLevel.Fastest)) { byte[] b = Encoding.UTF8.GetBytes("{\"tick\":" + tick + (pilot != null ? ",\"pilot\":" + pilot.ToJson() : "") + ",\"world\":" + world.ToJson() + "}"); z.Write(b, 0, b.Length); }
            File.Move(part, file, true); Kept++;
        }

        static void Trim(string root)
        {
            var all = new DirectoryInfo(root).GetDirectories(); if (all.Length <= KeepBuilds) return; Array.Sort(all, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
            for (int i = KeepBuilds; i < all.Length; i++) if (DateTime.UtcNow - all[i].LastWriteTimeUtc > TimeSpan.FromHours(3) && all[i].Name.Length == 16) try { all[i].Delete(true); } catch (IOException) { }
        }
    }
}
