using System;
using System.Collections.Generic;
using System.Linq;
using CitaviMcp.AddOn;
using CitaviMcp.AddOn.Handlers;
using CitaviMcp.AddOn.Mcp;
using CitaviMcp.AddOn.Mcp.Tools;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class ToolCatalogTests
    {
        [Fact]
        public void RegisterAll_RegistersExact93UniqueValidTools()
        {
            var registry = new ToolRegistry();
            ToolCatalog.RegisterAll(registry);

            var tools = registry.All.ToList();
            Assert.Equal(93, tools.Count);

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tool in tools)
            {
                Assert.True(names.Add(tool.Name), $"Duplicate tool name: {tool.Name}");
                Assert.True(tool.Name.StartsWith("citavi_", StringComparison.Ordinal), $"Tool missing citavi_ prefix: {tool.Name}");
                Assert.False(tool.Name.StartsWith("citavi_citavi_", StringComparison.Ordinal), $"Duplicate citavi_ prefix on: {tool.Name}");
                Assert.False(string.IsNullOrWhiteSpace(tool.Description), $"Empty description on {tool.Name}");

                var json = tool.ToJson();
                var schema = json["inputSchema"] as JObject;
                Assert.NotNull(schema);
                Assert.Equal("object", (string)schema["type"]);
                Assert.NotNull(json["annotations"]);
            }
        }

        [Fact]
        public void McpServer_InitializeAndToolsList_RespectSessionAndProtocol()
        {
            var server = new McpServer(dispatcher: null, config: new BridgeConfig());

            var initReq = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 1,
                ["method"] = "initialize",
                ["params"] = new JObject
                {
                    ["protocolVersion"] = "2025-11-25",
                    ["clientInfo"] = new JObject { ["name"] = "test-runner", ["version"] = "1.0" },
                },
            };

            var initResp = (JObject)server.Handle(initReq.ToString(), null, out var sessionId);
            Assert.False(string.IsNullOrWhiteSpace(sessionId));
            Assert.Equal("2025-11-25", (string)initResp["result"]?["protocolVersion"]);
            Assert.Equal("Citavi", (string)initResp["result"]?["serverInfo"]?["name"]);
            Assert.Equal("Citavi", (string)initResp["result"]?["serverInfo"]?["title"]);
            var icons = initResp["result"]?["serverInfo"]?["icons"] as JArray;
            Assert.NotNull(icons);
            Assert.Equal(2, icons.Count);

            var listReq = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 2,
                ["method"] = "tools/list",
                ["params"] = new JObject(),
            };

            var listResp = (JObject)server.Handle(listReq.ToString(), sessionId, out _);
            var tools = listResp["result"]?["tools"] as JArray;
            Assert.NotNull(tools);
            Assert.Equal(93, tools.Count);

            var unknownReq = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 3,
                ["method"] = "tools/call",
                ["params"] = new JObject { ["name"] = "does_not_exist", ["arguments"] = new JObject() },
            };

            var errResp = (JObject)server.Handle(unknownReq.ToString(), sessionId, out _);
            Assert.Equal(-32602, (int?)errResp["error"]?["code"]);

            server.EndSession(sessionId);
        }

        [Fact]
        public void McpServer_UnsupportedProtocol_FallsBackToNewestSupported()
        {
            var server = new McpServer(dispatcher: null, config: new BridgeConfig());
            var initReq = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = 1,
                ["method"] = "initialize",
                ["params"] = new JObject { ["protocolVersion"] = "1999-01-01" },
            };

            var resp = (JObject)server.Handle(initReq.ToString(), null, out _);
            Assert.Equal(McpServer.SupportedProtocolVersions[0], (string)resp["result"]?["protocolVersion"]);
        }

        [Fact]
        public void ReferenceTools_ExposeOrganizationsRolesSeriesTitleAndPublishers()
        {
            var registry = new ToolRegistry();
            ToolCatalog.RegisterAll(registry);

            var createProps = (JObject)registry.All.First(t => t.Name == "citavi_create_reference").ToJson()["inputSchema"]["properties"];
            foreach (var key in new[] { "organizations", "translators", "collaborators", "others_involved", "series_title" })
                Assert.NotNull(createProps[key]);

            var updateProps = (JObject)registry.All.First(t => t.Name == "citavi_update_reference").ToJson()["inputSchema"]["properties"];
            foreach (var key in new[] { "organizations", "translators", "collaborators", "others_involved", "series_title", "publishers" })
                Assert.NotNull(updateProps[key]);
        }

        [Fact]
        public void ReferenceHandlers_ToStringList_PreservesCommasAndConvertsShort()
        {
            var items = ReferenceHandlers.ToStringList(JToken.FromObject("Kandemir, Ahmet; Yılmaz, Ali"));
            Assert.Equal(2, items.Count);
            Assert.Equal("Kandemir, Ahmet", items[0]);
            Assert.Equal("Yılmaz, Ali", items[1]);

            Assert.Equal(0, ReferenceHandlers.ToStringList(JToken.FromObject("")).Count);
            Assert.Equal((short)3, Cv.Convert("3", typeof(short)));
        }

        [Fact]
        public void AttachFileTool_And_ResolveAttachMode_RespectAutoLinkCopyMove()
        {
            var registry = new ToolRegistry();
            ToolCatalog.RegisterAll(registry);

            var attachTool = registry.All.First(t => t.Name == "citavi_attach_file").ToJson();
            var modeProp = attachTool["inputSchema"]?["properties"]?["mode"] as JObject;
            Assert.NotNull(modeProp);
            Assert.Equal("auto", (string)modeProp["default"]);
            var enumVals = (modeProp["enum"] as JArray)?.Select(x => (string)x).ToArray();
            Assert.NotNull(enumVals);
            Assert.Equal(4, enumVals.Length);
            Assert.Equal("auto", enumVals[0]);
            Assert.Equal("link", enumVals[1]);
            Assert.Equal("copy", enumVals[2]);
            Assert.Equal("move", enumVals[3]);

            Assert.Equal("auto", BridgeConfig.NormalizeAttachMode(null));
            Assert.Equal("auto", BridgeConfig.NormalizeAttachMode("  "));
            Assert.Equal("auto", BridgeConfig.NormalizeAttachMode("unknown"));
            Assert.Equal("link", BridgeConfig.NormalizeAttachMode(" LINK "));
            Assert.Equal("copy", BridgeConfig.NormalizeAttachMode("Copy"));
            Assert.Equal("move", BridgeConfig.NormalizeAttachMode("move"));

            // Explicit mode overrides everything.
            Assert.Equal("copy", AttachmentHandlers.ResolveAttachMode("copy", "link", false, 100, 0));
            Assert.Equal("link", AttachmentHandlers.ResolveAttachMode("link", "copy", true, 0, 100));
            Assert.Equal("move", AttachmentHandlers.ResolveAttachMode("move", "auto", false, 10, 0));

            // Omitted or "auto" respects configured default.
            Assert.Equal("link", AttachmentHandlers.ResolveAttachMode(null, "link", true, 0, 50));
            Assert.Equal("copy", AttachmentHandlers.ResolveAttachMode("auto", "copy", false, 50, 0));
            Assert.Equal("move", AttachmentHandlers.ResolveAttachMode(null, "move", false, 0, 0));

            // Configured "auto" + auto/omitted detects per project.
            Assert.Equal("copy", AttachmentHandlers.ResolveAttachMode(null, "auto", true, 10, 0));
            Assert.Equal("link", AttachmentHandlers.ResolveAttachMode(null, "auto", false, 10, 0));
            Assert.Equal("link", AttachmentHandlers.ResolveAttachMode("auto", "auto", false, 2, 2));
            Assert.Equal("copy", AttachmentHandlers.ResolveAttachMode(null, "auto", false, 0, 0));
            Assert.Equal("copy", AttachmentHandlers.ResolveAttachMode("auto", "auto", false, 1, 5));
        }

        [Fact]
        public void BridgeConfig_ResolvesProjectAttachModeHighlightColorsAndNaming()
        {
            var cfg = new BridgeConfig
            {
                DefaultAttachMode = "copy",
                AttachModeByProject = new Dictionary<string, string>
                {
                    ["Zararın Tazmininde İlliyet İlkesi [Tez Tamamı]"] = "LINK",
                    ["Mixed Project"] = "auto",
                },
                DefaultAttachNaming = "RENAME",
                DefaultDownloadNaming = "ORIGINAL",
                DefaultHighlightColor = "#FFEB3B",
                HighlightColors = new Dictionary<string, string>
                {
                    ["direct"] = "#FFF59D",
                    ["IndirectQuotation"] = "#80DEEA",
                    ["comment"] = "#FFCC80",
                },
            };

            Assert.Equal("link", BridgeConfig.ResolveConfiguredAttachMode(cfg, "Zararın Tazmininde İlliyet İlkesi [Tez Tamamı]"));
            Assert.Equal("auto", BridgeConfig.ResolveConfiguredAttachMode(cfg, "mixed project"));
            Assert.Equal("copy", BridgeConfig.ResolveConfiguredAttachMode(cfg, "Other Project"));
            Assert.Equal("copy", BridgeConfig.ResolveConfiguredAttachMode(cfg, null));

            Assert.Equal("#123456", BridgeConfig.ResolveHighlightColor(cfg, " #123456 ", "DirectQuotation"));
            Assert.Equal("#FFF59D", BridgeConfig.ResolveHighlightColor(cfg, null, "DirectQuotation"));
            Assert.Equal("#80DEEA", BridgeConfig.ResolveHighlightColor(cfg, null, "indirect"));
            Assert.Equal("#FFCC80", BridgeConfig.ResolveHighlightColor(cfg, null, "Comment"));
            Assert.Equal("#FFEB3B", BridgeConfig.ResolveHighlightColor(cfg, null, "Summary"));
            Assert.True(BridgeConfig.ResolveHighlightColor(new BridgeConfig(), null, "Summary") == null);

            Assert.Equal("rename", BridgeConfig.NormalizeAttachNaming(cfg.DefaultAttachNaming));
            Assert.Equal("auto", BridgeConfig.NormalizeAttachNaming(" auto "));
            Assert.Equal("keep", BridgeConfig.NormalizeAttachNaming("invalid"));

            Assert.Equal("original", BridgeConfig.NormalizeDownloadNaming(cfg.DefaultDownloadNaming));
            Assert.Equal("citation", BridgeConfig.NormalizeDownloadNaming("other"));
        }

        [Fact]
        public void NewAuditTools_AreRegisteredWithExpectedSchemas()
        {
            var registry = new ToolRegistry();
            ToolCatalog.RegisterAll(registry);

            var findIncomplete = registry.All.FirstOrDefault(t => t.Name == "citavi_find_incomplete");
            Assert.NotNull(findIncomplete);
            var fiProps = (JObject)findIncomplete.ToJson()["inputSchema"]["properties"];
            foreach (var key in new[] { "fields", "category", "reference_ids", "reference_type", "limit" })
                Assert.NotNull(fiProps[key]);
            Assert.True((bool)findIncomplete.ToJson()["annotations"]["readOnlyHint"]);

            var enrich = registry.All.FirstOrDefault(t => t.Name == "citavi_enrich_reference");
            Assert.NotNull(enrich);
            var enrichJson = enrich.ToJson();
            var enrichProps = (JObject)enrichJson["inputSchema"]["properties"];
            foreach (var key in new[] { "reference_id", "fields", "overwrite", "dry_run" })
                Assert.NotNull(enrichProps[key]);
            Assert.True((bool)enrichJson["annotations"]["openWorldHint"]);
            var required = (JArray)enrichJson["inputSchema"]["required"];
            Assert.Contains(required, x => (string)x == "reference_id");

            var verify = registry.All.FirstOrDefault(t => t.Name == "citavi_verify_attachments");
            Assert.NotNull(verify);
            var vProps = (JObject)verify.ToJson()["inputSchema"]["properties"];
            foreach (var key in new[] { "reference_ids", "category", "only_broken", "only_pdf", "limit" })
                Assert.NotNull(vProps[key]);
            Assert.Equal(true, (bool)vProps["only_broken"]["default"]);

            var suggest = registry.All.FirstOrDefault(t => t.Name == "citavi_suggest_citations_for_text");
            Assert.NotNull(suggest);
            var sJson = suggest.ToJson();
            var sProps = (JObject)sJson["inputSchema"]["properties"];
            foreach (var key in new[] { "text", "translations", "category", "exclude_reference_ids", "limit", "passages_per_reference" })
                Assert.NotNull(sProps[key]);
            Assert.True((bool)sJson["annotations"]["readOnlyHint"]);
            Assert.Contains((JArray)sJson["inputSchema"]["required"], x => (string)x == "text");
        }
    }
}
