using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What the presenter does with OLE frames beyond what the library does: a frame kept upright by an edit that would turn it,
    /// as AutoCAD 2021's GUI keeps it, and a new frame made of a picture and placed at the upper left of the view, as INSERTOBJ
    /// and PASTECLIP place one.
    /// </summary>
    internal static class CadOleFrames
    {
        /// <summary>
        /// Moves a frame by a transformation, as MOVE, ROTATE, SCALE and MIRROR move it. The library takes what keeps a frame
        /// along x and y (a move, a scale by one factor, a mirror about a line along x or y); a turn or a mirror about another
        /// line it refuses, and AutoCAD 2021's GUI then only moves the picture: the frame stays upright and as large, its centre
        /// where the transformation puts it. A frame 40 by 20 centred at (30, 30) turned 90 degrees about the origin stands 40
        /// by 20 centred at (-30, 30).
        /// </summary>
        /// <param name="frame">The frame.</param>
        /// <param name="transformation">The transformation.</param>
        internal static void Transform(DxfOle2Frame frame, GeoTransform3 transformation)
        {
            try
            {
                frame.TransformBy(transformation);
            }
            catch (ArgumentException)
            {
                frame.TransformBy(CentreMove(frame, transformation));
            }
        }

        /// <summary>
        /// A copy of a frame moved by a transformation as <see cref="Transform"/> moves a frame, in no drawing, drawn as the
        /// frame is: the picture the frame has found is the copy's too.
        /// </summary>
        /// <param name="frame">The frame.</param>
        /// <param name="transformation">The transformation.</param>
        /// <returns>The copy.</returns>
        internal static DxfEntity TransformedCopy(DxfOle2Frame frame, GeoTransform3 transformation)
        {
            DxfEntity copy;

            try
            {
                copy = frame.GetTransformedCopy(transformation);
            }
            catch (ArgumentException)
            {
                copy = frame.GetTransformedCopy(CentreMove(frame, transformation));
            }

            // Only the head of the binary, with the corners, differs from the frame's: the picture is the same.
            DisplayBuilder.ShareOlePicture(frame, (DxfOle2Frame)copy);
            return copy;
        }

        /// <summary>The move that takes the centre of a frame where a transformation puts it.</summary>
        private static GeoTransform3 CentreMove(DxfOle2Frame frame, GeoTransform3 transformation)
        {
            GeoAabb3 box = frame.GeometricExtents;
            var centre = new GeoPoint3(
                (box.Min.X + box.Max.X) / 2.0,
                (box.Min.Y + box.Max.Y) / 2.0,
                (box.Min.Z + box.Max.Z) / 2.0
            );
            GeoPoint3 to = transformation.Transform(centre);
            return GeoTransform3.Translation(new GeoVector3(to.X - centre.X, to.Y - centre.Y, 0.0));
        }

        /// <summary>
        /// The folder OLEOPEN writes the documents of embedded objects into: <c>OpenCAD2D\ole</c> in the system's temporary
        /// folder. The tests put it elsewhere.
        /// </summary>
        internal static string OpenFolder { get; set; }

        // The types of file a link is opened as: the documents of Office, text and tables, PDF, drawings and pictures. Any
        // other (a program, a script, a shortcut) is not run on the word of a drawing.
        private static readonly HashSet<string> LinkTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".xlsx",
            ".xlsm",
            ".xlsb",
            ".xls",
            ".docx",
            ".docm",
            ".doc",
            ".pptx",
            ".pptm",
            ".ppt",
            ".csv",
            ".txt",
            ".rtf",
            ".pdf",
            ".dwg",
            ".dxf",
            ".png",
            ".jpg",
            ".jpeg",
            ".bmp",
            ".gif",
            ".tif",
            ".tiff",
        };

        /// <summary>
        /// What OLEOPEN opens for a frame: for an object embedded, its document (<see cref="DxfOle2Frame.GetEmbeddedDocument"/>)
        /// written to <c>&lt;name&gt;-&lt;hash&gt;-&lt;owner&gt;.&lt;extension&gt;</c> in <see cref="OpenFolder"/>, the name the frame's handle where
        /// that is 1 to 16 hexadecimal digits (a handle is text of the file and may hold a path) and else a hash of it, the hash the
        /// document's, so that the same document is the same file, the owner the document of the drawing that opens it (8 digits, which keep two
        /// drawings holding the same object, or two instances of the app, from sharing one file): the frame with the handle 2F of an
        /// Excel sheet gives <c>2F-5b1c09aa-9e41c7d0.xlsx</c>, left alone where it is there with the same bytes, as the application may hold it open. The copy
        /// is written with no mark of the web on it, as AutoCAD writes the one it opens. For a link, the file it names, where
        /// that is of a type of document (Office, text, PDF, a drawing, a picture) and not a program: any other is not run, its
        /// path is said. A static picture has no application, and an object whose document is none of Office's cannot be taken out.
        /// </summary>
        /// <param name="frame">The frame.</param>
        /// <param name="owner">The text that tells the files of a drawing from another's: <see cref="CadDocument.OleToken"/>.</param>
        /// <param name="embedded">Whether the file is a copy the drawing's object was written to, which what the application saves is
        /// put back from (<see cref="CadOleWatch"/>); false for a linked file.</param>
        /// <param name="why">The reason there is nothing to open; null where there is.</param>
        /// <returns>The path of the file; null where there is none.</returns>
        internal static string DocumentOf(DxfOle2Frame frame, string owner, out bool embedded, out string why)
        {
            embedded = false;
            why = null;

            switch (frame.Type)
            {
                case DxfOle2FrameItemType.Static:
                    why = "A static picture has no application to open it.";
                    return null;
                case DxfOle2FrameItemType.Link:
                {
                    string path = frame.LinkPath;

                    if (path.Length == 0 || !File.Exists(path))
                    {
                        why =
                            path.Length == 0
                                ? "The link names no file."
                                : "The linked file " + path + " was not found.";
                        return null;
                    }

                    string type;

                    try
                    {
                        type = Path.GetExtension(path);
                    }
                    catch (ArgumentException)
                    {
                        type = string.Empty;
                    }

                    if (!LinkTypes.Contains(type))
                    {
                        why =
                            "The linked file "
                            + path
                            + " is not opened: only documents are, and a program is not run from a drawing.";
                        return null;
                    }

                    return path;
                }
            }

            byte[] document = frame.GetEmbeddedDocument(out string extension);

            if (document == null)
            {
                string kind = frame.UserType;
                why =
                    "The document of "
                    + (kind.Length == 0 ? "this OLE object" : "the " + kind + " object")
                    + " cannot be taken out: it is not a document of Excel, Word or PowerPoint.";
                return null;
            }

            try
            {
                string folder = Path.GetFullPath(OpenFolder ?? Path.Combine(Path.GetTempPath(), "OpenCAD2D", "ole"));
                Directory.CreateDirectory(folder);
                string handle = frame.Handle ?? string.Empty;
                string name = HandleName.IsMatch(handle) ? handle : Hash(Encoding.UTF8.GetBytes(handle));
                string file = Path.GetFullPath(
                    Path.Combine(folder, name + "-" + Hash(document) + "-" + owner + extension)
                );

                if (!file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    why = "The document cannot be written for the application: its name leaves the folder.";
                    return null;
                }

                // The same document is left as it is: the application may hold it open, and refuse a write.
                if (!File.Exists(file) || !SameBytes(file, document))
                {
                    File.WriteAllBytes(file, document);
                }

                embedded = true;
                return file;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                why = "The document cannot be written for the application: " + exception.Message;
                return null;
            }
        }

        private static readonly Regex HandleName = new Regex("^[0-9A-Fa-f]{1,16}$", RegexOptions.CultureInvariant);

        /// <summary>The first 8 hexadecimal digits of a 64-bit FNV-1a hash of some bytes.</summary>
        private static string Hash(byte[] bytes)
        {
            ulong hash = 14695981039346656037UL;

            foreach (byte b in bytes)
            {
                hash = (hash ^ b) * 1099511628211UL;
            }

            return hash.ToString("x16", CultureInfo.InvariantCulture).Substring(0, 8);
        }

        /// <summary>Whether a file holds exactly some bytes; false where it cannot be read.</summary>
        private static bool SameBytes(string file, byte[] bytes)
        {
            try
            {
                if (new FileInfo(file).Length != bytes.Length)
                {
                    return false;
                }

                byte[] held = File.ReadAllBytes(file);

                for (int i = 0; i < held.Length; i++)
                {
                    if (held[i] != bytes[i])
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>
        /// Makes a static picture of the bytes of a bitmap file or a PNG and appends it to the space worked in, one undo step: at
        /// its natural size (96 dots an inch where the picture gives none), its upper left corner at the upper left of the view
        /// (of the space's extents where there is no view, its lower left corner at the origin where there are none), on the
        /// current layer, its plot quality that of OLEQUALITY where that is 0, 1 or 2.
        /// </summary>
        /// <param name="c">The command inserting it.</param>
        /// <param name="picture">The bytes.</param>
        /// <returns>Whether a frame was made; where not, the reason is written to the command line.</returns>
        internal static bool TryInsert(CadCommandContext c, byte[] picture)
        {
            DxfOle2Frame frame;

            try
            {
                frame = new DxfOle2Frame(picture);
            }
            catch (ArgumentException exception)
            {
                string why = exception.Message;
                int line = why.IndexOf('\n');
                c.Write(
                    "The file is no picture an OLE object can be made of: "
                        + (line < 0 ? why : why.Substring(0, line)).Trim()
                );
                return false;
            }

            CadSpace space = c.Space;
            CadView view = c.Session.WorkView;
            DisplayBox seen = view != null ? view.VisibleBox : c.Document.GetDisplay(space).Bounds;
            int quality = c.Document.OleQuality;
            c.Apply(null, s =>
            {
                var placed = (DxfOle2Frame)s.Append(space, CadCommands.Current(c, frame));

                if (!seen.IsEmpty)
                {
                    placed.TransformBy(
                        GeoTransform3.Translation(new GeoVector3(seen.MinX, seen.MaxY - placed.WcsHeight, 0.0))
                    );
                }

                if (quality >= 0 && quality <= 2)
                {
                    placed.OutputQuality = (byte)quality;
                }
            });
            return true;
        }
    }
}
