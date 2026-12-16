using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using CitaviMcp.AddOn.Mcp.Logic;

namespace CitaviMcp.AddOn.Mcp.Tools
{
    /// <summary>Reference search, CRUD, identifier/DOI import, and deletion.</summary>
    internal static class ReferenceTools
    {
        public static void Register(ToolRegistry r)
        {
            r.Add("citavi_list_reference_types",
                "Lists the reference types available in Citavi (for citavi_create_reference, field `type`).",
                null, ToolHints.Read,
                (ctx, a) => ctx.Call("references.types"));

            r.Add("citavi_search_references",
                "Searches references in the active Citavi project. All search terms must match.",
                Schema.Object()
                    .Str("query", "Search terms (title, author, year, DOI, ISBN, keyword)")
                    .Str("category", Schema.CategoryPathHelp)
                    .Int("limit", min: 1, max: 200, defaultValue: 25),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var cat = P.Str(a, "category");
                    return ctx.Call("references.search", new
                    {
                        query = P.Str(a, "query"),
                        categoryPath = cat != null ? new[] { cat } : null,
                        limit = P.Int(a, "limit", 25),
                    });
                });

            r.Add("citavi_get_reference",
                "Returns all details of a reference, including categories, keywords and attachments (locations).",
                Schema.Object().Str("reference_id", required: true),
                ToolHints.Read,
                (ctx, a) => ctx.Call("references.get", new { id = P.Req(a, "reference_id") }));

            r.Add("citavi_create_reference",
                "Creates a new reference in the active Citavi project. Check for duplicates with citavi_search_references first.",
                Schema.Object()
                    .Str("title", required: true)
                    .Str("reference_type", "Reference type, e.g. JournalArticle, Book, Contribution", defaultValue: "JournalArticle")
                    .StrArray("authors", Schema.PersonHelp)
                    .StrArray("editors", Schema.PersonHelp)
                    .StrArray("organizations", "Organizations / institutions (e.g. university for a Thesis; stored as-is in Citavi's Persons & Organizations list)")
                    .StrArray("translators", Schema.PersonHelp)
                    .StrArray("collaborators", "Collaborators / thesis supervisors (\"Last name, First name\" or \"First name Last name\")")
                    .StrArray("others_involved", Schema.PersonHelp)
                    .Str("year")
                    .Str("periodical", "Periodical (for journal articles)")
                    .Str("series_title", "Series title (from Citavi's Series Titles list)")
                    .StrArray("publishers")
                    .Str("abstract")
                    .StrArray("keywords")
                    .StrArray("categories", Schema.CategoryPathHelp)
                    .StrMap("fields", "Further Citavi fields, e.g. {'Doi': '...', 'Volume': '12', 'PageRange': '1-10', 'PlaceOfPublication': 'Aachen', 'Isbn': '...', 'Subtitle': '...'}"),
                ToolHints.Write,
                (ctx, a) =>
                {
                    var allFields = (P.Obj(a, "fields")?.DeepClone() as JObject) ?? new JObject();
                    allFields["Title"] = P.Req(a, "title");
                    var year = P.Str(a, "year");
                    if (year != null) allFields["Year"] = year;

                    return ctx.Call("references.create", new
                    {
                        type = P.Str(a, "reference_type") ?? "JournalArticle",
                        fields = allFields,
                        authors = P.OptStrList(a, "authors"),
                        editors = P.OptStrList(a, "editors"),
                        organizations = P.OptStrList(a, "organizations"),
                        translators = P.OptStrList(a, "translators"),
                        collaborators = P.OptStrList(a, "collaborators"),
                        othersInvolved = P.OptStrList(a, "others_involved"),
                        periodical = P.Str(a, "periodical"),
                        seriesTitle = P.Str(a, "series_title"),
                        publishers = P.OptStrList(a, "publishers"),
                        @abstract = P.Str(a, "abstract"),
                        keywords = P.OptStrList(a, "keywords"),
                        categories = P.OptStrList(a, "categories"),
                    });
                });

