using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using CitaviMcp.AddOn.Mcp;
using CitaviMcp.AddOn.Mcp.Logic;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class DocxCitaviReaderTests
    {
        private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        private const string CustomPropsXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" " +
            "xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">" +
            "<property fmtid=\"{D5CDD505-2E9C-101B-9397-08002B2CF9AE}\" pid=\"2\" name=\"Citavi_ProjectName\">" +
            "<vt:lpwstr>MyThesis</vt:lpwstr></property>" +
            "<property fmtid=\"{D5CDD505-2E9C-101B-9397-08002B2CF9AE}\" pid=\"3\" name=\"Citavi_InstantFormatting\">" +
            "<vt:bool>false</vt:bool></property>" +
            "</Properties>";

        private const string CustomXmlPlaceholders =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
            "<p:placeholders xmlns:p=\"http://schemas.citavi.com/word/placeholders\">" +
            "{\"Id\":\"ph-1\",\"Entries\":[{\"ReferenceId\":\"ref-1\",\"AssociateWithKnowledgeItemId\":\"ki-1\"}]}" +
            "</p:placeholders>";

        [Fact]
        public void Inspect_ReadsPropertiesPlaceholdersAndBibliography()
        {
            var fieldPayload = "{\"Id\":\"ph-2\",\"Entries\":[{\"ReferenceId\":\"ref-2\"," +
                               "\"AssociateWithKnowledgeItemId\":\"ki-2\",\"PageRange\":{\"OriginalString\":\"12\"}}]}";
            var fieldInstr = "ADDIN CitaviPlaceholder " +
                             Convert.ToBase64String(Encoding.UTF8.GetBytes(fieldPayload));

            var documentXml =
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<w:document xmlns:w=\"" + W + "\"><w:body>" +
                "<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t>Introduction</w:t></w:r></w:p>" +
                "<w:p>" +
                "<w:sdt><w:sdtPr><w:tag w:val=\"CitaviPlaceholder#ph-1\"/></w:sdtPr>" +
                "<w:sdtContent><w:r><w:t>(Doe 2020)</w:t></w:r></w:sdtContent></w:sdt>" +
                "</w:p>" +
                "<w:p>" +
                "<w:r><w:t>Text with a legacy field citation.</w:t></w:r>" +
                "<w:fldSimple w:instr=\"" + fieldInstr + "\"/>" +
                "</w:p>" +
                "<w:p>" +
                "<w:sdt><w:sdtPr><w:tag w:val=\"CitaviBibliography\"/></w:sdtPr>" +
                "<w:sdtContent><w:r><w:t>Bibliography</w:t></w:r></w:sdtContent></w:sdt>" +
                "</w:p>" +
                "</w:body></w:document>";

            var path = WriteDocx(documentXml, CustomPropsXml, CustomXmlPlaceholders);
            try
            {
                var result = DocxCitaviReader.Inspect(path);

                var props = result["properties"] as JObject;
                Assert.Equal("MyThesis", (string)props["ProjectName"]);
                Assert.Equal(false, (bool?)props["InstantFormatting"]);

                Assert.Equal(true, (bool?)result["hasBibliography"]);
                Assert.Equal(false, (bool?)result["hasSectionBibliography"]);
                Assert.Equal(2, (int)result["totalPlaceholders"]);
                Assert.Equal(2, (int)result["totalCitationEntries"]);

                var ids = (result["uniqueReferenceIds"] as JArray).Select(x => (string)x).ToList();
                Assert.Equal(new[] { "ref-1", "ref-2" }, ids);

                var citations = (result["citations"] as JArray).OfType<JObject>().ToList();
                var first = citations.First(c => (string)c["referenceId"] == "ref-1");
                Assert.Equal("ki-1", (string)first["knowledgeItemId"]);
                Assert.Equal("ph-1", (string)first["placeholderId"]);
                Assert.Equal("body", (string)first["location"]);
                Assert.Equal("Introduction", (string)first["heading"]);
                Assert.Equal("(Doe 2020)", (string)first["displayText"]);

                var second = citations.First(c => (string)c["referenceId"] == "ref-2");
                Assert.Equal("ph-2", (string)second["placeholderId"]);
                Assert.Equal("12", (string)second["pageRange"]);

                Assert.Empty(result["warnings"] as JArray);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Inspect_MissingFile_ThrowsToolException()
        {
            var missing = Path.Combine(Path.GetTempPath(), "citavi-mcp-does-not-exist-" + Guid.NewGuid().ToString("N") + ".docx");
            try
            {
                DocxCitaviReader.Inspect(missing);
                throw new TestAssertionException("Expected ToolException for missing file.");
            }
            catch (ToolException)
            {
            }
        }

        [Fact]
        public void Audit_ReportsBrokenUncitedAndMissingMetadata()
        {
            var export = BuildProjectExport();
            var result = DocxCitaviReader.Audit(BuildInspectResult(), export, null);

            var summary = result["summary"] as JObject;
            Assert.Equal(2, (int)summary["totalCitationEntries"]);
            Assert.Equal(1, (int)summary["uniqueCitedReferences"]);
            Assert.Equal(1, (int)summary["brokenCitations"]);
            Assert.Equal(1, (int)summary["uncitedProjectReferences"]);
            Assert.Equal(1, (int)summary["uncitedKnowledgeItems"]);
            Assert.Equal(1, (int)summary["metadataWarnings"]);

            var broken = (result["brokenCitations"] as JArray).OfType<JObject>().ToList();
            Assert.Equal("ref-2", (string)broken[0]["referenceId"]);
            Assert.Equal("ki-2", (string)broken[0]["knowledgeItemId"]);

            var cited = (result["citedReferences"] as JArray).OfType<JObject>().ToList();
            Assert.Equal(1, cited.Count);
            Assert.Equal("ref-1", (string)cited[0]["id"]);
            Assert.Equal(1, (int)cited[0]["citationCount"]);
            Assert.Contains("doi", (cited[0]["missingFields"] as JArray).Select(x => (string)x));

            var uncited = (result["uncitedReferences"] as JArray).OfType<JObject>().ToList();
            Assert.Equal("ref-uncited", (string)uncited[0]["id"]);

            var uncitedKis = (result["uncitedKnowledgeItems"] as JArray).OfType<JObject>().ToList();
            Assert.Equal("ki-uncited", (string)uncitedKis[0]["id"]);
        }

        [Fact]
        public void Audit_CategoryFilter_LimitsUncitedLists()
        {
            var export = BuildProjectExport();
            var result = DocxCitaviReader.Audit(BuildInspectResult(), export, "Methods");

            var summary = result["summary"] as JObject;
            Assert.Equal(0, (int)summary["uncitedProjectReferences"]);
            Assert.Equal(0, (int)summary["uncitedKnowledgeItems"]);
            Assert.Equal(1, (int)summary["brokenCitations"]);
        }

        private static JObject BuildProjectExport() => new JObject
        {
            ["project"] = "MyThesis",
            ["references"] = new JArray(
                new JObject
                {
                    ["id"] = "ref-1",
                    ["shortTitle"] = "Doe 2020 - Study",
                    ["title"] = "A Study",
                    ["year"] = "2020",
                    ["authors"] = new JArray(new JObject { ["lastName"] = "Doe", ["firstName"] = "Jane" }),
                    ["typeKey"] = "JournalArticle",
                    ["fields"] = new JObject(),
                    ["categories"] = new JArray("Methods"),
                    ["knowledgeItems"] = new JArray(new JObject
                    {
                        ["id"] = "ki-1",
                        ["coreStatement"] = "Core",
                        ["pageRange"] = "12",
                        ["categories"] = new JArray(),
                    }),
                },
                new JObject
                {
                    ["id"] = "ref-uncited",
                    ["shortTitle"] = "Unused 2019",
                    ["title"] = "Unused",
                    ["year"] = "2019",
                    ["authors"] = new JArray(new JObject { ["lastName"] = "Smith" }),
                    ["typeKey"] = "Book",
                    ["fields"] = new JObject { ["Isbn"] = "978-3-16-148410-0" },
                    ["categories"] = new JArray(),
                    ["knowledgeItems"] = new JArray(new JObject
                    {
                        ["id"] = "ki-uncited",
                        ["coreStatement"] = "Uncited core",
                        ["categories"] = new JArray(),
                    }),
                }),
        };

        private static JObject BuildInspectResult() => new JObject
        {
            ["path"] = @"C:\temp\thesis.docx",
            ["properties"] = new JObject { ["ProjectName"] = "MyThesis" },
            ["hasBibliography"] = true,
            ["hasSectionBibliography"] = false,
            ["totalPlaceholders"] = 2,
            ["citations"] = new JArray(
                new JObject
                {
                    ["placeholderId"] = "ph-1",
                    ["referenceId"] = "ref-1",
                    ["knowledgeItemId"] = "ki-1",
                    ["displayText"] = "(Doe 2020)",
                    ["location"] = "body",
                },
                new JObject
                {
                    ["placeholderId"] = "ph-2",
                    ["referenceId"] = "ref-2",
                    ["knowledgeItemId"] = "ki-2",
                    ["displayText"] = "",
                    ["location"] = "body",
                }),
            ["warnings"] = new JArray(),
        };

        private static string WriteDocx(string documentXml, string customPropsXml, string customXmlEntry)
        {
            var path = Path.Combine(Path.GetTempPath(), "citavi-mcp-test-" + Guid.NewGuid().ToString("N") + ".docx");
            using (var fs = new FileStream(path, FileMode.CreateNew))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                AddEntry(zip, "word/document.xml", documentXml);
                if (customPropsXml != null) AddEntry(zip, "docProps/custom.xml", customPropsXml);
                if (customXmlEntry != null) AddEntry(zip, "customXml/item1.xml", customXmlEntry);
            }
            return path;
        }

        private static void AddEntry(ZipArchive zip, string name, string content)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                writer.Write(content);
        }
    }
}
