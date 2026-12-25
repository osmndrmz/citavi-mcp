using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Fulltext indexing and ranked passage search via citavi-index.exe (ADR 0003).</summary>
    internal static class FulltextTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_search_fulltext",
                "Ranked fulltext passage search across indexed PDFs, sidecars, knowledge items, abstracts, and notes. " +
                "With semantic search built (citavi_index_build semantic=true), passages are also found by meaning, across languages; " +
                "hits then carry similarity and matchedBy, and the semantic block says how much of the project is covered. " +
                "pinpoint is the exact sentence of a hit that answers the query: cite it with printedPage, and pass it with pdfPage to " +
                "citavi_create_knowledge_item (highlight_in_pdf=true) to mark that place in the PDF. " +
                "For multilingual projects, still supply query translations in queries[] (e.g. English, Turkish, Arabic). " +
                "Quote Arabic and Turkish passages in their original language first and mark translations as such. " +
                "Returns hits with page provenance, secondaryClaim warning, and a coverage summary.",
                Schema.Object()
                    .Str("query", "Search query")
                    .StrArray("queries", "Optional query variants or translations across the project's languages")
                    .Str("mode", "auto = words and meaning combined where available; semantic = meaning only",
                        enumValues: new[] { "auto", "lexical", "semantic" }, defaultValue: "auto")
                    .StrArray("reference_ids")
                    .Str("category", Schema.CategoryPathHelp)
                    .StrArray("keywords")
                    .Str("language", "Filter by detected language (en, tr, ar, de)")
                    .StrArray("source_types", "Filter by sourceType: page, knowledge, abstract, note")
                    .StrArray("sections", "Sections to include (default: main, knowledge, abstract; add references or appendix if needed)")
                    .Int("limit", min: 1, max: 50, defaultValue: 10)
                    .Int("per_reference_limit", "Max hits per reference (0 = unlimited)", min: 0, max: 20, defaultValue: 0)
                    .Int("context", "Neighbouring chunks before and after each hit", min: 0, max: 3, defaultValue: 0),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var query = P.Str(a, "query");
                    var queries = P.OptStrList(a, "queries");
                    if (string.IsNullOrWhiteSpace(query) && (queries == null || queries.Count == 0))
                        throw new ToolException("Pass 'query' or 'queries'.");

                    var project = ResolveProjectName(ctx);
                    return IndexProcessClient.PostJson("/index/search", new
                    {
                        project,
                        query,
                        queries,
                        mode = P.Str(a, "mode"),
                        pinpoint = true,
                        referenceIds = P.OptStrList(a, "reference_ids"),
                        category = P.Str(a, "category"),
                        keywords = P.OptStrList(a, "keywords"),
                        language = P.Str(a, "language"),
                        sourceTypes = P.OptStrList(a, "source_types"),
                        sections = P.OptStrList(a, "sections"),
                        limit = P.Int(a, "limit", 10),
                        perReferenceLimit = P.Int(a, "per_reference_limit", 0),
                        context = P.Int(a, "context", 0),
                    });
                });

            r.Add("citavi_get_passage",
                "Returns the full exact text of an indexed chunk by chunk_id plus neighbouring context chunks.",
                Schema.Object()
                    .Str("chunk_id", required: true)
                    .Int("window", "Number of neighbouring chunks before and after", min: 0, max: 5, defaultValue: 1),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var project = ResolveProjectName(ctx);
                    return IndexProcessClient.PostJson("/index/passage", new
                    {
                        project,
                        chunkId = P.Req(a, "chunk_id"),
                        window = P.Int(a, "window", 1),
                    });
                });

            r.Add("citavi_index_build",
                "Builds or incrementally updates the local fulltext search index for the active Citavi project. " +
                "semantic=true also switches on search by meaning for this project: the embedding model set in config.json (default: Ollama on this computer) " +
                "embeds the passages in the background; can take hours, resumes after interruptions, progress in citavi_index_status. " +
                "With \"embeddings\": \"endpoint\" the text of the sources is sent to that remote API and may cost money: ask the user before semantic=true.",
                Schema.Object()
                    .Bool("semantic", "True = switch on semantic search for this project; later builds keep it up to date", defaultValue: false)
                    .Bool("force", "True = rebuild all references even if unchanged", defaultValue: false)
                    .StrArray("reference_ids")
                    .Str("category", Schema.CategoryPathHelp)
                    .StrArray("exclude_files", "locationIds (citavi_list_attachments) of files whose text stays out of the index, e.g. volumes with a bad text layer; remembered for later builds. Without reference_ids only the references of these files are built")
                    .StrArray("include_files", "locationIds of excluded files to index again")
                    .Int("wait_seconds", "Seconds to wait for completion before returning progress", min: 0, max: 300, defaultValue: 10),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var project = ResolveProjectName(ctx);
                    var waitSeconds = P.Int(a, "wait_seconds", 10);
                    return IndexProcessClient.PostJson("/index/build", new
                    {
                        project,
                        force = P.Bool(a, "force", false),
                        semantic = P.Bool(a, "semantic", false),
                        referenceIds = P.OptStrList(a, "reference_ids"),
                        category = P.Str(a, "category"),
                        excludeFiles = P.OptStrList(a, "exclude_files"),
                        includeFiles = P.OptStrList(a, "include_files"),
                        waitSeconds,
                    }, Math.Max(30000, (waitSeconds + 15) * 1000));
                });

            r.Add("citavi_index_status",
                "Shows local fulltext index status, coverage, text sources (sidecar vs pdf), diagnostics, excluded files, build progress, and semantic search progress.",
                Schema.Object()
                    .Str("reference_id", "Optional single reference ID to inspect")
                    .Bool("include_references", "True = list status for every reference", defaultValue: false),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var project = ResolveProjectName(ctx);
                    return IndexProcessClient.PostJson("/index/status", new
                    {
                        project,
                        referenceId = P.Str(a, "reference_id"),
                        includeReferences = P.Bool(a, "include_references", false),
                    });
                });

            r.Add("citavi_suggest_citations_for_text",
                "Suggests candidate references from the project that could support a given paragraph/sentence. " +
                "Runs the fulltext index with the text as the query, then groups hits by reference and returns ranked candidates " +
                "with their top matching passages. Use with citavi_word_get_selection + citavi_word_cited_items for " +
                "'suggest supporting sources for the paragraph I selected in Word'.",
                Schema.Object()
                    .Str("text", "Paragraph or sentence to find supporting references for", required: true)
                    .StrArray("translations", "Optional translations of the text (for multilingual projects)")
                    .Str("category", Schema.CategoryPathHelp)
                    .StrArray("exclude_reference_ids", "References to exclude (e.g. already cited in Word)")
                    .Str("language", "Filter by detected language (en, tr, ar, de)")
                    .Int("limit", "Max candidate references to return", min: 1, max: 30, defaultValue: 8)
                    .Int("passages_per_reference", min: 1, max: 5, defaultValue: 2),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var text = P.Req(a, "text");
                    if (text.Length < 10) throw new ToolException("'text' is too short (need at least 10 characters).");
                    var project = ResolveProjectName(ctx);
                    var limit = P.Int(a, "limit", 8);
                    var perRef = P.Int(a, "passages_per_reference", 2);

                    var raw = IndexProcessClient.PostJson("/index/search", new
                    {
                        project,
                        query = text,
                        queries = P.OptStrList(a, "translations"),
                        category = P.Str(a, "category"),
                        language = P.Str(a, "language"),
                        sections = new[] { "main", "knowledge", "abstract" },
                        limit = Math.Max(50, limit * Math.Max(3, perRef * 2)),
                        perReferenceLimit = Math.Max(perRef, 3),
                    }) as JObject;

                    var hits = raw?["hits"] as JArray ?? new JArray();
                    var exclude = new HashSet<string>(P.OptStrList(a, "exclude_reference_ids") ?? new List<string>(), StringComparer.OrdinalIgnoreCase);

                    var grouped = new Dictionary<string, (double Sum, double Max, List<JObject> Passages, string Citation)>(StringComparer.Ordinal);
                    foreach (var h in hits.OfType<JObject>())
                    {
                        var refId = (string)h["referenceId"];
                        if (string.IsNullOrEmpty(refId) || exclude.Contains(refId)) continue;
                        var score = (double?)h["score"] ?? 0.0;
                        var citation = (string)h["shortCitation"];
                        if (!grouped.TryGetValue(refId, out var g))
                            g = (0.0, 0.0, new List<JObject>(), citation);
                        g.Sum += score;
                        if (score > g.Max) g.Max = score;
                        if (string.IsNullOrEmpty(g.Citation)) g.Citation = citation;
                        g.Passages.Add(h);
                        grouped[refId] = g;
                    }

                    var candidates = grouped
                        .OrderByDescending(kv => kv.Value.Max)
                        .ThenByDescending(kv => kv.Value.Sum)
                        .Take(limit)
                        .Select(kv => new JObject
                        {
                            ["referenceId"] = kv.Key,
                            ["shortCitation"] = kv.Value.Citation,
                            ["score"] = Math.Round(kv.Value.Sum, 3),
                            ["topScore"] = Math.Round(kv.Value.Max, 3),
                            ["passageCount"] = kv.Value.Passages.Count,
                            ["passages"] = new JArray(kv.Value.Passages
                                .OrderByDescending(p => (double?)p["score"] ?? 0.0)
                                .Take(perRef)
                                .Select(p => new JObject
                                {
                                    ["chunkId"] = p["chunkId"],
                                    ["section"] = p["section"],
                                    ["sourceType"] = p["sourceType"],
                                    ["pdfPage"] = p["pdfPage"],
                                    ["printedPage"] = p["printedPage"],
                                    ["language"] = p["language"],
                                    ["score"] = p["score"],
                                    ["secondaryClaim"] = p["secondaryClaim"],
                                    ["text"] = p["text"],
                                })),
                        })
                        .ToList();

                    return new JObject
                    {
                        ["totalHits"] = hits.Count,
                        ["candidateCount"] = candidates.Count,
                        ["coverage"] = raw?["coverage"],
                        ["candidates"] = new JArray(candidates),
                    };
                });

            r.Add("citavi_index_clear",
                "Deletes the local fulltext index files, including semantic embeddings, for the active project (does not modify the Citavi project). Requires confirm=true.",
                Schema.Object()
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Read,
                (ctx, a) =>
                {
                    if (!P.Bool(a, "confirm", false))
                        throw new ToolException("Clearing the local fulltext index requires confirm=true.");

                    var project = ResolveProjectName(ctx);
                    return IndexProcessClient.PostJson("/index/clear", new { project });
                });
        }

        private static string ResolveProjectName(ToolContext ctx)
        {
            if (!string.IsNullOrWhiteSpace(ctx.Session.Project))
                return ctx.Session.Project;

            var ping = ctx.Call("system.ping") as JObject;
            var project = (string)(ping?["project"] as JObject)?["name"];
            if (string.IsNullOrWhiteSpace(project))
                throw new ToolException("No Citavi project is open or selected. Use citavi_open_project or citavi_select_project.");
            return project;
        }
    }
}
