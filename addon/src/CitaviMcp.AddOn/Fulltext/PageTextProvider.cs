using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Unified page-text provider: returns validated fulltext sidecar pages first,
    /// falling back to the PDF's own text layer (or no_text).
    /// </summary>
    public static class PageTextProvider
    {
        private static readonly Lazy<Regex> MultiWhitespace =
            new Lazy<Regex>(() => new Regex(@"\s+", RegexOptions.Compiled));

        /// <summary>
        /// Attempts to load and validate a sidecar for <paramref name="pdf"/> without performing
        /// full PDF text extraction. Returns null if no valid sidecar is available, populating
        /// <paramref name="diagnostics"/> with any locator or validation diagnostics.
        /// </summary>
        public static PageTextResult TryGetSidecarPages(
            PdfSourceDescriptor pdf,
            IPdfTextExtractor extractor,
            string fulltextFolder,
            IReadOnlyList<PdfSourceDescriptor> allProjectPdfs,
            out List<SidecarDiagnostic> diagnostics,
            int fromPage = 1,
            int toPage = 0,
            int maxChars = 300000)
        {
            diagnostics = new List<SidecarDiagnostic>();
            if (pdf == null) return null;

            var match = SidecarLocator.Locate(pdf, fulltextFolder, allProjectPdfs);
            if (match.Diagnostics != null && match.Diagnostics.Count > 0)
                diagnostics.AddRange(match.Diagnostics);

            if (string.IsNullOrEmpty(match.SidecarPath))
                return null;

            var doc = SidecarParser.ParseFile(match.SidecarPath);
            if (match.Diagnostics != null && match.Diagnostics.Count > 0)
                doc.Diagnostics.InsertRange(0, match.Diagnostics);

            var hasLocalPdf = !string.IsNullOrWhiteSpace(pdf.LocalPath) && File.Exists(pdf.LocalPath);
            int? expectedPdfPages = null;
            if (hasLocalPdf && extractor != null)
            {
                try { expectedPdfPages = extractor.GetPageCount(pdf.LocalPath); }
                catch { /* PDF engine not loaded or unreadable; allow sidecar without PDF page check */ }
            }

            string actualSha = null;
            if (hasLocalPdf && doc.Header != null && !string.IsNullOrEmpty(doc.Header.PdfSha256))
            {
                actualSha = SidecarLocator.ComputeSha256Hex(pdf.LocalPath);
            }

            DateTime? pdfWriteUtc = hasLocalPdf ? File.GetLastWriteTimeUtc(pdf.LocalPath) : (DateTime?)null;
            DateTime? sidecarWriteUtc = File.Exists(match.SidecarPath) ? File.GetLastWriteTimeUtc(match.SidecarPath) : (DateTime?)null;

            SidecarParser.Validate(doc, expectedPdfPages, actualSha, pdfWriteUtc, sidecarWriteUtc);
            diagnostics = doc.Diagnostics;

            if (doc.HasErrors)
                return null;

            var sliced = SlicePages(doc.Pages, fromPage, toPage, maxChars, out var truncated);
            var fileName = !string.IsNullOrWhiteSpace(pdf.OriginalFileName)
                ? pdf.OriginalFileName
                : (!string.IsNullOrWhiteSpace(pdf.LocalPath) ? Path.GetFileName(pdf.LocalPath) : Path.GetFileName(match.SidecarPath));

            return new PageTextResult(
                TextSource.Sidecar,
                fileName,
                doc.Pages.Count,
                truncated,
                sliced,
                match.SidecarPath,
                doc.Diagnostics);
        }

        /// <summary>Returns pages from a valid sidecar if present, else from the PDF text layer.</summary>
        public static PageTextResult GetPages(
            PdfSourceDescriptor pdf,
            IPdfTextExtractor extractor,
            string fulltextFolder,
            IReadOnlyList<PdfSourceDescriptor> allProjectPdfs = null,
            int fromPage = 1,
            int toPage = 0,
            int maxChars = 300000)
        {
            var sidecar = TryGetSidecarPages(
                pdf,
                extractor,
                fulltextFolder,
                allProjectPdfs,
                out var diagnostics,
                fromPage,
                toPage,
                maxChars);

            if (sidecar != null)
                return sidecar;

            var fileName = !string.IsNullOrWhiteSpace(pdf?.OriginalFileName)
                ? pdf.OriginalFileName
                : (!string.IsNullOrWhiteSpace(pdf?.LocalPath) ? Path.GetFileName(pdf.LocalPath) : null);

            if (pdf == null || string.IsNullOrWhiteSpace(pdf.LocalPath) || !File.Exists(pdf.LocalPath) || extractor == null)
            {
                return new PageTextResult(
                    TextSource.NoText,
                    fileName,
                    0,
                    false,
                    new List<PageText>(),
                    null,
                    diagnostics);
            }

            var extracted = extractor.Extract(pdf.LocalPath, fromPage, toPage, maxChars);
            var hasText = false;
            if (extracted.Pages != null)
            {
                for (var i = 0; i < extracted.Pages.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(extracted.Pages[i].Text))
                    {
                        hasText = true;
                        break;
                    }
                }
            }

            return new PageTextResult(
                hasText ? TextSource.Pdf : TextSource.NoText,
                fileName,
                extracted.PageCount,
                extracted.Truncated,
                extracted.Pages ?? new List<PageText>(),
                null,
                diagnostics);
        }

        /// <summary>Searches normalized page text (used when serving results from a sidecar).</summary>
        public static List<PageTextHit> FindInPages(IReadOnlyList<PageText> pages, string query, int page = 0, int limit = 20)
        {
            var hits = new List<PageTextHit>();
            if (pages == null || string.IsNullOrWhiteSpace(query) || limit <= 0) return hits;

            var needle = CollapseForSearch(query, out _);
            if (needle.Length == 0) return hits;

            for (var p = 0; p < pages.Count && hits.Count < limit; p++)
            {
                var item = pages[p];
                if (page > 0 && item.Page != page) continue;
                if (string.IsNullOrEmpty(item.Text)) continue;

                var haystack = CollapseForSearch(item.Text, out var map);
                var searchFrom = 0;
                while (hits.Count < limit && searchFrom <= haystack.Length - needle.Length)
                {
                    var idx = haystack.IndexOf(needle, searchFrom, StringComparison.Ordinal);
                    if (idx < 0) break;

                    var rawStart = map[idx];
                    var rawEndIdx = Math.Min(idx + needle.Length - 1, map.Count - 1);
                    var rawEnd = map[rawEndIdx] + 1;
                    while (rawEnd < item.Text.Length && !char.IsWhiteSpace(item.Text[rawEnd]) &&
                           !char.IsPunctuation(item.Text[rawEnd]) && rawEnd - rawStart < needle.Length + 8)
                    {
                        // Keep trailing combining marks attached to the matched base character.
                        if (char.GetUnicodeCategory(item.Text[rawEnd]) == System.Globalization.UnicodeCategory.NonSpacingMark)
                            rawEnd++;
                        else
                            break;
                    }

                    var matched = item.Text.Substring(rawStart, rawEnd - rawStart).Trim();
                    var context = BuildContext(item.Text, rawStart, rawEnd, 200);
                    hits.Add(new PageTextHit(item.Page, matched, context));

                    searchFrom = idx + needle.Length;
                }
            }

            return hits;
        }

        private static List<PageText> SlicePages(
            IReadOnlyList<PageText> pages,
            int fromPage,
            int toPage,
            int maxChars,
            out bool truncated)
        {
            truncated = false;
            var result = new List<PageText>();
            var start = Math.Max(1, fromPage);
            var end = toPage <= 0 || toPage > pages.Count ? pages.Count : toPage;
            var total = 0;

            for (var i = 0; i < pages.Count; i++)
            {
                var p = pages[i];
                if (p.Page < start || p.Page > end) continue;
                if (maxChars > 0 && total + p.Text.Length > maxChars)
                {
                    truncated = true;
                    break;
                }
                total += p.Text.Length;
                result.Add(p);
            }

            return result;
        }

        private static string CollapseForSearch(string input, out List<int> rawIndices)
        {
            var sb = new StringBuilder(input.Length);
            rawIndices = new List<int>(input.Length);
            var lastWasSpace = true;

            for (var i = 0; i < input.Length; i++)
            {
                var c = input[i];
                if (c == '\u00AD' || c == '\u200B' || c == '\u200C' || c == '\u200D' || c == '\uFEFF')
                    continue;

                // Strip Arabic harakat and tatweel for tolerant search matching.
                if ((c >= '\u064B' && c <= '\u065F') || c == '\u0670' || c == '\u0640')
                    continue;

                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace)
                    {
                        sb.Append(' ');
                        rawIndices.Add(i);
                        lastWasSpace = true;
                    }
                    continue;
                }

                lastWasSpace = false;
                var decomposed = Normalizer.ReplaceInvalid(c.ToString()).Normalize(NormalizationForm.FormKD);
                for (var j = 0; j < decomposed.Length; j++)
                {
                    var dc = decomposed[j];
                    if (CharUnicodeInfo.GetUnicodeCategory(dc) == UnicodeCategory.NonSpacingMark)
                        continue;
                    sb.Append(FoldChar(dc));
                    rawIndices.Add(i);
                }
            }

            if (sb.Length > 0 && sb[sb.Length - 1] == ' ')
            {
                sb.Length -= 1;
                rawIndices.RemoveAt(rawIndices.Count - 1);
            }

            return sb.ToString();
        }

        private static char FoldChar(char c)
        {
            switch (c)
            {
                case 'İ':
                case 'I':
                case 'ı':
                    return 'i';
                case 'أ':
                case 'إ':
                case 'آ':
                case 'ٱ':
                    return 'ا';
                case 'ى':
                    return 'ي';
                case 'ة':
                    return 'ه';
                default:
                    return char.ToLowerInvariant(c);
            }
        }

        private static string BuildContext(string text, int start, int end, int maxLen)
        {
            var pad = Math.Max(20, (maxLen - (end - start)) / 2);
            var ctxStart = Math.Max(0, start - pad);
            var ctxEnd = Math.Min(text.Length, end + pad);
            var snippet = MultiWhitespace.Value.Replace(text.Substring(ctxStart, ctxEnd - ctxStart), " ").Trim();
            if (snippet.Length > maxLen) snippet = snippet.Substring(0, maxLen).TrimEnd() + "...";
            return snippet;
        }
    }
}
