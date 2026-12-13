using System.Collections.Generic;
using CitaviMcp.AddOn.Mcp.Logic;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class ProjectMergeTests
    {
        [Theory]
        [InlineData("Über-Größe (2025)!", "uebergroesse2025")]
        [InlineData("  Hello, World. ", "helloworld")]
        public void NormText_NormalizesGermanAndPunctuation(string input, string expected)
        {
            Assert.Equal(expected, ProjectMerge.NormText(input));
        }

        [Fact]
        public void NormDoiAndNormIsbn_CanonicalizeIdentifiers()
        {
            Assert.Equal("10.1000/abc-1", ProjectMerge.NormDoi("https://doi.org/10.1000/ABC-1."));
            Assert.Equal("9780306406157", ProjectMerge.NormIsbn("0-306-40615-2"));
            Assert.Equal("9783161484100", ProjectMerge.NormIsbn("978-3-16-148410-0"));
        }

        [Fact]
        public void Compare_DetectsMatchedAndNewReferencesAndKnowledgeItems()
        {
            var source = new JObject
            {
                ["project"] = "Source",
                ["references"] = new JArray
                {
                    new JObject
                    {
                        ["id"] = "s1",
                        ["shortTitle"] = "MatchRef",
                        ["doi"] = "10.1000/match",
                        ["knowledgeItems"] = new JArray
                        {
                            new JObject { ["text"] = "Already there" },
                            new JObject { ["text"] = "Brand new quote" },
                        },
                        ["categories"] = new JArray("SrcCat"),
                    },
                    new JObject
                    {
                        ["id"] = "s2",
                        ["shortTitle"] = "OnlySource",
                        ["knowledgeItems"] = new JArray(new JObject { ["text"] = "Note" }),
                    },
                },
            };

            var target = new JObject
            {
                ["project"] = "Target",
                ["categories"] = new JArray
                {
                    new JObject
                    {
                        ["name"] = "Root",
                        ["children"] = new JArray { new JObject { ["name"] = "Leaf" } },
                    },
                },
                ["references"] = new JArray
                {
                    new JObject
                    {
                        ["id"] = "t1",
                        ["shortTitle"] = "MatchRef",
                        ["doi"] = "https://doi.org/10.1000/match",
                        ["knowledgeItems"] = new JArray { new JObject { ["text"] = "Already there." } },
                    },
                },
            };

            var cmp = ProjectMerge.Compare(source, target);
            Assert.Equal(1, (int?)cmp["summary"]?["newReferences"]);
            Assert.Equal(1, (int?)cmp["summary"]?["matchedReferences"]);
            Assert.Equal(1, (int?)cmp["summary"]?["newKnowledgeItemsOnMatched"]);
            Assert.Equal(1, (int?)cmp["summary"]?["knowledgeItemsOnNewReferences"]);
            Assert.Equal("doi", (string)cmp["matchedReferences"]?[0]?["matchedBy"]);
            Assert.Contains("Root > Leaf", ((JArray)cmp["targetCategoryPaths"]).ToObject<List<string>>());
        }

        [Fact]
        public void MapCategories_SplitsMappedSkippedAndUnmapped()
        {
            var mapping = new JObject
            {
                ["OldA"] = "Root > NewA",
                ["OldSplit"] = new JArray("Cat1", "Cat2"),
                ["Skip"] = JValue.CreateNull(),
            };

            var (mapped, unmapped) = ProjectMerge.MapCategories(new[] { "OldA", "OldSplit", "Skip", "Missing" }, mapping);
            Assert.Equal(new[] { "Root > NewA", "Cat1", "Cat2" }, mapped);
            Assert.Equal(new[] { "Missing" }, unmapped);
        }
    }
}
