using System.Collections.Generic;

namespace CitaviMcp.AddOn.Fulltext
{
    public sealed class ManifestAttachment
    {
        public string LocationId { get; set; }
        public string FileName { get; set; }
        public string LocalPath { get; set; }
        public string Storage { get; set; }
        public bool AvailableLocally { get; set; }
        public long FileSize { get; set; }
        public long LastWriteUtcTicks { get; set; }
    }

    public sealed class ManifestKnowledgeItem
    {
        public string Id { get; set; }
        public string Type { get; set; }
        public string CoreStatement { get; set; }
        public string Text { get; set; }
        public string PageRange { get; set; }
        public List<string> Categories { get; set; } = new List<string>();
        public List<string> Keywords { get; set; } = new List<string>();
    }

    public sealed class ManifestReference
    {
        public string Id { get; set; }
        public string ShortTitle { get; set; }
        public string Title { get; set; }
        public string Year { get; set; }
        public List<string> Authors { get; set; } = new List<string>();
        public List<string> Categories { get; set; } = new List<string>();
        public List<string> Keywords { get; set; } = new List<string>();
        public string Abstract { get; set; }
        public string Notes { get; set; }
        public List<ManifestAttachment> Attachments { get; set; } = new List<ManifestAttachment>();
        public List<ManifestKnowledgeItem> KnowledgeItems { get; set; } = new List<ManifestKnowledgeItem>();
    }

    public sealed class ManifestDocument
    {
        public string ProjectName { get; set; }
        public string FulltextFolder { get; set; }
        public List<ManifestReference> References { get; set; } = new List<ManifestReference>();
    }

    public sealed class IndexedChunk
    {
        public string ChunkId { get; set; }
        public string ReferenceId { get; set; }
        public string LocationId { get; set; }
        public string SourceType { get; set; } // page | knowledge | abstract | note
        public int PdfPage { get; set; }
        public string PrintedPage { get; set; }
        public string Section { get; set; }
        public string Language { get; set; }
        public string TextSource { get; set; }
        public int ParagraphIndex { get; set; }
        public string Text { get; set; }
        public bool SecondaryClaim { get; set; }
    }

    public sealed class IndexedReferenceState
    {
        public string ReferenceId { get; set; }
        public string ShortTitle { get; set; }
        public string Title { get; set; }
        public string Year { get; set; }
        public List<string> Authors { get; set; } = new List<string>();
        public List<string> Categories { get; set; } = new List<string>();
        public List<string> Keywords { get; set; } = new List<string>();
        public string Fingerprint { get; set; }
        public string TextSource { get; set; }
        public string SidecarPath { get; set; }
        public string Status { get; set; } // indexed | no_text | missing_local | error
        public int ChunkCount { get; set; }
        public List<SidecarDiagnostic> Diagnostics { get; set; } = new List<SidecarDiagnostic>();
        public string Error { get; set; }
    }

    public sealed class SearchRequest
    {
        public List<string> Queries { get; set; } = new List<string>();
        public List<string> ReferenceIds { get; set; } = new List<string>();
        public string Category { get; set; }
        public List<string> Keywords { get; set; } = new List<string>();
        public string Language { get; set; }
        public List<string> SourceTypes { get; set; } = new List<string>();
        public List<string> Sections { get; set; } = new List<string>();
        public int Limit { get; set; } = 10;
        public int PerReferenceLimit { get; set; }
        public int Context { get; set; }
        public int MaxHitChars { get; set; } = 1000;

        /// <summary>False = rank by meaning only (requires vector similarities).</summary>
        public bool UseLexical { get; set; } = true;
    }

    public sealed class PassageNeighbour
    {
        public string ChunkId { get; set; }
        public int PdfPage { get; set; }
        public string PrintedPage { get; set; }
        public string Text { get; set; }
    }

    public sealed class SearchHit
    {
        public string ChunkId { get; set; }
        public string ReferenceId { get; set; }
        public string ShortCitation { get; set; }
        public int PdfPage { get; set; }
        public string PrintedPage { get; set; }
        public string Section { get; set; }
        public string Language { get; set; }
        public string TextSource { get; set; }
        public string SourceType { get; set; }
        public double Score { get; set; }
        public string MatchedBy { get; set; } // lexical | semantic | lexical+semantic
        public double? Similarity { get; set; }
        public string Text { get; set; }
        public bool Truncated { get; set; }
        public bool SecondaryClaim { get; set; }
        public List<PassageNeighbour> ContextBefore { get; set; } = new List<PassageNeighbour>();
        public List<PassageNeighbour> ContextAfter { get; set; } = new List<PassageNeighbour>();
    }

    public sealed class SearchCoverage
    {
        public int ReferencesInScope { get; set; }
        public int ReferencesIndexed { get; set; }
        public int ReferencesMissingText { get; set; }
        public int ReferencesMissingLocal { get; set; }
        public int ReferencesStale { get; set; }
        public int ReferencesWithWarnings { get; set; }
        public List<string> UnsearchableReferenceIds { get; set; } = new List<string>();
    }

    public sealed class SearchResponse
    {
        public List<SearchHit> Hits { get; set; } = new List<SearchHit>();
        public SearchCoverage Coverage { get; set; } = new SearchCoverage();
        public int TotalCandidates { get; set; }
    }

    public sealed class PassageResult
    {
        public IndexedChunk Chunk { get; set; }
        public string ShortCitation { get; set; }
        public List<PassageNeighbour> Before { get; set; } = new List<PassageNeighbour>();
        public List<PassageNeighbour> After { get; set; } = new List<PassageNeighbour>();
    }

    public sealed class IndexBuildOptions
    {
        public bool Force { get; set; }
        public List<string> ReferenceIds { get; set; } = new List<string>();
        public string Category { get; set; }
    }

    public sealed class IndexBuildSummary
    {
        public string ProjectName { get; set; }
        public string State { get; set; } // idle | running | completed | cancelled | failed
        public int TotalReferences { get; set; }
        public int ProcessedReferences { get; set; }
        public int ReusedReferences { get; set; }
        public int IndexedReferences { get; set; }
        public int MissingTextReferences { get; set; }
        public int MissingLocalReferences { get; set; }
        public int ErrorReferences { get; set; }
        public int TotalChunks { get; set; }
        public string CurrentReference { get; set; }
        public string LastBuiltUtc { get; set; }
        public string Error { get; set; }
    }
}
