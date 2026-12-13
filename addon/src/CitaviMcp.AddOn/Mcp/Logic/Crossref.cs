using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Logic
{
    /// <summary>Resolves DOIs via the public Crossref API and maps them to Citavi references.create parameters.</summary>
    internal static class Crossref
    {
        private const string CrossrefUrl = "https://api.crossref.org/works/{0}";

        private static readonly Dictionary<string, string[]> TypeMap = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["journal-article"] = new[] { "JournalArticle" },
            ["book"] = new[] { "Book" },
            ["monograph"] = new[] { "Book" },
            ["edited-book"] = new[] { "BookEdited", "Book" },
            ["book-chapter"] = new[] { "Contribution" },
            ["book-section"] = new[] { "Contribution" },
            ["proceedings-article"] = new[] { "ContributionInProceedings", "Contribution" },
            ["proceedings"] = new[] { "ConferenceProceedings", "BookEdited", "Book" },
            ["dissertation"] = new[] { "Thesis" },
            ["report"] = new[] { "Report", "GreyLiterature", "UnpublishedWork" },
            ["standard"] = new[] { "Standard" },
            ["patent"] = new[] { "Patent" },
            ["posted-content"] = new[] { "UnpublishedWork", "InternetDocument" },
        };

        private static readonly string[] FallbackTypes = { "UnknownType", "UnpublishedWork", "JournalArticle" };
        private static readonly Regex DoiUrlPrefix = new Regex(@"^(https?://)?(dx\.)?doi\.org/", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex DoiColonPrefix = new Regex(@"^doi:\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex HtmlTags = new Regex(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);

        public static string ChooseType(string crossrefType, HashSet<string> available = null)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(crossrefType) && TypeMap.TryGetValue(crossrefType, out var mapped))
                candidates.AddRange(mapped);
            candidates.AddRange(FallbackTypes);

            if (available == null || available.Count == 0) return candidates[0];

            var lowered = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in available)
            {
                if (!string.IsNullOrEmpty(a) && !lowered.ContainsKey(a)) lowered[a] = a;
            }
            foreach (var name in candidates)
            {
                if (lowered.TryGetValue(name, out var actual)) return actual;
            }
            return "JournalArticle";
        }

        public static string NormalizeDoi(string doi)
        {
            doi = (doi ?? "").Trim();
            doi = DoiUrlPrefix.Replace(doi, "");
            doi = DoiColonPrefix.Replace(doi, "");
            return doi;
        }

        public static JObject Fetch(string doi)
        {
            doi = NormalizeDoi(doi);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            var ver = typeof(Crossref).Assembly.GetName().Version.ToString(3);
            var req = (HttpWebRequest)WebRequest.Create(string.Format(CrossrefUrl, Uri.EscapeDataString(doi)));
            req.Method = "GET";
            req.Timeout = 20000;
            req.UserAgent = $"citavi-mcp/{ver} (https://github.com/osmndrmz/citavi-mcp)";

            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    var obj = JObject.Parse(reader.ReadToEnd());
                    return obj["message"] as JObject ?? new JObject();
                }
            }
            catch (WebException ex) when (ex.Response is HttpWebResponse errResp)
            {
                using (errResp)
                {
                    if (errResp.StatusCode == HttpStatusCode.NotFound)
                        throw new ToolException($"DOI {doi} is not known to Crossref.");
                    throw new ToolException($"Crossref lookup failed: HTTP {(int)errResp.StatusCode} {errResp.StatusDescription}");
                }
            }
            catch (Exception ex) when (!(ex is ToolException))
            {
                throw new ToolException($"Crossref lookup failed: {ex.Message}");
            }
        }

        public static JObject ToReferenceParams(JObject work, HashSet<string> availableTypes = null)
        {
            string year = null;
            foreach (var key in new[] { "published-print", "published-online", "issued", "created" })
            {
                var parts = work[key]?["date-parts"] as JArray;
                if (parts != null && parts.Count > 0 && parts[0] is JArray firstPart && firstPart.Count > 0 && firstPart[0] != null && firstPart[0].Type != JTokenType.Null)
                {
                    year = firstPart[0].ToString();
                    break;
                }
            }

            var fields = new JObject();
            void SetField(string name, string val)
            {
                if (!string.IsNullOrEmpty(val)) fields[name] = val;
            }

            fields["Title"] = First(work["title"]) ?? "";
            SetField("Year", year);
            SetField("Doi", (string)work["DOI"]);
            SetField("Volume", (string)work["volume"]);
            SetField("Number", (string)work["issue"]);
            SetField("PageRange", (string)work["page"]);
            SetField("OnlineAddress", (string)work["URL"]);
            SetField("Subtitle", First(work["subtitle"]));
            SetField("Isbn", First(work["ISBN"]));

            var crossrefType = (string)work["type"] ?? "";
            var container = First(work["container-title"]);
            if (!string.IsNullOrEmpty(container) && !string.Equals(crossrefType, "journal-article", StringComparison.OrdinalIgnoreCase))
            {
                fields["Notes"] = $"Erschienen in: {container}";
            }

            var result = new JObject
            {
                ["type"] = ChooseType(crossrefType, availableTypes),
                ["fields"] = fields,
            };

            var authors = Persons(work["author"] as JArray);
            if (authors.Count > 0) result["authors"] = authors;

            var editors = Persons(work["editor"] as JArray);
            if (editors.Count > 0) result["editors"] = editors;

            var abs = StripJats((string)work["abstract"]);
            if (!string.IsNullOrEmpty(abs)) result["abstract"] = abs;

            if (!string.IsNullOrEmpty(container) && string.Equals(crossrefType, "journal-article", StringComparison.OrdinalIgnoreCase))
                result["periodical"] = container;

            var publisher = (string)work["publisher"];
            if (!string.IsNullOrEmpty(publisher) && !string.Equals(crossrefType, "journal-article", StringComparison.OrdinalIgnoreCase))
                result["publishers"] = new JArray(publisher);

            return result;
        }

        private static JArray Persons(JArray entries)
        {
            var arr = new JArray();
            if (entries == null) return arr;
            foreach (var p in entries.OfType<JObject>())
            {
                var last = (string)p["family"] ?? (string)p["name"];
                if (string.IsNullOrEmpty(last)) continue;
                arr.Add(new JObject
                {
                    ["lastName"] = last,
                    ["firstName"] = (string)p["given"] ?? "",
                });
            }
            return arr;
        }

        private static string First(JToken values)
        {
            if (values is JArray a) return a.Count > 0 ? (string)a[0] : null;
            return values == null || values.Type == JTokenType.Null ? null : (string)values;
        }

        private static string StripJats(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var cleaned = Spaces.Replace(HtmlTags.Replace(text, " "), " ").Trim();
            return string.IsNullOrEmpty(cleaned) ? null : cleaned;
        }
    }
}
