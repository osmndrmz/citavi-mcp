using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using CitaviMcp.AddOn.Mcp.Logic;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Comparing and merging another Citavi project into the user's project.</summary>
    internal static class MergeTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_compare_projects",
                "Compares two projects before merging: new references, references that already exist (DOI/ISBN/title+year), " +
                "new knowledge items on existing references, categories of the source and category paths of the target.\n" +
                "Then propose a category mapping (source -> own category) and let the user approve it.",
                Schema.Object()
                    .Str("source_project", "Project to take over from (e.g. the shared research assistant project)", required: true)
                    .Str("target_project", "Your own project to merge into", required: true),
                ToolHints.Read,
                (ctx, a) => Compare(ctx, P.Req(a, "source_project"), P.Req(a, "target_project")));

            r.Add("citavi_merge_project",
                "Takes over another project into your own: new references completely (knowledge items with PDF highlights, PDFs, " +
                "tasks, keywords, groups); for existing references only the new knowledge items (a missing PDF is " +
                "copied along). Categories are NOT adopted but filed into your own structure via category_mapping.\n" +
                "Check with dry_run=true first, then run with dry_run=false.",
                Schema.Object()
                    .Str("source_project", required: true)
                    .Str("target_project", required: true)
                    .StrMap("category_mapping", "Source category (path) -> target category/categories in your own project; None/'' = deliberately omit the category. Missing target categories are created.", required: true)
                    .StrArray("reference_ids", "Take over only these source references; empty = all from citavi_compare_projects")
                    .Bool("copy_attachments", defaultValue: true)
                    .Bool("dry_run", "True: only show what would happen", defaultValue: true),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var sourceProject = P.Req(a, "source_project");
                    var targetProject = P.Req(a, "target_project");
                    var mapping = P.Obj(a, "category_mapping") ?? new JObject();
                    var wantedList = P.OptStrList(a, "reference_ids");
                    var wanted = wantedList != null && wantedList.Count > 0
                        ? new HashSet<string>(wantedList, StringComparer.OrdinalIgnoreCase)
                        : null;
                    var copyAttachments = P.Bool(a, "copy_attachments", true);
                    var dryRun = P.Bool(a, "dry_run", true);

                    var plan = Compare(ctx, sourceProject, targetProject);
                    var newRefs = (plan["newReferences"] as JArray ?? new JArray()).OfType<JObject>()
                        .Where(rObj => wanted == null || wanted.Contains((string)rObj["sourceId"] ?? ""))
                        .ToList();
                    var matched = (plan["matchedReferences"] as JArray ?? new JArray()).OfType<JObject>()
                        .Where(mObj => (wanted == null || wanted.Contains((string)mObj["sourceId"] ?? "")) &&
                                       (mObj["newKnowledgeItems"] as JArray)?.Count > 0)
                        .ToList();

                    var sourceExport = ctx.Call("project.export", null, sourceProject) as JObject ?? new JObject();
                    var byId = (sourceExport["references"] as JArray ?? new JArray()).OfType<JObject>()
                        .Where(rObj => (string)rObj["id"] != null)
                        .ToDictionary(rObj => (string)rObj["id"], StringComparer.OrdinalIgnoreCase);

                    var unmapped = new HashSet<string>(StringComparer.Ordinal);
                    List<string> MapCats(JArray cats)
                    {
                        var raw = (cats ?? new JArray()).Select(c => (string)c).Where(c => c != null);
                        var res = ProjectMerge.MapCategories(raw, mapping);
                        unmapped.UnionWith(res.Unmapped);
                        return res.Mapped;
                    }

                    var newRefsReport = new JArray();
                    foreach (var item in newRefs)
                    {
                        var srcId = (string)item["sourceId"];
                        if (!byId.TryGetValue(srcId, out var srcRef)) continue;

                        var refCats = MapCats(srcRef["categories"] as JArray);
                        var kiList = (srcRef["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                        var kiCats = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                        foreach (var ki in kiList)
                        {
                            var kiId = (string)ki["id"];
                            if (!string.IsNullOrEmpty(kiId)) kiCats[kiId] = MapCats(ki["categories"] as JArray);
                        }

                        var entry = new JObject
                        {
                            ["shortTitle"] = srcRef["shortTitle"],
                            ["categories"] = new JArray(refCats),
                            ["knowledgeItems"] = kiCats.Count,
                        };

                        if (!dryRun)
                        {
                            var copyRes = ctx.Call("references.copyToProject", new
                            {
                                referenceIds = new[] { srcId },
                                targetProject,
                                copyAttachments,
                            }, sourceProject) as JObject;

                            var copied = (copyRes?["copied"] as JArray)?.FirstOrDefault() as JObject ?? new JObject();
                            var targetId = (string)copied["targetId"];
                            entry["targetId"] = targetId;

                            if (refCats.Count > 0 && !string.IsNullOrEmpty(targetId))
                            {
                                ctx.Call("categories.set", new { categories = refCats, referenceIds = new[] { targetId } }, targetProject);
                            }

                            foreach (var pair in (copied["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>())
                            {
                                var pSrc = (string)pair["sourceId"];
                                var pTgt = (string)pair["targetId"];
                                if (!string.IsNullOrEmpty(pSrc) && !string.IsNullOrEmpty(pTgt) &&
                                    kiCats.TryGetValue(pSrc, out var cats) && cats.Count > 0)
                                {
                                    ctx.Call("categories.set", new { categories = cats, knowledgeItemIds = new[] { pTgt } }, targetProject);
                                }
                            }
                        }

                        newRefsReport.Add(entry);
                    }

                    var kiAddedReport = new JArray();
                    foreach (var m in matched)
                    {
                        var newKis = (m["newKnowledgeItems"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                        var kiIds = newKis.Select(ki => (string)ki["id"]).Where(id => !string.IsNullOrEmpty(id)).ToList();
                        var kiCats = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                        foreach (var ki in newKis)
                        {
                            var kiId = (string)ki["id"];
                            if (!string.IsNullOrEmpty(kiId)) kiCats[kiId] = MapCats(ki["categories"] as JArray);
                        }

                        var entry = new JObject
                        {
                            ["shortTitle"] = m["shortTitle"],
                            ["matchedBy"] = m["matchedBy"],
                            ["knowledgeItems"] = kiIds.Count,
                        };

                        if (!dryRun)
                        {
                            var targetHasAtt = (bool)(m["targetHasAttachment"] ?? false);
                            var copied = ctx.Call("knowledgeItems.copyTo", new
                            {
                                knowledgeItemIds = kiIds,
                                targetReferenceId = (string)m["targetId"],
                                targetProject,
                                copyAttachments = copyAttachments && !targetHasAtt,
                            }, sourceProject) as JObject ?? new JObject();

                            foreach (var pair in (copied["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>())
                            {
                                var pSrc = (string)pair["sourceId"];
                                var pTgt = (string)pair["targetId"];
                                if (!string.IsNullOrEmpty(pSrc) && !string.IsNullOrEmpty(pTgt) &&
                                    kiCats.TryGetValue(pSrc, out var cats) && cats.Count > 0)
                                {
                                    ctx.Call("categories.set", new { categories = cats, knowledgeItemIds = new[] { pTgt } }, targetProject);
                                }
                            }
                            entry["report"] = copied["report"];
                        }

                        kiAddedReport.Add(entry);
                    }

                    var sortedUnmapped = unmapped.OrderBy(x => x, StringComparer.Ordinal).ToList();
                    var report = new JObject
                    {
                        ["dryRun"] = dryRun,
                        ["newReferences"] = newRefsReport,
                        ["knowledgeItemsAdded"] = kiAddedReport,
                        ["unmappedCategories"] = new JArray(sortedUnmapped),
                        ["citationCheck"] = MergeCitationCheck(ctx, sourceProject, byId, newRefs, matched),
                    };

                    if (sortedUnmapped.Count > 0)
                    {
                        report["hint"] = "There was no mapping for these source categories; the items were taken over without them. " +
                                         "Check with citavi_list_uncategorized and re-file with citavi_set_categories.";
                    }

                    return report;
                });
        }

        private static void EnsureOpen(ToolContext ctx, string name)
        {
            var projects = ProjectTools.Projects(ctx);
            var open = projects["open"] as JArray ?? new JArray();
            if (open.Any(p => string.Equals((string)p["name"], name, StringComparison.OrdinalIgnoreCase)))
                return;
            ctx.Call("projects.open", new { name });
        }

        private static JObject Compare(ToolContext ctx, string sourceProject, string targetProject)
        {
            EnsureOpen(ctx, sourceProject);
            EnsureOpen(ctx, targetProject);
            var source = ctx.Call("project.export", null, sourceProject) as JObject ?? new JObject();
            var target = ctx.Call("project.export", null, targetProject) as JObject ?? new JObject();
            return ProjectMerge.Compare(source, target);
        }

        private static JObject MergeCitationCheck(
            ToolContext ctx,
            string sourceProject,
            Dictionary<string, JObject> byId,
            List<JObject> newRefs,
            List<JObject> matched)
        {
            var violations = new JArray();
            var toReview = new JArray();
            var items = new List<(JObject Ref, List<JObject> Kis)>();

            foreach (var r in newRefs)
            {
                if (byId.TryGetValue((string)r["sourceId"] ?? "", out var fullRef))
                {
                    var kis = (fullRef["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                    items.Add((fullRef, kis));
                }
            }

            foreach (var m in matched)
            {
                if (byId.TryGetValue((string)m["sourceId"] ?? "", out var fullRef))
                {
                    var wantedIds = new HashSet<string>(
                        (m["newKnowledgeItems"] as JArray ?? new JArray()).Select(k => (string)k["id"]).Where(id => id != null),
                        StringComparer.OrdinalIgnoreCase);
                    var kis = (fullRef["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>()
                        .Where(k => wantedIds.Contains((string)k["id"] ?? ""))
                        .ToList();
                    items.Add((fullRef, kis));
                }
            }

            foreach (var pair in items)
            {
                JArray pages = null;
                var attachments = pair.Ref["attachments"] as JArray;
                var hasAttachments = attachments != null && attachments.Count > 0;

                foreach (var ki in pair.Kis)
                {
                    var kind = (string)ki["type"];
                    var text = (string)ki["text"];
                    if (kind == "DirectQuotation" && !string.IsNullOrEmpty(text) && hasAttachments)
                    {
                        if (pages == null)
                        {
                            try
                            {
                                var res = ctx.Call("pdf.text", new { referenceId = (string)pair.Ref["id"] }, sourceProject) as JObject;
                                pages = res?["pages"] as JArray ?? new JArray();
                            }
                            catch (Exception ex) when (ex is BridgeException || ex is ToolException)
                            {
                                pages = new JArray();
                            }
                        }

                        var verdict = pages.Count > 0
                            ? Citability.Check(pages, text)
                            : new JObject { ["citable"] = JValue.CreateNull() };

                        if (verdict["citable"]?.Type == JTokenType.Boolean && !(bool)verdict["citable"])
                        {
                            violations.Add(new JObject
                            {
                                ["shortTitle"] = pair.Ref["shortTitle"],
                                ["coreStatement"] = ki["coreStatement"],
                                ["violations"] = verdict["violations"],
                                ["citations"] = verdict["citationsInSentence"],
                            });
                        }
                    }
                    else if (kind == "IndirectQuotation" || kind == "Summary")
                    {
                        toReview.Add(new JObject
                        {
                            ["shortTitle"] = pair.Ref["shortTitle"],
                            ["coreStatement"] = ki["coreStatement"],
                            ["pageRange"] = ki["pageRange"],
                        });
                    }
                }
            }

            return new JObject
            {
                ["directQuotationViolations"] = violations,
                ["indirectToReview"] = toReview,
            };
        }
    }
}
