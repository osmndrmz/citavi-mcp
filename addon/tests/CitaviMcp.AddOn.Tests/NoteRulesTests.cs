using System;
using System.Linq;
using CitaviMcp.AddOn.Mcp;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class NoteRulesTests
    {
        private const string Rules = "Önce Arapça: ولو مات\n\nSonra \"Çeviri:\"\n2026-12-28T10:00:00Z";

        [Fact]
        public void Apply_KeepsOtherSettings_AndReadsBackTheSameText()
        {
            var json = NoteRules.Apply("{\"token\":\"abc\",\"custom\":{\"x\":1},\"since\":\"2026-12-28T10:00:00Z\"}", Rules.Replace("\n", "\r\n") + "\r\n\r\n");
            Assert.Contains("\"since\": \"2026-12-28T10:00:00Z\"", json);
            var config = JObject.Parse(json);
            Assert.Equal("abc", (string)config["token"]);
            Assert.Equal(1, (int?)config["custom"]["x"]);
            Assert.Equal(4, ((JArray)config["noteRules"]).Count);
            Assert.Equal(json, NoteRules.Apply(json, Rules));

            var typed = Newtonsoft.Json.JsonConvert.DeserializeObject<BridgeConfig>(NoteRules.Apply("{}", "a\n\nb"));
            Assert.Equal("a\n\nb", NoteRules.FromJson(typed.NoteRulesText));
        }

        [Fact]
        public void EmptyRulesRemoveTheSetting_AndAPlainStringIsAccepted()
        {
            Assert.True(JObject.Parse(NoteRules.Apply("{\"noteRules\":[\"a\"],\"port\":1}", "  \r\n"))["noteRules"] == null);
            Assert.Equal("a\nb", NoteRules.FromJson(new JValue("a\r\nb\n")));
            Assert.True(NoteRules.FromJson(null) == null);
            Assert.True(NoteRules.FromJson(new JValue(5)) == null);
        }

        [Fact]
        public void BrokenConfigIsNotOverwritten()
        {
            var failed = false;
            try { NoteRules.Apply("{ \"token\": \"abc\", ", "x"); }
            catch (Newtonsoft.Json.JsonException) { failed = true; }
            Assert.True(failed);
        }

        [Fact]
        public void ClientsGetTheRulesFirstInInstructions_AndInTheNoteTools()
        {
            var instructions = Instructions.For(Rules);
            Assert.True(instructions.IndexOf(Rules, StringComparison.Ordinal) < 400);
            Assert.True(instructions.EndsWith(Instructions.Text, StringComparison.Ordinal));
            Assert.Equal(Instructions.Text, Instructions.For(null));

            var server = new McpServer(dispatcher: null, config: new BridgeConfig());
            var with = server.ToolList(Rules).Where(t => ((string)t["description"]).Contains(Rules)).Select(t => (string)t["name"]).ToList();
            Assert.Equal(new[] { "citavi_create_knowledge_item", "citavi_create_thought", "citavi_import_pdf_annotations", "citavi_update_knowledge_item" }, with);
            Assert.False(server.ToolList(null).Any(t => ((string)t["description"]).Contains("binding note-taking rules")));

            foreach (var tool in server.ToolList(new string('ş', 5000)))
                if (with.Contains((string)tool["name"])) Assert.Contains("citavi_status", (string)tool["description"]);
        }
    }
}
