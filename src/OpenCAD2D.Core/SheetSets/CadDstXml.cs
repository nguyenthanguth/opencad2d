using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace OpenCAD2D.SheetSets
{
    /// <summary>
    /// Reads and writes the XML of a sheet set data file as AutoCAD writes it: one line with no indentation, an element with
    /// nothing in it as <c>&lt;a/&gt;</c>, the text of a value escaped for <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> alone, a
    /// line end inside a value as CR LF and a tab as it is, and the XML declaration and the closing tag each followed by CR
    /// LF. Written by hand rather than by <see cref="XmlWriter"/>, which writes <c>&lt;a /&gt;</c> and would not give the
    /// bytes of the file back.
    /// </summary>
    internal static class CadDstXml
    {
        private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>";

        /// <summary>Maximum XML element nesting depth accepted in a sheet set data file.</summary>
        private const int MaxDepth = 256;

        /// <summary>Reads the XML text of a sheet set data file, every character of every value kept.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The document.</returns>
        /// <exception cref="FormatException">Thrown when the text is no XML: the file is not a sheet set data file.</exception>
        internal static XDocument Parse(string text)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreWhitespace = false,
            };
            try
            {
                using (XmlReader inner = XmlReader.Create(new StringReader(text), settings))
                using (var reader = new DepthLimitedReader(inner, MaxDepth))
                {
                    XDocument document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
                    document.Nodes().OfType<XText>().ToList().ForEach(t => t.Remove());
                    return document;
                }
            }
            catch (XmlException e)
            {
                throw new FormatException("the file is not a sheet set data file (" + e.Message + ")", e);
            }
        }

        private sealed class DepthLimitedReader : XmlReader
        {
            private readonly XmlReader _inner;
            private readonly int _maxDepth;

            internal DepthLimitedReader(XmlReader inner, int maxDepth)
            {
                _inner = inner;
                _maxDepth = maxDepth;
            }

            public override XmlNodeType NodeType => _inner.NodeType;
            public override string LocalName => _inner.LocalName;
            public override string NamespaceURI => _inner.NamespaceURI;
            public override string Prefix => _inner.Prefix;
            public override string Value => _inner.Value;
            public override int Depth => _inner.Depth;
            public override string BaseURI => _inner.BaseURI;
            public override bool IsEmptyElement => _inner.IsEmptyElement;
            public override int AttributeCount => _inner.AttributeCount;
            public override bool EOF => _inner.EOF;
            public override ReadState ReadState => _inner.ReadState;
            public override XmlNameTable NameTable => _inner.NameTable;

            public override string GetAttribute(string name) => _inner.GetAttribute(name);

            public override string GetAttribute(string name, string namespaceURI) =>
                _inner.GetAttribute(name, namespaceURI);

            public override string GetAttribute(int i) => _inner.GetAttribute(i);

            public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);

            public override bool MoveToAttribute(string name, string ns) => _inner.MoveToAttribute(name, ns);

            public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();

            public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();

            public override bool MoveToElement() => _inner.MoveToElement();

            public override bool ReadAttributeValue() => _inner.ReadAttributeValue();

            public override void ResolveEntity() => _inner.ResolveEntity();

            public override string LookupNamespace(string prefix) => _inner.LookupNamespace(prefix);

            public override bool Read()
            {
                if (!_inner.Read())
                {
                    return false;
                }

                if (_inner.Depth > _maxDepth)
                {
                    throw new FormatException("the file is not a sheet set data file (the XML is nested too deeply)");
                }

                return true;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _inner.Dispose();
                }

                base.Dispose(disposing);
            }
        }

        /// <summary>Writes a document as AutoCAD writes a sheet set data file.</summary>
        /// <param name="document">The document, with its root element.</param>
        /// <returns>The text.</returns>
        /// <exception cref="ArgumentException">Thrown when a value holds a character XML cannot hold (a control character other than tab, line feed and carriage return, or a lone surrogate).</exception>
        internal static string Write(XDocument document)
        {
            var text = new StringBuilder(Declaration).Append("\r\n");
            WriteElement(text, document.Root);
            return text.Append("\r\n").ToString();
        }

        private static void WriteElement(StringBuilder text, XElement root)
        {
            var stack = new Stack<KeyValuePair<XElement, XNode>>();
            XElement current = root;

            while (true)
            {
                text.Append('<').Append(current.Name.LocalName);
                foreach (XAttribute attribute in current.Attributes())
                {
                    text.Append(' ').Append(attribute.Name.LocalName).Append("=\"");
                    Escape(text, attribute.Value, true);
                    text.Append('"');
                }

                if (current.IsEmpty)
                {
                    text.Append("/>");
                }
                else
                {
                    text.Append('>');
                    stack.Push(new KeyValuePair<XElement, XNode>(current, current.FirstNode));
                }

                bool descended = false;
                while (stack.Count > 0)
                {
                    KeyValuePair<XElement, XNode> frame = stack.Pop();
                    XNode node = frame.Value;

                    while (node != null)
                    {
                        XNode next = node.NextNode;
                        if (node is XElement child)
                        {
                            stack.Push(new KeyValuePair<XElement, XNode>(frame.Key, next));
                            current = child;
                            descended = true;
                            break;
                        }

                        switch (node)
                        {
                            case XText content:
                                Escape(text, content.Value, false);
                                break;
                            case XComment comment:
                                text.Append("<!--").Append(comment.Value).Append("-->");
                                break;
                            case XProcessingInstruction instruction:
                                text.Append("<?")
                                    .Append(instruction.Target)
                                    .Append(' ')
                                    .Append(instruction.Data)
                                    .Append("?>");
                                break;
                        }

                        node = next;
                    }

                    if (descended)
                    {
                        break;
                    }

                    text.Append("</").Append(frame.Key.Name.LocalName).Append('>');
                }

                if (!descended)
                {
                    return;
                }
            }
        }

        private static void Escape(StringBuilder text, string value, bool attribute)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '&':
                        text.Append("&amp;");
                        break;
                    case '<':
                        text.Append("&lt;");
                        break;
                    case '>':
                        text.Append("&gt;");
                        break;
                    case '"' when attribute:
                        text.Append("&quot;");
                        break;
                    case '\t' when attribute:
                        text.Append("&#x9;");
                        break;
                    case '\t':
                        text.Append('\t');
                        break;
                    case '\r':
                    case '\n':
                        // Any line end, a CR LF pair, a CR or an LF, is written as the pair AutoCAD writes.
                        if (c == '\r' && i + 1 < value.Length && value[i + 1] == '\n')
                        {
                            i++;
                        }

                        text.Append(attribute ? "&#xA;" : "\r\n");
                        break;
                    default:
                        if (XmlConvert.IsXmlChar(c))
                        {
                            text.Append(c);
                        }
                        else if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], c))
                        {
                            text.Append(c).Append(value[++i]);
                        }
                        else
                        {
                            throw new ArgumentException(
                                "A value holds a control character (U+"
                                    + ((int)c).ToString("X4")
                                    + ") that a sheet set data file cannot hold.",
                                nameof(value)
                            );
                        }

                        break;
                }
            }
        }
    }
}