            r.Add("citavi_update_reference",
                "Changes an existing reference.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .StrMap("fields", "Citavi fields to change, e.g. {'Year': '2021'}")
                    .StrArray("authors", "Replaces the author list completely")
                    .StrArray("editors", "Replaces the editor list completely")
                    .StrArray("organizations", "Replaces the organizations/institutions list completely (e.g. university for a Thesis)")
                    .StrArray("translators", "Replaces the translator list completely")
                    .StrArray("collaborators", "Replaces the collaborator / thesis supervisor list completely")
                    .StrArray("others_involved", "Replaces the others-involved list completely")
                    .Str("periodical")
                    .Str("series_title", "Series title (pass empty string to clear)")
                    .StrArray("publishers", "Replaces the publisher list completely")
                    .Str("abstract")
                    .StrArray("keywords", "Are added")
                    .StrArray("categories", "Are added"),
                ToolHints.Write,
                (ctx, a) => ctx.Call("references.update", new
                {
                    id = P.Req(a, "reference_id"),
                    fields = P.Obj(a, "fields"),
                    authors = P.OptStrList(a, "authors"),
                    editors = P.OptStrList(a, "editors"),
                    organizations = P.OptStrList(a, "organizations"),
                    translators = P.OptStrList(a, "translators"),
                    collaborators = P.OptStrList(a, "collaborators"),
                    othersInvolved = P.OptStrList(a, "others_involved"),
                    periodical = a["periodical"] != null && a["periodical"].Type != JTokenType.Null ? (P.Str(a, "periodical") ?? "") : null,
                    seriesTitle = a["series_title"] != null && a["series_title"].Type != JTokenType.Null ? (P.Str(a, "series_title") ?? "") : null,
                    publishers = P.OptStrList(a, "publishers"),
                    @abstract = P.Str(a, "abstract"),
                    keywords = P.OptStrList(a, "keywords"),
                    categories = P.OptStrList(a, "categories"),
                }));

            r.Add("citavi_import_reference_by_identifier",
                "Creates a reference through Citavi's own lookup (like 'ISBN, DOI, other ID' in Citavi). " +
                "Preferred over citavi_import_reference_by_doi; an existing DOI/ISBN is recognized.",
                Schema.Object()
                    .Str("identifier", "DOI, ISBN, PubMed ID or arXiv ID", required: true)
                    .StrArray("categories", Schema.CategoryPathHelp)
                    .StrArray("keywords")
                    .StrArray("groups")
                    .Bool("allow_duplicate", defaultValue: false),
                ToolHints.WriteOnline,
                (ctx, a) => ctx.Call("references.importIdentifier", new
                {
                    identifier = P.Req(a, "identifier"),
                    categories = P.OptStrList(a, "categories"),
                    keywords = P.OptStrList(a, "keywords"),
                    groups = P.OptStrList(a, "groups"),
                    allowDuplicate = P.Bool(a, "allow_duplicate", false),
                }));

            r.Add("citavi_import_reference_by_doi",
                "Fetches the metadata for a DOI from Crossref and creates the reference in Citavi.\n\n" +
                "If the DOI already exists in the project, the existing reference is returned (unless allow_duplicate=true).",
                Schema.Object()
                    .Str("doi", required: true)
                    .StrArray("categories", Schema.CategoryPathHelp)
                    .StrArray("keywords")
                    .Bool("allow_duplicate", defaultValue: false),
                ToolHints.WriteOnline,
                (ctx, a) =>
                {
                    var doi = Crossref.NormalizeDoi(P.Req(a, "doi"));
                    if (!P.Bool(a, "allow_duplicate", false))
                    {
                        var existing = ctx.Call("references.search", new { query = doi, limit = 5 }) as JObject;
                        foreach (var item in (existing?["items"] as JArray ?? new JArray()).OfType<JObject>())
                        {
                            if (string.Equals((string)item["doi"], doi, StringComparison.OrdinalIgnoreCase))
                                return new JObject { ["status"] = "exists", ["reference"] = item };
                        }
                    }

                    var work = Crossref.Fetch(doi);
                    var types = AvailableTypeKeys(ctx);
                    var createParams = Crossref.ToReferenceParams(work, types.Count > 0 ? types : null);

                    var cats = P.OptStrList(a, "categories");
                    if (cats != null && cats.Count > 0) createParams["categories"] = new JArray(cats);
                    var kws = P.OptStrList(a, "keywords");
                    if (kws != null && kws.Count > 0) createParams["keywords"] = new JArray(kws);

                    var result = ctx.Call("references.create", createParams) as JObject ?? new JObject();
                    result["status"] = "created";
                    return result;
                });

