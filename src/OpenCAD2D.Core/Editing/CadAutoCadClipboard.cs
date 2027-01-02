using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What AutoCAD puts on the Windows clipboard when objects are copied (COPYCLIP, COPYBASE): not the objects themselves but
    /// a drawing file of them, written the way WBLOCK writes one, to a temporary file such as <c>A$C1B2C3D4E.DWG</c> in the
    /// user's temp folder, and under a private clipboard format named <c>AutoCAD.r</c> and the number of the release a record
    /// that names that file; any number is accepted, the newest on the clipboard first. This reads the record and the drawing, so
    /// that PASTECLIP, PASTEBLOCK and PASTEORIG paste what AutoCAD copied; the other way, objects copied here for AutoCAD, is not
    /// done.
    /// </summary>
    /// <remarks>
    /// The record is ObjectARX's <c>ClipboardInfo</c> (<c>clipdata.h</c>), packed on 8 bytes, its text UTF-16: the temporary
    /// file's name (260 characters) at byte 0, the name of the drawing copied from (260 characters) at 520, a signature (4
    /// characters, <c>R15</c>) at 1040, flags at 1048, the insertion point (3 doubles) at 1056 and a bounding rectangle at 1080.
    /// What follows, a view pointer, a thread number and data AutoCAD adds, is 4 or 8 bytes wider by the program's pointer, and
    /// is not read: the fields this reads lie before it, at the same place in the record of a 32-bit and a 64-bit AutoCAD.
    /// The insertion point is the base point of the copy, the same as the temporary drawing's INSBASE: the point picked for
    /// COPYBASE, and for COPYCLIP a point AutoCAD chooses itself, which need not be a corner of the objects (AutoCAD 2021
    /// wrote (-5.00136, -4.10124) for a line from (100, 200) in a blank drawing). AutoCAD 2021 writes the format AutoCAD.r22.
    /// </remarks>
    internal sealed class CadAutoCadClipboard
    {
        /// <summary>The start of the name of the format: <c>AutoCAD.r</c>, then the number of the release.</summary>
        private const string FormatPrefix = "AutoCAD.r";

        private const int NameChars = 260;
        private const int SourceOffset = NameChars * 2;
        private const int SignatureOffset = SourceOffset + NameChars * 2;
        private const int SignatureChars = 4;
        private const int InsertOffset = 1056;
        private const int Length = InsertOffset + 3 * sizeof(double);

        private CadAutoCadClipboard(string tempFile, string sourceFile, string signature, GeoPoint3 insert)
        {
            TempFile = tempFile;
            SourceFile = sourceFile;
            Signature = signature;
            Insert = insert;
        }

        /// <summary>Gets the full name of the temporary drawing AutoCAD wrote the copied objects to.</summary>
        public string TempFile { get; }

        /// <summary>Gets the name of the drawing the objects were copied from; empty where it has never been saved.</summary>
        public string SourceFile { get; }

        /// <summary>Gets the signature of the record, <c>R15</c> in every release seen.</summary>
        public string Signature { get; }

        /// <summary>Gets the insertion point of the copy: the point the objects keep their offset from when pasted.</summary>
        public GeoPoint3 Insert { get; }

        /// <summary>
        /// The number of the release in the name of a clipboard format: 22 for <c>AutoCAD.r22</c>. The name must be exactly
        /// that, so that <c>AutoCAD.r22.Embed</c> and the like are not taken.
        /// </summary>
        /// <param name="name">The name of the format; null for none.</param>
        /// <returns>The number, or -1 where the name is not one of AutoCAD's.</returns>
        internal static int FormatNumber(string name)
        {
            if (
                name == null
                || name.Length <= FormatPrefix.Length
                || name.Length > FormatPrefix.Length + 6
                || !name.StartsWith(FormatPrefix, StringComparison.OrdinalIgnoreCase)
            )
            {
                return -1;
            }

            int number = 0;

            for (int i = FormatPrefix.Length; i < name.Length; i++)
            {
                if (name[i] < '0' || name[i] > '9')
                {
                    return -1;
                }

                number = number * 10 + (name[i] - '0');
            }

            return number;
        }

        /// <summary>
        /// The clipboard formats among the names given that are AutoCAD's, the newest release first (<c>AutoCAD.r24</c> before
        /// <c>AutoCAD.r22</c>), a tie by the name in ordinal order.
        /// </summary>
        /// <param name="names">The names of the formats the clipboard holds; null for none.</param>
        /// <returns>The names, newest first; none where there is no format of AutoCAD's.</returns>
        internal static IReadOnlyList<string> FormatsNewestFirst(IEnumerable<string> names) =>
            (names ?? Enumerable.Empty<string>())
                .Where(name => FormatNumber(name) >= 0)
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(FormatNumber)
                .ThenBy(name => name, StringComparer.Ordinal)
                .ToList();

        /// <summary>Reads the record AutoCAD puts under its clipboard format.</summary>
        /// <param name="bytes">The bytes of the format; null for none.</param>
        /// <returns>The record, or null where the bytes are too short or do not hold the name of a file.</returns>
        internal static CadAutoCadClipboard TryParse(byte[] bytes)
        {
            if (bytes == null || bytes.Length < Length)
            {
                return null;
            }

            string tempFile = ReadText(bytes, 0, NameChars);
            string signature = ReadText(bytes, SignatureOffset, SignatureChars);

            // Only a file on a drive is followed, a mapped one included: a program that puts a network name there (\\srv\share,
            // //srv/share, \??\UNC\srv\share, \\?\UNC\srv\share) would have this one reach for it.
            if (string.IsNullOrEmpty(tempFile) || signature == null || !IsOnADrive(tempFile))
            {
                return null;
            }

            double x = BitConverter.ToDouble(bytes, InsertOffset);
            double y = BitConverter.ToDouble(bytes, InsertOffset + sizeof(double));
            double z = BitConverter.ToDouble(bytes, InsertOffset + 2 * sizeof(double));

            if (!Guard.IsFinite(x) || !Guard.IsFinite(y) || !Guard.IsFinite(z))
            {
                return null;
            }

            return new CadAutoCadClipboard(
                tempFile,
                ReadText(bytes, SourceOffset, NameChars) ?? string.Empty,
                signature,
                new GeoPoint3(x, y, z)
            );
        }

        /// <summary>
        /// The objects AutoCAD copied, read from its temporary drawing, as a clipboard holding objects of this app's own kind,
        /// so that the paste commands take them the way they take any: the drawing's layers, linetypes, styles and blocks come
        /// with them, the base point is the record's insertion point, and the drawing's units are kept for the scale.
        /// </summary>
        /// <param name="bytes">The bytes of AutoCAD's clipboard format.</param>
        /// <param name="problem">Where nothing is read, what to tell the user; null otherwise.</param>
        /// <returns>The objects, or null where the record is not AutoCAD's or its drawing is missing or unreadable.</returns>
        internal static CadClipboardData ReadObjects(byte[] bytes, out string problem)
        {
            problem = null;
            CadAutoCadClipboard clip = TryParse(bytes);

            if (clip == null)
            {
                problem = CadTexts.Get("error.auto-cad-clipboard.the-objects-autocad-put-on-the");
                return null;
            }

            if (!File.Exists(clip.TempFile))
            {
                problem = CadTexts.Format(
                    "error.auto-cad-clipboard.the-drawing-autocad-copied-the-objects",
                    clip.TempFile
                );
                return null;
            }

            try
            {
                DxfDatabase drawing = CadDrawingFile.Open(clip.TempFile);
                drawing.Insbase = clip.Insert;
                string name = Path.GetFileName(clip.SourceFile);
                return new CadClipboardData(
                    drawing.ToText(),
                    null,
                    null,
                    string.IsNullOrEmpty(name) ? null : name,
                    "Model",
                    drawing.ModelSpace.Count()
                );
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn(
                    "CadAutoCadClipboard: the drawing " + clip.TempFile + " AutoCAD copied to could not be read.",
                    exception
                );
                problem = CadTexts.Format(
                    "error.auto-cad-clipboard.the-drawing-autocad-copied-the-objects-2",
                    exception.Message
                );
                return null;
            }
        }

        /// <summary>The characters up to the first NUL of a fixed field of UTF-16; null where there is none or a control character comes first.</summary>
        private static string ReadText(byte[] bytes, int offset, int chars)
        {
            int length = 0;

            while (length < chars && (bytes[offset + 2 * length] | bytes[offset + 2 * length + 1]) != 0)
            {
                length++;
            }

            if (length == chars)
            {
                return null;
            }

            string text = Encoding.Unicode.GetString(bytes, offset, 2 * length);
            return text.Any(char.IsControl) ? null : text;
        }

        /// <summary>
        /// Whether a name is a letter, a colon and a separator, and its full path does not begin with two separators: a path
        /// that reaches a network share in any spelling is not.
        /// </summary>
        private static bool IsOnADrive(string path)
        {
            if (
                path.Length < 3
                || !((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z'))
                || path[1] != ':'
                || (path[2] != '\\' && path[2] != '/')
            )
            {
                return false;
            }

            try
            {
                string full = Path.GetFullPath(path);
                return !full.StartsWith(@"\\", StringComparison.Ordinal)
                    && !full.StartsWith("//", StringComparison.Ordinal);
            }
            catch (Exception exception)
                when (exception is ArgumentException || exception is NotSupportedException || exception is IOException)
            {
                return false;
            }
        }
    }
}
