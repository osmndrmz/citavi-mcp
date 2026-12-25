using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using CitaviMcp.AddOn.Fulltext;
using Newtonsoft.Json.Linq;
using static CitaviMcp.AddOn.UiText;

namespace CitaviMcp.AddOn
{
    /// <summary>
    /// Adds a "Citavi MCP" submenu under Citavi's Tools menu in all three main workspaces
    /// (References, Knowledge Organizer, Task Planner) with status, quick-connect buttons
    /// for detected AI/MCP clients, and shortcuts to config.json and citavi-mcp.log.
    /// </summary>
    internal static class ToolsMenu
    {
        private const string MenuKey = "CitaviMcp.ToolsMenu";
        private const string StatusKey = "CitaviMcp.Status";
        private const string CopyUrlKey = "CitaviMcp.CopyMcpUrl";
        private const string FulltextMenuKey = "CitaviMcp.FulltextMenu";
        private const string SearchFulltextKey = "CitaviMcp.SearchFulltext";
        private const string ToolbarSearchFulltextKey = "CitaviMcp.Toolbar.SearchFulltext";
        private const string IndexSelectedKey = "CitaviMcp.IndexSelected";
        private const string IndexFilteredKey = "CitaviMcp.IndexFiltered";
        private const string IndexUpdateKey = "CitaviMcp.IndexUpdate";
        private const string IndexRebuildKey = "CitaviMcp.IndexRebuild";
        private const string IndexStatusKey = "CitaviMcp.IndexStatus";
        private const string IndexClearKey = "CitaviMcp.IndexClear";
        private const string ClientPrefix = "CitaviMcp.Client.";
        private const string OpenConfigKey = "CitaviMcp.OpenConfig";
        private const string OpenLogKey = "CitaviMcp.OpenLog";
        private const string OpenFolderKey = "CitaviMcp.OpenFolder";

        private static readonly Dictionary<string, McpClientInfo> Clients =
            new Dictionary<string, McpClientInfo>(StringComparer.Ordinal);

        /// <summary>Menu entries with a fixed text; also used to relabel them when Citavi's language is switched.</summary>
        private static string Label(string key)
        {
            switch (key)
            {
                case StatusKey: return T("Status...");
                case CopyUrlKey: return T("Copy MCP URL");
                case FulltextMenuKey: return T("Fulltext Index");
                case SearchFulltextKey: return T("Search Fulltext...");
                case ToolbarSearchFulltextKey: return T("Fulltext Search");
                case IndexSelectedKey: return T("Index Selected Reference(s)");
                case IndexFilteredKey: return T("Index Filtered References");
                case IndexUpdateKey: return T("Update Index (Incremental)");
                case IndexRebuildKey: return T("Rebuild Full Index...");
                case IndexStatusKey: return T("Index Status / Progress...");
                case IndexClearKey: return T("Clear Local Index...");
                case OpenConfigKey: return T("Open {0}", "config.json");
                case OpenLogKey: return T("Open {0}", "citavi-mcp.log");
                case OpenFolderKey: return T("Open Data Folder");
                default: throw new ArgumentOutOfRangeException(nameof(key), key, null);
            }
        }

        private static readonly (string Getter, string BarEnum, string MenuEnum)[] Workspaces =
        {
            ("GetReferenceEditorCommandbar", "SwissAcademic.Citavi.Shell.MainFormReferenceEditorCommandbarId", "SwissAcademic.Citavi.Shell.MainFormReferenceEditorCommandbarMenuId"),
            ("GetKnowledgeOrganizerCommandbar", "SwissAcademic.Citavi.Shell.MainFormKnowledgeOrganizerCommandbarId", "SwissAcademic.Citavi.Shell.MainFormKnowledgeOrganizerCommandbarMenuId"),
            ("GetTaskPlannerCommandbar", "SwissAcademic.Citavi.Shell.MainFormTaskPlannerCommandbarId", "SwissAcademic.Citavi.Shell.MainFormTaskPlannerCommandbarMenuId"),
        };

