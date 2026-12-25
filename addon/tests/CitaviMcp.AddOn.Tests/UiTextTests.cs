using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace CitaviMcp.AddOn.Tests
{
    public class UiTextTests
    {
        private static readonly Regex UsedText = new Regex(@"\bT\((""(?:[^""\\]|\\.)*"")");
        private static readonly Regex Placeholder = new Regex(@"\{\d+\}");

        private static IEnumerable<string> Translations => UiText.Languages.Where(l => l != UiText.English);

        [Fact]
        public void EveryTextOfTheScreensIsTranslated_AndNoTranslationIsLeftOver()
        {
            var used = UsedTexts();
            Assert.True(used.Count > 100, "Texts not found in the source: " + used.Count);
            foreach (var language in Translations)
            {
                var table = UiText.Table(language);
                var missing = used.Where(t => !table.TryGetValue(t, out var v) || string.IsNullOrWhiteSpace(v)).ToList();
                var unused = table.Keys.Where(k => !used.Contains(k)).ToList();
                Assert.True(missing.Count == 0, language + " lacks: " + string.Join(" | ", missing));
                Assert.True(unused.Count == 0, language + " has unused: " + string.Join(" | ", unused));
            }
        }

        [Fact]
        public void TranslationsKeepPlaceholdersAndLineBreaks()
        {
            foreach (var language in Translations)
                foreach (var pair in UiText.Table(language))
                {
                    Assert.True(Slots(pair.Key).SetEquals(Slots(pair.Value)), language + ", placeholders: " + pair.Key);
                    Assert.True(pair.Key.Count(c => c == '\n') == pair.Value.Count(c => c == '\n'), language + ", line breaks: " + pair.Key);
                    Assert.True(pair.Key.EndsWith("...") == pair.Value.EndsWith("..."), language + ", ending: " + pair.Key);
                }
        }

        /// <summary>Messages that tell people what to click must use the words on the button or menu entry.</summary>
        [Fact]
        public void InstructionsNameTheLabelsOfTheSameLanguage()
        {
            foreach (var language in UiText.Languages)
            {
                Func<string, string> t = english => UiText.Translate(language, english);
                var noIndex = t("This project has no fulltext index yet. Select references in Citavi and choose Tools > Citavi MCP > Fulltext Index > Index Selected Reference(s).");
                Assert.True(noIndex.Contains("> Citavi MCP > " + t("Fulltext Index") + " > " + t("Index Selected Reference(s)")), language + ": " + noIndex);
                var noMeaning = t("Search by meaning is not set up for this project yet. Choose \"Words only\" or \"Words + meaning\".");
                Assert.True(noMeaning.Contains(t("Words only")) && noMeaning.Contains(t("Words + meaning")), language + ": " + noMeaning);
                Assert.True(t("Use Update Index or select references to build the search index.").Contains(t("Update Index")), language + ": Update Index");
            }
        }

        [Fact]
        public void LanguageFollowsCitaviUnlessConfigured()
        {
            Assert.True(UiText.Choose(null, new CultureInfo("tr")) == "tr");
            Assert.True(UiText.Choose("auto", new CultureInfo("pt-BR")) == "pt");
            Assert.True(UiText.Choose("de", new CultureInfo("tr")) == "de");
            Assert.True(UiText.Choose("en", new CultureInfo("tr")) == "en");
            Assert.True(UiText.Choose("xx", new CultureInfo("fr")) == "fr");
            Assert.True(UiText.Choose(null, new CultureInfo("sv")) == "en");
            Assert.True(UiText.Choose(null, null) == "en");
        }

        [Fact]
        public void TextWithoutTranslationStaysEnglish()
        {
            Assert.True(UiText.Translate("tr", "No such text {0}", 5) == "No such text 5");
            Assert.True(UiText.Translate("tr", "p. {0}", "12") == "s. 12");
            Assert.True(UiText.Translate("en", "p. {0}", "12") == "p. 12");
        }

        private static HashSet<string> Slots(string text) =>
            new HashSet<string>(Placeholder.Matches(text).Cast<Match>().Select(m => m.Value));

        private static HashSet<string> UsedTexts([CallerFilePath] string thisFile = null)
        {
            var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile), "..", "..", "src", "CitaviMcp.AddOn"));
            return new HashSet<string>(Directory.GetFiles(source, "*.cs")
                .Where(f => Path.GetFileName(f) != "UiText.cs")
                .SelectMany(f => UsedText.Matches(File.ReadAllText(f)).Cast<Match>())
                .Select(m => JsonConvert.DeserializeObject<string>(m.Groups[1].Value)));
        }
    }
}
