using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Knowledge items (quotations, summaries, comments) and thoughts.</summary>
    internal static class KnowledgeTools
    {
        private static readonly string[] KnowledgeTypes = { "direct", "indirect", "summary", "comment" };
        private static readonly HashSet<string> CitableTypes = new HashSet<string>(StringComparer.Ordinal) { "direct", "indirect", "summary" };

        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_list_knowledge_items",
                "Lists knowledge items (quotations, summaries, comments), optionally filtered.",
                Schema.Object()
                    .Str("reference_id")
                    .Str("category", Schema.CategoryPathHelp)
                    .Str("query")
                    .Int("limit", min: 1, max: 500, defaultValue: 50),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var cat = P.Str(a, "category");
                    return ctx.Call("knowledgeItems.list", new
                    {
                        referenceId = P.Str(a, "reference_id"),
                        categoryPath = cat != null ? new[] { cat } : null,
                        query = P.Str(a, "query"),
                        limit = P.Int(a, "limit", 50),
                    });
                });

            r.Add("citavi_create_knowledge_item",
                "Creates a knowledge item for a reference, optionally with a highlight in the PDF (like highlighting in Citavi).\n\n" +
                "The citation rules (docs/CITATION-RULES.md) are checked automatically for quotations and summaries " +
                "with a PDF passage: main text only, no abstract, no sentence backed by another source. Violations create nothing.\n" +
                "Without page_range, the printed page number of the passage is entered.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .Str("text", required: true)
                    .Str("knowledge_type", enumValues: KnowledgeTypes, defaultValue: "direct")
                    .Str("core_statement", "Core statement (short heading)")
                    .Str("page_range", "Page range, e.g. \"12\" or \"12-14\"")
                    .StrArray("categories", Schema.CategoryPathHelp)
                    .StrArray("keywords")
                    .Bool("highlight_in_pdf", "True = highlight the passage in the reference's PDF and link it to the knowledge item", defaultValue: false)
                    .Str("pdf_search_text", "Text to highlight in the PDF if it differs from the quotation text (e.g. when abridged)")
                    .Int("pdf_page", "Page in the PDF (PDF page number) to narrow the search")
                    .StrArray("groups")
                    .Str("citability_override", "Only with the user's explicit approval: reason why a passage flagged as not citable is created anyway. Otherwise leave empty.")
                    .Str("if_highlight_fails", "When highlight_in_pdf=true and the text is not found in the PDF text layer (common on scans with a sidecar): abort (default, creates nothing) or create_without (creates the item with the sidecar's page range and a warning).",
                        enumValues: new[] { "abort", "create_without" }, defaultValue: "abort"),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var referenceId = P.Req(a, "reference_id");
                    var text = P.Req(a, "text");
                    var knowledgeType = P.Str(a, "knowledge_type") ?? "direct";
                    var pageRange = P.Str(a, "page_range");
                    var highlight = P.Bool(a, "highlight_in_pdf", false);
                    var pdfSearch = P.Str(a, "pdf_search_text");
                    var pdfPage = P.OptInt(a, "pdf_page");
                    var citabilityOverride = P.Str(a, "citability_override");
                    var ifHighlightFails = P.Str(a, "if_highlight_fails") ?? "abort";

                    var search = pdfSearch ?? text;
                    var warnings = new List<string>();
                    var canHighlightInPdf = false;

                    if (highlight)
                    {
                        var found = ctx.Call("pdf.findText", new
                        {
                            referenceId,
                            text = search,
                            page = pdfPage,
                            limit = 1,
                        }) as JObject ?? new JObject();

                        if ((int)(found["total"] ?? 0) > 0)
                        {
                            var hitPage = (int)found["hits"][0]["page"];
                            if (CitableTypes.Contains(knowledgeType))
                            {
                                var verdict = PdfTools.CheckCitability(ctx, referenceId, search, hitPage);
                                if (verdict["citable"]?.Type == JTokenType.Boolean && !(bool)verdict["citable"] && citabilityOverride == null)
                                {
                                    var violations = string.Join(" ", (verdict["violations"] as JArray ?? new JArray()).Select(v => (string)v));
                                    var cits = (verdict["citationsInSentence"] as JArray ?? new JArray()).Select(c => (string)c).ToList();
                                    var citPart = cits.Count > 0 ? $" Citations in the sentence: {string.Join("; ", cits)}." : "";
                                    var sent = (string)verdict["sentence"] ?? "";
                                    if (sent.Length > 300) sent = sent.Substring(0, 300);
                                    throw new ToolException($"Not citable, nothing created: {violations}{citPart} Sentence: \"{sent}\"");
                                }
                                if (verdict["citable"]?.Type == JTokenType.Boolean && !(bool)verdict["citable"])
                                    warnings.Add($"Citation rule deliberately overridden: {citabilityOverride}");

                                var printed = (string)verdict["printedPage"];
                                if (pageRange == null && !string.IsNullOrEmpty(printed))
                                {
                                    pageRange = printed;
                                    warnings.Add($"Page range {pageRange} taken from the printed page number (PDF page {hitPage}).");
                                }
                            }

                            if (string.Equals((string)found["textSource"], "sidecar", StringComparison.OrdinalIgnoreCase))
                            {
                                var pdfLayerFound = ctx.Call("pdf.findText", new
                                {
                                    referenceId,
                                    text = search,
                                    page = hitPage,
                                    limit = 1,
                                    ignoreSidecar = true,
                                }) as JObject ?? new JObject();
                                canHighlightInPdf = (int)(pdfLayerFound["total"] ?? 0) > 0;
                                if (!canHighlightInPdf)
                                {
                                    if (string.Equals(ifHighlightFails, "abort", StringComparison.OrdinalIgnoreCase))
                                    {
                                        throw new ToolException(
                                            $"Text was found in the fulltext sidecar (page {hitPage}) but not in the PDF text layer; nothing created. " +
                                            "Set if_highlight_fails=\"create_without\" to create the knowledge item without a PDF highlight, or set highlight_in_pdf=false.");
                                    }
                                    warnings.Add($"Knowledge item created without PDF highlight (text found in fulltext sidecar on PDF page {hitPage}, not in the PDF text layer).");
                                }
                            }
                            else
                            {
                                canHighlightInPdf = true;
                            }
                        }
                        else
                        {
                            if (string.Equals(ifHighlightFails, "abort", StringComparison.OrdinalIgnoreCase))
                            {
                                throw new ToolException(
                                    "Text not found in the PDF; nothing created. Give a shorter, exact passage (without hyphenation) " +
                                    "as pdf_search_text or set highlight_in_pdf=false.");
                            }
                            warnings.Add(CitableTypes.Contains(knowledgeType)
                                ? "Text not found in the PDF or sidecar; created without PDF highlight and without automatic citability check."
                                : "Text not found in the PDF or sidecar; created without PDF highlight.");
                        }
                    }
                    else if (CitableTypes.Contains(knowledgeType))
                    {
                        warnings.Add("Citability not checked automatically (no PDF passage given).");
                    }

                    var created = ctx.Call("knowledgeItems.create", new
                    {
                        referenceId,
                        type = knowledgeType,
                        text,
                        coreStatement = P.Str(a, "core_statement"),
                        pageRange,
                        categories = P.OptStrList(a, "categories"),
                        keywords = P.OptStrList(a, "keywords"),
                        groups = P.OptStrList(a, "groups"),
                    }) as JObject ?? new JObject();

                    var warnArr = created["warnings"] as JArray ?? new JArray();
                    foreach (var w in warnings) warnArr.Add(w);
                    if (warnArr.Count > 0) created["warnings"] = warnArr;

                    if (highlight && canHighlightInPdf)
                    {
                        var kiId = (string)created["knowledgeItem"]?["id"];
                        try
                        {
                            created["highlight"] = ctx.Call("pdf.highlight", new
                            {
                                knowledgeItemId = kiId,
                                text = search,
                                page = pdfPage,
                            });
                        }
                        catch (Exception ex) when (ex is BridgeException || ex is ToolException)
                        {
                            warnArr.Add($"Knowledge item created, highlighting failed: {ex.Message}");
                            created["warnings"] = warnArr;
                        }
                    }

                    return created;
                });

            r.Add("citavi_update_knowledge_item",
                "Changes an existing knowledge item.",
                Schema.Object()
                    .Str("knowledge_item_id", required: true)
                    .Str("text")
                    .Str("core_statement")
                    .Str("page_range")
                    .StrArray("categories", "Are added")
                    .StrArray("keywords", "Are added"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("knowledgeItems.update", new
                {
                    id = P.Req(a, "knowledge_item_id"),
                    text = P.Str(a, "text"),
                    coreStatement = P.Str(a, "core_statement"),
                    pageRange = P.Str(a, "page_range"),
                    categories = P.OptStrList(a, "categories"),
                    keywords = P.OptStrList(a, "keywords"),
                }));

            r.Add("citavi_delete_knowledge_items",
                "Deletes knowledge items or thoughts, optionally together with their PDF highlight.",
                Schema.Object()
                    .StrArray("knowledge_item_ids", required: true)
                    .Bool("remove_highlights", defaultValue: true)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("knowledgeItems.delete", new
                {
                    ids = P.StrList(a, "knowledge_item_ids"),
                    removeHighlights = P.Bool(a, "remove_highlights", true),
                    confirm = P.Bool(a, "confirm", false),
                }));

            r.Add("citavi_list_thoughts",
                "Thoughts (knowledge items without a reference).",
                Schema.Object()
                    .Str("query")
                    .Int("limit", defaultValue: 100),
                ToolHints.Read,
                (ctx, a) => ctx.Call("thoughts.list", new
                {
                    query = P.Str(a, "query"),
                    limit = P.Int(a, "limit", 100),
                }));

            r.Add("citavi_create_thought",
                "Creates a thought (your own idea without a source).",
                Schema.Object()
                    .Str("core_statement", required: true)
                    .Str("text")
                    .StrArray("categories", Schema.CategoryPathHelp)
                    .StrArray("keywords")
                    .StrArray("groups"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("thoughts.create", new
                {
                    coreStatement = P.Req(a, "core_statement"),
                    text = P.Str(a, "text"),
                    categories = P.OptStrList(a, "categories"),
                    keywords = P.OptStrList(a, "keywords"),
                    groups = P.OptStrList(a, "groups"),
                }));
        }
    }
}
