using System;
using System.Collections.Concurrent;
using System.Linq;
using Newtonsoft.Json.Linq;
using CitaviMcp.AddOn.Mcp.Logic;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>PDF reading, citability checking, highlights, and attachments.</summary>
    internal static class PdfTools
    {
        private static readonly ConcurrentDictionary<string, JArray> PdfCache =
            new ConcurrentDictionary<string, JArray>(StringComparer.OrdinalIgnoreCase);

        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_get_pdf_text",
                "Text of a reference's PDF, page by page (PDF page, printed page number if stored in the PDF). " +
                "For reading a source completely once (workflow in docs/CITATION-RULES.md).",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Int("from_page", "PDF page", min: 1, defaultValue: 1)
                    .Int("to_page", "PDF page, 0 = to the end", min: 0, defaultValue: 0),
                ToolHints.Read,
                (ctx, a) => ctx.Call("pdf.text", new
                {
                    referenceId = P.Req(a, "reference_id"),
                    fromPage = P.Int(a, "from_page", 1),
                    toPage = P.Int(a, "to_page", 0),
                }));

            r.Add("citavi_check_citability",
                "Checks a passage against the citation rules: main text instead of abstract/front matter/bibliography, and " +
                "the source's own statement instead of a sentence backed by another source. Returns the sentence, citations found " +
                "(trail to the primary source) and the printed page number.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Str("passage", "Exact wording of the passage in the PDF", required: true)
                    .Int("pdf_page"),
                ToolHints.Read,
                (ctx, a) => CheckCitability(ctx, P.Req(a, "reference_id"), P.Req(a, "passage"), P.OptInt(a, "pdf_page")));

            r.Add("citavi_find_text_in_pdf",
                "Searches text in a reference's PDF and returns pages and hits (changes nothing).",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Str("text", required: true)
                    .Int("page")
                    .Int("limit", min: 1, max: 100, defaultValue: 20),
                ToolHints.Read,
                (ctx, a) => ctx.Call("pdf.findText", new
                {
                    referenceId = P.Req(a, "reference_id"),
                    text = P.Req(a, "text"),
                    page = P.OptInt(a, "page"),
                    limit = P.Int(a, "limit", 20),
                }));

            r.Add("citavi_highlight_in_pdf",
                "Highlights the passage of an existing knowledge item in the PDF and links both (like in Citavi).",
                Schema.Object()
                    .Str("knowledge_item_id", required: true)
                    .Str("text", "Text to highlight; empty = text of the knowledge item")
                    .Int("page", "PDF page number to narrow the search")
                    .Int("occurrence", "Which match, if the text occurs several times", min: 1, defaultValue: 1)
                    .Str("color", "Color as #RRGGBB, default yellow"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("pdf.highlight", new
                {
                    knowledgeItemId = P.Req(a, "knowledge_item_id"),
                    text = P.Str(a, "text"),
                    page = P.OptInt(a, "page"),
                    occurrence = P.Int(a, "occurrence", 1),
                    color = P.Str(a, "color"),
                }));

            r.Add("citavi_attach_file",
                "Attaches a local file (e.g. a PDF) to a reference.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Str("path", @"Absolute Windows path, e.g. C:\Users\...\paper.pdf", required: true)
                    .Str("mode", "copy = Citavi copies the file into the project (cloud: uploads it), move = move it, link = only link it",
                        enumValues: new[] { "copy", "move", "link" }, defaultValue: "copy")
                    .Str("notes"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("attachments.add", new
                {
                    referenceId = P.Req(a, "reference_id"),
                    path = P.Req(a, "path"),
                    mode = P.Str(a, "mode") ?? "copy",
                    notes = P.Str(a, "notes"),
                }));

            r.Add("citavi_list_attachments",
                "Lists attachments (PDFs, files, links) with their storage: local, cloud, linked or url.\n\n" +
                "`availableLocally=false` with storage=cloud means the file exists only in the Citavi Cloud, " +
                "e.g. because it was uploaded from another computer or by another person.",
                Schema.Object()
                    .StrArray("reference_ids")
                    .Str("category", Schema.CategoryPathHelp)
                    .Str("query", "Filter on title/short title")
                    .Bool("only_missing", "Only files that are still missing on this computer", defaultValue: false)
                    .Bool("only_pdf", defaultValue: false)
                    .Int("limit", min: 1, max: 2000, defaultValue: 500),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var cat = P.Str(a, "category");
                    return ctx.Call("attachments.list", new
                    {
                        referenceIds = P.OptStrList(a, "reference_ids"),
                        categoryPath = cat != null ? new[] { cat } : null,
                        query = P.Str(a, "query"),
                        onlyMissing = P.Bool(a, "only_missing", false),
                        onlyPdf = P.Bool(a, "only_pdf", false),
                        limit = P.Int(a, "limit", 500),
                    });
                });

            r.Add("citavi_download_attachments",
                "Downloads attachments and stores them in a local folder, including from Citavi Cloud projects.\n\n" +
                "Citavi downloads cloud files itself with your Citavi login (including files uploaded by other people " +
                "or from other computers); the file is then copied to the target folder.\n" +
                "Without a selection (no IDs, category or query) all PDFs of the project are downloaded.\n" +
                "Result per file: downloaded, copied, already_there or not_available (with a note).",
                Schema.Object()
                    .StrArray("reference_ids")
                    .StrArray("location_ids", "Individual attachments (locationId from citavi_list_attachments)")
                    .Str("category", Schema.CategoryPathHelp)
                    .Str("query")
                    .Str("target_folder", @"Target folder, e.g. C:\Users\...\Thesis\PDFs. Empty = default folder from config.json (Documents\citavi-mcp\Downloads)")
                    .Str("naming", "citation = 'Author Year - Title.pdf', original = file name as in Citavi",
                        enumValues: new[] { "citation", "original" }, defaultValue: "citation")
                    .Bool("only_pdf", defaultValue: true)
                    .Bool("overwrite", defaultValue: false)
                    .Int("timeout_seconds", min: 10, max: 3600, defaultValue: 300)
                    .Int("limit", min: 1, max: 1000, defaultValue: 200),
                ToolHints.WriteOnline,
                (ctx, a) =>
                {
                    var cat = P.Str(a, "category");
                    return ctx.Call("attachments.download", new
                    {
                        referenceIds = P.OptStrList(a, "reference_ids"),
                        locationIds = P.OptStrList(a, "location_ids"),
                        categoryPath = cat != null ? new[] { cat } : null,
                        query = P.Str(a, "query"),
                        targetFolder = P.Str(a, "target_folder"),
                        naming = P.Str(a, "naming") ?? "citation",
                        onlyPdf = P.Bool(a, "only_pdf", true),
                        overwrite = P.Bool(a, "overwrite", false),
                        timeoutSeconds = P.Int(a, "timeout_seconds", 300),
                        limit = P.Int(a, "limit", 200),
                    });
                });
        }

        internal static JArray GetPdfPages(ToolContext ctx, string referenceId, int? upToPage)
        {
            var key = (ctx.Session.Project ?? "") + "\0" + referenceId;
            if (!PdfCache.TryGetValue(key, out var pages) ||
                (upToPage.HasValue && MaxPage(pages) < upToPage.Value))
            {
                var result = ctx.Call("pdf.text", new { referenceId }) as JObject;
                pages = result?["pages"] as JArray ?? new JArray();
                PdfCache[key] = pages;
            }
            return pages;
        }

        internal static JObject CheckCitability(ToolContext ctx, string referenceId, string passage, int? pdfPage) =>
            Citability.Check(GetPdfPages(ctx, referenceId, pdfPage), passage, pdfPage);

        private static int MaxPage(JArray pages) =>
            pages.Count == 0 ? 0 : pages.Max(p => (int)(p["page"] ?? 0));
    }
}
