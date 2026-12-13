using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CitaviMcp.AddOn.Fulltext;
using CitaviMcp.AddOn.Mcp;
using CitaviMcp.AddOn.Mcp.Tools;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class FulltextPhase1aTests : IDisposable
    {
        private readonly string _tempDir;

        public FulltextPhase1aTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "citavi-mcp-ft-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Ignore temp cleanup issues on Windows.
            }
        }

        [Fact]
        public void SidecarParser_ParsesSpecExampleWithHeaderDirectivesAndDehyphenation()
        {
            var text =
                "\uFEFF%%fulltext-sidecar 1\r\n" +
                "lang: tr, en\r\n" +
                "pdf-pages: 3\r\n" +
                "printed-page-offset: -1\r\n" +
                "generator: ocr-tool 1.2.3\r\n" +
                "created: 2026-12-13\r\n" +
                "custom-key: ignored-value\r\n" +
                "%%end\r\n" +
                "Kapak sayfası (metin yok).\f\r\n" +
                "%%label 1\r\n" +
                "%%section main\r\n" +
                "Giriş\r\n\r\n" +
                "Bu çalışma birinci parag-\r\n" +
                "rafı burada başlatır ve birkaç satıra\r\n" +
                "yayılır.\r\n\r\n" +
                "İkinci paragraf.\f\r\n" +
                "%%skip\r\n" +
                "Makale Başlığı – Dergi Adı 2019\r\n\r\n" +
                "%%unknown-directive metin olarak kalır\r\n" +
                "Üçüncü sayfanın asıl metni burada.\f";

            var doc = SidecarParser.ParseBytes(Encoding.UTF8.GetBytes(text), "sample.txt");

            Assert.False(doc.HasErrors);
            Assert.NotNull(doc.Header);
            Assert.Equal(1, doc.Header.Version);
            Assert.Equal(new[] { "tr", "en" }, doc.Header.Languages);
            Assert.Equal(3, doc.Header.PdfPages);
            Assert.Equal(-1, doc.Header.PrintedPageOffset);
            Assert.Equal("ocr-tool 1.2.3", doc.Header.Generator);
            Assert.Equal("ignored-value", doc.Header.ExtraFields["custom-key"]);

            Assert.Equal(3, doc.Pages.Count);
            Assert.Equal("0", doc.Pages[0].Label);
            Assert.Equal("1", doc.Pages[1].Label);
            Assert.Equal("2", doc.Pages[2].Label);

            Assert.Contains("birinci paragrafı burada başlatır", doc.Pages[1].Text);
            Assert.Equal("main", doc.Pages[1].Paragraphs[0].Section);
            Assert.Equal("main", doc.Pages[2].Paragraphs[1].Section);
            Assert.True(doc.Pages[2].Paragraphs[0].Skipped);
            Assert.False(doc.Pages[2].Text.Contains("Makale Başlığı"));
            Assert.Contains("%%unknown-directive metin olarak kalır", doc.Pages[2].Text);
        }

        [Fact]
        public void SidecarParser_HandlesStandaloneSkipAndEmptyPages()
        {
            var text =
                "Page one text.\f\f" +
                "%%skip\n\n" +
                "Running header\n\n" +
                "Actual body on page 3.\f\n";

            var doc = SidecarParser.ParseBytes(Encoding.UTF8.GetBytes(text));
            Assert.Equal(3, doc.Pages.Count);
            Assert.Equal("Page one text.", doc.Pages[0].Text);
            Assert.Equal("", doc.Pages[1].Text);
            Assert.Equal("Actual body on page 3.", doc.Pages[2].Text);
        }

        [Fact]
        public void SidecarParser_RejectsInvalidUtf8AndUnsupportedPageSeparator()
        {
            var invalidUtf8 = new byte[] { 0xFF, 0xFE, 0x41 };
            var badEnc = SidecarParser.ParseBytes(invalidUtf8);
            Assert.True(badEnc.HasErrors);
            Assert.Equal("invalid_encoding", badEnc.StatusCode);

            var badSep = "%%fulltext-sidecar 1\npage-separator: custom\n%%end\nHello";
            var sepDoc = SidecarParser.ParseBytes(Encoding.UTF8.GetBytes(badSep));
            Assert.True(sepDoc.HasErrors);
            Assert.Equal("unsupported_page_separator", sepDoc.StatusCode);
        }

        [Fact]
        public void SidecarParser_ValidatesPageCountHashStaleMostlyEmptyAndReversedArabic()
        {
            var doc = SidecarParser.ParseBytes(Encoding.UTF8.GetBytes("p1\fp2\fp3"));
            SidecarParser.Validate(doc, expectedPdfPageCount: 4, actualPdfSha256: null,
                pdfLastWriteUtc: new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                sidecarLastWriteUtc: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.True(doc.HasErrors);
            Assert.Contains(doc.Diagnostics, d => d.Code == "page_count_mismatch");
            Assert.Contains(doc.Diagnostics, d => d.Code == "stale");

            var hashDoc = SidecarParser.ParseBytes(Encoding.UTF8.GetBytes("%%fulltext-sidecar 1\npdf-sha256: abcd\n%%end\np1\f\f\f"));
            SidecarParser.Validate(hashDoc, expectedPdfPageCount: 3, actualPdfSha256: "ef01", pdfLastWriteUtc: null, sidecarLastWriteUtc: null);
            Assert.Contains(hashDoc.Diagnostics, d => d.Code == "hash_mismatch");
            Assert.Contains(hashDoc.Diagnostics, d => d.Code == "mostly_empty");

            var reversedArabic = "اذه باتكلا يذلا ةساردلا يف خيراتلا ىلع جئاتنلا نم لوألا لصفلا";
            var revDoc = SidecarParser.ParseBytes(Encoding.UTF8.GetBytes(reversedArabic));
            SidecarParser.Validate(revDoc, 1, null, null, null);
            Assert.Contains(revDoc.Diagnostics, d => d.Code == "reversed_text_suspected");

            var logicalArabic = "هذا الكتاب الذي يدرس النتائج في التاريخ على ضوء الفصل الأول من البحث";
            var logDoc = SidecarParser.ParseBytes(Encoding.UTF8.GetBytes(logicalArabic));
            SidecarParser.Validate(logDoc, 1, null, null, null);
            Assert.False(logDoc.Diagnostics.Any(d => d.Code == "reversed_text_suspected"));
        }

        [Fact]
        public void SidecarLocator_RespectsLookupOrderMatchingPriorityAndAmbiguity()
        {
            var pdfDir = Path.Combine(_tempDir, "pdfs");
            var fulltextSub = Path.Combine(pdfDir, "fulltext");
            var globalFolder = Path.Combine(_tempDir, "global-ft");
            Directory.CreateDirectory(pdfDir);
            Directory.CreateDirectory(fulltextSub);
            Directory.CreateDirectory(globalFolder);

            var pdfPath = Path.Combine(pdfDir, "Paper.pdf");
            File.WriteAllBytes(pdfPath, Encoding.UTF8.GetBytes("%PDF-1.4 dummy content"));
            var pdfHash = SidecarLocator.ComputeSha256Hex(pdfPath);

            var subStem = Path.Combine(fulltextSub, "Paper.txt");
            var dirStem = Path.Combine(pdfDir, "Paper.txt");
            File.WriteAllText(subStem, "from fulltext subdir");
            File.WriteAllText(dirStem, "from pdf dir");

            var pdf = new PdfSourceDescriptor("ref-1", "loc-1", "Paper.pdf", pdfPath, "local");
            var hit1 = SidecarLocator.Locate(pdf, globalFolder, new[] { pdf });
            Assert.Equal(dirStem, hit1.SidecarPath);
            Assert.Equal("stem", hit1.MatchedBy);

            File.Delete(dirStem);
            var hit2 = SidecarLocator.Locate(pdf, globalFolder, new[] { pdf });
            Assert.Equal(subStem, hit2.SidecarPath);
            Assert.Equal("stem", hit2.MatchedBy);

            // Duplicate stem across two project PDFs marks stem ambiguous, falling back to ref-id then hash.
            var pdfOther = new PdfSourceDescriptor("ref-2", "loc-2", "Paper.pdf", Path.Combine(_tempDir, "other", "Paper.pdf"), "local");
            var hashSidecar = Path.Combine(globalFolder, "by-hash.txt");
            File.WriteAllText(hashSidecar, $"%%fulltext-sidecar 1\npdf-sha256: {pdfHash}\n%%end\nhash matched");

            var ambigHit = SidecarLocator.Locate(pdf, globalFolder, new[] { pdf, pdfOther });
            Assert.Contains(ambigHit.Diagnostics, d => d.Code == "ambiguous" && d.Severity == SidecarSeverity.Error);
            Assert.Equal(hashSidecar, ambigHit.SidecarPath);
            Assert.Equal("hash", ambigHit.MatchedBy);

            var refLocSidecar = Path.Combine(globalFolder, "ref-1.loc-1.txt");
            File.WriteAllText(refLocSidecar, "by ref and location");
            var refHit = SidecarLocator.Locate(pdf, globalFolder, new[] { pdf, pdfOther });
            Assert.Equal(refLocSidecar, refHit.SidecarPath);
            Assert.Equal("reference_id", refHit.MatchedBy);
        }

        [Fact]
        public void PageTextProvider_UsesValidSidecarFallsBackOnErrorAndFindsUnicodeText()
        {
            var pdfPath = Path.Combine(_tempDir, "Study.pdf");
            File.WriteAllBytes(pdfPath, Encoding.UTF8.GetBytes("%PDF-1.4"));
            var sidecarPath = Path.Combine(_tempDir, "Study.txt");
            File.WriteAllText(sidecarPath,
                "%%fulltext-sidecar 1\nlang: tr, ar\n%%end\n" +
                "İstanbul üniversitesi öğrenci araştırması.\f" +
                "الدِّراسةُ فِي المَصادِرِ التَّاريخيَّةِ.", Encoding.UTF8);

            var extractor = new StubExtractor(
                pageCount: 2,
                pages: new[]
                {
                    new PageText(1, "1", "Garbled PDF page 1"),
                    new PageText(2, "2", "Garbled PDF page 2"),
                });

            var pdf = new PdfSourceDescriptor("r1", "l1", "Study.pdf", pdfPath, "local");
            var res = PageTextProvider.GetPages(pdf, extractor, null, new[] { pdf });
            Assert.Equal(TextSource.Sidecar, res.TextSource);
            Assert.Equal(2, res.PageCount);

            var trHits = PageTextProvider.FindInPages(res.Pages, "istanbul universitesi");
            Assert.Equal(1, trHits.Count);
            Assert.Equal(1, trHits[0].Page);

            var arHits = PageTextProvider.FindInPages(res.Pages, "الدراسة في المصادر");
            Assert.Equal(1, arHits.Count);
            Assert.Equal(2, arHits[0].Page);

            // Corrupt page count (1 page vs PDF's 2) -> sidecar rejected, falls back to PDF.
            File.WriteAllText(sidecarPath, "Only one page", Encoding.UTF8);
            var fallback = PageTextProvider.GetPages(pdf, extractor, null, new[] { pdf });
            Assert.Equal(TextSource.Pdf, fallback.TextSource);
            Assert.Contains(fallback.SidecarDiagnostics, d => d.Code == "page_count_mismatch");

            // Empty PDF and no sidecar -> no_text.
            File.Delete(sidecarPath);
            var emptyExtractor = new StubExtractor(1, new[] { new PageText(1, "1", "   ") });
            var noText = PageTextProvider.GetPages(pdf, emptyExtractor, null, new[] { pdf });
            Assert.Equal(TextSource.NoText, noText.TextSource);
        }

        [Fact]
        public void KnowledgeTool_ExposesIfHighlightFailsSchemaAndKeeps89Tools()
        {
            var registry = new ToolRegistry();
            ToolCatalog.RegisterAll(registry);
            Assert.Equal(89, registry.All.Count());

            Assert.True(registry.TryGet("citavi_create_knowledge_item", out var tool));
            var prop = tool.InputSchema["properties"]?["if_highlight_fails"] as JObject;
            Assert.NotNull(prop);
            Assert.Equal("abort", (string)prop["default"]);
            var enums = (prop["enum"] as JArray)?.Select(x => (string)x).ToList();
            Assert.Equal(new[] { "abort", "create_without" }, enums);
        }

        [Fact]
        public void FulltextNamespace_HasNoCitaviWinFormsOrNewtonsoftDependencies()
        {
            var asm = typeof(PageTextProvider).Assembly;
            Type[] allTypes;
            try
            {
                allTypes = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                allTypes = ex.Types.Where(t => t != null).ToArray();
            }

            var fulltextTypes = allTypes
                .Where(t => string.Equals(t.Namespace, "CitaviMcp.AddOn.Fulltext", StringComparison.Ordinal))
                .ToList();

            Assert.NotEmpty(fulltextTypes);
            var forbiddenPrefixes = new[] { "SwissAcademic", "System.Windows.Forms", "Newtonsoft.Json" };

            foreach (var type in fulltextTypes)
            {
                CheckTypeAllowed(type.BaseType, type.FullName, forbiddenPrefixes);
                foreach (var iface in type.GetInterfaces())
                    CheckTypeAllowed(iface, type.FullName, forbiddenPrefixes);
                foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                    CheckTypeAllowed(field.FieldType, $"{type.FullName}.{field.Name}", forbiddenPrefixes);
                foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                    CheckTypeAllowed(prop.PropertyType, $"{type.FullName}.{prop.Name}", forbiddenPrefixes);
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    CheckTypeAllowed(method.ReturnType, $"{type.FullName}.{method.Name}()", forbiddenPrefixes);
                    foreach (var p in method.GetParameters())
                        CheckTypeAllowed(p.ParameterType, $"{type.FullName}.{method.Name}({p.Name})", forbiddenPrefixes);
                }
            }
        }

        private static void CheckTypeAllowed(Type t, string location, string[] forbiddenPrefixes)
        {
            if (t == null) return;
            var name = t.FullName ?? t.Name;
            foreach (var prefix in forbiddenPrefixes)
            {
                Assert.False(name.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) >= 0,
                    $"Forbidden dependency '{prefix}' found in Fulltext type '{location}' -> '{name}'.");
            }
        }

        private sealed class StubExtractor : IPdfTextExtractor
        {
            private readonly int _pageCount;
            private readonly IReadOnlyList<PageText> _pages;

            public StubExtractor(int pageCount, IReadOnlyList<PageText> pages)
            {
                _pageCount = pageCount;
                _pages = pages;
            }

            public int GetPageCount(string pdfPath) => _pageCount;

            public PdfExtractionResult Extract(string pdfPath, int fromPage, int toPage, int maxChars) =>
                new PdfExtractionResult(_pageCount, false, _pages);
        }
    }
}
