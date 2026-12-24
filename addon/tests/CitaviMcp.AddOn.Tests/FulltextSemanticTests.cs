using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CitaviMcp.AddOn.Fulltext;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class FulltextSemanticTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "citavi-mcp-sem-" + Guid.NewGuid().ToString("N").Substring(0, 8));

        public void Dispose()
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
        }

        [Fact]
        public void Chunker_RunningTextAndEarlyHeadingsDoNotHideTheRestOfTheSource()
        {
            var pages = Enumerable.Range(1, 20).Select(i => new PageText(i, i.ToString(), "نص الصفحة في باب الضمان")).ToList();
            pages[3] = new PageText(4, "4", "وهذا القتل الخطأ\nملحق بالمباشرة في وجوب الضمان عند أصحابنا"); // "ملحق" = "is treated like"
            pages[14] = new PageText(15, "15", "والحكم في ذلك\nملحق بما تقدم من المسائل");
            pages[5] = new PageText(6, "6", "المراجع\nكتاب أول");
            pages[18] = new PageText(19, "19", "الملاحق\nملحق أول");

            var chunks = Chunker.ChunkPages("r", "l", pages, TextSource.Pdf);
            string SectionOf(int page) => chunks.Last(c => c.PdfPage == page).Section;

            Assert.Equal("main", SectionOf(4));
            Assert.Equal("main", SectionOf(5));
            Assert.Equal("references", SectionOf(6));
            Assert.Equal("main", SectionOf(7));
            Assert.Equal("main", SectionOf(15));
            Assert.Equal("main", SectionOf(18));
            Assert.Equal("appendix", SectionOf(19));
            Assert.Equal("appendix", SectionOf(20));
        }

        [Fact]
        public void VectorIndex_RoundTripsSurvivesTruncationAndIgnoresOtherModels()
        {
            var a = VectorIndex.KeyOf("a");
            var b = VectorIndex.KeyOf("b");
            var store = VectorIndex.Open("P", "m1", _tempDir);
            store.Add(new[] { Pair(a, 1f, 0f), Pair(b, 0f, 2f) });

            var path = VectorIndex.GetFilePath("P", _tempDir);
            using (var fs = new FileStream(path, FileMode.Append)) fs.Write(new byte[7], 0, 7); // process killed mid-write

            var reloaded = VectorIndex.Open("P", "m1", _tempDir);
            Assert.Equal(2, reloaded.Count);
            var c = VectorIndex.KeyOf("c");
            reloaded.Add(new[] { Pair(c, 1f, 1f) });

            var again = VectorIndex.Open("P", "m1", _tempDir);
            Assert.Equal(3, again.Count);
            var sims = again.Similarities(new[] { new[] { 5f, 0f } }, new[] { a, b, c, Guid.Empty });
            Assert.True(sims[0] > 0.999f && Math.Abs(sims[1]) < 0.001f && Math.Abs(sims[2] - 0.7071f) < 0.01f);
            Assert.True(float.IsNaN(sims[3]));

            Assert.True(VectorIndex.Exists("P", "m1", _tempDir));
            Assert.False(VectorIndex.Exists("P", "m2", _tempDir));
            var other = VectorIndex.Open("P", "m2", _tempDir);
            Assert.Equal(0, other.Count);
            other.Add(new[] { Pair(a, 1f, 0f, 0f) });
            Assert.Equal(1, VectorIndex.Open("P", "m2", _tempDir).Count);
        }

        [Fact]
        public void VectorIndex_KeyIgnoresHarakatAndSkipsTinyPassages()
        {
            Assert.Equal(VectorIndex.TextForEmbedding("ضمان المتسبب مشروط بالتعدي"), VectorIndex.TextForEmbedding("ضَمَانُ  المتسبّب\nمشروط بالتعدّي"));
            Assert.True(VectorIndex.TextForEmbedding("12") == null);
        }

        [Fact]
        public void Search_FusesMeaningWithWordsAndKeepsFilters()
        {
            var data = new LoadedIndex
            {
                References = { new IndexedReferenceState { ReferenceId = "r", Status = "indexed", ChunkCount = 4 } },
                Chunks =
                {
                    Chunk("both", "tesebbüb ile tazmin", "main"),
                    Chunk("words", "tesebbüb kelimesi", "main"),
                    Chunk("meaning", "ضمان المتسبب مشروط بالتعدي", "main"),
                    Chunk("hidden", "المراجع والمصادر", "references"),
                },
            };
            var index = new Bm25Index(data);
            var request = new SearchRequest { Queries = new List<string> { "tesebbüb tazmin" } };
            var sims = new[] { 0.8f, float.NaN, 0.7f, 0.9f };

            var lexical = index.Search(request);
            Assert.False(lexical.Hits.Any(h => h.ChunkId == "meaning"));
            Assert.True(lexical.Hits.All(h => h.MatchedBy == "lexical" && h.Similarity == null));

            var fused = index.Search(request, sims);
            Assert.Equal("both", fused.Hits[0].ChunkId);
            Assert.Equal(1.0, fused.Hits[0].Score);
            Assert.Equal("lexical+semantic", fused.Hits[0].MatchedBy);
            Assert.Equal("semantic", fused.Hits.Single(h => h.ChunkId == "meaning").MatchedBy);
            Assert.Equal("lexical", fused.Hits.Single(h => h.ChunkId == "words").MatchedBy);
            Assert.False(fused.Hits.Any(h => h.ChunkId == "hidden"));

            request.UseLexical = false;
            Assert.Equal(new[] { "both", "meaning" }, index.Search(request, sims).Hits.Select(h => h.ChunkId));
        }

        [Fact]
        public void Search_BestPassageInAnotherLanguageIsNotBuriedByMediocreDoubleMatches()
        {
            var data = new LoadedIndex { References = { new IndexedReferenceState { ReferenceId = "r", Status = "indexed", ChunkCount = 101 } } };
            for (var i = 0; i < 100; i++) data.Chunks.Add(Chunk("tr" + i, "dolaylı sebep " + new string('x', i + 1), "main"));
            data.Chunks.Add(Chunk("ar", "المتسبب لا يضمن إلا بالتعدي", "main"));
            var sims = Enumerable.Range(0, 100).Select(i => 0.3f + i * 0.001f).Concat(new[] { 0.8f }).ToArray();

            var res = new Bm25Index(data).Search(new SearchRequest { Queries = new List<string> { "dolaylı sebep" } }, sims);
            Assert.Contains("ar", res.Hits.Take(3).Select(h => h.ChunkId));
        }

        [Fact]
        public void PassageSplitter_ReturnsQuotableExactPiecesAndPicksTheAnswer()
        {
            var unpunctuated = string.Join(" ", Enumerable.Range(0, 95).Select(i => "كلمة" + (char)('ا' + i % 20)));
            var text = "وإذا حفر بئرا في ملكه فلا ضمان عليه. والمتسبب لا يضمن إلا إذا كان متعديا في فعله؟  " + unpunctuated;
            var pieces = PassageSplitter.Split(text);

            Assert.True(pieces.All(p => text.Contains(p) && p.Split(' ').Length <= 40));
            Assert.Equal(text.Replace(" ", ""), string.Concat(pieces).Replace(" ", ""));
            Assert.Equal("والمتسبب لا يضمن إلا إذا كان متعديا في فعله؟", pieces[PassageSplitter.BestByWords(pieces, new[] { "ضمان المتسبب المتعدي" })]);

            var clauses = string.Join(" ", Enumerable.Repeat("bir iki uc dort bes alti yedi,", 9));
            var clausePieces = PassageSplitter.Split(clauses);
            Assert.True(clausePieces.All(p => p.EndsWith(",")));
            Assert.Equal(clauses, string.Join(" ", clausePieces));
        }

        [Theory]
        [InlineData(false, false)] // stored right to left, letters in logical order
        [InlineData(true, false)]  // words stored left to right
        [InlineData(true, true)]   // words and letters stored left to right
        public void PassageLocator_FindsArabicInAnyStorageOrder(bool visualWords, bool visualLetters)
        {
            var lines = new[] { "قال في الكتاب والمُتَسَبِّبُ لا", "يضمن إلا إذا كان متعدياً ٣ والله", "أعلم بالصواب في ذلك كله" };
            var words = new List<PageWord>();
            for (var l = 0; l < lines.Length; l++)
            {
                var line = lines[l].Split(' ').Select((t, i) => new PageWord { Text = t, Line = l, X1 = 500 - i * 50, X2 = 540 - i * 50, Y1 = 700 - l * 20, Y2 = 712 - l * 20 }).ToList();
                if (visualWords) line.Reverse();
                if (visualLetters) line.ForEach(w => w.Text = new string(w.Text.Reverse().ToArray()));
                words.AddRange(line);
            }

            var found = Assert.Single(PassageLocator.Locate(words, "والمتسبب لا يضمن إلا إذا كان متعديا"));
            var rects = PassageLocator.LineRectangles(found);
            Assert.Equal(new[] { 300.0, 700.0, 390.0, 712.0 }, rects[0]);
            Assert.Equal(new[] { 300.0, 680.0, 540.0, 692.0 }, rects[1]);
            Assert.Equal(2, rects.Count);

            Assert.Empty(PassageLocator.Locate(words, "والمباشر ضامن وإن لم يكن متعديا"));

            var term = Assert.Single(PassageLocator.LocateTerms(words, new[] { "المتسبب", "لا" }, 10)); // two letters are too few
            Assert.Equal(new[] { 350.0, 700.0, 390.0, 712.0 }, PassageLocator.LineRectangles(new[] { term })[0]);
            Assert.Empty(PassageLocator.LocateTerms(words, new[] { "المباشر" }, 10));
        }

        [Fact]
        public void PassageLocator_MarksEveryOccurrenceOfATerm()
        {
            var words = "İLLİYET nazariyesi: normal bir mal, “illiyetin illiyet- rabıtası bir".Split(' ').Select(t => new PageWord { Text = t }).ToList();
            Func<string[], int, string> marked = (terms, max) => string.Join("|", PassageLocator.LocateTerms(words, terms, max).Select(w => w.Text));

            Assert.Equal("İLLİYET|“illiyetin|illiyet-", marked(new[] { "illiyet", "bir" }, 200)); // "bir" says nothing next to "illiyet"
            Assert.Equal("İLLİYET|“illiyetin", marked(new[] { "illiyet" }, 2));
            Assert.Equal("mal,", marked(new[] { "mal" }, 200)); // not "normal"
            Assert.Equal("rabıtası", marked(new[] { "bıta" }, 200)); // inside a word only when no word begins with it
        }

        [Fact]
        public void PassageLocator_ToleratesADifferenceInsideALongPassageButNotAnotherEnding()
        {
            var text = "المباشر ضامن وإن لم يتعمد ولم يتعد والمتسبب لا يضمن إلا أن يتعدى كحافر البئر في الطريق";
            var words = text.Split(' ').Select((t, i) => new PageWord { Text = t, X1 = 900 - i * 50, X2 = 940 - i * 50 }).ToList();
            Assert.Single(PassageLocator.Locate(words, text.Replace("والمتسبب", "والمنسبب")));
            Assert.Empty(PassageLocator.Locate(words, text.Replace("كحافر البئر في الطريق", "كمن وضع حجرا في المسجد")));
        }

        private static IndexedChunk Chunk(string id, string text, string section) =>
            new IndexedChunk { ChunkId = id, ReferenceId = "r", SourceType = "page", Section = section, Text = text };

        private static KeyValuePair<Guid, float[]> Pair(Guid key, params float[] vector) => new KeyValuePair<Guid, float[]>(key, vector);
    }
}
