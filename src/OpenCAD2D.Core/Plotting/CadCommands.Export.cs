using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// EXPORT and -EXPORT, as AutoCAD 2021's. EXPORT asks the file by the window's Export Data dialog, of the types AutoCAD's
    /// help lists for it (<see cref="CadExportJob.ExportFileTypes"/>), and writes Bitmap through BMPOUT's image, Metafile as WMFOUT,
    /// Encapsulated PS as PSOUT, Block as -WBLOCK and DXX Extract as ATTEXT's DXF extract (Lithography asks for solids, as STLOUT); the other
    /// types have no writer here and are refused. -EXPORT asks AutoCAD's prompts, word for word as AutoCAD 2021's console
    /// writes them, and writes its Pdf through the PDF writer of -PLOT; Dwf and dwfX are refused.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string WritersNote = CadTexts.Get("cmd.export.pngout-jpgout-and-bmpout-write-images");

        private static readonly string EmptyExportArea = CadTexts.Get("cmd.export.nothing-to-export-the-plot-area");

        private static readonly string InvalidWindowArea = CadTexts.Get("cmd.export.invalid-window-area");

        private static readonly string InvalidWindowSpecification = CadTexts.Get("cmd.common.invalid-window");

        internal static void AddExportTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("EXPORT", Export));
            registry.Add(new CadCommand("-EXPORT", ExportTyped));
            registry.AddVariable(
                CadSystemVariable.Whole("EXPORTEPLOTFORMAT", false, 0, 3, ReadExportPlotFormat, (c, v) =>
                    c.Session.Remembered["exporteplotformat"] = v
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "EXPORTMODELSPACE",
                    true,
                    0,
                    2,
                    s => ReadExportAreaVariable(s.Document.Database, "EXPORTMODELSPACE", 2),
                    (c, s, v) => WriteDrawingIntVariable(s.Database, "EXPORTMODELSPACE", v, null),
                    "EXPORTMODELSPACE"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "EXPORTPAPERSPACE",
                    true,
                    0,
                    1,
                    s => ReadExportAreaVariable(s.Document.Database, "EXPORTPAPERSPACE", 1),
                    (c, s, v) => WriteDrawingIntVariable(s.Database, "EXPORTPAPERSPACE", v, null),
                    "EXPORTPAPERSPACE"
                )
            );
            AddVectorOutTo(registry);
        }

        /// <summary>
        /// EXPORT: the file and its type by the window's Export Data dialog or, with no window or FILEDIA 0, "Enter file
        /// name &lt;file&gt;:", the type then read from the name's extension, and the last type taken for a name of none. The
        /// type chosen is kept for the next EXPORT of the session, as AutoCAD keeps it. Bitmap goes on as BMPOUT does, with
        /// "Select objects or &lt;all objects and viewports&gt;:"; Metafile, Encapsulated PS, Block, DXX Extract and Lithography go on as <see cref="ExportGoingOn"/>
        /// says; any other type is refused, nothing written.
        /// </summary>
        private static IEnumerable<CadPrompt> Export(CadCommandContext c)
        {
            IReadOnlyList<string> types = CadExportJob.ExportFileTypes;
            int kept = (int)Kept(c.Session, "export.type", types.ToList().IndexOf(CadExportJob.Bitmap));
            string type = types[kept >= 0 && kept < types.Count ? kept : types.ToList().IndexOf(CadExportJob.Bitmap)];
            string offered = ImageFileName(c.Document, CadExportJob.ExtensionsOf(type)[0]);
            var job = new CadExportJob(CadTexts.Get("cmd.export.export-data"), types, type, offered);
            string file;

            if (c.Session.FileDialogs && c.Session.Request("EXPORT", c.Document, job))
            {
                if (job.FileName == null || !types.Contains(job.FileType))
                {
                    yield break;
                }

                file = job.FileName;
                type = job.FileType;
            }
            else
            {
                while (true)
                {
                    yield return CadPrompt.ForString(
                        CadTexts.Get("cmd.export.enter-file-name-extension-defines-export"),
                        offered
                    );
                    file =
                        c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0
                            ? c.Input.Text.Trim().Trim('"')
                            : offered;

                    if (IsValidOutFilePath(file))
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.invalid-file-name"));
                }

                if (!Path.IsPathRooted(file))
                {
                    file = Path.Combine(Path.GetDirectoryName(offered) ?? string.Empty, file);
                }

                // A name of a type's extension takes that type (the first listing it); any other has the last type's added.
                string extension = Path.GetExtension(file);
                string named = types.FirstOrDefault(t =>
                    CadExportJob.ExtensionsOf(t).Contains(extension, StringComparer.OrdinalIgnoreCase)
                );

                if (named != null)
                {
                    type = named;
                }
                else
                {
                    file += CadExportJob.ExtensionsOf(type)[0];
                }
            }

            c.Session.Remembered["export.type"] = types.ToList().IndexOf(type);

            if (type != CadExportJob.Bitmap)
            {
                IEnumerable<CadPrompt> goingOn = ExportGoingOn(c, type, file);

                if (goingOn == null)
                {
                    c.Write(CadTexts.Format("cmd.export.has-no-writer-in-the-presenter", type, WritersNote));
                    yield break;
                }

                foreach (CadPrompt prompt in goingOn)
                {
                    yield return prompt;
                }

                yield break;
            }

            if (!file.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
            {
                file += ".bmp";
            }

            CadImageJob image = ImageJob(c, CadImageFormat.Bmp);
            image.FileName = file;

            foreach (CadPrompt prompt in WriteImage(c, "EXPORT", image))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// What EXPORT asks after its file for a type other than Bitmap, as AutoCAD runs the command that writes it: Metafile
        /// as WMFOUT ("Select objects:"), Encapsulated PS as PSOUT (what to plot, the units, the scale, the size), Block as
        /// -WBLOCK ("Enter name of existing block or [= (block=output file)/* (whole drawing)] &lt;define new drawing&gt;:"),
        /// DXX Extract as ATTEXT's DXF extract ("Select objects:", the blocks selected that have attributes) and Lithography
        /// as STLOUT, which no 2D object satisfies. The file's extension is the type's where it has another. Null for a type
        /// the presenter has no writer for (3D DWF, 3D DWFx, ACIS, IGES, V7 DGN, V8 DGN).
        /// </summary>
        private static IEnumerable<CadPrompt> ExportGoingOn(CadCommandContext c, string type, string file)
        {
            if (!CadExportJob.ExtensionsOf(type).Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            {
                file += CadExportJob.ExtensionsOf(type)[0];
            }

            switch (type)
            {
                case CadExportJob.Metafile:
                    return WriteMetafile(c, file);
                case CadExportJob.PostScript:
                    return PostScriptQuestions(c, file);
                case CadExportJob.Block:
                    return WriteBlockSource(c, new CadWriteBlockRequest(c.Document) { FileName = file });
                case CadExportJob.DxxExtract:
                    return ExtractToDxx(c, file);
                case CadExportJob.Lithography:
                    return StlOut(c, file);
                default:
                    return null;
            }
        }

        /// <summary>"Select objects:", then the blocks selected that have attributes written to the file as a DXX extract, as ATTEXT's Dxf writes it; nothing selected writes nothing.</summary>
        private static IEnumerable<CadPrompt> ExtractToDxx(CadCommandContext c, string file)
        {
            yield return CadPrompt.ForSelection();

            if (c.Input.Handles == null || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            WriteAttributeExtract(c, true, false, c.Input.Handles, null, file);
        }

        /// <summary>
        /// -EXPORT, as AutoCAD 2021's console asks it: "Enter file format [Dwf/dwfX/Pdf] &lt;dwfX&gt;", its default the
        /// format last answered (as AutoCAD keeps EXPORTEPLOTFORMAT, whose first value is dwfX); "Enter plot area
        /// [Display/Extents/Window] &lt;Display&gt;:" on the Model tab (kept in the drawing's AcDbVariableDictionary as
        /// EXPORTMODELSPACE), "[Current layout/All layouts] &lt;Current Layout&gt;:" on a layout (kept in the drawing as
        /// EXPORTPAPERSPACE);
        /// for Model and Current layout, "Detailed plot configuration? [Yes/No] &lt;No&gt;:", Yes asking the paper size, its
        /// units, the orientation, the scale, the plot styles and the lineweights in -PLOT's words (All layouts skips
        /// Detailed and goes straight to the file); then the file, by the window's Save As PDF dialog or
        /// "Enter file name &lt;file&gt;:", and the PDF written by -PLOT's writer. Dwf and dwfX are refused; All layouts
        /// writes a page for each layout by its own page setup.
        /// </summary>
        private static IEnumerable<CadPrompt> ExportTyped(CadCommandContext c)
        {
            string[] formats = { "Dwf", "dwfX", "Pdf" };

            // EXPORTEPLOTFORMAT: 0 PDF, 1 DWF, 2 DWFx (3 falls back to DWFx), as AutoCAD 2021 numbers it; 2 until set.
            int kept = ReadExportPlotFormat(c.Session);
            string format =
                kept == 0 ? "Pdf"
                : kept == 1 ? "Dwf"
                : "dwfX";
            yield return CadPrompt
                .ForKeyword(CadTexts.Get("cmd.export.enter-file-format"), formats, format)
                .WithoutColon();

            if (!c.Input.IsNone)
            {
                format =
                    c.Input.Is("Pdf") ? "Pdf"
                    : c.Input.Is("Dwf") ? "Dwf"
                    : "dwfX";
            }

            c.Session.Remembered["exporteplotformat"] =
                format == "Pdf" ? 0.0
                : format == "Dwf" ? 1.0
                : 2.0;

            if (format != "Pdf")
            {
                c.Write(
                    CadTexts.Format("cmd.export.files-have-no-writer-answer-pdf", format == "Dwf" ? "DWF" : "DWFx")
                );
                yield break;
            }

            foreach (CadPrompt prompt in ExportPdf(c, "-EXPORT"))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// The questions of a PDF export on the command line, -EXPORT's after its format and EXPORTPDF's with FILEDIA 0: the plot
        /// area, the detailed configuration (skipped for All layouts, as AutoCAD 2021 skips it), then the file and the writing.
        /// <paramref name="request"/> is the name the window is asked the file's dialog by. All layouts writes one PDF of a page
        /// for each layout, in the order of the tabs, each by its own page setup; the file offered is the drawing's name and
        /// the current layout's, plan-level2-Layout1.pdf.
        /// </summary>
        private static IEnumerable<CadPrompt> ExportPdf(CadCommandContext c, string request)
        {
            // The layout shown, even with a viewport worked in (WorkingSpace is then Model): its page, its options, the canvas's view of it.
            CadSpace space = c.Document.CurrentSpace;
            CadPlotSettings settings = CadPlotSettings.Read(c.Document, space);
            settings.UseDevice(CadPlotSettings.PdfDevice);
            WithOutputOptions(c, settings);
            bool all = false;

            if (space.IsModel)
            {
                // EXPORTMODELSPACE: 0 Display, 1 Extents, 2 Window, kept in the drawing's AcDbVariableDictionary (0 until set).
                int keptArea = ReadExportAreaVariable(c.Document.Database, "EXPORTMODELSPACE", 2);
                string defaultArea =
                    keptArea == 1 ? "Extents"
                    : keptArea == 2 ? "Window"
                    : "Display";
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.export.enter-plot-area"),
                    new[] { "Display", "Extents", "Window" },
                    defaultArea
                );
                settings.Area =
                    c.Input.IsNone
                        ? (
                            keptArea == 1 ? CadPlotArea.Extents
                            : keptArea == 2 ? CadPlotArea.Window
                            : CadPlotArea.Display
                        )
                    : c.Input.Is("Extents") ? CadPlotArea.Extents
                    : c.Input.Is("Window") ? CadPlotArea.Window
                    : CadPlotArea.Display;
                int nextArea =
                    settings.Area == CadPlotArea.Extents ? 1
                    : settings.Area == CadPlotArea.Window ? 2
                    : 0;
                WriteDictionaryVariableStep(
                    c,
                    "EXPORTMODELSPACE",
                    keptArea.ToString(CultureInfo.InvariantCulture),
                    nextArea.ToString(CultureInfo.InvariantCulture)
                );

                if (settings.Area == CadPlotArea.Window)
                {
                    DisplayBox earlier = RememberedExportWindow(c.Session, settings);
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 first = c.Input.Point;
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 second = c.Input.Point;
                    var picked = new DisplayBox(
                        Math.Min(first.X, second.X),
                        Math.Min(first.Y, second.Y),
                        Math.Max(first.X, second.X),
                        Math.Max(first.Y, second.Y)
                    );

                    if (CadPlotSettings.IsValidWindow(picked))
                    {
                        settings.Window = picked;
                        RememberExportWindow(c.Session, picked);
                    }
                    else if (!earlier.IsEmpty)
                    {
                        // AutoCAD 2021: once a valid window exists (from an earlier -EXPORT Window in this session or
                        // Model's saved PlotWindowArea), an invalid window prints "Invalid window specification.",
                        // continues through Detailed and file name, and plots the earlier valid window.
                        c.Write(InvalidWindowSpecification);
                        settings.Window = earlier;
                    }
                    else
                    {
                        // AutoCAD 2021: (0,0)-(0,0) with no earlier valid window ends -EXPORT straight after the second
                        // corner with no message; any other invalid window (including (20,20)-(20,20) and sub-1e-6
                        // windows) continues and prints "Invalid Window Area".
                        if (first.X == 0.0 && first.Y == 0.0 && second.X == 0.0 && second.Y == 0.0)
                        {
                            yield break;
                        }

                        settings.Window = picked;
                    }
                }
            }
            else
            {
                // EXPORTPAPERSPACE: 0 Current Layout, 1 All layouts, kept in the drawing's AcDbVariableDictionary (0 until set).
                int keptPaper = ReadExportAreaVariable(c.Document.Database, "EXPORTPAPERSPACE", 1);
                bool keptAll = keptPaper == 1;
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.export.enter-plot-area"),
                    new[] { "Current layout", "All layouts" },
                    keptAll ? "All layouts" : "Current Layout"
                );

                all = c.Input.IsNone ? keptAll : c.Input.Is("All layouts");
                WriteDictionaryVariableStep(
                    c,
                    "EXPORTPAPERSPACE",
                    keptPaper.ToString(CultureInfo.InvariantCulture),
                    (all ? 1 : 0).ToString(CultureInfo.InvariantCulture)
                );
            }

            bool detailed = false;

            if (!all)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.export.detailed-plot-configuration"),
                    PlotYesNo,
                    "No"
                );
                detailed = c.Input.Is("Yes");
            }

            if (detailed)
            {
                if (!space.IsModel)
                {
                    settings.Area = CadPlotArea.Layout;
                }

                foreach (CadPrompt prompt in PlotPaperSize(c, settings))
                {
                    yield return prompt;
                }

                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.export.enter-paper-units"),
                    new[] { "Inches", "Millimeters" },
                    "Millimeters"
                );
                bool inches = c.Input.Is("Inches");
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.export.enter-drawing-orientation"),
                    new[] { "Portrait", "Landscape" },
                    settings.Landscape ? "Landscape" : "Portrait"
                );
                settings.Landscape = c.Input.IsNone ? settings.Landscape : c.Input.Is("Landscape");

                foreach (
                    CadPrompt prompt in PlotScale(c, settings, inches ? 25.4 : 1.0, inches ? "Inches" : "Millimeters")
                )
                {
                    yield return prompt;
                }

                foreach (CadPrompt prompt in PlotStyles(c, settings))
                {
                    yield return prompt;
                }
            }

            string offered = PlotFileName(c.Document, space);
            var job = new CadExportJob(
                CadTexts.Get("cmd.export.save-as-pdf"),
                new[] { CadExportJob.Pdf },
                CadExportJob.Pdf,
                offered
            );
            string file;

            if (c.Session.FileDialogs && c.Session.Request(request, c.Document, job))
            {
                if (job.FileName == null)
                {
                    yield break;
                }

                file = job.FileName;
            }
            else
            {
                while (true)
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.common.enter-file-name"), offered);
                    file =
                        c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0
                            ? c.Input.Text.Trim().Trim('"')
                            : offered;

                    if (IsValidOutFilePath(file))
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.invalid-file-name"));
                }

                if (!Path.IsPathRooted(file))
                {
                    file = Path.Combine(Path.GetDirectoryName(offered) ?? string.Empty, file);
                }

                string pdfTarget = file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? file : file + ".pdf";
                var replace = new Ref<bool>();

                foreach (CadPrompt prompt in AskToReplace(c, pdfTarget, false, false, replace))
                {
                    yield return prompt;
                }

                if (!replace.Value)
                {
                    yield break;
                }
            }

            if (all)
            {
                ExportedPdfOfLayouts(c, null, file);
            }
            else
            {
                ExportedPdf(c, space, settings, file);
            }
        }

        /// <summary>
        /// The PDF of every layout handed to the window's writer as one file (<see cref="CadPlotBook"/>), a page each in the
        /// order of the tabs, each plotted by its page setup or by <paramref name="detailed"/> where it is given, and given its
        /// output options by <paramref name="output"/> (the plot stamp and PDFSHX alone where it is null); a layout whose sheet
        /// is empty is passed over. Gives the file written, null where none was.
        /// </summary>
        private static string ExportedPdfOfLayouts(
            CadCommandContext c,
            CadPlotSettings detailed,
            string file,
            Action<CadPlotSettings> output = null
        )
        {
            if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                file += ".pdf";
            }

            var pages = new List<CadPlotJob>();

            foreach (CadSpace layout in LayoutSpaces(c))
            {
                CadPlotSettings settings = detailed?.Clone() ?? CadPlotSettings.Read(c.Document, layout);
                settings.UseDevice(CadPlotSettings.PdfDevice);

                if (detailed != null)
                {
                    settings.Area = CadPlotArea.Layout;
                }
                else if (HasInvalidExportWindow(settings))
                {
                    c.Write(InvalidWindowArea);
                    return null;
                }

                if (output == null)
                {
                    WithOutputOptions(c, settings);
                }
                else
                {
                    output(settings);
                }

                DisplayBox display = DisplayOf(c, layout);

                if (!CadPlotPage.Compute(c.Document, layout, settings, display).IsEmpty)
                {
                    pages.Add(new CadPlotJob(layout, settings, display, file));
                }
            }

            if (pages.Count == 0)
            {
                c.Write(EmptyExportArea);
                return null;
            }

            var book = new CadPlotBook(pages, file);

            if (!c.Session.Request("-PLOT", c.Document, book))
            {
                c.Write(CadTexts.Get("cmd.export.exporting-a-pdf-needs-the-windows"));
                return null;
            }

            if (book.Failed)
            {
                return null;
            }

            c.Write(CadTexts.Format("cmd.export.plot-written-to", file));
            return file;
        }

        /// <summary>Whether the settings ask for a Window that fails <see cref="CadPlotSettings.HasValidWindow"/>.</summary>
        private static bool HasInvalidExportWindow(CadPlotSettings settings) =>
            settings.Area == CadPlotArea.Window && !settings.HasValidWindow;

        /// <summary>The earlier valid Model export window remembered in <paramref name="session"/>, else <paramref name="settings"/>'s saved window where valid, else empty.</summary>
        private static DisplayBox RememberedExportWindow(CadCommandSession session, CadPlotSettings settings)
        {
            if (
                session.Remembered.TryGetValue("export.window.minx", out double minX)
                && session.Remembered.TryGetValue("export.window.miny", out double minY)
                && session.Remembered.TryGetValue("export.window.maxx", out double maxX)
                && session.Remembered.TryGetValue("export.window.maxy", out double maxY)
            )
            {
                var kept = new DisplayBox(minX, minY, maxX, maxY);

                if (CadPlotSettings.IsValidWindow(kept))
                {
                    return kept;
                }
            }

            return settings.HasValidWindow ? settings.Window : DisplayBox.Empty;
        }

        private static void RememberExportWindow(CadCommandSession session, DisplayBox window)
        {
            session.Remembered["export.window.minx"] = window.MinX;
            session.Remembered["export.window.miny"] = window.MinY;
            session.Remembered["export.window.maxx"] = window.MaxX;
            session.Remembered["export.window.maxy"] = window.MaxY;
        }

        private static int ReadExportPlotFormat(CadCommandSession session)
        {
            int value = (int)Kept(session, "exporteplotformat", 2.0);
            return value >= 0 && value <= 3 ? value : 2;
        }

        // EXPORTMODELSPACE and EXPORTPAPERSPACE are read from the drawing whenever stored, even on a drawing that could
        // not write DICTIONARYVAR itself (0 when absent or out of range), as before this round.
        private static int ReadExportAreaVariable(DxfDatabase database, string name, int maxValue) =>
            int.TryParse(database.Variable(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            && value >= 0
            && value <= maxValue
                ? value
                : 0;

        internal static bool CanWriteDictionaryVariable(DxfDatabase database) =>
            database.NamedObjectsDictionary != null
            && (database.File.HasClass("DICTIONARYVAR") || database.File.ListsClasses());

        /// <summary>Reads an integer drawing variable from <c>AcDbVariableDictionary</c> (using <paramref name="defaultValue"/> when absent or out of range), falling back to <paramref name="fallback"/> on drawings without <c>DICTIONARYVAR</c>.</summary>
        internal static int ReadDrawingIntVariable(
            DxfDatabase database,
            string name,
            int defaultValue,
            int fallback,
            int least,
            int most
        )
        {
            if (CanWriteDictionaryVariable(database))
            {
                return
                    int.TryParse(
                        database.Variable(name),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int value
                    )
                    && value >= least
                    && value <= most
                    ? value
                    : defaultValue;
            }

            return fallback;
        }

        /// <summary>Writes an integer drawing variable into <c>AcDbVariableDictionary</c> where supported, or into the session/memory fallback on older versions.</summary>
        internal static void WriteDrawingIntVariable(
            DxfDatabase database,
            string name,
            int value,
            Action<int> setMemory
        )
        {
            if (CanWriteDictionaryVariable(database))
            {
                database.SetVariable(name, value.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                setMemory?.Invoke(value);
            }
        }

        /// <summary>Reads a real drawing variable from <c>AcDbVariableDictionary</c> (using <paramref name="defaultValue"/> when absent), falling back to <paramref name="fallback"/> on drawings without <c>DICTIONARYVAR</c>.</summary>
        internal static double ReadDrawingRealVariable(
            DxfDatabase database,
            string name,
            double defaultValue,
            double fallback
        )
        {
            if (CanWriteDictionaryVariable(database))
            {
                return
                    double.TryParse(
                        database.Variable(name),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double value
                    )
                    && !double.IsNaN(value)
                    && !double.IsInfinity(value)
                    ? value
                    : defaultValue;
            }

            return fallback;
        }

        /// <summary>Writes a real drawing variable into <c>AcDbVariableDictionary</c> where supported, or into the session/memory fallback on older versions.</summary>
        internal static void WriteDrawingRealVariable(
            DxfDatabase database,
            string name,
            double value,
            Action<double> setMemory
        )
        {
            if (CanWriteDictionaryVariable(database))
            {
                database.SetVariable(name, (value + 0.0).ToString("R", CultureInfo.InvariantCulture));
            }
            else
            {
                setMemory?.Invoke(value);
            }
        }

        /// <summary>Reads a layer-override variable (DIMLAYER, HPLAYER, TEXTLAYER) from <c>AcDbVariableDictionary</c>, returning null for "." or absent; falls back to in-memory storage on drawings without <c>DICTIONARYVAR</c>.</summary>
        internal static string ReadDrawingLayerVariable(DxfDatabase database, string name, string fallback)
        {
            if (CanWriteDictionaryVariable(database))
            {
                string stored = database.Variable(name);
                return string.IsNullOrEmpty(stored) || stored == "." ? null : stored;
            }

            return fallback;
        }

        /// <summary>
        /// Writes a real drawing variable as <see cref="WriteDrawingRealVariable"/> does, but as part of the undo step of the command
        /// running (which the drawing is marked modified by, and U takes back), as AutoCAD 2021 keeps REVCLOUD's arc length after Esc.
        /// </summary>
        internal static void WriteDrawingRealVariableStep(
            CadCommandContext c,
            string name,
            double value,
            Action<double> setMemory
        )
        {
            if (!CanWriteDictionaryVariable(c.Database))
            {
                setMemory?.Invoke(value);
                return;
            }

            WriteDictionaryVariableStep(
                c,
                name,
                c.Database.Variable(name) ?? ".",
                (value + 0.0).ToString("R", CultureInfo.InvariantCulture)
            );
        }

        /// <summary>
        /// Writes a drawing variable into <c>AcDbVariableDictionary</c> inside the command's undo step when its text changes,
        /// matching AutoCAD 2021 (DBMOD bit 4 and U reverting). Skips quietly when unchanged or when the drawing cannot hold a
        /// <c>DICTIONARYVAR</c>.
        /// </summary>
        internal static void WriteDictionaryVariableStep(
            CadCommandContext c,
            string name,
            string oldText,
            string newText
        )
        {
            if (string.Equals(oldText, newText, StringComparison.Ordinal) || !CanWriteDictionaryVariable(c.Database))
            {
                return;
            }

            c.Apply(new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, name, oldText, newText) }, s =>
                s.Database.SetVariable(name, newText)
            );
        }

        /// <summary>
        /// The PDF of a plot handed to the window's writer, and what became of it said on the command line. Gives the file
        /// written, null where none was.
        /// </summary>
        private static string ExportedPdf(CadCommandContext c, CadSpace space, CadPlotSettings settings, string file)
        {
            if (HasInvalidExportWindow(settings))
            {
                c.Write(InvalidWindowArea);
                return null;
            }

            if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                file += ".pdf";
            }

            DisplayBox display = DisplayOf(c, space);
            CadPlotPage page = CadPlotPage.Compute(c.Document, space, settings, display);

            if (page.IsEmpty)
            {
                c.Write(EmptyExportArea);
                return null;
            }

            var exportJob = new CadPlotJob(space, settings, display, file);

            if (!c.Session.Request("-PLOT", c.Document, exportJob))
            {
                c.Write(CadTexts.Get("cmd.export.exporting-a-pdf-needs-the-windows"));
                return null;
            }

            if (exportJob.Failed)
            {
                return null;
            }

            c.Write(CadTexts.Format("cmd.export.plot-written-to", file));
            return file;
        }
    }
}
