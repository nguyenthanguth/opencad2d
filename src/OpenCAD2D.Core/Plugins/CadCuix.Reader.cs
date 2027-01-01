using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace OpenCAD2D.Plugins
{
    // The reading of a CUIX: a zip of XML parts, MenuGroup.cui with the macros, RibbonRoot.cui, PopMenuRoot.cui and the
    // rest, and the pictures. The names of the elements are those AutoCAD 2021 writes in its own support files. A file is a
    // stranger's: its sizes are bounded, a DTD is refused (its entities grow without end), nothing is written to disk, and
    // what cannot be followed is left out and named.
    internal sealed partial class CadCuix
    {
        // acad.CUIX, the largest there is at hand, is 272 KB with a part of 1.2 MB.
        private const long MostFileBytes = 64L * 1024 * 1024;
        private const int MostPartBytes = 16 * 1024 * 1024;
        private const int MostImageBytes = 1024 * 1024;
        private const long MostImageBytesInAll = 32L * 1024 * 1024;

        // A macro of this many characters is left out; the longest of acad.CUIX is under 1,000.
        private const int MostMacroChars = 64 * 1024;
        private const int MostWords = 512;

        // Buttons, menu items and rows made in all, so that a list that names itself ends.
        private const int MostItems = 20000;
        private const int MostDepth = 16;
        private const int MostFaults = 200;

        // acad.CUIX nests its elements under 30 deep and has well under 100,000 of them in a part. .NET takes a time that
        // grows with the square of the depth to load a part and runs out of stack to read the words of one 20,000 deep,
        // which ends the program; a million elements are some 60 MB.
        private const int MostNesting = 128;
        private const int MostElements = 1000000;

        private static readonly string Main = CadTexts.Get("cmd.cuix.it-is-autocads-own-customization-opencad2d");

        private int _items;
        private long _imageBytes;
        private ZipArchive _zip;

        // The entries by their names, the first of a name, made at the first look.
        private Dictionary<string, ZipArchiveEntry> _entries;

        private CadCuix() { }

        /// <summary>Reads a file; a file that cannot be read is refused in words, nothing is thrown.</summary>
        /// <param name="path">The full path.</param>
        /// <param name="cuix">The reading; null where refused.</param>
        /// <param name="refused">Why, in a sentence; null where read.</param>
        internal static bool TryRead(string path, out CadCuix cuix, out string refused)
        {
            cuix = null;
            string name = System.IO.Path.GetFileName(path);

            try
            {
                string extension = System.IO.Path.GetExtension(path).ToLowerInvariant();

                if (extension == ".cui" || extension == ".mnu" || extension == ".mns" || extension == ".mnc")
                {
                    refused = CadTexts.Format("error.cuix.is-an-old-menu-file-which", name);
                    return false;
                }

                if (!File.Exists(path))
                {
                    refused = CadTexts.Format("error.cuix.customization-file-was-not-found", path);
                    return false;
                }

                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (stream.Length > MostFileBytes)
                    {
                        refused = CadTexts.Format("error.cuix.is-larger-than-64-mb", name);
                        return false;
                    }

                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        var made = new CadCuix { Path = path, _zip = zip };
                        refused = made.Read(name);
                        made._zip = null;
                        cuix = refused == null ? made : null;
                        return cuix != null;
                    }
                }
            }
            catch (InvalidDataException)
            {
                refused = CadTexts.Format("error.cuix.is-not-a-cuix-file-or", name);
                return false;
            }
            catch (XmlException exception)
            {
                refused = CadTexts.Format("error.cuix.cannot-be-read", name, exception.Message);
                return false;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                refused = CadTexts.Format("error.cuix.cannot-be-read", name, exception.Message);
                return false;
            }
        }

        private string Read(string file)
        {
            XElement group = Part("MenuGroup.cui");

            if (group == null || group.Name.LocalName != "MenuGroup")
            {
                return CadTexts.Format("cmd.cuix.holds-no-menugroup-cui-it-is", file);
            }

            Name = Line(Of(group, "Name")) ?? System.IO.Path.GetFileNameWithoutExtension(file);
            DisplayName = Line(Of(group, "DisplayName")) ?? Name;

            if (string.Equals(Name, "ACAD", StringComparison.OrdinalIgnoreCase))
            {
                return Main;
            }

            ReadMacros(group);
            ReadRibbon(Part("RibbonRoot.cui"));
            ReadMenus(Part("PopMenuRoot.cui"));
            CountIgnored();
            ReadImages();
            return null;
        }

        private ZipArchiveEntry Entry(string name)
        {
            if (_entries == null)
            {
                _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);

                foreach (ZipArchiveEntry entry in _zip.Entries)
                {
                    string at = entry.FullName.TrimStart('/');

                    if (!_entries.ContainsKey(at))
                    {
                        _entries.Add(at, entry);
                    }
                }
            }

            return _entries.TryGetValue(name, out ZipArchiveEntry found) ? found : null;
        }

        // The bytes of a part, read no further than the bound whatever the zip says its size is; null where it is larger.
        private static byte[] Bytes(ZipArchiveEntry entry, int most)
        {
            using (Stream stream = entry.Open())
            using (var held = new MemoryStream())
            {
                var buffer = new byte[65536];
                int read;

                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (held.Length + read > most)
                    {
                        return null;
                    }

                    held.Write(buffer, 0, read);
                }

                return held.ToArray();
            }
        }

        // The root of a part; null where the file has none. MenuGroup.cui that cannot be read refuses the file, another is
        // named and left out.
        private XElement Part(string name)
        {
            ZipArchiveEntry entry = Entry(name);

            if (entry == null)
            {
                return null;
            }

            try
            {
                byte[] bytes = Bytes(entry, MostPartBytes);

                if (bytes == null)
                {
                    throw new XmlException(CadTexts.Format("cmd.cuix.is-larger-than-16-mb", name));
                }

                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

                // Looked through first: the bounds hold before anything is built of it.
                using (var stream = new MemoryStream(bytes))
                using (XmlReader reader = XmlReader.Create(stream, settings))
                {
                    for (int elements = 0; reader.Read(); )
                    {
                        if (reader.Depth > MostNesting)
                        {
                            throw new XmlException(CadTexts.Format("cmd.cuix.is-nested-too-deep", name));
                        }

                        if (reader.NodeType == XmlNodeType.Element && ++elements > MostElements)
                        {
                            throw new XmlException(
                                CadTexts.Format("cmd.cuix.holds-more-than-a-million-elements", name)
                            );
                        }
                    }
                }

                using (var stream = new MemoryStream(bytes))
                using (XmlReader reader = XmlReader.Create(stream, settings))
                {
                    return XDocument.Load(reader).Root;
                }
            }
            catch (Exception exception)
                when ((exception is XmlException || exception is InvalidDataException) && name != "MenuGroup.cui")
            {
                Fault(CadTexts.Format("cmd.cuix.cannot-be-read", name, exception.Message));
                return null;
            }
        }

        private static string Of(XElement element, string attribute)
        {
            string value = element?.Attribute(attribute)?.Value;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static string Child(XElement element, string name)
        {
            string value = element.Element(name)?.Value;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        // Words shown on a button or a menu: a line break as "\n", and no more than a sentence or two of them.
        private static string Words(string text)
        {
            if (text == null)
            {
                return null;
            }

            text = text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            return text.Length > MostWords ? text.Substring(0, MostWords) : text;
        }

        // Words that stand on one line, as the group's name does.
        private static string Line(string text)
        {
            string words = Words(text)?.Replace('\n', ' ');
            return string.IsNullOrEmpty(words) ? null : words;
        }

        private static string Short(string text) =>
            text == null ? "?"
            : text.Length > 60 ? text.Substring(0, 60) + "..."
            : text;

        private void Fault(string fault)
        {
            if (Faults.Count < MostFaults)
            {
                Faults.Add(fault);
            }
        }

        private void Ignore(string kind, int count = 1)
        {
            if (count <= 0)
            {
                return;
            }

            int at = Ignored.FindIndex(k => k.Key == kind);

            if (at < 0)
            {
                Ignored.Add(new KeyValuePair<string, int>(kind, count));
            }
            else
            {
                Ignored[at] = new KeyValuePair<string, int>(kind, Ignored[at].Value + count);
            }
        }

        private bool Room()
        {
            if (_items < MostItems)
            {
                _items++;
                return true;
            }

            if (_items == MostItems)
            {
                _items++;
                Fault(CadTexts.Plural("cmd.cuix.the-file-holds-more-than-items", MostItems));
            }

            return false;
        }

        private void ReadMacros(XElement group)
        {
            foreach (XElement menuMacro in group.Elements("MacroGroup").Elements("MenuMacro"))
            {
                string uid = Of(menuMacro, "UID");
                XElement macro = menuMacro.Element("Macro");

                if (uid == null || macro == null || Macros.ContainsKey(uid))
                {
                    continue;
                }

                string name = Words(Child(macro, "Name")) ?? uid;
                string command = macro.Element("Command")?.Value ?? string.Empty;

                if (command.Length > MostMacroChars)
                {
                    Fault(
                        CadTexts.Plural(
                            "cmd.cuix.the-macro-of-is-characters-long",
                            command.Length,
                            Short(name),
                            command.Length.ToString("N0", CultureInfo.InvariantCulture)
                        )
                    );
                    continue;
                }

                Macros.Add(
                    uid,
                    new CadCuixMacro
                    {
                        Uid = uid,
                        Name = name,
                        Command = command,
                        Help = Words(Child(macro, "HelpString")),
                        SmallImage = Of(macro.Element("SmallImage"), "Name") ?? string.Empty,
                        LargeImage = Of(macro.Element("LargeImage"), "Name") ?? string.Empty,
                    }
                );
            }
        }

        private CadCuixMacro Macro(string uid, string of)
        {
            if (uid != null && Macros.TryGetValue(uid, out CadCuixMacro macro))
            {
                return macro;
            }

            Fault(CadTexts.Format("cmd.cuix.has-no-macro", Short(of), Short(uid)));
            return null;
        }

        private void ReadRibbon(XElement root)
        {
            if (root == null)
            {
                return;
            }

            // The panels by their UID and by their other names, the first of a name kept.
            var panels = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);

            foreach (XElement panel in root.Elements("RibbonPanelSourceCollection").Elements("RibbonPanelSource"))
            {
                foreach (string name in new[] { Of(panel, "UID") }.Concat(panel.Elements("Alias").Select(a => a.Value)))
                {
                    if (!string.IsNullOrEmpty(name) && !panels.ContainsKey(name))
                    {
                        panels.Add(name, panel);
                    }
                }
            }

            // Each panel is read once however often it is named; a further tab gets a copy.
            var read = new Dictionary<XElement, CadCuixPanel>();

            // The tabs a selector shows with a selection of objects are contextual.
            var contextual = new HashSet<string>(
                root.Elements("RibbonTabSelectors")
                    .Elements("RibbonTabSelector")
                    .SelectMany(s => (Of(s, "Tabs") ?? string.Empty).Split(',', ';', '|', ' '))
                    .Where(t => t.Length > 0),
                StringComparer.OrdinalIgnoreCase
            );

            foreach (XElement source in root.Elements("RibbonTabSourceCollection").Elements("RibbonTabSource"))
            {
                string id = Of(source, "UID") ?? string.Empty;
                string title = Words(Of(source, "Text") ?? Child(source, "Name") ?? id);

                if (contextual.Contains(id) || source.Elements("Alias").Any(a => contextual.Contains(a.Value)))
                {
                    Ignore("contextual tab"); // not translated: a name, compared with or stored
                    continue;
                }

                var tab = new CadCuixTab { Id = id, Title = title };

                foreach (XElement reference in source.Elements("RibbonPanelSourceReference"))
                {
                    string panelId = Of(reference, "PanelId");

                    if (panelId == null || !panels.TryGetValue(panelId, out XElement panel))
                    {
                        Fault(CadTexts.Format("cmd.cuix.the-tab-has-no-panel", Short(title), Short(panelId)));
                        continue;
                    }

                    if (!Room())
                    {
                        continue;
                    }

                    if (read.TryGetValue(panel, out CadCuixPanel first))
                    {
                        tab.Panels.Add(Copy(first));
                    }
                    else
                    {
                        CadCuixPanel made = Panel(panel);
                        read.Add(panel, made);
                        tab.Panels.Add(made);
                    }
                }

                if (tab.Panels.Count > 0)
                {
                    Tabs.Add(tab);
                }
            }
        }

        private CadCuixPanel Panel(XElement source)
        {
            var panel = new CadCuixPanel { Title = Words(Of(source, "Text") ?? Child(source, "Name") ?? string.Empty) };
            List<List<CadCuixItem>> rows = panel.Rows;

            foreach (XElement element in source.Elements())
            {
                switch (element.Name.LocalName)
                {
                    case "RibbonRow":
                        List<CadCuixItem> row = Row(element, 0);

                        if (row.Count > 0)
                        {
                            rows.Add(row);
                        }

                        break;
                    case "RibbonPanelBreak":
                        rows = panel.SlideOutRows;
                        break;
                    case "DialogBoxLauncher":
                        panel.Launcher = Macro(
                            Of(element, "CommandID"),
                            CadTexts.Format("cmd.cuix.the-launcher-of", panel.Title)
                        );
                        break;
                }
            }

            return panel;
        }

        // A panel for one more tab: its buttons are objects of their own, and count as the first ones did.
        private CadCuixPanel Copy(CadCuixPanel panel)
        {
            var made = new CadCuixPanel { Title = panel.Title, Launcher = panel.Launcher };
            made.Rows.AddRange(Copy(panel.Rows));
            made.SlideOutRows.AddRange(Copy(panel.SlideOutRows));
            return made;
        }

        private List<List<CadCuixItem>> Copy(List<List<CadCuixItem>> rows) =>
            rows.Select(Copy).Where(r => r.Count > 0).ToList();

        private List<CadCuixItem> Copy(List<CadCuixItem> items)
        {
            var made = new List<CadCuixItem>();

            foreach (CadCuixItem item in items)
            {
                if (!Room())
                {
                    break;
                }

                CadCuixItem copy = item.Copy();
                copy.Rows = item.Rows == null ? null : Copy(item.Rows);
                copy.Items = item.Items == null ? null : Copy(item.Items);

                // What was cut short at the most items is left out whole.
                if (
                    (copy.Rows == null || copy.Rows.Count > 0)
                    && (copy.Items == null || copy.Items.Any(i => i.Kind != CadCuixItemKind.Separator))
                )
                {
                    made.Add(copy);
                }
            }

            return made;
        }

        private List<CadCuixItem> Row(XElement row, int depth)
        {
            var items = new List<CadCuixItem>();

            foreach (XElement element in row.Elements())
            {
                string kind = element.Name.LocalName;

                if (kind == "ModifiedRev" || kind == "Alias")
                {
                    continue;
                }

                CadCuixItem item = Item(element, depth);

                if (item != null)
                {
                    items.Add(item);
                }
            }

            return items;
        }

        private CadCuixItem Item(XElement element, int depth)
        {
            if (!Room())
            {
                return null;
            }

            string kind = element.Name.LocalName;

            switch (kind)
            {
                case "RibbonCommandButton":
                case "RibbonToggleButton":
                case "RibbonButton":
                    return Button(element, kind == "RibbonToggleButton");
                case "RibbonSeparator":
                    return new CadCuixItem { Kind = CadCuixItemKind.Separator };
                case "RibbonSplitButton":
                    return depth < MostDepth ? List(element, depth + 1) : null;
                case "RibbonRowPanel":
                case "RibbonFoldPanel":
                    if (depth >= MostDepth)
                    {
                        Fault(
                            CadTexts.Format(
                                "cmd.cuix.sub-panels-more-than-deep",
                                MostDepth.ToString(CultureInfo.InvariantCulture)
                            )
                        );
                        return null;
                    }

                    // A fold panel holds row panels, a row panel holds rows.
                    var rows = new List<List<CadCuixItem>>();

                    foreach (XElement inner in element.Elements("RibbonRow"))
                    {
                        List<CadCuixItem> made = Row(inner, depth + 1);

                        if (made.Count > 0)
                        {
                            rows.Add(made);
                        }
                    }

                    foreach (XElement inner in element.Elements("RibbonRowPanel"))
                    {
                        CadCuixItem made = Item(inner, depth + 1);

                        if (made != null)
                        {
                            rows.AddRange(made.Rows);
                        }
                    }

                    return rows.Count == 0 ? null : new CadCuixItem { Kind = CadCuixItemKind.SubPanel, Rows = rows };
                default:
                    // The combo boxes, galleries and drop-downs AutoCAD fills itself.
                    Ignore("system control"); // not translated: the kind counted, put into words by the report
                    return null;
            }
        }

        private CadCuixItem Button(XElement element, bool toggle)
        {
            string text = Words(Of(element, "Text"));
            string id = Of(element, "MenuMacroID");

            // A button with no macro is one AutoCAD works itself, as the visibility states of a block.
            if (id == null)
            {
                Ignore("system control"); // not translated: as above
                return null;
            }

            CadCuixMacro macro = Macro(id, CadTexts.Format("cmd.cuix.the-button", (text ?? Of(element, "UID"))));

            if (macro == null)
            {
                return null;
            }

            string style = Of(element, "ButtonStyle") ?? "SmallWithText";

            return new CadCuixItem
            {
                Kind = toggle ? CadCuixItemKind.Toggle : CadCuixItemKind.Button,
                Text = text ?? macro.Name,
                IsLarge = style.StartsWith("Large", StringComparison.OrdinalIgnoreCase),
                ShowText = !style.EndsWith("WithoutText", StringComparison.OrdinalIgnoreCase),
                Macro = macro,
                TooltipTitle = Words(Child(element, "TooltipTitle")),
                SmallImage = Of(element, "SmallImage"),
                LargeImage = Of(element, "LargeImage"),
            };
        }

        private CadCuixItem List(XElement element, int depth)
        {
            var items = new List<CadCuixItem>();

            foreach (XElement child in element.Elements())
            {
                string kind = child.Name.LocalName;

                if (
                    kind == "RibbonCommandButton"
                    || kind == "RibbonToggleButton"
                    || kind == "RibbonButton"
                    || kind == "RibbonSeparator"
                    || kind == "RibbonSplitButton"
                )
                {
                    CadCuixItem item = Item(child, depth);

                    if (item != null)
                    {
                        items.Add(item);
                    }
                }
            }

            if (!items.Any(i => i.Kind != CadCuixItemKind.Separator))
            {
                Fault(CadTexts.Format("cmd.cuix.the-list-is-empty", Short(Of(element, "Text"))));
                return null;
            }

            string style = Of(element, "ButtonStyle") ?? "SmallWithText";
            string behavior = Of(element, "Behavior") ?? "SplitFollow";

            return new CadCuixItem
            {
                Kind = CadCuixItemKind.List,
                Text = Words(Of(element, "Text")) ?? string.Empty,
                IsLarge = style.StartsWith("Large", StringComparison.OrdinalIgnoreCase),
                ShowText = !style.EndsWith("WithoutText", StringComparison.OrdinalIgnoreCase),
                IsSplit = behavior.StartsWith("Split", StringComparison.OrdinalIgnoreCase),
                FollowsPick =
                    behavior.EndsWith("Follow", StringComparison.OrdinalIgnoreCase)
                        && !behavior.EndsWith("NoFollow", StringComparison.OrdinalIgnoreCase)
                    || behavior.EndsWith("FollowStaticText", StringComparison.OrdinalIgnoreCase),
                KeepsText = behavior.EndsWith("StaticText", StringComparison.OrdinalIgnoreCase),
                TooltipTitle = Words(Child(element, "TooltipTitle")),
                SmallImage = Of(element, "SmallImage"),
                LargeImage = Of(element, "LargeImage"),
                Items = items,
            };
        }

        private void ReadMenus(XElement root)
        {
            if (root == null)
            {
                return;
            }

            List<XElement> menus = root.Elements("PopMenu").ToList();
            var byId = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);

            foreach (XElement menu in menus)
            {
                string uid = Of(menu, "UID");

                if (uid != null && !byId.ContainsKey(uid))
                {
                    byId.Add(uid, menu);
                }
            }

            var submenus = new HashSet<string>(
                menus.Elements("PopMenuRef").Select(r => Of(r, "pUID")).Where(u => u != null),
                StringComparer.OrdinalIgnoreCase
            );
            var open = new HashSet<XElement>();
            var read = new Dictionary<XElement, MenuSource>();

            foreach (XElement menu in menus)
            {
                if (submenus.Contains(Of(menu, "UID") ?? string.Empty))
                {
                    continue;
                }

                if (menu.Elements("Alias").Any(a => IsShortcutMenu(a.Value)))
                {
                    Ignore("shortcut menu"); // not translated: as above
                    continue;
                }

                CadCuixMenu made = Menu(menu, byId, read, open, 0);

                if (made.Items.Count > 0)
                {
                    Menus.Add(made);
                }
            }
        }

        // POP0 is the cursor menu and POP500 to POP999 the right-click menus of the objects.
        private static bool IsShortcutMenu(string alias) =>
            alias != null
            && alias.StartsWith("POP", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(alias.Substring(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && (number == 0 || number >= 500);

        // A PopMenu as it is read, once however often it is named: an item of the menu, or the submenu to put there.
        private sealed class MenuSource
        {
            internal string Title;
            internal readonly List<KeyValuePair<CadCuixMenuItem, XElement>> Items =
                new List<KeyValuePair<CadCuixMenuItem, XElement>>();
        }

        private MenuSource Source(XElement menu, Dictionary<string, XElement> byId)
        {
            var made = new MenuSource { Title = Words(Child(menu, "Name")) ?? Of(menu, "UID") ?? string.Empty };

            void Add(CadCuixMenuItem item, XElement submenu) =>
                made.Items.Add(new KeyValuePair<CadCuixMenuItem, XElement>(item, submenu));

            foreach (XElement element in menu.Elements())
            {
                // No more than the most items can ever be shown.
                if (made.Items.Count > MostItems)
                {
                    break;
                }

                string kind = element.Name.LocalName;

                if (kind == "PopMenuItem")
                {
                    if (string.Equals(Of(element, "IsSeparator"), "true", StringComparison.OrdinalIgnoreCase))
                    {
                        Add(new CadCuixMenuItem { IsSeparator = true }, null);
                        continue;
                    }

                    string label = Words(Child(element, "NameRef") ?? Child(element, "Name"));
                    string id = Of(element.Element("MenuItem")?.Element("MacroRef"), "MenuMacroID");
                    CadCuixMacro macro = Macro(
                        id,
                        CadTexts.Format("cmd.cuix.the-menu-item", (label ?? Of(element, "UID")))
                    );

                    if (macro != null)
                    {
                        Add(new CadCuixMenuItem { Text = label ?? macro.Name, Macro = macro }, null);
                    }
                }
                else if (kind == "PopMenuRef")
                {
                    string id = Of(element, "pUID");

                    if (id == null || !byId.TryGetValue(id, out XElement inner))
                    {
                        Fault(CadTexts.Format("cmd.cuix.the-menu-has-no-submenu", Short(made.Title), Short(id)));
                    }
                    else
                    {
                        Add(null, inner);
                    }
                }
            }

            return made;
        }

        private CadCuixMenu Menu(
            XElement menu,
            Dictionary<string, XElement> byId,
            Dictionary<XElement, MenuSource> read,
            HashSet<XElement> open,
            int depth
        )
        {
            if (!read.TryGetValue(menu, out MenuSource source))
            {
                source = Source(menu, byId);
                read.Add(menu, source);
            }

            var made = new CadCuixMenu { Title = source.Title };
            open.Add(menu);

            foreach (KeyValuePair<CadCuixMenuItem, XElement> entry in source.Items)
            {
                if (!Room())
                {
                    break;
                }

                CadCuixMenuItem item = entry.Key;

                if (entry.Value == null)
                {
                    // An object of its own at each place it stands.
                    made.Items.Add(
                        new CadCuixMenuItem
                        {
                            IsSeparator = item.IsSeparator,
                            Text = item.Text,
                            Macro = item.Macro,
                        }
                    );
                }
                else if (open.Contains(entry.Value) || depth >= MostDepth)
                {
                    Fault(CadTexts.Format("cmd.cuix.the-menu-holds-itself", Short(made.Title)));
                }
                else
                {
                    CadCuixMenu submenu = Menu(entry.Value, byId, read, open, depth + 1);

                    if (submenu.Items.Count > 0)
                    {
                        made.Items.Add(new CadCuixMenuItem { Text = submenu.Title, Submenu = submenu });
                    }
                }
            }

            open.Remove(menu);
            return made;
        }

        // The parts of which the app shows nothing, counted.
        private void CountIgnored()
        {
            void Count(string part, string element, string kind) =>
                Ignore(kind, Part(part)?.Elements(element).Count() ?? 0);

            Count("ToolbarRoot.cui", "Toolbar", "toolbar");
            Count("QuickAccessToolbarRoot.cui", "QuickAccessToolbar", "quick access toolbar"); // not translated: a name, compared with or stored
            Count("DoubleClickRoot.cui", "DoubleClickAction", "double click action"); // not translated: a name, compared with or stored
            Count("AcceleratorRoot.cui", "MenuAccelerator", "shortcut key"); // not translated: a name, compared with or stored
            Count("ScreenMenuRoot.cui", "ScreenMenu", "screen menu"); // not translated: a name, compared with or stored
            Count("TabletMenuRoot.cui", "TabletMenu", "tablet menu"); // not translated: a name, compared with or stored
            Count("ImageMenuRoot.cui", "ImageMenu", "image menu"); // not translated: a name, compared with or stored
            Count("MouseButtonRoot.cui", "ButtonGroup", "mouse button menu"); // not translated: a name, compared with or stored
            Count("DigitizerButtonRoot.cui", "ButtonGroup", "digitizer menu"); // not translated: a name, compared with or stored
            Count("WorkspaceRoot.cui", "Workspace", "workspace");
            Ignore("AutoLISP file", Part("LSPFiles.cui")?.Descendants("LSPFile").Count() ?? 0); // not translated: a name, compared with or stored
        }

        // The pictures the buttons and the menu items name: from the zip, else a file of that name beside the CUIX. A name
        // that starts RCDATA is a picture of AutoCAD's own programs, which there is none of here: a letter stands for it.
        private void ReadImages()
        {
            var names = new List<string>();

            void Add(string name)
            {
                if (!string.IsNullOrEmpty(name))
                {
                    names.Add(name);
                }
            }

            foreach (CadCuixMacro macro in Macros.Values.OrderBy(m => m.Uid, StringComparer.OrdinalIgnoreCase))
            {
                Add(macro.SmallImage);
                Add(macro.LargeImage);
            }

            void Walk(IEnumerable<CadCuixItem> items)
            {
                foreach (CadCuixItem item in items)
                {
                    Add(item.SmallImage);
                    Add(item.LargeImage);
                    Walk(item.Items ?? Enumerable.Empty<CadCuixItem>());
                    Walk(item.Rows?.SelectMany(r => r) ?? Enumerable.Empty<CadCuixItem>());
                }
            }

            Walk(Tabs.SelectMany(t => t.Panels).SelectMany(p => p.Rows.Concat(p.SlideOutRows)).SelectMany(r => r));

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string folder = System.IO.Path.GetDirectoryName(Path);

            foreach (string name in names)
            {
                if (!seen.Add(name) || name.StartsWith("RCDATA", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains(".."))
                {
                    Fault("the picture " + Short(name) + " is a path outside the file"); // not translated: a name, compared with or stored
                    continue;
                }

                byte[] bytes = Image(name, folder);

                if (bytes == null || _imageBytes + bytes.Length > MostImageBytesInAll)
                {
                    Fault("the picture " + Short(name) + " cannot be read"); // not translated: a name, compared with or stored
                    continue;
                }

                _imageBytes += bytes.Length;
                Images.Add(name, bytes);
            }
        }

        private byte[] Image(string name, string folder)
        {
            try
            {
                ZipArchiveEntry entry = Entry(name);

                if (entry != null)
                {
                    return Bytes(entry, MostImageBytes);
                }

                if (folder == null || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
                {
                    return null;
                }

                var beside = new FileInfo(System.IO.Path.Combine(folder, name));
                return beside.Exists && beside.Length <= MostImageBytes ? File.ReadAllBytes(beside.FullName) : null;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is InvalidDataException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return null;
            }
        }
    }
}
