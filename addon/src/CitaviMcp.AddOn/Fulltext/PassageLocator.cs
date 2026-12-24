using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>One word of a PDF page with its line number and rectangle (PDF coordinates, origin bottom left).</summary>
    public sealed class PageWord
    {
        public string Text { get; set; }
        public int Line { get; set; }
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
    }

    /// <summary>
    /// Finds a passage among the words of a page and returns the words it covers. Unlike a string search in the PDF it
    /// does not depend on spaces, harakat, letter variants, footnote numbers, line breaks, or on the direction in which
    /// Arabic words and letters are stored in the text layer.
    /// </summary>
    public static class PassageLocator
    {
        private const int MinLetters = 8;
        private const int MinTermLetters = 3;
        private const int AnchorLetters = 20;
        private const double AnchorLengthTolerance = 0.15;

        /// <summary>All occurrences, each as the covered words in reading order.</summary>
        public static List<List<PageWord>> Locate(IReadOnlyList<PageWord> words, string passage)
        {
            var wanted = Letters(passage);
            if (words == null || words.Count == 0 || wanted.Length < MinLetters) return new List<List<PageWord>>();

            var layouts = new List<Layout> { new Layout(words, reverseLetters: false) };
            if (wanted.Any(IsArabic))
            {
                var rightToLeft = words.GroupBy(w => w.Line).OrderBy(g => g.Key).SelectMany(g => g.OrderByDescending(w => w.X2)).ToList();
                layouts.Add(new Layout(rightToLeft, reverseLetters: false));
                layouts.Add(new Layout(rightToLeft, reverseLetters: true));
            }

            foreach (var layout in layouts)
            {
                var exact = layout.FindExact(wanted);
                if (exact.Count > 0) return exact;
            }
            foreach (var layout in layouts)
            {
                var anchored = layout.FindByAnchors(wanted);
                if (anchored != null) return new List<List<PageWord>> { anchored };
            }
            return new List<List<PageWord>>();
        }

        /// <summary>
        /// The words of a page that contain one of the search terms, in either letter direction. Single words are too
        /// short for <see cref="Locate"/>, which joins the page into one string and would match across word borders.
        /// </summary>
        public static List<PageWord> LocateTerms(IReadOnlyList<PageWord> words, IEnumerable<string> terms, int maxWords)
        {
            var wanted = (terms ?? Enumerable.Empty<string>()).Select(Letters).Where(t => t.Length >= MinTermLetters).Distinct().ToList();
            if (words == null || wanted.Count == 0) return new List<PageWord>();

            // Short words such as "bir" or "the" would cover the page when the query also has telling ones.
            if (wanted.Any(t => t.Length > MinTermLetters)) wanted.RemoveAll(t => t.Length == MinTermLetters && !t.Any(IsArabic));

            var letters = words.Select(w => Letters(w.Text)).ToList();
            // Arabic words carry prefixes, words in Latin letters mostly suffixes: "mal" is not meant to find "normal".
            var matches = Matching((word, term) => term.Any(IsArabic) ? Contains(word, term) : word.StartsWith(term, StringComparison.Ordinal));
            if (matches.Count == 0) matches = Matching(Contains);
            if (matches.Count == 0) matches = Matching((word, term) => term.Any(IsArabic) && Contains(word, new string(term.Reverse().ToArray())));
            return matches;

            List<PageWord> Matching(Func<string, string, bool> isMatch) =>
                words.Where((_, i) => wanted.Any(t => isMatch(letters[i], t))).Take(maxWords).ToList();
        }

        private static bool Contains(string word, string term) => word.IndexOf(term, StringComparison.Ordinal) >= 0;

        /// <summary>One rectangle (minX, minY, maxX, maxY) per line.</summary>
        public static List<double[]> LineRectangles(IEnumerable<PageWord> words) =>
            words.GroupBy(w => w.Line)
                .Select(g => new[] { g.Min(w => w.X1), g.Min(w => w.Y1), g.Max(w => w.X2), g.Max(w => w.Y2) })
                .ToList();

        private static bool IsArabic(char c) => c >= '\u0600' && c <= '\u06FF';

        private static string Letters(string text)
        {
            var normalized = Normalizer.NormalizeForMatching(text);
            var sb = new StringBuilder(normalized.Length);
            for (var i = 0; i < normalized.Length; i++)
            {
                if (char.IsLetter(normalized[i])) sb.Append(normalized[i]);
            }
            return sb.ToString();
        }

        /// <summary>The page as one string of letters, with the word each letter belongs to.</summary>
        private sealed class Layout
        {
            private readonly IReadOnlyList<PageWord> _words;
            private readonly List<int> _wordOfLetter = new List<int>();
            private readonly string _letters;

            public Layout(IReadOnlyList<PageWord> words, bool reverseLetters)
            {
                _words = words;
                var sb = new StringBuilder();
                for (var w = 0; w < words.Count; w++)
                {
                    var letters = Letters(words[w].Text);
                    if (reverseLetters) letters = new string(letters.Reverse().ToArray());
                    sb.Append(letters);
                    for (var i = 0; i < letters.Length; i++) _wordOfLetter.Add(w);
                }
                _letters = sb.ToString();
            }

            public List<List<PageWord>> FindExact(string wanted)
            {
                var result = new List<List<PageWord>>();
                var at = _letters.IndexOf(wanted, StringComparison.Ordinal);
                while (at >= 0)
                {
                    result.Add(WordsBetween(at, at + wanted.Length - 1));
                    at = _letters.IndexOf(wanted, at + wanted.Length, StringComparison.Ordinal);
                }
                return result;
            }

            /// <summary>Accepts a passage whose beginning, end and length match although a letter in between differs.</summary>
            public List<PageWord> FindByAnchors(string wanted)
            {
                if (wanted.Length < 3 * AnchorLetters) return null;
                var head = _letters.IndexOf(wanted.Substring(0, AnchorLetters), StringComparison.Ordinal);
                if (head < 0) return null;
                var tail = _letters.IndexOf(wanted.Substring(wanted.Length - AnchorLetters), head, StringComparison.Ordinal);
                if (tail < 0) return null;

                var end = tail + AnchorLetters;
                return Math.Abs(end - head - wanted.Length) <= wanted.Length * AnchorLengthTolerance
                    ? WordsBetween(head, end - 1)
                    : null;
            }

            private List<PageWord> WordsBetween(int firstLetter, int lastLetter)
            {
                var from = _wordOfLetter[firstLetter];
                var to = _wordOfLetter[lastLetter];
                var result = new List<PageWord>(to - from + 1);
                for (var i = from; i <= to; i++) result.Add(_words[i]);
                return result;
            }
        }
    }
}
