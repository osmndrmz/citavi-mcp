using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using CitaviMcp.AddOn.Fulltext;

namespace CitaviMcp.Index
{
    internal sealed class IndexSettings
    {
        public int Port { get; set; } = 8765;
        public int IndexPort { get; set; } = 8766;
        public string Token { get; set; }
        public string Embeddings { get; set; }
        public string EmbeddingModel { get; set; }
        public string EmbeddingUrl { get; set; }
        public string EmbeddingApiKey { get; set; }
    }

    internal sealed class AddonRpcClient
    {
        private const int DefaultPort = 8765;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        private readonly int _port;
        private readonly string _token;

        public AddonRpcClient(int port, string token)
        {
            _port = port;
            _token = token;
        }

        public static string ConfigPath()
        {
            var overridePath = Environment.GetEnvironmentVariable("CITAVI_MCP_CONFIG");
            if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath;

            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var roaming = Path.Combine(appData, "citavi-mcp", "config.json");
            if (File.Exists(roaming)) return roaming;

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var profileRoaming = Path.Combine(home, "AppData", "Roaming", "citavi-mcp", "config.json");
            if (File.Exists(profileRoaming)) return profileRoaming;

            return roaming;
        }

        public static IndexSettings LoadSettings()
        {
            var path = ConfigPath();
            if (!File.Exists(path)) return null;

            var raw = File.ReadAllText(path, Encoding.UTF8);
            var map = Json.Deserialize<Dictionary<string, object>>(raw);
            if (map == null) return null;

            var port = DefaultPort;
            if (map.TryGetValue("port", out var pVal) && pVal != null && int.TryParse(pVal.ToString(), out var parsedPort) && parsedPort > 0)
                port = parsedPort;

            var indexPort = port + 1;
            if (map.TryGetValue("indexPort", out var ipVal) && ipVal != null && int.TryParse(ipVal.ToString(), out var parsedIndexPort) && parsedIndexPort > 0)
                indexPort = parsedIndexPort;

            var token = map.TryGetValue("token", out var tVal) ? tVal as string : null;
            if (string.IsNullOrWhiteSpace(token)) return null;

            string Text(string key) => map.TryGetValue(key, out var v) ? v as string : null;
            return new IndexSettings
            {
                Port = port,
                IndexPort = indexPort,
                Token = token,
                Embeddings = Text("embeddings"),
                EmbeddingModel = Text("embeddingModel"),
                EmbeddingUrl = Text("embeddingUrl"),
                EmbeddingApiKey = Text("embeddingApiKey"),
            };
        }

