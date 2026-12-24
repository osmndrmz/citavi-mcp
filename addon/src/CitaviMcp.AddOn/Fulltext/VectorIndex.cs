using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace CitaviMcp.AddOn.Fulltext
{
    /// <summary>
    /// Persisted passage embeddings for semantic search (ADR 0003, Phase 3). Vectors are int8-quantized and
    /// keyed by a hash of the embedded text, so unchanged passages survive a re-index without being embedded again.
    /// The file is append-only: an interrupted build loses at most the record being written. Pure BCL only.
    /// </summary>
    public sealed class VectorIndex
    {
        private const string Magic = "CMVX";
        private const int FormatVersion = 1;
        private const int KeyBytes = 16;

        /// <summary>Passages shorter than this carry too little meaning to embed (page numbers, stray OCR).</summary>
        public const int MinTextLength = 20;

        private readonly ConcurrentDictionary<Guid, sbyte[]> _vectors = new ConcurrentDictionary<Guid, sbyte[]>();
        private readonly object _writeLock = new object();
        private readonly string _path;

        public string Model { get; }
        public int Dimension { get; private set; }
        public int Count => _vectors.Count;

        private VectorIndex(string path, string model)
        {
            _path = path;
            Model = model;
        }

        public static string GetFilePath(string projectName, string baseDir = null) =>
            Path.Combine(IndexStore.GetProjectDir(projectName, baseDir), "vectors.bin");

        /// <summary>True when the project has vectors of exactly this model.</summary>
        public static bool Exists(string projectName, string model, string baseDir = null)
        {
            var path = GetFilePath(projectName, baseDir);
            if (!File.Exists(path)) return false;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var br = new BinaryReader(fs, Encoding.UTF8))
                return ReadHeader(br, model) > 0;
        }

        /// <summary>
        /// Opens the vectors of a project. Vectors of another model are not comparable, so a file written
        /// with a different model (or an unreadable one) is ignored and replaced on the next <see cref="Add"/>.
        /// </summary>
        public static VectorIndex Open(string projectName, string model, string baseDir = null)
        {
            var index = new VectorIndex(GetFilePath(projectName, baseDir), model);
            index.Load();
            return index;
        }

        /// <summary>Text as sent to the embedding model, or null when the passage is not worth embedding.</summary>
        public static string TextForEmbedding(string text)
        {
            var clean = Normalizer.CleanForEmbedding(text);
            return clean.Length < MinTextLength ? null : clean;
        }

        public static Guid KeyOf(string embeddingText)
        {
            using (var sha = SHA256.Create())
            {
                var key = new byte[KeyBytes];
                Array.Copy(sha.ComputeHash(Encoding.UTF8.GetBytes(embeddingText)), key, KeyBytes);
                return new Guid(key);
            }
        }

        public bool Contains(Guid key) => _vectors.ContainsKey(key);

        /// <summary>Quantizes, stores and appends a batch of vectors to disk.</summary>
        public void Add(IReadOnlyList<KeyValuePair<Guid, float[]>> batch)
        {
            if (batch == null || batch.Count == 0) return;
            lock (_writeLock)
            {
                var isNew = Dimension == 0;
                if (isNew) Dimension = batch[0].Value.Length;

                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                using (var fs = new FileStream(_path, isNew ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.Read))
                using (var bw = new BinaryWriter(fs, Encoding.UTF8))
                {
                    if (isNew)
                    {
                        bw.Write(Encoding.ASCII.GetBytes(Magic));
                        bw.Write(FormatVersion);
                        bw.Write(Model);
                        bw.Write(Dimension);
                    }

                    for (var i = 0; i < batch.Count; i++)
                    {
                        if (batch[i].Value.Length != Dimension)
                            throw new InvalidDataException($"Embedding has {batch[i].Value.Length} dimensions, expected {Dimension}.");
                        if (_vectors.ContainsKey(batch[i].Key)) continue;

                        var quantized = Quantize(batch[i].Value);
                        bw.Write(batch[i].Key.ToByteArray());
                        bw.Write((byte[])(Array)quantized);
                        _vectors[batch[i].Key] = quantized;
                    }
                }
            }
        }

        /// <summary>Cosine similarity of each key to the closest query vector; NaN where a key has no vector yet.</summary>
        public float[] Similarities(IReadOnlyList<float[]> queries, Guid[] keys)
        {
            var quantized = new List<sbyte[]>(queries.Count);
            for (var q = 0; q < queries.Count; q++)
            {
                if (queries[q].Length != Dimension)
                    throw new InvalidDataException($"Query embedding has {queries[q].Length} dimensions, expected {Dimension}.");
                quantized.Add(Quantize(queries[q]));
            }

            var result = new float[keys.Length];
            Parallel.For(0, keys.Length, i =>
            {
                var best = float.NaN;
                if (keys[i] != Guid.Empty && _vectors.TryGetValue(keys[i], out var vector))
                {
                    for (var q = 0; q < quantized.Count; q++)
                    {
                        var sim = Cosine(quantized[q], vector);
                        if (float.IsNaN(best) || sim > best) best = sim;
                    }
                }
                result[i] = best;
            });
            return result;
        }

        private void Load()
        {
            if (!File.Exists(_path)) return;

            long validLength;
            using (var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var br = new BinaryReader(fs, Encoding.UTF8))
            {
                Dimension = ReadHeader(br, Model);
                if (Dimension == 0) return;

                validLength = fs.Position;
                while (true)
                {
                    var key = br.ReadBytes(KeyBytes);
                    if (key.Length < KeyBytes) break;
                    var raw = br.ReadBytes(Dimension);
                    if (raw.Length < Dimension) break;
                    _vectors[new Guid(key)] = (sbyte[])(Array)raw;
                    validLength = fs.Position;
                }
            }

            // Drop a half-written last record so that later appends stay aligned.
            if (new FileInfo(_path).Length > validLength)
            {
                using (var fs = new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.Read))
                    fs.SetLength(validLength);
            }
        }

        /// <summary>Returns the vector dimension, or 0 when the file is unreadable or belongs to another model.</summary>
        private static int ReadHeader(BinaryReader br, string model)
        {
            try
            {
                if (Encoding.ASCII.GetString(br.ReadBytes(4)) != Magic || br.ReadInt32() != FormatVersion) return 0;
                return string.Equals(br.ReadString(), model, StringComparison.Ordinal) ? Math.Max(0, br.ReadInt32()) : 0;
            }
            catch (EndOfStreamException)
            {
                return 0;
            }
        }

        private static sbyte[] Quantize(float[] vector)
        {
            var max = 0f;
            for (var i = 0; i < vector.Length; i++) max = Math.Max(max, Math.Abs(vector[i]));
            var result = new sbyte[vector.Length];
            if (max <= 0f) return result;
            var scale = 127f / max;
            for (var i = 0; i < vector.Length; i++) result[i] = (sbyte)Math.Round(vector[i] * scale);
            return result;
        }

        private static float Cosine(sbyte[] a, sbyte[] b)
        {
            int dot = 0, normA = 0, normB = 0;
            for (var i = 0; i < a.Length; i++)
            {
                int x = a[i], y = b[i];
                dot += x * y;
                normA += x * x;
                normB += y * y;
            }
            return normA == 0 || normB == 0 ? 0f : (float)(dot / Math.Sqrt((double)normA * normB));
        }
    }
}
