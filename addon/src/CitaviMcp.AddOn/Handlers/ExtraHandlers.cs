using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using CitaviMcp.AddOn.Fulltext;
using CitaviMcp.AddOn.Mcp.Logic;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Handlers
{
    /// <summary>
    /// Parent references, attachment removal and renaming, project backup, formatted references
    /// and import of PDF markup made in other programs.
    /// </summary>
    internal static class ExtraHandlers
    {
        private const BindingFlags Inst = BindingFlags.Public | BindingFlags.Instance;
        private const int BackupGenerations = 10;

        public static void Register(RpcDispatcher d)
        {
            RegisterParent(d);
            RegisterAttachments(d);
            RegisterBackup(d);
            RegisterRender(d);
            RegisterAnnotationImport(d);
        }

        // ---- Parent reference ----------------------------------------------------------------

        private static void RegisterParent(RpcDispatcher d)
        {
            d.Write("references.setParent",
                "Puts a contribution into its parent work (e.g. a chapter into its book). params: id, parentId (empty = detach)",
                (ctx, p) =>
                {
                    var child = ctx.Reference(P.Req(p, "id"));
                    var property = child.GetType().GetProperty("ParentReference", Inst)
                                   ?? throw new BridgeException("api_mismatch", "Reference.ParentReference not found.", 500);
                    var parentId = P.Str(p, "parentId");
                    var parent = string.IsNullOrWhiteSpace(parentId) ? null : ctx.Reference(parentId);
                    var previous = property.GetValue(child, null);

                    if (parent != null)
                    {
                        for (var r = parent; r != null; r = Cv.Get(r, "ParentReference"))
                            if (ReferenceEquals(r, child))
                                throw new BridgeException("bad_request", "A reference cannot be its own parent.");

                        var childType = Cv.Get(child, "ReferenceType");
                        var allowed = Cv.Items(Cv.Call(childType, "GetAllowedParents")).ToList();
                        var parentType = Cv.Get(parent, "ReferenceType");
                        if (!allowed.Any(t => Equals(t, parentType)))
                            throw new BridgeException("bad_request",
                                allowed.Count == 0
                                    ? $"A {Serializer.ReferenceTypeKey(childType)} cannot have a parent work. Change its type first (e.g. Contribution) with citavi_update_reference."
                                    : $"A {Serializer.ReferenceTypeKey(childType)} cannot be part of a {Serializer.ReferenceTypeKey(parentType)}. " +
                                      "Allowed parent types: " + string.Join(", ", allowed.Select(Serializer.ReferenceTypeKey)) + ".");
                    }

                    property.SetValue(child, parent, null);
                    return new
                    {
                        reference = Serializer.ReferenceSummary(child),
                        parent = parent == null ? null : Serializer.ReferenceSummary(parent),
                        previousParent = previous == null ? null : Serializer.ReferenceSummary(previous),
                    };
                });
        }

        // ---- Attachments ---------------------------------------------------------------------

        private static void RegisterAttachments(RpcDispatcher d)
        {
            d.Write("attachments.remove",
                "Removes an attachment from a reference. params: referenceId, locationId, confirm=true",
                (ctx, p) =>
                {
                    var info = FindAttachment(ctx, p);
                    var removed = info.ToJson();
                    if (!P.Bool(p, "confirm", false))
                        throw new BridgeException("confirm_required",
                            $"Removing '{info.FileName}' (storage: {info.Storage}) also removes its PDF highlights, and Citavi may delete a copied file. " +
                            "Repeat the call with confirm=true after the user agreed.", 409);

                    var locations = Cv.Get(info.Reference, "Locations");
                    Cv.RemoveFrom(locations, info.Location);
                    if (Cv.Contains(locations, info.Location))
                        throw new BridgeException("api_mismatch", "Citavi did not remove the attachment.", 500);
                    return new
                    {
                        removed,
                        fileStillOnDisk = info.LocalPath != null && File.Exists(info.LocalPath),
                    };
                });

            d.Write("attachments.rename",
                "Renames the file of an attachment (the file on disk is renamed too). params: referenceId, locationId, fileName",
                (ctx, p) =>
                {
                    var info = FindAttachment(ctx, p);
                    if (info.Storage == "url") throw new BridgeException("bad_request", "A web address cannot be renamed.");
                    if (info.Storage != "cloud" && !info.AvailableLocally)
                        throw new BridgeException("not_available", "The file is not on this computer: " + info.Address, 409);

                    string fileName;
                    try { fileName = PdfAnnotationText.AttachmentFileName(P.Req(p, "fileName"), info.FileName); }
                    catch (ArgumentException ex) { throw new BridgeException("bad_request", ex.Message); }

                    var address = Cv.Get(info.Location, "Address");
                    Cv.Call(address, "Rename", fileName, false);
                    var error = Cv.GetString(address, "ErrorMessage");
                    if (error != null) throw new BridgeException("citavi_error", error, 500);

                    return new
                    {
                        previousFileName = info.FileName,
                        attachment = Attachments.Describe(info.Location, info.Reference).ToJson(),
                    };
                });
        }

        private static AttachmentInfo FindAttachment(CitaviContext ctx, JObject p)
        {
            var reference = ctx.Reference(P.Req(p, "referenceId"));
            var locationId = P.Req(p, "locationId");
            return Attachments.ElectronicLocations(reference)
                       .Select(l => Attachments.Describe(l, reference))
                       .FirstOrDefault(i => string.Equals(i.LocationId, locationId, StringComparison.OrdinalIgnoreCase))
                   ?? throw new BridgeException("not_found", $"Attachment {locationId} not found on this reference.", 404);
        }

        // ---- Backup --------------------------------------------------------------------------

        private static void RegisterBackup(RpcDispatcher d)
        {
            d.Write("project.backup",
                "Creates a Citavi backup of the project (local projects). params: folder?",
                (ctx, p) =>
                {
                    if (ctx.IsCloud)
                        throw new BridgeException("not_supported", "Citavi creates no backup files for cloud projects.", 409);

                    // An own folder: Citavi deletes older generations in the target folder.
                    var folder = P.Str(p, "folder")
                                 ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "citavi-mcp backups");
                    Directory.CreateDirectory(folder);
                    var before = Snapshot(folder);

                    var backupType = Cv.RequireType("SwissAcademic.Citavi.Shell.Backup.CitaviBackup");
                    var task = Cv.CallStatic(backupType, "CreateBackupAsync", ctx.Project, folder, BackupGenerations) as Task;

                    return new Continuation(() =>
                    {
                        if (task != null && !task.Wait(TimeSpan.FromMinutes(5)))
                            throw new BridgeException("timeout", "Citavi did not finish the backup within 5 minutes.", 504);

                        var written = Snapshot(folder)
                            .Where(f => !before.TryGetValue(f.Key, out var old) || old != f.Value)
                            .Select(f => f.Key)
                            .ToList();
                        if (written.Count == 0)
                            throw new BridgeException("citavi_error",
                                $"Citavi wrote no backup file to {folder}. Backups may be disabled on this computer.", 500);

                        return new
                        {
                            files = written,
                            folder,
                            note = "The backup holds the project database, not the attached files. " +
                                   "To go back, open the backup file in Citavi (File menu).",
                        };
                    });
                });
        }

        private static Dictionary<string, DateTime> Snapshot(string folder) =>
            Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .ToDictionary(f => f, File.GetLastWriteTimeUtc, StringComparer.OrdinalIgnoreCase);

        // ---- Formatted references ------------------------------------------------------------

        private static void RegisterRender(RpcDispatcher d)
        {
            d.Read("references.render",
                "Formats references with the project's citation style. params: ids[] (1-50)",
                (ctx, p) =>
                {
                    var ids = P.StrList(p, "ids").ToList();
                    if (ids.Count == 0 || ids.Count > 50) throw new BridgeException("bad_request", "Pass 1 to 50 reference ids.");

                    var managerType = Cv.RequireType("SwissAcademic.Citavi.Citations.CitationManager");
                    var items = ids.Select(id =>
                    {
                        var reference = ctx.Reference(id);
                        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(reference.GetType()));
                        list.Add(reference);
                        var formatted = Cv.CallStatic(managerType, "ComposePreview", list) as string;
                        return new { id, shortTitle = Cv.GetString(reference, "ShortTitle"), text = PlainText(formatted) };
                    }).ToList();

                    return new { items };
                });
        }

        /// <summary>Citavi returns the preview as RTF or plain text.</summary>
        private static string PlainText(string text)
        {
            if (text == null || !text.StartsWith("{\\rtf", StringComparison.Ordinal)) return text?.Trim();
            using (var box = new RichTextBox())
            {
                box.Rtf = text;
                return box.Text.Trim();
            }
        }

        // ---- PDF markup from other programs --------------------------------------------------

        private sealed class Markup
        {
            public int Page;
            public string Kind;
            public string Comment;
            public string Text;
            public List<PageWord> Words;
            public List<double[]> Quads = new List<double[]>();
        }

        private static void RegisterAnnotationImport(RpcDispatcher d)
        {
            d.Write("pdf.importAnnotations",
                "Turns highlights made in other PDF programs into quotations. params: referenceId, locationId?, dryRun=true, " +
                "categories[], includeUncitable=false",
                (ctx, p) =>
                {
                    var info = PdfHandlers.ResolvePdf(ctx, P.Req(p, "referenceId"), P.Str(p, "locationId"));
                    var reference = ctx.Reference(P.Req(p, "referenceId"));
                    var known = new HashSet<string>(Cv.Items(Cv.Get(reference, "Quotations"))
                        .Select(k => PdfAnnotationText.DuplicateKey(Cv.GetString(k, "Text")))
                        .Where(k => k.Length > 0));
                    var dryRun = P.Bool(p, "dryRun", true);
                    var includeUncitable = P.Bool(p, "includeUncitable", false);

                    return new Continuation(() =>
                    {
                        var path = PdfHandlers.EnsureLocalPublic(ctx, info);
                        var markups = ReadMarkups(path);
                        var pages = markups.Count == 0 ? new JArray() : PageTexts(path);

                        foreach (var m in markups)
                        {
                            var pageText = pages.FirstOrDefault(pg => (int)pg["page"] == m.Page);
                            m.Text = PdfAnnotationText.TextInQuads(m.Words, m.Quads, (string)pageText?["text"]);
                        }

                        var rows = markups.Select(m =>
                        {
                            var row = new JObject { ["pdfPage"] = m.Page, ["kind"] = m.Kind, ["text"] = m.Text, ["comment"] = m.Comment };
                            var key = PdfAnnotationText.DuplicateKey(m.Text);
                            if (key.Length == 0) { row["status"] = "no_text"; return (Markup: m, Row: row); }
                            if (!known.Add(key)) { row["status"] = "duplicate"; return (Markup: m, Row: row); }

                            var check = Citability.Check(pages, m.Text, m.Page);
                            row["printedPage"] = check["printedPage"];
                            row["violations"] = check["violations"];
                            var citable = check["citable"];
                            row["status"] = citable?.Type == JTokenType.Boolean && !(bool)citable && !includeUncitable ? "not_citable" : "new";
                            return (Markup: m, Row: row);
                        }).ToList();

                        var created = 0;
                        if (!dryRun)
                        {
                            ctx.Ui(() =>
                            {
                                foreach (var (markup, row) in rows.Where(r => (string)r.Row["status"] == "new"))
                                {
                                    var parameters = new JObject
                                    {
                                        ["text"] = markup.Text,
                                        ["coreStatement"] = markup.Comment,
                                        ["pageRange"] = (string)row["printedPage"] ?? markup.Page.ToString(),
                                        ["categories"] = p["categories"]?.DeepClone(),
                                    };
                                    var ki = KnowledgeHandlers.CreateDirectQuotation(ctx, reference, parameters, out var warnings);
                                    PdfHighlights.CreateHighlight(ctx, ki, info.Location,
                                        markup.Quads.Select(q => Tuple.Create(markup.Page, q)).ToList(), null);
                                    row["status"] = "created";
                                    row["knowledgeItemId"] = Cv.Get(ki, "Id")?.ToString();
                                    if (warnings.Count > 0) row["warnings"] = new JArray(warnings);
                                    created++;
                                }
                                return created;
                            });
                        }

                        return new
                        {
                            fileName = info.FileName,
                            dryRun,
                            found = rows.Count,
                            created,
                            items = rows.Select(r => r.Row).ToList(),
                        };
                    });
                });
        }

        private static JArray PageTexts(string path)
        {
            var extracted = PdfTronExtractor.Instance.Extract(path, 1, 0, int.MaxValue);
            return new JArray(extracted.Pages.Select(pg => new JObject { ["page"] = pg.Page, ["label"] = pg.Label, ["text"] = pg.Text }));
        }

        /// <summary>Highlight, underline and squiggly markup stored in the PDF file. Runs off the UI thread.</summary>
        private static List<Markup> ReadMarkups(string path)
        {
            var docType = Cv.FindType("pdftron.PDF.PDFDoc")
                          ?? throw new BridgeException("pdf_engine_not_loaded",
                              "Citavi's PDF component is not loaded yet. Open any PDF once in Citavi's preview, then retry.", 409);
            var markupType = Cv.RequireType("pdftron.PDF.Annots.TextMarkup");
            var doc = Activator.CreateInstance(docType, path);
            var result = new List<Markup>();
            try
            {
                Cv.Call(doc, "InitSecurityHandler");
                Cv.Call(doc, "LockRead");
                try
                {
                    var pageCount = (int)Cv.Call(doc, "GetPageCount");
                    for (var number = 1; number <= pageCount; number++)
                    {
                        var page = Cv.Call(doc, "GetPage", number);
                        var count = (int)Cv.Call(page, "GetNumAnnots");
                        List<PageWord> words = null;
                        for (var i = 0; i < count; i++)
                        {
                            var annot = Cv.Call(page, "GetAnnot", i);
                            if (!(bool)Cv.Call(annot, "IsValid")) continue;
                            var kind = AnnotKind(annot);
                            if (kind != "highlight" && kind != "underline" && kind != "squiggly") continue;

                            var textMarkup = Cv.Create(markupType, Cv.Call(annot, "GetSDFObj"));
                            var markup = new Markup { Page = number, Kind = kind, Comment = Cv.NullIfEmpty((Cv.Call(annot, "GetContents") as string)?.Trim()) };
                            var quadCount = (int)Cv.Call(textMarkup, "GetQuadPointCount");
                            for (var q = 0; q < quadCount; q++)
                                markup.Quads.Add(Bounds(Cv.Call(textMarkup, "GetQuadPoint", q)));
                            if (markup.Quads.Count == 0) continue;

                            words = words ?? PdfHighlights.ReadWords(doc, number);
                            markup.Words = words;
                            result.Add(markup);
                        }
                    }
                }
                finally
                {
                    Cv.Call(doc, "UnlockRead");
                }
            }
            finally
            {
                try { Cv.Call(doc, "Close"); } catch { /* ignore */ }
            }
            return result;
        }

        private static string AnnotKind(object annot)
        {
            // Annot.GetType() hides object.GetType() and returns the annotation type.
            var method = annot.GetType().GetMethods(Inst)
                             .FirstOrDefault(m => m.Name == "GetType" && m.GetParameters().Length == 0 && m.ReturnType != typeof(Type))
                         ?? throw new BridgeException("api_mismatch", "pdftron Annot.GetType() not found.", 500);
            var name = method.Invoke(annot, null).ToString();
            return (name.StartsWith("e_", StringComparison.Ordinal) ? name.Substring(2) : name).ToLowerInvariant();
        }

        /// <summary>Bounding box (minX, minY, maxX, maxY) of a pdftron QuadPoint with corners p1..p4.</summary>
        private static double[] Bounds(object quad)
        {
            var xs = new List<double>();
            var ys = new List<double>();
            foreach (var name in new[] { "p1", "p2", "p3", "p4" })
            {
                var point = Member(quad, name);
                xs.Add(Convert.ToDouble(Member(point, "x")));
                ys.Add(Convert.ToDouble(Member(point, "y")));
            }
            return new[] { xs.Min(), ys.Min(), xs.Max(), ys.Max() };
        }

        private static object Member(object obj, string name)
        {
            var type = obj.GetType();
            var field = type.GetField(name, Inst | BindingFlags.IgnoreCase);
            if (field != null) return field.GetValue(obj);
            var property = type.GetProperty(name, Inst | BindingFlags.IgnoreCase)
                           ?? throw new BridgeException("api_mismatch", $"{type.Name}.{name} not found.", 500);
            return property.GetValue(obj, null);
        }
    }
}
