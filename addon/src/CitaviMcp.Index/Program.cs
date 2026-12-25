using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using CitaviMcp.AddOn.Fulltext;

namespace CitaviMcp.Index
{
    /// <summary>
    /// Standalone x64 local daemon owning fulltext indexing and BM25 lexical search (ADR 0003).
    /// </summary>
    internal static class Program
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private static readonly ConcurrentDictionary<string, Bm25Index> IndexCache =
            new ConcurrentDictionary<string, Bm25Index>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, BuildJob> ActiveBuilds =
            new ConcurrentDictionary<string, BuildJob>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, SemanticIndex> SemanticIndexes =
            new Dictionary<string, SemanticIndex>(StringComparer.OrdinalIgnoreCase);

        private const int MaxPinpoints = 10;

        private static IndexSettings _settings;
        private static HttpListener _listener;
        private static readonly ManualResetEventSlim ShutdownSignal = new ManualResetEventSlim(false);

        private sealed class BuildJob
        {
            public CancellationTokenSource Cts = new CancellationTokenSource();
            public Task Completion;
            public readonly object Sync = new object();
            public IndexBuildSummary Summary;
            public volatile bool Semantic;
        }

        private static int Main(string[] args)
        {
            _settings = AddonRpcClient.LoadSettings();
            if (_settings == null)
            {
                Console.Error.WriteLine("citavi-index: config.json not found or token missing.");
                return 1;
            }

            var port = ParsePortArg(args) ?? _settings.IndexPort;
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{port}/");
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();

            var acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "CitaviIndex.Http" };
            acceptThread.Start();

