using System;
using System.Collections.Generic;
using System.Linq;
using CitaviMcp.AddOn.Mcp;
using CitaviMcp.AddOn.Mcp.Tools;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class ToolCatalogTests
    {
        [Fact]
        public void RegisterAll_RegistersExact89UniqueValidTools()
        {
            var registry = new ToolRegistry();
            ToolCatalog.RegisterAll(registry);

            var tools = registry.All.ToList();
            Assert.Equal(89, tools.Count);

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
            Assert.Equal(89, tools.Count);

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
    }
}