            r.Add("citavi_delete_references",
                "Deletes references together with their knowledge items and attachments from the project.",
                Schema.Object()
                    .StrArray("reference_ids", required: true)
                    .Bool("confirm", Schema.ConfirmHelp, defaultValue: false),
                ToolHints.Destroy,
                (ctx, a) => ctx.Call("references.delete", new
                {
                    ids = P.StrList(a, "reference_ids"),
                    confirm = P.Bool(a, "confirm", false),
                }));

            r.Add("citavi_find_incomplete",
                "Reports references whose essential metadata is missing (useful before export, bibliography generation, or enrichment). " +
                "Default fields: title, year, authors, doi. Known field keys: title, year, authors, editors, persons, doi, isbn, " +
                "abstract, pages, periodical, publisher, keywords, categories, attachment, language.",
                Schema.Object()
                    .StrArray("fields", "Fields that must be present. Default: ['title','year','authors','doi']")
                    .Str("category", Schema.CategoryPathHelp)
                    .StrArray("reference_ids", "Only check these references")
                    .Str("reference_type", "Only check references of this type (e.g. JournalArticle, Book)")
                    .Int("limit", min: 1, max: 2000, defaultValue: 500),
                ToolHints.Read,
                (ctx, a) =>
                {
                    var cat = P.Str(a, "category");
                    return ctx.Call("references.findIncomplete", new
                    {
                        fields = P.OptStrList(a, "fields"),
                        categoryPath = cat != null ? new[] { cat } : null,
                        referenceIds = P.OptStrList(a, "reference_ids"),
                        referenceType = P.Str(a, "reference_type"),
                        limit = P.Int(a, "limit", 500),
                    });
                });

            r.Add("citavi_enrich_reference",
                "Fills missing metadata on an existing reference by re-fetching from Crossref via its DOI. " +
                "Only fields that are currently empty are overwritten (no clobbering). " +
                "Use dry_run=true to preview the diff. Returns the before/after values and the fields that changed.",
                Schema.Object()
                    .Str("reference_id", required: true)
                    .StrArray("fields", "Only fill these fields (keys like title/year/doi/abstract/pages/publisher/periodical/authors). Default: all missing.")
                    .Bool("overwrite", "True = also overwrite fields that already have a value (default: false)", defaultValue: false)
                    .Bool("dry_run", "True = report what would change without writing", defaultValue: false),
                ToolHints.WriteOnline,
                (ctx, a) => EnrichReference(ctx, a));
        }

