using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Logic
{
    /// <summary>
    /// Reads Citavi Word Add-In placeholders, document properties, and bibliography markers
    /// from .docx OpenXML archives offline (using FileShare.ReadWrite so open Word files work too).
    /// </summary>
    internal static class DocxCitaviReader
    {
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly XNamespace Cp = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
        private static readonly XNamespace CitaviNs = "http://schemas.citavi.com/word/placeholders";

        private static readonly HashSet<string> KnownCitaviProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CitationStyle", "CitaviVersion", "InsertKnowledgeItemLayout", "InsertPlaceholderLocation",
            "NumeralSystem", "NumberingType", "PublicationPaneVisible", "ProjectName", "ProjectUri",
            "SuppressBibliography", "InstantFormatting", "BibliographyCustomHeadingText",
            "BibliographyWithHyperlinks", "ContentControlAppearance", "TravelingLibrary"
        };

        private static readonly Regex HeadingStyleRegex = new Regex(
            @"^(?:Heading|Überschrift|Başlık|Titre|Titel)\s*(\d)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private sealed class FieldState
        {
            public readonly StringBuilder Instr = new StringBuilder();
            public readonly StringBuilder Display = new StringBuilder();
            public bool InResult;
        }

        public static JObject Inspect(string docxPath)
        {
            if (string.IsNullOrWhiteSpace(docxPath))
                throw new ToolException("Parameter 'path' is required.");
            if (!File.Exists(docxPath))
                throw new ToolException($"Word file not found: {docxPath}");

            var props = new JObject();
            var customPayloads = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            var citations = new JArray();
            var warnings = new List<string>();
            var hasBib = false;
            var hasSectionBib = false;
            var placeholderIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (var fs = new FileStream(docxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false))
            {
                props = ReadCustomProperties(zip);
                ReadCustomXmlPlaceholders(zip, customPayloads);

                var parts = new[]
                {
                    ("word/document.xml", "body"),
                    ("word/footnotes.xml", "footnote"),
                    ("word/endnotes.xml", "endnote"),
                };

                foreach (var (entryName, location) in parts)
                {
                    var doc = LoadXml(zip, entryName);
                    if (doc == null) continue;
                    ScanPart(doc, location, customPayloads, citations, warnings, placeholderIds, ref hasBib, ref hasSectionBib);
                }
            }

            var uniqueRefIds = citations.OfType<JObject>()
                .Select(c => (string)c["referenceId"])
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new JObject
            {
                ["path"] = Path.GetFullPath(docxPath),
                ["properties"] = props,
                ["hasBibliography"] = hasBib,
                ["hasSectionBibliography"] = hasSectionBib,
                ["totalPlaceholders"] = placeholderIds.Count > 0 ? placeholderIds.Count : citations.Count,
                ["totalCitationEntries"] = citations.Count,
                ["uniqueReferenceIds"] = new JArray(uniqueRefIds),
                ["citations"] = citations,
                ["warnings"] = new JArray(warnings),
            };
        }

        public static JObject Audit(JObject inspected, JObject projectExport, string categoryFilter = null)
        {
            var citations = (inspected["citations"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var allRefs = (projectExport["references"] as JArray ?? new JArray()).OfType<JObject>().ToList();

            var byId = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in allRefs)
            {
                var id = (string)r["id"];
                if (!string.IsNullOrEmpty(id)) byId[id] = r;
            }

            var citedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var citedLocations = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var usedKiIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var broken = new JArray();

            foreach (var c in citations)
            {
                var kiId = (string)c["knowledgeItemId"];
                if (!string.IsNullOrEmpty(kiId)) usedKiIds.Add(kiId);

                var refId = (string)c["referenceId"];
                if (string.IsNullOrEmpty(refId)) continue;

                if (byId.ContainsKey(refId))
                {
                    citedCounts[refId] = citedCounts.TryGetValue(refId, out var cnt) ? cnt + 1 : 1;
                    if (!citedLocations.TryGetValue(refId, out var locs))
                    {
                        locs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        citedLocations[refId] = locs;
                    }
                    var loc = (string)c["location"] ?? "body";
                    locs.Add(loc);
                }
                else
                {
                    broken.Add(new JObject
                    {
                        ["referenceId"] = refId,
                        ["knowledgeItemId"] = c["knowledgeItemId"],
                        ["displayText"] = c["displayText"],
                        ["location"] = c["location"],
                        ["heading"] = c["heading"],
                        ["paragraphSnippet"] = c["paragraphSnippet"],
                    });
                }
            }

            var citedList = new JArray();
            var metadataWarningCount = 0;
            foreach (var kv in citedCounts.OrderByDescending(k => k.Value))
            {
                var r = byId[kv.Key];
                var missing = MissingMetadataFields(r);
                if (missing.Count > 0) metadataWarningCount++;

                citedList.Add(new JObject
                {
                    ["id"] = r["id"],
                    ["shortTitle"] = r["shortTitle"],
                    ["title"] = r["title"],
                    ["year"] = r["year"],
                    ["citationCount"] = kv.Value,
                    ["locations"] = new JArray(citedLocations[kv.Key].OrderBy(x => x, StringComparer.Ordinal)),
                    ["missingFields"] = new JArray(missing),
                });
            }

            bool MatchesCategory(JObject entity)
            {
                if (string.IsNullOrWhiteSpace(categoryFilter)) return true;
                var cats = (entity["categories"] as JArray ?? new JArray()).Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x));
                return cats.Any(c =>
                    string.Equals(c, categoryFilter, StringComparison.OrdinalIgnoreCase) ||
                    c.StartsWith(categoryFilter + " > ", StringComparison.OrdinalIgnoreCase));
            }

            var uncitedRefs = new JArray();
            var uncitedKis = new JArray();
            var uncitedKiTotal = 0;

            foreach (var r in allRefs)
            {
                var id = (string)r["id"] ?? "";
                if (!citedCounts.ContainsKey(id) && MatchesCategory(r))
                {
                    uncitedRefs.Add(new JObject
                    {
                        ["id"] = id,
                        ["shortTitle"] = r["shortTitle"],
                        ["title"] = r["title"],
                        ["year"] = r["year"],
                        ["categories"] = r["categories"] ?? new JArray(),
                    });
                }

                foreach (var ki in (r["knowledgeItems"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    var kiId = (string)ki["id"] ?? "";
                    if (usedKiIds.Contains(kiId)) continue;
                    if (!MatchesCategory(ki) && !(string.IsNullOrWhiteSpace(categoryFilter) || MatchesCategory(r))) continue;

                    uncitedKiTotal++;
                    if (uncitedKis.Count < 100)
                    {
                        uncitedKis.Add(new JObject
                        {
                            ["id"] = kiId,
                            ["referenceId"] = id,
                            ["referenceShortTitle"] = r["shortTitle"],
                            ["coreStatement"] = ki["coreStatement"],
                            ["pageRange"] = ki["pageRange"],
                            ["categories"] = ki["categories"] ?? new JArray(),
                        });
                    }
                }
            }

            return new JObject
            {
                ["path"] = inspected["path"],
                ["project"] = projectExport["project"],
                ["categoryFilter"] = string.IsNullOrWhiteSpace(categoryFilter) ? JValue.CreateNull() : (JToken)categoryFilter,
                ["documentProperties"] = inspected["properties"],
                ["hasBibliography"] = inspected["hasBibliography"],
                ["hasSectionBibliography"] = inspected["hasSectionBibliography"],
                ["summary"] = new JObject
                {
                    ["totalPlaceholders"] = inspected["totalPlaceholders"],
                    ["totalCitationEntries"] = citations.Count,
                    ["uniqueCitedReferences"] = citedCounts.Count,
                    ["brokenCitations"] = broken.Count,
                    ["uncitedProjectReferences"] = uncitedRefs.Count,
                    ["uncitedKnowledgeItems"] = uncitedKiTotal,
                    ["metadataWarnings"] = metadataWarningCount,
                },
                ["citedReferences"] = citedList,
                ["brokenCitations"] = broken,
                ["uncitedReferences"] = uncitedRefs,
                ["uncitedKnowledgeItems"] = uncitedKis,
                ["warnings"] = inspected["warnings"] ?? new JArray(),
            };
        }

        private static List<string> MissingMetadataFields(JObject reference)
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace((string)reference["year"])) missing.Add("year");
            var authors = reference["authors"] as JArray;
            var editors = reference["editors"] as JArray;
            if ((authors == null || authors.Count == 0) && (editors == null || editors.Count == 0))
                missing.Add("authors");
            var typeKey = (string)reference["typeKey"] ?? "";
            var fields = reference["fields"] as JObject;
            var hasDoi = !string.IsNullOrWhiteSpace((string)reference["doi"] ?? (string)fields?["Doi"]);
            var hasIsbn = !string.IsNullOrWhiteSpace((string)reference["isbn"] ?? (string)fields?["Isbn"]);
            if (string.Equals(typeKey, "JournalArticle", StringComparison.OrdinalIgnoreCase) && !hasDoi)
                missing.Add("doi");
            else if (string.Equals(typeKey, "Book", StringComparison.OrdinalIgnoreCase) && !hasIsbn)
                missing.Add("isbn");
            return missing;
        }

        private static JObject ReadCustomProperties(ZipArchive zip)
        {
            var props = new JObject();
            var doc = LoadXml(zip, "docProps/custom.xml");
            if (doc?.Root == null) return props;

            foreach (var el in doc.Root.Elements(Cp + "property"))
            {
                var name = (string)el.Attribute("name");
                if (string.IsNullOrEmpty(name)) continue;

                var shortName = name.StartsWith("Citavi_", StringComparison.OrdinalIgnoreCase)
                    ? name.Substring("Citavi_".Length)
                    : name;
                if (!name.StartsWith("Citavi", StringComparison.OrdinalIgnoreCase) && !KnownCitaviProps.Contains(shortName))
                    continue;

                var valEl = el.Elements().FirstOrDefault();
                if (valEl == null) continue;
                var raw = valEl.Value;
                if (string.Equals(valEl.Name.LocalName, "bool", StringComparison.OrdinalIgnoreCase) && bool.TryParse(raw, out var b))
                    props[shortName] = b;
                else if (string.Equals(valEl.Name.LocalName, "i4", StringComparison.OrdinalIgnoreCase) && int.TryParse(raw, out var i))
                    props[shortName] = i;
                else
                    props[shortName] = raw;
            }
            return props;
        }

        private static void ReadCustomXmlPlaceholders(ZipArchive zip, Dictionary<string, JObject> map)
        {
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith("customXml/", StringComparison.OrdinalIgnoreCase) ||
                    !entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    continue;

                var doc = LoadXml(zip, entry.FullName);
                if (doc?.Root == null) continue;

                var isCitavi = string.Equals(doc.Root.Name.NamespaceName, CitaviNs.NamespaceName, StringComparison.OrdinalIgnoreCase) ||
                               doc.Descendants().Any(d => string.Equals(d.Name.NamespaceName, CitaviNs.NamespaceName, StringComparison.OrdinalIgnoreCase));

                if (!isCitavi && doc.Root.Value.IndexOf("Entries", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                // Try parsing root JSON payload or element-based placeholders
                var trimmed = doc.Root.Value.Trim();
                if (TryParsePlaceholderToken(trimmed, out var rootObj))
                    IndexPlaceholderObject(rootObj, map);

                foreach (var el in doc.Descendants())
                {
                    if (!el.Name.LocalName.EndsWith("Placeholder", StringComparison.OrdinalIgnoreCase)) continue;
                    if (TryParsePlaceholderToken(el.Value.Trim(), out var itemObj))
                    {
                        IndexPlaceholderObject(itemObj, map);
                        continue;
                    }
                    var xmlObj = XmlPlaceholderToJson(el);
                    if (xmlObj != null) IndexPlaceholderObject(xmlObj, map);
                }
            }
        }

        private static JObject XmlPlaceholderToJson(XElement el)
        {
            var id = (string)el.Attribute("Id") ?? el.Elements().FirstOrDefault(x => x.Name.LocalName == "Id")?.Value;
            var entriesArr = new JArray();
            foreach (var child in el.Descendants().Where(x => x.Name.LocalName.EndsWith("Entry", StringComparison.OrdinalIgnoreCase)))
            {
                string Val(string name) =>
                    (string)child.Attribute(name) ?? child.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value;

                var refId = Val("ReferenceId");
                var kiId = Val("AssociateWithKnowledgeItemId");
                if (string.IsNullOrEmpty(refId) && string.IsNullOrEmpty(kiId)) continue;
                entriesArr.Add(new JObject
                {
                    ["ReferenceId"] = refId,
                    ["AssociateWithKnowledgeItemId"] = kiId,
                    ["PageRange"] = Val("PageRange"),
                    ["Prefix"] = Val("Prefix"),
                    ["Suffix"] = Val("Suffix"),
                });
            }
            if (string.IsNullOrEmpty(id) && entriesArr.Count == 0) return null;
            return new JObject
            {
                ["Id"] = id,
                ["Entries"] = entriesArr,
            };
        }

        private static void IndexPlaceholderObject(JObject obj, Dictionary<string, JObject> map)
        {
            if (obj == null) return;
            var id = (string)obj["Id"] ?? (string)obj["id"] ?? (string)obj["BookmarkId"];
            if (!string.IsNullOrEmpty(id))
                map[id] = obj;
        }

        private static void ScanPart(
            XDocument doc,
            string location,
            Dictionary<string, JObject> customPayloads,
            JArray citations,
            List<string> warnings,
            HashSet<string> placeholderIds,
            ref bool hasBib,
            ref bool hasSectionBib)
        {
            string currentHeading = null;
            var paraIndex = 0;

            foreach (var p in doc.Descendants(W + "p"))
            {
                paraIndex++;
                var styleVal = (string)p.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val");
                var outlineLvl = (string)p.Element(W + "pPr")?.Element(W + "outlineLvl")?.Attribute(W + "val");
                var snippet = CleanText(ParagraphText(p));

                if (IsHeading(styleVal, outlineLvl) && !string.IsNullOrWhiteSpace(snippet))
                    currentHeading = snippet.Length > 120 ? snippet.Substring(0, 120) : snippet;

                var trimmedSnippet = snippet.Length > 240 ? snippet.Substring(0, 240) + "..." : snippet;
                var seenInPara = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // 1) Content Controls (<w:sdt>)
                foreach (var sdt in p.Descendants(W + "sdt"))
                {
                    var tag = (string)sdt.Element(W + "sdtPr")?.Element(W + "tag")?.Attribute(W + "val") ?? "";
                    if (string.Equals(tag, "CitaviBibliography", StringComparison.OrdinalIgnoreCase))
                    {
                        hasBib = true;
                        continue;
                    }
                    if (string.Equals(tag, "CitaviSectionBibliography", StringComparison.OrdinalIgnoreCase))
                    {
                        hasSectionBib = true;
                        continue;
                    }
                    if (!tag.StartsWith("CitaviPlaceholder#", StringComparison.OrdinalIgnoreCase)) continue;

                    var phId = tag.Substring("CitaviPlaceholder#".Length);
                    placeholderIds.Add(phId);

                    var displayText = CleanText(string.Concat(
                        sdt.Element(W + "sdtContent")?.Descendants(W + "t").Select(t => t.Value) ?? Enumerable.Empty<string>()));

                    JObject payload = null;
                    var embeddedFields = ExtractCitaviFields(sdt.Element(W + "sdtContent") ?? sdt);
                    if (embeddedFields.Count > 0)
                    {
                        payload = embeddedFields[0].Payload;
                        if (string.IsNullOrWhiteSpace(displayText)) displayText = embeddedFields[0].DisplayText;
                    }
                    if (payload == null && customPayloads.TryGetValue(phId, out var fromCustom))
                        payload = fromCustom;

                    seenInPara.Add(phId);
                    AddPayloadEntries(citations, warnings, phId, payload, displayText, location, paraIndex, currentHeading, trimmedSnippet);
                }

                // 2) Legacy / field-based Citavi placeholders outside SDTs (or without SDT tag)
                foreach (var field in ExtractCitaviFields(p))
                {
                    if (field.IsSectionBibliography)
                    {
                        hasSectionBib = true;
                        continue;
                    }
                    var payloadId = (string)field.Payload?["Id"] ?? (string)field.Payload?["id"] ?? "";
                    if (!string.IsNullOrEmpty(payloadId) && seenInPara.Contains(payloadId))
                        continue;
                    if (!string.IsNullOrEmpty(payloadId))
                    {
                        placeholderIds.Add(payloadId);
                        seenInPara.Add(payloadId);
                    }
                    AddPayloadEntries(citations, warnings, payloadId, field.Payload, field.DisplayText, location, paraIndex, currentHeading, trimmedSnippet);
                }
            }
        }

        private static List<(JObject Payload, string DisplayText, bool IsSectionBibliography)> ExtractCitaviFields(XElement container)
        {
            var results = new List<(JObject, string, bool)>();
            if (container == null) return results;

            foreach (var simple in container.Descendants(W + "fldSimple"))
            {
                var instr = ((string)simple.Attribute(W + "instr") ?? "").Trim();
                var disp = CleanText(string.Concat(simple.Descendants(W + "t").Select(t => t.Value)));
                TryCollectField(instr, disp, results);
            }

            var stack = new Stack<FieldState>();
            foreach (var el in container.Descendants())
            {
                if (el.Name == W + "fldChar")
                {
                    var kind = (string)el.Attribute(W + "fldCharType");
                    if (string.Equals(kind, "begin", StringComparison.OrdinalIgnoreCase))
                    {
                        stack.Push(new FieldState());
                    }
                    else if (string.Equals(kind, "separate", StringComparison.OrdinalIgnoreCase) && stack.Count > 0)
                    {
                        stack.Peek().InResult = true;
                    }
                    else if (string.Equals(kind, "end", StringComparison.OrdinalIgnoreCase) && stack.Count > 0)
                    {
                        var finished = stack.Pop();
                        TryCollectField(finished.Instr.ToString().Trim(), CleanText(finished.Display.ToString()), results);
                    }
                }
                else if (el.Name == W + "instrText" && stack.Count > 0 && !stack.Peek().InResult)
                {
                    stack.Peek().Instr.Append(el.Value);
                }
                else if (el.Name == W + "t" && stack.Count > 0 && stack.Peek().InResult)
                {
                    stack.Peek().Display.Append(el.Value);
                }
            }

            return results;
        }

        private static void TryCollectField(string instr, string displayText, List<(JObject, string, bool)> results)
        {
            if (instr.StartsWith("ADDIN CitaviSectionBibliography", StringComparison.OrdinalIgnoreCase))
            {
                results.Add((null, displayText, true));
                return;
            }
            if (!instr.StartsWith("ADDIN CitaviPlaceholder", StringComparison.OrdinalIgnoreCase))
                return;

            var rawPayload = instr.Substring("ADDIN CitaviPlaceholder".Length).Trim();
            TryParsePlaceholderToken(rawPayload, out var payload);
            results.Add((payload, displayText, false));
        }

        private static bool TryParsePlaceholderToken(string raw, out JObject obj)
        {
            obj = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            if (!raw.StartsWith("{", StringComparison.Ordinal) && !raw.StartsWith("[", StringComparison.Ordinal))
            {
                try
                {
                    raw = Encoding.UTF8.GetString(Convert.FromBase64String(raw));
                }
                catch
                {
                    return false;
                }
            }

            try
            {
                var token = JToken.Parse(raw);
                if (token is JObject o)
                {
                    obj = o;
                    return true;
                }
                if (token is JArray a)
                {
                    obj = new JObject { ["Entries"] = a };
                    return true;
                }
            }
            catch
            {
                // Non-JSON custom XML text node.
            }
            return false;
        }

        private static void AddPayloadEntries(
            JArray citations,
            List<string> warnings,
            string placeholderId,
            JObject payload,
            string displayText,
            string location,
            int paraIndex,
            string heading,
            string snippet)
        {
            var entries = payload?["Entries"] as JArray ?? payload?["entries"] as JArray;
            if (entries == null || entries.Count == 0)
            {
                if (!string.IsNullOrEmpty(placeholderId))
                {
                    warnings.Add($"Placeholder '{placeholderId}' in {location} (paragraph {paraIndex}) has no embedded reference metadata.");
                    citations.Add(new JObject
                    {
                        ["placeholderId"] = placeholderId,
                        ["referenceId"] = JValue.CreateNull(),
                        ["knowledgeItemId"] = JValue.CreateNull(),
                        ["displayText"] = displayText,
                        ["location"] = location,
                        ["paragraphIndex"] = paraIndex,
                        ["heading"] = heading == null ? JValue.CreateNull() : (JToken)heading,
                        ["paragraphSnippet"] = snippet,
                    });
                }
                return;
            }

            foreach (var entry in entries.OfType<JObject>())
            {
                var refId = (string)(entry["ReferenceId"] ?? entry["referenceId"]);
                var kiId = (string)(entry["AssociateWithKnowledgeItemId"] ?? entry["KnowledgeItemId"] ?? entry["knowledgeItemId"]);
                var pageRange = entry["PageRange"]?["OriginalString"]?.ToString()
                                ?? (string)entry["PageRange"]
                                ?? (string)entry["pageRange"];

                var row = new JObject
                {
                    ["placeholderId"] = string.IsNullOrEmpty(placeholderId) ? JValue.CreateNull() : (JToken)placeholderId,
                    ["referenceId"] = string.IsNullOrEmpty(refId) ? JValue.CreateNull() : (JToken)refId,
                    ["knowledgeItemId"] = string.IsNullOrEmpty(kiId) || Guid.Empty.ToString() == kiId ? JValue.CreateNull() : (JToken)kiId,
                    ["displayText"] = displayText,
                    ["location"] = location,
                    ["paragraphIndex"] = paraIndex,
                    ["heading"] = heading == null ? JValue.CreateNull() : (JToken)heading,
                    ["paragraphSnippet"] = snippet,
                };

                if (!string.IsNullOrWhiteSpace(pageRange)) row["pageRange"] = pageRange;
                var prefix = (string)(entry["Prefix"] ?? entry["prefix"]);
                var suffix = (string)(entry["Suffix"] ?? entry["suffix"]);
                if (!string.IsNullOrWhiteSpace(prefix)) row["prefix"] = prefix;
                if (!string.IsNullOrWhiteSpace(suffix)) row["suffix"] = suffix;
                if ((bool?)(entry["YearOnly"] ?? entry["yearOnly"]) == true) row["yearOnly"] = true;
                if ((bool?)(entry["PersonOnly"] ?? entry["personOnly"]) == true) row["personOnly"] = true;
                if ((bool?)(entry["BibOnly"] ?? entry["bibOnly"]) == true) row["bibOnly"] = true;
                if ((bool?)(entry["NoBib"] ?? entry["noBib"]) == true) row["noBib"] = true;

                citations.Add(row);
            }
        }

        private static bool IsHeading(string styleVal, string outlineLvl)
        {
            if (!string.IsNullOrEmpty(styleVal) && HeadingStyleRegex.IsMatch(styleVal))
                return true;
            return !string.IsNullOrEmpty(outlineLvl) && int.TryParse(outlineLvl, out var lvl) && lvl >= 0 && lvl <= 8;
        }

        private static string ParagraphText(XElement p)
        {
            var sb = new StringBuilder();
            foreach (var el in p.Descendants())
            {
                if (el.Name == W + "t" && !el.Ancestors(W + "instrText").Any())
                    sb.Append(el.Value);
                else if (el.Name == W + "tab")
                    sb.Append(' ');
            }
            return sb.ToString();
        }

        private static string CleanText(string text) =>
            string.IsNullOrWhiteSpace(text) ? "" : Regex.Replace(text, @"\s+", " ").Trim();

        private static XDocument LoadXml(ZipArchive zip, string entryName)
        {
            var entry = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, entryName, StringComparison.OrdinalIgnoreCase));
            if (entry == null) return null;
            using (var stream = entry.Open())
                return XDocument.Load(stream);
        }
    }
}
