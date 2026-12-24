using System;
using System.Windows.Forms;

namespace CitaviMcp.AddOn.Tests
{
    public class SearchTabTests
    {
        // Same members as SwissAcademic.Citavi.Shell.SearchFormWorkspace in Citavi 6.20.
        private enum Workspace { Quick, Extended, SavedSearches }

        [Fact]
        public void TabKey_ParsesAsWorkspaceButIsNoneOfCitavisTabs()
        {
            var parsed = Enum.Parse(typeof(Workspace), SearchTab.TabKey); // what Citavi does with the key, also on closing
            Assert.False(Enum.IsDefined(typeof(Workspace), parsed));
        }

        [Fact]
        public void EmbeddedScreen_KeepsEditingKeysAndLeavesOthersToCitavi()
        {
            Assert.True(FulltextSearchDialog.IsOwnKey(Keys.Control | Keys.C));
            Assert.True(FulltextSearchDialog.IsOwnKey(Keys.Enter));
            Assert.False(FulltextSearchDialog.IsOwnKey(Keys.Escape));
            Assert.False(FulltextSearchDialog.IsOwnKey(Keys.F1));
        }
    }
}