        private static JObject EnrichReference(ToolContext ctx, JObject a)
        {
            var referenceId = P.Req(a, "reference_id");
            var fieldFilter = new HashSet<string>(P.OptStrList(a, "fields") ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var overwrite = P.Bool(a, "overwrite", false);
            var dryRun = P.Bool(a, "dry_run", false);

            var before = ctx.Call("references.get", new { id = referenceId }) as JObject
                         ?? throw new ToolException("Reference not found.");
            var fieldsBefore = before["fields"] as JObject ?? new JObject();
            var doi = (string)fieldsBefore["Doi"];
            if (string.IsNullOrWhiteSpace(doi))
                throw new ToolException("Reference has no DOI; cannot enrich from Crossref. Add a DOI first or use citavi_import_reference_by_identifier for a new entry.");

            var work = Crossref.Fetch(doi);
            var types = AvailableTypeKeys(ctx);
            var incoming = Crossref.ToReferenceParams(work, types.Count > 0 ? types : null);
            var incomingFields = incoming["fields"] as JObject ?? new JObject();

            var updateFields = new JObject();
            var changes = new JArray();
            void Consider(string key, string beforeVal, string newVal)
            {
                if (fieldFilter.Count > 0 && !fieldFilter.Contains(key)) return;
                if (string.IsNullOrEmpty(newVal)) return;
                var isEmpty = string.IsNullOrWhiteSpace(beforeVal);
                if (!overwrite && !isEmpty) return;
                if (string.Equals(beforeVal, newVal, StringComparison.Ordinal)) return;
                updateFields[key] = newVal;
                changes.Add(new JObject { ["field"] = key, ["before"] = beforeVal, ["after"] = newVal });
            }
            foreach (var prop in incomingFields.Properties())
            {
                var newVal = (string)prop.Value;
                var beforeVal = (string)fieldsBefore[prop.Name];
                Consider(prop.Name, beforeVal, newVal);
            }

            var updateParams = new JObject { ["id"] = referenceId };
            if (updateFields.Count > 0) updateParams["fields"] = updateFields;

            string PersonKey(JToken t) => (((string)t["lastName"]) ?? "") + "|" + (((string)t["firstName"]) ?? "");
            void MaybeReplacePersons(string key, string filterKey, JArray beforeList)
            {
                if (fieldFilter.Count > 0 && !fieldFilter.Contains(filterKey)) return;
                var incomingList = incoming[key] as JArray;
                if (incomingList == null || incomingList.Count == 0) return;
                var hadBefore = beforeList != null && beforeList.Count > 0;
                if (!overwrite && hadBefore) return;
                var beforeSig = hadBefore ? string.Join(";", beforeList.Select(PersonKey)) : "";
                var afterSig = string.Join(";", incomingList.Select(PersonKey));
                if (beforeSig == afterSig) return;
                updateParams[key] = incomingList;
                changes.Add(new JObject { ["field"] = filterKey, ["before"] = beforeSig, ["after"] = afterSig });
            }
            MaybeReplacePersons("authors", "authors", before["authors"] as JArray);
            MaybeReplacePersons("editors", "editors", before["editors"] as JArray);

            void MaybeStr(string key, string filterKey, string beforeVal)
            {
                if (fieldFilter.Count > 0 && !fieldFilter.Contains(filterKey)) return;
                var newVal = (string)incoming[key];
                if (string.IsNullOrEmpty(newVal)) return;
                var isEmpty = string.IsNullOrWhiteSpace(beforeVal);
                if (!overwrite && !isEmpty) return;
                if (string.Equals(beforeVal, newVal, StringComparison.Ordinal)) return;
                updateParams[key] = newVal;
                changes.Add(new JObject { ["field"] = filterKey, ["before"] = beforeVal, ["after"] = newVal });
            }
            MaybeStr("abstract", "abstract", (string)before["abstract"]);
            MaybeStr("periodical", "periodical", (string)before["periodical"]);

            if (fieldFilter.Count == 0 || fieldFilter.Contains("publisher") || fieldFilter.Contains("publishers"))
            {
                var incomingPublishers = incoming["publishers"] as JArray;
                var beforePublishers = before["publishers"] as JArray;
                if (incomingPublishers != null && incomingPublishers.Count > 0)
                {
                    var had = beforePublishers != null && beforePublishers.Count > 0;
                    if (overwrite || !had)
                    {
                        var beforeSig = had ? string.Join(";", beforePublishers.Select(x => (string)x ?? "")) : "";
                        var afterSig = string.Join(";", incomingPublishers.Select(x => (string)x ?? ""));
                        if (beforeSig != afterSig)
                        {
                            updateParams["publishers"] = incomingPublishers;
                            changes.Add(new JObject { ["field"] = "publishers", ["before"] = beforeSig, ["after"] = afterSig });
                        }
                    }
                }
            }

            var willChange = changes.Count > 0 && (updateFields.Count > 0 || updateParams.Properties().Any(p => p.Name != "id" && p.Name != "fields"));
            var result = new JObject
            {
                ["referenceId"] = referenceId,
                ["doi"] = doi,
                ["dryRun"] = dryRun,
                ["changed"] = willChange,
                ["changes"] = changes,
            };
            if (willChange && !dryRun)
            {
                var updated = ctx.Call("references.update", updateParams) as JObject;
                result["reference"] = updated?["reference"];
            }
            else
            {
                result["reference"] = before;
            }
            return result;
        }

        internal static HashSet<string> AvailableTypeKeys(ToolContext ctx)
        {
            var types = ctx.Call("references.types") as JArray ?? new JArray();
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in types.OfType<JObject>())
            {
                var key = (string)t["key"];
                if (!string.IsNullOrEmpty(key)) set.Add(key);
            }
            return set;
        }
    }
}
