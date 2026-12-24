using System;
using System.Collections.Generic;
using System.Threading;
using CitaviMcp.AddOn.Fulltext;

namespace CitaviMcp.Index
{
    /// <summary>
    /// Embeds the passages of one project in the background and answers semantic queries from what is embedded so far.
    /// Embedding tens of thousands of passages can take hours, so it runs apart from the lexical build: search and
    /// index updates stay available, and an interrupted run continues where it stopped.
    /// </summary>
    internal sealed class SemanticIndex
    {
        private const int BatchSize = 16;
        private const int PieceBatchSize = 64;
        private const int BatchTimeoutMs = 10 * 60 * 1000;
        private const int QueryTimeoutMs = 60 * 1000;

        private readonly EmbeddingClient _embedder;
        private readonly VectorIndex _vectors;
        private readonly Func<Bm25Index> _currentIndex;
        private readonly object _sync = new object();

        private CancellationTokenSource _cts;
        private Thread _worker;
        private string _state = "idle"; // idle | preparing | running | failed
        private string _error;

        public SemanticIndex(string project, EmbeddingClient embedder, Func<Bm25Index> currentIndex)
        {
            _embedder = embedder;
            _vectors = VectorIndex.Open(project, embedder.VectorSpace);
            _currentIndex = currentIndex;
        }

        /// <summary>Starts embedding missing passages unless a run is already active.</summary>
        public void Start()
        {
            lock (_sync)
            {
                if (_worker != null && _worker.IsAlive) return;
                _cts = new CancellationTokenSource();
                _error = null;
                _state = "preparing";
                var token = _cts.Token;
                _worker = new Thread(() => Run(token))
                {
                    IsBackground = true,
                    Name = "CitaviIndex.Embed",
                    Priority = ThreadPriority.BelowNormal,
                };
                _worker.Start();
            }
        }

        /// <summary>Stops the run and waits for the batch in progress to be abandoned.</summary>
        public void Stop(int waitMs = 3000)
        {
            Thread worker;
            lock (_sync)
            {
                _cts?.Cancel();
                worker = _worker;
            }
            worker?.Join(waitMs);
        }

        /// <summary>Similarity per chunk of <paramref name="index"/>; throws when the model cannot be reached.</summary>
        public float[] Similarities(Bm25Index index, IReadOnlyList<string> queries, out List<float[]> queryVectors)
        {
            _embedder.EnsureServer();
            queryVectors = new List<float[]>(queries.Count);
            for (var i = 0; i < queries.Count; i++)
                queryVectors.Add(_embedder.EmbedQuery(Normalizer.CleanForEmbedding(queries[i]), QueryTimeoutMs));
            return _vectors.Similarities(queryVectors, index.VectorKeys);
        }

        /// <summary>For each hit, the index of the piece closest in meaning to a query.</summary>
        public int[] BestPieces(IReadOnlyList<List<string>> piecesPerHit, IReadOnlyList<float[]> queryVectors)
        {
            var texts = new List<string>();
            foreach (var pieces in piecesPerHit)
                foreach (var piece in pieces) texts.Add(Normalizer.CleanForEmbedding(piece));

            var vectors = new List<float[]>(texts.Count);
            for (var start = 0; start < texts.Count; start += PieceBatchSize)
                vectors.AddRange(_embedder.EmbedPassages(
                    texts.GetRange(start, Math.Min(PieceBatchSize, texts.Count - start)), QueryTimeoutMs, CancellationToken.None, maxAttempts: 1));

            var best = new int[piecesPerHit.Count];
            var offset = 0;
            for (var h = 0; h < best.Length; h++)
            {
                var bestSimilarity = double.MinValue;
                for (var p = 0; p < piecesPerHit[h].Count; p++)
                {
                    for (var q = 0; q < queryVectors.Count; q++)
                    {
                        var similarity = Cosine(vectors[offset + p], queryVectors[q]);
                        if (similarity <= bestSimilarity) continue;
                        bestSimilarity = similarity;
                        best[h] = p;
                    }
                }
                offset += piecesPerHit[h].Count;
            }
            return best;
        }

        private static double Cosine(float[] a, float[] b)
        {
            double dot = 0, normA = 0, normB = 0;
            for (var i = 0; i < a.Length; i++)
            {
                dot += a[i] * b[i];
                normA += a[i] * a[i];
                normB += b[i] * b[i];
            }
            return normA == 0 || normB == 0 ? 0 : dot / Math.Sqrt(normA * normB);
        }

        public bool HasVectors => _vectors.Count > 0;

        public Dictionary<string, object> StatusJson()
        {
            var total = 0;
            var embedded = 0;
            var keys = _currentIndex()?.VectorKeys ?? new Guid[0];
            for (var i = 0; i < keys.Length; i++)
            {
                if (keys[i] == Guid.Empty) continue;
                total++;
                if (_vectors.Contains(keys[i])) embedded++;
            }
            lock (_sync)
            {
                return new Dictionary<string, object>
                {
                    ["state"] = _state,
                    ["model"] = _embedder.Model,
                    ["remote"] = _embedder.IsRemote,
                    ["embeddedChunks"] = embedded,
                    ["totalChunks"] = total,
                    ["error"] = _error,
                };
            }
        }

        private void Run(CancellationToken ct)
        {
            try
            {
                _embedder.EnsureServer();
                SetState("running");

                // The index may be rebuilt meanwhile, so look for missing passages again until none is left.
                while (!ct.IsCancellationRequested && EmbedMissing(_currentIndex(), ct)) { }
                SetState("idle");
            }
            catch (Exception ex)
            {
                lock (_sync)
                {
                    _state = ct.IsCancellationRequested ? "idle" : "failed";
                    _error = ct.IsCancellationRequested ? null : ex.Message;
                }
            }
        }

        /// <summary>Returns true when the pass did work and another one may be needed.</summary>
        private bool EmbedMissing(Bm25Index index, CancellationToken ct)
        {
            if (index == null) return false;

            var pending = PendingChunks(index);
            for (var start = 0; start < pending.Count; start += BatchSize)
            {
                if (ct.IsCancellationRequested || !ReferenceEquals(index, _currentIndex())) return true;

                var count = Math.Min(BatchSize, pending.Count - start);
                var texts = new List<string>(count);
                for (var i = 0; i < count; i++)
                    texts.Add(VectorIndex.TextForEmbedding(index.Data.Chunks[pending[start + i]].Text));

                var vectors = _embedder.EmbedPassages(texts, BatchTimeoutMs, ct);
                if (ct.IsCancellationRequested) return true;

                var batch = new List<KeyValuePair<Guid, float[]>>(count);
                for (var i = 0; i < count; i++)
                    batch.Add(new KeyValuePair<Guid, float[]>(index.VectorKeys[pending[start + i]], vectors[i]));
                _vectors.Add(batch);
            }
            return pending.Count > 0;
        }

        /// <summary>Missing passages, the user's own knowledge items first.</summary>
        private List<int> PendingChunks(Bm25Index index)
        {
            var own = new List<int>();
            var pages = new List<int>();
            var seen = new HashSet<Guid>();
            var keys = index.VectorKeys;
            for (var i = 0; i < keys.Length; i++)
            {
                if (keys[i] == Guid.Empty || _vectors.Contains(keys[i]) || !seen.Add(keys[i])) continue;
                (index.Data.Chunks[i].SourceType == "page" ? pages : own).Add(i);
            }
            own.AddRange(pages);
            return own;
        }

        private void SetState(string state)
        {
            lock (_sync) { _state = state; }
        }
    }
}
