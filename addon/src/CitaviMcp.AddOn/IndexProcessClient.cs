using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using CitaviMcp.AddOn.Mcp;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// Starts citavi-index.exe on demand and forwards fulltext search/index requests over
    /// the local bearer-authenticated HTTP channel (ADR 0003).
    /// </summary>
    internal static class IndexProcessClient
    {
        private static readonly object StartLock = new object();

        public static JToken PostJson(string path, object body, int timeoutMs = 310000)
        {
            var cfg = BridgeConfig.Current ?? BridgeConfig.LoadOrCreate();
            EnsureRunning(cfg);
            return SendRaw(cfg, path, body, timeoutMs);
        }

        /// <summary>Sends a request only if citavi-index.exe is already running; never spawns a process.</summary>
        public static JToken TryPostJsonIfRunning(string path, object body, int timeoutMs = 1500)
        {
            var cfg = BridgeConfig.Current;
            if (cfg == null) return null;
            try
            {
                return SendRaw(cfg, path, body, timeoutMs);
            }
            catch
            {
                return null;
            }
        }

        public static void TryShutdown(BridgeConfig cfg)
        {
            if (cfg == null) return;
            try
            {
                SendRaw(cfg, "/shutdown", new { }, 1000);
            }
            catch
            {
                // Best-effort cleanup when Citavi exits.
            }
        }

        private static void EnsureRunning(BridgeConfig cfg)
        {
            if (IsHealthy(cfg)) return;

            lock (StartLock)
            {
                if (IsHealthy(cfg)) return;

                var exePath = FindIndexExecutable()
                              ?? throw new ToolException(
                                  "citavi-index.exe not found next to CitaviMcp.AddOn.dll or in %APPDATA%\\citavi-mcp. " +
                                  "Re-run install or build CitaviMcp.Index.");

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = $"--port {cfg.EffectiveIndexPort}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory,
                };

                try
                {
                    Process.Start(psi);
                }
                catch (Exception ex)
                {
                    throw new ToolException("Failed to start citavi-index.exe: " + ex.Message);
                }

                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < deadline)
                {
                    if (IsHealthy(cfg)) return;
                    Thread.Sleep(100);
                }

                throw new ToolException($"citavi-index.exe did not become ready on 127.0.0.1:{cfg.EffectiveIndexPort} within 5 seconds.");
            }
        }

        private static bool IsHealthy(BridgeConfig cfg)
        {
            try
            {
                var res = SendRaw(cfg, "/health", new { }, 1000) as JObject;
                return res != null && (bool?)res["ok"] == true;
            }
            catch
            {
                return false;
            }
        }

        private static string FindIndexExecutable()
        {
            var dllDir = Path.GetDirectoryName(typeof(IndexProcessClient).Assembly.Location);
            if (!string.IsNullOrEmpty(dllDir))
            {
                var nextToDll = Path.Combine(dllDir, "citavi-index.exe");
                if (File.Exists(nextToDll)) return nextToDll;
            }

            var inAppData = Path.Combine(BridgeConfig.Directory, "citavi-index.exe");
            if (File.Exists(inAppData)) return inAppData;

            return null;
        }

        private static JToken SendRaw(BridgeConfig cfg, string path, object body, int timeoutMs)
        {
            var json = JsonConvert.SerializeObject(body ?? new object());
            var bytes = Encoding.UTF8.GetBytes(json);

            var req = (HttpWebRequest)WebRequest.Create($"http://127.0.0.1:{cfg.EffectiveIndexPort}{path}");
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.ContentLength = bytes.Length;
            req.Headers["Authorization"] = "Bearer " + cfg.Token;
            req.Timeout = timeoutMs;
            req.Proxy = null;

            using (var stream = req.GetRequestStream())
                stream.Write(bytes, 0, bytes.Length);

            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    var text = reader.ReadToEnd();
                    return string.IsNullOrWhiteSpace(text) ? new JObject() : JToken.Parse(text);
                }
            }
            catch (WebException ex) when (ex.Response is HttpWebResponse errResp)
            {
                using (var reader = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                {
                    var errText = reader.ReadToEnd();
                    try
                    {
                        var errObj = JObject.Parse(errText);
                        var msg = (string)errObj["error"]?["message"];
                        if (!string.IsNullOrWhiteSpace(msg)) throw new ToolException(msg);
                    }
                    catch (ToolException)
                    {
                        throw;
                    }
                    catch
                    {
                        // Ignore non-JSON error payloads.
                    }
                    throw new ToolException($"citavi-index HTTP {(int)errResp.StatusCode}: {errText}");
                }
            }
        }
    }
}
