using System;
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
    }
}
