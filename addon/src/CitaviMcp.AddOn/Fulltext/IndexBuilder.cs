using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Incremental, cancellable fulltext index builder using <see cref="PageTextProvider"/>,
    /// <see cref="Chunker"/>, and <see cref="IndexStore"/>.
    /// </summary>
    public static class IndexBuilder
    {
        private const int CheckpointInterval = 25;

        public static (LoadedIndex Index, IndexBuildSummary Summary) Build(
            ManifestDocument manifest,
            LoadedIndex existing,
            IPdfTextExtractor extractor,
            IndexBuildOptions options,
            string baseDir,
            CancellationToken ct,
            Action<IndexBuildSummary> onProgress = null)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            options = options ?? new IndexBuildOptions();

            var allProjectPdfs = BuildProjectPdfList(manifest);
            var existingById = new Dictionary<string, IndexedReferenceState>(StringComparer.OrdinalIgnoreCase);
            var existingChunksByRef = new Dictionary<string, List<IndexedChunk>>(StringComparer.OrdinalIgnoreCase);

            if (existing != null)
            {
                // Read only: searches use the same object while the build runs.
                foreach (var r in existing.References)
                    existingById[r.ReferenceId] = r;
                foreach (var c in existing.Chunks)
                {
                    if (!existingChunksByRef.TryGetValue(c.ReferenceId, out var list))
                    {
                        list = new List<IndexedChunk>();
                        existingChunksByRef[c.ReferenceId] = list;
                    }
                    list.Add(c);
                }
            }

            var idFilter = options.ReferenceIds != null && options.ReferenceIds.Count > 0
                ? new HashSet<string>(options.ReferenceIds, StringComparer.OrdinalIgnoreCase)
                : null;
            var categoryFilter = string.IsNullOrWhiteSpace(options.Category) ? null : options.Category.Trim();

            var inScopeTotal = 0;
            for (var i = 0; i < manifest.References.Count; i++)
            {
                var r = manifest.References[i];
                if ((idFilter == null || idFilter.Contains(r.Id)) &&
                    (categoryFilter == null || MatchesCategory(r.Categories, categoryFilter)))
                {
                    inScopeTotal++;
                }
            }

            var nextIndex = new LoadedIndex
            {
                ProjectName = manifest.ProjectName,
                LastBuiltUtc = DateTime.UtcNow.ToString("o"),
            };

            var summary = new IndexBuildSummary
            {
                ProjectName = manifest.ProjectName,
                State = "running",
                TotalReferences = inScopeTotal,
            };
            onProgress?.Invoke(CloneSummary(summary));

            var changedCount = 0;

            for (var i = 0; i < manifest.References.Count; i++)
            {
                if (ct.IsCancellationRequested)
                {
                    if (changedCount > 0 && !string.IsNullOrEmpty(baseDir))
                    {
                        for (var rem = i; rem < manifest.References.Count; rem++)
                        {
                            var remRef = manifest.References[rem];
                            if (existingById.TryGetValue(remRef.Id, out var remState))
                            {
                                nextIndex.References.Add(remState);
                                if (existingChunksByRef.TryGetValue(remRef.Id, out var remChunks))
                                    nextIndex.Chunks.AddRange(remChunks);
                            }
                        }
                        nextIndex.LastBuiltUtc = DateTime.UtcNow.ToString("o");
                        nextIndex.RebuildLookups();
                        IndexStore.Save(nextIndex, baseDir);
                    }
                    ct.ThrowIfCancellationRequested();
                }

                var r = manifest.References[i];
                var inScope = (idFilter == null || idFilter.Contains(r.Id)) &&
                              (categoryFilter == null || MatchesCategory(r.Categories, categoryFilter));

                if (!inScope)
                {
                    if (existingById.TryGetValue(r.Id, out var preservedState))
                    {
                        nextIndex.References.Add(preservedState);
                        if (existingChunksByRef.TryGetValue(r.Id, out var preservedChunks))
                            nextIndex.Chunks.AddRange(preservedChunks);
                        summary.ReusedReferences++;
                        UpdateCountsForReference(preservedState, summary);
                        summary.TotalChunks = nextIndex.Chunks.Count;
                    }
                    continue;
                }

                summary.CurrentReference = !string.IsNullOrWhiteSpace(r.ShortTitle) ? r.ShortTitle : r.Title;

                var primaryPdf = FindPrimaryPdfAttachment(r);
                var descriptor = primaryPdf != null ? ToDescriptor(r, primaryPdf) : null;
                SidecarMatchResult match = null;
                DateTime? sidecarWriteUtc = null;
                if (descriptor != null)
                {
                    match = SidecarLocator.Locate(descriptor, manifest.FulltextFolder, allProjectPdfs);
                    if (!string.IsNullOrEmpty(match.SidecarPath) && File.Exists(match.SidecarPath))
                        sidecarWriteUtc = File.GetLastWriteTimeUtc(match.SidecarPath);
                }

                var fingerprint = IndexStore.ComputeReferenceFingerprint(r, match?.SidecarPath, sidecarWriteUtc);
                if (!options.Force &&
                    existingById.TryGetValue(r.Id, out var prev) &&
                    string.Equals(prev.Fingerprint, fingerprint, StringComparison.Ordinal) &&
                    !string.Equals(prev.Status, "error", StringComparison.OrdinalIgnoreCase))
                {
                    nextIndex.References.Add(prev);
                    if (existingChunksByRef.TryGetValue(r.Id, out var prevChunks))
                        nextIndex.Chunks.AddRange(prevChunks);
                    summary.ReusedReferences++;
                    UpdateCountsForReference(prev, summary);
                    summary.ProcessedReferences++;
                    summary.TotalChunks = nextIndex.Chunks.Count;
                    onProgress?.Invoke(CloneSummary(summary));
                    continue;
                }

                var refChunks = new List<IndexedChunk>();
                var diagnostics = new List<SidecarDiagnostic>();
                string textSource = TextSource.NoText;
                string sidecarPath = null;
                string status;
                string errorMsg = null;

                try
                {
                    var pdfAttachments = FindAllPdfAttachments(r);
                    var anyMissingLocal = false;
                    var anyPdfError = false;

                    for (var a = 0; a < pdfAttachments.Count; a++)
                    {
                        var att = pdfAttachments[a];
                        var attDesc = ToDescriptor(r, att);
                        var pageRes = PageTextProvider.GetPages(
                            attDesc,
                            att.AvailableLocally ? extractor : null,
                            manifest.FulltextFolder,
                            allProjectPdfs,
                            1,
                            0,
                            0);

                        if (pageRes.SidecarDiagnostics != null && pageRes.SidecarDiagnostics.Count > 0)
                            diagnostics.AddRange(pageRes.SidecarDiagnostics);

                        if (string.Equals(pageRes.TextSource, TextSource.Sidecar, StringComparison.Ordinal))
                        {
                            textSource = TextSource.Sidecar;
                            sidecarPath = pageRes.SidecarPath;
                            refChunks.AddRange(Chunker.ChunkPages(r.Id, att.LocationId, pageRes.Pages, TextSource.Sidecar));
                        }
                        else if (string.Equals(pageRes.TextSource, TextSource.Pdf, StringComparison.Ordinal))
                        {
                            if (!string.Equals(textSource, TextSource.Sidecar, StringComparison.Ordinal))
                                textSource = TextSource.Pdf;
                            refChunks.AddRange(Chunker.ChunkPages(r.Id, att.LocationId, pageRes.Pages, TextSource.Pdf));
                        }
                        else if (!att.AvailableLocally)
                        {
                            anyMissingLocal = true;
                        }
                    }

                    refChunks.AddRange(Chunker.ChunkReferenceExtras(r));

                    if (refChunks.Count > 0)
                        status = "indexed";
                    else if (anyMissingLocal)
                        status = "missing_local";
                    else if (anyPdfError)
                        status = "error";
                    else
                        status = "no_text";
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    status = "error";
                    errorMsg = ex.Message;
                    // Still keep abstract/knowledge items if present? Safer to mark error clearly for re-indexing.
                }

                var refState = new IndexedReferenceState
                {
                    ReferenceId = r.Id,
                    ShortTitle = r.ShortTitle,
                    Title = r.Title,
                    Year = r.Year,
                    Authors = new List<string>(r.Authors ?? new List<string>()),
                    Categories = new List<string>(r.Categories ?? new List<string>()),
                    Keywords = new List<string>(r.Keywords ?? new List<string>()),
                    Fingerprint = fingerprint,
                    TextSource = textSource,
                    SidecarPath = sidecarPath,
                    Status = status,
                    ChunkCount = refChunks.Count,
                    Diagnostics = diagnostics,
                    Error = errorMsg,
                };

                nextIndex.References.Add(refState);
                nextIndex.Chunks.AddRange(refChunks);
                UpdateCountsForReference(refState, summary);
                summary.ProcessedReferences++;
                summary.TotalChunks = nextIndex.Chunks.Count;
                changedCount++;

                onProgress?.Invoke(CloneSummary(summary));

                if (changedCount % CheckpointInterval == 0 && !string.IsNullOrEmpty(baseDir))
                {
                    nextIndex.LastBuiltUtc = DateTime.UtcNow.ToString("o");
                    IndexStore.Save(nextIndex, baseDir);
                }
            }

            nextIndex.LastBuiltUtc = DateTime.UtcNow.ToString("o");
            nextIndex.RebuildLookups();
            if (!string.IsNullOrEmpty(baseDir))
                IndexStore.Save(nextIndex, baseDir);

            summary.State = "completed";
            summary.CurrentReference = null;
            summary.LastBuiltUtc = nextIndex.LastBuiltUtc;
            onProgress?.Invoke(CloneSummary(summary));
            return (nextIndex, summary);
        }

        private static void UpdateCountsForReference(IndexedReferenceState state, IndexBuildSummary summary)
        {
            if (string.Equals(state.Status, "indexed", StringComparison.OrdinalIgnoreCase))
                summary.IndexedReferences++;
            else if (string.Equals(state.Status, "missing_local", StringComparison.OrdinalIgnoreCase))
                summary.MissingLocalReferences++;
            else if (string.Equals(state.Status, "error", StringComparison.OrdinalIgnoreCase))
                summary.ErrorReferences++;
            else
                summary.MissingTextReferences++;
        }

        private static List<PdfSourceDescriptor> BuildProjectPdfList(ManifestDocument manifest)
        {
            var pdfs = new List<PdfSourceDescriptor>();
            for (var i = 0; i < manifest.References.Count; i++)
            {
                var r = manifest.References[i];
                var attachedTexts = CollectAttachedTextFiles(r);
                for (var j = 0; j < r.Attachments.Count; j++)
                {
                    var a = r.Attachments[j];
                    if ((a.FileName ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        pdfs.Add(new PdfSourceDescriptor(
                            r.Id,
                            a.LocationId,
                            a.FileName,
                            a.AvailableLocally ? a.LocalPath : null,
                            a.Storage,
                            attachedTexts));
                    }
                }
            }
            return pdfs;
        }

        private static ManifestAttachment FindPrimaryPdfAttachment(ManifestReference r)
        {
            for (var i = 0; i < r.Attachments.Count; i++)
            {
                if ((r.Attachments[i].FileName ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    return r.Attachments[i];
            }
            return null;
        }

        private static List<ManifestAttachment> FindAllPdfAttachments(ManifestReference r)
        {
            var list = new List<ManifestAttachment>();
            for (var i = 0; i < r.Attachments.Count; i++)
            {
                if ((r.Attachments[i].FileName ?? "").EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    list.Add(r.Attachments[i]);
            }
            return list;
        }

        private static List<AttachedTextCandidate> CollectAttachedTextFiles(ManifestReference r)
        {
            var list = new List<AttachedTextCandidate>();
            for (var i = 0; i < r.Attachments.Count; i++)
            {
                var a = r.Attachments[i];
                if (a.AvailableLocally && (a.FileName ?? "").EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    list.Add(new AttachedTextCandidate(a.LocationId, a.FileName, a.LocalPath));
            }
            return list;
        }

        private static PdfSourceDescriptor ToDescriptor(ManifestReference r, ManifestAttachment pdf) =>
            new PdfSourceDescriptor(
                r.Id,
                pdf.LocationId,
                pdf.FileName,
                pdf.AvailableLocally ? pdf.LocalPath : null,
                pdf.Storage,
                CollectAttachedTextFiles(r));

        private static bool MatchesCategory(List<string> categories, string target)
        {
            if (categories == null) return false;
            for (var i = 0; i < categories.Count; i++)
            {
                var c = categories[i] ?? string.Empty;
                if (string.Equals(c, target, StringComparison.OrdinalIgnoreCase) ||
                    c.StartsWith(target + " > ", StringComparison.OrdinalIgnoreCase) ||
                    c.EndsWith(" > " + target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static IndexBuildSummary CloneSummary(IndexBuildSummary s) => new IndexBuildSummary
        {
            ProjectName = s.ProjectName,
            State = s.State,
            TotalReferences = s.TotalReferences,
            ProcessedReferences = s.ProcessedReferences,
            ReusedReferences = s.ReusedReferences,
            IndexedReferences = s.IndexedReferences,
            MissingTextReferences = s.MissingTextReferences,
            MissingLocalReferences = s.MissingLocalReferences,
            ErrorReferences = s.ErrorReferences,
            TotalChunks = s.TotalChunks,
            CurrentReference = s.CurrentReference,
            LastBuiltUtc = s.LastBuiltUtc,
            Error = s.Error,
        };
    }
}
