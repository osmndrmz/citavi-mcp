using System.Globalization;
using System.Threading;
using CitaviMcp.AddOn.Mcp.Logic;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class CitabilityTests
    {
        private static JArray SamplePages() => new JArray
        {
            new JObject
            {
                ["page"] = 1,
                ["label"] = "1",
                ["text"] = "Title of Study\n\nAbstract\nThis study evaluates retrieval quality across desktop tools.\n\nKeywords: retrieval, evaluation.",
            },
            new JObject
            {
                ["page"] = 2,
                ["label"] = "2",
                ["text"] = "1. Introduction\nOur experiment measured zero-Python latency on desktop hardware. Prior surveys reported mixed outcomes (Smith, 2021).\n\n2. Conclusion\nDirect execution is faster.",
            },
            new JObject
            {
                ["page"] = 3,
                ["label"] = "3",
                ["text"] = "References\nSmith, J. (2021). Desktop benchmarks. Journal of Tests.",
            },
        };

        [Fact]
        public void Check_AllowsCleanMainTextPassage()
        {
            var res = Citability.Check(SamplePages(), "Our experiment measured zero-Python latency on desktop hardware.");
            Assert.True((bool?)res["citable"]);
            Assert.Equal(2, (int?)res["pdfPage"]);
            Assert.Equal("2", (string)res["printedPage"]);
            Assert.Empty((JArray)res["violations"]);
        }

        [Fact]
        public void Check_RejectsAbstractPassage()
        {
            var res = Citability.Check(SamplePages(), "This study evaluates retrieval quality across desktop tools.");
            Assert.False((bool?)res["citable"]);
            var violations = (JArray)res["violations"];
            Assert.Contains(violations, v => ((string)v).Contains("abstract"));
        }

        [Fact]
        public void Check_RejectsSecondaryCitationInSentence()
        {
            var res = Citability.Check(SamplePages(), "Prior surveys reported mixed outcomes");
            Assert.False((bool?)res["citable"]);
            var citations = (JArray)res["citationsInSentence"];
            Assert.NotEmpty(citations);
            var violations = (JArray)res["violations"];
            Assert.Contains(violations, v => ((string)v).Contains("secondary citation"));
        }

        [Fact]
        public void Check_RejectsReferenceListPassage()
        {
            var res = Citability.Check(SamplePages(), "Desktop benchmarks. Journal of Tests.");
            Assert.False((bool?)res["citable"]);
            var violations = (JArray)res["violations"];
            Assert.Contains(violations, v => ((string)v).Contains("reference list"));
        }

        [Fact]
        public void Check_ReturnsNullCitableWhenPassageMissing()
        {
            var res = Citability.Check(SamplePages(), "Sentence that does not appear anywhere.");
            Assert.Equal(JTokenType.Null, res["citable"].Type);
            Assert.NotEmpty((JArray)res["violations"]);
        }

        [Fact]
        public void Check_WorksUnderTurkishCulture()
        {
            var prev = Thread.CurrentThread.CurrentCulture;
            var prevUi = Thread.CurrentThread.CurrentUICulture;
            try
            {
                var tr = new CultureInfo("tr-TR");
                Thread.CurrentThread.CurrentCulture = tr;
                Thread.CurrentThread.CurrentUICulture = tr;

                var pages = new JArray
                {
                    new JObject { ["page"] = 1, ["text"] = "INTRODUCTION\nClean finding with capital I in Turkish locale." },
                };

                var res = Citability.Check(pages, "Clean finding with capital I in Turkish locale.");
                Assert.True((bool?)res["citable"]);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = prev;
                Thread.CurrentThread.CurrentUICulture = prevUi;
            }
        }

        [Fact]
        public void Check_SupportsTurkishHeadingsAndDiacritics()
        {
            var pages = new JArray
            {
                new JObject
                {
                    ["page"] = 1,
                    ["text"] = "Özet\nBu çalışma özet bölümündedir.\n\n1. Giriş\nİstanbul verileri doğrudan ölçüm sonucunu göstermektedir.",
                },
                new JObject
                {
                    ["page"] = 2,
                    ["text"] = "Kaynakça\nYılmaz, A. (2022). Deneme çalışması.",
                },
            };

            var abstractRes = Citability.Check(pages, "Bu çalışma özet bölümündedir.");
            Assert.False((bool?)abstractRes["citable"]);

            var bodyRes = Citability.Check(pages, "istanbul verileri doğrudan ölçüm sonucunu göstermektedir.");
            Assert.True((bool?)bodyRes["citable"]);

            var refRes = Citability.Check(pages, "Deneme çalışması.");
            Assert.False((bool?)refRes["citable"]);
        }

        [Fact]
        public void Check_SupportsLogicalArabicMainTextAndSections()
        {
            var pages = new JArray
            {
                new JObject
                {
                    ["page"] = 1,
                    ["text"] = "ملخص\nتتناول هذه الدراسة أثر المخطوطات.\n\nالمقدمة\nأظهرت النتائج التجريبية تحسناً ملحوظاً في دقة التحليل.",
                },
                new JObject
                {
                    ["page"] = 2,
                    ["text"] = "المراجع\nالعمري، أحمد (2020). دراسة تحليلية.",
                },
            };

            var absRes = Citability.Check(pages, "تتناول هذه الدراسة أثر المخطوطات.");
            Assert.False((bool?)absRes["citable"]);

            var bodyRes = Citability.Check(pages, "اظهرت النتائج التجريبية تحسنا ملحوظا في دقة التحليل");
            Assert.True((bool?)bodyRes["citable"]);

            var refRes = Citability.Check(pages, "دراسة تحليلية.");
            Assert.False((bool?)refRes["citable"]);
        }
    }
}
