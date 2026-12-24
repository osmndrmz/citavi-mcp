using System;
using System.Collections.Generic;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Cuts an indexed passage into quotable pieces, so that a search hit can point to the sentence that answers the
    /// query instead of a whole page. Every piece is an exact substring of the passage. Classical Arabic prints often
    /// have no full stops, so long stretches are cut at weaker marks and finally by length.
    /// </summary>
    public static class PassageSplitter
    {
        private const int MinWords = 5;
        private const int MaxWords = 40;

        public static List<string> Split(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            var start = -1;      // first character of the piece being built
            var words = 0;
            var weakEnd = -1;    // end of the last clause inside the piece
            var weakWords = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (char.IsWhiteSpace(text[i])) continue;
                if (start < 0) start = i;
                var wordEnd = i;
                while (wordEnd < text.Length && !char.IsWhiteSpace(text[wordEnd])) wordEnd++;
                words++;

                var last = text[wordEnd - 1];
                if (words >= MinWords && (last == '.' || last == '?' || last == '!' || last == '؟'))
                {
                    result.Add(text.Substring(start, wordEnd - start));
                    start = -1;
                    words = 0;
                    weakEnd = -1;
                }
                else if (words >= MaxWords)
                {
                    var end = weakEnd > 0 ? weakEnd : wordEnd;
                    result.Add(text.Substring(start, end - start));
                    words = weakEnd > 0 ? words - weakWords : 0;
                    start = -1;
                    if (words > 0)
                    {
                        start = end;
                        while (char.IsWhiteSpace(text[start])) start++;
                    }
                    weakEnd = -1;
                }
                else if (words >= MinWords && (last == '،' || last == ',' || last == '؛' || last == ';' || last == ':'))
                {
                    weakEnd = wordEnd;
                    weakWords = words;
                }
                i = wordEnd - 1;
            }

            if (start >= 0)
            {
                var rest = text.Substring(start).TrimEnd();
                if (rest.Length > 0) result.Add(rest);
            }
            return result;
        }

        /// <summary>Index of the piece sharing most query terms (word search without embeddings); shorter wins a tie.</summary>
        public static int BestByWords(IReadOnlyList<string> pieces, IReadOnlyList<string> queries)
        {
            var terms = new HashSet<string>(StringComparer.Ordinal);
            for (var q = 0; q < queries.Count; q++) terms.UnionWith(Normalizer.ExtractTerms(queries[q]));

            var best = -1;
            var bestShared = 0;
            for (var i = 0; i < pieces.Count; i++)
            {
                var shared = new HashSet<string>(Normalizer.ExtractTerms(pieces[i]), StringComparer.Ordinal);
                shared.IntersectWith(terms);
                if (shared.Count > bestShared ||
                    (shared.Count == bestShared && best >= 0 && pieces[i].Length < pieces[best].Length))
                {
                    best = i;
                    bestShared = shared.Count;
                }
            }
            return best;
        }
    }
}
