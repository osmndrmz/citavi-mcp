using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CitaviMcp.Index
{
    /// <summary>
    /// Computes text embeddings through an OpenAI-compatible <c>/embeddings</c> API: a model on this computer
    /// (Ollama, LM Studio, ...) or a remote service. A remote address is accepted only with "embeddings": "endpoint",
    /// so the text of licensed sources never leaves the machine by accident (ADR 0003, "Remote services").
    /// </summary>
    internal sealed class EmbeddingClient
    {
        private const string OllamaUrl = "http://127.0.0.1:11434/v1";
        private const string DefaultLocalModel = "bge-m3";
        private const string ApiKeyVariable = "CITAVI_MCP_EMBEDDING_API_KEY";

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private static readonly object StartLock = new object();

        private readonly Uri _baseUri;
        private readonly string _apiKey;

        public string Model { get; }
        public bool IsRemote => !_baseUri.IsLoopback;

        /// <summary>Identifies which vectors are comparable, and which service the user has agreed to for a project.</summary>
        public string VectorSpace => IsRemote ? _baseUri.AbsoluteUri + "|" + Model : Model;

        public EmbeddingClient(IndexSettings settings)
        {
            var endpointMode = string.Equals(settings.Embeddings, "endpoint", StringComparison.OrdinalIgnoreCase);
            if (endpointMode && (string.IsNullOrWhiteSpace(settings.EmbeddingUrl) || string.IsNullOrWhiteSpace(settings.EmbeddingModel)))
                throw new InvalidOperationException("\"embeddings\": \"endpoint\" needs embeddingUrl and embeddingModel in config.json.");

            var url = string.IsNullOrWhiteSpace(settings.EmbeddingUrl) ? OllamaUrl : settings.EmbeddingUrl.Trim().TrimEnd('/');
            if (!Uri.TryCreate(url, UriKind.Absolute, out _baseUri) ||
                (_baseUri.Scheme != Uri.UriSchemeHttp && _baseUri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("embeddingUrl in config.json is not a valid http(s) address.");
            if (IsRemote && !endpointMode)
                throw new InvalidOperationException("embeddingUrl points to a remote service. Set \"embeddings\": \"endpoint\" in config.json to allow sending text there.");
            if (IsRemote && _baseUri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("A remote embeddingUrl must use https.");

            Model = string.IsNullOrWhiteSpace(settings.EmbeddingModel) ? DefaultLocalModel : settings.EmbeddingModel.Trim();
            var fromEnvironment = Environment.GetEnvironmentVariable(ApiKeyVariable);
            _apiKey = string.IsNullOrWhiteSpace(fromEnvironment) ? settings.EmbeddingApiKey : fromEnvironment;
        }

        public float[] EmbedQuery(string text, int timeoutMs) =>
            Embed(new[] { Prefix(forQuery: true) + text }, timeoutMs)[0];

        /// <summary>Embeds a batch; waits and retries when the service is busy or limits the request rate.</summary>
        public List<float[]> EmbedPassages(IReadOnlyList<string> texts, int timeoutMs, CancellationToken ct, int maxAttempts = 5)
        {
            var input = new string[texts.Count];
            for (var i = 0; i < input.Length; i++) input[i] = Prefix(forQuery: false) + texts[i];

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return Embed(input, timeoutMs);
                }
                catch (EmbeddingServiceException ex) when (ex.IsTransient && attempt < maxAttempts)
                {
                    ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Max(ex.RetryAfterSeconds, 1 << attempt)));
                    ct.ThrowIfCancellationRequested();
                }
            }
        }

        /// <summary>Starts Ollama when it is the configured service, installed, and not running yet.</summary>
        public void EnsureServer()
        {
            if (_baseUri.AbsoluteUri != new Uri(OllamaUrl).AbsoluteUri || IsReachable()) return;
            lock (StartLock)
            {
                if (IsReachable()) return;

                var exe = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe");
                if (!File.Exists(exe))
                    throw new InvalidOperationException(
                        "No embedding service: Ollama is not running and was not found. Install it, or set embeddingUrl in config.json.");

                Process.Start(new ProcessStartInfo { FileName = exe, Arguments = "serve", UseShellExecute = false, CreateNoWindow = true });
                var deadline = DateTime.UtcNow.AddSeconds(20);
                while (DateTime.UtcNow < deadline)
                {
                    if (IsReachable()) return;
                    Thread.Sleep(250);
                }
                throw new InvalidOperationException("Ollama was started but did not answer within 20 seconds.");
            }
        }

        private bool IsReachable()
        {
            try
            {
                using (CreateRequest("GET", "/models", 2000).GetResponse()) return true;
            }
            catch (WebException ex)
            {
                return ex.Response != null; // any HTTP answer means the service is up
            }
        }

        // Some models are trained with markers that tell questions and passages apart.
        private string Prefix(bool forQuery)
        {
            var name = Model.ToLowerInvariant();
            if (name.Contains("embeddinggemma")) return forQuery ? "task: search result | query: " : "title: none | text: ";
            if (name.Contains("multilingual-e5") && !name.Contains("instruct")) return forQuery ? "query: " : "passage: ";
            if (name.Contains("qwen3-embedding") && forQuery) return "Instruct: Given a question, retrieve passages that answer it\nQuery: ";
            return string.Empty;
        }

        private List<float[]> Embed(string[] input, int timeoutMs)
        {
            var req = CreateRequest("POST", "/embeddings", timeoutMs);
            var bytes = Encoding.UTF8.GetBytes(Json.Serialize(new Dictionary<string, object> { ["model"] = Model, ["input"] = input }));
            req.ContentType = "application/json; charset=utf-8";
            req.ContentLength = bytes.Length;

            Dictionary<string, object> response;
            try
            {
                using (var stream = req.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    if (resp.StatusCode != HttpStatusCode.OK)
                        throw new EmbeddingServiceException($"The embedding service answered HTTP {(int)resp.StatusCode}.", false, 0);
                    response = Json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                }
            }
            catch (WebException ex)
            {
                throw ToServiceException(ex);
            }

            var result = new float[input.Length][];
            if (response != null && response.TryGetValue("data", out var data) && data is IEnumerable rows)
            {
                var position = 0;
                foreach (Dictionary<string, object> row in rows)
                {
                    var index = row.TryGetValue("index", out var i) && i != null ? Convert.ToInt32(i) : position;
                    var values = (IList)row["embedding"];
                    var vector = new float[values.Count];
                    for (var v = 0; v < vector.Length; v++) vector[v] = Convert.ToSingle(values[v]);
                    if (index >= 0 && index < result.Length) result[index] = vector;
                    position++;
                }
            }
            if (Array.Exists(result, v => v == null || v.Length == 0))
                throw new EmbeddingServiceException("The embedding service did not return a vector for every text.", false, 0);
            return new List<float[]>(result);
        }

        private HttpWebRequest CreateRequest(string method, string path, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(_baseUri.AbsoluteUri.TrimEnd('/') + path);
            req.Method = method;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = false; // text and key go to the configured address only
            if (!IsRemote) req.Proxy = null;
            if (!string.IsNullOrWhiteSpace(_apiKey)) req.Headers["Authorization"] = "Bearer " + _apiKey.Trim();
            return req;
        }

        private static EmbeddingServiceException ToServiceException(WebException ex)
        {
            if (!(ex.Response is HttpWebResponse resp))
                return new EmbeddingServiceException("The embedding service cannot be reached: " + ex.Message, true, 0);

            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                var body = reader.ReadToEnd();
                if (body.Length > 300) body = body.Substring(0, 300) + "...";
                var status = (int)resp.StatusCode;
                int.TryParse(resp.Headers["Retry-After"], out var retryAfter);
                return new EmbeddingServiceException(
                    $"The embedding service answered HTTP {status}: {body}", status == 429 || status >= 500, Math.Min(retryAfter, 120));
            }
        }
    }

    internal sealed class EmbeddingServiceException : Exception
    {
        public bool IsTransient { get; }
        public int RetryAfterSeconds { get; }

        public EmbeddingServiceException(string message, bool isTransient, int retryAfterSeconds) : base(message)
        {
            IsTransient = isTransient;
            RetryAfterSeconds = retryAfterSeconds;
        }
    }
}
