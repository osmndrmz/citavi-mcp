using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CitaviMcp.AddOn.Fulltext;

namespace CitaviMcp.AddOn.Mcp.Logic
{
    /// <summary>Pure helpers for importing PDF markup and renaming attachments.</summary>
    internal static class PdfAnnotationText
    {
        /// <summary>
        /// The text under a text markup: all words whose center lies inside one of the quads
        /// (minX, minY, maxX, maxY), in the reading order of the page. Words split by a hyphen
        /// at a line end are joined.
        /// Right-to-left words can be stored in visual order; each such line is put into the order
        /// in which it occurs in <paramref name="pageText"/> (the text of the page in reading order).
        /// </summary>
        public static string TextInQuads(IReadOnlyList<PageWord> words, IReadOnlyList<double[]> quads, string pageText = null)
        {
            var covered = words.Where(w =>
            {
                var x = (w.X1 + w.X2) / 2;
                var y = (w.Y1 + w.Y2) / 2;
                return quads.Any(q => x >= q[0] && x <= q[2] && y >= q[1] && y <= q[3]);
            });
            var pageKey = DuplicateKey(pageText);
            var text = new StringBuilder();
            foreach (var line in covered.GroupBy(w => w.Line))
            {
                var part = LineText(line.Select(w => w.Text).ToList(), pageKey);
                if (text.Length > 0)
                {
                    var hyphenated = text.Length > 1 && text[text.Length - 1] == '-' && char.IsLetter(text[text.Length - 2])
                                     && part.Length > 0 && char.IsLower(part[0]);
                    if (hyphenated) text.Length--;
                    else text.Append(' ');
                }
                text.Append(part);
            }
            return text.ToString().Trim();
        }

        private static string LineText(List<string> words, string pageKey)
        {
            var asStored = string.Join(" ", words);
            if (pageKey.Length == 0 || !words.Any(IsRightToLeft)) return asStored;

            var turned = words.Select(w => IsRightToLeft(w) ? new string(w.Reverse().ToArray()) : w).ToList();
            var candidates = new[]
            {
                asStored,
                string.Join(" ", words.AsEnumerable().Reverse()),
                string.Join(" ", turned.AsEnumerable().Reverse()),
                string.Join(" ", turned),
            };
            return candidates.FirstOrDefault(c => pageKey.Contains(DuplicateKey(c))) ?? asStored;
        }

        /// <summary>Hebrew and Arabic blocks, including the Arabic presentation forms.</summary>
        private static bool IsRightToLeft(string word) =>
            word.Any(c => (c >= '\u0590' && c <= '\u08FF') || (c >= '\uFB1D' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFC'));

        /// <summary>Key to recognize a quotation that already exists: letters and digits only, lower case.</summary>
        public static string DuplicateKey(string text) =>
            new string((text ?? "").Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        /// <summary>
        /// The file name to give an attachment: a plain name without folders, keeping the current extension.
        /// </summary>
        public static string AttachmentFileName(string requested, string currentName)
        {
            var name = (requested ?? "").Trim();
            if (name.Length == 0) throw new ArgumentException("The new file name is empty.");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..")
                throw new ArgumentException("Pass a file name only, without folders or characters that Windows does not allow.");

            var extension = Path.GetExtension(currentName ?? "");
            if (extension.Length == 0 || name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return name;

            // "Ibn Qudama, vol. 2" has a dot but no file extension; ".txt" for a PDF is a real conflict.
            var given = Path.GetExtension(name);
            var looksLikeExtension = given.Length >= 2 && given.Length <= 5 && given.Skip(1).All(char.IsLetterOrDigit)
                                     && given.Skip(1).Any(char.IsLetter);
            if (looksLikeExtension)
                throw new ArgumentException($"The extension must stay '{extension}'.");
            return name + extension;
        }
    }
}
