using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CitaviMcp.AddOn.Fulltext
{
    public sealed class ExcludedFile
    {
        public string LocationId { get; set; }
        public string ReferenceId { get; set; }
        public string FileName { get; set; }
    }

    /// <summary>
    /// Attachments the user keeps out of a project's fulltext index, e.g. volumes with a bad text layer.
    /// Stored next to the index folder, not in it, so that clearing the index does not bring their text back.
    /// </summary>
    public static class ExcludedFiles
    {
        public static string GetFilePath(string projectName, string baseDir = null) =>
            IndexStore.GetProjectDir(projectName, baseDir) + ".excluded.tsv";

        public static List<ExcludedFile> Load(string projectName, string baseDir = null)
        {
            var path = GetFilePath(projectName, baseDir);
            var list = new List<ExcludedFile>();
            if (!File.Exists(path)) return list;
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0) continue;
                var parts = line.Split('\t');
                list.Add(new ExcludedFile
                {
                    LocationId = parts[0],
                    ReferenceId = parts.Length > 1 ? parts[1] : string.Empty,
                    FileName = parts.Length > 2 ? parts[2] : string.Empty,
                });
            }
            return list;
        }

        /// <summary>
        /// Adds and removes exclusions and saves the list. Returns the IDs of the references whose files were named.
        /// Throws <see cref="ArgumentException"/>, without saving, when an ID belongs to no file.
        /// </summary>
        public static List<string> Update(
            ManifestDocument manifest,
            IReadOnlyList<string> exclude,
            IReadOnlyList<string> include,
            string baseDir = null)
        {
            var list = Load(manifest.ProjectName, baseDir);
            var affected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var attachments = new Dictionary<string, ExcludedFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in manifest.References)
                foreach (var a in r.Attachments)
                    if (!string.IsNullOrEmpty(a.LocationId))
                        attachments[a.LocationId] = new ExcludedFile { LocationId = a.LocationId, ReferenceId = r.Id, FileName = a.FileName };

            foreach (var id in exclude)
            {
                if (include.Contains(id, StringComparer.OrdinalIgnoreCase))
                    throw new ArgumentException($"File '{id}' is both excluded and included.");
                if (!attachments.TryGetValue(id, out var file)) throw Unknown(id);
                affected.Add(file.ReferenceId);
                if (!list.Any(x => Same(x.LocationId, id))) list.Add(file);
            }

            foreach (var id in include)
            {
                var file = list.FirstOrDefault(x => Same(x.LocationId, id));
                if (file == null && !attachments.TryGetValue(id, out file)) throw Unknown(id);
                affected.Add(file.ReferenceId);
                list.RemoveAll(x => Same(x.LocationId, id));
            }

            Save(manifest.ProjectName, list, baseDir);
            return affected.ToList();
        }

        /// <summary>
        /// Takes the excluded files out of the manifest. The fingerprint of their references changes with that,
        /// so the next build that covers such a reference reads it again.
        /// </summary>
        public static void Apply(ManifestDocument manifest, string baseDir = null)
        {
            var ids = new HashSet<string>(Load(manifest.ProjectName, baseDir).Select(x => x.LocationId), StringComparer.OrdinalIgnoreCase);
            if (ids.Count == 0) return;
            foreach (var r in manifest.References)
                r.Attachments.RemoveAll(a => a.LocationId != null && ids.Contains(a.LocationId));
        }

        private static void Save(string projectName, List<ExcludedFile> list, string baseDir)
        {
            var path = GetFilePath(projectName, baseDir);
            if (list.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllLines(tmp, list.Select(x => string.Join("\t", x.LocationId, x.ReferenceId, x.FileName)), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static ArgumentException Unknown(string id) =>
            new ArgumentException($"No file with locationId '{id}' in this project. citavi_list_attachments lists the IDs.");
    }
}
