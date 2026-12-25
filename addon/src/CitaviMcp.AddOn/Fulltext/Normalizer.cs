using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Culture-independent Unicode normalization, EN/TR/AR folding,
    /// word tokenization, and character n-gram generation (ADR 0003).
    /// </summary>
    public static class Normalizer
    {
        private static readonly Lazy<HashSet<char>> TurkishSpecificChars = new Lazy<HashSet<char>>(() =>
            new HashSet<char>(new[] { 'ğ', 'Ğ', 'ş', 'Ş', 'ı', 'İ' }));

        private static readonly Lazy<HashSet<char>> GermanSpecificChars = new Lazy<HashSet<char>>(() =>
            new HashSet<char>(new[] { 'ä', 'Ä', 'ß' }));

        /// <summary>Lossy normalization for lexical matching (original text is kept untouched for display).</summary>
        public static string NormalizeForMatching(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            var nfkc = ToFormKC(text);
            var sb = new StringBuilder(nfkc.Length);
            var lastWasSpace = true;

            for (var i = 0; i < nfkc.Length; i++)
            {
                var c = nfkc[i];

                if (IsInvisible(c) || IsArabicMark(c)) continue;

                // Arabic-Indic and Extended Arabic-Indic (Persian) digits
                if (c >= '\u0660' && c <= '\u0669')
                {
                    sb.Append((char)('0' + (c - '\u0660')));
                    lastWasSpace = false;
                    continue;
                }
                if (c >= '\u06F0' && c <= '\u06F9')
                {
                    sb.Append((char)('0' + (c - '\u06F0')));
                    lastWasSpace = false;
                    continue;
                }

                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace)
                    {
                        sb.Append(' ');
                        lastWasSpace = true;
                    }
                    continue;
                }

                lastWasSpace = false;

                if (c == 'ß')
                {
                    sb.Append("ss");
                    continue;
                }
                if (c == 'İ' || c == 'I' || c == 'ı' || c == 'i')
                {
                    sb.Append('i');
                    continue;
                }
                if (c == 'أ' || c == 'إ' || c == 'آ' || c == 'ٱ')
                {
                    sb.Append('ا');
                    continue;
                }
                if (c == 'ى')
                {
                    sb.Append('ي');
                    continue;
                }
                if (c == 'ة')
                {
                    sb.Append('ه');
                    continue;
                }

                if (char.IsSurrogate(c)) // half of a pair cannot be decomposed on its own
                {
                    sb.Append(c);
                    continue;
                }

                var decomposed = c.ToString().Normalize(NormalizationForm.FormD);
                for (var j = 0; j < decomposed.Length; j++)
                {
                    var dc = decomposed[j];
                    if (CharUnicodeInfo.GetUnicodeCategory(dc) == UnicodeCategory.NonSpacingMark)
                        continue;

                    if (dc == 'İ' || dc == 'I' || dc == 'ı' || dc == 'i')
                        sb.Append('i');
                    else if (dc == 'أ' || dc == 'إ' || dc == 'آ' || dc == 'ٱ')
                        sb.Append('ا');
                    else if (dc == 'ى')
                        sb.Append('ي');
                    else if (dc == 'ة')
                        sb.Append('ه');
                    else
                        sb.Append(char.ToLowerInvariant(dc));
                }
            }

            if (sb.Length > 0 && sb[sb.Length - 1] == ' ')
                sb.Length -= 1;

            return sb.ToString();
        }

        /// <summary>
        /// Prepares text for an embedding model: unlike <see cref="NormalizeForMatching"/> it keeps case, punctuation
        /// and letter forms, and only drops what costs tokens without adding meaning (harakat, tatweel, invisible characters).
        /// </summary>
        public static string CleanForEmbedding(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            var nfkc = ToFormKC(text);
            var sb = new StringBuilder(nfkc.Length);
            for (var i = 0; i < nfkc.Length; i++)
            {
                var c = nfkc[i];
                if (IsInvisible(c) || IsArabicMark(c)) continue;
                if (!char.IsWhiteSpace(c)) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// NFKC for text of any origin. PDF text layers can contain code points that are no characters (U+FFFF,
        /// unpaired surrogates), and <see cref="string.Normalize(NormalizationForm)"/> throws on them.
        /// </summary>
        internal static string ToFormKC(string text) => ReplaceInvalid(text).Normalize(NormalizationForm.FormKC);

        /// <summary>Replaces unpaired surrogates and noncharacters with U+FFFD; the length stays the same.</summary>
        internal static string ReplaceInvalid(string text)
        {
            char[] fixedChars = null;
            for (var i = 0; i < text.Length; i++)
            {
                if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]))
                {
                    // The last two code points of every plane are noncharacters as well.
                    if ((char.ConvertToUtf32(text[i], text[i + 1]) & 0xFFFE) == 0xFFFE)
                    {
                        fixedChars = fixedChars ?? text.ToCharArray();
                        fixedChars[i] = fixedChars[i + 1] = '\uFFFD';
                    }
                    i++;
                    continue;
                }

                var c = text[i];
                if (!char.IsSurrogate(c) && c < '\uFFFE' && (c < '\uFDD0' || c > '\uFDEF')) continue;
                fixedChars = fixedChars ?? text.ToCharArray();
                fixedChars[i] = '\uFFFD';
            }
            return fixedChars == null ? text : new string(fixedChars);
        }

        // Soft hyphen, zero-width characters, BOM
        private static bool IsInvisible(char c) =>
            c == '\u00AD' || c == '\u200B' || c == '\u200C' || c == '\u200D' || c == '\uFEFF';

        // Arabic harakat and tatweel
        private static bool IsArabicMark(char c) =>
            (c >= '\u064B' && c <= '\u065F') || c == '\u0670' || c == '\u0640';

        /// <summary>Splits normalized text into contiguous alphanumeric word tokens.</summary>
        public static List<string> TokenizeWords(string text)
        {
            var words = new List<string>();
            var norm = NormalizeForMatching(text);
            if (norm.Length == 0) return words;

            var start = -1;
            for (var i = 0; i <= norm.Length; i++)
            {
                var isWordChar = i < norm.Length && char.IsLetterOrDigit(norm[i]);
                if (isWordChar)
                {
                    if (start < 0) start = i;
                }
                else if (start >= 0)
                {
                    words.Add(norm.Substring(start, i - start));
                    start = -1;
                }
            }
            return words;
        }

        /// <summary>
        /// Emits prefixed whole-word tokens ("w:...") and character n-grams ("g:...", n = 3..5)
        /// for BM25 matching across English, German, Turkish, and Arabic.
        /// </summary>
        public static List<string> ExtractTerms(string text)
        {
            var terms = new List<string>();
            var words = TokenizeWords(text);
            for (var wIdx = 0; wIdx < words.Count; wIdx++)
            {
                var w = words[wIdx];
                if (w.Length == 0) continue;

                terms.Add("w:" + w);

                if (w.Length < 3) continue;
                var maxN = Math.Min(5, w.Length);
                for (var n = 3; n <= maxN; n++)
                {
                    for (var i = 0; i <= w.Length - n; i++)
                    {
                        terms.Add("g:" + w.Substring(i, n));
                    }
                }
            }
            return terms;
        }

        /// <summary>Lightweight script/diacritic language detector returning ar, tr, de, en, or hint/unknown.</summary>
        public static string DetectLanguage(string text, IReadOnlyList<string> hints = null)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                var arabicLetters = 0;
                var latinLetters = 0;
                var turkishScore = 0;
                var germanScore = 0;

                for (var i = 0; i < text.Length; i++)
                {
                    var c = text[i];
                    if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\uFB50' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF'))
                    {
                        arabicLetters++;
                    }
                    else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F'))
                    {
                        latinLetters++;
                        if (TurkishSpecificChars.Value.Contains(c)) turkishScore++;
                        if (GermanSpecificChars.Value.Contains(c)) germanScore++;
                    }
                }

                if (arabicLetters > 0 && arabicLetters >= latinLetters)
                    return "ar";

                if (latinLetters > 0)
                {
                    if (turkishScore > 0 && turkishScore >= germanScore) return "tr";
                    if (germanScore > 0) return "de";

                    if (hints != null && hints.Count > 0)
                    {
                        var primary = NormalizeLangCode(hints[0]);
                        if (!string.IsNullOrEmpty(primary)) return primary;
                    }
                    return "en";
                }
            }

            if (hints != null && hints.Count > 0)
            {
                var primary = NormalizeLangCode(hints[0]);
                if (!string.IsNullOrEmpty(primary)) return primary;
            }
            return "unknown";
        }

        private static string NormalizeLangCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;
            var trimmed = code.Trim().ToLowerInvariant();
            var dash = trimmed.IndexOf('-');
            if (dash > 0) trimmed = trimmed.Substring(0, dash);
            return trimmed;
        }
    }
}
