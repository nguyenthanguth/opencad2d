using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// INSERTOBJ, OLEOPEN, OLERESET and the variables of OLE objects: OLEFRAME (their frames shown and plotted), OLEHIDE (the spaces whose objects
    /// are shown and plotted) and OLEQUALITY (the plot quality a new object takes). INSERTOBJ is AutoCAD's Insert Object
    /// dialog reduced to its Create from File: a bitmap or a PNG is made a static picture, an OLE object that needs no other
    /// application to be drawn, at the upper left of the view; the dialog's Create New, Link and Display as Icon, and the
    /// documents of other applications, which need the application's own server, are not built.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The one type of the file dialog INSERTOBJ shows.</summary>
        private const string PictureType = "Picture (*.bmp;*.png)";

        internal static void AddOleTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("INSERTOBJ", InsertObject));
            registry.Add(new CadCommand("OLEOPEN", OleOpen, true));
            registry.Add(new CadCommand("OLERESET", OleReset, true));

            // Whether the frames of OLE objects are drawn and plotted: none, shown and plotted, shown and left off a plot.
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "OLEFRAME",
                        true,
                        0,
                        2,
                        s => s.Document.OleFrame,
                        (c, v) =>
                        {
                            c.Document.OleFrame = v;
                            c.Document.Regen();
                        },
                        "OLEFRAME"
                    )
                    .Recorded(CadEditRecordKind.TableChanged)
                    .StoredInDictionary()
            );

            // Which OLE objects are shown and plotted: those of both spaces, of paper space only, of model space only, none.
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "OLEHIDE",
                        false,
                        0,
                        3,
                        s => s.Document.OleHide,
                        (c, v) =>
                        {
                            c.Document.OleHide = v;
                            c.Document.Regen();
                        }
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // The plot quality a new OLE object takes: monochrome, low graphics, high graphics, or by the kind of object.
            registry.AddVariable(
                CadSystemVariable
                    .Whole("OLEQUALITY", false, 0, 3, s => s.Document.OleQuality, (c, v) => c.Document.OleQuality = v)
                    .KeptIn(CadVariableStorage.App)
            );
        }

        /// <summary>
        /// OLEOPEN, the Open of the OLE menu of an OLE object: "Select OLE objects:" (the frames among the objects selected
        /// before are taken), then the first of them, by handle, is opened in its application, as the window opens a hyperlink's
        /// file (the request OPENDOCUMENT, which the window answers as it follows a hyperlink to a file). An object embedded has its
        /// document written to <c>OpenCAD2D\ole\&lt;handle&gt;-&lt;hash&gt;-&lt;document&gt;.xlsx</c> (or .docx, .pptx, .xls, .doc, .ppt) in the temporary folder,
        /// with no mark of the web on it, as AutoCAD's copy has none, and that file opened; a link opens the file it names where that is a
        /// document (Office, text, PDF, a drawing, a picture) and not a program; where the system cannot open the file the command says
        /// so, and where no window is there to open it the command says the path. A static picture has no application ("A static picture has
        /// no application to open it."), and an object that is no document of Excel, Word or PowerPoint cannot be taken out.
        /// Where the window opened the file of an object embedded, the file is followed (<see cref="CadOleWatch"/>): what the
        /// application saves in it is put back into the object, one undo step, the picture the frame draws left as it was.
        /// </summary>
        private static IEnumerable<CadPrompt> OleOpen(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf("Select OLE objects", e => e is DxfOle2Frame))
            {
                yield return prompt;
            }

            List<DxfOle2Frame> frames = OleFramesSelected(c);

            if (frames.Count == 0)
            {
                c.Write("No OLE object was selected.");
                yield break;
            }

            DxfOle2Frame frame = frames[0];

            if (frames.Count > 1)
            {
                c.Write(
                    frames.Count.ToString(CultureInfo.InvariantCulture)
                        + " OLE objects are selected: the first, "
                        + frame.Handle
                        + ", is opened."
                );
            }

            string file = CadOleFrames.DocumentOf(frame, c.Document.OleToken, out bool embedded, out string why);

            if (file == null)
            {
                c.Write(why);
                yield break;
            }

            CadUiRequestEventArgs asked = c.Session.Ask("OPENDOCUMENT", c.Document, file);

            if (asked.Handled && asked.Answer != null)
            {
                c.Write("The file " + file + " could not be opened.");
            }
            else if (asked.Handled)
            {
                // The file the window opened is followed, so that what the application saves in it is put back into the drawing.
                if (embedded)
                {
                    c.Document.OleWatch.Watch(frame.Handle, file, c.Session);
                }

                c.Write(
                    "Opening "
                        + file
                        + (
                            embedded
                                ? ". What is saved there is put back into the drawing, its picture as it was."
                                : "."
                        )
                );
            }
            else
            {
                c.Write(
                    (
                        embedded
                            ? "The document of the OLE object " + frame.Handle + " is written to "
                            : "The OLE object is linked to "
                    )
                        + file
                        + "."
                );
            }
        }

        /// <summary>
        /// OLERESET, the Reset of the OLE menu: "Select OLE objects:", then each frame among them put back to its size at 100
        /// percent, which the drawing keeps beside the frame (the width and height it had when it was pasted, the library's
        /// <c>ScaleWidth</c> and <c>ScaleHeight</c> of 100), its upper left corner kept, one undo step; "2 OLE objects reset."
        /// counts the frames put back. A frame whose record keeps no such size is as large as it was at 100 percent, and is
        /// counted. The picture is not turned: the frame is kept upright.
        /// </summary>
        private static IEnumerable<CadPrompt> OleReset(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf("Select OLE objects", e => e is DxfOle2Frame))
            {
                yield return prompt;
            }

            List<DxfOle2Frame> frames = OleFramesSelected(c);

            if (frames.Count == 0)
            {
                c.Write("No OLE object was selected.");
                yield break;
            }

            var planned = frames.Select(f => new CadEditRecord(CadEditRecordKind.Reshaped, f.Handle, "Size")).ToList();
            int reset = 0;

            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (DxfOle2Frame frame in frames)
                {
                    DxfRectangle3d was = default;

                    try
                    {
                        was = frame.Position3d;
                        frame.ScaleWidth = 100.0;
                        frame.ScaleHeight = 100.0;
                        reset++;
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                    {
                        // A frame with no corners or no size to scale is left as it was, not half reset: counted only when both are set.
                        try
                        {
                            frame.Position3d = was;
                        }
                        catch (Exception back) when (back is InvalidOperationException || back is ArgumentException)
                        {
                            // Nothing was changed to put back.
                        }
                    }
                }
            });

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            c.Write(
                reset.ToString(CultureInfo.InvariantCulture)
                    + (reset == 1 ? " OLE object reset." : " OLE objects reset.")
            );
        }

        /// <summary>The OLE frames among the objects selected, in the order of their handles.</summary>
        private static List<DxfOle2Frame> OleFramesSelected(CadCommandContext c) =>
            c
                .Selected.Select(h => c.Document.FindEntity(h))
                .OfType<DxfOle2Frame>()
                .OrderBy(f => f.Handle, StringComparer.OrdinalIgnoreCase)
                .ToList();

        /// <summary>
        /// INSERTOBJ (IO): the window's Open dialog for a bitmap or a PNG, titled Insert Object; with FILEDIA 0, or with no window
        /// to show it, "Enter name of picture file to insert:". The file becomes a static OLE picture at its natural size at
        /// the upper left of the view, one undo step. A file not there is answered "Can't find file."; one that is no .bmp or
        /// .png, or no picture, is refused with the reason, nothing inserted.
        /// </summary>
        private static IEnumerable<CadPrompt> InsertObject(CadCommandContext c)
        {
            var job = new CadExportJob("Insert Object", new[] { PictureType }, PictureType, null) { Opens = true };
            string file;

            if (c.Session.FileDialogs && c.Session.Request("INSERTOBJ", c.Document, job))
            {
                if (job.FileName == null)
                {
                    yield break;
                }

                file = job.FileName;
            }
            else
            {
                yield return CadPrompt.ForString("Enter name of picture file to insert");

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                {
                    yield break;
                }

                file = c.Input.Text.Trim().Trim('"');
            }

            if (!IsUsablePathText(file))
            {
                c.Write("Can't find file.");
                yield break;
            }

            bool there = FileThere(c, file);

            if (!there)
            {
                string inFolder = CadDataSource.Resolve(file, c.Document.DrawingFolder);

                if (inFolder != null && FileThere(c, inFolder))
                {
                    file = inFolder;
                    there = true;
                }
            }

            if (!there)
            {
                c.Write("Can't find file.");
                yield break;
            }

            string extension;

            try
            {
                extension = Path.GetExtension(file);
            }
            catch (ArgumentException)
            {
                c.Write("Can't find file.");
                yield break;
            }

            if (
                !string.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
            )
            {
                c.Write(
                    (extension.Length == 0 ? "A file of no type" : extension.ToUpperInvariant() + " files")
                        + " cannot be inserted by the presenter, which takes a bitmap or a PNG picture: nothing was inserted."
                );
                yield break;
            }

            byte[] bytes;

            try
            {
                bytes = File.ReadAllBytes(file);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                c.Write("The file cannot be read: " + exception.Message);
                yield break;
            }

            CadOleFrames.TryInsert(c, bytes);
        }
    }
}
