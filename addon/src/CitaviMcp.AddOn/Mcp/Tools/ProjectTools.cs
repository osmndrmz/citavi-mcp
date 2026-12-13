using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Connection and project selection.</summary>
    internal static class ProjectTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_status",
                "Checks the connection to Citavi and returns name, type and size of the active project.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("system.ping"));

            r.Add("citavi_list_open_projects",
                "Lists the open Citavi projects (open, the active one is marked) and all projects from Citavi's " +
                "project list (known) that can be opened with citavi_open_project.",
                null, ToolHints.Read,
                (ctx, a) => Projects(ctx));

            r.Add("citavi_open_project",
                "Opens a Citavi project (local or cloud) without a click in Citavi and selects it for all following " +
                "tools. Also works when only the start window is open in Citavi.",
                Schema.Object().Str("name", "Project name as listed under known in citavi_list_open_projects", required: true),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var name = P.Req(a, "name");
                    var result = ctx.Call("projects.open", new { name }) as JObject ?? new JObject();
                    ctx.Session.Project = name;
                    result["selectedProject"] = name;
                    return result;
                });

            r.Add("citavi_select_project",
                "Sets which Citavi project all following tools work with.",
                Schema.Object().Str("name",
                    "Project name; empty = always the most recently active Citavi window. " +
                    "Projects that are not open but are in the project list are opened automatically."),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var name = P.Str(a, "name");
                    if (name != null)
                    {
                        var projects = Projects(ctx);
                        var open = Names(projects["open"]);
                        var match = open.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                        if (match == null)
                        {
                            var known = Names(projects["known"]);
                            match = known.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                            if (match == null)
                                throw new ToolException($"Project '{name}' is neither open nor in Citavi's project list. " +
                                                        $"Known: {string.Join(", ", known.Concat(open))}");
                            ctx.Call("projects.open", new { name = match });
                        }
                        name = match;
                    }
                    ctx.Session.Project = name;
                    return new JObject { ["selectedProject"] = name ?? "(active window)" };
                });

            r.Add("citavi_create_project",
                "Creates a new Citavi project (default: cloud project) and opens it. Only after asking the user.",
                Schema.Object()
                    .Str("name", required: true)
                    .Str("project_type", enumValues: new[] { "cloud", "local" }, defaultValue: "cloud")
                    .Str("folder", "Only for local: parent folder. Default is Citavi's project folder (Documents\\Citavi 6\\Projects)."),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var name = P.Req(a, "name");
                    var type = P.Str(a, "project_type") ?? "cloud";
                    var folder = P.Str(a, "folder");
                    var result = ctx.Call("projects.create", new { name, type, folder }) as JObject ?? new JObject();
                    ctx.Session.Project = name;
                    result["selectedProject"] = name;
                    return result;
                });
        }

        /// <summary>Bridge returns {open: [...], known: [...]}.</summary>
        internal static JObject Projects(ToolContext ctx)
        {
            var result = ctx.Call("projects.list");
            if (result is JArray list) return new JObject { ["open"] = list, ["known"] = new JArray() };
            return result as JObject ?? new JObject { ["open"] = new JArray(), ["known"] = new JArray() };
        }

        private static string[] Names(JToken list) =>
            (list as JArray ?? new JArray()).Select(p => (string)p["name"]).Where(n => !string.IsNullOrEmpty(n)).ToArray();
    }
}
