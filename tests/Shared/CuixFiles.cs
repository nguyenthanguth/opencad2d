using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace OpenCAD2D.Tests
{
    /// <summary>
    /// Customization files made in code: a zip of the XML parts AutoCAD 2021 writes (MenuGroup.cui with the macros,
    /// RibbonRoot.cui, PopMenuRoot.cui) and whatever other parts a test gives.
    /// </summary>
    internal sealed class CuixFiles
    {
        private readonly StringBuilder _macros = new StringBuilder();
        private readonly StringBuilder _panels = new StringBuilder();
        private readonly StringBuilder _tabs = new StringBuilder();
        private readonly StringBuilder _selectors = new StringBuilder();
        private readonly StringBuilder _menus = new StringBuilder();
        private readonly Dictionary<string, byte[]> _parts = new Dictionary<string, byte[]>();
        private readonly string _group;
        private readonly string _display;
        private int _uid;

        internal CuixFiles(string group, string display = null)
        {
            _group = group;
            _display = display;
        }

        private static string X(string text) => SecurityElement.Escape(text ?? string.Empty).Replace("\n", "&#xD;");

        internal CuixFiles Macro(
            string id,
            string name,
            string command,
            string small = "",
            string large = "",
            string help = null
        )
        {
            _macros
                .Append("<MenuMacro UID=\"" + id + "\"><Macro type=\"Any\">")
                .Append("<Name xlate=\"true\" UID=\"XLS\">" + X(name) + "</Name>")
                .Append("<Command>" + X(command) + "</Command>")
                .Append(help == null ? string.Empty : "<HelpString>" + X(help) + "</HelpString>")
                .Append("<SmallImage Name=\"" + X(small) + "\"/><LargeImage Name=\"" + X(large) + "\"/>")
                .Append("</Macro></MenuMacro>");
            return this;
        }

        internal static string Button(string macro, string style = "LargeWithText", string text = null) =>
            "<RibbonCommandButton UID=\"B"
            + macro
            + "\" Text=\""
            + X(text ?? macro)
            + "\" ButtonStyle=\""
            + style
            + "\" MenuMacroID=\""
            + macro
            + "\"/>";

        internal static string Toggle(string macro, string text) =>
            "<RibbonToggleButton UID=\"T"
            + macro
            + "\" Text=\""
            + X(text)
            + "\" ButtonStyle=\"SmallWithText\" MenuMacroID=\""
            + macro
            + "\"/>";

        internal static string Split(string text, string behavior, params string[] items) =>
            "<RibbonSplitButton UID=\"S"
            + X(text)
            + "\" Text=\""
            + X(text)
            + "\" Behavior=\""
            + behavior
            + "\" ButtonStyle=\"SmallWithText\">"
            + string.Concat(items)
            + "</RibbonSplitButton>";

        internal static string Separator => "<RibbonSeparator UID=\"SEP\"/>";

        internal static string Row(params string[] items) =>
            "<RibbonRow UID=\"ROW\">" + string.Concat(items) + "</RibbonRow>";

        internal static string SubPanel(params string[] rows) =>
            "<RibbonRowPanel UID=\"SUB\">" + string.Concat(rows) + "</RibbonRowPanel>";

        internal static string Break => "<RibbonPanelBreak UID=\"BRK\"/>";

        internal static string Launcher(string macro) =>
            "<DialogBoxLauncher UID=\"L\" CommandID=\"" + macro + "\" CommandType=\"Macro\"/>";

        internal CuixFiles Panel(string uid, string title, params string[] content)
        {
            _panels
                .Append("<RibbonPanelSource UID=\"" + uid + "\" Text=\"" + X(title) + "\">")
                .Append(string.Concat(content))
                .Append("</RibbonPanelSource>");
            return this;
        }

        internal CuixFiles Tab(string uid, string title, params string[] panels)
        {
            _tabs.Append("<RibbonTabSource Text=\"" + X(title) + "\" UID=\"" + uid + "\">");

            foreach (string panel in panels)
            {
                _tabs.Append("<RibbonPanelSourceReference UID=\"R" + _uid++ + "\" PanelId=\"" + panel + "\"/>");
            }

            _tabs.Append("</RibbonTabSource>");
            return this;
        }

        internal CuixFiles Contextual(string tab)
        {
            _selectors.Append("<RibbonTabSelector Rule=\"AcTableCellSelected\" Tabs=\"" + tab + "\"/>");
            return this;
        }

        internal static string Item(string label, string macro) =>
            "<PopMenuItem IsSeparator=\"false\" UID=\"I"
            + macro
            + "\"><NameRef xlate=\"true\" UID=\"X\">"
            + X(label)
            + "</NameRef><MenuItem><MacroRef MenuMacroID=\""
            + macro
            + "\"/></MenuItem></PopMenuItem>";

        internal static string MenuSeparator => "<PopMenuItem IsSeparator=\"true\" UID=\"IS\"/>";

        internal static string Submenu(string uid) => "<PopMenuRef pUID=\"" + uid + "\" UID=\"REF\"/>";

        internal CuixFiles Menu(string uid, string name, string alias, params string[] items)
        {
            _menus
                .Append("<PopMenu UID=\"" + uid + "\">")
                .Append(alias == null ? string.Empty : "<Alias>" + alias + "</Alias>")
                .Append("<Name xlate=\"true\" UID=\"X\">" + X(name) + "</Name>")
                .Append(string.Concat(items))
                .Append("</PopMenu>");
            return this;
        }

        internal CuixFiles Part(string name, string text) => Part(name, Encoding.UTF8.GetBytes(text));

        internal CuixFiles Part(string name, byte[] bytes)
        {
            _parts[name] = bytes;
            return this;
        }

        /// <summary>Writes the file and returns its path.</summary>
        internal string Write(string path)
        {
            var parts = new Dictionary<string, byte[]>
            {
                ["[Content_Types].xml"] = Encoding.UTF8.GetBytes("<Types/>"),
                ["MenuGroup.cui"] = Encoding.UTF8.GetBytes(
                    "<?xml version=\"1.0\"?><MenuGroup Name=\""
                        + X(_group)
                        + "\""
                        + (_display == null ? string.Empty : " DisplayName=\"" + X(_display) + "\"")
                        + "><MacroGroup Name=\"M\">"
                        + _macros
                        + "</MacroGroup></MenuGroup>"
                ),
                ["RibbonRoot.cui"] = Encoding.UTF8.GetBytes(
                    "<?xml version=\"1.0\"?><RibbonRoot><RibbonPanelSourceCollection>"
                        + _panels
                        + "</RibbonPanelSourceCollection><RibbonTabSourceCollection>"
                        + _tabs
                        + "</RibbonTabSourceCollection><RibbonTabSelectors>"
                        + _selectors
                        + "</RibbonTabSelectors></RibbonRoot>"
                ),
                ["PopMenuRoot.cui"] = Encoding.UTF8.GetBytes(
                    "<?xml version=\"1.0\"?><PopMenuRoot>" + _menus + "</PopMenuRoot>"
                ),
            };

            foreach (KeyValuePair<string, byte[]> part in _parts)
            {
                if (part.Value == null)
                {
                    parts.Remove(part.Key);
                }
                else
                {
                    parts[part.Key] = part.Value;
                }
            }

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            File.Delete(path);

            using (var stream = new FileStream(path, FileMode.CreateNew))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (KeyValuePair<string, byte[]> part in parts)
                {
                    using (Stream entry = zip.CreateEntry(part.Key).Open())
                    {
                        entry.Write(part.Value, 0, part.Value.Length);
                    }
                }
            }

            return path;
        }

        /// <summary>A small tool: two menus, a submenu and four commands, no ribbon.</summary>
        internal static CuixFiles Steelwork() =>
            new CuixFiles("STEELWORK")
                .Macro("ID_Column", "Column", "^C^C_CIRCLE;0,0;5;", help: "Draws a column")
                .Macro("ID_Beam", "Beam", "^C^C_LINE;0,0;100,0;;")
                .Macro("ID_Two", "Two bolts", "^C^C_CIRCLE;0,0;2;")
                .Macro("ID_Gone", "Not there", "^C^CNOSUCHCOMMAND")
                .Menu("PM_Bolts", "Bolt &groups", null, Item("Two bolts", "ID_Two"))
                .Menu(
                    "PM_Members",
                    "&Members",
                    "POP15",
                    Item("&Column", "ID_Column"),
                    Item("Beam", "ID_Beam"),
                    MenuSeparator,
                    Submenu("PM_Bolts")
                )
                .Menu("PM_Help", "Help", null, Item("Not there", "ID_Gone"));
    }
}
