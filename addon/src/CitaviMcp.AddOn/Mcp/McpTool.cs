using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp
{
    /// <summary>Behaviour hints shown to the MCP client (MCP ToolAnnotations).</summary>
    public sealed class ToolHints
    {
        public bool ReadOnly { get; private set; }
        public bool Destructive { get; private set; }
        public bool OpenWorld { get; private set; }

        /// <summary>Reads the project only.</summary>
        public static readonly ToolHints Read = new ToolHints { ReadOnly = true };

        /// <summary>Adds or changes data, nothing is lost.</summary>
        public static readonly ToolHints Write = new ToolHints();

        /// <summary>Deletes or merges; requires confirm=true.</summary>
        public static readonly ToolHints Destroy = new ToolHints { Destructive = true };

        /// <summary>Writes and contacts external services (Crossref, ...).</summary>
        public static readonly ToolHints WriteOnline = new ToolHints { OpenWorld = true };

        internal JObject ToJson() => new JObject
        {
            ["readOnlyHint"] = ReadOnly,
            ["destructiveHint"] = Destructive,
            ["openWorldHint"] = OpenWorld,
        };
    }

    public delegate object ToolHandler(ToolContext ctx, JObject args);

    public sealed class McpTool
    {
        private static readonly Regex ValidName = new Regex("^[a-z0-9_]{1,64}$");

        public string Name { get; }
        public string Description { get; }
        public JObject InputSchema { get; }
        public ToolHints Hints { get; }
        public ToolHandler Handler { get; }

        public McpTool(string name, string description, Schema input, ToolHints hints, ToolHandler handler)
        {
            // Strictest common naming rule across clients (OpenAI: ^[a-zA-Z0-9_-]{1,64}$, Gemini similar).
            if (!ValidName.IsMatch(name)) throw new ArgumentException($"Invalid tool name '{name}'.");
            Name = name;
            Description = description;
            InputSchema = (input ?? Schema.Object()).Build();
            Hints = hints ?? ToolHints.Write;
            Handler = handler;
        }

        internal JObject ToJson() => new JObject
        {
            ["name"] = Name,
            ["description"] = Description,
            ["inputSchema"] = InputSchema,
            ["annotations"] = Hints.ToJson(),
        };
    }

    public sealed class ToolRegistry
    {
        private readonly Dictionary<string, McpTool> _tools = new Dictionary<string, McpTool>(StringComparer.Ordinal);

        public void Add(string name, string description, Schema input, ToolHints hints, ToolHandler handler)
        {
            if (_tools.ContainsKey(name)) throw new InvalidOperationException($"Tool '{name}' registered twice.");
            _tools[name] = new McpTool(name, description, input, hints, handler);
        }

        public IEnumerable<McpTool> All => _tools.Values.OrderBy(t => t.Name, StringComparer.Ordinal);

        public bool TryGet(string name, out McpTool tool) => _tools.TryGetValue(name ?? "", out tool);
    }

    /// <summary>Error shown to the model as a tool result with isError=true (not a protocol error).</summary>
    public sealed class ToolException : Exception
    {
        public ToolException(string message) : base(message) { }
    }

    /// <summary>State of one MCP client connection (selected project).</summary>
    public sealed class McpSession
    {
        public string Id { get; }
        public string ProtocolVersion { get; set; }
        public string ClientName { get; set; }

        /// <summary>Project all tools work with; null = the most recently active Citavi window.</summary>
        public string Project { get; set; }

        public DateTime LastSeen { get; set; } = DateTime.UtcNow;

        public McpSession(string id) { Id = id; }
    }

    /// <summary>Everything a tool needs: the session and in-process access to the bridge methods.</summary>
    public sealed class ToolContext
    {
        private readonly RpcDispatcher _dispatcher;
        private readonly BridgeConfig _config;

        public McpSession Session { get; }

        internal ToolContext(RpcDispatcher dispatcher, BridgeConfig config, McpSession session)
        {
            _dispatcher = dispatcher;
            _config = config;
            Session = session;
        }

        /// <summary>
        /// Calls a bridge method (see docs/BRIDGE-PROTOCOL.md). Parameters may be a JObject or an anonymous
        /// object; null values are dropped. <paramref name="project"/> overrides the selected project.
        /// </summary>
        public JToken Call(string method, object parameters = null, string project = null)
        {
            var p = parameters == null ? new JObject()
                : parameters as JObject ?? JObject.FromObject(parameters);
            foreach (var prop in p.Properties().Where(x => x.Value.Type == JTokenType.Null).ToList()) prop.Remove();

            var result = _dispatcher.Execute(method, p, _config.ReadOnly, project ?? Session.Project);
            return result == null ? JValue.CreateNull() : JToken.FromObject(result);
        }
    }
}
