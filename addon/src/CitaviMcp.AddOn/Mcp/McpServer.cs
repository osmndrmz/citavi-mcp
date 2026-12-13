using System;
using System.Collections.Concurrent;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp
{
    /// <summary>
    /// MCP server (JSON-RPC 2.0) without an SDK. Transport-agnostic: BridgeServer feeds it messages from
    /// POST /mcp (Streamable HTTP, JSON responses only), the stdio shim forwards to the same endpoint.
    ///
    /// Supported: initialize, ping, tools/list, tools/call, notifications/*. Everything else returns
    /// "method not found", which clients treat as "capability absent".
    /// </summary>
    public sealed class McpServer
    {
        /// <summary>Newest first. The client's version is used if we support it, otherwise the newest.</summary>
        public static readonly string[] SupportedProtocolVersions = { "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" };

        public const string ServerName = "Citavi";

        private readonly RpcDispatcher _dispatcher;
        private readonly BridgeConfig _config;
        private readonly ToolRegistry _tools;
        private readonly ConcurrentDictionary<string, McpSession> _sessions = new ConcurrentDictionary<string, McpSession>();

        public McpServer(RpcDispatcher dispatcher, BridgeConfig config)
        {
            _dispatcher = dispatcher;
            _config = config;
            _tools = new ToolRegistry();
            Tools.ToolCatalog.RegisterAll(_tools);
        }

        public ToolRegistry Registry => _tools;

        /// <summary>
        /// Handles one HTTP body (a single message or a batch). Returns null when nothing must be sent back
        /// (only notifications/responses) – the transport answers 202 Accepted then.
        /// </summary>
        /// <param name="sessionId">Mcp-Session-Id header of the request; may be null.</param>
        /// <param name="assignedSessionId">Set when initialize created a new session (send as Mcp-Session-Id).</param>
        public JToken Handle(string body, string sessionId, out string assignedSessionId)
        {
            assignedSessionId = null;
            JToken message;
            try { message = JToken.Parse(body); }
            catch (JsonException ex) { return Error(null, -32700, "Parse error: " + ex.Message); }

            if (message is JArray batch)
            {
                if (batch.Count == 0) return Error(null, -32600, "Empty batch.");
                var responses = new JArray();
                foreach (var item in batch)
                {
                    var r = HandleOne(item, sessionId, ref assignedSessionId);
                    if (r != null) responses.Add(r);
                }
                return responses.Count == 0 ? null : responses;
            }
            return HandleOne(message, sessionId, ref assignedSessionId);
        }

        private JToken HandleOne(JToken token, string sessionId, ref string assignedSessionId)
        {
            if (!(token is JObject msg) || (string)msg["jsonrpc"] != "2.0")
                return Error(null, -32600, "Invalid JSON-RPC 2.0 message.");

            var id = msg["id"];
            var method = (string)msg["method"];
            var isRequest = id != null && id.Type != JTokenType.Null && method != null;

            if (method == null) return null;              // a response from the client (we never send requests)
            if (!isRequest) return null;                  // notification: initialized, cancelled, ...

            var p = msg["params"] as JObject ?? new JObject();
            try
            {
                switch (method)
                {
                    case "initialize":
                        {
                            var session = NewSession();
                            assignedSessionId = session.Id;
                            return Result(id, Initialize(session, p));
                        }
                    case "ping":
                        return Result(id, new JObject());
                    case "tools/list":
                        Session(sessionId ?? assignedSessionId);
                        return Result(id, new JObject { ["tools"] = new JArray(_tools.All.Select(t => t.ToJson())) });
                    case "tools/call":
                        return Result(id, CallTool(Session(sessionId ?? assignedSessionId), p));
                    default:
                        return Error(id, -32601, $"Method not found: {method}");
                }
            }
            catch (McpProtocolException ex)
            {
                return Error(id, ex.Code, ex.Message);
            }
            catch (Exception ex)
            {
                BridgeLog.Write($"MCP {method} failed: {ex}");
                return Error(id, -32603, "Internal error: " + ex.GetBaseException().Message);
            }
        }

        private JObject Initialize(McpSession session, JObject p)
        {
            var requested = (string)p["protocolVersion"];
            session.ProtocolVersion = SupportedProtocolVersions.Contains(requested) ? requested : SupportedProtocolVersions[0];
            session.ClientName = (string)p["clientInfo"]?["name"];
            BridgeLog.Write($"MCP session {session.Id} initialized by '{session.ClientName}' (protocol {session.ProtocolVersion})");

            return new JObject
            {
                ["protocolVersion"] = session.ProtocolVersion,
                ["capabilities"] = new JObject { ["tools"] = new JObject { ["listChanged"] = false } },
                ["serverInfo"] = new JObject
                {
                    ["name"] = ServerName,
                    ["title"] = "Citavi",
                    ["version"] = typeof(McpServer).Assembly.GetName().Version.ToString(3),
                    ["websiteUrl"] = "https://github.com/osmndrmz/citavi-mcp",
                    ["icons"] = (JArray)MenuIcons.McpServerIcons().DeepClone(),
                },
                ["instructions"] = Instructions.Text,
            };
        }

        private JObject CallTool(McpSession session, JObject p)
        {
            var name = (string)p["name"];
            if (!_tools.TryGet(name, out var tool))
                throw new McpProtocolException(-32602, $"Unknown tool: {name}");
            var args = p["arguments"] as JObject ?? new JObject();

            try
            {
                var value = tool.Handler(new ToolContext(_dispatcher, _config, session), args);
                var json = value == null ? JValue.CreateNull() : value as JToken ?? JToken.FromObject(value);
                var result = new JObject
                {
                    ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = json.ToString(Formatting.None) }),
                    ["isError"] = false,
                };
                // structuredContent must be an object; added for clients that use it (protocol >= 2025-06-18).
                if (json is JObject obj && string.CompareOrdinal(session.ProtocolVersion ?? "", "2025-06-18") >= 0)
                    result["structuredContent"] = obj;
                return result;
            }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                string text;
                switch (inner)
                {
                    case BridgeException be: text = $"[{be.Code}] {be.Message}"; break;
                    case ToolException te: text = te.Message; break;
                    case JsonException je: text = "[bad_request] " + je.Message; break;
                    case InvalidCastException ice: text = "[bad_request] Wrong argument type: " + ice.Message; break;
                    case FormatException fe: text = "[bad_request] Wrong argument format: " + fe.Message; break;
                    default:
                        BridgeLog.Write($"Tool {name} failed: {inner}");
                        text = $"[internal_error] {inner.GetType().Name}: {inner.Message}";
                        break;
                }
                return new JObject
                {
                    ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }),
                    ["isError"] = true,
                };
            }
        }

        private McpSession NewSession()
        {
            PruneSessions();
            var session = new McpSession(Guid.NewGuid().ToString("N"));
            _sessions[session.Id] = session;
            return session;
        }

        /// <summary>
        /// Unknown or missing session ids get a fresh session instead of HTTP 404: after a Citavi restart the
        /// client keeps its old id, and failing every call until it reconnects would be worse than losing
        /// the selected project.
        /// </summary>
        private McpSession Session(string id)
        {
            var key = string.IsNullOrEmpty(id) ? "default" : id;
            var session = _sessions.GetOrAdd(key, k => new McpSession(k) { ProtocolVersion = SupportedProtocolVersions[0] });
            session.LastSeen = DateTime.UtcNow;
            return session;
        }

        public void EndSession(string id)
        {
            if (!string.IsNullOrEmpty(id)) _sessions.TryRemove(id, out _);
        }

        private void PruneSessions()
        {
            var cutoff = DateTime.UtcNow.AddHours(-24);
            foreach (var s in _sessions.Values.Where(s => s.LastSeen < cutoff).ToList()) _sessions.TryRemove(s.Id, out _);
        }

        private static JObject Result(JToken id, JObject result) =>
            new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

        private static JObject Error(JToken id, int code, string message) =>
            new JObject { ["jsonrpc"] = "2.0", ["id"] = id ?? JValue.CreateNull(), ["error"] = new JObject { ["code"] = code, ["message"] = message } };
    }

    internal sealed class McpProtocolException : Exception
    {
        public int Code { get; }
        public McpProtocolException(int code, string message) : base(message) { Code = code; }
    }
}
