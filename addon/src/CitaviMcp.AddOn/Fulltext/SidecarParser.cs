using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Parses and validates version-1 fulltext sidecar files (docs/FULLTEXT-SIDECAR.md).
    /// Pure BCL only; static lookup tables are created lazily.
    /// </summary>
    public static class SidecarParser
    {
        private const string MagicHeader = "%%fulltext-sidecar 1";
        private const string HeaderEnd = "%%end";

        private static readonly Lazy<UTF8Encoding> StrictUtf8 =
            new Lazy<UTF8Encoding>(() => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));

        private static readonly Lazy<HashSet<string>> ValidSections = new Lazy<HashSet<string>>(() =>
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "front", "abstract", "main", "references", "appendix",
            });

        private static readonly Lazy<HashSet<string>> ReversedArabicWords = new Lazy<HashSet<string>>(() =>
            new HashSet<string>(StringComparer.Ordinal)
            {
                "نم", "يف", "ىلع", "ىلإ", "اذه", "ذه", "يذلا", "يتلا", "تلا",
            });

        private static readonly Lazy<HashSet<string>> LogicalArabicWords = new Lazy<HashSet<string>>(() =>
            new HashSet<string>(StringComparer.Ordinal)
            {
                "من", "في", "على", "إلى", "هذا", "هذه", "الذي", "التي",
            });

        /// <summary>Parses a sidecar file from disk. Missing files return an error document.</summary>
        public static SidecarDocument ParseFile(string path)
        {
            var bytes = File.ReadAllBytes(path);
            return ParseBytes(bytes, path);
        }

        /// <summary>Parses raw UTF-8 bytes of a sidecar file.</summary>
        public static SidecarDocument ParseBytes(byte[] bytes, string path = null)
        {
            string raw;
            try
            {
                raw = StrictUtf8.Value.GetString(bytes ?? new byte[0]);
            }
            catch (DecoderFallbackException ex)
            {
                return new SidecarDocument(
                    path,
                    null,
                    new List<PageText>(),
                    new List<SidecarDiagnostic>
                    {
                        new SidecarDiagnostic("invalid_encoding", SidecarSeverity.Error, "Sidecar is not valid UTF-8: " + ex.Message),
                    });
            }

            if (raw.Length > 0 && raw[0] == '\uFEFF')
                raw = raw.Substring(1);

            raw = raw.Replace("\r\n", "\n").Replace('\r', '\n');

            var diagnostics = new List<SidecarDiagnostic>();
            SidecarHeader header = null;
            var body = raw;

            if (TryReadHeader(raw, diagnostics, out header, out var bodyStartOffset))
            {
                body = bodyStartOffset < raw.Length ? raw.Substring(bodyStartOffset) : string.Empty;
            }

            if (header != null && !string.IsNullOrEmpty(header.PageSeparator) &&
                !string.Equals(header.PageSeparator, "ff", StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(new SidecarDiagnostic(
                    "unsupported_page_separator",
                    SidecarSeverity.Error,
                    $"Unsupported page-separator '{header.PageSeparator}'. Only 'ff' is supported in version 1."));
            }

            var pages = ParsePages(body, header);
            return new SidecarDocument(path, header, pages, diagnostics);
        }

        /// <summary>
        /// Reads only the header from the beginning of a file (~4 KB) for fast hash matching.
        /// Returns null if the file has no valid header or cannot be decoded as UTF-8.
        /// </summary>
        public static SidecarHeader ReadHeaderOnly(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                byte[] buffer;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var len = (int)Math.Min(fs.Length, 4096);
                    buffer = new byte[len];
                    var read = 0;
                    while (read < len)
                    {
                        var n = fs.Read(buffer, read, len - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read != len) Array.Resize(ref buffer, read);
                }

                // A multi-byte UTF-8 sequence could be split right at the 4096-byte boundary;
                // trim any trailing incomplete continuation bytes before strict decoding.
                var validLen = TrimTrailingIncompleteUtf8(buffer);
                if (validLen < buffer.Length) Array.Resize(ref buffer, validLen);

                var text = StrictUtf8.Value.GetString(buffer);
                if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
                text = text.Replace("\r\n", "\n").Replace('\r', '\n');

                var diags = new List<SidecarDiagnostic>();
                return TryReadHeader(text, diags, out var header, out _) ? header : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Validates a parsed sidecar against the PDF's page count, hash, and timestamps.</summary>
        public static void Validate(
            SidecarDocument doc,
            int? expectedPdfPageCount,
            string actualPdfSha256,
            DateTime? pdfLastWriteUtc,
            DateTime? sidecarLastWriteUtc,
            bool? pdfHasContent = null)
        {
            if (doc == null) return;

            var pageCount = doc.Pages.Count;
            if (doc.Header != null && doc.Header.PdfPages.HasValue && pageCount != doc.Header.PdfPages.Value)
            {
                doc.Diagnostics.Add(new SidecarDiagnostic(
                    "page_count_mismatch",
                    SidecarSeverity.Error,
                    $"Sidecar declares pdf-pages={doc.Header.PdfPages.Value}, but contains {pageCount} page(s)."));
            }
            else if (expectedPdfPageCount.HasValue && expectedPdfPageCount.Value > 0 && pageCount != expectedPdfPageCount.Value)
            {
                doc.Diagnostics.Add(new SidecarDiagnostic(
                    "page_count_mismatch",
                    SidecarSeverity.Error,
                    $"Sidecar has {pageCount} page(s), but PDF has {expectedPdfPageCount.Value} page(s)."));
            }

            if (doc.Header != null && !string.IsNullOrEmpty(doc.Header.PdfSha256) && !string.IsNullOrEmpty(actualPdfSha256))
            {
                if (!string.Equals(doc.Header.PdfSha256, actualPdfSha256, StringComparison.OrdinalIgnoreCase))
                {
                    doc.Diagnostics.Add(new SidecarDiagnostic(
                        "hash_mismatch",
                        SidecarSeverity.Error,
                        "Sidecar pdf-sha256 does not match the PDF file."));
                }
            }
            else if ((doc.Header == null || string.IsNullOrEmpty(doc.Header.PdfSha256)) &&
                     pdfLastWriteUtc.HasValue && sidecarLastWriteUtc.HasValue &&
                     sidecarLastWriteUtc.Value < pdfLastWriteUtc.Value)
            {
                doc.Diagnostics.Add(new SidecarDiagnostic(
                    "stale",
                    SidecarSeverity.Warning,
                    "Sidecar has no pdf-sha256 and is older than the PDF file."));
            }

            if (pageCount > 0 && pdfHasContent != false)
            {
                var emptyPages = 0;
                for (var i = 0; i < pageCount; i++)
                {
                    if (string.IsNullOrWhiteSpace(doc.Pages[i].Text)) emptyPages++;
                }
                if (emptyPages * 2 > pageCount)
                {
                    doc.Diagnostics.Add(new SidecarDiagnostic(
                        "mostly_empty",
                        SidecarSeverity.Warning,
                        $"More than half of the sidecar pages are empty ({emptyPages}/{pageCount})."));
                }
            }

            for (var i = 0; i < pageCount; i++)
            {
                var page = doc.Pages[i];
                if (LooksLikeReversedArabic(page.Text))
                {
                    doc.Diagnostics.Add(new SidecarDiagnostic(
                        "reversed_text_suspected",
                        SidecarSeverity.Warning,
                        $"Page {page.Page} contains Arabic text whose character order looks visual/reversed.",
                        page.Page));
                }
            }
        }

        private static bool TryReadHeader(
            string raw,
            List<SidecarDiagnostic> diagnostics,
            out SidecarHeader header,
            out int bodyStartOffset)
        {
            header = null;
            bodyStartOffset = 0;

            var firstNl = raw.IndexOf('\n');
            var firstLine = (firstNl >= 0 ? raw.Substring(0, firstNl) : raw).TrimEnd();
            if (!string.Equals(firstLine, MagicHeader, StringComparison.Ordinal))
                return false;

            if (firstNl < 0)
            {
                header = new SidecarHeader(1, Array.Empty<string>(), null, null, null, null, null, null,
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                bodyStartOffset = raw.Length;
                return true;
            }

            var pos = firstNl + 1;
            var languages = new List<string>();
            string pdfSha256 = null;
            int? pdfPages = null;
            string pageSeparator = null;
            int? printedPageOffset = null;
            string generator = null;
            string created = null;
            var extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var foundEnd = false;
            while (pos <= raw.Length)
            {
                var nl = pos < raw.Length ? raw.IndexOf('\n', pos) : -1;
                var lineEnd = nl >= 0 ? nl : raw.Length;
                var line = raw.Substring(pos, lineEnd - pos);
                pos = nl >= 0 ? nl + 1 : raw.Length + 1;

                var trimmed = line.Trim();
                if (string.Equals(trimmed, HeaderEnd, StringComparison.Ordinal))
                {
                    foundEnd = true;
                    bodyStartOffset = nl >= 0 ? nl + 1 : raw.Length;
                    break;
                }

                if (string.IsNullOrEmpty(trimmed)) continue;

                var colon = line.IndexOf(':');
                if (colon <= 0) continue;

                var key = line.Substring(0, colon).Trim();
                var value = line.Substring(colon + 1).Trim();

                if (string.Equals(key, "lang", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var part in value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var lang = part.Trim();
                        if (lang.Length > 0) languages.Add(lang);
                    }
                }
                else if (string.Equals(key, "pdf-sha256", StringComparison.OrdinalIgnoreCase))
                {
                    pdfSha256 = string.IsNullOrWhiteSpace(value) ? null : value.ToLowerInvariant();
                }
                else if (string.Equals(key, "pdf-pages", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPages))
                        pdfPages = parsedPages;
                }
                else if (string.Equals(key, "page-separator", StringComparison.OrdinalIgnoreCase))
                {
                    pageSeparator = value;
                }
                else if (string.Equals(key, "printed-page-offset", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOffset))
                        printedPageOffset = parsedOffset;
                }
                else if (string.Equals(key, "generator", StringComparison.OrdinalIgnoreCase))
                {
                    generator = value;
                }
                else if (string.Equals(key, "created", StringComparison.OrdinalIgnoreCase))
                {
                    created = value;
                }
                else
                {
                    extra[key] = value;
                }
            }

            if (!foundEnd)
                bodyStartOffset = raw.Length;

            header = new SidecarHeader(
                1,
                languages,
                pdfSha256,
                pdfPages,
                pageSeparator,
                printedPageOffset,
                generator,
                created,
                extra);
            return true;
        }

        private static List<PageText> ParsePages(string body, SidecarHeader header)
        {
            var pages = new List<PageText>();
            if (string.IsNullOrEmpty(body)) return pages;

            var rawPages = SplitFormFeedPages(body);
            string currentSection = null;
            var offset = header?.PrintedPageOffset;

            for (var i = 0; i < rawPages.Count; i++)
            {
                var pageNumber = i + 1;
                var pageRaw = rawPages[i];

                // A form feed is commonly followed by a single newline before the next page's content/directives.
                if (i > 0 && pageRaw.Length > 0 && pageRaw[0] == '\n')
                    pageRaw = pageRaw.Substring(1);

                var lines = pageRaw.Split('\n');
                var startLine = 0;
                string label = null;

                // Skip leading blank lines only to check the first line of the page for %%label.
                while (startLine < lines.Length && string.IsNullOrWhiteSpace(lines[startLine]))
                    startLine++;

                if (startLine < lines.Length && TryParseLabelDirective(lines[startLine], out var explicitLabel))
                {
                    label = explicitLabel;
                    startLine++;
                }
                else
                {
                    startLine = 0;
                }

                if (label == null && offset.HasValue)
                    label = (pageNumber + offset.Value).ToString(CultureInfo.InvariantCulture);

                var paragraphs = ParseParagraphs(lines, startLine, ref currentSection);
                var renderedParts = new List<string>();
                for (var p = 0; p < paragraphs.Count; p++)
                {
                    if (!paragraphs[p].Skipped && paragraphs[p].Text.Length > 0)
                        renderedParts.Add(paragraphs[p].Text);
                }

                pages.Add(new PageText(pageNumber, label, string.Join("\n\n", renderedParts), paragraphs));
            }

            return pages;
        }

        private static List<string> SplitFormFeedPages(string body)
        {
            var parts = new List<string>(body.Split('\f'));
            // A trailing \f (optionally followed by whitespace/newlines only) after the last page is allowed
            // and must not create a phantom trailing empty page.
            if (parts.Count > 1 && string.IsNullOrWhiteSpace(parts[parts.Count - 1]))
            {
                var last = parts[parts.Count - 1];
                var onlyNewlinesOrSpaces = true;
                for (var i = 0; i < last.Length; i++)
                {
                    if (last[i] != '\n' && last[i] != ' ' && last[i] != '\t')
                    {
                        onlyNewlinesOrSpaces = false;
                        break;
                    }
                }
                if (onlyNewlinesOrSpaces)
                    parts.RemoveAt(parts.Count - 1);
            }
            return parts;
        }

        private static List<SidecarParagraph> ParseParagraphs(string[] lines, int startLine, ref string currentSection)
        {
            var blocks = new List<List<string>>();
            List<string> current = null;

            for (var i = startLine; i < lines.Length; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    if (current != null)
                    {
                        blocks.Add(current);
                        current = null;
                    }
                    continue;
                }
                if (current == null) current = new List<string>();
                current.Add(line.Trim());
            }
            if (current != null) blocks.Add(current);

            var paragraphs = new List<SidecarParagraph>();
            var pendingSkip = false;
            var paraIndex = 0;

            for (var b = 0; b < blocks.Count; b++)
            {
                var block = blocks[b];
                var contentLines = new List<string>();
                var skipThis = pendingSkip;
                pendingSkip = false;

                for (var l = 0; l < block.Count; l++)
                {
                    var line = block[l];
                    if (contentLines.Count == 0 && TryParseSectionDirective(line, out var sec))
                    {
                        currentSection = sec;
                        continue;
                    }
                    if (contentLines.Count == 0 && IsSkipDirective(line))
                    {
                        skipThis = true;
                        continue;
                    }
                    contentLines.Add(line);
                }

                if (contentLines.Count == 0)
                {
                    // Standalone %%skip followed by a blank line applies to the next paragraph.
                    if (skipThis) pendingSkip = true;
                    continue;
                }

                var joined = JoinParagraphLines(contentLines);
                if (joined.Length == 0) continue;

                paragraphs.Add(new SidecarParagraph(paraIndex++, joined, currentSection, skipThis));
            }

            return paragraphs;
        }

        private static string JoinParagraphLines(List<string> lines)
        {
            if (lines.Count == 0) return string.Empty;
            var sb = new StringBuilder(lines[0]);
            for (var i = 1; i < lines.Count; i++)
            {
                var next = lines[i];
                if (next.Length == 0) continue;

                if (sb.Length >= 2 && sb[sb.Length - 1] == '-' &&
                    IsLatinLetter(sb[sb.Length - 2]) && IsLatinLowercaseLetter(next[0]))
                {
                    sb.Length -= 1;
                    sb.Append(next);
                }
                else
                {
                    sb.Append(' ').Append(next);
                }
            }
            return sb.ToString();
        }

        private static bool TryParseLabelDirective(string line, out string label)
        {
            label = null;
            var trimmed = (line ?? string.Empty).Trim();
            if (!trimmed.StartsWith("%%label", StringComparison.Ordinal)) return false;
            if (trimmed.Length == 7) return false;
            if (!char.IsWhiteSpace(trimmed[7])) return false;
            label = trimmed.Substring(7).Trim();
            return label.Length > 0;
        }

        private static bool TryParseSectionDirective(string line, out string section)
        {
            section = null;
            var trimmed = (line ?? string.Empty).Trim();
            if (!trimmed.StartsWith("%%section", StringComparison.Ordinal)) return false;
            if (trimmed.Length <= 9 || !char.IsWhiteSpace(trimmed[9])) return false;
            var candidate = trimmed.Substring(9).Trim();
            if (!ValidSections.Value.Contains(candidate)) return false;
            section = candidate.ToLowerInvariant();
            return true;
        }

        private static bool IsSkipDirective(string line) =>
            string.Equals((line ?? string.Empty).Trim(), "%%skip", StringComparison.Ordinal);

        private static bool IsLatinLetter(char c) =>
            char.IsLetter(c) && ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F'));

        private static bool IsLatinLowercaseLetter(char c) =>
            IsLatinLetter(c) && char.IsLower(c);

        private static bool LooksLikeReversedArabic(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;

            var arabicCount = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\uFB50' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF'))
                    arabicCount++;
            }
            if (arabicCount < 30) return false;

            var reversedScore = 0;
            var logicalScore = 0;
            var wordStart = -1;

            for (var i = 0; i <= text.Length; i++)
            {
                var isArabic = i < text.Length && IsArabicBaseOrPresentation(text[i]);
                if (isArabic)
                {
                    if (wordStart < 0) wordStart = i;
                }
                else if (wordStart >= 0)
                {
                    var word = StripArabicMarks(text.Substring(wordStart, i - wordStart));
                    wordStart = -1;
                    if (word.Length < 2) continue;

                    if (ReversedArabicWords.Value.Contains(word)) reversedScore += 2;
                    if (LogicalArabicWords.Value.Contains(word)) logicalScore += 2;

                    if (word.Length >= 4)
                    {
                        if (word.EndsWith("لا", StringComparison.Ordinal)) reversedScore++;
                        if (word.StartsWith("ال", StringComparison.Ordinal)) logicalScore++;
                    }
                }
            }

            return reversedScore >= 3 && reversedScore > logicalScore * 2;
        }

        private static bool IsArabicBaseOrPresentation(char c) =>
            (c >= '\u0621' && c <= '\u064A') ||
            (c >= '\u064B' && c <= '\u065F') ||
            c == '\u0670' || c == '\u0671' ||
            (c >= '\uFB50' && c <= '\uFDFF') ||
            (c >= '\uFE70' && c <= '\uFEFF');

        private static string StripArabicMarks(string word)
        {
            var nfkc = word.Normalize(NormalizationForm.FormKC);
            var sb = new StringBuilder(nfkc.Length);
            for (var i = 0; i < nfkc.Length; i++)
            {
                var c = nfkc[i];
                if ((c >= '\u064B' && c <= '\u065F') || c == '\u0670' || c == '\u0640') continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static int TrimTrailingIncompleteUtf8(byte[] buffer)
        {
            var len = buffer.Length;
            if (len == 0) return 0;

            var check = Math.Min(len, 4);
            for (var back = 1; back <= check; back++)
            {
                var b = buffer[len - back];
                if ((b & 0x80) == 0) return len; // ASCII ends cleanly
                if ((b & 0xC0) == 0xC0)
                {
                    var expected = (b & 0xE0) == 0xC0 ? 2 : (b & 0xF0) == 0xE0 ? 3 : 4;
                    return back < expected ? len - back : len;
                }
            }
            return len;
        }
    }
}
