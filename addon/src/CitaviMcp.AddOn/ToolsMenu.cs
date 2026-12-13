using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;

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
        private const string ClientPrefix = "CitaviMcp.Client.";
        private const string OpenConfigKey = "CitaviMcp.OpenConfig";
        private const string OpenLogKey = "CitaviMcp.OpenLog";
        private const string OpenFolderKey = "CitaviMcp.OpenFolder";

        private static readonly Dictionary<string, McpClientInfo> Clients =
            new Dictionary<string, McpClientInfo>(StringComparer.Ordinal);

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

                        AddButton(sub, StatusKey, "Status...", imageAndTextStyle, MenuIcons.Status());
                        AddButton(sub, CopyUrlKey, "Copy MCP URL", imageAndTextStyle, MenuIcons.CopyUrl());

                        for (var i = 0; i < clients.Count; i++)
                        {
                            var client = clients[i];
                            var btn = AddButton(sub, ClientPrefix + client.Id, ClientLabel(client), imageAndTextStyle, MenuIcons.ForClient(client));
                            if (i == 0) SetProp(btn, "HasSeparator", true);
                        }

                        var cfgBtn = AddButton(sub, OpenConfigKey, "Open config.json", imageAndTextStyle, MenuIcons.Config());
                        SetProp(cfgBtn, "HasSeparator", true);
                        AddButton(sub, OpenLogKey, "Open citavi-mcp.log", imageAndTextStyle, MenuIcons.Log());
                        AddButton(sub, OpenFolderKey, "Open Data Folder", imageAndTextStyle, MenuIcons.Folder());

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
            }
            catch (Exception ex)
            {
                BridgeLog.Write("Tools menu attach failed: " + ex);
            }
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
                case OpenConfigKey:
                    if (!File.Exists(BridgeConfig.FilePath)) BridgeConfig.LoadOrCreate();
                    OpenShell(mainForm, BridgeConfig.FilePath);
                    return true;
                case OpenLogKey:
                    if (File.Exists(BridgeLog.LogFilePath))
                        OpenShell(mainForm, BridgeLog.LogFilePath);
                    else
                        MessageBox.Show(mainForm, "No log file exists yet:\n" + BridgeLog.LogFilePath,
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
                        $"Added Citavi MCP to {client.DisplayName}.\n\nConfig: {client.ConfigPath}\n\nRestart {client.DisplayName} to activate.",
                        "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var choice = MessageBox.Show(mainForm,
                    $"Citavi MCP is already configured in {client.DisplayName}.\n\nConfig: {client.ConfigPath}\n\n" +
                    $"Yes = Update configuration\nNo = Remove from {client.DisplayName}\nCancel = Do nothing",
                    "Citavi MCP", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                if (choice == DialogResult.Yes)
                {
                    var exe = RequireStdioExe(mainForm);
                    if (exe == null) return;
                    client.Install(exe);
                    RefreshClientLabel(mainForm, client);
                    MessageBox.Show(mainForm,
                        $"Updated Citavi MCP in {client.DisplayName}.\n\nConfig: {client.ConfigPath}\n\nRestart {client.DisplayName} to apply.",
                        "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else if (choice == DialogResult.No)
                {
                    client.Remove();
                    RefreshClientLabel(mainForm, client);
                    MessageBox.Show(mainForm,
                        $"Removed Citavi MCP from {client.DisplayName}.\n\nRestart {client.DisplayName} to apply.",
                        "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                BridgeLog.Write($"Client integration ({client.Id}) failed: {ex}");
                MessageBox.Show(mainForm,
                    $"Could not update {client.DisplayName}:\n{ex.Message}",
                    "Citavi MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static string RequireStdioExe(IWin32Window owner)
        {
            var exe = ClientIntegrations.FindStdioExe();
            if (exe != null) return exe;
            MessageBox.Show(owner,
                "citavi-mcp.exe was not found next to CitaviMcp.AddOn.dll.\n\n" +
                "Please place citavi-mcp.exe in Citavi's AddOns folder alongside CitaviMcp.AddOn.dll.",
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
            {
                try
                {
                    var manager = Cv.Call(form, "GetMainCommandbarManager");
                    if (manager == null) continue;
                    foreach (var ws in Workspaces)
                    {
                        try
                        {
                            var barId = Enum.Parse(Cv.RequireType(ws.BarEnum), "Menu");
                            var menuId = Enum.Parse(Cv.RequireType(ws.MenuEnum), "Tools");
                            var bar = Cv.Call(manager, ws.Getter, barId);
                            var toolsMenu = Cv.Call(bar, "GetCommandbarMenu", menuId);
                            var sub = Cv.Call(toolsMenu, "GetCommandbarMenu", MenuKey);
                            var btn = Cv.Call(sub, "GetCommandbarButton", key);
                            SetProp(btn, "Text", label);
                        }
                        catch
                        {
                            // Ignore missing workspace.
                        }
                    }
                }
                catch
                {
                    // Ignore non-main forms.
                }
            }
        }

        private static string ClientLabel(McpClientInfo client) =>
            client.IsConfigured ? "\u2713 " + client.DisplayName : "Add to " + client.DisplayName;

        private static void ShowStatus(IWin32Window owner)
        {
            var server = Bootstrap.Server;
            var version = typeof(ToolsMenu).Assembly.GetName().Version.ToString(3);
            var status = server != null
                ? $"Running\nMCP endpoint: http://127.0.0.1:{server.Port}/mcp\nRPC endpoint: http://127.0.0.1:{server.Port}/rpc\n" +
                  $"Mode: {(server.ReadOnly ? "Read-only" : "Read-write")}\nRegistered MCP tools: {server.ToolCount}"
                : "Not running" + (string.IsNullOrEmpty(Bootstrap.LastError) ? "" : $"\nError: {Bootstrap.LastError}");

            var text = $"Citavi MCP v{version}\n" +
                       "Osman Durmaz (github.com/osmndrmz/citavi-mcp)\n\n" +
                       $"Status: {status}\n\n" +
                       $"Config: {BridgeConfig.FilePath}\n" +
                       $"Log: {BridgeLog.LogFilePath}";

            MessageBox.Show(owner, text, "Citavi MCP", MessageBoxButtons.OK,
                server != null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private static void CopyMcpUrl(IWin32Window owner)
        {
            var port = Bootstrap.Server?.Port ?? BridgeConfig.Current?.Port ?? BridgeConfig.DefaultPort;
            var url = $"http://127.0.0.1:{port}/mcp";
            Clipboard.SetText(url);
            MessageBox.Show(owner, "Copied to clipboard:\n" + url, "Citavi MCP",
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
                MessageBox.Show(owner, $"Could not open '{path}':\n{ex.Message}", "Citavi MCP",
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
