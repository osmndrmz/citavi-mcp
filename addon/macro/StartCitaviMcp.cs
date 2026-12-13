// Citavi macro: starts the Citavi MCP add-on in this Citavi session (Option C, Citavi's macro feature).
// Run it once per Citavi session: Tools > Macro Editor (Alt+F11) > open file > run (F5).
//
// Setup.cmd (install-macro.ps1) places CitaviMcp.AddOn.dll, citavi-mcp.exe and this macro in %APPDATA%\citavi-mcp.

using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

public static class CitaviMacro
{
    public static void Main()
    {
        var dll = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "citavi-mcp", "CitaviMcp.AddOn.dll");

        if (!File.Exists(dll))
        {
            MessageBox.Show("Not found: " + dll + "\n\nPlease run Setup from the citavi-mcp macro package first.", "citavi-mcp");
            return;
        }

        var result = Assembly.LoadFrom(dll)
            .GetType("CitaviMcp.AddOn.MacroEntry", true)
            .GetMethod("Start")
            .Invoke(null, null);

        MessageBox.Show(Convert.ToString(result), "citavi-mcp");
    }
}
