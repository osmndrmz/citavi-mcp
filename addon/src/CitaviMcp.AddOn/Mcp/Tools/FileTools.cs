using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using CitaviMcp.AddOn.Mcp.Logic;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>RIS and BibTeX file import and export.</summary>
    internal static class FileTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_import_file",
                "Imports RIS or BibTeX into the project (authors, editors, periodical, publisher, DOI, ISBN, pages, " +
                "abstract, keywords). Duplicates are skipped; with dry_run only show what would happen.",
                Schema.Object()
                    .Str("path", "Path to a .ris or .bib file", required: true)
                    .StrArray("categories", Schema.CategoryPathHelp)
                    .StrArray("keywords")
                    .StrArray("groups")
                    .Bool("skip_duplicates", "Skip references with the same DOI/ISBN/title+year", defaultValue: true)
                    .Bool("dry_run", defaultValue: false),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var path = P.Req(a, "path");
                    var text = ReadTextWithFallback(path);
                    var types = ReferenceTools.AvailableTypeKeys(ctx);
                    var typeSet = types.Count > 0 ? types : null;

                    var isBib = path.EndsWith(".bib", StringComparison.OrdinalIgnoreCase) || text.TrimStart().StartsWith("@", StringComparison.Ordinal);
                    var records = isBib ? BibIo.ParseBibtex(text, typeSet) : BibIo.ParseRis(text, typeSet);

                    var skipDuplicates = P.Bool(a, "skip_duplicates", true);
                    var dryRun = P.Bool(a, "dry_run", false);
                    var categories = P.OptStrList(a, "categories");
                    var keywords = P.OptStrList(a, "keywords");
                    var groups = P.OptStrList(a, "groups");

                    var existing = new Dictionary<(string, string), JObject>();
                    if (skipDuplicates)
                    {
                        var export = ctx.Call("project.export", new { includeKnowledgeItems = false }) as JObject;
                        foreach (var refObj in (export?["references"] as JArray ?? new JArray()).OfType<JObject>())
                        {
                            foreach (var key in ProjectMerge.ReferenceKeys(refObj))
                                existing[key] = refObj;
                        }
                    }

                    var added = new JArray();
                    var skipped = new JArray();

                    foreach (var rec in records)
                    {
                        var fields = rec["fields"] as JObject ?? new JObject();
                        var probe = new JObject
                        {
                            ["title"] = fields["Title"],
                            ["year"] = fields["Year"],
                            ["doi"] = fields["Doi"],
                            ["isbn"] = fields["Isbn"],
                        };

                        JObject dup = null;
                        foreach (var key in ProjectMerge.ReferenceKeys(probe))
                        {
                            if (existing.TryGetValue(key, out dup)) break;
                        }

                        if (dup != null)
                        {
                            skipped.Add(new JObject
                            {
                                ["title"] = fields["Title"],
                                ["existing"] = dup["shortTitle"],
                                ["existingId"] = dup["id"],
                            });
                            continue;
                        }

                        if (dryRun)
                        {
                            added.Add(new JObject
                            {
                                ["title"] = fields["Title"],
                                ["type"] = rec["type"],
                            });
                            continue;
                        }

                        var createParams = (JObject)rec.DeepClone();
                        if (categories != null && categories.Count > 0) createParams["categories"] = new JArray(categories);
                        if (groups != null && groups.Count > 0) createParams["groups"] = new JArray(groups);
                        if (keywords != null && keywords.Count > 0)
                        {
                            var merged = (createParams["keywords"] as JArray ?? new JArray())
                                .Select(k => (string)k)
                                .Concat(keywords)
                                .Where(k => !string.IsNullOrEmpty(k))
                                .Distinct(StringComparer.Ordinal);
                            createParams["keywords"] = new JArray(merged);
                        }

                        var created = ctx.Call("references.create", createParams) as JObject ?? new JObject();
                        var createdRef = created["reference"] as JObject ?? new JObject();
                        added.Add(new JObject
                        {
                            ["id"] = createdRef["id"],
                            ["shortTitle"] = createdRef["shortTitle"],
                            ["warnings"] = created["warnings"] ?? JValue.CreateNull(),
                        });

                        foreach (var key in ProjectMerge.ReferenceKeys(probe))
                            existing[key] = createdRef;
                    }

                    return new JObject
                    {
                        ["format"] = isBib ? "BibTeX" : "RIS",
                        ["records"] = records.Count,
                        ["added"] = added,
                        ["skipped"] = skipped,
                    };
                });

            r.Add("citavi_export_file",
                "Exports references as RIS (Citavi's export filter) or BibTeX.",
                Schema.Object()
                    .Str("path", required: true)
                    .Str("file_format", enumValues: new[] { "ris", "bibtex" }, defaultValue: "ris")
                    .StrArray("reference_ids")
                    .Str("category_path", Schema.CategoryPathHelp),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var path = P.Req(a, "path");
                    var format = P.Str(a, "file_format") ?? "ris";
                    var refIds = P.StrList(a, "reference_ids");
                    var categoryPath = P.Str(a, "category_path");

                    if (format == "ris")
                    {
                        return ctx.Call("references.exportFile", new
                        {
                            path,
                            format = "ris",
                            referenceIds = refIds,
                            categoryPath,
                        });
                    }

                    var export = ctx.Call("project.export", new
                    {
                        referenceIds = refIds,
                        includeKnowledgeItems = false,
                    }) as JObject;

                    var refs = (export?["references"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                    if (categoryPath != null)
                    {
                        refs = refs.Where(rObj => (rObj["categories"] as JArray ?? new JArray())
                            .Select(c => (string)c ?? "")
                            .Any(c => c == categoryPath || c.StartsWith(categoryPath + " > ", StringComparison.Ordinal)))
                            .ToList();
                    }

                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(path, BibIo.ToBibtex(refs), new UTF8Encoding(false));

                    return new JObject
                    {
                        ["path"] = path,
                        ["format"] = "BibTeX",
                        ["references"] = refs.Count,
                    };
                });
        }

        private static string ReadTextWithFallback(string path)
        {
            if (!File.Exists(path))
                throw new ToolException($"File not found: {path}");

            var raw = File.ReadAllBytes(path);
            try
            {
                var utf8Strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                var text = utf8Strict.GetString(raw);
                return text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text;
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(1252).GetString(raw);
            }
        }
    }
}
