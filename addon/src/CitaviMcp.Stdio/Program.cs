using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CitaviMcp.Stdio
{
    /// <summary>
    /// Minimal stdio-to-Streamable-HTTP MCP proxy for CitaviMcp.AddOn.
    /// Reads newline-delimited JSON-RPC 2.0 messages from stdin, forwards them to
    /// POST http://127.0.0.1:&lt;port&gt;/mcp using the token in config.json, and writes
    /// non-empty JSON-RPC responses back to stdout without a UTF-8 BOM.
    /// </summary>
    internal static class Program
    {
        private const int DefaultPort = 8765;
        private const int RequestTimeoutMs = 310000;
        private const int StartupWaitSeconds = 30;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private static string _sessionId;

        private sealed class BridgeSettings
        {
            public int Port { get; set; }
            public string Token { get; set; }
        }

        private static int Main()
        {
            var utf8NoBom = new UTF8Encoding(false);
            Console.InputEncoding = utf8NoBom;
            Console.OutputEncoding = utf8NoBom;

            try
            {
                string line;
                while ((line = Console.In.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    HandleLine(line);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("citavi-mcp stdio error: " + ex.Message);
                return 1;
            }
            finally
            {
                EndSession();
            }

            return 0;
        }

        private static void HandleLine(string line)
        {
            try
            {
                var response = SendWithAutostart(line);
                if (!string.IsNullOrWhiteSpace(response))
                {
                    var singleLine = response.Replace("\r", "").Replace("\n", "");
                    Console.Out.WriteLine(singleLine);
                    Console.Out.Flush();
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("citavi-mcp: " + ex.Message);
                var errorReply = TryBuildJsonRpcError(line, -32000, ex.Message);
                if (errorReply != null)
                {
                    Console.Out.WriteLine(errorReply);
                    Console.Out.Flush();
                }
            }
        }

        private static string SendWithAutostart(string body)
        {
            var settings = LoadSettings();
            if (settings != null)
            {
                try
                {
                    return PostMcp(settings, body);
                }
                catch (WebException ex) when (ex.Response == null)
                {
                    // Connection refused / unreachable: try auto-starting Citavi below.
                }
            }

            if (!TryStartCitavi())
            {
                if (settings == null)
                    throw new InvalidOperationException($"No config found at '{ConfigPath()}'. Start Citavi once with CitaviMcp.AddOn installed.");
                throw new InvalidOperationException($"Citavi is not reachable on http://127.0.0.1:{settings.Port}/mcp.");
            }

            var deadline = DateTime.UtcNow.AddSeconds(StartupWaitSeconds);
            Exception lastError = null;
            while (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(1000);
                settings = LoadSettings();
                if (settings == null) continue;
                try
                {
                    return PostMcp(settings, body);
                }
                catch (WebException ex) when (ex.Response == null)
                {
                    lastError = ex;
                }
            }

            throw new InvalidOperationException(
                "Citavi was started, but the MCP endpoint did not respond within " + StartupWaitSeconds + "s" +
                (lastError != null ? ": " + lastError.Message : "."));
        }

        private static string PostMcp(BridgeSettings settings, string body)
        {
            var req = (HttpWebRequest)WebRequest.Create($"http://127.0.0.1:{settings.Port}/mcp");
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Headers["Authorization"] = "Bearer " + settings.Token;
            if (!string.IsNullOrEmpty(_sessionId)) req.Headers["Mcp-Session-Id"] = _sessionId;
            req.Timeout = RequestTimeoutMs;
            req.ReadWriteTimeout = RequestTimeoutMs;
            req.Proxy = null;

            var bytes = Encoding.UTF8.GetBytes(body);
            req.ContentLength = bytes.Length;
            using (var stream = req.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);

            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    var sid = resp.Headers["Mcp-Session-Id"];
                    if (!string.IsNullOrEmpty(sid)) _sessionId = sid;
                    if (resp.StatusCode == HttpStatusCode.Accepted) return null;
                    using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        var text = reader.ReadToEnd();
                        return string.IsNullOrWhiteSpace(text) ? null : text;
                    }
                }
            }
            catch (WebException ex) when (ex.Response is HttpWebResponse errResp)
            {
                using (errResp)
                using (var reader = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                {
                    var errText = reader.ReadToEnd();
                    if (errResp.StatusCode == HttpStatusCode.Unauthorized)
                        throw new InvalidOperationException("Unauthorized (token mismatch in config.json).");
                    throw new InvalidOperationException(
                        $"HTTP {(int)errResp.StatusCode} {errResp.StatusDescription}" +
                        (string.IsNullOrWhiteSpace(errText) ? "" : ": " + errText));
                }
            }
        }

        private static void EndSession()
        {
            if (string.IsNullOrEmpty(_sessionId)) return;
            try
            {
                var settings = LoadSettings();
                if (settings == null) return;
                var req = (HttpWebRequest)WebRequest.Create($"http://127.0.0.1:{settings.Port}/mcp");
                req.Method = "DELETE";
                req.Headers["Authorization"] = "Bearer " + settings.Token;
                req.Headers["Mcp-Session-Id"] = _sessionId;
                req.Timeout = 1000;
                req.Proxy = null;
                using (req.GetResponse()) { }
            }
            catch
            {
                // Best-effort cleanup on exit.
            }
        }

        private static string ConfigPath()
        {
            var overridePath = Environment.GetEnvironmentVariable("CITAVI_MCP_CONFIG");
            if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath;

            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var roaming = Path.Combine(appData, "citavi-mcp", "config.json");
            if (File.Exists(roaming)) return roaming;

            // Store/MSIX hosts (e.g. Claude Desktop) may virtualize %APPDATA%; fall back to the real profile path.
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var profileRoaming = Path.Combine(home, "AppData", "Roaming", "citavi-mcp", "config.json");
            if (File.Exists(profileRoaming)) return profileRoaming;

            return roaming;
        }

        private static BridgeSettings LoadSettings()
        {
            var path = ConfigPath();
            if (!File.Exists(path)) return null;
            try
            {
                var raw = File.ReadAllText(path, Encoding.UTF8);
                var map = Json.Deserialize<Dictionary<string, object>>(raw);
                if (map == null) return null;

                var port = DefaultPort;
                if (map.TryGetValue("port", out var pVal) && pVal != null && int.TryParse(pVal.ToString(), out var parsed) && parsed > 0)
                    port = parsed;

                var token = map.TryGetValue("token", out var tVal) ? tVal as string : null;
                if (string.IsNullOrWhiteSpace(token)) return null;

                return new BridgeSettings { Port = port, Token = token };
            }
            catch
            {
                return null;
            }
        }

        private static bool TryStartCitavi()
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CITAVI_AUTOSTART"), "0", StringComparison.Ordinal))
                return false;

            if (Process.GetProcessesByName("Citavi").Length > 0)
                return true;

            var exe = FindCitaviExe();
            if (exe == null) return false;

            try
            {
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("citavi-mcp: could not start Citavi: " + ex.Message);
                return false;
            }
        }

        private static string FindCitaviExe()
        {
            var selfDir = Path.GetDirectoryName(typeof(Program).Assembly.Location) ?? "";
            var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var pf64 = Environment.GetEnvironmentVariable("ProgramW6432")
                       ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            var candidates = new[]
            {
                Path.GetFullPath(Path.Combine(selfDir, "..", "bin", "Citavi.exe")),
                Path.Combine(pf86, "Citavi 6", "bin", "Citavi.exe"),
                Path.Combine(pf64, "Citavi 6", "bin", "Citavi.exe"),
                Path.Combine(pf64, "Citavi 7", "bin", "Citavi.exe"),
                Path.Combine(pf86, "Citavi 7", "bin", "Citavi.exe"),
            };

            foreach (var c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            }
            return null;
        }

        private static string TryBuildJsonRpcError(string requestLine, int code, string message)
        {
            try
            {
                var obj = Json.Deserialize<Dictionary<string, object>>(requestLine);
                if (obj == null || !obj.TryGetValue("id", out var id) || id == null) return null;
                var err = new Dictionary<string, object>
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = id,
                    ["error"] = new Dictionary<string, object>
                    {
                        ["code"] = code,
                        ["message"] = message ?? "Unknown error",
                    },
                };
                return Json.Serialize(err);
            }
            catch
            {
                return null;
            }
        }
    }
}
