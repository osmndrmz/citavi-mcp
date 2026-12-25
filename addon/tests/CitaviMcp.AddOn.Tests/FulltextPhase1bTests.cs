using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using CitaviMcp.AddOn.Fulltext;
using CitaviMcp.AddOn.Mcp;
using CitaviMcp.AddOn.Mcp.Tools;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class FulltextPhase1bTests : IDisposable
    {
        private readonly string _tempDir;

        public FulltextPhase1bTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "citavi-mcp-ft1b-" + Guid.NewGuid().ToString("N").Substring(0, 8));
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
        public void Normalizer_AcceptsCodePointsThatAreNoCharacters()
        {
            // string.Normalize throws on these under .NET Framework, which made a whole index unreadable.
            Assert.Equal("a\uFFFDb\uFFFDc\uFFFD", Normalizer.ReplaceInvalid("a\uFFFFb\uD800c\uDC00"));
            Assert.Equal("\uFFFD\uFFFD\uFFFD", Normalizer.ReplaceInvalid("\uFDD0\uD83F\uDFFF"));
            Assert.Equal("\uD83D\uDE00 \uFDF2", Normalizer.ReplaceInvalid("\uD83D\uDE00 \uFDF2"));

            Assert.Contains("الضمان", Normalizer.NormalizeForMatching("الضمان \uFFFF \uD83D\uDE00 \uD800"));
            Assert.Contains("الضمان", Normalizer.CleanForEmbedding("الضمان\uFFFF"));
        }

        [Fact]
        public void Normalizer_FoldsEnglishTurkishGermanAndArabicConsistently()
        {
            var prev = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
                Assert.Equal("istanbul universitesi ogrenci guzel",
                    Normalizer.NormalizeForMatching("İSTANBUL Üniversitesi Öğrenci Güzel"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = prev;
            }

            Assert.Equal("strasse", Normalizer.NormalizeForMatching("Straße"));

            // Arabic presentation forms, harakat, tatweel, alif/ya/ta-marbuta, and Persian/Arabic digits
            var ar = "\uFE91\u0650\u0633\u0652\u0645\u0640\u0640 إسلامية على 2024 ١٢٣ ۴۵";
            var normAr = Normalizer.NormalizeForMatching(ar);
            Assert.Contains("اسلاميه", normAr);
            Assert.Contains("علي", normAr);
            Assert.Contains("123", normAr);
            Assert.Contains("45", normAr);

            var terms = Normalizer.ExtractTerms("üniversitelerimizdeki");
            Assert.Contains("w:universitelerimizdeki", terms);
            Assert.Contains("g:uni", terms);
            Assert.Contains("g:nive", terms);
            Assert.Contains("g:ivers", terms);

            Assert.Equal("ar", Normalizer.DetectLanguage("الدراسة التاريخية في المصادر"));
            Assert.Equal("tr", Normalizer.DetectLanguage("İstanbul şehirleşme süreci"));
            Assert.Equal("de", Normalizer.DetectLanguage("Die Größe der Straße"));
            Assert.Equal("en", Normalizer.DetectLanguage("Empirical measurement results"));
        }

        [Fact]
        public void Chunker_EnforcesPageBoundariesDetectsSectionsAndFlagsSecondaryClaims()
        {
            var pages = new List<PageText>
            {
                new PageText(1, "1", "Abstract\nThis paper examines archives.\n\n1. Introduction\nOur own experiment measured 42 ms."),
                new PageText(2, "2", "Prior studies reported delays (Smith, 2021)."),
                new PageText(3, "3", "Kaynakça\nSmith, J. (2021). Archival speed."),
            };

            var chunks = Chunker.ChunkPages("ref-1", "loc-1", pages, TextSource.Pdf);
            Assert.True(chunks.Count >= 3, $"Expected >= 3 chunks, got {chunks.Count}");
            Assert.True(chunks.All(c => c.PdfPage >= 1 && c.PdfPage <= 3));

            var introChunk = chunks.First(c => c.Text.Contains("Our own experiment"));
            Assert.Equal(1, introChunk.PdfPage);
            Assert.Equal("main", introChunk.Section);
            Assert.False(introChunk.SecondaryClaim);

            var secChunk = chunks.First(c => c.Text.Contains("Smith, 2021"));
            Assert.Equal(2, secChunk.PdfPage);
            Assert.True(secChunk.SecondaryClaim);

            var refChunk = chunks.First(c => c.PdfPage == 3);
            Assert.Equal("references", refChunk.Section);

            // Sidecar %%section overrides auto-detection
            var sidecarPages = new List<PageText>
            {
                new PageText(1, "iv", "Custom block", new List<SidecarParagraph>
                {
                    new SidecarParagraph(0, "Skipped running title", "front", skipped: true),
                    new SidecarParagraph(1, "Explicit main paragraph.", "main", skipped: false),
                }),
            };
            var sidecarChunks = Chunker.ChunkPages("ref-2", "loc-2", sidecarPages, TextSource.Sidecar);
            Assert.Single(sidecarChunks);
            Assert.Equal("main", sidecarChunks[0].Section);
            Assert.Equal("iv", sidecarChunks[0].PrintedPage);
        }

        [Fact]
        public void Bm25Index_MatchesTurkishSuffixesArabicCliticsMultiQueryAndCoverage()
        {
            var loaded = new LoadedIndex
            {
                ProjectName = "Thesis",
                LastBuiltUtc = "2026-12-13T12:00:00Z",
                References = new List<IndexedReferenceState>
                {
                    new IndexedReferenceState
                    {
                        ReferenceId = "ref-tr",
                        ShortTitle = "Yılmaz 2023",
                        Title = "Kentsel Dönüşüm",
                        Year = "2023",
                        Authors = new List<string> { "Yılmaz" },
                        Categories = new List<string> { "Tez > Bölüm 1" },
                        Keywords = new List<string> { "kentsel" },
                        Status = "indexed",
                        TextSource = TextSource.Pdf,
                        ChunkCount = 3,
                    },
                    new IndexedReferenceState
                    {
                        ReferenceId = "ref-ar",
                        ShortTitle = "Al-Omari 2020",
                        Title = "المخطوطات",
                        Year = "2020",
                        Authors = new List<string> { "Al-Omari" },
                        Categories = new List<string> { "Tez > Bölüm 2" },
                        Status = "indexed",
                        TextSource = TextSource.Sidecar,
                        ChunkCount = 2,
                    },
                    new IndexedReferenceState
                    {
                        ReferenceId = "ref-miss",
                        ShortTitle = "Scan Only",
                        Status = "missing_local",
                        ChunkCount = 0,
                    },
                },
                Chunks = new List<IndexedChunk>
                {
                    new IndexedChunk
                    {
                        ChunkId = "ref-tr:page:l1:4:0",
                        ReferenceId = "ref-tr",
                        LocationId = "l1",
                        SourceType = "page",
                        PdfPage = 4,
                        PrintedPage = "12",
                        Section = "main",
                        Language = "tr",
                        TextSource = TextSource.Pdf,
                        Text = "İstanbul'daki kentsel dönüşüm süreçlerimizde katılım oldukça sınırlıdır.",
                    },
                    new IndexedChunk
                    {
                        ChunkId = "ref-tr:ki:k1",
                        ReferenceId = "ref-tr",
                        SourceType = "knowledge",
                        PdfPage = 0,
                        PrintedPage = "12",
                        Section = "main",
                        Language = "tr",
                        TextSource = "citavi",
                        Text = "kentsel dönüşüm süreçlerimizde katılım",
                    },
                    new IndexedChunk
                    {
                        ChunkId = "ref-tr:page:l1:9:1",
                        ReferenceId = "ref-tr",
                        LocationId = "l1",
                        SourceType = "page",
                        PdfPage = 9,
                        PrintedPage = "17",
                        Section = "references",
                        Language = "tr",
                        TextSource = TextSource.Pdf,
                        Text = "kentsel dönüşüm kaynakçası",
                    },
                    new IndexedChunk
                    {
                        ChunkId = "ref-ar:page:l2:3:0",
                        ReferenceId = "ref-ar",
                        LocationId = "l2",
                        SourceType = "page",
                        PdfPage = 3,
                        PrintedPage = "3",
                        Section = "main",
                        Language = "ar",
                        TextSource = TextSource.Sidecar,
                        Text = "والمخطوطات التاريخية في الأرشيف العثماني",
                    },
                    new IndexedChunk
                    {
                        ChunkId = "ref-ar:page:l2:4:1",
                        ReferenceId = "ref-ar",
                        LocationId = "l2",
                        SourceType = "page",
                        PdfPage = 4,
                        PrintedPage = "4",
                        Section = "main",
                        Language = "ar",
                        TextSource = TextSource.Sidecar,
                        Text = "النتائج التفصيلية للفصل التالي.",
                    },
                },
            };

            var index = new Bm25Index(loaded);

            // Turkish suffix query ("dönüşüm", "süreç") + bibliography excluded by default
            var trRes = index.Search(new SearchRequest
            {
                Queries = new List<string> { "donusum surec" },
                Limit = 10,
            });
            Assert.Equal(3, trRes.Coverage.ReferencesInScope);
            Assert.Equal(2, trRes.Coverage.ReferencesIndexed);
            Assert.Equal(1, trRes.Coverage.ReferencesMissingLocal);
            Assert.Contains("ref-miss", trRes.Coverage.UnsearchableReferenceIds);
            Assert.False(trRes.Hits.Any(h => h.Section == "references"));
            // Knowledge item boost puts ref-tr:ki:k1 first
            Assert.Equal("ref-tr:ki:k1", trRes.Hits[0].ChunkId);

            // References section returned when explicitly requested
            var withRefs = index.Search(new SearchRequest
            {
                Queries = new List<string> { "kaynakcasi" },
                Sections = new List<string> { "references" },
            });
            Assert.Single(withRefs.Hits);
            Assert.Equal("references", withRefs.Hits[0].Section);

            // Multi-query + Arabic clitic matching ("مخطوطات" matches "والمخطوطات") + context window
            var arRes = index.Search(new SearchRequest
            {
                Queries = new List<string> { "qqqqzzzz", "مخطوطات أرشيف" },
                Context = 1,
                MaxHitChars = 20,
            });
            Assert.Single(arRes.Hits);
            Assert.Equal("ref-ar:page:l2:3:0", arRes.Hits[0].ChunkId);
            Assert.True(arRes.Hits[0].Truncated);
            Assert.Single(arRes.Hits[0].ContextAfter);
            Assert.Equal("ref-ar:page:l2:4:1", arRes.Hits[0].ContextAfter[0].ChunkId);

            // GetPassage returns full untruncated text + neighbours
            var passage = index.GetPassage("ref-ar:page:l2:3:0", window: 1);
            Assert.NotNull(passage);
            Assert.Contains("العثماني", passage.Chunk.Text);
            Assert.Single(passage.After);
        }

        [Fact]
        public void IndexStoreAndBuilder_RoundTripIncrementalReuseAndClear()
        {
            var pdfPath1 = Path.Combine(_tempDir, "Doc1.pdf");
            var pdfPath2 = Path.Combine(_tempDir, "Doc2.pdf");
            File.WriteAllBytes(pdfPath1, Encoding.UTF8.GetBytes("%PDF-1.4 one"));
            File.WriteAllBytes(pdfPath2, Encoding.UTF8.GetBytes("%PDF-1.4 two"));
            File.WriteAllText(Path.Combine(_tempDir, "Doc2.txt"), "Sidecar text for document two.", Encoding.UTF8);

            var fi1 = new FileInfo(pdfPath1);
            var fi2 = new FileInfo(pdfPath2);

            var manifest = new ManifestDocument
            {
                ProjectName = "Test Project Türkçe",
                FulltextFolder = null,
                References = new List<ManifestReference>
                {
                    new ManifestReference
                    {
                        Id = "r1",
                        ShortTitle = "Doc1 2024",
                        Title = "First Study",
                        Abstract = "Summary of first study.",
                        Attachments = new List<ManifestAttachment>
                        {
                            new ManifestAttachment
                            {
                                LocationId = "l1",
                                FileName = "Doc1.pdf",
                                LocalPath = pdfPath1,
                                Storage = "local",
                                AvailableLocally = true,
                                FileSize = fi1.Length,
                                LastWriteUtcTicks = fi1.LastWriteTimeUtc.Ticks,
                            },
                        },
                    },
                    new ManifestReference
                    {
                        Id = "r2",
                        ShortTitle = "Doc2 2025",
                        Title = "Second Study",
                        Attachments = new List<ManifestAttachment>
                        {
                            new ManifestAttachment
                            {
                                LocationId = "l2",
                                FileName = "Doc2.pdf",
                                LocalPath = pdfPath2,
                                Storage = "local",
                                AvailableLocally = true,
                                FileSize = fi2.Length,
                                LastWriteUtcTicks = fi2.LastWriteTimeUtc.Ticks,
                            },
                        },
                    },
                },
            };

            var extractor = new CountingExtractor(new Dictionary<string, IReadOnlyList<PageText>>
            {
                [pdfPath1] = new[] { new PageText(1, "1", "PDF body of document one.") },
                [pdfPath2] = new[] { new PageText(1, "1", "Ignored PDF text.") },
            });

            var baseDir = Path.Combine(_tempDir, "store");
            var first = IndexBuilder.Build(manifest, null, extractor, new IndexBuildOptions(), baseDir, CancellationToken.None);

            Assert.Equal("completed", first.Summary.State);
            Assert.Equal(2, first.Summary.IndexedReferences);
            Assert.Equal(0, first.Summary.ReusedReferences);
            Assert.Equal(1, extractor.ExtractCalls); // Doc2 came from sidecar, Doc1 from extractor!

            Assert.True(IndexStore.Exists(manifest.ProjectName, baseDir));
            var reloaded = IndexStore.Load(manifest.ProjectName, baseDir);
            Assert.NotNull(reloaded);
            Assert.Equal(first.Index.Chunks.Count, reloaded.Chunks.Count);

            // Second build with unchanged files reuses both references with 0 extractor calls
            var second = IndexBuilder.Build(manifest, reloaded, extractor, new IndexBuildOptions(), baseDir, CancellationToken.None);
            Assert.Equal(2, second.Summary.ReusedReferences);
            Assert.Equal(1, extractor.ExtractCalls);

            IndexStore.Clear(manifest.ProjectName, baseDir);
            Assert.False(IndexStore.Exists(manifest.ProjectName, baseDir));
        }

        [Fact]
        public void ExcludedFiles_StayOutOfTheIndexUntilIncludedAgain()
        {
            var good = Path.Combine(_tempDir, "Vol1.pdf");
            var bad = Path.Combine(_tempDir, "Vol2.pdf");
            File.WriteAllBytes(good, Encoding.UTF8.GetBytes("%PDF-1.4 one"));
            File.WriteAllBytes(bad, Encoding.UTF8.GetBytes("%PDF-1.4 two"));
            var baseDir = Path.Combine(_tempDir, "excluded-store");
            var extractor = new CountingExtractor(new Dictionary<string, IReadOnlyList<PageText>>
            {
                [good] = new[] { new PageText(1, "1", "Clean text of the first volume.") },
                [bad] = new[] { new PageText(1, "1", "Broken text of the second volume.") },
            });

            // Every build of citavi-index.exe starts from a fresh manifest.
            ManifestDocument Manifest() => new ManifestDocument
            {
                ProjectName = "Excluded Project",
                References = new List<ManifestReference>
                {
                    new ManifestReference
                    {
                        Id = "r1",
                        Title = "Two Volumes",
                        Attachments = new List<ManifestAttachment>
                        {
                            new ManifestAttachment { LocationId = "l1", FileName = "Vol1.pdf", LocalPath = good, Storage = "local", AvailableLocally = true },
                            new ManifestAttachment { LocationId = "l2", FileName = "Vol2.pdf", LocalPath = bad, Storage = "local", AvailableLocally = true },
                        },
                    },
                },
            };

            LoadedIndex Build(LoadedIndex existing)
            {
                var manifest = Manifest();
                ExcludedFiles.Apply(manifest, baseDir);
                return IndexBuilder.Build(manifest, existing, extractor, new IndexBuildOptions(), baseDir, CancellationToken.None).Index;
            }

            var none = new string[0];
            var all = Build(null);
            Assert.Equal(2, all.Chunks.Count);

            var rejected = false;
            try { ExcludedFiles.Update(Manifest(), new[] { "L2", "unknown" }, none, baseDir); }
            catch (ArgumentException) { rejected = true; }
            Assert.True(rejected);
            Assert.Equal(0, ExcludedFiles.Load("Excluded Project", baseDir).Count);

            Assert.Equal("r1", ExcludedFiles.Update(Manifest(), new[] { "L2" }, none, baseDir)[0]);
            var partial = Build(all);
            Assert.Single(partial.Chunks);
            Assert.Equal("l1", partial.Chunks[0].LocationId);

            IndexStore.Clear("Excluded Project", baseDir);
            Assert.Equal("Vol2.pdf", ExcludedFiles.Load("Excluded Project", baseDir)[0].FileName);
            Assert.Single(Build(null).Chunks);

            ExcludedFiles.Update(Manifest(), none, new[] { "l2" }, baseDir);
            Assert.Equal(2, Build(partial).Chunks.Count);
        }

        [Fact]
        public void IndexBuilder_ScopedBuildOnEmptyIndex_OnlyIndexesRequestedReferences()
        {
            var pdfPath1 = Path.Combine(_tempDir, "Scoped1.pdf");
            var pdfPath2 = Path.Combine(_tempDir, "Scoped2.pdf");
            File.WriteAllBytes(pdfPath1, Encoding.UTF8.GetBytes("%PDF-1.4 one"));
            File.WriteAllBytes(pdfPath2, Encoding.UTF8.GetBytes("%PDF-1.4 two"));
            var fi1 = new FileInfo(pdfPath1);
            var fi2 = new FileInfo(pdfPath2);

            var manifest = new ManifestDocument
            {
                ProjectName = "Scoped Project",
                References = new List<ManifestReference>
                {
                    new ManifestReference
                    {
                        Id = "r1",
                        Title = "Included Reference",
                        Attachments = new List<ManifestAttachment>
                        {
                            new ManifestAttachment
                            {
                                LocationId = "l1", FileName = "Scoped1.pdf", LocalPath = pdfPath1,
                                Storage = "local", AvailableLocally = true, FileSize = fi1.Length, LastWriteUtcTicks = fi1.LastWriteTimeUtc.Ticks,
                            },
                        },
                    },
                    new ManifestReference
                    {
                        Id = "r2",
                        Title = "Excluded Reference",
                        Attachments = new List<ManifestAttachment>
                        {
                            new ManifestAttachment
                            {
                                LocationId = "l2", FileName = "Scoped2.pdf", LocalPath = pdfPath2,
                                Storage = "local", AvailableLocally = true, FileSize = fi2.Length, LastWriteUtcTicks = fi2.LastWriteTimeUtc.Ticks,
                            },
                        },
                    },
                },
            };

            var extractor = new CountingExtractor(new Dictionary<string, IReadOnlyList<PageText>>
            {
                [pdfPath1] = new[] { new PageText(1, "1", "Body of scoped reference one.") },
                [pdfPath2] = new[] { new PageText(1, "1", "Should never be extracted.") },
            });

            var scopedOptions = new IndexBuildOptions { ReferenceIds = new List<string> { "r1" } };
            var res = IndexBuilder.Build(manifest, null, extractor, scopedOptions, null, CancellationToken.None);

            Assert.Equal("completed", res.Summary.State);
            Assert.Equal(1, res.Summary.TotalReferences);
            Assert.Equal(1, res.Summary.ProcessedReferences);
            Assert.Single(res.Index.References);
            Assert.Equal("r1", res.Index.References[0].ReferenceId);
            Assert.Equal(1, extractor.ExtractCalls);
        }

        [Fact]
        public void IndexBuilder_SavesPartialCheckpointWhenCancelled()
        {
            var pdfPath1 = Path.Combine(_tempDir, "Cancel1.pdf");
            var pdfPath2 = Path.Combine(_tempDir, "Cancel2.pdf");
            File.WriteAllBytes(pdfPath1, Encoding.UTF8.GetBytes("%PDF-1.4 one"));
            File.WriteAllBytes(pdfPath2, Encoding.UTF8.GetBytes("%PDF-1.4 two"));
            var fi1 = new FileInfo(pdfPath1);
            var fi2 = new FileInfo(pdfPath2);

            var manifest = new ManifestDocument
            {
                ProjectName = "Cancel Project",
                References = new List<ManifestReference>
                {
                    new ManifestReference
                    {
                        Id = "r1",
                        Title = "First",
                        Attachments = new List<ManifestAttachment>
                        {
                            new ManifestAttachment
                            {
                                LocationId = "l1", FileName = "Cancel1.pdf", LocalPath = pdfPath1,
                                Storage = "local", AvailableLocally = true, FileSize = fi1.Length, LastWriteUtcTicks = fi1.LastWriteTimeUtc.Ticks,
                            },
                        },
                    },
                    new ManifestReference
                    {
                        Id = "r2",
                        Title = "Second",
                        Attachments = new List<ManifestAttachment>
                        {
                            new ManifestAttachment
                            {
                                LocationId = "l2", FileName = "Cancel2.pdf", LocalPath = pdfPath2,
                                Storage = "local", AvailableLocally = true, FileSize = fi2.Length, LastWriteUtcTicks = fi2.LastWriteTimeUtc.Ticks,
                            },
                        },
                    },
                },
            };

            var cts = new CancellationTokenSource();
            var extractor = new CancelAfterFirstExtractor(cts, new Dictionary<string, IReadOnlyList<PageText>>
            {
                [pdfPath1] = new[] { new PageText(1, "1", "Body of reference one saved before cancel.") },
                [pdfPath2] = new[] { new PageText(1, "1", "Should not be reached.") },
            });

            var baseDir = Path.Combine(_tempDir, "cancel-store");
            var threw = false;
            try
            {
                IndexBuilder.Build(manifest, null, extractor, new IndexBuildOptions(), baseDir, cts.Token);
            }
            catch (OperationCanceledException)
            {
                threw = true;
            }

            Assert.True(threw, "Expected OperationCanceledException");
            Assert.True(IndexStore.Exists(manifest.ProjectName, baseDir));
            var partial = IndexStore.Load(manifest.ProjectName, baseDir);
            Assert.NotNull(partial);
            Assert.Single(partial.References);
            Assert.Equal("r1", partial.References[0].ReferenceId);
        }

        [Fact]
        public void FulltextTools_AreRegisteredAsReadOnlyWithExpectedSchemas()
        {
            var registry = new ToolRegistry();
            ToolCatalog.RegisterAll(registry);

            var names = new[]
            {
                "citavi_search_fulltext",
                "citavi_get_passage",
                "citavi_index_build",
                "citavi_index_status",
                "citavi_index_clear",
            };

            foreach (var name in names)
            {
                Assert.True(registry.TryGet(name, out var tool), $"Missing tool: {name}");
                Assert.True(tool.Hints.ReadOnly, $"Expected {name} to have ReadOnly=true");
            }

            Assert.True(registry.TryGet("citavi_search_fulltext", out var searchTool));
            Assert.Equal(10, (int?)searchTool.InputSchema["properties"]?["limit"]?["default"]);

            Assert.True(registry.TryGet("citavi_index_clear", out var clearTool));
            Assert.Equal(false, (bool?)clearTool.InputSchema["properties"]?["confirm"]?["default"]);
        }

        private sealed class CountingExtractor : IPdfTextExtractor
        {
            private readonly Dictionary<string, IReadOnlyList<PageText>> _pagesByPath;
            public int ExtractCalls { get; private set; }

            public CountingExtractor(Dictionary<string, IReadOnlyList<PageText>> pagesByPath)
            {
                _pagesByPath = pagesByPath;
            }

            public int GetPageCount(string pdfPath) => _pagesByPath[pdfPath].Count;

            public PdfExtractionResult Extract(string pdfPath, int fromPage, int toPage, int maxChars)
            {
                ExtractCalls++;
                var pages = _pagesByPath[pdfPath];
                return new PdfExtractionResult(pages.Count, false, pages);
            }
        }

        private sealed class CancelAfterFirstExtractor : IPdfTextExtractor
        {
            private readonly CancellationTokenSource _cts;
            private readonly Dictionary<string, IReadOnlyList<PageText>> _pagesByPath;

            public CancelAfterFirstExtractor(CancellationTokenSource cts, Dictionary<string, IReadOnlyList<PageText>> pagesByPath)
            {
                _cts = cts;
                _pagesByPath = pagesByPath;
            }

            public int GetPageCount(string pdfPath) => _pagesByPath[pdfPath].Count;

            public PdfExtractionResult Extract(string pdfPath, int fromPage, int toPage, int maxChars)
            {
                var pages = _pagesByPath[pdfPath];
                _cts.Cancel();
                return new PdfExtractionResult(pages.Count, false, pages);
            }
        }
    }
}
