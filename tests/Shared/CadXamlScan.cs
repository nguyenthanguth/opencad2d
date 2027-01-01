using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace OpenCAD2D.TextGuard
{
    /// <summary>A text written in a XAML file.</summary>
    public sealed class CadXamlText
    {
        /// <summary>The file, from the root of the repository, with forward slashes.</summary>
        public string Path;

        /// <summary>The line, from 1.</summary>
        public int Line;

        /// <summary>Where the attribute's name starts in its line, from 1; for an element's text, the element's name.</summary>
        public int Column;

        /// <summary>Whether it is for translating.</summary>
        public CadTextClass Class;

        /// <summary>What it is: a label, a tooltip, a title or a name for screen readers.</summary>
        public string Kind;

        /// <summary>The rule that says its class.</summary>
        public string Rule;

        /// <summary>The words.</summary>
        public string Text;

        /// <summary>The element, by its name without a prefix.</summary>
        public string Element;

        /// <summary>The attribute that holds the words; for an element's text, the one it can be written as.</summary>
        public string Attribute;

        /// <summary>Whether the words stand between the element's tags.</summary>
        public bool Content;

        /// <summary>The namespace of the element.</summary>
        public string Namespace;

        /// <summary>Whether the guard counts it.</summary>
        public bool Guarded =>
            Class == CadTextClass.Translate || (Class == CadTextClass.Unsure && CadTextRules.IsProse(Text));

        /// <inheritdoc />
        public override string ToString() => $"line {Line} [{Element}.{Attribute}] \"{Text.Replace("\n", "\\n")}\"";
    }

    /// <summary>Finds the texts written straight into XAML files and says of each whether a user reads it.</summary>
    public static class CadXamlScan
    {
        private static readonly string[] Shown =
        {
            "Text",
            "Content",
            "ToolTip",
            "Header",
            "Title",
            "AutomationProperties.Name",
            "CadSplitButtons.TopLabel",
            "LauncherToolTip",
            "OkText",
        };

        private static readonly string[] NotShown =
        {
            "Data",
            "Steps",
            "FontFamily",
            "Class",
            "Key",
            "Name",
            "Source",
            "TargetType",
            "TargetName",
            "Property",
            "Path",
            "Ignorable",
            "CommandParameter",
            "GroupName",
            "InputGestureText",
            "TableStyleFieldLinks.Key",
            "TableStyleFieldLinks.RowKeys",
            "Points",
            "Geometry",
            "Transform",
        };

        /// <summary>The texts of a file, in the order they stand.</summary>
        public static List<CadXamlText> Scan(string path, string content)
        {
            var found = new List<CadXamlText>();
            XDocument document = XDocument.Parse(content, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
            string[] lines = content.Split('\n');

            foreach (XElement element in document.Descendants())
            {
                foreach (XAttribute attribute in element.Attributes())
                {
                    string space = attribute.Name.NamespaceName;

                    // x:Key, x:Name and what only the designer reads.
                    if (
                        attribute.IsNamespaceDeclaration
                        || space.Contains("winfx/2006/xaml") && !space.Contains("presentation")
                        || space.Contains("expression/blend")
                    )
                    {
                        continue;
                    }

                    CadXamlText item = Attribute(element, attribute);

                    if (item != null)
                    {
                        Place(item, path, (IXmlLineInfo)attribute, lines, found);
                    }
                }

                foreach (XText node in element.Nodes().OfType<XText>())
                {
                    string value = Regex.Replace(node.Value, @"\s+", " ").Trim();

                    if (value.Length > 0)
                    {
                        Place(ElementText(element, value), path, (IXmlLineInfo)element, lines, found);
                    }
                }
            }

            return found
                .OrderBy(t => t.Line)
                .ThenBy(t => t.Column)
                .ThenBy(t => t.Attribute, StringComparer.Ordinal)
                .ToList();
        }

        private static void Place(
            CadXamlText item,
            string path,
            IXmlLineInfo where,
            string[] lines,
            List<CadXamlText> found
        )
        {
            item.Path = path;
            item.Line = where.LineNumber;
            item.Column = where.LinePosition;
            item.Namespace = item.Namespace ?? string.Empty;

            string marker = "<!-- " + CadTextRules.Marker;

            // On its own line, or alone on the line above.
            if (
                item.Class != CadTextClass.Keep
                && (
                    lines[item.Line - 1].Contains(marker)
                    || item.Line > 1 && lines[item.Line - 2].TrimStart().StartsWith(marker, StringComparison.Ordinal)
                )
            )
            {
                item.Class = CadTextClass.Keep;
                item.Rule = "said so beside it";
            }

            found.Add(item);
        }

        private static CadXamlText Attribute(XElement element, XAttribute attribute)
        {
            string name = attribute.Name.LocalName;
            string value = attribute.Value;
            string owner = element.Name.LocalName;

            if (owner == "Setter" && name == "Value")
            {
                name = ((string)element.Attribute("Property") ?? string.Empty);
                name = name.Substring(name.IndexOf(':') + 1);
            }
            else if (owner.EndsWith("Trigger", StringComparison.Ordinal) || owner == "Condition")
            {
                return null;
            }

            var item = new CadXamlText
            {
                Element = owner,
                Namespace = element.Name.NamespaceName,
                Attribute = name,
                Kind = KindOf(name),
            };

            if (value.StartsWith("{}", StringComparison.Ordinal))
            {
                value = value.Substring(2);
            }
            else if (value.StartsWith("{", StringComparison.Ordinal))
            {
                Match words = Regex.Match(
                    value,
                    @"(StringFormat|FallbackValue|TargetNullValue)\s*=\s*('(?<v>[^']*)'|(?<v>(\{\}|\{\d[^{}]*\}|[^,{}])+))"
                );

                if (
                    !words.Success
                    || CadTextRules.NotWords(words.Groups["v"].Value.Replace("{}", string.Empty)) != null
                )
                {
                    return null;
                }

                item.Text = words.Groups["v"].Value;
                item.Class = CadTextClass.Unsure;
                item.Rule = "words inside a binding";
                return item;
            }

            item.Text = value;

            if (!CadTextRules.HasWords(value))
            {
                return null;
            }

            bool shown =
                Shown.Contains(name)
                || (name == "Tag" && (value.Contains(' ') || value.EndsWith("…", StringComparison.Ordinal)));
            string no = CadTextRules.NotWords(value);

            if (no != null)
            {
                item.Class = CadTextClass.Keep;
                item.Rule = no;
            }
            else if (!shown)
            {
                if (NotShown.Contains(name) || !CadTextRules.IsProse(value))
                {
                    return null;
                }

                item.Class = CadTextClass.Unsure;
                item.Rule = "an attribute not known";
            }
            else if (name == "Text" && (owner == "TextBox" || owner == "ComboBox"))
            {
                item.Class = CadTextClass.Unsure;
                item.Rule = "the starting text of a box, which the code may read";
            }
            else if (Regex.IsMatch(value, @"\{\d"))
            {
                item.Class = CadTextClass.Unsure;
                item.Rule = "words with a placeholder";
            }
            else
            {
                item.Class = CadTextClass.Translate;
                item.Rule = "a " + item.Kind;
            }

            return item;
        }

        private static CadXamlText ElementText(XElement element, string value)
        {
            string owner = element.Name.LocalName;
            string attribute =
                owner == "TextBlock" || owner == "Run" ? "Text"
                : owner == "Button"
                || owner == "CheckBox"
                || owner == "RadioButton"
                || owner == "Label"
                || owner == "ToggleButton"
                || owner == "ComboBoxItem"
                || owner == "ListBoxItem"
                    ? "Content"
                : null;
            var item = new CadXamlText
            {
                Element = owner,
                Namespace = element.Name.NamespaceName,
                Attribute = attribute ?? "content",
                Content = true,
                Kind = "label",
                Text = value,
            };
            string no = CadTextRules.NotWords(value);

            if (
                owner == "Geometry"
                || owner == "Color"
                || owner == "FontFamily"
                || owner == "Double"
                || owner == "GridLength"
            )
            {
                item.Class = CadTextClass.Keep;
                item.Rule = "a resource";
            }
            else if (no != null)
            {
                item.Class = CadTextClass.Keep;
                item.Rule = no;
            }
            else if (
                attribute == null
                || element.Nodes().Any(n => !(n is XText))
                || element.Attribute(attribute) != null
            )
            {
                item.Class = CadTextClass.Unsure;
                item.Rule = "words among other elements, or of an element not known";
            }
            else
            {
                item.Class = CadTextClass.Translate;
                item.Rule = "the text of an element";
            }

            return item;
        }

        private static string KindOf(string attribute) =>
            attribute.EndsWith("ToolTip", StringComparison.Ordinal) ? "tooltip"
            : attribute == "Title" ? "title"
            : attribute == "AutomationProperties.Name" ? "screen reader name"
            : "label";
    }
}
