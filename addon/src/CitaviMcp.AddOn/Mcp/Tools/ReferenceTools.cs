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
                    .Str("year")
                    .Str("periodical", "Periodical (for journal articles)")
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
                        periodical = P.Str(a, "periodical"),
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
                    .Str("periodical")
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
                    periodical = P.Str(a, "periodical"),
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
