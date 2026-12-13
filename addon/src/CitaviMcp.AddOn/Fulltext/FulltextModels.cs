using System.Collections.Generic;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>Origin of extracted page text.</summary>
    public static class TextSource
    {
        public const string Sidecar = "sidecar";
        public const string Pdf = "pdf";
        public const string NoText = "no_text";
    }

    /// <summary>Severity of a fulltext sidecar diagnostic.</summary>
    public enum SidecarSeverity
    {
        Info,
        Warning,
        Error,
    }

    /// <summary>One validation or locator diagnostic for a sidecar file.</summary>
    public sealed class SidecarDiagnostic
    {
        public string Code { get; }
        public SidecarSeverity Severity { get; }
        public string Message { get; }
        public int? Page { get; }

        public SidecarDiagnostic(string code, SidecarSeverity severity, string message, int? page = null)
        {
            Code = code;
            Severity = severity;
            Message = message;
            Page = page;
        }
    }

    /// <summary>Optional header metadata from a version-1 fulltext sidecar.</summary>
    public sealed class SidecarHeader
    {
        public int Version { get; }
        public IReadOnlyList<string> Languages { get; }
        public string PdfSha256 { get; }
        public int? PdfPages { get; }
        public string PageSeparator { get; }
        public int? PrintedPageOffset { get; }
        public string Generator { get; }
        public string Created { get; }
        public IReadOnlyDictionary<string, string> ExtraFields { get; }

        public SidecarHeader(
            int version,
            IReadOnlyList<string> languages,
            string pdfSha256,
            int? pdfPages,
            string pageSeparator,
            int? printedPageOffset,
            string generator,
            string created,
            IReadOnlyDictionary<string, string> extraFields)
        {
            Version = version;
            Languages = languages;
            PdfSha256 = pdfSha256;
            PdfPages = pdfPages;
            PageSeparator = pageSeparator;
            PrintedPageOffset = printedPageOffset;
            Generator = generator;
            Created = created;
            ExtraFields = extraFields;
        }
    }

    /// <summary>One paragraph within a parsed page.</summary>
    public sealed class SidecarParagraph
    {
        public int Index { get; }
        public string Text { get; }
        public string Section { get; }
        public bool Skipped { get; }

        public SidecarParagraph(int index, string text, string section, bool skipped)
        {
            Index = index;
            Text = text;
            Section = section;
            Skipped = skipped;
        }
    }

    /// <summary>Normalized page text and metadata.</summary>
    public sealed class PageText
    {
        public int Page { get; }
        public string Label { get; }
        public string Text { get; }
        public IReadOnlyList<SidecarParagraph> Paragraphs { get; }

        public PageText(int page, string label, string text, IReadOnlyList<SidecarParagraph> paragraphs = null)
        {
            Page = page;
            Label = label;
            Text = text ?? string.Empty;
            Paragraphs = paragraphs;
        }
    }

    /// <summary>Parsed fulltext sidecar document and its validation diagnostics.</summary>
    public sealed class SidecarDocument
    {
        public string FilePath { get; }
        public SidecarHeader Header { get; }
        public IReadOnlyList<PageText> Pages { get; }
        public List<SidecarDiagnostic> Diagnostics { get; }

        public bool HasErrors
        {
            get
            {
                for (var i = 0; i < Diagnostics.Count; i++)
                {
                    if (Diagnostics[i].Severity == SidecarSeverity.Error) return true;
                }
                return false;
            }
        }

        public string StatusCode
        {
            get
            {
                SidecarDiagnostic firstWarn = null;
                for (var i = 0; i < Diagnostics.Count; i++)
                {
                    var d = Diagnostics[i];
                    if (d.Severity == SidecarSeverity.Error) return d.Code;
                    if (firstWarn == null && d.Severity == SidecarSeverity.Warning) firstWarn = d;
                }
                return firstWarn != null ? firstWarn.Code : "ok";
            }
        }

        public SidecarDocument(
            string filePath,
            SidecarHeader header,
            IReadOnlyList<PageText> pages,
            List<SidecarDiagnostic> diagnostics = null)
        {
            FilePath = filePath;
            Header = header;
            Pages = pages ?? new List<PageText>();
            Diagnostics = diagnostics ?? new List<SidecarDiagnostic>();
        }
    }

    /// <summary>Result returned by <see cref="PageTextProvider"/>.</summary>
    public sealed class PageTextResult
    {
        public string TextSource { get; }
        public string FileName { get; }
        public int PageCount { get; }
        public bool Truncated { get; }
        public IReadOnlyList<PageText> Pages { get; }
        public string SidecarPath { get; }
        public IReadOnlyList<SidecarDiagnostic> SidecarDiagnostics { get; }

        public PageTextResult(
            string textSource,
            string fileName,
            int pageCount,
            bool truncated,
            IReadOnlyList<PageText> pages,
            string sidecarPath,
            IReadOnlyList<SidecarDiagnostic> sidecarDiagnostics)
        {
            TextSource = textSource;
            FileName = fileName;
            PageCount = pageCount;
            Truncated = truncated;
            Pages = pages;
            SidecarPath = sidecarPath;
            SidecarDiagnostics = sidecarDiagnostics;
        }
    }

    /// <summary>Text attachment on a reference that may act as a sidecar.</summary>
    public sealed class AttachedTextCandidate
    {
        public string LocationId { get; }
        public string FileName { get; }
        public string LocalPath { get; }

        public AttachedTextCandidate(string locationId, string fileName, string localPath)
        {
            LocationId = locationId;
            FileName = fileName;
            LocalPath = localPath;
        }
    }

    /// <summary>Citavi-free description of a PDF attachment.</summary>
    public sealed class PdfSourceDescriptor
    {
        public string ReferenceId { get; }
        public string LocationId { get; }
        public string OriginalFileName { get; }
        public string LocalPath { get; set; }
        public string Storage { get; }
        public IReadOnlyList<AttachedTextCandidate> AttachedTextFiles { get; }

        public PdfSourceDescriptor(
            string referenceId,
            string locationId,
            string originalFileName,
            string localPath,
            string storage,
            IReadOnlyList<AttachedTextCandidate> attachedTextFiles = null)
        {
            ReferenceId = referenceId;
            LocationId = locationId;
            OriginalFileName = originalFileName;
            LocalPath = localPath;
            Storage = storage;
            AttachedTextFiles = attachedTextFiles ?? new List<AttachedTextCandidate>();
        }
    }

    /// <summary>Raw page extraction output from a PDF backend.</summary>
    public sealed class PdfExtractionResult
    {
        public int PageCount { get; }
        public bool Truncated { get; }
        public IReadOnlyList<PageText> Pages { get; }

        public PdfExtractionResult(int pageCount, bool truncated, IReadOnlyList<PageText> pages)
        {
            PageCount = pageCount;
            Truncated = truncated;
            Pages = pages;
        }
    }

    /// <summary>One text match found inside page text.</summary>
    public sealed class PageTextHit
    {
        public int Page { get; }
        public string Text { get; }
        public string Context { get; }

        public PageTextHit(int page, string text, string context)
        {
            Page = page;
            Text = text;
            Context = context;
        }
    }

    /// <summary>Abstraction over PDF text extraction so <see cref="PageTextProvider"/> stays independent of PDFTron/Citavi.</summary>
    public interface IPdfTextExtractor
    {
        int GetPageCount(string pdfPath);
        PdfExtractionResult Extract(string pdfPath, int fromPage, int toPage, int maxChars);
    }
}
