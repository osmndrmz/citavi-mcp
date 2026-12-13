using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json;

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

        /// <summary>Reserved vector embedding mode (ADR 0003 Phase 3): off | local | endpoint.</summary>
        [JsonProperty("embeddings", NullValueHandling = NullValueHandling.Ignore)] public string Embeddings { get; set; }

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

        public static string Directory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "citavi-mcp");

        public static string FilePath => Path.Combine(Directory, "config.json");

        public static BridgeConfig LoadOrCreate()
        {
            System.IO.Directory.CreateDirectory(Directory);

            BridgeConfig config = null;
            if (File.Exists(FilePath))
            {
                config = JsonConvert.DeserializeObject<BridgeConfig>(File.ReadAllText(FilePath));
            }

            config = config ?? new BridgeConfig();
            if (config.Port <= 0) config.Port = DefaultPort;
            if (string.IsNullOrWhiteSpace(config.Token))
            {
                config.Token = NewToken();
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(config, Formatting.Indented));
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
