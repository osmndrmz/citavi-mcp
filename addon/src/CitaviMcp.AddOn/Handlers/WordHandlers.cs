using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Handlers
{
    /// <summary>
    /// Integrates Citavi's official WordAddInBridge (Named Pipe to Citavi Word Add-In)
    /// and late-bound Microsoft Word COM automation without external COM/Office NuGet packages.
    /// </summary>
    internal static class WordHandlers
    {
        private const int WdActiveEndAdjustedPageNumber = 3;
        private const int WdOutlineLevelBodyText = 10;
        private const int WdCollapseEnd = 0;

        public static void Register(RpcDispatcher d)
        {
            d.Read("word.status", "Citavi Word Add-In and active Microsoft Word status.", (ctx, p) =>
            {
                var running = IsWordAddInRunning();
                var assigned = IsProjectAssigned(ctx.Project);
                var pubRefs = GetBridgeGuidList("PublicationReferences");
                var pubKis = GetBridgeGuidList("PublicationKnowledgeItems");
                var connId = Cv.GetString(Cv.Get(ctx.Project, "DesktopProjectConfiguration"), "ConnectionIdentifier");

                var wordInfo = TryReadLiveWordInfo();

                return new
                {
                    wordAddInRunning = running,
                    projectAssigned = assigned,
                    activeProject = Cv.GetString(ctx.Project, "Name"),
                    projectConnectionIdentifier = connId,
                    publicationReferenceCount = pubRefs.Count,
                    publicationKnowledgeItemCount = pubKis.Count,
                    wordOpen = wordInfo.WordOpen,
                    wordVersion = wordInfo.WordVersion,
                    documentName = wordInfo.DocumentName,
                    documentPath = wordInfo.DocumentPath,
                };
            });

            d.Read("word.citedItems", "References and knowledge items cited in the active Word document.", (ctx, p) =>
            {
                var includeUncited = P.Bool(p, "includeUncited", false);
                var catFilter = P.Str(p, "categoryPath");
                var limit = P.Int(p, "limit", 200);

                var pubRefIds = GetBridgeGuidList("PublicationReferences");
                var pubKiIds = GetBridgeGuidList("PublicationKnowledgeItems");

                var refById = new Dictionary<Guid, object>();
                foreach (var r in ctx.References)
                {
                    if (Cv.Get(r, "Id") is Guid g) refById[g] = r;
                }

                var kiById = new Dictionary<Guid, object>();
                foreach (var k in ctx.AllKnowledgeItems)
                {
                    if (Cv.Get(k, "Id") is Guid g) kiById[g] = k;
                }

                var citedRefs = new List<object>();
                var unresolvedRefIds = new List<string>();
                foreach (var id in pubRefIds.Distinct())
                {
                    if (refById.TryGetValue(id, out var r))
                        citedRefs.Add(Serializer.ReferenceSummary(r));
                    else
                        unresolvedRefIds.Add(id.ToString());
                }

                var citedKis = new List<object>();
                var unresolvedKiIds = new List<string>();
                foreach (var id in pubKiIds.Distinct())
                {
                    if (kiById.TryGetValue(id, out var k))
                        citedKis.Add(Serializer.KnowledgeItem(k));
                    else
                        unresolvedKiIds.Add(id.ToString());
                }

                List<object> uncitedRefs = null;
                List<object> uncitedKis = null;
                if (includeUncited)
                {
                    var citedRefSet = new HashSet<Guid>(pubRefIds);
                    var citedKiSet = new HashSet<Guid>(pubKiIds);

                    bool MatchesCategory(object entity)
                    {
                        if (string.IsNullOrEmpty(catFilter)) return true;
                        var cats = Cv.Items(Cv.Get(entity, "Categories")).Select(c => string.Join(" > ", CitaviContext.CategoryPath(c)));
                        return cats.Any(c =>
                            string.Equals(c, catFilter, StringComparison.OrdinalIgnoreCase) ||
                            c.StartsWith(catFilter + " > ", StringComparison.OrdinalIgnoreCase));
                    }

                    uncitedRefs = refById
                        .Where(kv => !citedRefSet.Contains(kv.Key) && MatchesCategory(kv.Value))
                        .Take(limit)
                        .Select(kv => (object)Serializer.ReferenceSummary(kv.Value))
                        .ToList();

                    uncitedKis = kiById
                        .Where(kv => !citedKiSet.Contains(kv.Key) && MatchesCategory(kv.Value))
                        .Take(limit)
                        .Select(kv => (object)Serializer.KnowledgeItem(kv.Value))
                        .ToList();
                }

                return new
                {
                    wordAddInRunning = IsWordAddInRunning(),
                    projectAssigned = IsProjectAssigned(ctx.Project),
                    citedReferenceCount = citedRefs.Count,
                    citedReferences = citedRefs,
                    citedKnowledgeItemCount = citedKis.Count,
                    citedKnowledgeItems = citedKis,
                    unresolvedReferenceIds = unresolvedRefIds,
                    unresolvedKnowledgeItemIds = unresolvedKiIds,
                    uncitedReferences = uncitedRefs,
                    uncitedKnowledgeItems = uncitedKis,
                };
            });

            d.Write("word.insert", "Inserts references, knowledge items, or categories via Citavi WordAddInBridge.", (ctx, p) =>
            {
                var ids = CollectEntityGuids(ctx, p);
                if (ids.Count == 0)
                    throw new BridgeException("bad_request", "Provide at least one ID in referenceIds, knowledgeItemIds, or categoryIds.");

                var asFootnote = P.Bool(p, "asFootnote", false);
                var includeSubheading = P.Bool(p, "includeSubheading", false);
                var overriding = P.Str(p, "overridingPlaceholders");

                InsertViaWordBridge(ctx, ids, overriding, asFootnote, includeSubheading);

                return new
                {
                    insertedCount = ids.Count,
                    entityIds = ids.Select(g => g.ToString()).ToList(),
                    asFootnote,
                    includeSubheading,
                    projectAssigned = IsProjectAssigned(ctx.Project),
                };
            });

            d.Read("word.bibliography", "Returns bibliography details reported by Citavi WordAddInBridge.", (ctx, p) =>
            {
                var bridge = RequireWordAddInBridgeType();
                var m = bridge.GetMethod("GetBibliographyDetails", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                        ?? throw new BridgeException("api_mismatch", "WordAddInBridge.GetBibliographyDetails not found.", 500);

                var details = m.Invoke(null, new[] { ctx.Project });
                if (details == null)
                    return new { citationStyleName = (string)null, citationSystem = (string)null, bibliographies = new object[0] };

                return new
                {
                    wordAddInRunning = IsWordAddInRunning(),
                    projectAssigned = IsProjectAssigned(ctx.Project),
                    citationStyleName = ReadMember(details, "CitationStyleName")?.ToString(),
                    citationSystem = ReadMember(details, "CitationSystem")?.ToString(),
                    bibliographies = SerializeObjectList(ReadMember(details, "Bibliographies")),
                };
            });

            d.Read("word.getSelection", "Reads active Word selection, enclosing paragraph, nearest heading, and Citavi citations.", (ctx, p) =>
            {
                var wordApp = RequireWordApp();
                dynamic doc = ActiveDoc(wordApp);
                dynamic sel = wordApp.Selection;

                string docName = doc.Name;
                string docPath = SafeComString(() => (string)doc.FullName);
                string selText = CleanWordText(SafeComString(() => (string)sel.Text));
                int page = SafeComInt(() => (int)sel.Information[WdActiveEndAdjustedPageNumber]);
                string storyType = SafeComString(() => sel.StoryType.ToString());

                string paraText = null;
                var paraPlaceholders = new List<object>();
                (string Heading, int Level) headingInfo = (null, 0);

                try
                {
                    dynamic firstPara = sel.Paragraphs[1];
                    paraText = CleanWordText((string)firstPara.Range.Text);
                    paraPlaceholders = InspectRangePlaceholders(firstPara.Range);
                    headingInfo = FindPrecedingHeading(firstPara);
                }
                catch
                {
                    // Selection may span a non-paragraph story or empty object.
                }

                return new
                {
                    documentName = docName,
                    documentPath = docPath,
                    pageNumber = page > 0 ? (int?)page : null,
                    storyType,
                    selectionText = selText,
                    paragraphText = paraText,
                    heading = headingInfo.Heading,
                    headingLevel = headingInfo.Level > 0 ? (int?)headingInfo.Level : null,
                    citationsInParagraph = paraPlaceholders,
                };
            });

            d.Read("word.getOutline", "Extracts heading outline and citation counts from the open Word document.", (ctx, p) =>
            {
                var maxParagraphs = P.Int(p, "maxParagraphs", 2500);
                var wordApp = RequireWordApp();
                dynamic doc = ActiveDoc(wordApp);

                string docName = doc.Name;
                string docPath = SafeComString(() => (string)doc.FullName);

                var sections = new List<Dictionary<string, object>>();
                Dictionary<string, object> current = new Dictionary<string, object>
                {
                    ["heading"] = "(Document start)",
                    ["level"] = 0,
                    ["page"] = 1,
                    ["paragraphCount"] = 0,
                    ["citationCount"] = 0,
                };
                sections.Add(current);

                var totalParagraphs = 0;
                var totalHeadings = 0;
                var totalCitations = 0;
                var truncated = false;

                dynamic paragraphs = doc.Paragraphs;
                var count = (int)paragraphs.Count;
                for (var i = 1; i <= count; i++)
                {
                    if (totalParagraphs >= maxParagraphs)
                    {
                        truncated = true;
                        break;
                    }
                    totalParagraphs++;

                    dynamic para = paragraphs[i];
                    var level = SafeComInt(() => (int)para.OutlineLevel);
                    if (level >= 1 && level < WdOutlineLevelBodyText)
                    {
                        totalHeadings++;
                        var headingText = CleanWordText(SafeComString(() => (string)para.Range.Text));
                        var pageNum = SafeComInt(() => (int)para.Range.Information[WdActiveEndAdjustedPageNumber]);
                        current = new Dictionary<string, object>
                        {
                            ["heading"] = headingText,
                            ["level"] = level,
                            ["page"] = pageNum > 0 ? (object)pageNum : null,
                            ["paragraphCount"] = 0,
                            ["citationCount"] = 0,
                        };
                        sections.Add(current);
                    }
                    else
                    {
                        current["paragraphCount"] = (int)current["paragraphCount"] + 1;
                    }

                    var phCount = CountRangePlaceholders(para.Range);
                    if (phCount > 0)
                    {
                        current["citationCount"] = (int)current["citationCount"] + phCount;
                        totalCitations += phCount;
                    }
                }

                // Drop empty initial "(Document start)" bucket if document starts cleanly with a heading and no preamble citations.
                if (sections.Count > 1 &&
                    (int)sections[0]["level"] == 0 &&
                    (int)sections[0]["paragraphCount"] == 0 &&
                    (int)sections[0]["citationCount"] == 0)
                {
                    sections.RemoveAt(0);
                }

                return new
                {
                    documentName = docName,
                    documentPath = docPath,
                    totalParagraphsScanned = totalParagraphs,
                    totalParagraphsInDocument = count,
                    totalHeadings,
                    totalCitations,
                    truncated,
                    sections,
                };
            });

            d.Write("word.insertText", "Inserts text at the Word cursor and optionally inserts Citavi citations after it.", (ctx, p) =>
            {
                var text = P.StrRaw(p, "text") ?? "";
                var asFootnote = P.Bool(p, "asFootnote", false);
                var addSpace = P.Bool(p, "addSpaceBeforeCitation", true);
                var ids = CollectEntityGuids(ctx, p);

                if (string.IsNullOrEmpty(text) && ids.Count == 0)
                    throw new BridgeException("bad_request", "Provide 'text' and/or entity IDs to insert.");

                var wordApp = RequireWordApp();
                dynamic doc = ActiveDoc(wordApp);
                dynamic sel = wordApp.Selection;

                // Collapse selection to end so highlighted user text is never overwritten.
                sel.Collapse(WdCollapseEnd);

                if (!string.IsNullOrEmpty(text))
                    sel.TypeText(text);

                var citationInserted = false;
                if (ids.Count > 0)
                {
                    if (!IsWordAddInRunning())
                        throw new BridgeException("word_addin_not_running", "Citavi Word Add-In is not running or connected to Word.", 409);

                    if (addSpace && !string.IsNullOrEmpty(text) && !char.IsWhiteSpace(text[text.Length - 1]))
                        sel.TypeText(" ");

                    InsertViaWordBridge(ctx, ids, null, asFootnote, false);
                    citationInserted = true;
                }

                return new
                {
                    documentName = (string)doc.Name,
                    insertedChars = text.Length,
                    trackRevisions = SafeComBool(() => (bool)doc.TrackRevisions),
                    citationInserted,
                    entityIds = ids.Select(g => g.ToString()).ToList(),
                };
            });
        }

        // ---- Citavi WordAddInBridge reflection helpers -------------------------------------------

        private static Type RequireWordAddInBridgeType() =>
            Cv.FindType("SwissAcademic.Citavi.Shell.WordAddInBridge")
            ?? throw new BridgeException("api_mismatch", "WordAddInBridge is not available in this Citavi version.", 500);

        private static bool IsWordAddInRunning()
        {
            var bridge = Cv.FindType("SwissAcademic.Citavi.Shell.WordAddInBridge");
            if (bridge == null) return false;
            var prop = bridge.GetProperty("WordAddInRunning", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return prop != null && prop.GetValue(null, null) is bool b && b;
        }

        private static bool IsProjectAssigned(object project)
        {
            if (project == null) return false;
            var bridge = Cv.FindType("SwissAcademic.Citavi.Shell.WordAddInBridge");
            var m = bridge?.GetMethod("IsProjectAssigned", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return m != null && m.Invoke(null, new[] { project }) is bool b && b;
        }

        private static List<Guid> GetBridgeGuidList(string propertyName)
        {
            var result = new List<Guid>();
            var bridge = Cv.FindType("SwissAcademic.Citavi.Shell.WordAddInBridge");
            var prop = bridge?.GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (prop?.GetValue(null, null) is IEnumerable items)
            {
                foreach (var item in items)
                {
                    if (item is Guid g) result.Add(g);
                }
            }
            return result;
        }

        private static List<Guid> CollectEntityGuids(CitaviContext ctx, JObject p)
        {
            var ids = new List<Guid>();
            foreach (var raw in P.StrList(p, "referenceIds"))
                ids.Add((Guid)Cv.Get(ctx.Reference(raw), "Id"));
            foreach (var raw in P.StrList(p, "knowledgeItemIds"))
                ids.Add((Guid)Cv.Get(ctx.KnowledgeItem(raw), "Id"));
            foreach (var raw in P.StrList(p, "categoryIds"))
            {
                if (!Guid.TryParse(raw, out var catGuid))
                    throw new BridgeException("bad_request", $"categoryId '{raw}' must be a GUID.");
                ids.Add(catGuid);
            }
            return ids.Distinct().ToList();
        }

        private static void InsertViaWordBridge(
            CitaviContext ctx,
            List<Guid> entityIds,
            string overridingPlaceholders,
            bool asFootnote,
            bool includeSubheading)
        {
            var bridge = RequireWordAddInBridgeType();
            if (!IsWordAddInRunning())
                throw new BridgeException("word_addin_not_running", "Citavi Word Add-In is not running. Open Microsoft Word with Citavi Word Add-In enabled.", 409);

            var interopAsm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, "SwissAcademic.Citavi.WordAddIn.Interop", StringComparison.OrdinalIgnoreCase));

            if (interopAsm == null)
            {
                var binDir = Path.GetDirectoryName(typeof(SwissAcademic.Citavi.Shell.MainForm).Assembly.Location) ?? "";
                var interopPath = Path.Combine(binDir, "SwissAcademic.Citavi.WordAddIn.Interop.dll");
                if (File.Exists(interopPath))
                    interopAsm = Assembly.LoadFrom(interopPath);
            }

            var argsType = interopAsm?.GetType("SwissAcademic.Citavi.WordAddIn.Interop.InsertCitaviEntityEventsArgs", false)
                           ?? throw new BridgeException("api_mismatch", "InsertCitaviEntityEventsArgs type not found.", 500);

            var connId = Cv.GetString(Cv.Get(ctx.Project, "DesktopProjectConfiguration"), "ConnectionIdentifier") ?? "";
            var args = Activator.CreateInstance(argsType, new object[]
            {
                entityIds,
                overridingPlaceholders ?? "",
                asFootnote,
                includeSubheading,
                connId,
            });

            var insertMethod = bridge.GetMethod("InsertCitaviEntites", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                               ?? bridge.GetMethod("InsertCitaviEntities", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                               ?? throw new BridgeException("api_mismatch", "WordAddInBridge.InsertCitaviEntites method not found.", 500);

            insertMethod.Invoke(null, new[] { args });
        }

        private static object ReadMember(object target, string name)
        {
            if (target == null) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var t = target.GetType();
            var p = t.GetProperty(name, flags);
            if (p != null) return p.GetValue(target, null);
            var f = t.GetField(name, flags);
            return f?.GetValue(target);
        }

        private static List<object> SerializeObjectList(object value)
        {
            var list = new List<object>();
            if (!(value is IEnumerable items)) return list;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            foreach (var item in items)
            {
                if (item == null) continue;
                var obj = new Dictionary<string, object>();
                foreach (var prop in item.GetType().GetProperties(flags))
                {
                    if (prop.GetIndexParameters().Length > 0) continue;
                    try
                    {
                        var val = prop.GetValue(item, null);
                        if (val == null || val is string || val.GetType().IsPrimitive)
                            obj[prop.Name] = val;
                        else
                            obj[prop.Name] = val.ToString();
                    }
                    catch
                    {
                        // Skip inaccessible COM/lazy properties.
                    }
                }
                foreach (var field in item.GetType().GetFields(flags))
                {
                    var val = field.GetValue(item);
                    obj[field.Name] = val == null || val is string || val.GetType().IsPrimitive ? val : val.ToString();
                }
                list.Add(obj);
            }
            return list;
        }

        // ---- Word COM late-binding helpers -------------------------------------------------------

        private static dynamic TryGetWordApp()
        {
            try
            {
                return Marshal.GetActiveObject("Word.Application");
            }
            catch
            {
                return null;
            }
        }

        private static dynamic RequireWordApp() =>
            TryGetWordApp()
            ?? throw new BridgeException("word_not_running", "Microsoft Word is not running.", 409);

        private static dynamic ActiveDoc(dynamic wordApp)
        {
            int docsCount;
            try { docsCount = (int)wordApp.Documents.Count; }
            catch (COMException ex)
            {
                throw new BridgeException("word_busy", "Microsoft Word is busy or has a dialog open: " + ex.Message, 409);
            }
            if (docsCount == 0)
                throw new BridgeException("no_document", "No Word document is currently open.", 409);
            return wordApp.ActiveDocument;
        }

        private static (bool WordOpen, string WordVersion, string DocumentName, string DocumentPath) TryReadLiveWordInfo()
        {
            var app = TryGetWordApp();
            if (app == null) return (false, null, null, null);
            var ver = SafeComString(() => (string)app.Version);
            var docName = (string)null;
            var docPath = (string)null;
            try
            {
                if ((int)app.Documents.Count > 0)
                {
                    dynamic doc = app.ActiveDocument;
                    docName = SafeComString(() => (string)doc.Name);
                    docPath = SafeComString(() => (string)doc.FullName);
                }
            }
            catch
            {
                // Ignore transient COM errors if Word is closing or showing a modal dialog.
            }
            return (true, ver, docName, docPath);
        }

        private static (string Heading, int Level) FindPrecedingHeading(dynamic startPara)
        {
            dynamic current = startPara;
            for (var i = 0; i < 500 && current != null; i++)
            {
                var level = SafeComInt(() => (int)current.OutlineLevel);
                if (level >= 1 && level < WdOutlineLevelBodyText)
                {
                    var text = CleanWordText(SafeComString(() => (string)current.Range.Text));
                    if (!string.IsNullOrEmpty(text)) return (text, level);
                }
                try { current = current.Previous(); }
                catch { break; }
            }
            return (null, 0);
        }

        private static int CountRangePlaceholders(dynamic range)
        {
            var count = 0;
            try
            {
                dynamic ccs = range.ContentControls;
                var ccTotal = (int)ccs.Count;
                for (var i = 1; i <= ccTotal; i++)
                {
                    var tag = SafeComString(() => (string)ccs[i].Tag) ?? "";
                    if (tag.StartsWith("CitaviPlaceholder#", StringComparison.OrdinalIgnoreCase)) count++;
                }
            }
            catch { /* ignore */ }

            if (count > 0) return count;

            try
            {
                dynamic fields = range.Fields;
                var fTotal = (int)fields.Count;
                for (var i = 1; i <= fTotal; i++)
                {
                    var code = SafeComString(() => (string)fields[i].Code.Text) ?? "";
                    if (code.TrimStart().StartsWith("ADDIN CitaviPlaceholder", StringComparison.OrdinalIgnoreCase)) count++;
                }
            }
            catch { /* ignore */ }

            return count;
        }

        private static List<object> InspectRangePlaceholders(dynamic range)
        {
            var items = new List<object>();
            try
            {
                dynamic ccs = range.ContentControls;
                var ccTotal = (int)ccs.Count;
                for (var i = 1; i <= ccTotal; i++)
                {
                    dynamic cc = ccs[i];
                    var tag = SafeComString(() => (string)cc.Tag) ?? "";
                    if (!tag.StartsWith("CitaviPlaceholder#", StringComparison.OrdinalIgnoreCase)) continue;
                    items.Add(new
                    {
                        placeholderId = tag.Substring("CitaviPlaceholder#".Length),
                        displayText = CleanWordText(SafeComString(() => (string)cc.Range.Text)),
                        kind = "contentControl",
                    });
                }
            }
            catch { /* ignore */ }

            try
            {
                dynamic fields = range.Fields;
                var fTotal = (int)fields.Count;
                for (var i = 1; i <= fTotal; i++)
                {
                    dynamic f = fields[i];
                    var code = (SafeComString(() => (string)f.Code.Text) ?? "").TrimStart();
                    if (!code.StartsWith("ADDIN CitaviPlaceholder", StringComparison.OrdinalIgnoreCase)) continue;
                    items.Add(new
                    {
                        placeholderId = (string)null,
                        displayText = CleanWordText(SafeComString(() => (string)f.Result.Text)),
                        kind = "field",
                    });
                }
            }
            catch { /* ignore */ }

            return items;
        }

        private static string SafeComString(Func<string> getter)
        {
            try { return getter(); }
            catch { return null; }
        }

        private static int SafeComInt(Func<int> getter)
        {
            try { return getter(); }
            catch { return 0; }
        }

        private static bool SafeComBool(Func<bool> getter)
        {
            try { return getter(); }
            catch { return false; }
        }

        private static string CleanWordText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace('\r', ' ').Replace('\a', ' ').Replace('\v', ' ');
            return Regex.Replace(text, @"\s+", " ").Trim();
        }
    }
}
