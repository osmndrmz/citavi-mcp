using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn
{
    internal enum ClientConfigFormat
    {
        Json,
        Toml,
    }

    internal sealed class McpClientInfo
    {
        private const string ServerKey = "Citavi";
        private const string LegacyServerKey = "citavi";
        private const string TomlSection = "mcp_servers.Citavi";
        private const string LegacyTomlSection = "mcp_servers.citavi";

        private readonly string _jsonRootKey;
        private readonly bool _includeStdioType;

        public string Id { get; }
        public string DisplayName { get; }
        public string ConfigPath { get; }
        public string IconExePath { get; }
        public bool IsInstalled { get; }
        public ClientConfigFormat Format { get; }
        public bool IsConfigured { get; private set; }

        internal McpClientInfo(
            string id,
            string displayName,
            string configPath,
            bool isInstalled,
            ClientConfigFormat format,
            string jsonRootKey = "mcpServers",
            bool includeStdioType = false,
            string iconExePath = null)
        {
            Id = id;
            DisplayName = displayName;
            ConfigPath = configPath;
            IconExePath = iconExePath;
            IsInstalled = isInstalled;
            Format = format;
            _jsonRootKey = jsonRootKey;
            _includeStdioType = includeStdioType;
            RefreshConfigured();
        }

        public void RefreshConfigured()
        {
            IsConfigured = Format == ClientConfigFormat.Toml
                ? ClientIntegrations.HasTomlSection(ConfigPath, TomlSection)
                  || ClientIntegrations.HasTomlSection(ConfigPath, LegacyTomlSection)
                : ClientIntegrations.HasJsonServer(ConfigPath, _jsonRootKey, ServerKey)
                  || ClientIntegrations.HasJsonServer(ConfigPath, _jsonRootKey, LegacyServerKey);
        }

        public void Install(string stdioExePath)
        {
            if (string.IsNullOrWhiteSpace(stdioExePath) || !File.Exists(stdioExePath))
                throw new FileNotFoundException("citavi-mcp.exe was not found.", stdioExePath);

            if (Format == ClientConfigFormat.Toml)
            {
                ClientIntegrations.RemoveTomlServer(ConfigPath, LegacyTomlSection);
                ClientIntegrations.UpsertTomlServer(ConfigPath, TomlSection, stdioExePath);
            }
            else
            {
                ClientIntegrations.RemoveJsonServer(ConfigPath, _jsonRootKey, LegacyServerKey);
                var entry = new JObject();
                if (_includeStdioType) entry["type"] = "stdio";
                entry["command"] = stdioExePath;
                entry["args"] = new JArray();
                ClientIntegrations.UpsertJsonServer(ConfigPath, _jsonRootKey, ServerKey, entry);
            }
            RefreshConfigured();
        }

        public void Remove()
        {
            if (Format == ClientConfigFormat.Toml)
            {
                ClientIntegrations.RemoveTomlServer(ConfigPath, TomlSection);
                ClientIntegrations.RemoveTomlServer(ConfigPath, LegacyTomlSection);
            }
            else
            {
                ClientIntegrations.RemoveJsonServer(ConfigPath, _jsonRootKey, ServerKey);
                ClientIntegrations.RemoveJsonServer(ConfigPath, _jsonRootKey, LegacyServerKey);
            }
            RefreshConfigured();
        }
    }

    /// <summary>
    /// Detects locally installed AI/MCP clients on Windows and registers, updates, or removes
    /// the Citavi MCP stdio entry without disturbing any existing servers or settings.
    /// </summary>
    internal static class ClientIntegrations
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string FindStdioExe()
        {
            var addonDir = Path.GetDirectoryName(typeof(Addon).Assembly.Location) ?? "";
            var alongsideAddon = Path.Combine(addonDir, "citavi-mcp.exe");
            if (File.Exists(alongsideAddon)) return Path.GetFullPath(alongsideAddon);

            var inDataDir = Path.Combine(BridgeConfig.Directory, "citavi-mcp.exe");
            if (File.Exists(inDataDir)) return Path.GetFullPath(inDataDir);

            return null;
        }

        public static IList<McpClientInfo> DetectInstalled()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var pf64 = Environment.GetEnvironmentVariable("ProgramW6432")
                       ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            var claudeCodeExe = FirstExisting(
                Path.Combine(home, ".local", "bin", "claude.exe"),
                FindOnPath("claude.exe"));

            var antigravityIconExe = FirstExisting(
                Path.Combine(localAppData, "Programs", "antigravity", "Antigravity.exe"),
                FindOnPath("Antigravity.exe", "antigravity.exe"));

            var codexIconExe = FindAppxExecutable("OpenAI.Codex_", Path.Combine("app", "Codex.exe"));

            var cursorExe = FirstExisting(
                Path.Combine(localAppData, "Programs", "cursor", "Cursor.exe"),
                Path.Combine(pf64, "cursor", "Cursor.exe"),
                FindOnPath("Cursor.exe", "cursor.exe"));

            var vscodeExe = FirstExisting(
                FindOnPath("Code.exe", "code.exe"),
                Path.Combine(localAppData, "Programs", "Microsoft VS Code", "Code.exe"),
                Path.Combine(pf64, "Microsoft VS Code", "Code.exe"));

            var windsurfExe = FirstExisting(
                Path.Combine(localAppData, "Programs", "Windsurf", "Windsurf.exe"),
                Path.Combine(pf64, "Windsurf", "Windsurf.exe"),
                FindOnPath("Windsurf.exe", "windsurf.exe"));

            var candidates = new List<McpClientInfo>
            {
                DetectClaudeDesktop(appData, localAppData),
                new McpClientInfo(
                    id: "claude_code",
                    displayName: "Claude Code",
                    configPath: Path.Combine(home, ".claude.json"),
                    isInstalled: claudeCodeExe != null || ExistsOnPath("claude.cmd", "claude.ps1"),
                    format: ClientConfigFormat.Json,
                    jsonRootKey: "mcpServers",
                    includeStdioType: true,
                    iconExePath: claudeCodeExe),
                new McpClientInfo(
                    id: "antigravity",
                    displayName: "Antigravity",
                    configPath: Path.Combine(home, ".gemini", "config", "mcp_config.json"),
                    isInstalled: antigravityIconExe != null
                        || File.Exists(Path.Combine(localAppData, "agy", "bin", "agy.exe"))
                        || ExistsOnPath("agy.exe", "agy.cmd"),
                    format: ClientConfigFormat.Json,
                    jsonRootKey: "mcpServers",
                    iconExePath: antigravityIconExe),
                new McpClientInfo(
                    id: "gemini_cli",
                    displayName: "Gemini CLI",
                    configPath: Path.Combine(home, ".gemini", "settings.json"),
                    isInstalled: ExistsOnPath("gemini.exe", "gemini.cmd", "gemini.ps1"),
                    format: ClientConfigFormat.Json,
                    jsonRootKey: "mcpServers"),
                new McpClientInfo(
                    id: "codex",
                    displayName: "OpenAI Codex",
                    configPath: Path.Combine(home, ".codex", "config.toml"),
                    isInstalled: codexIconExe != null
                        || ExistsOnPath("codex.exe", "codex.cmd", "codex.ps1")
                        || HasPackage(localAppData, "OpenAI.Codex_*"),
                    format: ClientConfigFormat.Toml,
                    iconExePath: codexIconExe),
                new McpClientInfo(
                    id: "cursor",
                    displayName: "Cursor",
                    configPath: Path.Combine(home, ".cursor", "mcp.json"),
                    isInstalled: cursorExe != null || ExistsOnPath("cursor.cmd"),
                    format: ClientConfigFormat.Json,
                    jsonRootKey: "mcpServers",
                    iconExePath: cursorExe),
                new McpClientInfo(
                    id: "vscode",
                    displayName: "VS Code",
                    configPath: Path.Combine(appData, "Code", "User", "mcp.json"),
                    isInstalled: vscodeExe != null || ExistsOnPath("code.cmd"),
                    format: ClientConfigFormat.Json,
                    jsonRootKey: "servers",
                    includeStdioType: true,
                    iconExePath: vscodeExe),
                new McpClientInfo(
                    id: "windsurf",
                    displayName: "Windsurf",
                    configPath: Path.Combine(home, ".codeium", "windsurf", "mcp_config.json"),
                    isInstalled: windsurfExe != null || ExistsOnPath("windsurf.cmd"),
                    format: ClientConfigFormat.Json,
                    jsonRootKey: "mcpServers",
                    iconExePath: windsurfExe),
            };

            return candidates.Where(c => c.IsInstalled).ToList();
        }

        private static McpClientInfo DetectClaudeDesktop(string appData, string localAppData)
        {
            string modernMsixCfg = null;
            var claudeDataDir = Path.Combine(localAppData, "Claude-Data");
            if (Directory.Exists(claudeDataDir))
            {
                try
                {
                    var dirs = Directory.GetDirectories(claudeDataDir, "claude_*");
                    var preferred = dirs.FirstOrDefault(d => File.Exists(Path.Combine(d, "claude_desktop_config.json")))
                                    ?? dirs.FirstOrDefault();
                    if (preferred != null)
                        modernMsixCfg = Path.Combine(preferred, "claude_desktop_config.json");
                }
                catch
                {
                    // Ignore inaccessible directories.
                }
            }

            string legacyMsixCfg = null;
            var packagesDir = Path.Combine(localAppData, "Packages");
            if (Directory.Exists(packagesDir))
            {
                try
                {
                    var pkg = Directory.GetDirectories(packagesDir, "Claude_*").FirstOrDefault();
                    if (pkg != null)
                        legacyMsixCfg = Path.Combine(pkg, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json");
                }
                catch
                {
                    // Ignore inaccessible directories.
                }
            }

            var classicExe = FindClassicClaudeExe(localAppData);
            var classicCfg = Path.Combine(appData, "Claude", "claude_desktop_config.json");

            var appxExe = FindAppxExecutable("Claude_", Path.Combine("app", "Claude.exe"));
            var iconExe = appxExe ?? classicExe;

            var configPath = modernMsixCfg ?? (classicExe != null ? classicCfg : legacyMsixCfg ?? classicCfg);
            var isInstalled = modernMsixCfg != null || legacyMsixCfg != null || classicExe != null;

            return new McpClientInfo(
                id: "claude_desktop",
                displayName: "Claude Desktop",
                configPath: configPath,
                isInstalled: isInstalled,
                format: ClientConfigFormat.Json,
                jsonRootKey: "mcpServers",
                iconExePath: iconExe);
        }

        private static string FindClassicClaudeExe(string localAppData)
        {
            var dir = Path.Combine(localAppData, "AnthropicClaude");
            if (!Directory.Exists(dir)) return null;
            var top = Path.Combine(dir, "claude.exe");
            if (File.Exists(top)) return top;
            try
            {
                return Directory.GetDirectories(dir, "app-*")
                    .Select(d => Path.Combine(d, "claude.exe"))
                    .FirstOrDefault(File.Exists);
            }
            catch
            {
                return null;
            }
        }

        private static string FindAppxExecutable(string packagePrefix, string relativeExePath)
        {
            try
            {
                using (var repo = Registry.CurrentUser.OpenSubKey(
                    @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (repo == null) return null;
                    foreach (var subName in repo.GetSubKeyNames())
                    {
                        if (!subName.StartsWith(packagePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        using (var sub = repo.OpenSubKey(subName))
                        {
                            var root = sub?.GetValue("PackageRootFolder") as string;
                            if (string.IsNullOrEmpty(root)) continue;
                            var exe = Path.Combine(root, relativeExePath);
                            if (File.Exists(exe)) return exe;
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry access issues.
            }
            return null;
        }

        private static string FirstExisting(params string[] paths) =>
            paths.FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p));

        private static bool HasPackage(string localAppData, string pattern)
        {
            var packagesDir = Path.Combine(localAppData, "Packages");
            if (!Directory.Exists(packagesDir)) return false;
            try { return Directory.GetDirectories(packagesDir, pattern).Length > 0; }
            catch { return false; }
        }

        private static bool ExistsOnPath(params string[] fileNames) => FindOnPath(fileNames) != null;

        private static string FindOnPath(params string[] fileNames)
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(pathEnv)) return null;

            foreach (var dir in pathEnv.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                var cleanDir = dir.Trim().Trim('"');
                foreach (var name in fileNames)
                {
                    try
                    {
                        var full = Path.Combine(cleanDir, name);
                        if (File.Exists(full)) return full;
                    }
                    catch
                    {
                        // Ignore invalid PATH entries.
                    }
                }
            }
            return null;
        }

        // --- JSON helpers -------------------------------------------------------------------------

        internal static bool HasJsonServer(string path, string rootKey, string serverKey)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                var root = ReadJsonObject(path);
                return root[rootKey] is JObject servers && servers[serverKey] != null;
            }
            catch
            {
                return false;
            }
        }

        internal static void UpsertJsonServer(string path, string rootKey, string serverKey, JObject entry)
        {
            var root = ReadOrCreateJsonObject(path);
            if (!(root[rootKey] is JObject servers))
            {
                servers = new JObject();
                root[rootKey] = servers;
            }
            servers[serverKey] = entry;
            WriteBackedUpText(path, root.ToString(Formatting.Indented) + Environment.NewLine);
        }

        internal static void RemoveJsonServer(string path, string rootKey, string serverKey)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            var root = ReadJsonObject(path);
            if (root[rootKey] is JObject servers && servers.Remove(serverKey))
                WriteBackedUpText(path, root.ToString(Formatting.Indented) + Environment.NewLine);
        }

        private static JObject ReadJsonObject(string path)
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text)) return new JObject();
            return JObject.Parse(text);
        }

        private static JObject ReadOrCreateJsonObject(string path)
        {
            return File.Exists(path) ? ReadJsonObject(path) : new JObject();
        }

        // --- TOML helpers (Codex) -----------------------------------------------------------------

        internal static bool HasTomlSection(string path, string sectionName)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                var pattern = new Regex(@"^\s*\[" + Regex.Escape(sectionName) + @"\]\s*(?:#.*)?$");
                return File.ReadAllLines(path, Encoding.UTF8).Any(line => pattern.IsMatch(line));
            }
            catch
            {
                return false;
            }
        }

        internal static void UpsertTomlServer(string path, string sectionName, string commandPath)
        {
            var lines = File.Exists(path)
                ? StripTomlSection(File.ReadAllLines(path, Encoding.UTF8), sectionName)
                : new List<string>();

            while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[lines.Count - 1]))
                lines.RemoveAt(lines.Count - 1);

            if (lines.Count > 0) lines.Add("");
            lines.Add($"[{sectionName}]");
            lines.Add("command = " + FormatTomlString(commandPath));

            WriteBackedUpText(path, string.Join(Environment.NewLine, lines) + Environment.NewLine);
        }

        internal static void RemoveTomlServer(string path, string sectionName)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            var existing = File.ReadAllLines(path, Encoding.UTF8);
            var cleaned = StripTomlSection(existing, sectionName);
            if (cleaned.Count == existing.Length) return;

            while (cleaned.Count > 0 && string.IsNullOrWhiteSpace(cleaned[cleaned.Count - 1]))
                cleaned.RemoveAt(cleaned.Count - 1);

            var content = cleaned.Count == 0 ? "" : string.Join(Environment.NewLine, cleaned) + Environment.NewLine;
            WriteBackedUpText(path, content);
        }

        private static List<string> StripTomlSection(string[] lines, string sectionName)
        {
            var result = new List<string>(lines.Length);
            var skipping = false;
            var targetPrefix = "[" + sectionName;

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("[", StringComparison.Ordinal) && !trimmed.StartsWith("[[", StringComparison.Ordinal))
                {
                    var isTarget = string.Equals(trimmed, targetPrefix + "]", StringComparison.Ordinal)
                                   || trimmed.StartsWith(targetPrefix + ".", StringComparison.Ordinal);
                    if (isTarget)
                    {
                        skipping = true;
                        continue;
                    }
                    skipping = false;
                }
                else if (trimmed.StartsWith("[[", StringComparison.Ordinal))
                {
                    skipping = false;
                }

                if (!skipping) result.Add(line);
            }

            return result;
        }

        private static string FormatTomlString(string value)
        {
            if (!value.Contains("'")) return $"'{value}'";
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static void WriteBackedUpText(string path, string content)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
            File.WriteAllText(path, content, Utf8NoBom);
        }
    }
}
