namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Duplicate detection and merging.</summary>
    internal static class DuplicateTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_find_duplicates",
                "Duplicate check across the whole project: same DOI, ISBN, title+year, and Citavi's own duplicate comparison.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("references.duplicates"));

            r.Add("citavi_merge_duplicates",
                "Merges duplicates: knowledge items with PDF highlights, attachments, tasks, categories, keywords, " +
                "groups and fields move to the kept reference; the duplicate is deleted only when everything has arrived.",
                Schema.Object()
                    .Str("keep_id", "Reference to keep (usually the one with more knowledge items/categories)", required: true)
                    .StrArray("duplicate_ids", required: true)
                    .Bool("override_data", "True: fields of the duplicate overwrite the kept reference", defaultValue: false)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("references.merge", new
                {
                    keepId = P.Req(a, "keep_id"),
                    duplicateIds = P.StrList(a, "duplicate_ids"),
                    overrideData = P.Bool(a, "override_data", false),
                    confirm = P.Bool(a, "confirm", false),
                }));
        }
    }
}