        public static void Attach(Form mainForm)
        {
            if (mainForm == null) return;
            try
            {
                UiText.Refresh();
                var manager = Cv.Call(mainForm, "GetMainCommandbarManager");
                if (manager == null) return;

                var styleType = Cv.FindType("SwissAcademic.Controls.CommandbarItemStyle");
                if (styleType == null) return;
                var imageAndTextStyle = Enum.Parse(styleType, "ImageAndText");

                var clients = ClientIntegrations.DetectInstalled();
                lock (Clients)
                {
                    Clients.Clear();
                    foreach (var c in clients) Clients[ClientPrefix + c.Id] = c;
                }

                var attached = 0;
                foreach (var ws in Workspaces)
                {
                    try
                    {
                        var barId = Enum.Parse(Cv.RequireType(ws.BarEnum), "Menu");
                        var menuId = Enum.Parse(Cv.RequireType(ws.MenuEnum), "Tools");
                        var bar = Cv.Call(manager, ws.Getter, barId);
                        var toolsMenu = Cv.Call(bar, "GetCommandbarMenu", menuId);
                        if (toolsMenu == null) continue;

                        var citaviIcon = MenuIcons.CitaviMcp();
                        var sub = Cv.Call(toolsMenu, "AddCommandbarMenu", MenuKey, "Citavi MCP", imageAndTextStyle, citaviIcon);
                        if (sub == null) continue;
                        SetProp(sub, "HasSeparator", true);
                        ApplyIcon(sub, citaviIcon, imageAndTextStyle);

                        AddButton(sub, StatusKey, Label(StatusKey), imageAndTextStyle, MenuIcons.Status());
                        AddButton(sub, CopyUrlKey, Label(CopyUrlKey), imageAndTextStyle, MenuIcons.CopyUrl());

                        var ftSub = Cv.Call(sub, "AddCommandbarMenu", FulltextMenuKey, Label(FulltextMenuKey), imageAndTextStyle, MenuIcons.FulltextIndex());
                        if (ftSub != null)
                        {
                            SetProp(ftSub, "HasSeparator", true);
                            ApplyIcon(ftSub, MenuIcons.FulltextIndex(), imageAndTextStyle);

                            AddButton(ftSub, SearchFulltextKey, Label(SearchFulltextKey), imageAndTextStyle, MenuIcons.FulltextIndex());
                            var indexSelectedBtn = AddButton(ftSub, IndexSelectedKey, Label(IndexSelectedKey), imageAndTextStyle, MenuIcons.IndexSelected());
                            SetProp(indexSelectedBtn, "HasSeparator", true);
                            AddButton(ftSub, IndexFilteredKey, Label(IndexFilteredKey), imageAndTextStyle, MenuIcons.IndexFiltered());

                            var updBtn = AddButton(ftSub, IndexUpdateKey, Label(IndexUpdateKey), imageAndTextStyle, MenuIcons.IndexUpdate());
                            SetProp(updBtn, "HasSeparator", true);
                            AddButton(ftSub, IndexRebuildKey, Label(IndexRebuildKey), imageAndTextStyle, MenuIcons.IndexRebuild());

                            var stBtn = AddButton(ftSub, IndexStatusKey, Label(IndexStatusKey), imageAndTextStyle, MenuIcons.Status());
                            SetProp(stBtn, "HasSeparator", true);
                            AddButton(ftSub, IndexClearKey, Label(IndexClearKey), imageAndTextStyle, MenuIcons.IndexClear());
                        }

                        for (var i = 0; i < clients.Count; i++)
                        {
                            var client = clients[i];
                            var btn = AddButton(sub, ClientPrefix + client.Id, ClientLabel(client), imageAndTextStyle, MenuIcons.ForClient(client));
                            if (i == 0) SetProp(btn, "HasSeparator", true);
                        }

                        var cfgBtn = AddButton(sub, OpenConfigKey, Label(OpenConfigKey), imageAndTextStyle, MenuIcons.Config());
                        SetProp(cfgBtn, "HasSeparator", true);
                        AddButton(sub, OpenLogKey, Label(OpenLogKey), imageAndTextStyle, MenuIcons.Log());
                        AddButton(sub, OpenFolderKey, Label(OpenFolderKey), imageAndTextStyle, MenuIcons.Folder());

                        attached++;
                    }
                    catch (Exception ex)
                    {
                        BridgeLog.Write($"Tools menu attach skipped ({ws.Getter}): {ex.GetBaseException().Message}");
                    }
                }

                if (attached > 0)
                {
                    var clientSummary = clients.Count > 0 ? "; clients: " + string.Join(", ", clients.Select(c => c.DisplayName)) : "";
                    BridgeLog.Write($"Tools menu attached ({attached}/3 workspaces{clientSummary})");
                }

                AttachToolbarSearchButton(manager, imageAndTextStyle);
            }
            catch (Exception ex)
            {
                BridgeLog.Write("Tools menu attach failed: " + ex);
            }
        }

