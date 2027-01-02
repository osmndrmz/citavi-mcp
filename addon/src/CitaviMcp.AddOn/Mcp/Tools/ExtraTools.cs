namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Parent references, attachment care, backup, formatted references and PDF markup import.</summary>
    internal static class ExtraTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_set_parent_reference",
                "Puts a contribution into its parent work, e.g. a book chapter or encyclopedia article into its book. " +
                "The contribution must have a type that allows a parent (e.g. Contribution). Omit parent_id to detach.",
                Schema.Object()
                    .Str("reference_id", "The part (chapter, article)", required: true)
                    .Str("parent_id", "The work that contains it; omit to detach"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("references.setParent", new
                {
                    id = P.Req(a, "reference_id"),
                    parentId = P.Str(a, "parent_id") ?? "",
                }));

            r.Add("citavi_import_pdf_annotations",
                "Turns highlights and underlines made in other PDF programs (stored in the PDF file) into direct quotations " +
                "linked to the PDF. Starts as a dry run that only lists what it finds; show that list, then call again with " +
                "dry_run=false. Existing quotations are skipped, and so are passages that break the citation rules.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Str("location_id", "Attachment for references with several PDFs. Default: the first PDF.")
                    .Bool("dry_run", "Only list, create nothing", defaultValue: true)
                    .StrArray("categories", Schema.CategoryPathHelp)
                    .Bool("include_uncitable", "Also import passages that break the citation rules; only if the user asks", defaultValue: false),
                ToolHints.Write,
                (ctx, a) => ctx.Call("pdf.importAnnotations", new
                {
                    referenceId = P.Req(a, "reference_id"),
                    locationId = P.Str(a, "location_id"),
                    dryRun = P.Bool(a, "dry_run", true),
                    categories = P.OptStrList(a, "categories"),
                    includeUncitable = P.Bool(a, "include_uncitable", false),
                }));

            r.Add("citavi_create_backup",
                "Creates a Citavi backup of a local project, e.g. before large changes. Holds the project database, not the attached files.",
                Schema.Object().Str("folder", "Target folder. Default: 'citavi-mcp backups' in Documents (the last 10 are kept)."),
                ToolHints.Write,
                (ctx, a) => ctx.Call("project.backup", new { folder = P.Str(a, "folder") }));

            r.Add("citavi_remove_attachment",
                "Removes an attachment and its PDF highlights from a reference. Citavi may delete a file it had copied into the project.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Str("location_id", "locationId from citavi_list_attachments", required: true)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("attachments.remove", new
                {
                    referenceId = P.Req(a, "reference_id"),
                    locationId = P.Req(a, "location_id"),
                    confirm = P.Bool(a, "confirm", false),
                }));

            r.Add("citavi_rename_attachment",
                "Renames the file of an attachment. A linked file is renamed on disk too. The extension stays.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Str("location_id", "locationId from citavi_list_attachments", required: true)
                    .Str("file_name", "New file name without folders", required: true),
                ToolHints.Write,
                (ctx, a) => ctx.Call("attachments.rename", new
                {
                    referenceId = P.Req(a, "reference_id"),
                    locationId = P.Req(a, "location_id"),
                    fileName = P.Req(a, "file_name"),
                }));

            r.Add("citavi_render_references",
                "Shows references formatted with the project's current citation style, without inserting anything into Word.",
                Schema.Object().StrArray("reference_ids", "1 to 50 references", required: true),
                ToolHints.Read,
                (ctx, a) => ctx.Call("references.render", new { ids = P.StrList(a, "reference_ids") }));
        }
    }
}
