using System;
using System.IO;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// MCPCONFIG, OpenCAD2D's own command (AutoCAD has none), and the Copy MCP Config button of the Manage tab that runs it: it puts
    /// on the clipboard the <c>mcpServers</c> settings an AI client needs to drive this OpenCAD2D, which are the full path of
    /// <c>OpenCAD2D.Mcp.exe</c> beside the running <c>OpenCAD2D.exe</c> and the argument <c>--attach</c>.
    /// </summary>
    public sealed partial class MainViewModel
    {
        internal const string McpConfigName = "MCPCONFIG";
        private const string McpServerFile = "OpenCAD2D.Mcp.exe";

        /// <summary>
        /// Gets or sets the folder of the running <c>OpenCAD2D.exe</c>, where MCPCONFIG looks for <c>OpenCAD2D.Mcp.exe</c>: the
        /// folder the program started from. A test sets a folder of its own.
        /// </summary>
        internal string AppFolder { get; set; } = AppDomain.CurrentDomain.BaseDirectory;

        /// <summary>
        /// MCPCONFIG: copies the settings of <see cref="McpConfigText"/> to the clipboard with <see cref="WriteClipboardText"/> and
        /// says so on the command line. Where <c>OpenCAD2D.Mcp.exe</c> is not beside <c>OpenCAD2D.exe</c>, or the window has no
        /// clipboard, it says that in words and copies nothing; so it does where another program keeps the clipboard in use.
        /// </summary>
        private void CopyMcpConfig()
        {
            string server = Path.Combine(Path.GetFullPath(AppFolder), McpServerFile);

            if (!File.Exists(server))
            {
                Say(
                    CadTexts.Format(
                        "ui.main.is-not-beside-opencad2d-exe-nothing",
                        McpServerFile,
                        Path.GetDirectoryName(server)
                    )
                );
                return;
            }

            if (WriteClipboardText == null)
            {
                Say(CadTexts.Get("ui.main.mcpconfig-needs-the-clipboard-which-the"));
                return;
            }

            if (CopyToClipboard(McpConfigText(server)))
            {
                Say(CadTexts.Get("ui.main.mcp-config-copied-paste-it-into"));
            }
        }

        /// <summary>
        /// The settings of an MCP client for OpenCAD2D, as JSON: <c>mcpServers</c> holding <c>opencad2d</c>, whose <c>command</c> is
        /// the path of the server and whose <c>args</c> are <c>["--attach"]</c>, so that it drives the running app and not a
        /// process of its own. The path is written as the JSON writer of the exports writes a string, its backslashes doubled.
        /// </summary>
        /// <param name="server">The full path of <c>OpenCAD2D.Mcp.exe</c>.</param>
        internal static string McpConfigText(string server) =>
            // not translated: JSON
            "{\n"
            + "  \"mcpServers\": {\n"
            + "    \"opencad2d\": {\n"
            + "      \"command\": "
            + new CadJsonWriter().Value(server)
            + ",\n"
            + "      \"args\": [\"--attach\"]\n"
            + "    }\n"
            + "  }\n"
            + "}";
    }
}
