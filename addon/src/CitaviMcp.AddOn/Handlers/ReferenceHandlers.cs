using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Handlers
{
    internal static class ReferenceHandlers
    {
        public static void Register(RpcDispatcher d)
        {
            d.Read("references.types", "Available reference types (Dokumenttypen).", (ctx, p) =>
                Cv.StaticValuesOfOwnType(Cv.RequireType("SwissAcademic.Citavi.ReferenceType"))
                    .Select(kv => new { key = kv.Key, name = Cv.GetString(kv.Value, "Name") ?? kv.Value?.ToString() })
                    .ToList());

            d.Read("references.search",
                "Full-text search over title, short title, authors, DOI, ISBN, keywords. params: query, categoryPath?, limit=25",
                (ctx, p) =>
                {
                    var query = P.Str(p, "query");
                    var limit = P.Int(p, "limit", 25);
                    var categoryPaths = P.CategoryPaths(p, "categoryPath");
                    var category = categoryPaths.Count > 0 ? ctx.RequireCategory(categoryPaths[0]) : null;

                    var hits = ctx.References.Where(r => category == null || Cv.Contains(Cv.Get(r, "Categories"), category));
                    if (query != null)
                    {
                        var terms = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        hits = hits.Where(r =>
                        {
                            var haystack = SearchText(r);
                            return terms.All(t => haystack.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
                        });
                    }

                    var list = hits.ToList();
                    return new { total = list.Count, items = list.Take(limit).Select(Serializer.ReferenceSummary).ToList() };
                });

            d.Read("references.get", "Full details of one reference. params: id", (ctx, p) =>
                Serializer.ReferenceDetail(ctx.Reference(P.Req(p, "id"))));

            d.Write("references.create",
                "Creates a reference. params: type, fields{}, authors[], editors[], organizations[], translators[], collaborators[], othersInvolved[], periodical, seriesTitle, publishers[], abstract, keywords[], categories[]",
                (ctx, p) =>
                {
                    var refTypeType = Cv.RequireType("SwissAcademic.Citavi.ReferenceType");
                    var typeName = P.Str(p, "type") ?? "JournalArticle";
                    var refType = Cv.StaticValue(refTypeType, typeName)
                                  ?? throw new BridgeException("bad_request", $"Unknown reference type '{typeName}'. See references.types.");

                    var fields = p["fields"] as JObject ?? new JObject();
                    var title = (string)fields["Title"] ?? P.Str(p, "title") ?? "";

                    var referenceType = Cv.RequireType("SwissAcademic.Citavi.Reference");
                    var reference = Cv.CreateFirst(referenceType,
                        new[] { ctx.Project, refType, (object)title },
                        new[] { ctx.Project, refType });

                    reference = Cv.AddTo(Cv.Get(ctx.Project, "References"), reference);

                    var warnings = Apply(ctx, reference, p, replaceLists: true);
                    return new { reference = Serializer.ReferenceDetail(reference), warnings };
                });

            d.Write("references.update",
                "Updates fields of a reference. Person/organization/publisher lists are replaced when given; keywords/categories are added. params: id, fields{}, ...",
                (ctx, p) =>
                {
                    var reference = ctx.Reference(P.Req(p, "id"));
                    var warnings = Apply(ctx, reference, p, replaceLists: true);
                    return new { reference = Serializer.ReferenceDetail(reference), warnings };
                });

            d.Read("references.findIncomplete",
                "Returns references that are missing one or more of the given fields. " +
                "params: fields[]?, categoryPath?, referenceIds[]?, referenceType?, limit=500",
                (ctx, p) =>
                {
                    var requested = P.StrList(p, "fields");
                    if (requested.Count == 0) requested = new List<string> { "title", "year", "authors", "doi" };
                    var fields = requested.Select(f => f.Trim().ToLowerInvariant()).Distinct().ToList();

                    IEnumerable<object> refs = ctx.References;
                    var ids = P.StrList(p, "referenceIds");
                    if (ids.Count > 0)
                    {
                        var idSet = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
                        refs = refs.Where(r => idSet.Contains(Cv.Get(r, "Id")?.ToString() ?? ""));
                    }
                    var paths = P.CategoryPaths(p, "categoryPath");
                    if (paths.Count > 0)
                    {
                        var cat = ctx.RequireCategory(paths[0]);
                        refs = refs.Where(r => Cv.Contains(Cv.Get(r, "Categories"), cat));
                    }
                    var typeFilter = P.Str(p, "referenceType");
                    if (typeFilter != null)
                    {
                        refs = refs.Where(r => string.Equals(Serializer.ReferenceTypeKey(Cv.Get(r, "ReferenceType")), typeFilter, StringComparison.OrdinalIgnoreCase));
                    }

                    var refList = refs.ToList();
                    var limit = P.Int(p, "limit", 500);
                    var items = new List<object>();
                    foreach (var r in refList)
                    {
                        var missing = FindMissingFields(r, fields);
                        if (missing.Count == 0) continue;
                        items.Add(new
                        {
                            id = Cv.Get(r, "Id")?.ToString(),
                            title = Cv.GetString(r, "Title"),
                            shortTitle = Cv.GetString(r, "ShortTitle"),
                            type = Serializer.ReferenceTypeKey(Cv.Get(r, "ReferenceType")),
                            year = Cv.GetString(r, "Year"),
                            doi = Cv.GetString(r, "Doi"),
                            missing,
                        });
                        if (items.Count >= limit) break;
                    }
                    return new { scanned = refList.Count, total = items.Count, checkedFields = fields, items };
                });
        }

        private static List<string> FindMissingFields(object r, IList<string> fields)
        {
            var missing = new List<string>();
            foreach (var field in fields)
            {
                if (!HasField(r, field)) missing.Add(field);
            }
            return missing;
        }

        private static bool HasField(object r, string field)
        {
            switch (field)
            {
                case "title": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "Title"));
                case "subtitle": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "Subtitle"));
                case "shorttitle": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "ShortTitle"));
                case "year": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "Year")) || !string.IsNullOrWhiteSpace(Cv.GetString(r, "YearResolved"));
                case "doi": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "Doi"));
                case "isbn": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "Isbn"));
                case "pages":
                case "pagerange": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "PageRange")) || !string.IsNullOrWhiteSpace(Cv.GetString(r, "PageCount"));
                case "volume": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "Volume"));
                case "language": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "Language"));
                case "authors": return Cv.Items(Cv.Get(r, "Authors")).Any();
                case "editors": return Cv.Items(Cv.Get(r, "Editors")).Any();
                case "persons":
                    return Cv.Items(Cv.Get(r, "Authors")).Any()
                        || Cv.Items(Cv.Get(r, "Editors")).Any()
                        || Cv.Items(Cv.Get(r, "Organizations")).Any();
                case "abstract": return !string.IsNullOrWhiteSpace(Cv.GetString(Cv.Get(r, "Abstract"), "Text") ?? Cv.GetString(r, "AbstractText"));
                case "periodical": return !string.IsNullOrWhiteSpace(Cv.GetString(Cv.Get(r, "Periodical"), "Name"));
                case "publisher":
                case "publishers": return Cv.Items(Cv.Get(r, "Publishers")).Any();
                case "keywords": return Cv.Items(Cv.Get(r, "Keywords")).Any();
                case "categories": return Cv.Items(Cv.Get(r, "Categories")).Any();
                case "attachment":
                case "attachments": return Attachments.ElectronicLocations(r).Any();
                case "placeofpublication":
                case "place": return !string.IsNullOrWhiteSpace(Cv.GetString(r, "PlaceOfPublication"));
                default:
                    // Treat as a literal Citavi field name (e.g. "CustomField1", "BibTeXKey").
                    return !string.IsNullOrWhiteSpace(Cv.GetString(r, field));
            }
        }

        private static string SearchText(object r)
        {
            var parts = new List<string>
            {
                Cv.GetString(r, "Title"), Cv.GetString(r, "Subtitle"), Cv.GetString(r, "ShortTitle"),
                Cv.GetString(r, "Year"), Cv.GetString(r, "Doi"), Cv.GetString(r, "Isbn"), Cv.GetString(r, "BibTeXKey"),
                Cv.GetString(Cv.Get(r, "Periodical"), "Name"),
            };
            parts.AddRange(Cv.Items(Cv.Get(r, "Authors")).Select(a => Cv.GetString(a, "LastName")));
            parts.AddRange(Cv.Items(Cv.Get(r, "Editors")).Select(e => Cv.GetString(e, "LastName")));
            parts.AddRange(Cv.Items(Cv.Get(r, "Collaborators")).Select(c => Cv.GetString(c, "LastName")));
            parts.AddRange(Cv.Items(Cv.Get(r, "Organizations")).Select(o => Cv.GetString(o, "LastName")));
            parts.AddRange(Cv.Items(Cv.Get(r, "Keywords")).Select(k => Cv.GetString(k, "Name")));
            return string.Join(" | ", parts.Where(x => x != null));
        }

        /// <summary>Applies all supported parameters to a reference and collects non-fatal problems.</summary>
        internal static List<string> Apply(CitaviContext ctx, object reference, JObject p, bool replaceLists)
        {
            var warnings = new List<string>();

            if (p["fields"] is JObject fields)
            {
                foreach (var f in fields.Properties())
                {
                    if (string.Equals(f.Name, "Authors", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Author", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p["authors"] == null)
                            ApplyPersons(ctx, reference, ToStringJArray(f.Value), "Authors", replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Editors", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Editor", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p["editors"] == null)
                            ApplyPersons(ctx, reference, ToStringJArray(f.Value), "Editors", replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Organizations", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Organization", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Institution", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Institutions", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p["organizations"] == null)
                            ApplyOrganizations(ctx, reference, ToStringJArray(f.Value), replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Translators", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Translator", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p["translators"] == null)
                            ApplyPersons(ctx, reference, ToStringJArray(f.Value), "Translators", replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Collaborators", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Collaborator", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Supervisor", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Supervisors", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Advisor", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Advisors", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p["collaborators"] == null)
                            ApplyPersons(ctx, reference, ToStringJArray(f.Value), "Collaborators", replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "OthersInvolved", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "OtherInvolved", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p["othersInvolved"] == null)
                            ApplyPersons(ctx, reference, ToStringJArray(f.Value), "OthersInvolved", replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "SeriesTitleEditors", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyPersons(ctx, reference, ToStringJArray(f.Value), "SeriesTitleEditors", replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "SeriesTitle", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!p.ContainsKey("seriesTitle") || p["seriesTitle"] == null)
                            SetSeriesTitle(ctx, reference, TokenToString(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Publishers", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Publisher", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p["publishers"] == null)
                            ApplyPublishers(ctx, reference, ToStringList(f.Value), replaceLists, warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Periodical", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!p.ContainsKey("periodical") || p["periodical"] == null)
                            SetPeriodical(ctx, reference, TokenToString(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Abstract", StringComparison.OrdinalIgnoreCase))
                    {
                        if (P.Str(p, "abstract") == null)
                            SetKnowledgeText(reference, "Abstract", TokenToString(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Evaluation", StringComparison.OrdinalIgnoreCase))
                    {
                        SetKnowledgeText(reference, "Evaluation", TokenToString(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "TableOfContents", StringComparison.OrdinalIgnoreCase))
                    {
                        SetKnowledgeText(reference, "TableOfContents", TokenToString(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Keywords", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Keyword", StringComparison.OrdinalIgnoreCase))
                    {
                        AddKeywords(ctx, reference, ToStringList(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Groups", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Group", StringComparison.OrdinalIgnoreCase))
                    {
                        AddGroups(ctx, reference, ToStringList(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "Categories", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Category", StringComparison.OrdinalIgnoreCase))
                    {
                        AddCategories(ctx, reference, ToCategoryPaths(f.Value), warnings);
                        continue;
                    }
                    if (string.Equals(f.Name, "ReferenceType", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(f.Name, "Type", StringComparison.OrdinalIgnoreCase))
                    {
                        SetReferenceType(reference, TokenToString(f.Value), warnings);
                        continue;
                    }

                    try { Cv.SetFromString(reference, f.Name, TokenToString(f.Value)); }
                    catch (Exception ex) { warnings.Add($"Field {f.Name}: {(ex.GetBaseException()).Message}"); }
                }
            }

            ApplyPersons(ctx, reference, p["authors"] as JArray, "Authors", replaceLists, warnings);
            ApplyPersons(ctx, reference, p["editors"] as JArray, "Editors", replaceLists, warnings);
            ApplyOrganizations(ctx, reference, p["organizations"] as JArray, replaceLists, warnings);
            ApplyPersons(ctx, reference, p["translators"] as JArray, "Translators", replaceLists, warnings);
            ApplyPersons(ctx, reference, p["collaborators"] as JArray, "Collaborators", replaceLists, warnings);
            ApplyPersons(ctx, reference, p["othersInvolved"] as JArray, "OthersInvolved", replaceLists, warnings);

            if (p.ContainsKey("periodical") && p["periodical"] != null)
                SetPeriodical(ctx, reference, TokenToString(p["periodical"]), warnings);

            if (p.ContainsKey("seriesTitle") && p["seriesTitle"] != null)
                SetSeriesTitle(ctx, reference, TokenToString(p["seriesTitle"]), warnings);

            if (p["publishers"] is JArray publishersArray)
                ApplyPublishers(ctx, reference, publishersArray.Select(x => (string)x), replaceLists, warnings);

            var abstractText = P.Str(p, "abstract");
            if (abstractText != null)
                SetKnowledgeText(reference, "Abstract", abstractText, warnings);

            AddKeywords(ctx, reference, P.StrList(p, "keywords"), warnings);
            AddGroups(ctx, reference, P.StrList(p, "groups"), warnings);
            AddCategories(ctx, reference, P.CategoryPaths(p, "categories"), warnings);

            return warnings;
        }

        private static string TokenToString(JToken value) =>
            value == null || value.Type == JTokenType.Null ? null : value.ToString();

        private static void SetKnowledgeText(object reference, string property, string text, List<string> warnings)
        {
            try
            {
                var ki = Cv.Get(reference, property);
                if (ki != null && Cv.Has(ki, "Text")) Cv.SetFromString(ki, "Text", text ?? "");
                else Cv.SetFromString(reference, property, text);
            }
            catch (Exception ex) { warnings.Add($"{property}: {ex.GetBaseException().Message}"); }
        }

        private static void SetReferenceType(object reference, string typeName, List<string> warnings)
        {
            var trimmed = Cv.NullIfEmpty(typeName?.Trim());
            if (trimmed == null) return;
            try
            {
                var refType = Cv.StaticValue(Cv.RequireType("SwissAcademic.Citavi.ReferenceType"), trimmed);
                if (refType == null)
                {
                    warnings.Add($"ReferenceType: Unknown reference type '{trimmed}'. See references.types.");
                    return;
                }
                reference.GetType().GetProperty("ReferenceType")?.SetValue(reference, refType, null);
            }
            catch (Exception ex) { warnings.Add($"ReferenceType: {ex.GetBaseException().Message}"); }
        }

        private static void AddKeywords(CitaviContext ctx, object reference, IEnumerable<string> keywords, List<string> warnings)
        {
            foreach (var kw in keywords)
            {
                try
                {
                    var k = ctx.FindOrCreateKeyword(kw);
                    var col = Cv.Get(reference, "Keywords");
                    if (!Cv.Contains(col, k)) Cv.AddTo(col, k);
                }
                catch (Exception ex) { warnings.Add($"Keyword {kw}: {ex.GetBaseException().Message}"); }
            }
        }

        private static void AddGroups(CitaviContext ctx, object reference, IEnumerable<string> groups, List<string> warnings)
        {
            foreach (var g in groups)
            {
                try
                {
                    var group = ctx.FindOrCreateGroup(g);
                    var col = Cv.Get(reference, "Groups");
                    if (!Cv.Contains(col, group)) Cv.AddTo(col, group);
                }
                catch (Exception ex) { warnings.Add($"Group {g}: {ex.GetBaseException().Message}"); }
            }
        }

        private static void AddCategories(CitaviContext ctx, object reference, IEnumerable<List<string>> paths, List<string> warnings)
        {
            foreach (var path in paths)
            {
                if (path == null || path.Count == 0) continue;
                try
                {
                    var c = ctx.FindOrCreateCategory(path, out _);
                    var col = Cv.Get(reference, "Categories");
                    if (!Cv.Contains(col, c)) Cv.AddTo(col, c);
                }
                catch (Exception ex) { warnings.Add($"Category {string.Join(" > ", path)}: {ex.GetBaseException().Message}"); }
            }
        }

        private static void ApplyPersons(CitaviContext ctx, object reference, JArray persons, string property, bool replace, List<string> warnings)
        {
            if (persons == null) return;
            try
            {
                var col = Cv.Get(reference, property);
                if (replace)
                {
                    foreach (var existing in Cv.Items(col).ToList()) Cv.RemoveFrom(col, existing);
                }
                foreach (var entry in persons)
                {
                    string last, first, middle = null;
                    if (entry is JObject o)
                    {
                        last = (string)o["lastName"];
                        first = (string)o["firstName"];
                        middle = (string)o["middleName"];
                    }
                    else
                    {
                        // "Nachname, Vorname" or "Vorname Nachname"
                        var s = ((string)entry ?? "").Trim();
                        if (s.Contains(","))
                        {
                            var parts = s.Split(new[] { ',' }, 2);
                            last = parts[0].Trim();
                            first = parts[1].Trim();
                        }
                        else
                        {
                            var idx = s.LastIndexOf(' ');
                            last = idx < 0 ? s : s.Substring(idx + 1);
                            first = idx < 0 ? null : s.Substring(0, idx);
                        }
                    }
                    if (string.IsNullOrWhiteSpace(last)) continue;
                    var person = ctx.FindOrCreatePerson(last, first, middle);
                    if (!Cv.Contains(col, person)) Cv.AddTo(col, person);
                }
            }
            catch (Exception ex) { warnings.Add($"{property}: {ex.GetBaseException().Message}"); }
        }

        private static void ApplyOrganizations(CitaviContext ctx, object reference, JArray orgs, bool replace, List<string> warnings)
        {
            if (orgs == null) return;
            try
            {
                var col = Cv.Get(reference, "Organizations");
                if (replace)
                {
                    foreach (var existing in Cv.Items(col).ToList()) Cv.RemoveFrom(col, existing);
                }
                foreach (var entry in orgs)
                {
                    string name = entry is JObject o
                        ? ((string)o["name"] ?? (string)o["lastName"])
                        : (string)entry;
                    name = name?.Trim();
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var org = ctx.FindOrCreateOrganization(name);
                    if (!Cv.Contains(col, org)) Cv.AddTo(col, org);
                }
            }
            catch (Exception ex) { warnings.Add($"Organizations: {ex.GetBaseException().Message}"); }
        }

        private static void ApplyPublishers(CitaviContext ctx, object reference, IEnumerable<string> publishers, bool replace, List<string> warnings)
        {
            try
            {
                var col = Cv.Get(reference, "Publishers");
                if (replace)
                {
                    foreach (var existing in Cv.Items(col).ToList()) Cv.RemoveFrom(col, existing);
                }
                foreach (var raw in publishers)
                {
                    var publisher = raw?.Trim();
                    if (string.IsNullOrWhiteSpace(publisher)) continue;
                    var pub = ctx.FindOrCreatePublisher(publisher);
                    if (!Cv.Contains(col, pub)) Cv.AddTo(col, pub);
                }
            }
            catch (Exception ex) { warnings.Add("Publishers: " + ex.GetBaseException().Message); }
        }

        private static void SetPeriodical(CitaviContext ctx, object reference, string periodical, List<string> warnings)
        {
            try
            {
                var trimmed = Cv.NullIfEmpty(periodical?.Trim());
                var value = trimmed == null ? null : ctx.FindOrCreatePeriodical(trimmed);
                reference.GetType().GetProperty("Periodical")?.SetValue(reference, value, null);
            }
            catch (Exception ex) { warnings.Add("Periodical: " + ex.GetBaseException().Message); }
        }

        private static void SetSeriesTitle(CitaviContext ctx, object reference, string seriesTitle, List<string> warnings)
        {
            try
            {
                var trimmed = Cv.NullIfEmpty(seriesTitle?.Trim());
                var value = trimmed == null ? null : ctx.FindOrCreateSeriesTitle(trimmed);
                reference.GetType().GetProperty("SeriesTitle")?.SetValue(reference, value, null);
            }
            catch (Exception ex) { warnings.Add("SeriesTitle: " + ex.GetBaseException().Message); }
        }

        internal static JArray ToStringJArray(JToken value)
        {
            if (value is JArray arr) return arr;
            var result = new JArray();
            foreach (var item in ToStringList(value)) result.Add(item);
            return result;
        }

        internal static List<string> ToStringList(JToken value)
        {
            if (value is JArray arr)
                return arr.Select(x => x.Type == JTokenType.Null ? null : x.ToString()?.Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
            if (value == null || value.Type == JTokenType.Null) return new List<string>();
            var text = value.ToString();
            if (string.IsNullOrWhiteSpace(text)) return new List<string>();
            return text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
        }

        private static List<List<string>> ToCategoryPaths(JToken value)
        {
            if (value is JArray arr)
                return arr.Select(P.CategoryPath).Where(path => path.Count > 0).ToList();
            return ToStringList(value)
                .Select(item => P.CategoryPath(JToken.FromObject(item)))
                .Where(path => path.Count > 0)
                .ToList();
        }
    }
}
