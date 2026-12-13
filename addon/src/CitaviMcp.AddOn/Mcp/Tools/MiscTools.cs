namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Citation styles, cross-references, knowledge organizer, saved searches, lists, and diagnostics.</summary>
    internal static class MiscTools
    {
        private static readonly string[] RelationValues = { "Neutral", "SomewhatPositive", "Positive", "SomewhatNegative", "Negative" };
        private static readonly string[] ListKinds = { "persons", "periodicals", "publishers", "seriesTitles" };

        public static void Register(ToolRegistry r)
        {
            // --- Citation style ---
            r.Add("citavi_get_citation_style",
                "Returns the project's current citation style.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("citationStyle.get"));

            r.Add("citavi_list_citation_styles",
                "Lists the citation styles Citavi knows (bundled, downloaded, custom).",
                Schema.Object().Str("query", "Part of the name, e.g. 'DIN' or 'APA'"),
                ToolHints.Read,
                (ctx, a) => ctx.Call("citationStyle.list", new { query = P.Str(a, "query") }));

            r.Add("citavi_set_citation_style",
                "Switches the active project's citation style.",
                Schema.Object()
                    .Str("name", "Name (or unique part of it) from citavi_list_citation_styles")
                    .Str("style_id", "id from citavi_list_citation_styles"),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var name = P.Str(a, "name");
                    var id = P.Str(a, "style_id");
                    if (name == null && id == null) throw new ToolException("Please provide name or style_id.");
                    return ctx.Call("citationStyle.set", new { name, id });
                });

            // --- Cross-references ---
            r.Add("citavi_list_reference_links",
                "Cross-references of a reference (points to / is pointed to by).",
                Schema.Object().Str("reference_id", required: true),
                ToolHints.Read,
                (ctx, a) => ctx.Call("links.list", new { referenceId = P.Req(a, "reference_id") }));

            r.Add("citavi_link_references",
                "Creates a cross-reference, e.g. when one source cites another (trail to the primary source).",
                Schema.Object()
                    .Str("source_id", "Reference that points", required: true)
                    .Str("target_id", "Reference that is pointed to", required: true)
                    .Str("relation", enumValues: RelationValues)
                    .Str("notes")
                    .Str("pages", "Location in the pointing reference"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("links.create", new
                {
                    sourceId = P.Req(a, "source_id"),
                    targetId = P.Req(a, "target_id"),
                    relation = P.Str(a, "relation"),
                    notes = P.Str(a, "notes"),
                    pages = P.Str(a, "pages"),
                }));

            r.Add("citavi_delete_reference_links",
                "Deletes cross-references.",
                Schema.Object()
                    .StrArray("link_ids", required: true)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("links.delete", new
                {
                    linkIds = P.StrList(a, "link_ids"),
                    confirm = P.Bool(a, "confirm", false),
                }));

            // --- Knowledge organizer ---
            r.Add("citavi_list_organizer",
                "Knowledge items of a category in knowledge organizer order (with subheadings).",
                Schema.Object().Str("path", Schema.CategoryPathHelp, required: true),
                ToolHints.Read,
                (ctx, a) => ctx.Call("organizer.list", new { path = P.Req(a, "path") }));

            r.Add("citavi_reorder_knowledge_items",
                "Sets the order of knowledge items in a category (line of argument for writing).",
                Schema.Object()
                    .Str("path", Schema.CategoryPathHelp, required: true)
                    .StrArray("order", required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call("organizer.reorder", new
                {
                    path = P.Req(a, "path"),
                    order = P.StrList(a, "order"),
                }));

            r.Add("citavi_add_subheading",
                "Inserts a subheading into a category in the knowledge organizer.",
                Schema.Object()
                    .Str("path", Schema.CategoryPathHelp, required: true)
                    .Str("text", required: true)
                    .Str("after_knowledge_item_id"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("organizer.addSubheading", new
                {
                    path = P.Req(a, "path"),
                    text = P.Req(a, "text"),
                    afterKnowledgeItemId = P.Str(a, "after_knowledge_item_id"),
                }));

            // --- Saved searches ---
            r.Add("citavi_list_saved_searches",
                "Saved searches of the project.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("savedSearches.list"));

            r.Add("citavi_save_search",
                "Saves a search (Citavi search syntax) for the user interface.",
                Schema.Object()
                    .Str("name", required: true)
                    .Str("query", required: true)
                    .Bool("match_case", defaultValue: false)
                    .Bool("match_whole_word", defaultValue: false),
                ToolHints.Write,
                (ctx, a) => ctx.Call("savedSearches.create", new
                {
                    name = P.Req(a, "name"),
                    query = P.Req(a, "query"),
                    matchCase = P.Bool(a, "match_case", false),
                    matchWholeWord = P.Bool(a, "match_whole_word", false),
                }));

            r.Add("citavi_delete_saved_searches",
                "Deletes saved searches.",
                Schema.Object()
                    .StrArray("names", required: true)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("savedSearches.delete", new
                {
                    names = P.StrList(a, "names"),
                    confirm = P.Bool(a, "confirm", false),
                }));

            // --- Authority lists ---
            r.Add("citavi_list_entries",
                "Persons, periodicals, publishers or series with reference counts (for maintenance and finding duplicates).",
                Schema.Object()
                    .Str("kind", required: true, enumValues: ListKinds)
                    .Str("query")
                    .Bool("only_unused", defaultValue: false)
                    .Int("limit", defaultValue: 500),
                ToolHints.Read,
                (ctx, a) => ctx.Call("lists.get", new
                {
                    kind = P.Req(a, "kind"),
                    query = P.Str(a, "query"),
                    onlyUnused = P.Bool(a, "only_unused", false),
                    limit = P.Int(a, "limit", 500),
                }));

            r.Add("citavi_update_entry",
                "Corrects a list entry, e.g. {\"FirstName\": \"Johann\"} or {\"Issn\": \"0020-7543\"}.",
                Schema.Object()
                    .Str("kind", required: true, enumValues: ListKinds)
                    .Str("entry_id", required: true)
                    .StrMap("fields", required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call("lists.update", new
                {
                    kind = P.Req(a, "kind"),
                    id = P.Req(a, "entry_id"),
                    fields = P.Obj(a, "fields") ?? new Newtonsoft.Json.Linq.JObject(),
                }));

            r.Add("citavi_merge_entries",
                "Merges duplicate persons, periodicals, publishers or series (all references then point to the target).",
                Schema.Object()
                    .Str("kind", required: true, enumValues: ListKinds)
                    .Str("target_id", required: true)
                    .StrArray("source_ids", required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call("lists.merge", new
                {
                    kind = P.Req(a, "kind"),
                    targetId = P.Req(a, "target_id"),
                    sourceIds = P.StrList(a, "source_ids"),
                }));

            r.Add("citavi_delete_unused_entries",
                "Deletes list entries that no reference uses.",
                Schema.Object()
                    .Str("kind", required: true, enumValues: ListKinds)
                    .StrArray("entry_ids")
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("lists.deleteUnused", new
                {
                    kind = P.Req(a, "kind"),
                    ids = P.StrList(a, "entry_ids"),
                    confirm = P.Bool(a, "confirm", false),
                }));

            // --- Diagnostics ---
            r.Add("citavi_describe_type",
                "Diagnostics: shows properties and methods of a Citavi type (for development and troubleshooting).",
                Schema.Object().Str("type_name", "e.g. Reference, KnowledgeItem", required: true),
                ToolHints.Read,
                (ctx, a) => ctx.Call("debug.describeType", new { typeName = P.Req(a, "type_name") }));

            r.Add("citavi_find_members",
                "Diagnostics: searches all Citavi types for properties/methods containing this name part.",
                Schema.Object().Str("pattern", "Part of a name, e.g. Download", required: true),
                ToolHints.Read,
                (ctx, a) => ctx.Call("debug.findMembers", new { pattern = P.Req(a, "pattern") }));

            r.Add("citavi_inspect_object",
                "Diagnostics: shows the internal structure of a knowledge item (including links to PDF highlights) " +
                "or of an attachment (including highlights). Used to develop the PDF highlighting feature.",
                Schema.Object()
                    .Str("knowledge_item_id")
                    .Str("location_id", "locationId of an attachment from citavi_list_attachments")
                    .Int("depth", min: 1, max: 5, defaultValue: 3),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var kiId = P.Str(a, "knowledge_item_id");
                    var locId = P.Str(a, "location_id");
                    if (kiId == null && locId == null)
                        throw new ToolException("Please provide knowledge_item_id or location_id.");
                    return ctx.Call("debug.inspect", new
                    {
                        knowledgeItemId = kiId,
                        locationId = locId,
                        depth = P.Int(a, "depth", 3),
                    });
                });
        }
    }
}
