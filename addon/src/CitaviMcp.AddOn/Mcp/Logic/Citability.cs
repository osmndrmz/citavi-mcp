using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CitaviMcp.AddOn.Fulltext;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Logic
{
    /// <summary>
    /// Checks whether a PDF passage may become a quotation (docs/CITATION-RULES.md):
    /// 1. In the main text (not abstract, front matter before introduction, or reference list), and
    /// 2. States the work's own finding (no secondary citation in the sentence).
    /// </summary>
    internal static class Citability
    {
        private static readonly Regex AbstractHeading = new Regex(
            @"^\s*(abstract|zusammenfassung|summary|kurzfassung|executive summary|özet|ozet|ملخص|الملخص|مستخلص)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled);

        private static readonly Regex IntroHeading = new Regex(
            @"^\s*(?:1\.?|I\.?)?\s*(introduction|einleitung|einführung|motivation|background|giriş|giris|مقدمة|المقدمة|تمهيد)\b|^\s*1\.?\s+[A-ZÄÖÜÇĞIİÖŞÜ\u0621-\u064A]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled);

        private static readonly Regex ReferencesHeading = new Regex(
            @"^\s*(?:\d+\.?\s*)?(references|bibliography|literatur|literaturverzeichnis|quellenverzeichnis|works cited|kaynakça|kaynakca|kaynaklar|المراجع|المصادر|قائمة المراجع|المصادر والمراجع)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled);

        private static readonly Regex KeywordsLine = new Regex(
            @"^\s*(keywords|key words|schlüsselwörter|schlagwörter|anahtar kelimeler|الكلمات المفتاحية|كلمات مفتاحية)\s*[:.：]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.Compiled);

        private const string Year = @"(?:1[89]|20)\d{2}[a-z]?";
        private const string Name = @"[A-ZÄÖÜ][\w'’\-]+";

        private static readonly (string Name, Regex Pattern)[] CitationPatterns =
        {
            ("numeric", new Regex(@"\[\s*\d+(?:\s*[,;–-]\s*\d+)*\s*\]", RegexOptions.Compiled)),
            ("author-year", new Regex($@"\(\s*(?:e\.g\.,?\s*|z\.\s?B\.\s*|vgl\.\s*|see\s*|cf\.\s*)?{Name}[^()]{{0,80}}?,?\s*{Year}", RegexOptions.Compiled)),
            ("author (year)", new Regex($@"{Name}(?:\s+(?:et al\.|and|und|&)\s*{Name}?)?\s*\(\s*{Year}", RegexOptions.Compiled)),
            ("vgl./cf.", new Regex(@"\b(vgl\.|cf\.|see also|siehe auch|zitiert nach|cited in|according to|nach Angaben von)\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled)),
            ("superscript", new Regex(@"[a-zäöüß\)\.,][¹²³⁴⁵⁶⁷⁸⁹⁰]+", RegexOptions.Compiled)),
        };

        private static readonly Regex HyphenNewline = new Regex(@"(\w)-\s*\n\s*(\w)", RegexOptions.Compiled);
        private static readonly Regex MultiSpace = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Regex PageNumRegex = new Regex(@"(?<![\d.,])(\d{1,4})(?![\d.,%])", RegexOptions.Compiled);

        public static JObject Check(JArray pages, string passage, int? pdfPage = null)
        {
            var rawByPage = new Dictionary<int, string>();
            var normByPage = new Dictionary<int, string>();
            var labelByPage = new Dictionary<int, string>();
            var orderedPages = new List<int>();

            foreach (var item in pages ?? new JArray())
            {
                var p = (int)(item["page"] ?? 0);
                var raw = (string)item["text"] ?? "";
                rawByPage[p] = raw;
                normByPage[p] = Norm(raw);
                labelByPage[p] = (string)item["label"];
                orderedPages.Add(p);
            }

            var foundPage = 0;
            (int Start, int End)? span = null;
            foreach (var page in orderedPages)
            {
                if (pdfPage.HasValue && pdfPage.Value > 0 && page != pdfPage.Value) continue;
                span = Locate(normByPage[page], passage);
                if (span.HasValue)
                {
                    foundPage = page;
                    break;
                }
            }

            if (foundPage == 0 || !span.HasValue)
            {
                return new JObject
                {
                    ["citable"] = JValue.CreateNull(),
                    ["violations"] = new JArray("Passage not found in the PDF text; check not possible."),
                };
            }

            var text = normByPage[foundPage];
            var start = span.Value.Start;
            var end = span.Value.End;
            var sentence = Sentence(text, start, end);
            var violations = new List<string>();
            var citations = new List<string>();

            int NormPos(int page, int rawIndex) => Norm(rawByPage[page].Substring(0, rawIndex)).Length;

            int? introPage = null;
            var introPos = 0;
            foreach (var page in orderedPages.OrderBy(x => x))
            {
                if (page > 4) continue;
                var m = IntroHeading.Match(rawByPage[page]);
                if (m.Success)
                {
                    introPage = page;
                    introPos = NormPos(page, m.Index);
                    break;
                }
            }

            var abstractHeading = AbstractHeading.IsMatch(rawByPage[foundPage]);
            var beforeIntro = introPage.HasValue &&
                              (foundPage < introPage.Value || (foundPage == introPage.Value && start < introPos));

            if (abstractHeading && foundPage <= 3 && beforeIntro)
            {
                violations.Add("The passage is in the abstract. Abstracts are not citable.");
            }
            else if (beforeIntro)
            {
                violations.Add("The passage comes before the introduction (abstract or front matter). Only the main text is citable.");
            }

            if (KeywordsLine.IsMatch(sentence))
                violations.Add("The passage belongs to the keywords, not to the main text.");

            foreach (var page in orderedPages.OrderBy(x => x))
            {
                if (page > foundPage) break;
                var rh = ReferencesHeading.Match(rawByPage[page]);
                if (rh.Success && (page < foundPage || NormPos(page, rh.Index) < start))
                {
                    violations.Add("The passage is in the reference list (bibliography).");
                    break;
                }
            }

            foreach (var cp in CitationPatterns)
            {
                foreach (Match m in cp.Pattern.Matches(sentence))
                    citations.Add($"{cp.Name}: {m.Value.Trim()}");
            }

            if (citations.Count > 0)
            {
                violations.Add("The sentence is backed by another source (secondary citation). Find the primary source and cite that.");
            }

            labelByPage.TryGetValue(foundPage, out var label);
            var printed = !string.IsNullOrEmpty(label) ? label : PrintedPageNumber(text);

            return new JObject
            {
                ["citable"] = violations.Count == 0,
                ["pdfPage"] = foundPage,
                ["printedPage"] = printed == null ? JValue.CreateNull() : (JToken)printed,
                ["sentence"] = sentence.Length > 600 ? sentence.Substring(0, 600) : sentence,
                ["citationsInSentence"] = new JArray(citations),
                ["violations"] = new JArray(violations),
            };
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Normalizer.ToFormKC(s);
            s = HyphenNewline.Replace(s, "$1$2");
            return MultiSpace.Replace(s, " ").Trim();
        }

        private static string Key(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var nfkc = Normalizer.ToFormKC(s);
            var sb = new StringBuilder(nfkc.Length);
            for (var i = 0; i < nfkc.Length; i++)
            {
                var c = nfkc[i];
                if (IsIgnoredKeyChar(c)) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(FoldKeyChar(c));
            }
            return sb.ToString();
        }

        private static (int Start, int End)? Locate(string pageText, string passage)
        {
            var text = Norm(pageText);
            var want = Key(passage);
            if (string.IsNullOrEmpty(want)) return null;

            var positions = new List<int>();
            var keyedChars = new List<char>();
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (IsIgnoredKeyChar(c)) continue;
                if (char.IsLetterOrDigit(c))
                {
                    positions.Add(i);
                    keyedChars.Add(FoldKeyChar(c));
                }
            }

            var keyed = new string(keyedChars.ToArray());
            var prefix = want.Length > 400 ? want.Substring(0, 400) : want;
            var at = keyed.IndexOf(prefix, StringComparison.Ordinal);
            if (at < 0) return null;

            var start = positions[at];
            var end = positions[Math.Min(at + want.Length, positions.Count) - 1] + 1;
            return (start, end);
        }

        private static bool IsIgnoredKeyChar(char c) =>
            (c >= '\u064B' && c <= '\u065F') || c == '\u0670' || c == '\u0640' ||
            c == '\u00AD' || c == '\u200B' || c == '\u200C' || c == '\u200D' || c == '\uFEFF';

        private static char FoldKeyChar(char c)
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

        private static string Sentence(string text, int start, int end)
        {
            var left = Math.Max(
                Math.Max(
                    text.LastIndexOf(". ", start, StringComparison.Ordinal),
                    text.LastIndexOf("؟ ", start, StringComparison.Ordinal)),
                Math.Max(
                    text.LastIndexOf("? ", start, StringComparison.Ordinal),
                    text.LastIndexOf("! ", start, StringComparison.Ordinal)));

            var candidates = new[]
            {
                text.IndexOf(". ", end, StringComparison.Ordinal),
                text.IndexOf("? ", end, StringComparison.Ordinal),
                text.IndexOf("! ", end, StringComparison.Ordinal),
                text.IndexOf("؟ ", end, StringComparison.Ordinal),
            }.Where(i => i >= 0).ToList();

            var right = candidates.Count > 0 ? candidates.Min() + 1 : text.Length;
            var from = left >= 0 ? left + 1 : 0;
            return text.Substring(from, right - from).Trim();
        }

        private static string PrintedPageNumber(string text)
        {
            var head = text.Length > 120 ? text.Substring(0, 120) : text;
            var tail = text.Length > 80 ? text.Substring(text.Length - 80) : text;
            foreach (var chunk in new[] { head, tail })
            {
                var m = PageNumRegex.Match(chunk);
                if (m.Success) return m.Groups[1].Value;
            }
            return null;
        }
    }
}
