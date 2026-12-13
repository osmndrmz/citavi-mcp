using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>Outcome of locating a fulltext sidecar for a PDF.</summary>
    public sealed class SidecarMatchResult
    {
        public string SidecarPath { get; }
        public string MatchedBy { get; }
        public List<SidecarDiagnostic> Diagnostics { get; }

        public SidecarMatchResult(string sidecarPath, string matchedBy, List<SidecarDiagnostic> diagnostics = null)
        {
            SidecarPath = sidecarPath;
            MatchedBy = matchedBy;
            Diagnostics = diagnostics ?? new List<SidecarDiagnostic>();
        }
    }

    /// <summary>
    /// Locates a matching fulltext sidecar using the lookup and matching rules
    /// defined in docs/FULLTEXT-SIDECAR.md section 1.
    /// </summary>
    public static class SidecarLocator
    {
        public static SidecarMatchResult Locate(
            PdfSourceDescriptor pdf,
            string fulltextFolder,
            IReadOnlyList<PdfSourceDescriptor> allProjectPdfs = null)
        {
            if (pdf == null) return new SidecarMatchResult(null, null);

            var diagnostics = new List<SidecarDiagnostic>();
            var folderSources = BuildFolderSources(pdf, fulltextFolder);
            var attached = pdf.AttachedTextFiles ?? Array.Empty<AttachedTextCandidate>();

            // 1. Stem match: <stem>.txt
            var stem = !string.IsNullOrWhiteSpace(pdf.OriginalFileName)
                ? Path.GetFileNameWithoutExtension(pdf.OriginalFileName)
                : (!string.IsNullOrWhiteSpace(pdf.LocalPath) ? Path.GetFileNameWithoutExtension(pdf.LocalPath) : null);

            if (!string.IsNullOrWhiteSpace(stem))
            {
                var stemFileName = stem + ".txt";
                var folderStemPath = FindFileInFolders(folderSources, stemFileName);
                var attachedStemPath = FindAttachedText(attached, stemFileName);

                if (folderStemPath != null)
                {
                    if (IsStemAmbiguousAcrossProject(stem, pdf, allProjectPdfs))
                    {
                        diagnostics.Add(new SidecarDiagnostic(
                            "ambiguous",
                            SidecarSeverity.Error,
                            $"Sidecar '{stemFileName}' matches more than one PDF by stem; disambiguate using <referenceId>.txt or pdf-sha256."));
                    }
                    else
                    {
                        return new SidecarMatchResult(folderStemPath, "stem", diagnostics);
                    }
                }
                else if (attachedStemPath != null)
                {
                    if (IsStemAmbiguousOnSameReference(stem, pdf, allProjectPdfs))
                    {
                        diagnostics.Add(new SidecarDiagnostic(
                            "ambiguous",
                            SidecarSeverity.Error,
                            $"Attached sidecar '{stemFileName}' matches more than one PDF on reference {pdf.ReferenceId}; disambiguate using <referenceId>.<locationId>.txt or pdf-sha256."));
                    }
                    else
                    {
                        return new SidecarMatchResult(attachedStemPath, "stem", diagnostics);
                    }
                }
            }

            // 2. Reference ID match: <referenceId>.<locationId>.txt, then <referenceId>.txt
            if (!string.IsNullOrWhiteSpace(pdf.ReferenceId))
            {
                if (!string.IsNullOrWhiteSpace(pdf.LocationId))
                {
                    var refLocName = $"{pdf.ReferenceId}.{pdf.LocationId}.txt";
                    var refLocPath = FindFileInFolders(folderSources, refLocName) ?? FindAttachedText(attached, refLocName);
                    if (refLocPath != null)
                        return new SidecarMatchResult(refLocPath, "reference_id", diagnostics);
                }

                var refName = $"{pdf.ReferenceId}.txt";
                var refPath = FindFileInFolders(folderSources, refName) ?? FindAttachedText(attached, refName);
                if (refPath != null)
                    return new SidecarMatchResult(refPath, "reference_id", diagnostics);
            }

            // 3. Hash match: sidecar header pdf-sha256 equals SHA-256 of the PDF
            if (!string.IsNullOrWhiteSpace(pdf.LocalPath) && File.Exists(pdf.LocalPath))
            {
                var candidateTxtFiles = CollectCandidateTxtFiles(folderSources, attached);
                if (candidateTxtFiles.Count > 0)
                {
                    var pdfHash = ComputeSha256Hex(pdf.LocalPath);
                    for (var i = 0; i < candidateTxtFiles.Count; i++)
                    {
                        var candidate = candidateTxtFiles[i];
                        var header = SidecarParser.ReadHeaderOnly(candidate);
                        if (header != null && !string.IsNullOrEmpty(header.PdfSha256) &&
                            string.Equals(header.PdfSha256, pdfHash, StringComparison.OrdinalIgnoreCase))
                        {
                            return new SidecarMatchResult(candidate, "hash", diagnostics);
                        }
                    }
                }
            }

            return new SidecarMatchResult(null, null, diagnostics);
        }

        /// <summary>Computes lowercase hexadecimal SHA-256 of a file.</summary>
        public static string ComputeSha256Hex(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (var i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static List<string> BuildFolderSources(PdfSourceDescriptor pdf, string fulltextFolder)
        {
            var dirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(pdf.LocalPath))
            {
                var pdfDir = Path.GetDirectoryName(pdf.LocalPath);
                if (!string.IsNullOrEmpty(pdfDir) && Directory.Exists(pdfDir))
                {
                    dirs.Add(pdfDir);
                    var sub = Path.Combine(pdfDir, "fulltext");
                    if (Directory.Exists(sub)) dirs.Add(sub);
                }
            }
            if (!string.IsNullOrWhiteSpace(fulltextFolder) && Directory.Exists(fulltextFolder))
            {
                var already = false;
                for (var i = 0; i < dirs.Count; i++)
                {
                    if (string.Equals(dirs[i], fulltextFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        already = true;
                        break;
                    }
                }
                if (!already) dirs.Add(fulltextFolder);
            }
            return dirs;
        }

        private static string FindFileInFolders(List<string> folders, string fileName)
        {
            for (var i = 0; i < folders.Count; i++)
            {
                var candidate = Path.Combine(folders[i], fileName);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        private static string FindAttachedText(IReadOnlyList<AttachedTextCandidate> attached, string targetFileName)
        {
            for (var i = 0; i < attached.Count; i++)
            {
                var item = attached[i];
                if (string.IsNullOrWhiteSpace(item.LocalPath) || !File.Exists(item.LocalPath)) continue;
                var name = !string.IsNullOrWhiteSpace(item.FileName) ? item.FileName : Path.GetFileName(item.LocalPath);
                if (string.Equals(name, targetFileName, StringComparison.OrdinalIgnoreCase))
                    return item.LocalPath;
            }
            return null;
        }

        private static List<string> CollectCandidateTxtFiles(List<string> folders, IReadOnlyList<AttachedTextCandidate> attached)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new List<string>();

            for (var i = 0; i < folders.Count; i++)
            {
                try
                {
                    var found = Directory.GetFiles(folders[i], "*.txt", SearchOption.TopDirectoryOnly);
                    Array.Sort(found, StringComparer.OrdinalIgnoreCase);
                    for (var j = 0; j < found.Length; j++)
                    {
                        if (seen.Add(found[j])) files.Add(found[j]);
                    }
                }
                catch
                {
                    // Ignore unreadable directories.
                }
            }

            for (var i = 0; i < attached.Count; i++)
            {
                var p = attached[i].LocalPath;
                if (!string.IsNullOrWhiteSpace(p) && File.Exists(p) && seen.Add(p))
                    files.Add(p);
            }

            return files;
        }

        private static bool IsStemAmbiguousAcrossProject(
            string stem,
            PdfSourceDescriptor current,
            IReadOnlyList<PdfSourceDescriptor> allProjectPdfs)
        {
            if (allProjectPdfs == null || allProjectPdfs.Count <= 1) return false;
            var matches = 0;
            for (var i = 0; i < allProjectPdfs.Count; i++)
            {
                var other = allProjectPdfs[i];
                if (other == null) continue;
                var otherStem = GetStem(other);
                if (!string.IsNullOrWhiteSpace(otherStem) &&
                    string.Equals(otherStem, stem, StringComparison.OrdinalIgnoreCase))
                {
                    matches++;
                    if (matches > 1) return true;
                }
            }
            return false;
        }

        private static bool IsStemAmbiguousOnSameReference(
            string stem,
            PdfSourceDescriptor current,
            IReadOnlyList<PdfSourceDescriptor> allProjectPdfs)
        {
            if (allProjectPdfs == null || allProjectPdfs.Count <= 1 || string.IsNullOrWhiteSpace(current.ReferenceId))
                return false;
            var matches = 0;
            for (var i = 0; i < allProjectPdfs.Count; i++)
            {
                var other = allProjectPdfs[i];
                if (other == null || !string.Equals(other.ReferenceId, current.ReferenceId, StringComparison.OrdinalIgnoreCase))
                    continue;
                var otherStem = GetStem(other);
                if (!string.IsNullOrWhiteSpace(otherStem) &&
                    string.Equals(otherStem, stem, StringComparison.OrdinalIgnoreCase))
                {
                    matches++;
                    if (matches > 1) return true;
                }
            }
            return false;
        }

        private static string GetStem(PdfSourceDescriptor d)
        {
            if (!string.IsNullOrWhiteSpace(d.OriginalFileName))
                return Path.GetFileNameWithoutExtension(d.OriginalFileName);
            if (!string.IsNullOrWhiteSpace(d.LocalPath))
                return Path.GetFileNameWithoutExtension(d.LocalPath);
            return null;
        }
    }
}
