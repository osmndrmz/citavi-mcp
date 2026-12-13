namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Keywords and groups.</summary>
    internal static class KeywordGroupTools
    {
        private static readonly string[] Kinds = { "keyword", "group" };

        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_list_keywords",
                "Lists all keywords of the project.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("keywords.list"));

            r.Add("citavi_assign_keywords",
                "Assigns keywords to references and/or knowledge items (or removes them).",
                Schema.Object()
                    .StrArray("keywords", required: true)
                    .StrArray("reference_ids")
                    .StrArray("knowledge_item_ids")
                    .Bool("remove", defaultValue: false),
                ToolHints.Write,
                (ctx, a) => ctx.Call("keywords.assign", new
                {
                    keywords = P.StrList(a, "keywords"),
                    referenceIds = P.OptStrList(a, "reference_ids"),
                    knowledgeItemIds = P.OptStrList(a, "knowledge_item_ids"),
                    remove = P.Bool(a, "remove", false),
                }));

            r.Add("citavi_keyword_usage",
                "All keywords with the number of assigned references and knowledge items.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("keywords.usage"));

            r.Add("citavi_list_groups",
                "All groups with the number of assigned references and knowledge items.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("groups.list"));

            r.Add("citavi_assign_groups",
                "Assigns references/knowledge items to groups (missing groups are created) or removes them (remove=true).",
                Schema.Object()
                    .StrArray("groups", required: true)
                    .StrArray("reference_ids")
                    .StrArray("knowledge_item_ids")
                    .Bool("remove", defaultValue: false),
                ToolHints.Write,
                (ctx, a) => ctx.Call("groups.assign", new
                {
                    groups = P.StrList(a, "groups"),
                    referenceIds = P.StrList(a, "reference_ids"),
                    knowledgeItemIds = P.StrList(a, "knowledge_item_ids"),
                    remove = P.Bool(a, "remove", false),
                }));

            r.Add("citavi_rename_keyword_or_group",
                "Renames a keyword or a group.",
                Schema.Object()
                    .Str("kind", required: true, enumValues: Kinds)
                    .Str("name", required: true)
                    .Str("new_name", required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call(KindPrefix(a) + ".rename", new
                {
                    name = P.Req(a, "name"),
                    newName = P.Req(a, "new_name"),
                }));

            r.Add("citavi_merge_keywords_or_groups",
                "Merges keywords or groups (assignments move to the target, sources disappear).",
                Schema.Object()
                    .Str("kind", required: true, enumValues: Kinds)
                    .StrArray("sources", required: true)
                    .Str("target", required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call(KindPrefix(a) + ".merge", new
                {
                    sources = P.StrList(a, "sources"),
                    target = P.Req(a, "target"),
                }));

            r.Add("citavi_delete_keywords_or_groups",
                "Deletes keywords or groups; the assignments are dropped, references and knowledge items are kept.",
                Schema.Object()
                    .Str("kind", required: true, enumValues: Kinds)
                    .StrArray("names", required: true)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call(KindPrefix(a) + ".delete", new
                {
                    names = P.StrList(a, "names"),
                    confirm = P.Bool(a, "confirm", false),
                }));
        }

        private static string KindPrefix(Newtonsoft.Json.Linq.JObject a)
        {
            var kind = P.Req(a, "kind");
            if (kind != "keyword" && kind != "group")
                throw new ToolException($"Invalid kind '{kind}'; expected 'keyword' or 'group'.");
            return kind + "s";
        }
    }
}
