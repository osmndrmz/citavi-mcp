using System;
using System.Collections.Generic;
using System.Globalization;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>Persisted chunks + reference states ready to be indexed or saved.</summary>
    public sealed class LoadedIndex
    {
        public string ProjectName { get; set; }
        public string LastBuiltUtc { get; set; }
        public List<IndexedReferenceState> References { get; set; } = new List<IndexedReferenceState>();
        public List<IndexedChunk> Chunks { get; set; } = new List<IndexedChunk>();
        public Dictionary<string, IndexedReferenceState> RefById { get; } =
            new Dictionary<string, IndexedReferenceState>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> ChunkIndexById { get; } =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public void RebuildLookups()
        {
            RefById.Clear();
            for (var i = 0; i < References.Count; i++)
            {
                var r = References[i];
                if (!string.IsNullOrEmpty(r.ReferenceId)) RefById[r.ReferenceId] = r;
            }

            ChunkIndexById.Clear();
            for (var i = 0; i < Chunks.Count; i++)
            {
                var c = Chunks[i];
                if (!string.IsNullOrEmpty(c.ChunkId)) ChunkIndexById[c.ChunkId] = i;
            }
        }
    }

    /// <summary>
    /// In-memory BM25 lexical index over word tokens + character n-grams (n = 3..5)
    /// with multi-query scoring, coverage reporting, and neighbouring passage lookup.
    /// </summary>
    public sealed class Bm25Index
    {
        private struct Posting
        {
            public int DocIndex;
            public int TermFreq;
        }

        private const double K1 = 1.2;
        private const double B = 0.75;
        private const double WordWeight = 2.5;
        private const double NGramWeight = 1.0;
        private const double KnowledgeItemBoost = 1.15;

        private static readonly Lazy<HashSet<string>> DefaultSections = new Lazy<HashSet<string>>(() =>
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "main", "knowledge", "abstract" });

        private readonly Dictionary<string, List<Posting>> _postings =
            new Dictionary<string, List<Posting>>(StringComparer.Ordinal);
        private readonly int[] _docLengths;
        private readonly double _avgDocLength;

        public LoadedIndex Data { get; }

        public Bm25Index(LoadedIndex data)
        {
            Data = data ?? new LoadedIndex();
            Data.RebuildLookups();

            var n = Data.Chunks.Count;
            _docLengths = new int[n];
            long totalLen = 0;

            for (var docIdx = 0; docIdx < n; docIdx++)
            {
                var chunk = Data.Chunks[docIdx];
                var terms = Normalizer.ExtractTerms(chunk.Text);
                _docLengths[docIdx] = terms.Count;
                totalLen += terms.Count;

                if (terms.Count == 0) continue;

                var tf = new Dictionary<string, int>(StringComparer.Ordinal);
                for (var i = 0; i < terms.Count; i++)
                {
                    var t = terms[i];
                    tf[t] = tf.TryGetValue(t, out var count) ? count + 1 : 1;
                }

                foreach (var kv in tf)
                {
                    if (!_postings.TryGetValue(kv.Key, out var list))
                    {
                        list = new List<Posting>(4);
                        _postings[kv.Key] = list;
                    }
                    list.Add(new Posting { DocIndex = docIdx, TermFreq = kv.Value });
                }
            }

            _avgDocLength = n > 0 ? Math.Max(1.0, (double)totalLen / n) : 1.0;
        }

        public SearchResponse Search(SearchRequest request)
        {
            request = request ?? new SearchRequest();
            var limit = request.Limit > 0 ? request.Limit : 10;
            var maxHitChars = request.MaxHitChars > 0 ? request.MaxHitChars : 1000;
            var contextWindow = Math.Max(0, Math.Min(3, request.Context));

            var scopedRefs = FilterReferencesInScope(request);
            var coverage = BuildCoverage(scopedRefs);

            var queries = CollectQueries(request);
            if (queries.Count == 0 || Data.Chunks.Count == 0)
            {
                return new SearchResponse { Coverage = coverage };
            }

            var allowedRefIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < scopedRefs.Count; i++)
                allowedRefIds.Add(scopedRefs[i].ReferenceId);

            var sourceTypes = request.SourceTypes != null && request.SourceTypes.Count > 0
                ? new HashSet<string>(request.SourceTypes, StringComparer.OrdinalIgnoreCase)
                : null;

            var sections = request.Sections != null && request.Sections.Count > 0
                ? new HashSet<string>(request.Sections, StringComparer.OrdinalIgnoreCase)
                : DefaultSections.Value;

            var maxScores = new Dictionary<int, double>();
            for (var q = 0; q < queries.Count; q++)
            {
                var queryScores = ScoreSingleQuery(queries[q]);
                foreach (var kv in queryScores)
                {
                    if (!maxScores.TryGetValue(kv.Key, out var existing) || kv.Value > existing)
                        maxScores[kv.Key] = kv.Value;
                }
            }

            var candidates = new List<KeyValuePair<int, double>>();
            foreach (var kv in maxScores)
            {
                var chunk = Data.Chunks[kv.Key];
                if (!allowedRefIds.Contains(chunk.ReferenceId)) continue;
                if (!string.IsNullOrWhiteSpace(request.Language) &&
                    !string.Equals(chunk.Language, request.Language, StringComparison.OrdinalIgnoreCase)) continue;
                if (sourceTypes != null && !sourceTypes.Contains(chunk.SourceType ?? "")) continue;

                // Knowledge items are always allowed when "knowledge" is in sections (default) or "main" matches their section.
                var sectionAllowed = sections.Contains(chunk.Section ?? "unknown") ||
                                     (string.Equals(chunk.SourceType, "knowledge", StringComparison.OrdinalIgnoreCase) &&
                                      sections.Contains("knowledge"));
                if (!sectionAllowed) continue;

                var score = kv.Value;
                if (string.Equals(chunk.SourceType, "knowledge", StringComparison.OrdinalIgnoreCase))
                    score *= KnowledgeItemBoost;

                candidates.Add(new KeyValuePair<int, double>(kv.Key, score));
            }

            candidates.Sort((a, b) =>
            {
                var cmp = b.Value.CompareTo(a.Value);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(Data.Chunks[a.Key].ChunkId, Data.Chunks[b.Key].ChunkId);
            });

            var hits = new List<SearchHit>();
            var perRefCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < candidates.Count && hits.Count < limit; i++)
            {
                var docIdx = candidates[i].Key;
                var score = candidates[i].Value;
                var chunk = Data.Chunks[docIdx];

                if (request.PerReferenceLimit > 0)
                {
                    var count = perRefCount.TryGetValue(chunk.ReferenceId, out var c) ? c : 0;
                    if (count >= request.PerReferenceLimit) continue;
                    perRefCount[chunk.ReferenceId] = count + 1;
                }

                Data.RefById.TryGetValue(chunk.ReferenceId, out var refState);
                var text = chunk.Text ?? string.Empty;
                var truncated = text.Length > maxHitChars;
                var clipped = truncated ? text.Substring(0, maxHitChars).TrimEnd() + "..." : text;

                var hit = new SearchHit
                {
                    ChunkId = chunk.ChunkId,
                    ReferenceId = chunk.ReferenceId,
                    ShortCitation = FormatShortCitation(refState),
                    PdfPage = chunk.PdfPage,
                    PrintedPage = chunk.PrintedPage,
                    Section = chunk.Section,
                    Language = chunk.Language,
                    TextSource = chunk.TextSource,
                    SourceType = chunk.SourceType,
                    Score = Math.Round(score, 4),
                    MatchedBy = "lexical",
                    Text = clipped,
                    Truncated = truncated,
                    SecondaryClaim = chunk.SecondaryClaim,
                };

                if (contextWindow > 0)
                    PopulateNeighbours(docIdx, contextWindow, hit.ContextBefore, hit.ContextAfter);

                hits.Add(hit);
            }

            return new SearchResponse
            {
                Hits = hits,
                Coverage = coverage,
                TotalCandidates = candidates.Count,
            };
        }

        public PassageResult GetPassage(string chunkId, int window = 1)
        {
            if (string.IsNullOrWhiteSpace(chunkId) || !Data.ChunkIndexById.TryGetValue(chunkId, out var docIdx))
                return null;

            var chunk = Data.Chunks[docIdx];
            Data.RefById.TryGetValue(chunk.ReferenceId, out var refState);
            var clampedWindow = Math.Max(0, Math.Min(5, window));
            var before = new List<PassageNeighbour>();
            var after = new List<PassageNeighbour>();

            if (clampedWindow > 0)
                PopulateNeighbours(docIdx, clampedWindow, before, after);

            return new PassageResult
            {
                Chunk = chunk,
                ShortCitation = FormatShortCitation(refState),
                Before = before,
                After = after,
            };
        }

        private Dictionary<int, double> ScoreSingleQuery(string query)
        {
            var scores = new Dictionary<int, double>();
            var rawTerms = Normalizer.ExtractTerms(query);
            if (rawTerms.Count == 0) return scores;

            var uniqueQueryTerms = new HashSet<string>(rawTerms, StringComparer.Ordinal);
            var n = Data.Chunks.Count;

            foreach (var term in uniqueQueryTerms)
            {
                if (!_postings.TryGetValue(term, out var list) || list.Count == 0) continue;

                var df = list.Count;
                var idf = Math.Log(1.0 + (n - df + 0.5) / (df + 0.5));
                var weight = term.StartsWith("w:", StringComparison.Ordinal) ? WordWeight : NGramWeight;

                for (var i = 0; i < list.Count; i++)
                {
                    var p = list[i];
                    var tf = p.TermFreq;
                    var dl = _docLengths[p.DocIndex];
                    var denom = tf + K1 * (1.0 - B + B * (dl / _avgDocLength));
                    var contrib = weight * idf * ((tf * (K1 + 1.0)) / denom);

                    scores[p.DocIndex] = scores.TryGetValue(p.DocIndex, out var prev) ? prev + contrib : contrib;
                }
            }

            return scores;
        }

        private List<IndexedReferenceState> FilterReferencesInScope(SearchRequest request)
        {
            var idFilter = request.ReferenceIds != null && request.ReferenceIds.Count > 0
                ? new HashSet<string>(request.ReferenceIds, StringComparer.OrdinalIgnoreCase)
                : null;
            var kwFilter = request.Keywords != null && request.Keywords.Count > 0
                ? new HashSet<string>(request.Keywords, StringComparer.OrdinalIgnoreCase)
                : null;
            var category = string.IsNullOrWhiteSpace(request.Category) ? null : request.Category.Trim();

            var result = new List<IndexedReferenceState>();
            for (var i = 0; i < Data.References.Count; i++)
            {
                var r = Data.References[i];
                if (idFilter != null && !idFilter.Contains(r.ReferenceId)) continue;
                if (category != null && !MatchesCategory(r.Categories, category)) continue;
                if (kwFilter != null && !MatchesAnyKeyword(r.Keywords, kwFilter)) continue;
                result.Add(r);
            }
            return result;
        }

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

        private static bool MatchesAnyKeyword(List<string> keywords, HashSet<string> wanted)
        {
            if (keywords == null) return false;
            for (var i = 0; i < keywords.Count; i++)
            {
                if (wanted.Contains(keywords[i])) return true;
            }
            return false;
        }

        private static SearchCoverage BuildCoverage(List<IndexedReferenceState> refs)
        {
            var cov = new SearchCoverage { ReferencesInScope = refs.Count };
            for (var i = 0; i < refs.Count; i++)
            {
                var r = refs[i];
                var hasWarning = false;
                var isStale = false;
                if (r.Diagnostics != null)
                {
                    for (var d = 0; d < r.Diagnostics.Count; d++)
                    {
                        var diag = r.Diagnostics[d];
                        if (diag.Severity == SidecarSeverity.Warning || diag.Severity == SidecarSeverity.Error)
                            hasWarning = true;
                        if (string.Equals(diag.Code, "stale", StringComparison.OrdinalIgnoreCase))
                            isStale = true;
                    }
                }
                if (hasWarning) cov.ReferencesWithWarnings++;
                if (isStale) cov.ReferencesStale++;

                if (string.Equals(r.Status, "indexed", StringComparison.OrdinalIgnoreCase) && r.ChunkCount > 0)
                {
                    cov.ReferencesIndexed++;
                }
                else if (string.Equals(r.Status, "missing_local", StringComparison.OrdinalIgnoreCase))
                {
                    cov.ReferencesMissingLocal++;
                    cov.UnsearchableReferenceIds.Add(r.ReferenceId);
                }
                else
                {
                    cov.ReferencesMissingText++;
                    cov.UnsearchableReferenceIds.Add(r.ReferenceId);
                }
            }
            return cov;
        }

        private static List<string> CollectQueries(SearchRequest request)
        {
            var list = new List<string>();
            if (request.Queries != null)
            {
                for (var i = 0; i < request.Queries.Count; i++)
                {
                    var q = request.Queries[i];
                    if (!string.IsNullOrWhiteSpace(q)) list.Add(q.Trim());
                }
            }
            return list;
        }

        private void PopulateNeighbours(int centerIdx, int window, List<PassageNeighbour> before, List<PassageNeighbour> after)
        {
            var center = Data.Chunks[centerIdx];
            for (var offset = 1; offset <= window; offset++)
            {
                var idx = centerIdx - offset;
                if (idx < 0) break;
                var c = Data.Chunks[idx];
                if (!SameNeighbourStream(center, c)) break;
                before.Insert(0, ToNeighbour(c));
            }

            for (var offset = 1; offset <= window; offset++)
            {
                var idx = centerIdx + offset;
                if (idx >= Data.Chunks.Count) break;
                var c = Data.Chunks[idx];
                if (!SameNeighbourStream(center, c)) break;
                after.Add(ToNeighbour(c));
            }
        }

        private static bool SameNeighbourStream(IndexedChunk a, IndexedChunk b) =>
            string.Equals(a.ReferenceId, b.ReferenceId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.SourceType, b.SourceType, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.LocationId ?? "", b.LocationId ?? "", StringComparison.OrdinalIgnoreCase);

        private static PassageNeighbour ToNeighbour(IndexedChunk c) => new PassageNeighbour
        {
            ChunkId = c.ChunkId,
            PdfPage = c.PdfPage,
            PrintedPage = c.PrintedPage,
            Text = c.Text,
        };

        private static string FormatShortCitation(IndexedReferenceState r)
        {
            if (r == null) return null;
            var author = r.Authors != null && r.Authors.Count > 0
                ? (r.Authors.Count > 1 ? r.Authors[0] + " et al." : r.Authors[0])
                : null;
            var year = string.IsNullOrWhiteSpace(r.Year) ? null : r.Year;
            var title = !string.IsNullOrWhiteSpace(r.ShortTitle) ? r.ShortTitle : r.Title;
            if (!string.IsNullOrWhiteSpace(title) && title.Length > 60)
                title = title.Substring(0, 60).TrimEnd() + "...";

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(author)) parts.Add(author);
            if (!string.IsNullOrWhiteSpace(year)) parts.Add(year);
            if (!string.IsNullOrWhiteSpace(title)) parts.Add(title);
            return parts.Count > 0 ? string.Join(" – ", parts) : r.ReferenceId;
        }
    }
}
