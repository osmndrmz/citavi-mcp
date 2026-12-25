using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// Texts of the add-on's own menu, windows and messages, in the language of Citavi's interface.
    ///
    /// The English text in the code is the key. Languages\&lt;code&gt;.json (embedded) maps it to the translation; a text
    /// without translation stays English. To add a language, add its file. MCP tool names, descriptions, errors and the
    /// log are not translated: AI clients and developers read those.
    /// </summary>
    internal static class UiText
    {
        internal const string English = "en";
        private const string ResourcePrefix = "CitaviMcp.AddOn.Languages.";

        private static readonly Dictionary<string, Dictionary<string, string>> Tables = LoadTables();
        private static volatile string _language;

        /// <summary>Two-letter codes of all languages, English included.</summary>
        internal static IEnumerable<string> Languages => new[] { English }.Concat(Tables.Keys.OrderBy(k => k, StringComparer.Ordinal));

        /// <summary>Language in use. Set by <see cref="Refresh"/>, so that all threads show the same one.</summary>
        internal static string Language => _language ?? Refresh();

        /// <summary>Looks up the language again: at start and after Citavi's language was switched. Call on the UI thread.</summary>
        internal static string Refresh() =>
            _language = Choose(BridgeConfig.Current?.Language, CitaviCulture() ?? CultureInfo.CurrentUICulture);

        /// <summary>Text in the current language, with {0}, {1}... filled in when there are arguments.</summary>
        public static string T(string english, params object[] args) => Translate(Language, english, args);

        /// <summary>"language" of config.json where it names a language we have, otherwise Citavi's, otherwise English.</summary>
        internal static string Choose(string configured, CultureInfo citavi)
        {
            var code = Code(configured);
            if (IsSupported(code)) return code;
            code = Code(citavi?.Name);
            return IsSupported(code) ? code : English;
        }

        internal static string Translate(string language, string english, params object[] args)
        {
            var text = Tables.TryGetValue(language ?? English, out var table) && table.TryGetValue(english, out var translated)
                ? translated
                : english;
            return args == null || args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
        }

        internal static IReadOnlyDictionary<string, string> Table(string language) => Tables[language];

        private static bool IsSupported(string code) => code == English || Tables.ContainsKey(code);

        /// <summary>"pt-BR" -> "pt".</summary>
        private static string Code(string name) => (name ?? "").Trim().Split('-', '_')[0].ToLowerInvariant();

        /// <summary>
        /// Program.Engine.Settings.General.UICulture. The culture of the current thread is not enough: Citavi sets it inside
        /// asynchronous methods, and .NET puts the earlier one back when these return.
        /// </summary>
        private static CultureInfo CitaviCulture()
        {
            try
            {
                var engine = Cv.FindType("SwissAcademic.Citavi.Shell.Program")
                    ?.GetProperty("Engine", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null);
                return engine == null ? null : Cv.Get(Cv.Get(Cv.Get(engine, "Settings"), "General"), "UICulture") as CultureInfo;
            }
            catch (Exception ex)
            {
                BridgeLog.Write("Citavi's interface language not found: " + ex.GetBaseException().Message);
                return null;
            }
        }

        private static Dictionary<string, Dictionary<string, string>> LoadTables()
        {
            var tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            var assembly = typeof(UiText).Assembly;
            foreach (var name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;
                try
                {
                    using (var reader = new StreamReader(assembly.GetManifestResourceStream(name), Encoding.UTF8))
                        tables[Path.GetFileNameWithoutExtension(name.Substring(ResourcePrefix.Length))] =
                            JsonConvert.DeserializeObject<Dictionary<string, string>>(reader.ReadToEnd());
                }
                catch (Exception ex)
                {
                    BridgeLog.Write($"Language file {name} not readable: {ex.Message}"); // the add-on then stays English
                }
            }
            return tables;
        }
    }
}
