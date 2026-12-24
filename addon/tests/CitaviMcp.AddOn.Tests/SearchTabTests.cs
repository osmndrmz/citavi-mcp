using System;
using System.Windows.Forms;

namespace CitaviMcp.AddOn.Tests
{
    public class SearchTabTests
    {
        // Same members as SwissAcademic.Citavi.Shell.SearchFormWorkspace in Citavi 6.20.
        private enum Workspace { Quick, Extended, SavedSearches }

        [Fact]
        public void TabKey_ParsesAsExistingWorkspaceButIsNotTheKeyOfCitavisTab()
        {
            var parsed = Enum.Parse(typeof(Workspace), SearchTab.TabKey); // what Citavi does with the key, also when idle
            Assert.True(Enum.IsDefined(typeof(Workspace), parsed));
            Assert.False(Enum.IsDefined(typeof(Workspace), SearchTab.TabKey)); // Citavi's keys are the names
        }

        [Fact]
        public void EmbeddedScreen_KeepsEditingKeysAndLeavesOthersToCitavi()
        {
            Assert.True(FulltextSearchDialog.IsOwnKey(Keys.Control | Keys.C));
            Assert.True(FulltextSearchDialog.IsOwnKey(Keys.Enter));
            Assert.False(FulltextSearchDialog.IsOwnKey(Keys.Escape));
            Assert.False(FulltextSearchDialog.IsOwnKey(Keys.F1));
        }

        [Fact]
        public void PassageKeepsItsPlaceInASmallWindow()
        {
            Assert.Equal(330, FulltextSearchDialog.ListHeight(604, 60, 60, 4));
            Assert.Equal(66, FulltextSearchDialog.ListHeight(124, 60, 54, 4));
            Assert.Equal(0, FulltextSearchDialog.ListHeight(100, 60, 60, 4));
        }
    }
}
