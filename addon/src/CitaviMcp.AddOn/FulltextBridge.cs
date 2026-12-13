using System;
using System.Collections.Generic;
using System.Linq;
using CitaviMcp.AddOn.Fulltext;
using CitaviMcp.AddOn.Handlers;

namespace CitaviMcp.AddOn
{
    /// <summary>PDFTron-backed page text extractor via reflection (outside Fulltext/).</summary>
    internal sealed class PdfTronExtractor : IPdfTextExtractor
    {
        public static readonly PdfTronExtractor Instance = new PdfTronExtractor();

        private PdfTronExtractor() { }

        public int GetPageCount(string pdfPath)
        {
            var docType = Cv.FindType("pdftron.PDF.PDFDoc")
                          ?? throw new BridgeException("pdf_engine_not_loaded",
                              "Citavi's PDF component is not loaded yet. Open any PDF once in Citavi's preview, then retry.", 409);
            var doc = Activator.CreateInstance(docType, pdfPath);
            try
            {
                Cv.Call(doc, "InitSecurityHandler");
                return (int)Cv.Call(doc, "GetPageCount");
            }
            finally
            {
                try { Cv.Call(doc, "Close"); } catch { /* ignore */ }
            }
        }

        public PdfExtractionResult Extract(string pdfPath, int fromPage, int toPage, int maxChars)
        {
            var docType = Cv.FindType("pdftron.PDF.PDFDoc")
                          ?? throw new BridgeException("pdf_engine_not_loaded",
                              "Citavi's PDF component is not loaded yet. Open any PDF once in Citavi's preview, then retry.", 409);
            var extractorType = Cv.RequireType("pdftron.PDF.TextExtractor");
            var doc = Activator.CreateInstance(docType, pdfPath);
            var pages = new List<PageText>();
            var total = 0;
            var truncated = false;
            try
            {
                Cv.Call(doc, "InitSecurityHandler");
                var count = (int)Cv.Call(doc, "GetPageCount");
                var from = Math.Max(1, fromPage);
                var last = toPage <= 0 || toPage > count ? count : toPage;
                for (var i = from; i <= last; i++)
                {
                    var page = Cv.Call(doc, "GetPage", i);
                    var te = Activator.CreateInstance(extractorType);
                    string text;
                    try
                    {
                        Cv.Call(te, "Begin", page);
                        text = (string)Cv.Call(te, "GetAsText") ?? string.Empty;
                    }
                    finally { (te as IDisposable)?.Dispose(); }

                    string label = null;
                    try
                    {
                        var pl = Cv.Call(doc, "GetPageLabel", i);
                        if (pl != null && (bool)Cv.Call(pl, "IsValid"))
                            label = Cv.NullIfEmpty((string)Cv.Call(pl, "GetLabelTitle", i));
                    }
                    catch { /* no page labels */ }

                    if (maxChars > 0 && total + text.Length > maxChars)
                    {
                        truncated = true;
                        break;
                    }
                    total += text.Length;
                    pages.Add(new PageText(i, label, text));
                }
                return new PdfExtractionResult(count, truncated, pages);
            }
            finally
            {
                try { Cv.Call(doc, "Close"); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>Bridges Citavi attachment metadata to <see cref="PageTextProvider"/>.</summary>
    internal static class FulltextBridge
    {
        /// <summary>Captures all PDF attachments in the active project on the UI thread.</summary>
        public static IReadOnlyList<PdfSourceDescriptor> CaptureProjectPdfs(CitaviContext ctx)
        {
            var pdfs = new List<PdfSourceDescriptor>();
            foreach (var r in ctx.References)
            {
                foreach (var loc in Attachments.ElectronicLocations(r))
                {
                    var d = Attachments.Describe(loc, r);
                    if ((d.FileName ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        pdfs.Add(new PdfSourceDescriptor(
                            d.ReferenceId,
                            d.LocationId,
                            d.FileName,
                            d.AvailableLocally ? d.LocalPath : null,
                            d.Storage));
                    }
                }
            }
            return pdfs;
        }

        /// <summary>Captures Citavi-free descriptors on the UI thread before running off-thread I/O.</summary>
        public static PdfSourceDescriptor CaptureDescriptor(
            CitaviContext ctx,
            AttachmentInfo info,
            out IReadOnlyList<PdfSourceDescriptor> projectPdfs)
        {
            var attachedText = new List<AttachedTextCandidate>();
            if (info.Reference != null)
            {
                foreach (var loc in Attachments.ElectronicLocations(info.Reference))
                {
                    var desc = Attachments.Describe(loc, info.Reference);
                    if (desc.AvailableLocally && (desc.FileName ?? "").EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    {
                        attachedText.Add(new AttachedTextCandidate(desc.LocationId, desc.FileName, desc.LocalPath));
                    }
                }
            }

            projectPdfs = CaptureProjectPdfs(ctx);

            return new PdfSourceDescriptor(
                info.ReferenceId,
                info.LocationId,
                info.FileName,
                info.AvailableLocally ? info.LocalPath : null,
                info.Storage,
                attachedText);
        }

        /// <summary>Resolves pages from sidecar or PDF off the UI thread.</summary>
        public static PageTextResult ResolvePages(
            CitaviContext ctx,
            AttachmentInfo info,
            PdfSourceDescriptor descriptor,
            IReadOnlyList<PdfSourceDescriptor> projectPdfs,
            int fromPage,
            int toPage,
            int maxChars)
        {
            BridgeException downloadError = null;
            if (!info.AvailableLocally)
            {
                try
                {
                    descriptor.LocalPath = PdfHandlers.EnsureLocalPublic(ctx, info);
                }
                catch (BridgeException ex)
                {
                    downloadError = ex;
                }
            }

            var folder = BridgeConfig.Current?.EffectiveFulltextFolder;
            var hasLocalPdf = !string.IsNullOrWhiteSpace(descriptor.LocalPath);
            var res = PageTextProvider.GetPages(
                descriptor,
                hasLocalPdf ? PdfTronExtractor.Instance : null,
                folder,
                projectPdfs,
                fromPage,
                toPage,
                maxChars);

            if (res.TextSource == TextSource.NoText && downloadError != null)
                throw downloadError;

            return res;
        }

        /// <summary>Checks for a valid sidecar off the UI thread without running full PDF extraction.</summary>
        public static PageTextResult TryResolveSidecarPages(
            CitaviContext ctx,
            AttachmentInfo info,
            PdfSourceDescriptor descriptor,
            IReadOnlyList<PdfSourceDescriptor> projectPdfs,
            out List<SidecarDiagnostic> diagnostics)
        {
            BridgeException downloadError = null;
            if (!info.AvailableLocally)
            {
                try
                {
                    descriptor.LocalPath = PdfHandlers.EnsureLocalPublic(ctx, info);
                }
                catch (BridgeException ex)
                {
                    downloadError = ex;
                }
            }

            var folder = BridgeConfig.Current?.EffectiveFulltextFolder;
            var hasLocalPdf = !string.IsNullOrWhiteSpace(descriptor.LocalPath);
            var sidecar = PageTextProvider.TryGetSidecarPages(
                descriptor,
                hasLocalPdf ? PdfTronExtractor.Instance : null,
                folder,
                projectPdfs,
                out diagnostics,
                1,
                0,
                int.MaxValue);

            if (sidecar == null && downloadError != null)
                throw downloadError;

            return sidecar;
        }

        public static List<object> DiagnosticsToJson(IReadOnlyList<SidecarDiagnostic> diagnostics)
        {
            if (diagnostics == null || diagnostics.Count == 0) return new List<object>();
            return diagnostics.Select(d => (object)new
            {
                code = d.Code,
                severity = d.Severity.ToString().ToLowerInvariant(),
                message = d.Message,
                page = d.Page,
            }).ToList();
        }
    }
}