        private static void AttachToolbarSearchButton(object manager, object imageAndTextStyle)
        {
            try
            {
                var barEnum = Cv.RequireType("SwissAcademic.Citavi.Shell.MainFormReferenceEditorCommandbarId");
                var toolbarId = Enum.Parse(barEnum, "Toolbar");
                var toolbarBar = Cv.Call(manager, "GetReferenceEditorCommandbar", toolbarId);
                if (toolbarBar == null) return;

                if (Cv.Call(toolbarBar, "GetCommandbarButton", ToolbarSearchFulltextKey) != null) return;

                var ultraToolbar = Cv.Get(toolbarBar, "Toolbar");
                var tools = Cv.Get(ultraToolbar, "Tools");
                int anchorIdx = -1;
                string anchorKey = null;

                var menuEnum = Cv.FindType("SwissAcademic.Citavi.Shell.MainFormReferenceEditorCommandbarMenuId");
                if (menuEnum != null && tools != null)
                {
                    var searchOnlineMenu = Cv.Call(toolbarBar, "GetCommandbarMenu", Enum.Parse(menuEnum, "SearchOnline"));
                    if (searchOnlineMenu != null)
                    {
                        var searchOnlineTool = Cv.Get(searchOnlineMenu, "Tool");
                        anchorKey = Cv.Get(searchOnlineTool, "Key") as string;
                        if (!string.IsNullOrEmpty(anchorKey))
                        {
                            anchorIdx = Convert.ToInt32(Cv.Call(tools, "IndexOf", anchorKey));
                        }
                        if (anchorIdx < 0 && searchOnlineTool != null)
                        {
                            anchorIdx = Convert.ToInt32(Cv.Call(tools, "IndexOf", searchOnlineTool));
                        }
                    }
                }

                if (anchorIdx < 0 && tools != null)
                {
                    int i = 0;
                    foreach (var t in Cv.Items(tools))
                    {
                        var key = Cv.Get(t, "Key") as string;
                        if (!string.IsNullOrEmpty(key) &&
                            (key.IndexOf("SearchOnline", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             key.IndexOf("OnlineSearch", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            anchorIdx = i;
                            anchorKey = key;
                            break;
                        }
                        i++;
                    }
                }

                var icon = MenuIcons.FulltextIndex();
                if (anchorIdx >= 0)
                {
                    var btn = Cv.Call(toolbarBar, "InsertCommandbarButton", anchorIdx + 1, ToolbarSearchFulltextKey, Label(ToolbarSearchFulltextKey), imageAndTextStyle, icon);
                    ApplyIcon(btn, icon, imageAndTextStyle);
                    SetProp(btn, "HasSeparator", false);
                    BridgeLog.Write($"Toolbar Fulltext Search button inserted at index {anchorIdx + 1} (after {anchorKey})");
                }
                else
                {
                    var btn = AddButton(toolbarBar, ToolbarSearchFulltextKey, Label(ToolbarSearchFulltextKey), imageAndTextStyle, icon);
                    SetProp(btn, "HasSeparator", true);
                    BridgeLog.Write("Toolbar Fulltext Search button appended (SearchOnline anchor not found)");
                }
            }
            catch (Exception ex)
            {
                BridgeLog.Write("Toolbar Fulltext Search attach failed: " + ex);
            }
        }

        /// <summary>Puts the current language on the entries of one window. Entries not there yet are skipped.</summary>
        public static void Relabel(Form mainForm)
        {
            var topKeys = new[] { StatusKey, CopyUrlKey, OpenConfigKey, OpenLogKey, OpenFolderKey };
            var fulltextKeys = new[] { SearchFulltextKey, IndexSelectedKey, IndexFilteredKey, IndexUpdateKey, IndexRebuildKey, IndexStatusKey, IndexClearKey };
            List<KeyValuePair<string, McpClientInfo>> clients;
            lock (Clients) clients = Clients.ToList();

            foreach (var sub in Submenus(mainForm))
            {
                foreach (var key in topKeys) SetLabel(sub, key, Label(key));
                foreach (var c in clients) SetLabel(sub, c.Key, ClientLabel(c.Value));
                var fulltext = TryCall(sub, "GetCommandbarMenu", FulltextMenuKey);
                SetProp(fulltext, "Text", Label(FulltextMenuKey));
                foreach (var key in fulltextKeys) SetLabel(fulltext, key, Label(key));
            }

            var manager = TryCall(mainForm, "GetMainCommandbarManager");
            var barType = Cv.FindType("SwissAcademic.Citavi.Shell.MainFormReferenceEditorCommandbarId");
            if (manager == null || barType == null) return;
            SetLabel(TryCall(manager, "GetReferenceEditorCommandbar", Enum.Parse(barType, "Toolbar")), ToolbarSearchFulltextKey, Label(ToolbarSearchFulltextKey));
        }

        private static void SetLabel(object menu, string key, string label) =>
            SetProp(TryCall(menu, "GetCommandbarButton", key), "Text", label);

        private static object TryCall(object target, string method, params object[] args)
        {
            try { return target == null ? null : Cv.Call(target, method, args); }
            catch { return null; } // not in this window or workspace
        }

        /// <summary>The "Citavi MCP" submenu of each workspace of one window.</summary>
        private static List<object> Submenus(Form mainForm)
        {
            var found = new List<object>();
            var manager = TryCall(mainForm, "GetMainCommandbarManager");
            if (manager == null) return found;
            foreach (var ws in Workspaces)
            {
                var barType = Cv.FindType(ws.BarEnum);
                var menuType = Cv.FindType(ws.MenuEnum);
                if (barType == null || menuType == null) continue;
                var bar = TryCall(manager, ws.Getter, Enum.Parse(barType, "Menu"));
                var sub = TryCall(TryCall(bar, "GetCommandbarMenu", Enum.Parse(menuType, "Tools")), "GetCommandbarMenu", MenuKey);
                if (sub != null) found.Add(sub);
            }
            return found;
        }

        public static bool HandleCommand(Form mainForm, string key)
        {
            if (key != null && key.StartsWith(ClientPrefix, StringComparison.Ordinal))
            {
                HandleClientCommand(mainForm, key);
                return true;
            }

            switch (key)
            {
                case StatusKey:
                    ShowStatus(mainForm);
                    return true;
                case CopyUrlKey:
                    CopyMcpUrl(mainForm);
                    return true;
                case SearchFulltextKey:
                case ToolbarSearchFulltextKey:
                    HandleSearchFulltext(mainForm);
                    return true;
                case IndexSelectedKey:
                    HandleIndexSelected(mainForm);
                    return true;
                case IndexFilteredKey:
                    HandleIndexFiltered(mainForm);
                    return true;
                case IndexUpdateKey:
                    HandleIndexUpdate(mainForm);
                    return true;
                case IndexRebuildKey:
                    HandleIndexRebuild(mainForm);
                    return true;
                case IndexStatusKey:
                    HandleIndexStatus(mainForm);
                    return true;
                case IndexClearKey:
                    HandleIndexClear(mainForm);
                    return true;
                case OpenConfigKey:
                    if (!File.Exists(BridgeConfig.FilePath)) BridgeConfig.LoadOrCreate();
                    OpenShell(mainForm, BridgeConfig.FilePath);
                    return true;
                case OpenLogKey:
                    if (File.Exists(BridgeLog.LogFilePath))
                        OpenShell(mainForm, BridgeLog.LogFilePath);
                    else
                        MessageBox.Show(mainForm, T("No log file exists yet:\n{0}", BridgeLog.LogFilePath),
                            "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return true;
                case OpenFolderKey:
                    Directory.CreateDirectory(BridgeConfig.Directory);
                    OpenShell(mainForm, BridgeConfig.Directory);
                    return true;
                default:
                    return false;
            }
        }

        private static void HandleClientCommand(Form mainForm, string key)
        {
            McpClientInfo client;
            lock (Clients) Clients.TryGetValue(key, out client);
            if (client == null) return;

            try
            {
                client.RefreshConfigured();
                if (!client.IsConfigured)
                {
                    var exe = RequireStdioExe(mainForm);
                    if (exe == null) return;
                    client.Install(exe);
                    RefreshClientLabel(mainForm, client);
                    MessageBox.Show(mainForm,
                        T("Added Citavi MCP to {0}.\n\nConfig: {1}\n\nRestart {0} to activate.", client.DisplayName, client.ConfigPath),
                        "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var choice = MessageBox.Show(mainForm,
                    T("Citavi MCP is already configured in {0}.\n\nConfig: {1}\n\nYes = Update configuration\nNo = Remove from {0}\nCancel = Do nothing", client.DisplayName, client.ConfigPath),
                    "Citavi MCP", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                if (choice == DialogResult.Yes)
                {
                    var exe = RequireStdioExe(mainForm);
                    if (exe == null) return;
                    client.Install(exe);
                    RefreshClientLabel(mainForm, client);
                    MessageBox.Show(mainForm,
                        T("Updated Citavi MCP in {0}.\n\nConfig: {1}\n\nRestart {0} to apply.", client.DisplayName, client.ConfigPath),
                        "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else if (choice == DialogResult.No)
                {
                    client.Remove();
                    RefreshClientLabel(mainForm, client);
                    MessageBox.Show(mainForm,
                        T("Removed Citavi MCP from {0}.\n\nRestart {0} to apply.", client.DisplayName),
                        "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                BridgeLog.Write($"Client integration ({client.Id}) failed: {ex}");
                MessageBox.Show(mainForm,
                    T("Could not update {0}:\n{1}", client.DisplayName, ex.Message),
                    "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static string RequireStdioExe(IWin32Window owner)
        {
            var exe = ClientIntegrations.FindStdioExe();
            if (exe != null) return exe;
            MessageBox.Show(owner,
                T("citavi-mcp.exe was not found next to CitaviMcp.AddOn.dll.\n\nPlease place citavi-mcp.exe in Citavi's AddOns folder alongside CitaviMcp.AddOn.dll."),
                "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        private static void RefreshClientLabel(Form mainForm, McpClientInfo client)
        {
            var label = ClientLabel(client);
            var key = ClientPrefix + client.Id;
            var forms = Bootstrap.GetOpenForms().Cast<Form>().ToList();
            if (mainForm != null && !forms.Contains(mainForm)) forms.Add(mainForm);

            foreach (var form in forms)
                foreach (var sub in Submenus(form))
                    SetLabel(sub, key, label);
        }

        private static string ClientLabel(McpClientInfo client) =>
            client.IsConfigured ? "\u2713 " + client.DisplayName : T("Add to {0}", client.DisplayName);

        private static void ShowStatus(Form owner)
        {
            var server = Bootstrap.Server;
            var version = typeof(ToolsMenu).Assembly.GetName().Version.ToString(3);
            var projectName = GetProjectName(owner);
            var ftLine = GetFulltextSummaryLine(projectName);
            var status = server != null
                ? T("Status: Running\nMCP endpoint: {0}\nRPC endpoint: {1}\nMode: {2}\nRegistered MCP tools: {3}",
                      $"http://127.0.0.1:{server.Port}/mcp", $"http://127.0.0.1:{server.Port}/rpc",
                      server.ReadOnly ? T("Read-only") : T("Read-write"), server.ToolCount) + "\n" + ftLine
                : T("Status: Not running") + (string.IsNullOrEmpty(Bootstrap.LastError) ? "" : "\n" + T("Error: {0}", Bootstrap.LastError));

            var text = $"Citavi MCP v{version}\n" +
                       "github.com/osmndrmz/citavi-mcp\n\n" +
                       status + "\n\n" +
                       T("Config: {0}\nLog: {1}", BridgeConfig.FilePath, BridgeLog.LogFilePath);

            var logo = MenuIcons.CitaviMcpLarge(64);
            using (var dlg = new Form())
            using (var pic = new PictureBox())
            using (var lbl = new Label())
            using (var okBtn = new Button())
            {
                dlg.Text = "Citavi MCP";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.AutoScaleMode = AutoScaleMode.Font;
                dlg.ClientSize = new Size(560, 220);

                pic.Location = new Point(20, 20);
                pic.Size = new Size(64, 64);
                pic.SizeMode = PictureBoxSizeMode.Zoom;
                pic.Image = logo;

                lbl.AutoSize = true;
                lbl.MaximumSize = new Size(440, 0);
                lbl.Location = new Point(100, 20);
                lbl.Text = text;

                okBtn.Text = T("OK");
                okBtn.DialogResult = DialogResult.OK;
                okBtn.Size = new Size(80, 28);

                dlg.Controls.Add(pic);
                dlg.Controls.Add(lbl);
                dlg.Controls.Add(okBtn);
                dlg.AcceptButton = okBtn;
                dlg.CancelButton = okBtn;

                dlg.PerformLayout();
                var contentWidth = Math.Max(460, lbl.Right + 24);
                var contentBottom = Math.Max(pic.Bottom, lbl.Bottom);
                var btnY = contentBottom + 18;
                okBtn.Location = new Point(contentWidth - okBtn.Width - 20, btnY);
                dlg.ClientSize = new Size(contentWidth, okBtn.Bottom + 18);

                try
                {
                    if (owner != null) dlg.ShowDialog(owner);
                    else dlg.ShowDialog();
                }
                finally
                {
                    pic.Image = null;
                }
            }
        }

        private static void HandleIndexSelected(Form mainForm)
        {
            var projectName = RequireProjectName(mainForm);
            if (projectName == null) return;

            var ids = CollectSelectedReferenceIds(mainForm);
            if (ids.Count == 0)
            {
                MessageBox.Show(mainForm,
                    T("No reference is currently selected.\n\nSelect one or more references (or a knowledge item linked to a reference) and try again."),
                    "Citavi MCP — " + T("Fulltext Index"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            FulltextIndexDialog.ShowAndStart(
                mainForm,
                projectName,
                T("Indexing {0} selected reference(s)...", ids.Count),
                () => IndexProcessClient.PostJson("/index/build", new
                {
                    project = projectName,
                    force = true,
                    referenceIds = ids,
                    waitSeconds = 0,
                }));
        }

        private static void HandleIndexFiltered(Form mainForm)
        {
            var projectName = RequireProjectName(mainForm);
            if (projectName == null) return;

            var ids = CollectReferenceIdsFromCall(mainForm, "GetFilteredReferences");
            if (ids.Count == 0)
            {
                MessageBox.Show(mainForm,
                    T("No references are visible in the current filter/view."),
                    "Citavi MCP — " + T("Fulltext Index"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (ids.Count > 50)
            {
                var confirm = MessageBox.Show(mainForm,
                    T("Index {0} filtered references in '{1}'?\n\nUnchanged references already in the index will be reused.", ids.Count, projectName),
                    "Citavi MCP — " + T("Fulltext Index"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (confirm != DialogResult.Yes) return;
            }

            FulltextIndexDialog.ShowAndStart(
                mainForm,
                projectName,
                T("Indexing {0} filtered reference(s)...", ids.Count),
                () => IndexProcessClient.PostJson("/index/build", new
                {
                    project = projectName,
                    force = false,
                    referenceIds = ids,
                    waitSeconds = 0,
                }));
        }

        private static void HandleIndexUpdate(Form mainForm)
        {
            var projectName = RequireProjectName(mainForm);
            if (projectName == null) return;

            FulltextIndexDialog.ShowAndStart(
                mainForm,
                projectName,
                T("Starting incremental index update..."),
                () => IndexProcessClient.PostJson("/index/build", new
                {
                    project = projectName,
                    force = false,
                    waitSeconds = 0,
                }));
        }

        private static void HandleIndexRebuild(Form mainForm)
        {
            var projectName = RequireProjectName(mainForm);
            if (projectName == null) return;

            var confirm = MessageBox.Show(mainForm,
                T("Rebuild the entire local fulltext index for '{0}' from scratch?\n\nThis re-extracts all local PDFs and sidecars; your Citavi project itself is not modified.", projectName),
                "Citavi MCP — " + T("Rebuild Fulltext Index"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            FulltextIndexDialog.ShowAndStart(
                mainForm,
                projectName,
                T("Rebuilding fulltext index from scratch..."),
                () => IndexProcessClient.PostJson("/index/build", new
                {
                    project = projectName,
                    force = true,
                    waitSeconds = 0,
                }));
        }

        private static void HandleSearchFulltext(Form mainForm)
        {
            if (RequireProjectName(mainForm) == null) return;
            SearchTab.Open(mainForm);
        }

        private static void HandleIndexStatus(Form mainForm)
        {
            var projectName = RequireProjectName(mainForm);
            if (projectName == null) return;
            FulltextIndexDialog.ShowStatus(mainForm, projectName);
        }

        private static void HandleIndexClear(Form mainForm)
        {
            var projectName = RequireProjectName(mainForm);
            if (projectName == null) return;

            var confirm = MessageBox.Show(mainForm,
                T("Delete the local fulltext index for '{0}'?\n\nYour Citavi project, PDFs, and sidecar files will NOT be touched.", projectName),
                "Citavi MCP — " + T("Clear Local Index"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;

            Task.Run(() =>
            {
                string msg;
                MessageBoxIcon icon;
                try
                {
                    IndexProcessClient.PostJson("/index/clear", new { project = projectName });
                    msg = T("Cleared the local fulltext index for '{0}'.", projectName);
                    icon = MessageBoxIcon.Information;
                }
                catch (Exception ex)
                {
                    msg = T("Could not clear local index:\n{0}", ex.GetBaseException().Message);
                    icon = MessageBoxIcon.Warning;
                }

                if (mainForm != null && !mainForm.IsDisposed && mainForm.IsHandleCreated)
                {
                    mainForm.BeginInvoke((Action)(() =>
                        MessageBox.Show(mainForm, msg, "Citavi MCP — " + T("Fulltext Index"), MessageBoxButtons.OK, icon)));
                }
            });
        }

        private static string GetProjectName(Form mainForm)
        {
            try
            {
                var project = Cv.Get(mainForm, "Project");
                return Cv.GetString(project, "Name");
            }
            catch
            {
                return null;
            }
        }

        private static string RequireProjectName(Form mainForm)
        {
            var name = GetProjectName(mainForm);
            if (!string.IsNullOrWhiteSpace(name)) return name;
            MessageBox.Show(mainForm, T("Open a Citavi project first."), "Citavi MCP — " + T("Fulltext Index"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }

        private static List<string> CollectSelectedReferenceIds(Form mainForm)
        {
            var ids = CollectReferenceIdsFromCall(mainForm, "GetSelectedReferences");
            if (ids.Count > 0) return ids;

            try
            {
                var activeRef = Cv.Get(mainForm, "ActiveReference");
                var activeId = Cv.Get(activeRef, "Id")?.ToString();
                if (!string.IsNullOrWhiteSpace(activeId))
                {
                    ids.Add(activeId);
                    return ids;
                }
            }
            catch { /* ignore */ }

            try
            {
                var activeKi = Cv.Get(mainForm, "ActiveKnowledgeItem");
                var kiRef = Cv.Get(activeKi, "Reference");
                var kiRefId = Cv.Get(kiRef, "Id")?.ToString();
                if (!string.IsNullOrWhiteSpace(kiRefId))
                    ids.Add(kiRefId);
            }
            catch { /* ignore */ }

            return ids;
        }

        private static List<string> CollectReferenceIdsFromCall(Form mainForm, string methodName)
        {
            var ids = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var list = Cv.Call(mainForm, methodName);
                foreach (var r in Cv.Items(list))
                {
                    var id = Cv.Get(r, "Id")?.ToString();
                    if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
                        ids.Add(id);
                }
            }
            catch
            {
                // Ignore if workspace does not expose this selector.
            }
            return ids;
        }

        private static string GetFulltextSummaryLine(string projectName)
        {
            if (string.IsNullOrWhiteSpace(projectName))
                return T("Fulltext index: (no project open)");

            var status = IndexProcessClient.TryPostJsonIfRunning("/index/status", new
            {
                project = projectName,
                includeReferences = false,
            }) as JObject;

            if (status != null)
            {
                var build = status["build"] as JObject;
                var state = (string)build?["state"];
                if (string.Equals(state, "running", StringComparison.OrdinalIgnoreCase))
                {
                    var proc = (int?)build["processedReferences"] ?? 0;
                    var tot = (int?)build["totalReferences"] ?? 0;
                    var chunks = (int?)build["totalChunks"] ?? 0;
                    return T("Fulltext index: building ({0}/{1}, {2} passages)", proc, tot, chunks);
                }
                if ((bool?)status["exists"] == true)
                {
                    var idx = (int?)status["indexedReferences"] ?? 0;
                    var tot = (int?)status["totalReferences"] ?? 0;
                    var chunks = (int?)status["totalChunks"] ?? 0;
                    return T("Fulltext index: {0} / {1} indexed ({2} passages)", idx, tot, chunks);
                }
                return T("Fulltext index: not built yet");
            }

            return IndexStore.Exists(projectName)
                ? T("Fulltext index: cached on disk (open Index Status for details)")
                : T("Fulltext index: not built yet");
        }

        private static void CopyMcpUrl(IWin32Window owner)
        {
            var port = Bootstrap.Server?.Port ?? BridgeConfig.Current?.Port ?? BridgeConfig.DefaultPort;
            var url = $"http://127.0.0.1:{port}/mcp";
            Clipboard.SetText(url);
            MessageBox.Show(owner, T("Copied to clipboard:\n{0}", url), "Citavi MCP",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void OpenShell(IWin32Window owner, string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, T("Could not open '{0}':\n{1}", path, ex.Message), "Citavi MCP",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static object AddButton(object menu, string key, string text, object style, System.Drawing.Image icon)
        {
            var btn = Cv.Call(menu, "AddCommandbarButton", key, text, style, icon);
            ApplyIcon(btn, icon, style);
            return btn;
        }

        private static void ApplyIcon(object item, System.Drawing.Image icon, object style)
        {
            if (item == null || icon == null) return;
            SetProp(item, "Image", icon);
            SetProp(item, "Style", style);
        }

        private static void SetProp(object target, string name, object value)
        {
            target?.GetType().GetProperty(name)?.SetValue(target, value, null);
        }
    }
}
