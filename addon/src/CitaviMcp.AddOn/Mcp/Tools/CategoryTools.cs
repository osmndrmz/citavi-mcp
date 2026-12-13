namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Category tree inspection, assignment, and restructuring.</summary>
    internal static class CategoryTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_list_categories",
                "Returns the project's category system as a tree.",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("categories.list"));

            r.Add("citavi_create_category",
                "Creates a category (missing parent categories are created too).",
                Schema.Object().Str("path", Schema.CategoryPathHelp, required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.create", new { path = P.Req(a, "path") }));

            r.Add("citavi_assign_categories",
                "Assigns categories to references and/or knowledge items (or removes the assignment).",
                Schema.Object()
                    .StrArray("categories", Schema.CategoryPathHelp, required: true)
                    .StrArray("reference_ids")
                    .StrArray("knowledge_item_ids")
                    .Bool("remove", "True = remove the assignment instead of adding it", defaultValue: false),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.assign", new
                {
                    categories = P.StrList(a, "categories"),
                    referenceIds = P.OptStrList(a, "reference_ids"),
                    knowledgeItemIds = P.OptStrList(a, "knowledge_item_ids"),
                    remove = P.Bool(a, "remove", false),
                }));

            r.Add("citavi_rename_category",
                "Renames a category. Assignments are kept.",
                Schema.Object()
                    .Str("path", Schema.CategoryPathHelp, required: true)
                    .Str("new_name", required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.rename", new
                {
                    path = P.Req(a, "path"),
                    newName = P.Req(a, "new_name"),
                }));

            r.Add("citavi_move_category",
                "Moves a category with its subcategories, references and knowledge items to another place in the tree " +
                "(promote/demote, other parent category, order).",
                Schema.Object()
                    .Str("path", Schema.CategoryPathHelp, required: true)
                    .Str("new_parent", "New parent category as a path; \"\" = top level; omit = same parent")
                    .Str("after", "Name of the sibling category to move behind")
                    .Str("position", enumValues: new[] { "first", "last" }),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.move", new
                {
                    path = P.Req(a, "path"),
                    newParent = P.StrRaw(a, "new_parent"),
                    after = P.Str(a, "after"),
                    position = P.Str(a, "position"),
                }));

            r.Add("citavi_reorder_categories",
                "Sets the order of the subcategories (changes the outline numbers).",
                Schema.Object()
                    .StrArray("order", "Names of the subcategories in the desired order", required: true)
                    .Str("parent", "Parent category as a path; empty = top level"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.reorder", new
                {
                    parent = P.Str(a, "parent"),
                    order = P.StrList(a, "order"),
                }));

            r.Add("citavi_sort_categories",
                "Sorts subcategories alphabetically.",
                Schema.Object()
                    .Str("parent")
                    .Bool("recursive", defaultValue: false),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.sort", new
                {
                    parent = P.Str(a, "parent"),
                    recursive = P.Bool(a, "recursive", false),
                }));

            r.Add("citavi_merge_categories",
                "Merges one category into another: references, knowledge items and subcategories move along, " +
                "the source category disappears.",
                Schema.Object()
                    .Str("source", Schema.CategoryPathHelp, required: true)
                    .Str("target", Schema.CategoryPathHelp, required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.merge", new
                {
                    source = P.Req(a, "source"),
                    target = P.Req(a, "target"),
                }));

            r.Add("citavi_delete_category",
                "Deletes a category. References and knowledge items are kept and only lose this category (or move to merge_into).",
                Schema.Object()
                    .Str("path", Schema.CategoryPathHelp, required: true)
                    .Str("merge_into", "Move the contents into this category first")
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("categories.delete", new
                {
                    path = P.Req(a, "path"),
                    mergeInto = P.Str(a, "merge_into"),
                    confirm = P.Bool(a, "confirm", false),
                }));

            r.Add("citavi_list_category_contents",
                "References and knowledge items of a category, e.g. before restructuring the category tree.",
                Schema.Object()
                    .Str("path", Schema.CategoryPathHelp, required: true)
                    .Bool("include_subcategories", defaultValue: false)
                    .Int("limit", defaultValue: 200),
                ToolHints.Read,
                (ctx, a) => ctx.Call("categories.contents", new
                {
                    path = P.Req(a, "path"),
                    includeSubcategories = P.Bool(a, "include_subcategories", false),
                    limit = P.Int(a, "limit", 200),
                }));

            r.Add("citavi_set_categories",
                "Replaces the categories of references/knowledge items (re-filing). Missing categories are created.",
                Schema.Object()
                    .StrArray("categories", Schema.CategoryPathHelp, required: true)
                    .StrArray("reference_ids")
                    .StrArray("knowledge_item_ids"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("categories.set", new
                {
                    categories = P.StrList(a, "categories"),
                    referenceIds = P.StrList(a, "reference_ids"),
                    knowledgeItemIds = P.StrList(a, "knowledge_item_ids"),
                }));

            r.Add("citavi_list_uncategorized",
                "References and knowledge items without a category.",
                Schema.Object().Int("limit", defaultValue: 200),
                ToolHints.Read,
                (ctx, a) => ctx.Call("categories.unassigned", new { limit = P.Int(a, "limit", 200) }));
        }
    }
}
