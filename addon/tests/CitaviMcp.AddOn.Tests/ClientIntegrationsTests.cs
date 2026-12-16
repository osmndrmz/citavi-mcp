using System;
using System.Drawing;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Tests
{
    public sealed class ClientIntegrationsTests : IDisposable
    {
        private readonly string _tempDir;

        public ClientIntegrationsTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "citavi-mcp-tests-" + Guid.NewGuid().ToString("N"));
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
                // Best-effort cleanup of temp directory.
            }
        }

        [Fact]
        public void JsonServerHelpers_UpsertAndRemovePreserveOtherServersAndCreateBackup()
        {
            var cfgPath = Path.Combine(_tempDir, "claude_desktop_config.json");
            File.WriteAllText(
                cfgPath,
                "{\"mcpServers\":{\"other\":{\"command\":\"other.exe\"}}}",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            Assert.False(ClientIntegrations.HasJsonServer(cfgPath, "mcpServers", "Citavi"));

            var entry = new JObject { ["command"] = @"C:\Citavi\AddOns\citavi-mcp.exe" };
            ClientIntegrations.UpsertJsonServer(cfgPath, "mcpServers", "Citavi", entry);

            Assert.True(File.Exists(cfgPath + ".bak"));
            Assert.True(ClientIntegrations.HasJsonServer(cfgPath, "mcpServers", "Citavi"));
            Assert.True(ClientIntegrations.HasJsonServer(cfgPath, "mcpServers", "other"));

            ClientIntegrations.RemoveJsonServer(cfgPath, "mcpServers", "Citavi");
            Assert.False(ClientIntegrations.HasJsonServer(cfgPath, "mcpServers", "Citavi"));
            Assert.True(ClientIntegrations.HasJsonServer(cfgPath, "mcpServers", "other"));
        }

        [Fact]
        public void TomlServerHelpers_UpsertAndRemovePreserveExistingSections()
        {
            var tomlPath = Path.Combine(_tempDir, "config.toml");
            File.WriteAllText(
                tomlPath,
                "model = 'o3'\n\n[mcp_servers.other]\ncommand = 'other.exe'\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            Assert.False(ClientIntegrations.HasTomlSection(tomlPath, "mcp_servers.Citavi"));

            ClientIntegrations.UpsertTomlServer(tomlPath, "mcp_servers.Citavi", @"C:\Citavi\AddOns\citavi-mcp.exe");
            Assert.True(ClientIntegrations.HasTomlSection(tomlPath, "mcp_servers.Citavi"));
            Assert.True(ClientIntegrations.HasTomlSection(tomlPath, "mcp_servers.other"));

            ClientIntegrations.RemoveTomlServer(tomlPath, "mcp_servers.Citavi");
            Assert.False(ClientIntegrations.HasTomlSection(tomlPath, "mcp_servers.Citavi"));
            Assert.True(ClientIntegrations.HasTomlSection(tomlPath, "mcp_servers.other"));
            var remaining = File.ReadAllText(tomlPath, Encoding.UTF8);
            Assert.Contains("model = 'o3'", remaining);
        }

        [Fact]
        public void MenuIcons_ForCodexClient_ReturnsHighContrast16x16DarkBadgeWithWhiteEmblem()
        {
            var client = new McpClientInfo(
                id: "codex",
                displayName: "OpenAI Codex",
                configPath: Path.Combine(_tempDir, "config.toml"),
                isInstalled: true,
                format: ClientConfigFormat.Toml);

            var image = MenuIcons.ForClient(client);
            Assert.NotNull(image);
            Assert.Equal(16, image.Width);
            Assert.Equal(16, image.Height);

            var bmp = image as Bitmap;
            Assert.NotNull(bmp);

            var hasDarkBadgePixel = false;
            var hasWhiteEmblemPixel = false;
            for (var y = 0; y < bmp.Height; y++)
            {
                for (var x = 0; x < bmp.Width; x++)
                {
                    var c = bmp.GetPixel(x, y);
                    if (c.A >= 200)
                    {
                        var lum = (c.R + c.G + c.B) / 3;
                        if (lum < 60) hasDarkBadgePixel = true;
                        if (c.R >= 200 && c.G >= 200 && c.B >= 200) hasWhiteEmblemPixel = true;
                    }
                }
            }

            Assert.True(hasDarkBadgePixel, "Expected dark badge background pixels in codex icon.");
            Assert.True(hasWhiteEmblemPixel, "Expected bright white emblem pixels in codex icon.");
        }
    }
}
