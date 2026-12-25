using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using static CitaviMcp.AddOn.UiText;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// Adds a fulltext tab to Citavi's own search window (SwissAcademic.Citavi.Shell.SearchForm).
    ///
    /// Citavi offers no API for this and does not announce the window to add-ons, so new search windows are looked for
    /// while Citavi is idle and the tab is added through reflection. Whatever fails here is logged and leaves Citavi's
    /// window as it was.
    /// </summary>
    internal static class SearchTab
    {
        /// <summary>
        /// Citavi derives the active workspace with Enum.Parse(tab key), also when idle and while the window closes, and
        /// then uses the result grid of that workspace. The key must therefore parse to a workspace that exists, without
        /// being the key of one of Citavi's own tabs: "0" is SearchFormWorkspace.Quick, whose tab has the key "Quick".
        /// </summary>
        internal const string TabKey = "0";

        private const string SearchFormType = "SwissAcademic.Citavi.Shell.SearchForm";
        private const string TabPageType = "Infragistics.Win.UltraWinTabControl.UltraTabPageControl";
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const int CheckEveryMs = 250;

        private static readonly ConditionalWeakTable<Form, Attached> Seen = new ConditionalWeakTable<Form, Attached>();
        private static int _lastCheck;

        /// <summary>What was added to one search window; empty when that failed.</summary>
        private sealed class Attached
        {
            public object Tab;
            public Content Content;
        }

        /// <summary>Called on Citavi's UI thread whenever it becomes idle.</summary>
        public static void OnIdle()
        {
            var now = Environment.TickCount;
            if (unchecked(now - _lastCheck) < CheckEveryMs) return;
            _lastCheck = now;

            foreach (var form in Ui.OpenForms())
            {
                if (form.GetType().FullName != SearchFormType || form.IsDisposed || !form.Visible) continue;
                AttachOnce(form);
            }
        }

        /// <summary>Opens Citavi's search window, or brings it to the front, with the fulltext tab selected.</summary>
        public static void Open(Form mainForm)
        {
            try
            {
                var shell = Cv.Get(mainForm, "ProjectShell") ?? throw new InvalidOperationException("MainForm.ProjectShell not found.");
                var searchForm = Cv.Get(shell, "SearchForm") as Form;
                if (searchForm == null || searchForm.IsDisposed)
                {
                    // ShowSearchForm(ProjectShellForm owner, SearchFormWorkspace initialWorkspace); the overloads differ in the rest.
                    var show = shell.GetType().GetMethods().FirstOrDefault(m => m.Name == "ShowSearchForm"
                                   && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType.IsEnum)
                               ?? throw new InvalidOperationException("ProjectShell.ShowSearchForm not found.");
                    var quick = Enum.Parse(show.GetParameters()[1].ParameterType, "Quick");
                    searchForm = show.Invoke(shell, new[] { mainForm, quick }) as Form
                                 ?? throw new InvalidOperationException("Citavi did not open its search window.");
                }
                else
                {
                    // Not through ShowSearchForm: that would switch to one of Citavi's own tabs first.
                    if (searchForm.WindowState == FormWindowState.Minimized) searchForm.WindowState = FormWindowState.Normal;
                    searchForm.Activate();
                }

                // After what the new window still has to do itself when it is first shown.
                searchForm.BeginInvoke((Action)(() => Select(mainForm, searchForm)));
            }
            catch (Exception ex)
            {
                ReportNotOpened(mainForm, ex);
            }
        }

        private static void Select(Form mainForm, Form searchForm)
        {
            if (searchForm.IsDisposed) return;
            try
            {
                AttachOnce(searchForm);
                var tabControl = Field(searchForm, "mainTabControl");
                var tab = Cv.Items(Cv.Get(tabControl, "Tabs")).FirstOrDefault(t => Cv.GetString(t, "Key") == TabKey)
                          ?? throw new InvalidOperationException("The fulltext tab could not be added.");
                tabControl.GetType().GetProperty("SelectedTab").SetValue(tabControl, tab, null);
            }
            catch (Exception ex)
            {
                ReportNotOpened(mainForm, ex);
            }
        }

        private static void ReportNotOpened(Form mainForm, Exception ex)
        {
            BridgeLog.Write("Fulltext tab not opened: " + ex);
            MessageBox.Show(mainForm,
                T("The fulltext search could not be opened in Citavi's search window: {0}", ex.GetBaseException().Message), "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>One attempt per window, also when it fails.</summary>
        private static void AttachOnce(Form searchForm)
        {
            if (Seen.TryGetValue(searchForm, out _)) return;
            var attached = new Attached();
            Seen.Add(searchForm, attached);
            try
            {
                Attach(searchForm, attached);
                BridgeLog.Write("Fulltext tab added to Citavi's search window");
            }
            catch (Exception ex)
            {
                BridgeLog.Write("Fulltext tab not added to Citavi's search window: " + ex.GetBaseException());
            }
        }

        /// <summary>Shows open search windows in the current language after Citavi's was switched.</summary>
        public static void Relabel()
        {
            foreach (var form in Ui.OpenForms())
            {
                if (form.IsDisposed || !Seen.TryGetValue(form, out var attached) || attached.Content == null) continue;
                try
                {
                    attached.Tab.GetType().GetProperty("Text").SetValue(attached.Tab, Title(), null);
                    attached.Content.Rebuild();
                }
                catch (Exception ex)
                {
                    BridgeLog.Write("Fulltext tab not relabelled: " + ex.GetBaseException().Message);
                }
            }
        }

        private static void Attach(Form searchForm, Attached attached)
        {
            var mainForm = MainFormOf(searchForm) ?? throw new InvalidOperationException("No project window belongs to the search window.");
            var tabControl = Field(searchForm, "mainTabControl") as Control
                             ?? throw new InvalidOperationException("SearchForm.mainTabControl not found.");
            var tabs = Cv.Get(tabControl, "Tabs");
            if ((bool)Cv.Call(tabs, "Exists", TabKey)) return;

            var before = Cv.Items(tabs).ToList();
            var selected = tabControl.GetType().GetProperty("SelectedTab")
                           ?? throw new InvalidOperationException("The tab control has no SelectedTab property.");
            var selectedBefore = selected.GetValue(tabControl, null);
            try
            {
                // The key has to be there from the start. Adding the page to tabControl.Controls first would create and
                // select a tab without a key, which Citavi cannot parse.
                var tab = Cv.Call(tabs, "Add", TabKey, Title());
                var pageProperty = tab.GetType().GetProperty("TabPage");
                var page = pageProperty.GetValue(tab, null) as Control;
                if (page == null)
                {
                    page = (Control)Activator.CreateInstance(Cv.RequireType(TabPageType));
                    pageProperty.SetValue(tab, page, null);
                }

                var changed = tabControl.GetType().GetEvent("SelectedTabChanged")
                              ?? throw new InvalidOperationException("The tab control has no SelectedTabChanged event.");
                var content = new Content(searchForm, mainForm, tabControl, page);
                changed.AddEventHandler(tabControl, Delegate.CreateDelegate(changed.EventHandlerType, content, typeof(Content).GetMethod(nameof(Content.OnSelectedTabChanged))));
                content.TakeShortcuts(Field(searchForm, "toolbarsManager"));
                if (!ReferenceEquals(selected.GetValue(tabControl, null), selectedBefore)) selected.SetValue(tabControl, selectedBefore, null);
                attached.Tab = tab;
                attached.Content = content;
            }
            catch
            {
                Undo(tabControl, tabs, before, selected, selectedBefore);
                throw;
            }
        }

        /// <summary>Takes a half-added tab out again: left selected, it would make Citavi's window fail when it closes.</summary>
        private static void Undo(Control tabControl, object tabs, System.Collections.Generic.IList<object> before, PropertyInfo selected, object selectedBefore)
        {
            try { selected.SetValue(tabControl, selectedBefore, null); }
            catch (Exception ex) { BridgeLog.Write("Fulltext tab: earlier tab not selected again: " + ex.GetBaseException().Message); }
            foreach (var added in Cv.Items(tabs).ToList().Where(t => !before.Any(b => ReferenceEquals(b, t))))
            {
                try { Cv.Call(tabs, "Remove", added); }
                catch (Exception ex) { BridgeLog.Write("Fulltext tab: leftover tab not removed: " + ex.GetBaseException().Message); }
            }
        }

        /// <summary>Shows our search screen while the tab is selected.</summary>
        private sealed class Content
        {
            private readonly Form _searchForm;
            private readonly SwissAcademic.Citavi.Shell.MainForm _mainForm;
            private readonly Control _tabControl;
            private readonly Control _page;
            private FulltextSearchDialog _screen;
            private IButtonControl _citaviAcceptButton;
            private readonly Control[] _resultButtons;
            private bool[] _resultButtonsEnabled; // earlier state while they are put away, else null
            private object _disabledToolbars;   // only if single shortcuts cannot be cancelled

            public Content(Form searchForm, SwissAcademic.Citavi.Shell.MainForm mainForm, Control tabControl, Control page)
            {
                _searchForm = searchForm;
                _mainForm = mainForm;
                _tabControl = tabControl;
                _page = page;
                // "Save search", "Apply search results as selection", "More actions": outside the tabs, for Citavi's results.
                _resultButtons = new[] { "saveSavedSearchButton", "selectionButton", "contextMenuButton" }
                    .Select(name => Field(searchForm, name) as Control ?? throw new InvalidOperationException("SearchForm." + name + " not found."))
                    .ToArray();
            }

            private bool IsSelected => Cv.GetString(Cv.Get(_tabControl, "SelectedTab"), "Key") == TabKey;

            /// <summary>Runs after Citavi's own handler. Pages of this control are not reliably hidden, so the event is used.</summary>
            public void OnSelectedTabChanged(object sender, EventArgs e)
            {
                try
                {
                    if (_searchForm.IsDisposed || _searchForm.Disposing) return;
                    if (IsSelected) Enter();
                    else Leave();
                }
                catch (Exception ex)
                {
                    BridgeLog.Write("Fulltext tab failed: " + ex);
                }
            }

            /// <summary>
            /// The toolbars manager handles Enter, Ctrl+A, Ctrl+C and others before any control sees them, and its commands
            /// would act on the hidden results of the quick search.
            /// </summary>
            public void TakeShortcuts(object toolbarsManager)
            {
                if (toolbarsManager == null) throw new InvalidOperationException("SearchForm.toolbarsManager not found.");
                var shortcut = toolbarsManager.GetType().GetEvent("BeforeShortcutKeyProcessed");
                var args = shortcut?.EventHandlerType.GetMethod("Invoke").GetParameters()[1].ParameterType;
                if (args != null && typeof(CancelEventArgs).IsAssignableFrom(args))
                    shortcut.AddEventHandler(toolbarsManager, Delegate.CreateDelegate(shortcut.EventHandlerType, this, typeof(Content).GetMethod(nameof(OnShortcut))));
                else
                    _disabledToolbars = toolbarsManager;
            }

            public void OnShortcut(object sender, CancelEventArgs e)
            {
                try
                {
                    if (!IsSelected) return;
                    var shortcut = Cv.Get(Cv.Get(Cv.Get(e, "Tool"), "SharedProps"), "Shortcut");
                    var closesWindow = shortcut is Shortcut s && (s == Shortcut.CtrlW || s == Shortcut.CtrlShiftW);
                    if (!closesWindow) e.Cancel = true;
                }
                catch (Exception ex)
                {
                    BridgeLog.Write("Fulltext tab: shortcut not handled: " + ex.GetBaseException().Message);
                }
            }

            private void SetToolbarsEnabled(bool enabled)
            {
                _disabledToolbars?.GetType().GetProperty("Enabled")?.SetValue(_disabledToolbars, enabled, null);
            }

            /// <summary>
            /// Citavi keeps setting Visible of these buttons, also when idle and when a search ends late. An empty region
            /// hides them without interfering, and disabled they cannot be reached by keyboard either.
            /// </summary>
            private void PutResultButtonsAway(bool away)
            {
                if (away == (_resultButtonsEnabled != null)) return;
                if (away)
                {
                    _resultButtonsEnabled = _resultButtons.Select(b => b.Enabled).ToArray();
                    foreach (var button in _resultButtons)
                    {
                        var nothing = new Region();
                        nothing.MakeEmpty();
                        button.Region = nothing;
                        button.Enabled = false;
                    }
                }
                else
                {
                    for (var i = 0; i < _resultButtons.Length; i++)
                    {
                        _resultButtons[i].Region = null;
                        _resultButtons[i].Enabled = _resultButtonsEnabled[i];
                    }
                    _resultButtonsEnabled = null;
                }
            }

            private void Enter()
            {
                PutResultButtonsAway(true);
                // Built when first shown, so that Citavi's own search opens as fast as before.
                ShowScreen();
                SetToolbarsEnabled(false);
                if (_searchForm.AcceptButton != null) _citaviAcceptButton = _searchForm.AcceptButton;
                _searchForm.AcceptButton = null; // Enter searches in our screen, not in Citavi's quick search
                _searchForm.BeginInvoke((Action)(() =>
                {
                    if (_screen != null && !_screen.IsDisposed && IsSelected) _screen.FocusQuery();
                }));
            }

            /// <summary>Builds the search screen anew in the current language. Results on it are gone.</summary>
            public void Rebuild()
            {
                if (_screen == null) return;
                var old = _screen;
                _screen = null;
                _page.Controls.Remove(old);
                old.Dispose();
                if (IsSelected) ShowScreen();
            }

            private void ShowScreen()
            {
                if (_screen == null)
                {
                    _screen = FulltextSearchDialog.Create(_mainForm, Projects.NameOf(_mainForm));
                    _page.Controls.Add(_screen);
                    _screen.Show();
                }
                _screen.BringToFront();
            }

            private void Leave()
            {
                PutResultButtonsAway(false);
                SetToolbarsEnabled(true);
                // Citavi may already have set the button of the newly selected tab.
                if (_searchForm.AcceptButton == null) _searchForm.AcceptButton = _citaviAcceptButton;
                _citaviAcceptButton = null;
            }
        }

        private static SwissAcademic.Citavi.Shell.MainForm MainFormOf(Form searchForm)
        {
            var forms = Bootstrap.GetOpenForms();
            var shell = Cv.Get(searchForm, "ProjectShell");
            return shell == null
                ? (forms.Count == 1 ? forms[0] : null)
                : forms.FirstOrDefault(f => ReferenceEquals(Cv.Get(f, "ProjectShell"), shell));
        }

        private static object Field(object obj, string name)
        {
            for (var t = obj.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, Any | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(obj);
            }
            return null;
        }

        private static string Title() => T("Fulltext / Semantic");
    }
}
