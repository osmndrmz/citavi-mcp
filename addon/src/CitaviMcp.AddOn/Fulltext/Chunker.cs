using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Splits extracted pages and reference metadata into page-scoped passages
    /// with section classification and secondary-citation flagging (ADR 0003).
    /// </summary>
    public static class Chunker
    {
        /// <summary>Raise when chunking or section rules change, so that existing indexes are rebuilt.</summary>
        internal const int RulesVersion = 2;

        private const int TargetWords = 250;
        private const int MaxWords = 350;
        private const string YearPattern = @"(?:1[89]|20)\d{2}[a-z]?";
        private const string NamePattern = @"[A-ZÄÖÜÇĞIİÖŞÜ][\w'’\-]+";

        private static readonly Lazy<Regex> AbstractHeading = new Lazy<Regex>(() => new Regex(
            @"^\s*(abstract|zusammenfassung|summary|kurzfassung|executive summary|özet|ozet|ملخص|الملخص|مستخلص)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled));

        private static readonly Lazy<Regex> IntroHeading = new Lazy<Regex>(() => new Regex(
            @"^\s*(?:1\.?|I\.?)?\s*(introduction|einleitung|einführung|motivation|background|giriş|giris|مقدمة|المقدمة|تمهيد)\b|^\s*1\.?\s+[A-ZÄÖÜÇĞIİÖŞÜ\u0621-\u064A]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled));

        private static readonly Lazy<Regex> ReferencesHeading = new Lazy<Regex>(() => new Regex(
            @"^\s*(?:\d+\.?\s*)?(references|bibliography|literatur|literaturverzeichnis|quellenverzeichnis|works cited|kaynakça|kaynakca|kaynaklar|المراجع|المصادر|قائمة المراجع|المصادر والمراجع)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled));

        private static readonly Lazy<Regex> AppendixHeading = new Lazy<Regex>(() => new Regex(
            @"^\s*(?:(?:appendix|anhang)(?:\s+[A-Z0-9]{1,3})?(?:\s*[:.–-].{0,80})?|ekler|ek\s+\d+(?:\s*[:.–-].{0,80})?|(?:ال)?ملاحق|(?:ال)?ملحق(?:\s+رقم)?\s*\(?\s*[0-9\u0660-\u0669]{1,3}\s*\)?(?:\s*[:.–-].{0,80})?)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled));

        private static readonly Lazy<Regex[]> CitationPatterns = new Lazy<Regex[]>(() => new[]
        {
            new Regex(@"\[\s*\d+(?:\s*[,;–-]\s*\d+)*\s*\]", RegexOptions.Compiled),
            new Regex($@"\(\s*(?:e\.g\.,?\s*|z\.\s?B\.\s*|vgl\.\s*|see\s*|cf\.\s*|bkz\.\s*)?{NamePattern}[^()]{{0,80}}?,?\s*{YearPattern}", RegexOptions.Compiled),
            new Regex($@"{NamePattern}(?:\s+(?:et al\.|and|und|ve|&)\s*{NamePattern}?)?\s*\(\s*{YearPattern}", RegexOptions.Compiled),
            new Regex(@"\b(vgl\.|cf\.|see also|siehe auch|zitiert nach|cited in|according to|nach Angaben von|aktaran|bkz\.)\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled),
            new Regex(@"[a-zäöüßçğıöşü\)\.,][¹²³⁴⁵⁶⁷⁸⁹⁰]+", RegexOptions.Compiled),
        });

        public static bool HasSecondaryCitation(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var patterns = CitationPatterns.Value;
            for (var i = 0; i < patterns.Length; i++)
            {
                if (patterns[i].IsMatch(text)) return true;
            }
            return false;
        }

        /// <summary>Chunks pages of one PDF or sidecar without ever crossing a page boundary.</summary>
        public static List<IndexedChunk> ChunkPages(
            string referenceId,
            string locationId,
            IReadOnlyList<PageText> pages,
            string textSource,
            IReadOnlyList<string> hintLanguages = null)
        {
            var chunks = new List<IndexedChunk>();
            if (pages == null || pages.Count == 0) return chunks;

            var introPage = FindIntroPage(pages);
            var activeAutoSection = introPage.HasValue ? "front" : "main";
            // Only end matter turns the rest of a source into references/appendix. Earlier hits are chapter
            // bibliographies or running text, and must not hide the pages after them from the default search.
            var endMatterFrom = pages[pages.Count - 1].Page / 2;
            var safeLocation = string.IsNullOrEmpty(locationId) ? "default" : locationId;

            for (var p = 0; p < pages.Count; p++)
            {
                var page = pages[p];
                var paragraphs = GetEffectiveParagraphs(page);
                if (paragraphs.Count == 0) continue;

                var groups = BuildParagraphGroups(paragraphs);
                for (var g = 0; g < groups.Count; g++)
                {
                    var group = groups[g];
                    var section = ResolveSection(group.ExplicitSection, group.Text, page.Page, introPage, endMatterFrom, ref activeAutoSection);
                    var subTexts = SplitIfTooLong(group.Text, MaxWords);

                    for (var s = 0; s < subTexts.Count; s++)
                    {
                        var text = subTexts[s].Trim();
                        if (text.Length == 0) continue;

                        var idx = chunks.Count;
                        chunks.Add(new IndexedChunk
                        {
                            ChunkId = $"{referenceId}:page:{safeLocation}:{page.Page}:{idx}",
                            ReferenceId = referenceId,
                            LocationId = locationId,
                            SourceType = "page",
                            PdfPage = page.Page,
                            PrintedPage = !string.IsNullOrWhiteSpace(page.Label)
                                ? page.Label
                                : page.Page.ToString(CultureInfo.InvariantCulture),
                            Section = section,
                            Language = Normalizer.DetectLanguage(text, hintLanguages),
                            TextSource = textSource ?? TextSource.Pdf,
                            ParagraphIndex = group.StartParagraphIndex,
                            Text = text,
                            SecondaryClaim = HasSecondaryCitation(text),
                        });
                    }
                }
            }

            return chunks;
        }

        /// <summary>Indexes abstract, notes, and knowledge items attached to a reference.</summary>
        public static List<IndexedChunk> ChunkReferenceExtras(ManifestReference reference)
        {
            var chunks = new List<IndexedChunk>();
            if (reference == null) return chunks;

            if (!string.IsNullOrWhiteSpace(reference.Abstract))
            {
                var parts = SplitIfTooLong(reference.Abstract.Trim(), MaxWords);
                for (var i = 0; i < parts.Count; i++)
                {
                    var text = parts[i].Trim();
                    if (text.Length == 0) continue;
                    chunks.Add(new IndexedChunk
                    {
                        ChunkId = $"{reference.Id}:abstract:{i}",
                        ReferenceId = reference.Id,
                        SourceType = "abstract",
                        PdfPage = 0,
                        Section = "abstract",
                        Language = Normalizer.DetectLanguage(text),
                        TextSource = "citavi",
                        ParagraphIndex = i,
                        Text = text,
                        SecondaryClaim = false,
                    });
                }
            }

            if (!string.IsNullOrWhiteSpace(reference.Notes))
            {
                var parts = SplitIfTooLong(reference.Notes.Trim(), MaxWords);
                for (var i = 0; i < parts.Count; i++)
                {
                    var text = parts[i].Trim();
                    if (text.Length == 0) continue;
                    chunks.Add(new IndexedChunk
                    {
                        ChunkId = $"{reference.Id}:note:{i}",
                        ReferenceId = reference.Id,
                        SourceType = "note",
                        PdfPage = 0,
                        Section = "main",
                        Language = Normalizer.DetectLanguage(text),
                        TextSource = "citavi",
                        ParagraphIndex = i,
                        Text = text,
                        SecondaryClaim = false,
                    });
                }
            }

            if (reference.KnowledgeItems != null)
            {
                for (var k = 0; k < reference.KnowledgeItems.Count; k++)
                {
                    var ki = reference.KnowledgeItems[k];
                    var combined = CombineKnowledgeText(ki);
                    if (string.IsNullOrWhiteSpace(combined)) continue;

                    var kiId = string.IsNullOrWhiteSpace(ki.Id) ? k.ToString(CultureInfo.InvariantCulture) : ki.Id;
                    chunks.Add(new IndexedChunk
                    {
                        ChunkId = $"{reference.Id}:ki:{kiId}",
                        ReferenceId = reference.Id,
                        SourceType = "knowledge",
                        PdfPage = 0,
                        PrintedPage = ki.PageRange,
                        Section = "main",
                        Language = Normalizer.DetectLanguage(combined),
                        TextSource = "citavi",
                        ParagraphIndex = k,
                        Text = combined,
                        SecondaryClaim = false,
                    });
                }
            }

            return chunks;
        }

        private static string CombineKnowledgeText(ManifestKnowledgeItem ki)
        {
            if (ki == null) return string.Empty;
            var hasCore = !string.IsNullOrWhiteSpace(ki.CoreStatement);
            var hasText = !string.IsNullOrWhiteSpace(ki.Text);
            if (hasCore && hasText) return ki.CoreStatement.Trim() + "\n" + ki.Text.Trim();
            if (hasCore) return ki.CoreStatement.Trim();
            if (hasText) return ki.Text.Trim();
            return string.Empty;
        }

        private static int? FindIntroPage(IReadOnlyList<PageText> pages)
        {
            for (var i = 0; i < pages.Count; i++)
            {
                var p = pages[i];
                if (p.Page > 4) continue;
                if (!string.IsNullOrWhiteSpace(p.Text) && IntroHeading.Value.IsMatch(p.Text))
                    return p.Page;
            }
            return null;
        }

        private static List<SidecarParagraph> GetEffectiveParagraphs(PageText page)
        {
            if (page.Paragraphs != null && page.Paragraphs.Count > 0)
            {
                var list = new List<SidecarParagraph>(page.Paragraphs.Count);
                for (var i = 0; i < page.Paragraphs.Count; i++)
                {
                    if (!page.Paragraphs[i].Skipped && !string.IsNullOrWhiteSpace(page.Paragraphs[i].Text))
                        list.Add(page.Paragraphs[i]);
                }
                return list;
            }

            return ReconstructPdfParagraphs(page.Text);
        }

        private static List<SidecarParagraph> ReconstructPdfParagraphs(string rawText)
        {
            var result = new List<SidecarParagraph>();
            if (string.IsNullOrWhiteSpace(rawText)) return result;

            var normalized = rawText.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = normalized.Split('\n');
            var current = new List<string>();
            var paraIdx = 0;

            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0)
                {
                    if (current.Count > 0)
                    {
                        result.Add(new SidecarParagraph(paraIdx++, JoinLinesWithDehyphenation(current), null, false));
                        current.Clear();
                    }
                    continue;
                }

                if (IsHeadingLine(line))
                {
                    if (current.Count > 0)
                    {
                        result.Add(new SidecarParagraph(paraIdx++, JoinLinesWithDehyphenation(current), null, false));
                        current.Clear();
                    }
                    result.Add(new SidecarParagraph(paraIdx++, line, null, false));
                    continue;
                }

                current.Add(line);
            }

            if (current.Count > 0)
                result.Add(new SidecarParagraph(paraIdx, JoinLinesWithDehyphenation(current), null, false));

            return result;
        }

        private static bool IsHeadingLine(string line) =>
            ReferencesHeading.Value.IsMatch(line) ||
            AppendixHeading.Value.IsMatch(line) ||
            IntroHeading.Value.IsMatch(line) ||
            AbstractHeading.Value.IsMatch(line);

        private static string JoinLinesWithDehyphenation(List<string> lines)
        {
            var sb = new StringBuilder(lines[0]);
            for (var i = 1; i < lines.Count; i++)
            {
                var next = lines[i];
                if (next.Length == 0) continue;

                if (sb.Length >= 2 && sb[sb.Length - 1] == '-' &&
                    IsLatinLetter(sb[sb.Length - 2]) && IsLatinLetter(next[0]) && char.IsLower(next[0]))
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

        private static bool IsLatinLetter(char c) =>
            char.IsLetter(c) && ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F'));

        private sealed class ParagraphGroup
        {
            public int StartParagraphIndex;
            public string ExplicitSection;
            public string Text;
        }

        private static List<ParagraphGroup> BuildParagraphGroups(List<SidecarParagraph> paragraphs)
        {
            var groups = new List<ParagraphGroup>();
            var sb = new StringBuilder();
            var wordCount = 0;
            var startIdx = 0;
            string groupSection = null;

            for (var i = 0; i < paragraphs.Count; i++)
            {
                var para = paragraphs[i];
                var paraWords = CountWords(para.Text);

                if (sb.Length > 0 &&
                    (wordCount + paraWords > TargetWords ||
                     !string.Equals(groupSection, para.Section, StringComparison.OrdinalIgnoreCase) ||
                     ReferencesHeading.Value.IsMatch(para.Text) ||
                     AppendixHeading.Value.IsMatch(para.Text) ||
                     IntroHeading.Value.IsMatch(para.Text)))
                {
                    groups.Add(new ParagraphGroup
                    {
                        StartParagraphIndex = startIdx,
                        ExplicitSection = groupSection,
                        Text = sb.ToString(),
                    });
                    sb.Clear();
                    wordCount = 0;
                }

                if (sb.Length == 0)
                {
                    startIdx = para.Index;
                    groupSection = para.Section;
                }
                else
                {
                    sb.Append("\n\n");
                }

                sb.Append(para.Text);
                wordCount += paraWords;
            }

            if (sb.Length > 0)
            {
                groups.Add(new ParagraphGroup
                {
                    StartParagraphIndex = startIdx,
                    ExplicitSection = groupSection,
                    Text = sb.ToString(),
                });
            }

            return groups;
        }

        private static string ResolveSection(
            string explicitSection,
            string text,
            int pageNumber,
            int? introPage,
            int endMatterFrom,
            ref string activeAutoSection)
        {
            if (!string.IsNullOrWhiteSpace(explicitSection))
                return explicitSection.ToLowerInvariant();

            if (ReferencesHeading.Value.IsMatch(text))
            {
                if (pageNumber >= endMatterFrom) activeAutoSection = "references";
                return "references";
            }

            if (string.Equals(activeAutoSection, "references", StringComparison.Ordinal))
                return "references";

            if (AppendixHeading.Value.IsMatch(text))
            {
                if (pageNumber >= endMatterFrom) activeAutoSection = "appendix";
                return "appendix";
            }

            if (string.Equals(activeAutoSection, "appendix", StringComparison.Ordinal))
                return "appendix";

            if (IntroHeading.Value.IsMatch(text) || (introPage.HasValue && pageNumber > introPage.Value))
            {
                activeAutoSection = "main";
                return "main";
            }

            if (pageNumber <= 3 && AbstractHeading.Value.IsMatch(text) && !string.Equals(activeAutoSection, "main", StringComparison.Ordinal))
                return "abstract";

            return activeAutoSection;
        }

        private static List<string> SplitIfTooLong(string text, int maxWords)
        {
            var words = CountWords(text);
            if (words <= maxWords) return new List<string> { text };

            var sentences = SplitSentences(text);
            if (sentences.Count <= 1) return SplitByWordCount(text, TargetWords);

            var result = new List<string>();
            var sb = new StringBuilder();
            var count = 0;

            for (var i = 0; i < sentences.Count; i++)
            {
                var sent = sentences[i];
                var sentWords = CountWords(sent);
                if (sentWords > maxWords)
                {
                    if (sb.Length > 0)
                    {
                        result.Add(sb.ToString().Trim());
                        sb.Clear();
                        count = 0;
                    }
                    result.AddRange(SplitByWordCount(sent, TargetWords));
                    continue;
                }

                if (sb.Length > 0 && count + sentWords > maxWords)
                {
                    result.Add(sb.ToString().Trim());
                    sb.Clear();
                    count = 0;
                }

                if (sb.Length > 0) sb.Append(' ');
                sb.Append(sent);
                count += sentWords;
            }

            if (sb.Length > 0) result.Add(sb.ToString().Trim());
            return result;
        }

        private static List<string> SplitSentences(string text)
        {
            var list = new List<string>();
            var start = 0;
            for (var i = 0; i < text.Length - 1; i++)
            {
                var c = text[i];
                if ((c == '.' || c == '?' || c == '!' || c == '؟') && char.IsWhiteSpace(text[i + 1]))
                {
                    var len = i + 1 - start;
                    if (len > 0) list.Add(text.Substring(start, len).Trim());
                    start = i + 2;
                }
            }
            if (start < text.Length)
            {
                var tail = text.Substring(start).Trim();
                if (tail.Length > 0) list.Add(tail);
            }
            return list;
        }

        private static List<string> SplitByWordCount(string text, int targetWords)
        {
            var parts = new List<string>();
            var words = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i += targetWords)
            {
                var take = Math.Min(targetWords, words.Length - i);
                parts.Add(string.Join(" ", words, i, take));
            }
            return parts;
        }

        private static int CountWords(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            var count = 0;
            var inWord = false;
            for (var i = 0; i < text.Length; i++)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    inWord = false;
                }
                else if (!inWord)
                {
                    inWord = true;
                    count++;
                }
            }
            return count;
        }
    }
}
