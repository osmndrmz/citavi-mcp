using System;
using System.Collections.Generic;
using CitaviMcp.AddOn.Fulltext;
using CitaviMcp.AddOn.Mcp.Logic;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class PdfAnnotationTextTests
    {
        private static PageWord Word(string text, int line, double x) =>
            new PageWord { Text = text, Line = line, X1 = x, X2 = x + 10, Y1 = 100 - line * 10, Y2 = 108 - line * 10 };

        [Fact]
        public void TextInQuads_TakesOnlyCoveredWordsAndJoinsHyphenation()
        {
            var words = new List<PageWord> { Word("before", 0, 0), Word("respon-", 0, 20), Word("sibility", 1, 0), Word("after", 1, 20) };
            var quads = new List<double[]> { new double[] { 18, 99, 32, 109 }, new double[] { 0, 89, 11, 99 } };

            Assert.Equal("responsibility", PdfAnnotationText.TextInQuads(words, quads));
        }

        [Fact]
        public void TextInQuads_PutsVisuallyStoredArabicIntoReadingOrder()
        {
            var words = new List<PageWord> { Word("\u0644\u0627\u0632\u064A", 0, 0), Word("\u0631\u0631\u0636\u0644\u0627", 0, 20) };
            var quads = new List<double[]> { new double[] { 0, 90, 40, 110 } };

            Assert.Equal("\u0627\u0644\u0636\u0631\u0631 \u064A\u0632\u0627\u0644",
                PdfAnnotationText.TextInQuads(words, quads, "\u0627\u0644\u0636\u0631\u0631 \u064A\u0632\u0627\u0644\n"));
        }

        [Fact]
        public void DuplicateKey_IgnoresSpacingPunctuationAndCase()
        {
            Assert.Equal(PdfAnnotationText.DuplicateKey("The  rule, applies."), PdfAnnotationText.DuplicateKey("the rule applies"));
            Assert.Equal("", PdfAnnotationText.DuplicateKey(" … "));
        }

        private static void Rejected(string requested)
        {
            try { PdfAnnotationText.AttachmentFileName(requested, "old.pdf"); }
            catch (ArgumentException) { return; }
            Assert.True(false, "Expected the name to be rejected: " + requested);
        }

        [Fact]
        public void AttachmentFileName_KeepsExtensionAndRejectsFolders()
        {
            Assert.Equal("Book, vol. 2.pdf", PdfAnnotationText.AttachmentFileName("Book, vol. 2", "old.pdf"));
            Assert.Equal("new.PDF", PdfAnnotationText.AttachmentFileName("new.PDF", "old.pdf"));
            Rejected("new.txt");
            Rejected(@"..\new");
            Rejected("  ");
        }
    }
}
