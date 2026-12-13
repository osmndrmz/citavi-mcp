using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp.Logic
{
    /// <summary>RIS and BibTeX import/export without external dependencies.</summary>
    internal static class BibIo
    {
        private static readonly Dictionary<string, string> RisTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["JOUR"] = "journal-article",
            ["JFULL"] = "journal-article",
            ["MGZN"] = "journal-article",
            ["EJOUR"] = "journal-article",
            ["BOOK"] = "book",
            ["EBOOK"] = "book",
            ["EDBOOK"] = "edited-book",
            ["CHAP"] = "book-chapter",
            ["ECHAP"] = "book-chapter",
            ["CONF"] = "proceedings",
            ["CPAPER"] = "proceedings-article",
            ["THES"] = "dissertation",
            ["RPRT"] = "report",
            ["PAT"] = "patent",
            ["STAND"] = "standard",
            ["ELEC"] = "posted-content",
            ["WEB"] = "posted-content",
            ["NEWS"] = "journal-article",
            ["UNPB"] = "posted-content",
        };

        private static readonly Dictionary<string, string> BibTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["article"] = "journal-article",
            ["book"] = "book",
            ["inbook"] = "book-chapter",
            ["incollection"] = "book-chapter",
            ["inproceedings"] = "proceedings-article",
            ["conference"] = "proceedings-article",
            ["proceedings"] = "proceedings",
            ["phdthesis"] = "dissertation",
            ["mastersthesis"] = "dissertation",
            ["techreport"] = "report",
            ["manual"] = "report",
            ["misc"] = "posted-content",
            ["online"] = "posted-content",
            ["unpublished"] = "posted-content",
            ["patent"] = "patent",
        };

        private static readonly Dictionary<string, string> BibOut = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["JournalArticle"] = "article",
            ["Book"] = "book",
            ["BookEdited"] = "book",
            ["Contribution"] = "incollection",
            ["ConferenceProceedings"] = "proceedings",
            ["Thesis"] = "phdthesis",
            ["UnpublishedWork"] = "unpublished",
            ["InternetDocument"] = "online",
            ["Patent"] = "patent",
            ["Standard"] = "manual",
        };

        private static readonly Regex RisLine = new Regex(@"^([A-Z][A-Z0-9])  -\s?(.*)$", RegexOptions.Compiled);
        private static readonly Regex YearDigits = new Regex(@"\d{4}", RegexOptions.Compiled);
        private static readonly Regex BibHeader = new Regex(@"@(\w+)\s*\{\s*([^,\s]*)\s*,", RegexOptions.Compiled);
        private static readonly Regex BibFieldAssign = new Regex(@"\s*([A-Za-z][\w-]*)\s*=\s*", RegexOptions.Compiled);
        private static readonly Regex BibBareValue = new Regex(@"[^,]*", RegexOptions.Compiled);
        private static readonly Regex BibAndSplit = new Regex(@"\s+and\s+", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Regex NonWord = new Regex(@"\W+", RegexOptions.Compiled);
        private static readonly Regex PageDashes = new Regex(@"\s*[-–—]+\s*", RegexOptions.Compiled);

        private sealed class ParsedRecord
        {
            public string Title;
            public string Subtitle;
            public string Year;
            public string Doi;
            public string Isbn;
            public string Volume;
            public string Number;
            public string Pages;
            public string Place;
            public string Edition;
            public string Url;
            public string Language;
            public string Notes;
            public string Abstract;
            public string Container;
            public string Publisher;
            public List<JObject> Authors = new List<JObject>();
            public List<JObject> Editors = new List<JObject>();
            public List<string> Keywords = new List<string>();
        }

        public static List<JObject> ParseRis(string text, HashSet<string> availableTypes = null)
        {
            var records = new List<JObject>();
            ParsedRecord current = null;
            string kind = null;

            foreach (var rawLine in (text ?? "").Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None))
            {
                var line = rawLine.Trim('\uFEFF');
                var m = RisLine.Match(line);
                if (!m.Success) continue;

                var tag = m.Groups[1].Value;
                var value = m.Groups[2].Value.Trim();

                if (tag == "TY")
                {
                    current = new ParsedRecord();
                    kind = RisTypes.TryGetValue(value.ToUpperInvariant(), out var mapped) ? mapped : "other";
                    continue;
                }
                if (current == null) continue;
                if (tag == "ER")
                {
                    records.Add(ToParams(kind, current, availableTypes));
                    current = null;
                    continue;
                }

                switch (tag)
                {
                    case "AU":
                    case "A1":
                        var au = ParsePerson(value);
                        if (au != null) current.Authors.Add(au);
                        break;
                    case "ED":
                    case "A2":
                    case "A3":
                        if (kind != "journal-article")
                        {
                            var ed = ParsePerson(value);
                            if (ed != null) current.Editors.Add(ed);
                        }
                        break;
                    case "TI":
                    case "T1":
                        if (current.Title == null) current.Title = value;
                        break;
                    case "T2":
                    case "JO":
                    case "JF":
                    case "JA":
                    case "BT":
                        if (current.Container == null) current.Container = value;
                        break;
                    case "PY":
                    case "Y1":
                    case "DA":
                        if (current.Year == null)
                        {
                            var y = YearDigits.Match(value);
                            if (y.Success) current.Year = y.Value;
                        }
                        break;
                    case "SP":
                        current.Pages = value;
                        break;
                    case "EP":
                        if (!string.IsNullOrEmpty(current.Pages)) current.Pages = $"{current.Pages}-{value}";
                        break;
                    case "VL":
                        current.Volume = value;
                        break;
                    case "IS":
                        current.Number = value;
                        break;
                    case "DO":
                        current.Doi = value;
                        break;
                    case "SN":
                        current.Isbn = value;
                        break;
                    case "UR":
                        if (current.Url == null) current.Url = value;
                        break;
                    case "AB":
                    case "N2":
                        current.Abstract = value;
                        break;
                    case "KW":
                        if (!string.IsNullOrEmpty(value)) current.Keywords.Add(value);
                        break;
                    case "PB":
                        current.Publisher = value;
                        break;
                    case "CY":
                        current.Place = value;
                        break;
                    case "ET":
                        current.Edition = value;
                        break;
                    case "LA":
                        current.Language = value;
                        break;
                    case "N1":
                        current.Notes = value;
                        break;
                }
            }

            return records;
        }

        public static List<JObject> ParseBibtex(string text, HashSet<string> availableTypes = null)
        {
            var records = new List<JObject>();
            foreach (var entry in BibEntries(text ?? ""))
            {
                if (entry.Kind == "comment" || entry.Kind == "string" || entry.Kind == "preamble") continue;
                var f = BibFields(entry.Body);
                string Get(string name) => f.TryGetValue(name, out var v) && !string.IsNullOrEmpty(v) ? v : null;

                var ym = YearDigits.Match(Get("year") ?? Get("date") ?? "");
                var data = new ParsedRecord
                {
                    Title = Get("title"),
                    Subtitle = Get("subtitle"),
                    Year = ym.Success ? ym.Value : null,
                    Doi = Get("doi"),
                    Isbn = Get("isbn"),
                    Volume = Get("volume"),
                    Number = Get("number") ?? Get("issue"),
                    Pages = (Get("pages") ?? "").Replace("--", "-"),
                    Url = Get("url"),
                    Abstract = Get("abstract"),
                    Publisher = Get("publisher") ?? Get("institution") ?? Get("school"),
                    Place = Get("address") ?? Get("location"),
                    Edition = Get("edition"),
                    Language = Get("language"),
                    Notes = Get("note"),
                    Container = Get("journal") ?? Get("journaltitle") ?? Get("booktitle"),
                    Authors = BibAndSplit.Split(Get("author") ?? "").Select(ParsePerson).Where(x => x != null).ToList(),
                    Editors = BibAndSplit.Split(Get("editor") ?? "").Select(ParsePerson).Where(x => x != null).ToList(),
                    Keywords = (Get("keywords") ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(k => k.Trim()).Where(k => !string.IsNullOrEmpty(k)).ToList(),
                };
                if (string.IsNullOrEmpty(data.Pages)) data.Pages = null;

                var kind = BibTypes.TryGetValue(entry.Kind, out var mapped) ? mapped : "other";
                var p = ToParams(kind, data, availableTypes);
                if (!string.IsNullOrEmpty(entry.Key))
                {
                    var fields = p["fields"] as JObject ?? new JObject();
                    fields["BibTeXKey"] = entry.Key;
                    p["fields"] = fields;
                }
                records.Add(p);
            }
            return records;
        }

        public static string ToBibtex(IEnumerable<JObject> references)
        {
            var blocks = new List<string>();
            var used = new HashSet<string>(StringComparer.Ordinal);

            foreach (var r in references ?? Enumerable.Empty<JObject>())
            {
                var f = r["fields"] as JObject ?? new JObject();
                var authors = r["authors"] as JArray;
                var firstLast = (authors != null && authors.Count > 0 ? (string)authors[0]?["lastName"] : null) ?? "o.A.";
                var rawKey = (string)f["BibTeXKey"];
                var key = !string.IsNullOrEmpty(rawKey)
                    ? rawKey
                    : NonWord.Replace($"{firstLast}{(string)r["year"] ?? ""}", "");
                if (string.IsNullOrEmpty(key)) key = "ref";

                var baseKey = key;
                var n = 1;
                while (!used.Add(key))
                {
                    n++;
                    key = baseKey + (char)(96 + n);
                }

                string JoinPersons(JArray list)
                {
                    if (list == null) return null;
                    var parts = new List<string>();
                    foreach (var a in list.OfType<JObject>())
                    {
                        var last = (string)a["lastName"] ?? "";
                        var first = (string)a["firstName"] ?? "";
                        var s = string.IsNullOrEmpty(first) ? last : $"{last}, {first}";
                        if (!string.IsNullOrEmpty(s)) parts.Add(s);
                    }
                    return parts.Count > 0 ? string.Join(" and ", parts) : null;
                }

                string JoinArr(JToken token)
                {
                    if (!(token is JArray a) || a.Count == 0) return null;
                    return string.Join(", ", a.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x)));
                }

                var pageRange = (string)f["PageRange"] ?? "";
                var pages = string.IsNullOrEmpty(pageRange) ? null : PageDashes.Replace(pageRange, "--");

                var entries = new (string K, string V)[]
                {
                    ("author", JoinPersons(r["authors"] as JArray)),
                    ("editor", JoinPersons(r["editors"] as JArray)),
                    ("title", (string)r["title"]),
                    ("journal", (string)r["periodical"]),
                    ("year", (string)r["year"]),
                    ("volume", (string)f["Volume"]),
                    ("number", (string)f["Number"]),
                    ("pages", pages),
                    ("publisher", JoinArr(r["publishers"])),
                    ("address", (string)f["PlaceOfPublication"]),
                    ("edition", (string)f["Edition"]),
                    ("doi", (string)r["doi"]),
                    ("isbn", (string)f["Isbn"]),
                    ("url", (string)f["OnlineAddress"]),
                    ("keywords", JoinArr(r["keywords"])),
                };

                var typeKey = (string)r["typeKey"] ?? "";
                var bibType = BibOut.TryGetValue(typeKey, out var bt) ? bt : "misc";
                var lines = new List<string> { $"@{bibType}{{{key}," };
                foreach (var item in entries)
                {
                    if (!string.IsNullOrEmpty(item.V))
                        lines.Add($"  {item.K} = {{{item.V.Replace("{", "").Replace("}", "")}}},");
                }
                var body = string.Join("\n", lines).TrimEnd(',') + "\n}\n";
                blocks.Add(body);
            }

            return string.Join("\n", blocks);
        }

        private static JObject ParsePerson(string raw)
        {
            raw = (raw ?? "").Trim().Trim('{', '}');
            if (string.IsNullOrEmpty(raw)) return null;
            var comma = raw.IndexOf(',');
            if (comma >= 0)
            {
                return new JObject
                {
                    ["lastName"] = raw.Substring(0, comma).Trim(),
                    ["firstName"] = raw.Substring(comma + 1).Trim(),
                };
            }
            var parts = raw.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return null;
            return new JObject
            {
                ["lastName"] = parts[parts.Length - 1],
                ["firstName"] = string.Join(" ", parts.Take(parts.Length - 1)),
            };
        }

        private static JObject ToParams(string kind, ParsedRecord f, HashSet<string> available)
        {
            var fields = new JObject();
            void SetField(string name, string value)
            {
                if (!string.IsNullOrEmpty(value)) fields[name] = value;
            }

            SetField("Title", f.Title);
            SetField("Subtitle", f.Subtitle);
            SetField("Year", f.Year);
            SetField("Doi", f.Doi);
            SetField("Isbn", f.Isbn);
            SetField("Volume", f.Volume);
            SetField("Number", f.Number);
            SetField("PageRange", f.Pages);
            SetField("PlaceOfPublication", f.Place);
            SetField("Edition", f.Edition);
            SetField("OnlineAddress", f.Url);
            SetField("Language", f.Language);
            SetField("Notes", f.Notes);

            if (!string.IsNullOrEmpty(f.Container) && kind != "journal-article")
            {
                var existingNotes = (string)fields["Notes"];
                var inContainer = $"Erschienen in: {f.Container}";
                fields["Notes"] = string.IsNullOrEmpty(existingNotes) ? inContainer : $"{existingNotes}; {inContainer}";
            }

            var p = new JObject
            {
                ["type"] = Crossref.ChooseType(kind, available),
            };
            if (fields.Count > 0) p["fields"] = fields;
            if (f.Authors.Count > 0) p["authors"] = new JArray(f.Authors);
            if (f.Editors.Count > 0) p["editors"] = new JArray(f.Editors);
            if (!string.IsNullOrEmpty(f.Abstract)) p["abstract"] = f.Abstract;
            if (f.Keywords.Count > 0) p["keywords"] = new JArray(f.Keywords);
            if (kind == "journal-article" && !string.IsNullOrEmpty(f.Container)) p["periodical"] = f.Container;
            if (!string.IsNullOrEmpty(f.Publisher)) p["publishers"] = new JArray(f.Publisher);

            return p;
        }

        private static IEnumerable<(string Kind, string Key, string Body)> BibEntries(string text)
        {
            var i = 0;
            while (i < text.Length)
            {
                var start = text.IndexOf('@', i);
                if (start < 0) yield break;
                var m = BibHeader.Match(text, start);
                if (!m.Success || m.Index != start)
                {
                    i = start + 1;
                    continue;
                }
                var depth = 1;
                var j = m.Index + m.Length;
                var bodyStart = j;
                while (j < text.Length && depth > 0)
                {
                    if (text[j] == '{') depth++;
                    else if (text[j] == '}') depth--;
                    j++;
                }
                var len = Math.Max(0, (j - 1) - bodyStart);
                yield return (m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value, text.Substring(bodyStart, len));
                i = j;
            }
        }

        private static Dictionary<string, string> BibFields(string body)
        {
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            var i = 0;
            while (i < body.Length)
            {
                var m = BibFieldAssign.Match(body, i);
                if (!m.Success || m.Index != i) break;
                var name = m.Groups[1].Value.ToLowerInvariant();
                i = m.Index + m.Length;

                string value;
                if (i < body.Length && (body[i] == '{' || body[i] == '"'))
                {
                    var close = body[i] == '{' ? '}' : '"';
                    var depth = 1;
                    var j = i + 1;
                    while (j < body.Length && depth > 0)
                    {
                        if (close == '}')
                        {
                            if (body[j] == '{') depth++;
                            else if (body[j] == '}') depth--;
                        }
                        else if (body[j] == '"')
                        {
                            depth = 0;
                        }
                        j++;
                    }
                    var len = Math.Max(0, (j - 1) - (i + 1));
                    value = body.Substring(i + 1, len);
                    i = j;
                }
                else
                {
                    var m2 = BibBareValue.Match(body, i);
                    value = m2.Value.Trim();
                    i = m2.Index + m2.Length;
                }

                fields[name] = Spaces.Replace(value.Replace("{", "").Replace("}", ""), " ").Trim();
                var comma = body.IndexOf(',', i);
                if (comma < 0) break;
                i = comma + 1;
            }
            return fields;
        }
    }
}
