using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Logic
{
    /// <summary>Comparing and merging two Citavi projects (pure functions over project.export payloads).</summary>
    internal static class ProjectMerge
    {
        private static readonly Regex NonAlnum = new Regex(@"[^0-9a-z]+", RegexOptions.Compiled);
        private static readonly Regex DoiRegex = new Regex(@"10\.\d{4,9}/\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex IsbnDigits = new Regex(@"[^0-9Xx]", RegexOptions.Compiled);

        public static string NormText(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            value = value.ToLowerInvariant()
                .Replace("ä", "ae")
                .Replace("ö", "oe")
                .Replace("ü", "ue")
                .Replace("ß", "ss")
                .Normalize(NormalizationForm.FormKD);
            return NonAlnum.Replace(value, "");
        }

        public static string NormDoi(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var m = DoiRegex.Match(value);
            return m.Success ? m.Value.TrimEnd('.', ',', ';').ToLowerInvariant() : null;
        }

        public static string NormIsbn(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var digits = IsbnDigits.Replace(value, "").ToUpperInvariant();
            if (digits.Length == 10)
            {
                var core = "978" + digits.Substring(0, 9);
                var total = 0;
                for (var i = 0; i < core.Length; i++)
                    total += (core[i] - '0') * (i % 2 == 0 ? 1 : 3);
                digits = core + ((10 - total % 10) % 10).ToString();
            }
            return digits.Length == 13 ? digits : null;
        }

        public static string TitleKey(JObject reference)
        {
            var title = NormText((string)reference?["title"]);
            if (title.Length < 12) return null;
            return $"{title}|{(string)reference?["year"] ?? ""}";
        }

        public static List<(string Kind, string Value)> ReferenceKeys(JObject reference)
        {
            var keys = new List<(string, string)>();
            var fields = reference?["fields"] as JObject;

            var doi = NormDoi((string)reference?["doi"] ?? (string)fields?["Doi"]);
            if (doi != null) keys.Add(("doi", doi));

            var isbn = NormIsbn((string)reference?["isbn"] ?? (string)fields?["Isbn"]);
            if (isbn != null) keys.Add(("isbn", isbn));

            var tk = TitleKey(reference);
            if (tk != null) keys.Add(("title+year", tk));

            return keys;
        }

        public static HashSet<string> KiKeys(JObject ki)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var text = NormText((string)ki?["text"]);
            if (!string.IsNullOrEmpty(text)) keys.Add("t:" + text);
            var core = NormText((string)ki?["coreStatement"]);
            if (!string.IsNullOrEmpty(core)) keys.Add($"c:{core}|{(string)ki?["pageRange"] ?? ""}");
            return keys;
        }

        public static JObject Compare(JObject source, JObject target)
        {
            var index = new Dictionary<(string, string), JObject>();
            foreach (var r in (target["references"] as JArray ?? new JArray()).OfType<JObject>())
            {
                foreach (var k in ReferenceKeys(r))
                {
                    if (!index.ContainsKey(k)) index[k] = r;
                }
            }

            var newRefs = new JArray();
            var matched = new JArray();
            var sourceCategories = new Dictionary<string, int>(StringComparer.Ordinal);
            var newKiOnMatchedCount = 0;
            var kiOnNewRefsCount = 0;

            foreach (var r in (source["references"] as JArray ?? new JArray()).OfType<JObject>())
            {
                var kis = (r["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                var attachments = r["attachments"] as JArray ?? new JArray();
                var refCats = (r["categories"] as JArray ?? new JArray()).Select(x => (string)x).Where(x => x != null).ToList();

                foreach (var ki in kis)
                {
                    foreach (var c in (ki["categories"] as JArray ?? new JArray()).Select(x => (string)x).Where(x => x != null))
                        sourceCategories[c] = sourceCategories.TryGetValue(c, out var cnt) ? cnt + 1 : 1;
                }
                foreach (var c in refCats)
                {
                    if (!sourceCategories.ContainsKey(c)) sourceCategories[c] = 0;
                }

                JObject hit = null;
                string how = null;
                foreach (var k in ReferenceKeys(r))
                {
                    if (index.TryGetValue(k, out hit))
                    {
                        how = k.Item1;
                        break;
                    }
                }

                if (hit == null)
                {
                    kiOnNewRefsCount += kis.Count;
                    newRefs.Add(new JObject
                    {
                        ["sourceId"] = r["id"],
                        ["shortTitle"] = r["shortTitle"],
                        ["knowledgeItems"] = kis.Count,
                        ["attachments"] = attachments.Count,
                        ["categories"] = r["categories"] ?? new JArray(),
                    });
                    continue;
                }

                var existing = new HashSet<string>(StringComparer.Ordinal);
                foreach (var ki in (hit["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>())
                    existing.UnionWith(KiKeys(ki));

                var newKis = new JArray();
                foreach (var ki in kis)
                {
                    if (!KiKeys(ki).Overlaps(existing))
                    {
                        newKis.Add(new JObject
                        {
                            ["id"] = ki["id"],
                            ["type"] = ki["type"],
                            ["coreStatement"] = ki["coreStatement"],
                            ["pageRange"] = ki["pageRange"],
                            ["categories"] = ki["categories"] ?? new JArray(),
                        });
                    }
                }
                newKiOnMatchedCount += newKis.Count;

                var targetAttachments = hit["attachments"] as JArray ?? new JArray();
                matched.Add(new JObject
                {
                    ["sourceId"] = r["id"],
                    ["targetId"] = hit["id"],
                    ["shortTitle"] = r["shortTitle"],
                    ["matchedBy"] = how,
                    ["newKnowledgeItems"] = newKis,
                    ["alreadyPresentKnowledgeItems"] = kis.Count - newKis.Count,
                    ["targetHasAttachment"] = targetAttachments.Count > 0,
                    ["sourceHasAttachment"] = attachments.Count > 0,
                });
            }

            var sortedCats = new JObject();
            foreach (var kv in sourceCategories.OrderBy(k => k.Key, StringComparer.Ordinal))
                sortedCats[kv.Key] = kv.Value;

            return new JObject
            {
                ["sourceProject"] = source["project"],
                ["targetProject"] = target["project"],
                ["newReferences"] = newRefs,
                ["matchedReferences"] = matched,
                ["sourceCategoriesInUse"] = sortedCats,
                ["targetCategoryPaths"] = new JArray(CategoryPaths(target["categories"] as JArray)),
                ["summary"] = new JObject
                {
                    ["newReferences"] = newRefs.Count,
                    ["matchedReferences"] = matched.Count,
                    ["newKnowledgeItemsOnMatched"] = newKiOnMatchedCount,
                    ["knowledgeItemsOnNewReferences"] = kiOnNewRefsCount,
                },
            };
        }

        public static List<string> CategoryPaths(JArray tree, string prefix = "")
        {
            var paths = new List<string>();
            if (tree == null) return paths;
            foreach (var node in tree.OfType<JObject>())
            {
                var name = (string)node["name"] ?? "";
                var path = string.IsNullOrEmpty(prefix) ? name : $"{prefix} > {name}";
                paths.Add(path);
                paths.AddRange(CategoryPaths(node["children"] as JArray, path));
            }
            return paths;
        }

        public static (List<string> Mapped, List<string> Unmapped) MapCategories(IEnumerable<string> categories, JObject mapping)
        {
            var result = new List<string>();
            var unmapped = new List<string>();
            foreach (var c in categories ?? Enumerable.Empty<string>())
            {
                if (mapping == null || !mapping.TryGetValue(c, out var value))
                {
                    unmapped.Add(c);
                    continue;
                }
                if (value == null || value.Type == JTokenType.Null) continue;
                if (value is JArray arr)
                {
                    foreach (var v in arr.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x)))
                    {
                        if (!result.Contains(v)) result.Add(v);
                    }
                }
                else
                {
                    var s = (string)value;
                    if (!string.IsNullOrEmpty(s) && !result.Contains(s)) result.Add(s);
                }
            }
            return (result, unmapped);
        }
    }
}
