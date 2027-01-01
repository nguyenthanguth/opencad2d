using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Gives a PDF as SkiaSharp writes it an outline, the tree of bookmarks a reader shows beside the pages. It is done as a
    /// reader does it, by an incremental update appended to the file: the catalog gets a new object (a copy of the old with
    /// <c>/Outlines</c> and <c>/PageMode /UseOutlines</c> added), the outline's objects follow it, and a cross-reference
    /// section lists just these. The bytes SkiaSharp wrote are not touched, so every offset in its table stays true.
    /// </summary>
    internal static class CadPdfOutline
    {
        private static readonly Encoding Latin = Encoding.GetEncoding(28591);

        /// <summary>One entry of a classic PDF cross-reference table.</summary>
        internal sealed class XrefEntry
        {
            public int Number;
            public int Line;
            public int Offset;
            public bool InUse;
        }

        /// <summary>
        /// Locates the <c>stream</c> keyword that immediately follows the top-level dictionary of a PDF object body; returns
        /// <c>-1</c> when the object is not a stream (ignoring the word <c>stream</c> inside string literals, names or comments).
        /// </summary>
        internal static int FindStreamKeyword(string body)
        {
            if (string.IsNullOrEmpty(body))
            {
                return -1;
            }

            int i = body.IndexOf("<<", StringComparison.Ordinal);

            if (i < 0)
            {
                return -1;
            }

            int depth = 0;

            while (i < body.Length)
            {
                char ch = body[i];

                if (ch == '(')
                {
                    int parens = 1;
                    i++;

                    while (i < body.Length && parens > 0)
                    {
                        if (body[i] == '\\')
                        {
                            i += 2;
                            continue;
                        }

                        if (body[i] == '(')
                        {
                            parens++;
                        }
                        else if (body[i] == ')')
                        {
                            parens--;
                        }

                        i++;
                    }

                    continue;
                }

                if (ch == '%')
                {
                    while (i < body.Length && body[i] != '\n' && body[i] != '\r')
                    {
                        i++;
                    }

                    continue;
                }

                if (ch == '<' && i + 1 < body.Length && body[i + 1] == '<')
                {
                    depth++;
                    i += 2;
                    continue;
                }

                if (ch == '>' && i + 1 < body.Length && body[i + 1] == '>')
                {
                    depth--;
                    i += 2;

                    if (depth == 0)
                    {
                        break;
                    }

                    continue;
                }

                if (ch == '<')
                {
                    i++;

                    while (i < body.Length && body[i] != '>')
                    {
                        i++;
                    }

                    if (i < body.Length)
                    {
                        i++;
                    }

                    continue;
                }

                i++;
            }

            if (depth != 0)
            {
                return -1;
            }

            while (
                i < body.Length
                && (
                    body[i] == ' '
                    || body[i] == '\t'
                    || body[i] == '\r'
                    || body[i] == '\n'
                    || body[i] == '\f'
                    || body[i] == '\0'
                )
            )
            {
                i++;
            }

            if (i + 6 >= body.Length || string.CompareOrdinal(body, i, "stream", 0, 6) != 0)
            {
                return -1;
            }

            int after = i + 6;

            if (body[after] == '\n' || (body[after] == '\r' && after + 1 < body.Length && body[after + 1] == '\n'))
            {
                return i;
            }

            return -1;
        }

        /// <summary>
        /// Reads a classic PDF cross-reference table starting at <paramref name="xref"/> and ending at <c>trailer</c> before
        /// <paramref name="limit"/>, validating bounds and entry formats without throwing.
        /// </summary>
        internal static bool TryReadXref(
            string text,
            int xref,
            int limit,
            List<XrefEntry> entries,
            bool singleSection = false
        )
        {
            if (
                string.IsNullOrEmpty(text)
                || xref <= 0
                || limit > text.Length
                || xref >= limit
                || xref + 4 > limit
                || string.CompareOrdinal(text, xref, "xref", 0, 4) != 0
            )
            {
                return false;
            }

            int headerEnd = text.IndexOf('\n', xref);

            if (headerEnd < 0 || headerEnd >= limit)
            {
                return false;
            }

            int at = headerEnd + 1;
            int sections = 0;

            while (at < limit && (at + 7 > limit || string.CompareOrdinal(text, at, "trailer", 0, 7) != 0))
            {
                if (singleSection && sections > 0)
                {
                    return false;
                }

                int lineEnd = text.IndexOf('\n', at);

                if (lineEnd < 0 || lineEnd >= limit)
                {
                    return false;
                }

                string[] head = text.Substring(at, lineEnd - at).Trim().Split(' ');

                if (
                    head.Length != 2
                    || !int.TryParse(head[0], NumberStyles.None, CultureInfo.InvariantCulture, out int first)
                    || !int.TryParse(head[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count)
                    || count < 0
                    || first > int.MaxValue - count
                )
                {
                    return false;
                }

                at = lineEnd + 1;

                if (count > (limit - at) / 20)
                {
                    return false;
                }

                for (int i = 0; i < count; i++, at += 20)
                {
                    if (
                        !int.TryParse(
                            text.Substring(at, 10),
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out int offset
                        )
                    )
                    {
                        return false;
                    }

                    char flag = text[at + 17];

                    if (flag != 'n' && flag != 'f')
                    {
                        return false;
                    }

                    entries.Add(
                        new XrefEntry
                        {
                            Number = first + i,
                            Line = at,
                            Offset = offset,
                            InUse = flag == 'n',
                        }
                    );
                }

                sections++;
            }

            return sections > 0 && at + 7 <= limit && string.CompareOrdinal(text, at, "trailer", 0, 7) == 0;
        }

        /// <summary>Compares bookmark objects by reference identity so cycles and shared instances are caught regardless of value equality.</summary>
        private sealed class BookmarkReferenceComparer : IEqualityComparer<CadPdfBookmark>
        {
            public static readonly BookmarkReferenceComparer Instance = new BookmarkReferenceComparer();

            public bool Equals(CadPdfBookmark x, CadPdfBookmark y) => ReferenceEquals(x, y);

            public int GetHashCode(CadPdfBookmark obj) => RuntimeHelpers.GetHashCode(obj);
        }

        /// <summary>One bookmark with the number of the object it is written as and the nodes around it.</summary>
        private sealed class Node
        {
            public CadPdfBookmark Bookmark;
            public Node Parent;
            public int Number;
            public int DescendantCount;
            public readonly List<Node> Kids = new List<Node>();

            /// <summary>The nodes under this one, at any depth.</summary>
            public int Descendants() => DescendantCount;
        }

        /// <summary>
        /// The PDF with an outline of the bookmarks, each going to its page by the page's place in the page tree.
        /// </summary>
        /// <param name="pdf">The PDF, with a classic cross-reference table and a page tree, as SkiaSharp writes one.</param>
        /// <param name="bookmarks">The top bookmarks, each with those under it.</param>
        /// <param name="pageCount">The number of pages the PDF is to have.</param>
        /// <returns>The PDF and the update.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the PDF is not laid out as expected, or has not <paramref name="pageCount"/> pages.</exception>
        /// <exception cref="ArgumentException">Thrown when a bookmark is null, forms a cycle, or goes to a page the PDF has not.</exception>
        internal static byte[] Add(byte[] pdf, IReadOnlyList<CadPdfBookmark> bookmarks, int pageCount)
        {
            if (pdf == null)
            {
                throw new ArgumentNullException(nameof(pdf));
            }

            if (bookmarks == null || bookmarks.Count == 0)
            {
                return pdf;
            }

            string text = Latin.GetString(pdf);
            ReadStructure(
                text,
                out string trailerText,
                out int previousXref,
                out int size,
                out string catalog,
                out List<int> pageObjects
            );

            if (size <= 0 || !catalog.TrimEnd().EndsWith(">>", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The PDF's catalog has no page tree."); // not translated: a name written into the drawing, or of an edit
            }

            if (pageObjects.Count != pageCount)
            {
                throw new InvalidOperationException(
                    "The PDF has " + pageObjects.Count + " pages, not " + pageCount + "." // not translated: a name written into the drawing, or of an edit
                );
            }

            // The new catalog is object first, the outline's root first + 1 and each bookmark the next numbers, parents first.
            int first = size;
            int next = first + 2;
            var tops = new List<Node>();
            var visiting = new HashSet<CadPdfBookmark>(BookmarkReferenceComparer.Instance);

            foreach (CadPdfBookmark bookmark in bookmarks)
            {
                if (bookmark == null)
                {
                    throw new ArgumentException("A bookmark is null.", nameof(bookmarks));
                }

                tops.Add(Build(bookmark, null, ref next, visiting));
            }

            var bodies = new List<string>();
            string kept = catalog.TrimEnd();
            bodies.Add(
                kept.Substring(0, kept.Length - 2) + "/Outlines " + Reference(first + 1) + " /PageMode /UseOutlines >>" // not translated: a name written into the drawing, or of an edit
            );
            int total = 0;

            foreach (Node top in tops)
            {
                total += 1 + top.Descendants();
            }

            bodies.Add(
                "<< /Type /Outlines /First " // not translated: a name written into the drawing, or of an edit
                    + Reference(tops[0].Number)
                    + " /Last "
                    + Reference(tops[tops.Count - 1].Number)
                    + " /Count "
                    + total.ToString(CultureInfo.InvariantCulture)
                    + " >>"
            );
            Write(tops, first + 1, pageObjects, bodies);

            var added = new StringBuilder();
            var table = new StringBuilder();
            int at = pdf.Length;

            if (pdf[pdf.Length - 1] != (byte)'\n')
            {
                added.Append('\n');
            }

            for (int i = 0; i < bodies.Count; i++)
            {
                table.Append((at + added.Length).ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
                added
                    .Append((first + i).ToString(CultureInfo.InvariantCulture))
                    .Append(" 0 obj\n")
                    .Append(bodies[i])
                    .Append("\nendobj\n");
            }

            int xref = at + added.Length;
            string rest = Regex.Replace(trailerText.Trim(), @"/(Size|Prev) \d+|/Root \d+ 0 R", string.Empty);
            rest = rest.StartsWith("<<", StringComparison.Ordinal) ? rest.Substring(2) : rest;
            rest = rest.EndsWith(">>", StringComparison.Ordinal) ? rest.Substring(0, rest.Length - 2) : rest;
            added
                .Append("xref\n")
                .Append(first.ToString(CultureInfo.InvariantCulture))
                .Append(' ')
                .Append(bodies.Count.ToString(CultureInfo.InvariantCulture))
                .Append('\n')
                .Append(table)
                .Append("trailer\n<< /Size ")
                .Append((first + bodies.Count).ToString(CultureInfo.InvariantCulture))
                .Append(" /Root ")
                .Append(Reference(first))
                .Append(' ')
                .Append(rest.Trim())
                .Append(" /Prev ")
                .Append(previousXref.ToString(CultureInfo.InvariantCulture))
                .Append(" >>\nstartxref\n")
                .Append(xref.ToString(CultureInfo.InvariantCulture))
                .Append("\n%%EOF\n");

            byte[] update = Latin.GetBytes(added.ToString());
            var result = new byte[pdf.Length + update.Length];
            Buffer.BlockCopy(pdf, 0, result, 0, pdf.Length);
            Buffer.BlockCopy(update, 0, result, pdf.Length, update.Length);
            return result;
        }

        private static int Number(Match match)
        {
            if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            {
                throw new InvalidOperationException("The PDF carries an out-of-range object number."); // not translated: a name written into the drawing, or of an edit
            }

            return value;
        }

        private static string Reference(int number) => number.ToString(CultureInfo.InvariantCulture) + " 0 R";

        private static Node Build(CadPdfBookmark bookmark, Node parent, ref int next, HashSet<CadPdfBookmark> visiting)
        {
            if (!visiting.Add(bookmark))
            {
                throw new ArgumentException("The bookmarks contain a cycle.", nameof(bookmark));
            }

            try
            {
                var node = new Node
                {
                    Bookmark = bookmark,
                    Parent = parent,
                    Number = next++,
                };
                int descendants = 0;

                if (bookmark.Children != null)
                {
                    foreach (CadPdfBookmark child in bookmark.Children)
                    {
                        if (child == null)
                        {
                            throw new ArgumentException("A child bookmark is null.", nameof(bookmark));
                        }

                        Node built = Build(child, node, ref next, visiting);
                        node.Kids.Add(built);
                        descendants += 1 + built.DescendantCount;
                    }
                }

                node.DescendantCount = descendants;
                return node;
            }
            finally
            {
                visiting.Remove(bookmark);
            }
        }

        /// <summary>Writes the bodies of the nodes in the order of their numbers (the parent, then what is under it).</summary>
        private static void Write(
            IReadOnlyList<Node> siblings,
            int parent,
            IReadOnlyList<int> pageObjects,
            List<string> bodies
        )
        {
            for (int i = 0; i < siblings.Count; i++)
            {
                Node node = siblings[i];
                CadPdfBookmark bookmark = node.Bookmark;
                var body = new StringBuilder("<< /Title ").Append(Title(bookmark.Title));
                body.Append(" /Parent ").Append(Reference(parent));

                if (i > 0)
                {
                    body.Append(" /Prev ").Append(Reference(siblings[i - 1].Number));
                }

                if (i + 1 < siblings.Count)
                {
                    body.Append(" /Next ").Append(Reference(siblings[i + 1].Number));
                }

                if (node.Kids.Count > 0)
                {
                    body.Append(" /First ")
                        .Append(Reference(node.Kids[0].Number))
                        .Append(" /Last ")
                        .Append(Reference(node.Kids[node.Kids.Count - 1].Number))
                        .Append(" /Count ")
                        .Append(node.Descendants().ToString(CultureInfo.InvariantCulture));
                }

                if (bookmark.PageIndex >= 0)
                {
                    if (bookmark.PageIndex >= pageObjects.Count)
                    {
                        throw new ArgumentException(
                            "The bookmark \""
                                + bookmark.Title
                                + "\" goes to page "
                                + bookmark.PageIndex
                                + ", and the PDF has "
                                + pageObjects.Count
                                + ".",
                            nameof(siblings)
                        );
                    }

                    body.Append(" /Dest [").Append(Reference(pageObjects[bookmark.PageIndex])).Append(" /Fit]");
                }

                bodies.Add(body.Append(" >>").ToString());
                Write(node.Kids, node.Number, pageObjects, bodies);
            }
        }

        /// <summary>A title as a PDF text string: UTF-16, big endian, after its byte order mark, in hexadecimal.</summary>
        private static string Title(string title)
        {
            var hex = new StringBuilder("<FEFF");

            foreach (char letter in title)
            {
                hex.Append(((int)letter).ToString("X4", CultureInfo.InvariantCulture));
            }

            return hex.Append('>').ToString();
        }

        /// <summary>The offsets of the objects of the table at a place: each entry is 20 bytes, an offset of 10 digits, a generation of 5, n or f.</summary>
        private static Dictionary<int, int> Offsets(string text, int xref, int limit)
        {
            var raw = new List<XrefEntry>();

            if (!TryReadXref(text, xref, limit, raw))
            {
                throw new InvalidOperationException("The PDF's cross-reference table is not a classic table."); // not translated: a name written into the drawing, or of an edit
            }

            var offsets = new Dictionary<int, int>();

            foreach (XrefEntry entry in raw)
            {
                if (entry.InUse)
                {
                    offsets[entry.Number] = entry.Offset;
                }
            }

            return offsets;
        }

        /// <summary>What an object holds between <c>obj</c> and <c>endobj</c>.</summary>
        private static string Body(string text, Dictionary<int, int> offsets, int number)
        {
            if (!offsets.TryGetValue(number, out int offset) || offset < 0 || offset >= text.Length)
            {
                throw new InvalidOperationException("The PDF has no object " + number + "."); // not translated: a name written into the drawing, or of an edit
            }

            int objAt = text.IndexOf("obj", offset, StringComparison.Ordinal);

            if (objAt < 0)
            {
                throw new InvalidOperationException("The PDF object " + number + " is malformed."); // not translated: a name written into the drawing, or of an edit
            }

            int start = objAt + 3;
            int end = text.IndexOf("endobj", start, StringComparison.Ordinal);

            if (end < start)
            {
                throw new InvalidOperationException("The PDF object " + number + " is malformed."); // not translated: a name written into the drawing, or of an edit
            }

            return text.Substring(start, end - start).Trim();
        }

        /// <summary>Reads the trailer, cross-reference table, catalog and ordered page object numbers once for both outline and exact-page passes.</summary>
        private static void ReadStructure(
            string text,
            out string trailerText,
            out int previousXref,
            out int size,
            out string catalog,
            out List<int> pageObjects
        )
        {
            int startxref = text.LastIndexOf("startxref", StringComparison.Ordinal);
            int trailer = text.LastIndexOf("trailer", StringComparison.Ordinal);

            if (startxref < 0 || trailer < 0 || trailer > startxref)
            {
                throw new InvalidOperationException("The PDF has no cross-reference table."); // not translated: a name written into the drawing, or of an edit
            }

            trailerText = text.Substring(trailer + "trailer".Length, startxref - trailer - "trailer".Length);
            Match root = Regex.Match(trailerText, @"/Root (\d+) 0 R");
            Match sizeMatch = Regex.Match(trailerText, @"/Size (\d+)");
            Match previous = Regex.Match(text.Substring(startxref), @"startxref\s+(\d+)");

            if (!root.Success || !previous.Success)
            {
                throw new InvalidOperationException("The PDF has no catalog."); // not translated: a name written into the drawing, or of an edit
            }

            previousXref = Number(previous);
            size = sizeMatch.Success ? Number(sizeMatch) : 0;
            Dictionary<int, int> offsets = Offsets(text, previousXref, startxref);
            catalog = Body(text, offsets, Number(root));
            Match pages = Regex.Match(catalog, @"/Pages (\d+) 0 R");

            if (!pages.Success)
            {
                throw new InvalidOperationException("The PDF's catalog has no page tree."); // not translated: a name written into the drawing, or of an edit
            }

            pageObjects = new List<int>();
            PageObjects(text, offsets, Number(pages), pageObjects, new HashSet<int>());
        }

        /// <summary>The numbers of the page objects of a PDF in the order of its pages, by its page tree.</summary>
        /// <param name="text">The PDF as Latin-1 text, with a classic cross-reference table and a page tree, as SkiaSharp writes one.</param>
        /// <exception cref="InvalidOperationException">Thrown when the PDF is not laid out as expected.</exception>
        internal static List<int> PageNumbers(string text)
        {
            ReadStructure(text, out _, out _, out _, out _, out List<int> numbers);
            return numbers;
        }

        /// <summary>The page objects under a node of the page tree, in the order of the pages.</summary>
        private static void PageObjects(
            string text,
            Dictionary<int, int> offsets,
            int node,
            List<int> pages,
            HashSet<int> visited
        )
        {
            if (!visited.Add(node))
            {
                throw new InvalidOperationException("The PDF's page tree has a cycle or duplicate node."); // not translated: a name written into the drawing, or of an edit
            }

            string body = Body(text, offsets, node);
            Match kids = Regex.Match(body, @"/Kids\s*\[([^\]]*)\]");

            if (!Regex.IsMatch(body, @"/Type\s*/Pages\b") || !kids.Success)
            {
                pages.Add(node);
                return;
            }

            foreach (Match kid in Regex.Matches(kids.Groups[1].Value, @"(\d+) 0 R"))
            {
                PageObjects(text, offsets, Number(kid), pages, visited);
            }
        }
    }
}
