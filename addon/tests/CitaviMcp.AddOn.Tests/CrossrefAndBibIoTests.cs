using System.Collections.Generic;
using CitaviMcp.AddOn.Mcp.Logic;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class CrossrefAndBibIoTests
    {
        [Theory]
        [InlineData("https://doi.org/10.1000/xyz123", "10.1000/xyz123")]
        [InlineData("http://dx.doi.org/10.1000/xyz123", "10.1000/xyz123")]
        [InlineData("doi: 10.1000/xyz123", "10.1000/xyz123")]
        [InlineData("  10.1000/xyz123  ", "10.1000/xyz123")]
        public void NormalizeDoi_StripsPrefixes(string input, string expected)
        {
            Assert.Equal(expected, Crossref.NormalizeDoi(input));
        }

        [Fact]
        public void ChooseType_RespectsAvailableTypes()
        {
            var available = new HashSet<string> { "Book", "JournalArticle", "Contribution" };
            Assert.Equal("JournalArticle", Crossref.ChooseType("journal-article", available));
            Assert.Equal("Contribution", Crossref.ChooseType("proceedings-article", available));
            Assert.Equal("JournalArticle", Crossref.ChooseType("unknown-kind", available));
        }

        [Fact]
        public void ToReferenceParams_MapsAuthorsYearAndStripJats()
        {
            var work = new JObject
            {
                ["type"] = "journal-article",
                ["title"] = new JArray("Native Bridge Study"),
                ["DOI"] = "10.1234/test",
                ["published-print"] = new JObject { ["date-parts"] = new JArray { new JArray(2025, 4) } },
                ["container-title"] = new JArray("Journal of Citavi"),
                ["abstract"] = "<jats:p>Fast <b>local</b> transport.</jats:p>",
                ["author"] = new JArray
                {
                    new JObject { ["family"] = "Durmaz", ["given"] = "Osman" },
                },
            };

            var mapped = Crossref.ToReferenceParams(work);
            Assert.Equal("JournalArticle", (string)mapped["type"]);
            Assert.Equal("Native Bridge Study", (string)mapped["fields"]?["Title"]);
            Assert.Equal("2025", (string)mapped["fields"]?["Year"]);
            Assert.Equal("Journal of Citavi", (string)mapped["periodical"]);
            Assert.Equal("Fast local transport.", (string)mapped["abstract"]);
            Assert.Equal("Durmaz", (string)mapped["authors"]?[0]?["lastName"]);
        }

        [Fact]
        public void ParseRis_ExtractsFieldsAuthorsAndKeywords()
        {
            const string ris =
                "TY  - JOUR\n" +
                "TI  - Local Knowledge Graph\n" +
                "AU  - Doe, Jane\n" +
                "PY  - 2024\n" +
                "JO  - Knowledge Systems\n" +
                "SP  - 10\n" +
                "EP  - 25\n" +
                "KW  - mcp\n" +
                "ER  - \n";

            var items = BibIo.ParseRis(ris);
            var item = Assert.Single(items);
            Assert.Equal("JournalArticle", (string)item["type"]);
            Assert.Equal("Local Knowledge Graph", (string)item["fields"]?["Title"]);
            Assert.Equal("10-25", (string)item["fields"]?["PageRange"]);
            Assert.Equal("2024", (string)item["fields"]?["Year"]);
            Assert.Equal("Jane", (string)item["authors"]?[0]?["firstName"]);
            Assert.Equal("mcp", (string)item["keywords"]?[0]);
        }

        [Fact]
        public void ParseBibtexAndToBibtex_RoundTripCoreFields()
        {
            const string bib = "@article{durmaz2026,\n  title = {Direct Citavi MCP},\n  author = {Osman Durmaz and Jane Doe},\n  year = {2026},\n  journal = {Software Notes},\n  doi = {10.5555/citavi}\n}";
            var parsed = BibIo.ParseBibtex(bib);
            var item = Assert.Single(parsed);
            Assert.Equal("JournalArticle", (string)item["type"]);
            Assert.Equal("Direct Citavi MCP", (string)item["fields"]?["Title"]);
            Assert.Equal(2, ((JArray)item["authors"]).Count);

            var exported = BibIo.ToBibtex(new[]
            {
                new JObject
                {
                    ["typeKey"] = "JournalArticle",
                    ["shortTitle"] = "Durmaz 2026",
                    ["title"] = "Direct Citavi MCP",
                    ["year"] = "2026",
                    ["doi"] = "10.5555/citavi",
                    ["periodical"] = "Software Notes",
                    ["authors"] = new JArray
                    {
                        new JObject { ["lastName"] = "Durmaz", ["firstName"] = "Osman" },
                    },
                },
            });

            Assert.Contains("@article{", exported);
            Assert.Contains("Direct Citavi MCP", exported);
            Assert.Contains("10.5555/citavi", exported);
        }
    }
}
