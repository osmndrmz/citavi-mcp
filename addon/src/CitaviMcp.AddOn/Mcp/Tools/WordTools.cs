using Newtonsoft.Json.Linq;
using CitaviMcp.AddOn.Mcp.Logic;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>
    /// Microsoft Word integration: live tools through the official Citavi Word Add-In and Word COM
    /// (WordHandlers), plus offline .docx inspection and citation audit (DocxCitaviReader).
    /// </summary>
    internal static class WordTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_word_status",
                "Citavi Word Add-In and active Microsoft Word status: whether the Add-In is running, whether the " +
                "open Citavi project is assigned to the active Word document, how many references and knowledge " +
                "items are cited in it, and live Word info (open, version, document name/path).",
                Schema.Object(),
                ToolHints.Read,
                (ctx, a) => ctx.Call("word.status"));

            r.Add("citavi_word_cited_items",
                "References and knowledge items cited in the active Word document (PublicationReferences / " +
                "PublicationKnowledgeItems of the Citavi Word Add-In). With include_uncited also lists project " +
                "references and knowledge items that are not cited yet, optionally restricted to a category.",
                Schema.Object()
                    .Bool("include_uncited", "Also list project references/knowledge items not cited in the document", defaultValue: false)
                    .Str("category_path", Schema.CategoryPathHelp)
                    .Int("limit", "Maximum number of uncited entries per list", defaultValue: 200),
                ToolHints.Read,
                (ctx, a) => ctx.Call("word.citedItems", new
                {
                    includeUncited = P.Bool(a, "include_uncited", false),
                    categoryPath = P.Str(a, "category_path"),
                    limit = P.Int(a, "limit", 200),
                }));

            r.Add("citavi_word_insert",
                "Inserts references, knowledge items, or categories into the active Word document at the cursor as " +
                "real Citavi citations via the official Citavi Word Add-In (WordAddInBridge.InsertCitaviEntites). " +
                "Nothing is inserted when Word or the Add-In is not running.",
                Schema.Object()
                    .StrArray("reference_ids", "Reference IDs to cite")
                    .StrArray("knowledge_item_ids", "Knowledge item IDs to cite")
                    .StrArray("category_ids", "Category IDs (GUIDs) to cite")
                    .Bool("as_footnote", "Insert as footnote citations instead of in-text", defaultValue: false)
                    .Bool("include_subheading", "Include the knowledge organizer subheading", defaultValue: false)
                    .Str("override_placeholders", "Placeholder IDs to override instead of inserting anew"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("word.insert", new
                {
                    referenceIds = P.StrList(a, "reference_ids"),
                    knowledgeItemIds = P.StrList(a, "knowledge_item_ids"),
                    categoryIds = P.StrList(a, "category_ids"),
                    asFootnote = P.Bool(a, "as_footnote", false),
                    includeSubheading = P.Bool(a, "include_subheading", false),
                    overridingPlaceholders = P.Str(a, "override_placeholders"),
                }));

            r.Add("citavi_word_bibliography",
                "Bibliography details of the active Word document reported by the Citavi Word Add-In " +
                "(GetBibliographyDetails): citation style, citation system, and the bibliography blocks.",
                Schema.Object(),
                ToolHints.Read,
                (ctx, a) => ctx.Call("word.bibliography"));

            r.Add("citavi_docx_inspect",
                "Offline inspection of a .docx file (works while Word is closed): Citavi document properties " +
                "(ProjectName, CitationStyle, InstantFormatting, SuppressBibliography, ...), all CitaviPlaceholder " +
                "fields with their cited reference/knowledge item IDs, bibliography blocks, and the paragraph/heading " +
                "context of every citation.",
                Schema.Object()
                    .Str("path", "Absolute path to the .docx file, e.g. C:\\Users\\...\\thesis.docx", required: true),
                ToolHints.Read,
                (ctx, a) => DocxCitaviReader.Inspect(P.Req(a, "path")));

            r.Add("citavi_docx_audit",
                "Audits a .docx file against the open Citavi project: citations whose reference IDs no longer exist " +
                "in the project (broken/orphan citations), project references and knowledge items never cited in the " +
                "document (optionally restricted to a category), and missing metadata fields on cited references.",
                Schema.Object()
                    .Str("path", "Absolute path to the .docx file, e.g. C:\\Users\\...\\thesis.docx", required: true)
                    .Str("category_filter", "Only report uncited references/knowledge items of this category"),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var path = P.Req(a, "path");
                    var inspected = DocxCitaviReader.Inspect(path);
                    var export = ctx.Call("project.export", new { includeKnowledgeItems = true }) as JObject;
                    return DocxCitaviReader.Audit(inspected, export, P.Str(a, "category_filter"));
                });

            r.Add("citavi_word_get_selection",
                "Reads the active Word selection: selected text, enclosing paragraph, nearest heading, page number, " +
                "and the Citavi citations in that paragraph (for flows like 'check the paragraph I selected in Word " +
                "and suggest supporting sources from Citavi').",
                Schema.Object(),
                ToolHints.Read,
                (ctx, a) => ctx.Call("word.getSelection"));

            r.Add("citavi_word_get_outline",
                "Extracts the heading outline (Heading 1/2/3, ...) of the open Word document with the number of " +
                "paragraphs and Citavi citations per section.",
                Schema.Object()
                    .Int("max_paragraphs", "Maximum number of paragraphs to scan", defaultValue: 2500),
                ToolHints.Read,
                (ctx, a) => ctx.Call("word.getOutline", new
                {
                    maxParagraphs = P.Int(a, "max_paragraphs", 2500),
                }));

            r.Add("citavi_word_insert_text",
                "Types text at the current Word cursor and optionally inserts real Citavi citations right after it " +
                "via the Citavi Word Add-In. Track Changes compatible: existing text is never overwritten, only " +
                "appended at the collapsed cursor.",
                Schema.Object()
                    .Str("text", "Text to type at the cursor")
                    .Bool("as_footnote", "Insert the citations as footnotes", defaultValue: false)
                    .Bool("add_space_before_citation", "Type a space between text and citation", defaultValue: true)
                    .StrArray("reference_ids", "Reference IDs to cite after the text")
                    .StrArray("knowledge_item_ids", "Knowledge item IDs to cite after the text")
                    .StrArray("category_ids", "Category IDs (GUIDs) to cite after the text"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("word.insertText", new
                {
                    text = P.Str(a, "text"),
                    asFootnote = P.Bool(a, "as_footnote", false),
                    addSpaceBeforeCitation = P.Bool(a, "add_space_before_citation", true),
                    referenceIds = P.StrList(a, "reference_ids"),
                    knowledgeItemIds = P.StrList(a, "knowledge_item_ids"),
                    categoryIds = P.StrList(a, "category_ids"),
                }));
        }
    }
}