            ShutdownSignal.Wait();
            try { _listener.Stop(); } catch { /* ignore */ }
            return 0;
        }

        private static int? ParsePortArg(string[] args)
        {
            if (args == null) return null;
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--port", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(args[i + 1], out var p) && p > 0)
                {
                    return p;
                }
            }
            return null;
        }

        private static void AcceptLoop()
        {
            while (_listener != null && _listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = _listener.GetContext(); }
                catch (HttpListenerException) { return; }
                catch (ObjectDisposedException) { return; }

                ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
            }
        }

        private static void Handle(HttpListenerContext ctx)
        {
            var status = 200;
            object responseObj;
            try
            {
                if (!IPAddress.IsLoopback(ctx.Request.RemoteEndPoint.Address))
                    throw new HttpError(403, "forbidden", "Only local connections are allowed.");

                var origin = ctx.Request.Headers["Origin"];
                if (!string.IsNullOrEmpty(origin) && !IsLocalOrigin(origin))
                    throw new HttpError(403, "forbidden", "Requests from web pages are not allowed.");

                var auth = ctx.Request.Headers["Authorization"] ?? string.Empty;
                if (!FixedTimeEquals(auth, "Bearer " + _settings.Token))
                    throw new HttpError(401, "unauthorized", "Missing or invalid token.");

                if (ctx.Request.HttpMethod != "POST")
                    throw new HttpError(405, "method_not_allowed", "Use POST.");

                string body;
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                    body = reader.ReadToEnd();

                var req = string.IsNullOrWhiteSpace(body)
                    ? new Dictionary<string, object>()
                    : Json.Deserialize<Dictionary<string, object>>(body) ?? new Dictionary<string, object>();

                var path = ctx.Request.Url.AbsolutePath.TrimEnd('/');
                responseObj = Dispatch(path, req);
            }
            catch (HttpError ex)
            {
                status = ex.Status;
                responseObj = new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = new Dictionary<string, object> { ["code"] = ex.Code, ["message"] = ex.Message },
                };
            }
            catch (Exception ex)
            {
                status = 500;
                responseObj = new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = new Dictionary<string, object> { ["code"] = "internal_error", ["message"] = ex.GetType().Name + ": " + ex.Message },
                };
                Log("Request " + ctx.Request.Url.AbsolutePath + " failed: " + ex);
            }

            try
            {
                var bytes = Encoding.UTF8.GetBytes(Json.Serialize(responseObj));
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.Close();
            }
            catch
            {
                // Ignore client disconnect.
            }
        }

        private static object Dispatch(string path, Dictionary<string, object> req)
        {
            switch (path)
            {
                case "/health":
                    return new Dictionary<string, object>
                    {
                        ["ok"] = true,
                        ["pid"] = Process.GetCurrentProcess().Id,
                        ["version"] = Assembly.GetExecutingAssembly().GetName().Version.ToString(3),
                    };

                case "/shutdown":
                    foreach (var job in ActiveBuilds.Values)
                    {
                        try { job.Cts.Cancel(); } catch { /* ignore */ }
                    }
                    ShutdownSignal.Set();
                    return new Dictionary<string, object> { ["ok"] = true, ["stopping"] = true };

                case "/index/build":
                    return HandleBuild(req);

                case "/index/status":
                    return HandleStatus(req);

                case "/index/search":
                    return HandleSearch(req);

                case "/index/passage":
                    return HandlePassage(req);

                case "/index/clear":
                    return HandleClear(req);

                case "/index/cancel":
                    return HandleCancel(req);

                default:
                    throw new HttpError(404, "not_found", $"Unknown endpoint '{path}'.");
            }
        }

        private static object HandleBuild(Dictionary<string, object> req)
        {
            var project = RequireProject(req);
            var force = GetBool(req, "force", false);
            var semantic = GetBool(req, "semantic", false);
            if (semantic) RequireEmbeddingClient();
            var waitSeconds = Math.Max(0, Math.Min(300, GetInt(req, "waitSeconds", 10)));
            var options = new IndexBuildOptions
            {
                Force = force,
                Category = GetStr(req, "category"),
                ReferenceIds = GetStrList(req, "referenceIds"),
            };
            var excludeFiles = GetStrList(req, "excludeFiles");
            var includeFiles = GetStrList(req, "includeFiles");
            var filesNamed = excludeFiles.Count > 0 || includeFiles.Count > 0;
            if (filesNamed && !string.IsNullOrWhiteSpace(options.Category))
                throw new HttpError(400, "bad_request", "exclude_files and include_files cannot be combined with category.");

            if (ActiveBuilds.TryGetValue(project, out var existingJob) &&
                existingJob.Completion != null && !existingJob.Completion.IsCompleted)
            {
                if (filesNamed)
                    throw new HttpError(409, "build_running", "An index build is running. Name the files again when it has finished.");
                if (semantic) existingJob.Semantic = true;
                if (waitSeconds > 0) existingJob.Completion.Wait(TimeSpan.FromSeconds(waitSeconds));
                lock (existingJob.Sync)
                {
                    return new Dictionary<string, object> { ["ok"] = true, ["alreadyRunning"] = true, ["build"] = ToBuildJson(existingJob.Summary) };
                }
            }

            var job = new BuildJob
            {
                Semantic = semantic,
                Summary = new IndexBuildSummary { ProjectName = project, State = "running" },
            };
            ActiveBuilds[project] = job;

            job.Completion = Task.Run(() =>
            {
                try
                {
                    var rpc = new AddonRpcClient(_settings.Port, _settings.Token);
                    var manifest = rpc.FetchManifest(project);
                    if (filesNamed)
                    {
                        var affected = ExcludedFiles.Update(manifest, excludeFiles, includeFiles);
                        options.ReferenceIds = options.ReferenceIds.Union(affected, StringComparer.OrdinalIgnoreCase).ToList();
                    }
                    ExcludedFiles.Apply(manifest);
                    var existing = IndexCache.TryGetValue(project, out var cached)
                        ? cached.Data
                        : IndexStore.Load(project);
                    var extractor = new RemotePdfTextExtractor(rpc, manifest);

                    var result = IndexBuilder.Build(
                        manifest,
                        existing,
                        extractor,
                        options,
                        IndexStore.DefaultBaseDir,
                        job.Cts.Token,
                        progress => { lock (job.Sync) { job.Summary = progress; } });

                    IndexCache[project] = new Bm25Index(result.Index);
                    lock (job.Sync) { job.Summary = result.Summary; }
                    GetSemantic(project, job.Semantic)?.Start();
                }
                catch (OperationCanceledException)
                {
                    var partial = IndexStore.Load(project);
                    if (partial != null) IndexCache[project] = new Bm25Index(partial);
                    lock (job.Sync)
                    {
                        job.Summary.State = "cancelled";
                        job.Summary.CurrentReference = null;
                    }
                }
                catch (Exception ex)
                {
                    Log("Index build failed: " + ex);
                    lock (job.Sync)
                    {
                        job.Summary.State = "failed";
                        job.Summary.Error = ex.GetType().Name + ": " + ex.Message;
                        job.Summary.CurrentReference = null;
                    }
                }
            });

            if (waitSeconds > 0) job.Completion.Wait(TimeSpan.FromSeconds(waitSeconds));
            lock (job.Sync)
            {
                return new Dictionary<string, object>
                {
                    ["ok"] = true,
                    ["build"] = ToBuildJson(job.Summary),
                };
            }
        }

        private static object HandleStatus(Dictionary<string, object> req)
        {
            var project = RequireProject(req);
            var referenceId = GetStr(req, "referenceId");
            var includeRefs = GetBool(req, "includeReferences", false);

            var index = GetOrLoadIndex(project);
            ActiveBuilds.TryGetValue(project, out var job);

            object buildJson = null;
            if (job != null)
            {
                lock (job.Sync) { buildJson = ToBuildJson(job.Summary); }
            }

            if (index == null)
            {
                return new Dictionary<string, object>
                {
                    ["ok"] = true,
                    ["project"] = project,
                    ["exists"] = false,
                    ["build"] = buildJson,
                    ["indexPath"] = IndexStore.GetIndexFilePath(project),
                };
            }

            var data = index.Data;
            var result = new Dictionary<string, object>
            {
                ["ok"] = true,
                ["project"] = data.ProjectName,
                ["exists"] = true,
                ["lastBuiltUtc"] = data.LastBuiltUtc,
                ["indexPath"] = IndexStore.GetIndexFilePath(project),
                ["totalReferences"] = data.References.Count,
                ["indexedReferences"] = data.References.Count(r => string.Equals(r.Status, "indexed", StringComparison.OrdinalIgnoreCase) && r.ChunkCount > 0),
                ["missingTextReferences"] = data.References.Count(r => string.Equals(r.Status, "no_text", StringComparison.OrdinalIgnoreCase)),
                ["missingLocalReferences"] = data.References.Count(r => string.Equals(r.Status, "missing_local", StringComparison.OrdinalIgnoreCase)),
                ["errorReferences"] = data.References.Count(r => string.Equals(r.Status, "error", StringComparison.OrdinalIgnoreCase)),
                ["sidecarReferences"] = data.References.Count(r => string.Equals(r.TextSource, TextSource.Sidecar, StringComparison.OrdinalIgnoreCase)),
                ["totalChunks"] = data.Chunks.Count,
                ["semantic"] = GetSemantic(project)?.StatusJson(),
                ["excludedFiles"] = ExcludedFiles.Load(project).Select(f => new Dictionary<string, object>
                {
                    ["locationId"] = f.LocationId,
                    ["referenceId"] = f.ReferenceId,
                    ["fileName"] = f.FileName,
                }).ToList(),
                ["build"] = buildJson,
            };

            if (!string.IsNullOrWhiteSpace(referenceId))
            {
                if (!data.RefById.TryGetValue(referenceId, out var refState))
                    throw new HttpError(404, "not_found", $"Reference '{referenceId}' not found in index.");
                result["reference"] = ToReferenceStatusJson(refState);
            }
            else if (includeRefs)
            {
                result["references"] = data.References.Select(ToReferenceStatusJson).ToList();
            }
            else
            {
                result["flaggedReferences"] = data.References
                    .Where(r => !string.Equals(r.Status, "indexed", StringComparison.OrdinalIgnoreCase) || (r.Diagnostics != null && r.Diagnostics.Count > 0))
                    .Take(50)
                    .Select(ToReferenceStatusJson)
                    .ToList();
            }

            return result;
        }

        private static object HandleSearch(Dictionary<string, object> req)
        {
            var project = RequireProject(req);
            var index = GetOrLoadIndex(project);
            if (index == null)
            {
                throw new HttpError(409, "index_not_built",
                    $"No fulltext index exists yet for '{project}'. Run citavi_index_build first.");
            }

            var queries = GetStrList(req, "queries");
            var singleQuery = GetStr(req, "query");
            if (!string.IsNullOrWhiteSpace(singleQuery) && !queries.Contains(singleQuery))
                queries.Insert(0, singleQuery);

            var mode = (GetStr(req, "mode") ?? "auto").ToLowerInvariant();
            if (mode != "auto" && mode != "lexical" && mode != "semantic")
                throw new HttpError(400, "bad_request", "mode must be auto, lexical or semantic.");

            var sr = new SearchRequest
            {
                UseLexical = mode != "semantic",
                Queries = queries,
                ReferenceIds = GetStrList(req, "referenceIds"),
                Category = GetStr(req, "category"),
                Keywords = GetStrList(req, "keywords"),
                Language = GetStr(req, "language"),
                SourceTypes = GetStrList(req, "sourceTypes"),
                Sections = GetStrList(req, "sections"),
                Limit = Math.Max(1, Math.Min(50, GetInt(req, "limit", 10))),
                PerReferenceLimit = Math.Max(0, Math.Min(20, GetInt(req, "perReferenceLimit", 0))),
                Context = Math.Max(0, Math.Min(3, GetInt(req, "context", 0))),
                MaxHitChars = Math.Max(100, GetInt(req, "maxHitChars", 1000)),
            };

            float[] similarities = null;
            List<float[]> queryVectors = null;
            Dictionary<string, object> semanticJson = null;
            var semantic = mode == "lexical" ? null : GetSemantic(project);
            if (semantic != null)
            {
                semanticJson = semantic.StatusJson();
                if (semantic.HasVectors && queries.Count > 0)
                {
                    try
                    {
                        similarities = semantic.Similarities(index, queries, out queryVectors);
                    }
                    catch (Exception ex)
                    {
                        if (mode == "semantic") throw new HttpError(503, "semantic_unavailable", ex.Message);
                        semanticJson["error"] = ex.Message;
                    }
                }
                semanticJson["used"] = similarities != null;
            }
            if (mode == "semantic") RequireEmbeddingClient();
            if (mode == "semantic" && similarities == null)
                throw new HttpError(409, "semantic_not_built", "No passage is embedded yet. Run citavi_index_build with semantic=true first.");

            var res = index.Search(sr, similarities);
            var pinpoints = GetBool(req, "pinpoint", false)
                ? Pinpoint(index, res.Hits, queries, similarities != null ? semantic : null, queryVectors)
                : new string[res.Hits.Count];
            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["project"] = project,
                ["totalCandidates"] = res.TotalCandidates,
                ["semantic"] = semanticJson,
                ["coverage"] = new Dictionary<string, object>
                {
                    ["referencesInScope"] = res.Coverage.ReferencesInScope,
                    ["referencesIndexed"] = res.Coverage.ReferencesIndexed,
                    ["referencesMissingText"] = res.Coverage.ReferencesMissingText,
                    ["referencesMissingLocal"] = res.Coverage.ReferencesMissingLocal,
                    ["referencesStale"] = res.Coverage.ReferencesStale,
                    ["referencesWithWarnings"] = res.Coverage.ReferencesWithWarnings,
                    ["unsearchableReferenceIds"] = res.Coverage.UnsearchableReferenceIds,
                },
                ["hits"] = res.Hits.Select((h, i) => new Dictionary<string, object>
                {
                    ["chunkId"] = h.ChunkId,
                    ["referenceId"] = h.ReferenceId,
                    ["shortCitation"] = h.ShortCitation,
                    ["pdfPage"] = h.PdfPage,
                    ["printedPage"] = h.PrintedPage,
                    ["section"] = h.Section,
                    ["language"] = h.Language,
                    ["textSource"] = h.TextSource,
                    ["sourceType"] = h.SourceType,
                    ["score"] = h.Score,
                    ["matchedBy"] = h.MatchedBy,
                    ["similarity"] = h.Similarity,
                    ["pinpoint"] = pinpoints[i],
                    ["text"] = h.Text,
                    ["truncated"] = h.Truncated,
                    ["secondaryClaim"] = h.SecondaryClaim,
                    ["contextBefore"] = h.ContextBefore.Select(ToNeighbourJson).ToList(),
                    ["contextAfter"] = h.ContextAfter.Select(ToNeighbourJson).ToList(),
                }).ToList(),
            };
        }

        /// <summary>The sentence of each leading hit that answers the query, verbatim, for a citation to the exact place.</summary>
        private static string[] Pinpoint(
            Bm25Index index, List<SearchHit> hits, List<string> queries, SemanticIndex semantic, List<float[]> queryVectors)
        {
            var result = new string[hits.Count];
            var pieces = hits.Take(MaxPinpoints)
                .Select(h => PassageSplitter.Split(index.Data.Chunks[index.Data.ChunkIndexById[h.ChunkId]].Text)).ToList();

            int[] best = null;
            if (semantic != null)
            {
                try { best = semantic.BestPieces(pieces, queryVectors); }
                catch (EmbeddingServiceException) { /* choose by words instead */ }
            }
            for (var i = 0; i < pieces.Count; i++)
            {
                var choice = best != null ? best[i] : PassageSplitter.BestByWords(pieces[i], queries);
                if (choice >= 0 && choice < pieces[i].Count) result[i] = pieces[i][choice];
            }
            return result;
        }

        private static object HandlePassage(Dictionary<string, object> req)
        {
            var project = RequireProject(req);
            var chunkId = GetStr(req, "chunkId");
            if (string.IsNullOrWhiteSpace(chunkId))
                throw new HttpError(400, "bad_request", "chunkId is required.");

            var window = Math.Max(0, Math.Min(5, GetInt(req, "window", 1)));
            var index = GetOrLoadIndex(project);
            if (index == null)
                throw new HttpError(409, "index_not_built", $"No fulltext index exists for '{project}'.");

            var passage = index.GetPassage(chunkId, window);
            if (passage == null)
                throw new HttpError(404, "not_found", $"Chunk '{chunkId}' not found.");

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["project"] = project,
                ["shortCitation"] = passage.ShortCitation,
                ["chunk"] = new Dictionary<string, object>
                {
                    ["chunkId"] = passage.Chunk.ChunkId,
                    ["referenceId"] = passage.Chunk.ReferenceId,
                    ["locationId"] = passage.Chunk.LocationId,
                    ["sourceType"] = passage.Chunk.SourceType,
                    ["pdfPage"] = passage.Chunk.PdfPage,
                    ["printedPage"] = passage.Chunk.PrintedPage,
                    ["section"] = passage.Chunk.Section,
                    ["language"] = passage.Chunk.Language,
                    ["textSource"] = passage.Chunk.TextSource,
                    ["paragraphIndex"] = passage.Chunk.ParagraphIndex,
                    ["text"] = passage.Chunk.Text,
                    ["secondaryClaim"] = passage.Chunk.SecondaryClaim,
                },
                ["before"] = passage.Before.Select(ToNeighbourJson).ToList(),
                ["after"] = passage.After.Select(ToNeighbourJson).ToList(),
            };
        }

        private static object HandleClear(Dictionary<string, object> req)
        {
            var project = RequireProject(req);
            if (ActiveBuilds.TryRemove(project, out var job))
            {
                try { job.Cts.Cancel(); } catch { /* ignore */ }
                try { job.Completion?.Wait(TimeSpan.FromSeconds(3)); } catch { /* ignore */ }
            }
            lock (SemanticIndexes)
            {
                if (SemanticIndexes.TryGetValue(project, out var semantic)) semantic.Stop();
                SemanticIndexes.Remove(project);
            }
            IndexCache.TryRemove(project, out _);
            IndexStore.Clear(project);
            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["project"] = project,
                ["cleared"] = true,
            };
        }

        private static object HandleCancel(Dictionary<string, object> req)
        {
            var project = RequireProject(req);
            var cancelling = false;
            if (ActiveBuilds.TryGetValue(project, out var job) &&
                job.Completion != null && !job.Completion.IsCompleted)
            {
                cancelling = true;
                try { job.Cts.Cancel(); } catch { /* ignore */ }
            }
            lock (SemanticIndexes)
            {
                if (SemanticIndexes.TryGetValue(project, out var semantic)) semantic.Stop(0);
            }
            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["project"] = project,
                ["cancelling"] = cancelling,
            };
        }

        /// <summary>Appends to the log of the add-on, so that both processes can be read in one place.</summary>
        private static void Log(string message)
        {
            try
            {
                var path = Path.Combine(Path.GetDirectoryName(AddonRpcClient.ConfigPath()), "citavi-mcp.log");
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [index] {message}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never break the index.
            }
        }

        private static Bm25Index GetOrLoadIndex(string project)
        {
            if (IndexCache.TryGetValue(project, out var cached)) return cached;
            var loaded = IndexStore.Load(project);
            if (loaded == null) return null;
            var index = new Bm25Index(loaded);
            IndexCache[project] = index;
            GetSemantic(project)?.Start(); // continue embedding that was interrupted when the process ended
            return index;
        }

        private static bool EmbeddingsOff => string.Equals(_settings.Embeddings, "off", StringComparison.OrdinalIgnoreCase);

        /// <summary>Reports a missing or contradictory embedding configuration before a long build starts.</summary>
        private static void RequireEmbeddingClient()
        {
            if (EmbeddingsOff)
                throw new HttpError(409, "embeddings_off", "Semantic search is switched off in config.json (\"embeddings\": \"off\").");
            try { new EmbeddingClient(_settings); }
            catch (InvalidOperationException ex) { throw new HttpError(409, "embeddings_config", ex.Message); }
        }

        /// <summary>
        /// Semantic index of a project, or null when it is not in use. A build with semantic=true switches it on for one
        /// project and one service: after a change of service or model nothing is embedded (or sent) until it is asked for again.
        /// </summary>
        private static SemanticIndex GetSemantic(string project, bool enable = false)
        {
            if (EmbeddingsOff) return null;
            lock (SemanticIndexes)
            {
                if (SemanticIndexes.TryGetValue(project, out var existing)) return existing;

                EmbeddingClient client;
                try { client = new EmbeddingClient(_settings); }
                catch (InvalidOperationException) { return null; } // reported by RequireEmbeddingClient
                if (!enable && !VectorIndex.Exists(project, client.VectorSpace)) return null;

                var created = new SemanticIndex(
                    project, client, () => IndexCache.TryGetValue(project, out var current) ? current : null);
                SemanticIndexes[project] = created;
                return created;
            }
        }

        private static Dictionary<string, object> ToBuildJson(IndexBuildSummary s) => new Dictionary<string, object>
        {
            ["project"] = s.ProjectName,
            ["state"] = s.State,
            ["totalReferences"] = s.TotalReferences,
            ["processedReferences"] = s.ProcessedReferences,
            ["reusedReferences"] = s.ReusedReferences,
            ["indexedReferences"] = s.IndexedReferences,
            ["missingTextReferences"] = s.MissingTextReferences,
            ["missingLocalReferences"] = s.MissingLocalReferences,
            ["errorReferences"] = s.ErrorReferences,
            ["totalChunks"] = s.TotalChunks,
            ["currentReference"] = s.CurrentReference,
            ["lastBuiltUtc"] = s.LastBuiltUtc,
            ["error"] = s.Error,
        };

        private static Dictionary<string, object> ToReferenceStatusJson(IndexedReferenceState r) => new Dictionary<string, object>
        {
            ["referenceId"] = r.ReferenceId,
            ["shortTitle"] = r.ShortTitle,
            ["title"] = r.Title,
            ["status"] = r.Status,
            ["textSource"] = r.TextSource,
            ["sidecarPath"] = r.SidecarPath,
            ["chunkCount"] = r.ChunkCount,
            ["error"] = r.Error,
            ["diagnostics"] = (r.Diagnostics ?? new List<SidecarDiagnostic>()).Select(d => new Dictionary<string, object>
            {
                ["code"] = d.Code,
                ["severity"] = d.Severity.ToString().ToLowerInvariant(),
                ["message"] = d.Message,
                ["page"] = d.Page,
            }).ToList(),
        };

        private static Dictionary<string, object> ToNeighbourJson(PassageNeighbour n) => new Dictionary<string, object>
        {
            ["chunkId"] = n.ChunkId,
            ["pdfPage"] = n.PdfPage,
            ["printedPage"] = n.PrintedPage,
            ["text"] = n.Text,
        };

        private static string RequireProject(Dictionary<string, object> req)
        {
            var project = GetStr(req, "project");
            if (string.IsNullOrWhiteSpace(project))
                throw new HttpError(400, "bad_request", "project is required.");
            return project;
        }

        private static string GetStr(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out var v) && v != null ? v.ToString() : null;

        private static int GetInt(Dictionary<string, object> d, string key, int fallback) =>
            d != null && d.TryGetValue(key, out var v) && v != null && int.TryParse(v.ToString(), out var n) ? n : fallback;

        private static bool GetBool(Dictionary<string, object> d, string key, bool fallback) =>
            d != null && d.TryGetValue(key, out var v) && v is bool b ? b : fallback;

        private static List<string> GetStrList(Dictionary<string, object> d, string key)
        {
            var list = new List<string>();
            if (d == null || !d.TryGetValue(key, out var v) || !(v is IEnumerable en)) return list;
            foreach (var item in en)
            {
                var s = item?.ToString();
                if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
            }
            return list;
        }

        private static bool IsLocalOrigin(string origin) =>
            Uri.TryCreate(origin, UriKind.Absolute, out var u) &&
            (u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || u.Host == "127.0.0.1");

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            var diff = a.Length ^ b.Length;
            for (var i = 0; i < Math.Min(a.Length, b.Length); i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private sealed class HttpError : Exception
        {
            public int Status { get; }
            public string Code { get; }

            public HttpError(int status, string code, string message) : base(message)
            {
                Status = status;
                Code = code;
            }
        }
    }
}
