using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The drawing NEW starts from: the presenter's own metric template, made in code with the settings of AutoCAD's
    /// acadiso.dwt (not its file). A drawing of R2013 in millimetres, its linear units decimal to four places and its angles
    /// decimal degrees to none, its limits an A3 sheet of 420 by 297, its text 2.5 high, its points dots, its Layout1 an A3
    /// sheet in millimetres and its Model plotting fitted to it (<see cref="UseMillimetreSheet"/>), and its dimensions drawn in ISO-25: arrowheads and text 2.5,
    /// the text above the line, two decimal places and a decimal comma.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every variable the template sets is written into the header, those the library would read the same where the header
    /// gives none among them, so that AutoCAD, which reads a variable the header leaves out as its own imperial drawing has it
    /// (MEASUREMENT 0, DIMSTYLE Standard, DIMASZ 0.18), opens the drawing as metric too.
    /// </para>
    /// <para>
    /// The tables are layer 0, the linetypes ByBlock, ByLayer and Continuous, the text styles Standard (Arial, as
    /// acadiso.dwt of AutoCAD 2021 has it) and Annotative (Arial too), and the dimension styles Standard, ISO-25 and
    /// Annotative (ISO-25 with DIMSCALE 0, annotative). AutoCAD adds Defpoints with the first dimension. The multileader
    /// styles Standard (current) and Annotative and the table style Standard, which acadiso.dwt holds, are made here, so that
    /// CMLEADERSTYLE and CTABLESTYLE can be set to them in a new drawing and a LISP routine finds them in the drawing's
    /// dictionaries. -PURGE All on the drawing deletes the three Annotative styles and the dimension style Standard, as
    /// AutoCAD 2021 does.
    /// </para>
    /// </remarks>
    public static class CadTemplate
    {
        /// <summary>The name of the dimension style the template makes current.</summary>
        public const string DimensionStyle = "ISO-25";

        /// <summary>
        /// Makes a new drawing of the metric template: R2013 (AC1027), every setting of <see cref="CadTemplate"/> in its header
        /// and tables, nothing drawn.
        /// </summary>
        /// <returns>The drawing.</returns>
        public static DxfDatabase CreateMetric()
        {
            var database = new DxfDatabase("AC1027");

            // The units, limits, text height and point style of acadiso.dwt.
            Pin(database, "$MEASUREMENT", 70, "1");
            Pin(database, "$INSUNITS", 70, "4");
            Pin(database, "$LUNITS", 70, "2");
            Pin(database, "$LUPREC", 70, "4");
            Pin(database, "$AUNITS", 70, "0");
            Pin(database, "$AUPREC", 70, "0");
            Pin(database, "$LTSCALE", 40, 1.0);
            Pin(database, "$PDMODE", 70, "0");
            Pin(database, "$PDSIZE", 40, 0.0);
            Pin(database, "$TEXTSIZE", 40, 2.5);
            PinMetricDefaults(database);
            Pin(database, "$TEXTSTYLE", 7, "Standard");
            Pin(database, "$CELTYPE", 6, "ByLayer");
            Pin(database, "$CLAYER", 8, "0");

            database.TextStyleTable["Standard"].FileName = "arial.ttf";

            var annotative = new DxfTextStyleTableRecord { Name = "Annotative", FileName = "arial.ttf" };
            database.TextStyleTable.Add(annotative);
            annotative.Annotative = DxfAnnotativeStates.True;

            // ISO-25, current and written into the header where it differs from AutoCAD's own style (acad.dwt), comes with the
            // library's new drawing, as acadiso.dwt has it.
            Pin(database, "$DIMTXSTY", 7, "Standard");
            Pin(database, "$DIMSTYLE", 2, DimensionStyle);
            database.XclipFrame = 2;
            database.CenterExe = 3.5;
            UseMillimetreSheet(database);
            CadAnnotationScale.EnsureList(database);
            return WithStandardStyles(database);
        }

        /// <summary>
        /// Sets up the layouts of a drawing: a sheet of ISO A3 on its side, 420 by 297 millimetres with margins of 5 at the sides
        /// and 17 above and below (<see cref="CadPaper.Default"/>, the presenter's own choice of sheet), the paper in millimetres,
        /// and a layout as the plot area. Model gets the same sheet, and plots as the Model of AutoCAD's acadiso.dwt does (whose
        /// own sheet is another): the display scaled to fit, with lineweights and plot styles plotted. A room 4000 by 3000 millimetres
        /// plots at 0.0877 (263 for 3000) rather than at 25.4 millimetres to the unit. The library's new drawing leaves a
        /// layout with the paper in inches and no sheet (0 by 0), which reads as 25.4 millimetres to the unit and has nothing
        /// to plot on. The names of the layouts are left alone; so is a drawing read from a file, which is not given to this
        /// method.
        /// </summary>
        /// <param name="database">The drawing, a new one.</param>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static void UseMillimetreSheet(DxfDatabase database)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            // The sheet is the one a plot has when nothing else is given, ISO A3 with margins of 5 at the sides and 17 above and
            // below, so that a layout set up here plots as a space that has no sheet is fitted to (CadPaper.Default).
            CadPaper paper = CadPaper.Default;

            foreach (DxfLayout layout in database.Layouts)
            {
                layout.CanonicalMediaName = paper.CanonicalName;
                layout.PlotPaperMargins = new DxfExtents2d(
                    new GeoPoint2(paper.MarginLeft, paper.MarginBottom),
                    new GeoPoint2(paper.MarginRight, paper.MarginTop)
                );
                layout.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;

                if (layout.ModelType)
                {
                    // As the Model of acadiso.dwt: the display scaled to fit (group 74 of 0, 75 of 0, 70 with flags 16, 32 and 128).
                    layout.PlotType = DxfPlotType.Display;
                    layout.StdScaleType = DxfStdScaleType.ScaleToFit;
                    layout.UseStandardScale = true;
                    layout.PrintLineweights = true;
                    layout.PlotPlotStyles = true;
                }
                else
                {
                    layout.PlotType = DxfPlotType.Layout;
                    CadLimits.SyncPrimaryPaperLimits(database, layout);
                }
            }
        }

        /// <summary>
        /// Makes a new drawing of the presenter's own imperial template, as AutoCAD's "Open with no Template - Imperial" starts
        /// one (the settings of acad.dwt, not its file): R2013 in inches, MEASUREMENT 0, its limits a sheet of 12 by 9, its text
        /// 0.2 high, and its dimensions drawn in Standard, arrowheads and text 0.18, four decimal places and a decimal point.
        /// The layer 0, the linetypes, the text styles Standard and Annotative are those of <see cref="CreateMetric"/>; the
        /// dimension styles are Standard and Annotative (Standard with DIMSCALE 0, annotative), with no ISO-25, as acad.dwt has
        /// them.
        /// </summary>
        /// <returns>The drawing.</returns>
        public static DxfDatabase CreateImperial()
        {
            var database = new DxfDatabase("AC1027");
            Pin(database, "$MEASUREMENT", 70, "0");
            Pin(database, "$INSUNITS", 70, "1");
            Pin(database, "$LUNITS", 70, "2");
            Pin(database, "$LUPREC", 70, "4");
            Pin(database, "$AUNITS", 70, "0");
            Pin(database, "$AUPREC", 70, "0");
            Pin(database, "$LTSCALE", 40, 1.0);
            Pin(database, "$PDMODE", 70, "0");
            Pin(database, "$PDSIZE", 40, 0.0);
            Pin(database, "$TEXTSIZE", 40, 0.2);
            Pin(database, "$FILLETRAD", 40, 0.0);
            Pin(database, "$TRACEWID", 40, 0.05);
            database.SetHeader("$LIMMIN", new DxfTypedValue(10, "0.0"), new DxfTypedValue(20, "0.0"));
            database.SetHeader("$LIMMAX", new DxfTypedValue(10, "12.0"), new DxfTypedValue(20, "9.0"));
            CadLimits.SetPrimaryPaperLimits(database, new GeoPoint2(0.0, 0.0), new GeoPoint2(12.0, 9.0));
            Pin(database, "$TEXTSTYLE", 7, "Standard");
            Pin(database, "$CELTYPE", 6, "ByLayer");
            Pin(database, "$CLAYER", 8, "0");

            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            database.TextStyleTable["Standard"].PriorSize = 0.2;

            var annotative = new DxfTextStyleTableRecord { Name = "Annotative", FileName = "arial.ttf" };
            database.TextStyleTable.Add(annotative);
            annotative.Annotative = DxfAnnotativeStates.True;

            // The library's new drawing has ISO-25 current; AutoCAD's own Standard, current here, is written into the header.
            Pin(database, "$DIMTXSTY", 7, "Standard");
            database.SetDimstyleData(database.DimStyleTable["Standard"]);
            database.Dimstyle = "Standard";
            database.DimStyleTable["ISO-25"].Erase();
            database.XclipFrame = 2;
            database.Cmlscale = 1.0;
            database.Sketchinc = 0.1;

            if (database.ViewportTable.Has("*Active"))
            {
                DxfViewportTableRecord active = database.ViewportTable["*Active"];
                active.SnapIncrements = new GeoVector2(0.5, 0.5);
                active.GridIncrements = new GeoVector2(0.5, 0.5);
            }

            CadAnnotationScale.EnsureList(database);
            return WithStandardStyles(database);
        }

        /// <summary>
        /// The file name of the sample template that ships in the DrawingTemplates folder, written from <see cref="CreateSample"/>.
        /// </summary>
        public const string SampleFileName = "OpenCAD2D-mm.dwt";

        /// <summary>The description the sample template carries in its template section, the text Select Template shows under its name.</summary>
        public const string SampleDescription =
            "OpenCAD2D metric sample: millimetres, layers for a Tekla Structures detail, text styles in opencad2d and Arial, "
            + "the dimension style OpenCAD2D (text 2.5) and an A3 layout.";

        /// <summary>
        /// Makes the drawing of the sample template <c>OpenCAD2D-mm.dwt</c>, for a detail drawn at 1:1 in millimetres and
        /// printed on an A3 sheet: R2013, MEASUREMENT 1, INSUNITS 4 (millimetres), distances to two decimal places, limits of
        /// 42 000 by 29 700 (an A3 sheet at 1:100), LTSCALE and PSLTSCALE 1 (the dashes of the presenter's own linetypes are
        /// millimetres: CENTER has a dash of 31.75), and nothing drawn.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The layers (colours are AutoCAD's index, lineweights millimetres): 0; Axis red, CENTER, 0.18; Outline white,
        /// Continuous, 0.50; Thin 8, 0.18; Hidden 6, HIDDEN, 0.25; Dimension 3, 0.18; Text 2, 0.25; Hatch 9, 0.13; Rebar 4,
        /// 0.35; Title block white, 0.35; Viewport 8, not plotted; and Defpoints, white and not plotted. The linetypes are those
        /// of <see cref="CadLinetypeFile.BuiltIn"/> (OpenCAD2D.lin), nothing of Autodesk's.
        /// </para>
        /// <para>
        /// The text styles all draw in the presenter's own font or in Arial: Standard, Notes and Titles in opencad2d.shx, height
        /// 0, width factor 0.8; Arial in arial.ttf. The dimension style OpenCAD2D, current, has arrowheads closed and filled 2.5 long,
        /// text 2.5 in Standard above the line and aligned with it, extension lines 1.5 off the object and 1.5 past the line,
        /// no decimal places, millimetres (DIMLUNIT 2) and every colour and lineweight by layer; OpenCAD2D-Annotative is OpenCAD2D
        /// made annotative. The multileader style OpenCAD2D, current, has text and arrowheads 2.5 and Standard beside it, and the table style Standard is there. The layouts are
        /// Model and A3, both set up by <see cref="UseMillimetreSheet"/>: a sheet of 420 by 297 on its side in millimetres with 5 mm
        /// side and 17 mm top/bottom margins and no plotter, with Model plotting the display scaled to fit with lineweights and plot styles.
        /// </para>
        /// <para>
        /// AutoCAD's own ISO-25 dimension style and its Annotative text style are not kept: the sample holds what it lists.
        /// </para>
        /// </remarks>
        /// <returns>The drawing.</returns>
        public static DxfDatabase CreateSample()
        {
            var database = new DxfDatabase("AC1027");

            Pin(database, "$MEASUREMENT", 70, "1");
            Pin(database, "$INSUNITS", 70, "4");
            Pin(database, "$LUNITS", 70, "2");
            Pin(database, "$LUPREC", 70, "2");
            Pin(database, "$AUNITS", 70, "0");
            Pin(database, "$AUPREC", 70, "0");
            Pin(database, "$LTSCALE", 40, 1.0);
            Pin(database, "$PSLTSCALE", 70, "1");
            Pin(database, "$PDMODE", 70, "0");
            Pin(database, "$PDSIZE", 40, 0.0);
            Pin(database, "$TEXTSIZE", 40, 2.5);
            Pin(database, "$FILLETRAD", 40, 0.0);
            Pin(database, "$CMLSCALE", 40, 20.0);
            Pin(database, "$SKETCHINC", 40, 1.0);
            Pin(database, "$TRACEWID", 40, 1.0);
            database.SetHeader("$LIMMIN", new DxfTypedValue(10, "0.0"), new DxfTypedValue(20, "0.0"));
            database.SetHeader("$LIMMAX", new DxfTypedValue(10, "42000.0"), new DxfTypedValue(20, "29700.0"));
            Pin(database, "$TEXTSTYLE", 7, "Standard");
            Pin(database, "$CELTYPE", 6, "ByLayer");
            Pin(database, "$CLAYER", 8, "0");

            AddSampleTextStyles(database);
            AddSampleLayers(database);
            AddSampleDimensionStyles(database);
            AddSampleMultileaderStyles(database);
            SetUpSampleLayout(database);
            CadAnnotationScale.EnsureList(database);
            CadTableStyleEditor.EnsureStandard(database);
            MakeCellStyleMap(database);
            return database;
        }

        private static void AddSampleTextStyles(DxfDatabase database)
        {
            DxfTextStyleTable styles = database.TextStyleTable;

            styles["Standard"].FileName = CadFonts.BuiltInName + ".shx";
            styles["Standard"].XScale = 0.8;

            foreach (string name in new[] { "Notes", "Titles" })
            {
                styles.Add(
                    new DxfTextStyleTableRecord
                    {
                        Name = name,
                        FileName = CadFonts.BuiltInName + ".shx",
                        XScale = 0.8,
                    }
                );
            }

            var arial = new DxfTextStyleTableRecord { Name = "Arial", FileName = "arial.ttf" };
            styles.Add(arial);
            arial.Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
        }

        private static void AddSampleLayers(DxfDatabase database)
        {
            AddSampleLayer(database, "Axis", 1, "CENTER", 0.18, true);
            AddSampleLayer(database, "Outline", 7, null, 0.50, true);
            AddSampleLayer(database, "Thin", 8, null, 0.18, true);
            AddSampleLayer(database, "Hidden", 6, "HIDDEN", 0.25, true);
            AddSampleLayer(database, "Dimension", 3, null, 0.18, true);
            AddSampleLayer(database, "Text", 2, null, 0.25, true);
            AddSampleLayer(database, "Hatch", 9, null, 0.13, true);
            AddSampleLayer(database, "Rebar", 4, null, 0.35, true);
            AddSampleLayer(database, "Title block", 7, null, 0.35, true);
            AddSampleLayer(database, "Viewport", 8, null, 0.25, false);
            AddSampleLayer(database, "Defpoints", 7, null, 0.25, false);
        }

        private static void AddSampleLayer(
            DxfDatabase database,
            string name,
            short colorIndex,
            string linetype,
            double lineWeight,
            bool plot
        )
        {
            var record = new DxfLayerTableRecord
            {
                Name = name,
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, colorIndex),
                LineWeight = database.GetNearestLineWeight((int)Math.Round(lineWeight * 100.0)),
            };

            if (linetype != null)
            {
                record.LinetypeName = LinetypeOf(database, linetype);
            }

            database.LayerTable.Add(record);
            record.IsPlottable = plot;
        }

        // The linetype a layer of the sample names, loaded from the built-in set where the drawing lacks it; null for
        // Continuous, or for a name the built-in set does not have.
        private static string LinetypeOf(DxfDatabase database, string name)
        {
            if (database.LinetypeTable.Has(name))
            {
                return string.Equals(name, "Continuous", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : database.LinetypeTable[name].Name;
            }

            CadLinetypeDefinition own = CadLinetypeFile.BuiltIn.FirstOrDefault(l =>
                string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
            );

            if (own == null || own.Fault != null)
            {
                return null;
            }

            try
            {
                return CadLinetypes.Add(database, own).Name;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static void AddSampleDimensionStyles(DxfDatabase database)
        {
            DxfDimStyleTable styles = database.DimStyleTable;
            DxfDimStyleTableRecord sample = SampleDimensionStyle(database, "OpenCAD2D");
            DxfDimStyleTableRecord annotative = SampleDimensionStyle(database, "OpenCAD2D-Annotative");

            // Standard stays, as AutoCAD always has one, given the look of OpenCAD2D so that no style in the file is in inches.
            GiveSampleDimensionValues(database, styles["Standard"]);
            styles.Add(sample);
            styles.Add(annotative);
            annotative.Annotative = DxfAnnotativeStates.True;

            // OpenCAD2D is current, in the header too, as AutoCAD keeps the current style's variables there; ISO-25 of the library's new
            // drawing can go once it is not.
            database.SetDimstyleData(sample);
            database.Dimstyle = "OpenCAD2D";
            styles["ISO-25"].Erase();
        }

        private static DxfDimStyleTableRecord SampleDimensionStyle(DxfDatabase database, string name)
        {
            var style = new DxfDimStyleTableRecord { Name = name };
            GiveSampleDimensionValues(database, style);
            return style;
        }

        /// <summary>The look of the sample's dimension styles: AutoCAD's own values but for those the sample sets, which a drawing in millimetres wants.</summary>
        private static void GiveSampleDimensionValues(DxfDatabase database, DxfDimStyleTableRecord style)
        {
            style.Dimtxsty = database.TextStyleTable["Standard"];
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimexo = 1.5;
            style.Dimexe = 1.5;
            style.Dimgap = 0.625;
            style.Dimdli = 3.75;
            style.Dimcen = 2.5;
            style.Dimdec = 0;
            style.Dimlunit = 2;
            style.Dimdsep = '.';
            style.Dimscale = 1.0;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimclrd = DxfColor.ByLayer;
            style.Dimclre = DxfColor.ByLayer;
            style.Dimclrt = DxfColor.ByLayer;
            style.Dimlwd = DxfLineWeight.ByLayer;
            style.Dimlwe = DxfLineWeight.ByLayer;
        }

        private static void AddSampleMultileaderStyles(DxfDatabase database)
        {
            // The library's new drawing has no multileader styles; the dictionary is made, and Standard put in it as AutoCAD keeps it.
            database.NamedObjectsDictionary.SetAt("ACAD_MLEADERSTYLE", new DxfDBDictionary());
            DxfDBDictionary styles = database.MLeaderStyleDictionary;
            styles.SetAt("Standard", new DxfMLeaderStyle());
            styles.SetAt(
                "OpenCAD2D",
                new DxfMLeaderStyle
                {
                    TextHeight = 2.5,
                    ArrowSize = 2.5,
                    LandingGap = 0.625,
                    DoglegLength = 2.5,
                    TextStyle = database.TextStyleTable["Standard"],
                }
            );
            database.MLeaderstyle = "OpenCAD2D";
        }

        private static void SetUpSampleLayout(DxfDatabase database)
        {
            // Model and paper sheets match CreateMetric (ISO A3 in millimetres with 5 mm side and 17 mm top/bottom margins); Layout1 becomes A3.
            UseMillimetreSheet(database);
            database.Layouts[1].LayoutName = "A3";
        }

        /// <summary>The file types a template is chosen among, as the Select Template dialog lists them.</summary>
        public static readonly IReadOnlyList<string> Extensions = new[] { ".dwt", ".dwg", ".dxf" };

        /// <summary>
        /// Lists the templates of a folder and its subfolders: the .dwt, .dwg and .dxf files, in the order of the walk
        /// (<see cref="CadSupportWalk"/>): the folder's own files by name (letters of either case the same, then as written) and
        /// then by extension, then the files of its subfolders in the same way, each subfolder after the folder it is in. Of two
        /// files of one name (sheet.dwt in the folder and in a subfolder) the first is listed, so the one at the top wins;
        /// empty where the folder is not there.
        /// </summary>
        /// <param name="folder">The folder.</param>
        /// <returns>The full paths of the files.</returns>
        public static IReadOnlyList<string> FindIn(string folder)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                {
                    return Array.Empty<string>();
                }

                var found = new List<string>();

                foreach (string each in CadSupportWalk.Folders(folder))
                {
                    found.AddRange(
                        CadSupportWalk
                            .FilesOf(each, name =>
                                Extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)
                            )
                            .OrderBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase)
                            .ThenBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.Ordinal)
                            .ThenBy(f => Path.GetExtension(f).ToLowerInvariant(), StringComparer.Ordinal)
                    );
                }

                return CadSupportWalk.FirstOfEachName("templates", found);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>
        /// Reads the description of a template, the text AutoCAD's Template Options writes into a DWG's template section. A
        /// file that is no DWG (a DXF), one with no description, and one that cannot be read have none.
        /// </summary>
        /// <param name="file">The path of the template.</param>
        /// <returns>The description; empty where there is none.</returns>
        public static string DescriptionOf(string file)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(file) || !File.Exists(file) || !CadDrawingFile.IsDwg(file))
                {
                    return string.Empty;
                }

                return GeometryHelper.Dwg.DwgContainer.Read(File.ReadAllBytes(file)).TemplateDescription;
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                // A description shown beside a file in a list: a file that does not read has none, and the list goes on.
                GeometryHelperLog.Debug("CadTemplate: no description read from " + file + ": " + exception.Message);
                return string.Empty;
            }
        }

        /// <summary>
        /// Finds the file of a template named as typed: a bare name with no folder is looked for in the template folder and its
        /// subfolders first, then as typed; a name with a folder is looked for as typed, then relative to the template folder. A
        /// name without a drawing or template extension (<c>.dwt</c>, <c>.dwg</c>, <c>.dxf</c>) is tried with <c>.dwt</c> appended,
        /// as AutoCAD does.
        /// </summary>
        /// <param name="typed">The name or path.</param>
        /// <param name="folder">The template folder.</param>
        /// <returns>The full path of the file; null where there is none.</returns>
        public static string Find(string typed, string folder)
        {
            string name = (typed ?? string.Empty).Trim().Trim('"').Trim();

            if (name.Length == 0)
            {
                return null;
            }

            try
            {
                string extension = Path.GetExtension(name);
                string[] candidates =
                    Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ? new[] { name }
                    : string.IsNullOrEmpty(extension) ? new[] { name + ".dwt" }
                    : new[] { name, name + ".dwt" };
                bool rooted = Path.IsPathRooted(name);
                bool hasFolder = rooted || name.IndexOfAny(new[] { '\\', '/' }) >= 0;

                if (!hasFolder)
                {
                    if (!string.IsNullOrWhiteSpace(folder))
                    {
                        foreach (string candidate in candidates)
                        {
                            string inFolder = Path.Combine(folder, candidate);

                            if (File.Exists(inFolder))
                            {
                                return Path.GetFullPath(inFolder);
                            }
                        }

                        IReadOnlyList<string> inSubfolders = FindIn(folder);

                        foreach (string candidate in candidates)
                        {
                            string match = inSubfolders.FirstOrDefault(f =>
                                string.Equals(Path.GetFileName(f), candidate, StringComparison.OrdinalIgnoreCase)
                            );

                            if (match != null)
                            {
                                return match;
                            }
                        }
                    }

                    foreach (string candidate in candidates)
                    {
                        if (File.Exists(candidate))
                        {
                            return Path.GetFullPath(candidate);
                        }
                    }

                    return null;
                }

                foreach (string candidate in candidates)
                {
                    if (File.Exists(candidate))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }

                if (!rooted && !string.IsNullOrWhiteSpace(folder))
                {
                    foreach (string candidate in candidates)
                    {
                        string inFolder = Path.Combine(folder, candidate);

                        if (File.Exists(inFolder))
                        {
                            return Path.GetFullPath(inFolder);
                        }
                    }
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return null;
            }

            return null;
        }

        /// <summary>
        /// Writes into the header of a drawing the values acadiso.dwt has that the library reads otherwise where the header gives none
        /// (as AutoCAD reads a DXF without them): FILLETRAD 0, CMLSCALE 20, SKETCHINC 1, TRACEWID 1 and limits of 420 by 297.
        /// </summary>
        /// <param name="database">The drawing.</param>
        private static void PinMetricDefaults(DxfDatabase database)
        {
            Pin(database, "$FILLETRAD", 40, 0.0);
            Pin(database, "$CMLSCALE", 40, 20.0);
            Pin(database, "$SKETCHINC", 40, 1.0);
            Pin(database, "$TRACEWID", 40, 1.0);
            database.SetHeader("$LIMMIN", new DxfTypedValue(10, "0.0"), new DxfTypedValue(20, "0.0"));
            database.SetHeader("$LIMMAX", new DxfTypedValue(10, "420.0"), new DxfTypedValue(20, "297.0"));
        }

        /// <summary>
        /// Gives a new drawing the styles AutoCAD's acad.dwt and acadiso.dwt have besides those of the library's new drawing:
        /// Arial as the TrueType font of the text styles Standard and Annotative, the dimension style Annotative (the current
        /// style with DIMSCALE 0, made annotative), the multileader styles Standard (current) and Annotative (Standard made
        /// annotative) and the table style Standard, described "Standard" as the templates have it, in the units of the drawing
        /// (<see cref="CadMLeaderStyleEditor.MakeStandard(DxfDatabase, bool)"/> and
        /// <see cref="CadTableStyleEditor.EnsureStandard"/>); call it once the drawing's MEASUREMENT and current dimension style
        /// are set. MakeStandard replaces a style and makes it current while EnsureStandard only adds one where there is none;
        /// the drawing is new, so they act alike.
        /// </summary>
        /// <param name="database">The drawing, a new one.</param>
        /// <returns>The drawing, with the styles.</returns>
        private static DxfDatabase WithStandardStyles(DxfDatabase database)
        {
            foreach (string name in new[] { "Standard", "Annotative" })
            {
                database.TextStyleTable[name].Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            }

            AddAnnotativeDimensionStyle(database);
            CadMLeaderStyleEditor.MakeStandard(database, true);
            CadTableStyleEditor.EnsureStandard(database);
            CadTableStyleEditor.Find(database, "Standard").Description = "Standard";
            MakeCellStyleMap(database);

            // AutoCAD's drawings have these two from the start, and a routine's dictsearch looks for them before it adds to them.
            database.NamedObjectsDictionary.SetAt("ACAD_PLOTSETTINGS", new DxfDBDictionary());
            database.NamedObjectsDictionary.SetAt("ACAD_COLOR", new DxfDBDictionary());

            // The multiline style STANDARD and the three materials, as every drawing of AutoCAD's has them.
            var standard = new DxfMlineStyleSettings();

            if (standard.Elements.Count == 0)
            {
                standard.Elements.Add(new DxfMlineStyleElement(0.5, DxfColor.ByLayer, "BYLAYER"));
                standard.Elements.Add(new DxfMlineStyleElement(-0.5, DxfColor.ByLayer, "BYLAYER"));
            }

            database.AddMlineStyle("Standard", standard);
            CadLayerEditor.EnsureMaterialDictionary(database);
            return database;
        }

        /// <summary>
        /// Adds the dimension style Annotative of AutoCAD's templates: the variables of the current style with DIMSCALE 0, made
        /// annotative, with the jog height factor 1.5 (DIMJAG) and the tolerance alignment 0 (DIMTALN) in its extended data,
        /// which the templates' own style carries.
        /// </summary>
        private static void AddAnnotativeDimensionStyle(DxfDatabase database)
        {
            DxfDimStyleTableRecord style = database.GetDimstyleData();
            style.Name = "Annotative";
            style.Dimscale = 0.0;
            database.DimStyleTable.Add(style);
            style.Annotative = DxfAnnotativeStates.True;
            style.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD_DSTYLE_DIMJAG"),
                new DxfTypedValue(1070, "388"),
                new DxfTypedValue(1040, "1.5"),
                new DxfTypedValue(1001, "ACAD_DSTYLE_DIMTALN"),
                new DxfTypedValue(1070, "392"),
                new DxfTypedValue(1070, "0"),
            };
        }

        /// <summary>
        /// Gives the table style Standard of a new drawing the cell style map the library otherwise makes only on the copy it
        /// saves (an extension dictionary with ACAD_ROUNDTRIP_2008_TABLESTYLE_CELLSTYLEMAP, a CELLSTYLEMAP, the class and the
        /// ACDB_RECOMPOSE_DATA entry), so that the drawing holds it from the start and not from the saved state of its first
        /// edit on.
        /// </summary>
        private static void MakeCellStyleMap(DxfDatabase database) =>
            CadTableStyleEditor.Find(database, "Standard").MakeCellStyleMap();

        /// <summary>Writes a variable into the header, whether or not the library reads the same where it gives none.</summary>
        private static void Pin(DxfDatabase database, string name, int code, string value) =>
            database.SetHeader(name, new DxfTypedValue(code, value));

        private static void Pin(DxfDatabase database, string name, int code, double value) =>
            Pin(database, name, code, value.ToString("R", CultureInfo.InvariantCulture));
    }
}
