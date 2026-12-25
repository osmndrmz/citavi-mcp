using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// Shared configuration between the Citavi add-on and the MCP server.
    /// Stored in %APPDATA%\citavi-mcp\config.json and created on first start.
    /// The token prevents other local programs from talking to Citavi unnoticed.
    /// </summary>
    public sealed class BridgeConfig
    {
        public const int DefaultPort = 8765;

        [JsonProperty("port")] public int Port { get; set; } = DefaultPort;
        [JsonProperty("indexPort", DefaultValueHandling = DefaultValueHandling.Ignore)] public int IndexPort { get; set; }
        [JsonProperty("token")] public string Token { get; set; }
        [JsonProperty("readOnly")] public bool ReadOnly { get; set; }

        /// <summary>
        /// Embedding service for semantic search (ADR 0003 Phase 3), read by citavi-index.exe:
        /// local (default) = this computer only | endpoint = remote API allowed | off.
        /// </summary>
        [JsonProperty("embeddings", NullValueHandling = NullValueHandling.Ignore)] public string Embeddings { get; set; }

        /// <summary>Base address of an OpenAI-compatible API. Default: Ollama, http://127.0.0.1:11434/v1.</summary>
        [JsonProperty("embeddingUrl", NullValueHandling = NullValueHandling.Ignore)] public string EmbeddingUrl { get; set; }

        /// <summary>Embedding model name. Changing it requires a new build with semantic=true.</summary>
        [JsonProperty("embeddingModel", NullValueHandling = NullValueHandling.Ignore)] public string EmbeddingModel { get; set; }

        /// <summary>API key of a remote service. The variable CITAVI_MCP_EMBEDDING_API_KEY takes precedence.</summary>
        [JsonProperty("embeddingApiKey", NullValueHandling = NullValueHandling.Ignore)] public string EmbeddingApiKey { get; set; }

        /// <summary>Maximum seconds one command may wait for Citavi's UI thread (0 = default 300).</summary>
        [JsonProperty("uiTimeoutSeconds", DefaultValueHandling = DefaultValueHandling.Ignore)] public int UiTimeoutSeconds { get; set; }

        /// <summary>Default target folder for attachments.download. Empty = Documents\citavi-mcp\Downloads.</summary>
        [JsonProperty("downloadFolder", NullValueHandling = NullValueHandling.Ignore)] public string DownloadFolder { get; set; }

        /// <summary>Optional folder containing fulltext sidecars (*.txt) for PDFs (docs/FULLTEXT-SIDECAR.md).</summary>
        [JsonProperty("fulltextFolder", NullValueHandling = NullValueHandling.Ignore)] public string FulltextFolder { get; set; }

        /// <summary>Extra folders with custom citation styles (*.ccs), e.g. a relocated "Citavi 6\Custom Citation Styles".</summary>
        [JsonProperty("citationStyleFolders", NullValueHandling = NullValueHandling.Ignore)] public string[] CitationStyleFolders { get; set; }

        /// <summary>Projects (names as in Citavi's start window) opened automatically when Citavi starts.</summary>
        [JsonProperty("autoOpenProjects", NullValueHandling = NullValueHandling.Ignore)] public string[] AutoOpenProjects { get; set; }

        /// <summary>Language of the add-on's own screens (tr, de, ...). Empty or "auto" = the language of Citavi's interface.</summary>
        [JsonProperty("language", NullValueHandling = NullValueHandling.Ignore)] public string Language { get; set; }

        /// <summary>Default mode for citavi_attach_file when mode is omitted or "auto": auto | link | copy | move. Default: auto.</summary>
        [JsonProperty("defaultAttachMode")] public string DefaultAttachMode { get; set; } = "auto";

        /// <summary>Optional per-project attach mode overrides (project name -> auto | link | copy | move).</summary>
        [JsonProperty("attachModeByProject", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<string, string> AttachModeByProject { get; set; }

        /// <summary>Optional naming mode for copy/move attachments: keep (default) | auto | rename.</summary>
        [JsonProperty("defaultAttachNaming", NullValueHandling = NullValueHandling.Ignore)] public string DefaultAttachNaming { get; set; }

        /// <summary>Optional naming mode for citavi_download_attachments: citation (default) | original.</summary>
        [JsonProperty("defaultDownloadNaming", NullValueHandling = NullValueHandling.Ignore)] public string DefaultDownloadNaming { get; set; }

        /// <summary>Optional default PDF highlight color (#RRGGBB) when color is omitted.</summary>
        [JsonProperty("defaultHighlightColor", NullValueHandling = NullValueHandling.Ignore)] public string DefaultHighlightColor { get; set; }

        /// <summary>Optional PDF highlight color per knowledge item type (direct | indirect | summary | comment -> #RRGGBB).</summary>
        [JsonProperty("highlightColors", NullValueHandling = NullValueHandling.Ignore)] public Dictionary<string, string> HighlightColors { get; set; }

        /// <summary>Configuration loaded at add-on start.</summary>
        [JsonIgnore] public static BridgeConfig Current { get; private set; }

        [JsonIgnore]
        public string EffectiveDownloadFolder => string.IsNullOrWhiteSpace(DownloadFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "citavi-mcp", "Downloads")
            : Environment.ExpandEnvironmentVariables(DownloadFolder);

        [JsonIgnore]
        public int EffectiveIndexPort => IndexPort > 0 ? IndexPort : (Port > 0 ? Port : DefaultPort) + 1;

        [JsonIgnore]
        public string EffectiveFulltextFolder => string.IsNullOrWhiteSpace(FulltextFolder)
            ? null
            : Environment.ExpandEnvironmentVariables(FulltextFolder);

        [JsonIgnore]
        public string EffectiveDefaultAttachMode => NormalizeAttachMode(DefaultAttachMode);

        public static string NormalizeAttachMode(string value)
        {
            var v = value?.Trim().ToLowerInvariant();
            return v == "link" || v == "copy" || v == "move" ? v : "auto";
        }

        public static string NormalizeAttachNaming(string value)
        {
            var v = value?.Trim().ToLowerInvariant();
            return v == "auto" || v == "rename" ? v : "keep";
        }

        public static string NormalizeDownloadNaming(string value)
        {
            var v = value?.Trim().ToLowerInvariant();
            return v == "original" ? "original" : "citation";
        }

        private static BridgeConfig ReadLiveConfig()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var cfg = JsonConvert.DeserializeObject<BridgeConfig>(File.ReadAllText(FilePath, Encoding.UTF8));
                    if (cfg != null) return cfg;
                }
            }
            catch
            {
                // Fall back to the in-memory config when config.json cannot be parsed.
            }
            return Current ?? new BridgeConfig();
        }

        private static string TryLookupIgnoreCase(Dictionary<string, string> map, string key)
        {
            if (map == null || string.IsNullOrWhiteSpace(key)) return null;
            foreach (var kv in map)
            {
                if (string.Equals(kv.Key?.Trim(), key.Trim(), StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(kv.Value))
                {
                    return kv.Value.Trim();
                }
            }
            return null;
        }

        public static string ResolveConfiguredAttachMode(BridgeConfig cfg, string projectName)
        {
            var byProj = TryLookupIgnoreCase(cfg?.AttachModeByProject, projectName);
            if (byProj != null) return NormalizeAttachMode(byProj);
            return cfg?.EffectiveDefaultAttachMode ?? "auto";
        }

        public static string ReadDefaultAttachMode(string projectName = null) =>
            ResolveConfiguredAttachMode(ReadLiveConfig(), projectName);

        public static string ReadDefaultAttachNaming() =>
            NormalizeAttachNaming(ReadLiveConfig().DefaultAttachNaming);

        public static string ReadDefaultDownloadNaming() =>
            NormalizeDownloadNaming(ReadLiveConfig().DefaultDownloadNaming);

        public static string ResolveHighlightColor(BridgeConfig cfg, string explicitColor, string quotationType)
        {
            if (!string.IsNullOrWhiteSpace(explicitColor)) return explicitColor.Trim();

            if (cfg?.HighlightColors != null && !string.IsNullOrWhiteSpace(quotationType))
            {
                var friendly = FriendlyQuotationType(quotationType);
                foreach (var kv in cfg.HighlightColors)
                {
                    if (string.IsNullOrWhiteSpace(kv.Value)) continue;
                    var keyNorm = FriendlyQuotationType(kv.Key);
                    if (string.Equals(keyNorm, friendly, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(kv.Key?.Trim(), quotationType.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return kv.Value.Trim();
                    }
                }
            }

            return string.IsNullOrWhiteSpace(cfg?.DefaultHighlightColor) ? null : cfg.DefaultHighlightColor.Trim();
        }

        public static string ReadHighlightColor(string explicitColor, string quotationType) =>
            ResolveHighlightColor(ReadLiveConfig(), explicitColor, quotationType);

        private static string FriendlyQuotationType(string quotationType)
        {
            switch ((quotationType ?? "").Trim().ToLowerInvariant())
            {
                case "direct":
                case "directquotation":
                case "quotation":
                    return "direct";
                case "indirect":
                case "indirectquotation":
                case "paraphrase":
                    return "indirect";
                case "summary":
                case "abstract":
                    return "summary";
                case "comment":
                case "note":
                    return "comment";
                default:
                    return (quotationType ?? "").Trim();
            }
        }

        public static string Directory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "citavi-mcp");

        public static string FilePath => Path.Combine(Directory, "config.json");

        public static BridgeConfig LoadOrCreate()
        {
            System.IO.Directory.CreateDirectory(Directory);

            JObject raw = null;
            BridgeConfig config = null;
            if (File.Exists(FilePath))
            {
                var text = File.ReadAllText(FilePath, Encoding.UTF8);
                raw = string.IsNullOrWhiteSpace(text) ? new JObject() : JObject.Parse(text);
                config = raw.ToObject<BridgeConfig>();
            }

            config = config ?? new BridgeConfig();
            if (config.Port <= 0) config.Port = DefaultPort;
            config.DefaultAttachMode = config.EffectiveDefaultAttachMode;

            var dirty = false;
            if (string.IsNullOrWhiteSpace(config.Token))
            {
                config.Token = NewToken();
                dirty = true;
            }
            if (raw == null || string.IsNullOrWhiteSpace((string)raw["defaultAttachMode"]))
            {
                dirty = true;
            }

            if (dirty)
            {
                var obj = raw ?? new JObject();
                if (obj["port"] == null) obj["port"] = config.Port;
                obj["token"] = config.Token;
                if (obj["readOnly"] == null) obj["readOnly"] = config.ReadOnly;
                obj["defaultAttachMode"] = config.DefaultAttachMode;
                File.WriteAllText(FilePath, obj.ToString(Formatting.Indented) + Environment.NewLine, new UTF8Encoding(false));
            }

            Current = config;
            return config;
        }

        private static string NewToken()
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }

    internal static class BridgeLog
    {
        public static string LogFilePath => Path.Combine(BridgeConfig.Directory, "citavi-mcp.log");

        public static void Write(string message)
        {
            try
            {
                System.IO.Directory.CreateDirectory(BridgeConfig.Directory);
                File.AppendAllText(LogFilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never break Citavi.
            }
        }
    }
}
