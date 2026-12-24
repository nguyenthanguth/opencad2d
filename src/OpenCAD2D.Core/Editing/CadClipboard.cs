using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OpenCAD2D
{
    /// <summary>
    /// The clipboard COPYCLIP puts objects on and PASTECLIP takes them from: the window's is the Windows clipboard, shared by
    /// the drawings of the app and by every app that runs; a test gives a <see cref="CadMemoryClipboard"/>, so that it never
    /// touches the real one.
    /// </summary>
    public interface ICadClipboard
    {
        /// <summary>Puts objects copied, or text, on the clipboard, in place of what it held.</summary>
        /// <param name="data">What is copied.</param>
        void SetData(CadClipboardData data);

        /// <summary>Gets what the clipboard holds: objects of a drawing, plain text of another app, or null for neither.</summary>
        /// <returns>The data, or null.</returns>
        CadClipboardData GetData();
    }

    /// <summary>
    /// Internal fast path on built-in clipboards to read only the drawing-source header of
    /// <see cref="CadClipboardData.Format"/> without reading the DXF body, plain text or a bitmap picture.
    /// </summary>
    internal interface ICadClipboardSourceProbe
    {
        /// <summary>
        /// Gets the drawing source id when the clipboard holds drawing objects of <see cref="CadClipboardData.Format"/>;
        /// null when it holds none, holds only text or a picture, or could not be read.
        /// </summary>
        string GetObjectsSource();
    }

    /// <summary>A clipboard held in memory, for a test or a host with no Windows clipboard.</summary>
    public sealed class CadMemoryClipboard : ICadClipboard, ICadClipboardSourceProbe
    {
        private CadClipboardData _data;

        /// <inheritdoc/>
        public void SetData(CadClipboardData data) => _data = data;

        /// <inheritdoc/>
        public CadClipboardData GetData() => _data;

        /// <summary>Gets the drawing source id when this clipboard holds drawing objects; null otherwise.</summary>
        internal string GetObjectsSource() => _data != null && _data.HasObjects ? _data.Source : null;

        string ICadClipboardSourceProbe.GetObjectsSource() => GetObjectsSource();
    }

    /// <summary>
    /// What a clipboard holds for the presenter: objects copied, as a small DXF of their own (the objects in its model space
    /// with the layers, linetypes, styles and blocks they need, its <c>$INSBASE</c> the base point they are pasted by), with
    /// where they came from; and plain text, the words of the TEXTs and MTEXTs copied for other apps, or text another app
    /// copied, which PASTECLIP pastes as an MTEXT; and a picture another app copied, which PASTECLIP pastes as an OLE object
    /// where there are no objects and no text; and the objects AutoCAD copied, which PASTECLIP reads from the temporary drawing
    /// the format names.
    /// </summary>
    public sealed class CadClipboardData
    {
        /// <summary>The name of the private clipboard format the objects go on the Windows clipboard under.</summary>
        public const string Format = "OpenCAD2D.Entities";

        private const string Header = "OpenCAD2D clipboard 1";

        /// <summary>What the copy of the objects left out or made plain, as <c>CopyWarnings</c> says it; empty otherwise.</summary>
        internal IReadOnlyList<string> LeftOut { get; set; } = Array.Empty<string>();

        /// <summary>Makes what a clipboard holds.</summary>
        /// <param name="drawing">The DXF of the objects copied; null for text alone.</param>
        /// <param name="text">The plain text; null for none.</param>
        /// <param name="source">What tells the drawing copied from from any other, the same for every copy of one drawing open; null for text of another app.</param>
        /// <param name="sourceName">The name of the drawing copied from, as plan-level2.dxf; null for none.</param>
        /// <param name="spaceName">The space copied from, Model or a layout's name; null for none.</param>
        /// <param name="count">How many objects were copied.</param>
        /// <param name="picture">The bytes of a bitmap file or a PNG another app copied; null for none.</param>
        /// <param name="autoCad">The bytes AutoCAD put under its own clipboard format (<c>AutoCAD.r</c> and the number of its release); null for none.</param>
        /// <exception cref="ArgumentException">Thrown when there is no drawing, no text, no picture and no AutoCAD objects.</exception>
        public CadClipboardData(
            string drawing,
            string text,
            string source = null,
            string sourceName = null,
            string spaceName = null,
            int count = 0,
            byte[] picture = null,
            byte[] autoCad = null
        )
        {
            if (drawing == null && text == null && picture == null && autoCad == null)
            {
                throw new ArgumentException("A clipboard holds objects, text or a picture.", nameof(drawing));
            }

            Drawing = drawing;
            Text = text;
            Source = source;
            SourceName = sourceName;
            SpaceName = spaceName;
            Count = Math.Max(0, count);
            Picture = picture;
            AutoCad = autoCad;
        }

        /// <summary>Gets the DXF of the objects copied; null for text alone.</summary>
        public string Drawing { get; }

        /// <summary>Gets the plain text; null for none.</summary>
        public string Text { get; }

        /// <summary>Gets what tells the drawing copied from from any other; null for text of another app.</summary>
        public string Source { get; }

        /// <summary>Gets the name of the drawing copied from; null for none.</summary>
        public string SourceName { get; }

        /// <summary>Gets the space copied from; null for none.</summary>
        public string SpaceName { get; }

        /// <summary>Gets how many objects were copied.</summary>
        public int Count { get; }

        /// <summary>Gets the bytes of a bitmap file or a PNG another app copied; null for none. It goes on no clipboard from here and is not part of the private format.</summary>
        public byte[] Picture { get; }

        /// <summary>
        /// Gets the bytes AutoCAD put under its own clipboard format, which name a temporary drawing of the objects it copied;
        /// null for none. It goes on no clipboard from here and is not part of the private format.
        /// </summary>
        public byte[] AutoCad { get; }

        /// <summary>Gets whether the clipboard holds objects of a drawing.</summary>
        public bool HasObjects => Drawing != null;

        /// <summary>
        /// Writes the objects as the private clipboard format holds them: a few lines saying where they came from, then the
        /// DXF; null where there are no objects.
        /// </summary>
        /// <returns>The text of the format, or null.</returns>
        public string ToFormat()
        {
            if (Drawing == null)
            {
                return null;
            }

            var builder = new StringBuilder();
            builder.Append(Header).Append('\n');
            builder.Append("source=").Append(SanitizeHeader(Source)).Append('\n');
            builder.Append("name=").Append(SanitizeHeader(SourceName)).Append('\n');
            builder.Append("space=").Append(SanitizeHeader(SpaceName)).Append('\n');
            builder.Append("count=").Append(Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
            builder.Append('\n');
            builder.Append(Drawing);
            return builder.ToString();
        }

        private static string SanitizeHeader(string text) =>
            (text ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);

        /// <summary>Reads what <see cref="ToFormat"/> wrote, with the plain text beside it; null where the format is not one this writes.</summary>
        /// <param name="format">The text of the private format; null for none.</param>
        /// <param name="text">The plain text beside it; null for none.</param>
        /// <returns>The data, or null where there is neither.</returns>
        public static CadClipboardData FromFormat(string format, string text)
        {
            if (format == null || !format.StartsWith(Header + "\n", StringComparison.Ordinal))
            {
                return text == null ? null : new CadClipboardData(null, text);
            }

            using (var reader = new StringReader(format))
            {
                ReadHeader(reader, out string source, out string name, out string space, out int count);
                return new CadClipboardData(reader.ReadToEnd(), text, source, name, space, count);
            }
        }

        /// <summary>
        /// Reads only the drawing source id from the header of <see cref="ToFormat"/> without reading the DXF body;
        /// null when <paramref name="format"/> is not this format or carries no source id.
        /// </summary>
        internal static string SourceFromFormat(string format)
        {
            if (format == null || !format.StartsWith(Header + "\n", StringComparison.Ordinal))
            {
                return null;
            }

            using (var reader = new StringReader(format))
            {
                ReadHeader(reader, out string source, out _, out _, out _);
                return source;
            }
        }

        /// <summary>Reads the header lines of <see cref="ToFormat"/> up to the blank line before the DXF body.</summary>
        private static void ReadHeader(
            StringReader reader,
            out string source,
            out string name,
            out string space,
            out int count
        )
        {
            source = null;
            name = null;
            space = null;
            count = 0;

            reader.ReadLine();
            string line;

            while ((line = reader.ReadLine()) != null && line.Length > 0)
            {
                int equals = line.IndexOf('=');

                if (equals < 0)
                {
                    continue;
                }

                string value = line.Substring(equals + 1);

                switch (line.Substring(0, equals))
                {
                    case "source":
                        source = value.Length == 0 ? null : value;
                        break;
                    case "name":
                        name = value.Length == 0 ? null : value;
                        break;
                    case "space":
                        space = value.Length == 0 ? null : value;
                        break;
                    case "count":
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
                        break;
                }
            }
        }
    }
}
