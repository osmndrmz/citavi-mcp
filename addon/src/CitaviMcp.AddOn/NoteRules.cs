using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// The user's own rules for taking notes ("noteRules" of config.json), edited in <see cref="NoteRulesDialog"/>.
    ///
    /// Clients get them three ways, because none is certain on its own: in the server instructions (not every client
    /// passes these on), in the descriptions of the tools that write notes, and in citavi_status. The file is read each
    /// time, so a new conversation gets the current text without a restart of Citavi.
    /// </summary>
    internal static class NoteRules
    {
        internal const string Key = "noteRules";

        /// <summary>Some clients cut tool descriptions at 2 KB, so only this much of the rules goes in there.</summary>
        internal const int DescriptionLimit = 1200;

        private static readonly string[] NoteTools =
            { "citavi_create_knowledge_item", "citavi_update_knowledge_item", "citavi_create_thought", "citavi_import_pdf_annotations" };

        /// <summary>The current rules, or null when there are none.</summary>
        public static string Read()
        {
            try
            {
                return File.Exists(BridgeConfig.FilePath) ? FromJson(Parse(File.ReadAllText(BridgeConfig.FilePath, Encoding.UTF8))[Key]) : null;
            }
            catch (Exception ex)
            {
                BridgeLog.Write("Note-taking rules not readable: " + ex.Message);
                return null;
            }
        }

        /// <summary>Stores the rules and leaves every other setting as it is. Throws when config.json is not valid.</summary>
        public static void Save(string rules)
        {
            var path = BridgeConfig.FilePath;
            if (!File.Exists(path)) BridgeConfig.LoadOrCreate();
            var updated = Apply(File.ReadAllText(path, Encoding.UTF8), rules);

            // Never leave a half-written file behind: it also holds the token.
            var temp = path + ".tmp";
            File.WriteAllText(temp, updated, new UTF8Encoding(false));
            File.Replace(temp, path, null);
        }

        /// <summary>config.json with the rules put in, one array element per line so that the file stays readable.</summary>
        internal static string Apply(string configJson, string rules)
        {
            var config = Parse(configJson);
            var text = Clean(rules);
            if (text == null) config.Remove(Key);
            else config[Key] = new JArray(text.Split('\n'));
            return config.ToString(Formatting.Indented) + Environment.NewLine;
        }

        /// <summary>Accepts one string or an array of lines.</summary>
        internal static string FromJson(JToken value)
        {
            if (value is JArray lines) return Clean(string.Join("\n", lines.Select(l => (string)l)));
            return value?.Type == JTokenType.String ? Clean((string)value) : null;
        }

        /// <summary>Paragraph for the server instructions; empty without rules.</summary>
        internal static string ForInstructions(string rules) => rules == null ? "" :
            "The user's own note-taking rules. They are binding for every knowledge item and thought you create or change, " +
            "and for the form and content of notes they take precedence over the general rules below:\n" + rules + "\n\n";

        internal static string ForDescription(string toolName, string description, string rules)
        {
            if (rules == null || !NoteTools.Contains(toolName)) return description;
            var text = rules;
            var note = "";
            if (text.Length > DescriptionLimit)
            {
                var end = DescriptionLimit;
                if (char.IsHighSurrogate(text[end - 1])) end--;
                text = text.Substring(0, end) + "…";
                note = " (shortened; read noteRules in citavi_status before writing notes)";
            }
            return description + "\n\nThe user's binding note-taking rules" + note + ":\n" + text;
        }

        private static string Clean(string rules)
        {
            var text = (rules ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            return text.Length == 0 ? null : text;
        }

        /// <summary>Like JObject.Parse, but keeps text that looks like a date as it was typed.</summary>
        private static JObject Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new JObject();
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                return JObject.Load(reader);
        }
    }
}
