using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Binary persistence for per-project fulltext indexes under %APPDATA%\citavi-mcp\index\.
    /// Pure BCL only.
    /// </summary>
    public static class IndexStore
    {
        private const string Magic = "CMIX";
        private const int FormatVersion = 1;

        public static string DefaultBaseDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "citavi-mcp", "index");

        public static string GetProjectDir(string projectName, string baseDir = null)
        {
            var root = string.IsNullOrWhiteSpace(baseDir) ? DefaultBaseDir : baseDir;
            return Path.Combine(root, ComputeProjectKey(projectName));
        }

        public static string GetIndexFilePath(string projectName, string baseDir = null) =>
            Path.Combine(GetProjectDir(projectName, baseDir), "chunks.bin");

        public static string ComputeProjectKey(string projectName)
        {
            var name = string.IsNullOrWhiteSpace(projectName) ? "default" : projectName.Trim();
            var sb = new StringBuilder(name.Length);
            for (var i = 0; i < name.Length && sb.Length < 40; i++)
            {
                var c = name[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                    sb.Append(char.ToLowerInvariant(c));
                else if (char.IsWhiteSpace(c))
                    sb.Append('-');
            }
            var slug = sb.Length > 0 ? sb.ToString().Trim('-') : "project";
            if (slug.Length == 0) slug = "project";

            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(name));
                var hex = new StringBuilder(8);
                for (var i = 0; i < 4; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return slug + "-" + hex;
            }
        }

        public static string ComputeReferenceFingerprint(ManifestReference r, string sidecarPath, DateTime? sidecarWriteUtc)
        {
            var sb = new StringBuilder();
            sb.Append("rules").Append(Chunker.RulesVersion).Append('|');
            sb.Append(r.Id ?? "").Append('|');
            sb.Append(r.Abstract ?? "").Append('|');
            sb.Append(r.Notes ?? "").Append('|');

            if (r.Attachments != null)
            {
                for (var i = 0; i < r.Attachments.Count; i++)
                {
                    var a = r.Attachments[i];
                    sb.Append(a.LocationId ?? "").Append(':');
                    sb.Append(a.FileName ?? "").Append(':');
                    sb.Append(a.AvailableLocally ? '1' : '0').Append(':');
                    sb.Append(a.FileSize).Append(':');
                    sb.Append(a.LastWriteUtcTicks).Append(';');
                }
            }

            if (r.KnowledgeItems != null)
            {
                for (var i = 0; i < r.KnowledgeItems.Count; i++)
                {
                    var k = r.KnowledgeItems[i];
                    sb.Append(k.Id ?? "").Append(':');
                    sb.Append(k.CoreStatement ?? "").Append(':');
                    sb.Append(k.Text ?? "").Append(':');
                    sb.Append(k.PageRange ?? "").Append(';');
                }
            }

            sb.Append('|').Append(sidecarPath ?? "");
            sb.Append('|').Append(sidecarWriteUtc.HasValue ? sidecarWriteUtc.Value.Ticks : 0L);

            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(hash.Length * 2);
                for (var i = 0; i < hash.Length; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        public static bool Exists(string projectName, string baseDir = null) =>
            File.Exists(GetIndexFilePath(projectName, baseDir));

        public static void Clear(string projectName, string baseDir = null)
        {
            var dir = GetProjectDir(projectName, baseDir);
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }

        public static void Save(LoadedIndex index, string baseDir = null)
        {
            if (index == null) throw new ArgumentNullException(nameof(index));
            var filePath = GetIndexFilePath(index.ProjectName, baseDir);
            var dir = Path.GetDirectoryName(filePath);
            Directory.CreateDirectory(dir);

            var tmpPath = filePath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var bw = new BinaryWriter(fs, Encoding.UTF8))
                {
                    bw.Write(Encoding.ASCII.GetBytes(Magic));
                    bw.Write(FormatVersion);
                    WriteString(bw, index.ProjectName);
                    WriteString(bw, index.LastBuiltUtc);

                    bw.Write(index.References.Count);
                    for (var i = 0; i < index.References.Count; i++)
                    {
                        var r = index.References[i];
                        WriteString(bw, r.ReferenceId);
                        WriteString(bw, r.ShortTitle);
                        WriteString(bw, r.Title);
                        WriteString(bw, r.Year);
                        WriteStringList(bw, r.Authors);
                        WriteStringList(bw, r.Categories);
                        WriteStringList(bw, r.Keywords);
                        WriteString(bw, r.Fingerprint);
                        WriteString(bw, r.TextSource);
                        WriteString(bw, r.SidecarPath);
                        WriteString(bw, r.Status);
                        bw.Write(r.ChunkCount);
                        WriteString(bw, r.Error);

                        var diags = r.Diagnostics ?? new List<SidecarDiagnostic>();
                        bw.Write(diags.Count);
                        for (var d = 0; d < diags.Count; d++)
                        {
                            var diag = diags[d];
                            WriteString(bw, diag.Code);
                            bw.Write((int)diag.Severity);
                            WriteString(bw, diag.Message);
                            bw.Write(diag.Page ?? -1);
                        }
                    }

                    bw.Write(index.Chunks.Count);
                    for (var i = 0; i < index.Chunks.Count; i++)
                    {
                        var c = index.Chunks[i];
                        WriteString(bw, c.ChunkId);
                        WriteString(bw, c.ReferenceId);
                        WriteString(bw, c.LocationId);
                        WriteString(bw, c.SourceType);
                        bw.Write(c.PdfPage);
                        WriteString(bw, c.PrintedPage);
                        WriteString(bw, c.Section);
                        WriteString(bw, c.Language);
                        WriteString(bw, c.TextSource);
                        bw.Write(c.ParagraphIndex);
                        WriteString(bw, c.Text);
                        bw.Write(c.SecondaryClaim);
                    }
                }

                if (File.Exists(filePath)) File.Delete(filePath);
                File.Move(tmpPath, filePath);
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { /* ignore */ }
                throw;
            }
        }

        public static LoadedIndex Load(string projectName, string baseDir = null)
        {
            var filePath = GetIndexFilePath(projectName, baseDir);
            if (!File.Exists(filePath)) return null;

            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var br = new BinaryReader(fs, Encoding.UTF8))
            {
                var magic = Encoding.ASCII.GetString(br.ReadBytes(4));
                if (!string.Equals(magic, Magic, StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid index file header.");
                var version = br.ReadInt32();
                if (version != FormatVersion)
                    throw new InvalidDataException($"Unsupported index format version {version}.");

                var index = new LoadedIndex
                {
                    ProjectName = ReadString(br),
                    LastBuiltUtc = ReadString(br),
                };

                var refCount = br.ReadInt32();
                for (var i = 0; i < refCount; i++)
                {
                    var r = new IndexedReferenceState
                    {
                        ReferenceId = ReadString(br),
                        ShortTitle = ReadString(br),
                        Title = ReadString(br),
                        Year = ReadString(br),
                        Authors = ReadStringList(br),
                        Categories = ReadStringList(br),
                        Keywords = ReadStringList(br),
                        Fingerprint = ReadString(br),
                        TextSource = ReadString(br),
                        SidecarPath = ReadString(br),
                        Status = ReadString(br),
                        ChunkCount = br.ReadInt32(),
                        Error = ReadString(br),
                    };

                    var diagCount = br.ReadInt32();
                    for (var d = 0; d < diagCount; d++)
                    {
                        var code = ReadString(br);
                        var sev = (SidecarSeverity)br.ReadInt32();
                        var msg = ReadString(br);
                        var pg = br.ReadInt32();
                        r.Diagnostics.Add(new SidecarDiagnostic(code, sev, msg, pg >= 0 ? pg : (int?)null));
                    }

                    index.References.Add(r);
                }

                var chunkCount = br.ReadInt32();
                for (var i = 0; i < chunkCount; i++)
                {
                    index.Chunks.Add(new IndexedChunk
                    {
                        ChunkId = ReadString(br),
                        ReferenceId = ReadString(br),
                        LocationId = ReadString(br),
                        SourceType = ReadString(br),
                        PdfPage = br.ReadInt32(),
                        PrintedPage = ReadString(br),
                        Section = ReadString(br),
                        Language = ReadString(br),
                        TextSource = ReadString(br),
                        ParagraphIndex = br.ReadInt32(),
                        Text = ReadString(br),
                        SecondaryClaim = br.ReadBoolean(),
                    });
                }

                index.RebuildLookups();
                return index;
            }
        }

        private static void WriteString(BinaryWriter bw, string value)
        {
            if (value == null)
            {
                bw.Write(false);
                return;
            }
            bw.Write(true);
            bw.Write(value);
        }

        private static string ReadString(BinaryReader br) =>
            br.ReadBoolean() ? br.ReadString() : null;

        private static void WriteStringList(BinaryWriter bw, List<string> values)
        {
            if (values == null)
            {
                bw.Write(0);
                return;
            }
            bw.Write(values.Count);
            for (var i = 0; i < values.Count; i++) WriteString(bw, values[i]);
        }

        private static List<string> ReadStringList(BinaryReader br)
        {
            var count = br.ReadInt32();
            var list = new List<string>(count);
            for (var i = 0; i < count; i++) list.Add(ReadString(br));
            return list;
        }
    }
}