        public Dictionary<string, object> Call(string method, object parameters, string projectName)
        {
            var payload = new Dictionary<string, object>
            {
                ["method"] = method,
                ["params"] = parameters ?? new Dictionary<string, object>(),
            };
            if (!string.IsNullOrWhiteSpace(projectName))
                payload["project"] = projectName;

            var body = Json.Serialize(payload);
            var bytes = Encoding.UTF8.GetBytes(body);

            var req = (HttpWebRequest)WebRequest.Create($"http://127.0.0.1:{_port}/rpc");
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.ContentLength = bytes.Length;
            req.Headers["Authorization"] = "Bearer " + _token;
            req.Timeout = 300000;
            req.Proxy = null;

            using (var stream = req.GetRequestStream())
                stream.Write(bytes, 0, bytes.Length);

            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    var text = reader.ReadToEnd();
                    var root = Json.Deserialize<Dictionary<string, object>>(text);
                    if (root == null || !TryBool(root, "ok"))
                    {
                        var err = GetDict(root, "error");
                        throw new InvalidOperationException(GetStr(err, "message") ?? "Add-on RPC failed.");
                    }
                    return GetDict(root, "result") ?? new Dictionary<string, object>();
                }
            }
            catch (WebException ex) when (ex.Response is HttpWebResponse errResp)
            {
                using (var reader = new StreamReader(errResp.GetResponseStream(), Encoding.UTF8))
                {
                    var errText = reader.ReadToEnd();
                    try
                    {
                        var root = Json.Deserialize<Dictionary<string, object>>(errText);
                        var err = GetDict(root, "error");
                        var msg = GetStr(err, "message");
                        if (!string.IsNullOrWhiteSpace(msg)) throw new InvalidOperationException(msg);
                    }
                    catch (InvalidOperationException)
                    {
                        throw;
                    }
                    catch
                    {
                        // Ignore non-JSON body.
                    }
                    throw new InvalidOperationException($"RPC HTTP {(int)errResp.StatusCode}: {errText}");
                }
            }
        }

        public ManifestDocument FetchManifest(string projectName)
        {
            var res = Call("index.manifest", new Dictionary<string, object>(), projectName);
            var doc = new ManifestDocument
            {
                ProjectName = GetStr(res, "projectName") ?? projectName,
                FulltextFolder = GetStr(res, "fulltextFolder"),
            };

            if (res.TryGetValue("references", out var refsObj) && refsObj is IEnumerable refsEnum)
            {
                foreach (var item in refsEnum)
                {
                    if (!(item is Dictionary<string, object> rm)) continue;
                    var mr = new ManifestReference
                    {
                        Id = GetStr(rm, "id"),
                        ShortTitle = GetStr(rm, "shortTitle"),
                        Title = GetStr(rm, "title"),
                        Year = GetStr(rm, "year"),
                        Authors = GetStrList(rm, "authors"),
                        Categories = GetStrList(rm, "categories"),
                        Keywords = GetStrList(rm, "keywords"),
                        Abstract = GetStr(rm, "abstract"),
                        Notes = GetStr(rm, "notes"),
                    };

                    if (rm.TryGetValue("attachments", out var attObj) && attObj is IEnumerable attEnum)
                    {
                        foreach (var aItem in attEnum)
                        {
                            if (!(aItem is Dictionary<string, object> am)) continue;
                            mr.Attachments.Add(new ManifestAttachment
                            {
                                LocationId = GetStr(am, "locationId"),
                                FileName = GetStr(am, "fileName"),
                                LocalPath = GetStr(am, "localPath"),
                                Storage = GetStr(am, "storage"),
                                AvailableLocally = TryBool(am, "availableLocally"),
                                FileSize = GetLong(am, "fileSize"),
                                LastWriteUtcTicks = GetLong(am, "lastWriteUtcTicks"),
                            });
                        }
                    }

                    if (rm.TryGetValue("knowledgeItems", out var kiObj) && kiObj is IEnumerable kiEnum)
                    {
                        foreach (var kItem in kiEnum)
                        {
                            if (!(kItem is Dictionary<string, object> km)) continue;
                            mr.KnowledgeItems.Add(new ManifestKnowledgeItem
                            {
                                Id = GetStr(km, "id"),
                                Type = GetStr(km, "type"),
                                CoreStatement = GetStr(km, "coreStatement"),
                                Text = GetStr(km, "text"),
                                PageRange = GetStr(km, "pageRange"),
                                Categories = GetStrList(km, "categories"),
                                Keywords = GetStrList(km, "keywords"),
                            });
                        }
                    }

                    doc.References.Add(mr);
                }
            }

            return doc;
        }

        private static string GetStr(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out var v) && v != null ? v.ToString() : null;

        private static bool TryBool(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out var v) && v is bool b && b;

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out var v) || v == null) return 0;
            return long.TryParse(v.ToString(), out var parsed) ? parsed : 0;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out var v) ? v as Dictionary<string, object> : null;

        private static List<string> GetStrList(Dictionary<string, object> d, string key)
        {
            var list = new List<string>();
            if (d == null || !d.TryGetValue(key, out var v) || !(v is IEnumerable en)) return list;
            foreach (var item in en)
            {
                if (item != null) list.Add(item.ToString());
            }
            return list;
        }
    }

    internal sealed class RemotePdfTextExtractor : IPdfTextExtractor
    {
        private readonly AddonRpcClient _rpc;
        private readonly string _projectName;
        private readonly Dictionary<string, (string ReferenceId, string LocationId)> _byLocalPath =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _pageCountCache =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public RemotePdfTextExtractor(AddonRpcClient rpc, ManifestDocument manifest)
        {
            _rpc = rpc;
            _projectName = manifest.ProjectName;
            for (var i = 0; i < manifest.References.Count; i++)
            {
                var r = manifest.References[i];
                for (var j = 0; j < r.Attachments.Count; j++)
                {
                    var a = r.Attachments[j];
                    if (!string.IsNullOrWhiteSpace(a.LocalPath))
                        _byLocalPath[a.LocalPath] = (r.Id, a.LocationId);
                }
            }
        }

        public int GetPageCount(string pdfPath)
        {
            if (_pageCountCache.TryGetValue(pdfPath, out var cached)) return cached;
            var res = CallPdfText(pdfPath, 1, 1, 0);
            var count = res.TryGetValue("pageCount", out var v) && v != null && int.TryParse(v.ToString(), out var n) ? n : 0;
            _pageCountCache[pdfPath] = count;
            return count;
        }

        public PdfExtractionResult Extract(string pdfPath, int fromPage, int toPage, int maxChars)
        {
            var res = CallPdfText(pdfPath, fromPage, toPage, maxChars);
            var pageCount = res.TryGetValue("pageCount", out var pc) && pc != null && int.TryParse(pc.ToString(), out var n) ? n : 0;
            var truncated = res.TryGetValue("truncated", out var tr) && tr is bool b && b;
            var pages = new List<PageText>();

            if (res.TryGetValue("pages", out var pagesObj) && pagesObj is IEnumerable pagesEnum)
            {
                foreach (var item in pagesEnum)
                {
                    if (!(item is Dictionary<string, object> pm)) continue;
                    var pNum = pm.TryGetValue("page", out var pv) && pv != null && int.TryParse(pv.ToString(), out var pn) ? pn : 0;
                    var label = pm.TryGetValue("label", out var lv) ? lv as string : null;
                    var text = pm.TryGetValue("text", out var tv) ? (tv as string ?? string.Empty) : string.Empty;
                    pages.Add(new PageText(pNum, label, text));
                }
            }

            _pageCountCache[pdfPath] = pageCount;
            return new PdfExtractionResult(pageCount, truncated, pages);
        }

        private Dictionary<string, object> CallPdfText(string pdfPath, int fromPage, int toPage, int maxChars)
        {
            if (!_byLocalPath.TryGetValue(pdfPath, out var ids))
                throw new InvalidOperationException($"PDF path '{pdfPath}' is not mapped in manifest.");

            return _rpc.Call("pdf.text", new Dictionary<string, object>
            {
                ["referenceId"] = ids.ReferenceId,
                ["locationId"] = ids.LocationId,
                ["fromPage"] = fromPage,
                ["toPage"] = toPage,
                ["maxChars"] = maxChars,
                ["ignoreSidecar"] = true,
            }, _projectName);
        }
    }
}
