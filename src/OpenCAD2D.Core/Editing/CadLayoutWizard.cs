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
    /// <summary>The viewports the Create Layout wizard gives a layout.</summary>
    public enum CadWizardViewports
    {
        /// <summary>No viewport.</summary>
        None,

        /// <summary>One viewport.</summary>
        Single,

        /// <summary>Std. 3D Engineering Views: top at the upper left, south-east isometric at the upper right, front at the lower left and right at the lower right.</summary>
        EngineeringViews,

        /// <summary>Rows and columns of plan viewports.</summary>
        Array,
    }

    /// <summary>What the Create Layout wizard (LAYOUTWIZARD) makes a layout of: its name, plotter and sheet, a title block and the viewports.</summary>
    public sealed class CadLayoutSetup
    {
        /// <summary>Gets or sets the name of the new tab, one the drawing does not have.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the plotter: <see cref="CadPlotSettings.PdfDevice"/>, PNG, JPG or a printer of Windows.</summary>
        public string Device { get; set; } = CadPlotSettings.PdfDevice;

        /// <summary>Gets or sets the sheet; ISO A3 until set.</summary>
        public CadPaper Paper { get; set; } = CadPaper.Default;

        /// <summary>
        /// Gets or sets whether the layout's paper is in inches rather than millimetres; a sheet in pixels is in pixels. False
        /// until set; the wizard and the <c>layout_wizard</c> operation start an imperial drawing (MEASUREMENT 0) in inches.
        /// </summary>
        public bool Inches { get; set; }

        /// <summary>Gets or sets whether the sheet lies on its side.</summary>
        public bool Landscape { get; set; } = true;

        /// <summary>Gets or sets the DWG or DXF file of the title block; null or empty for none.</summary>
        public string TitleBlock { get; set; }

        /// <summary>Gets or sets whether the title block is attached as an external reference rather than inserted as a block.</summary>
        public bool TitleBlockAsXref { get; set; }

        /// <summary>Gets or sets which viewports the layout gets; one until set.</summary>
        public CadWizardViewports Viewports { get; set; } = CadWizardViewports.Single;

        /// <summary>Gets or sets the scale of the viewports: <c>fit</c> (Scaled to Fit) until set, or as <c>1:50</c> and <c>2:1</c>.</summary>
        public string Scale { get; set; } = "fit";

        /// <summary>Gets or sets the rows of an array, 1 or more.</summary>
        public int Rows { get; set; } = 2;

        /// <summary>Gets or sets the columns of an array, 1 or more.</summary>
        public int Columns { get; set; } = 2;

        /// <summary>Gets or sets the space between rows, in paper units, of an array and of the engineering views.</summary>
        public double RowSpacing { get; set; } = 5.0;

        /// <summary>Gets or sets the space between columns, in paper units.</summary>
        public double ColumnSpacing { get; set; } = 5.0;

        /// <summary>Gets or sets the rectangle of the sheet the viewports fill; null for the whole printable area.</summary>
        public DisplayBox? Area { get; set; }
    }

    /// <summary>What LAYOUTWIZARD hands the window: the setup the wizard edits, and what it was closed with.</summary>
    public sealed class CadLayoutWizardRequest
    {
        /// <summary>Makes the request of a drawing, the name offered as LAYOUT New offers it.</summary>
        /// <param name="document">The drawing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public CadLayoutWizardRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Setup = new CadLayoutSetup
            {
                Name = CadLayoutWizard.OfferedName(document),
                Inches = CadLayoutWizard.IsImperial(document),
            };

            if (Setup.Inches)
            {
                Setup.RowSpacing = CadLayoutWizard.InchSpacing;
                Setup.ColumnSpacing = CadLayoutWizard.InchSpacing;
            }
        }

        /// <summary>Gets the drawing the layout is made in.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets what the wizard has chosen so far.</summary>
        public CadLayoutSetup Setup { get; }

        /// <summary>Gets or sets what the window was closed with: OK (Finish), PickPoint (Select location) or Cancel.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// The work of the Create Layout wizard, LAYOUTWIZARD: a new layout with its sheet and plotter, a title block inserted at the
    /// lower left corner of the printable area and its viewports, made as LAYOUT New, the page setup, INSERT or XATTACH and
    /// MVIEW make them, shown, in one undo step.
    /// </summary>
    public static class CadLayoutWizard
    {
        private const string Step = "LAYOUTWIZARD";

        // The views of Std. 3D Engineering Views, row by row from the upper left: top, south-east isometric, front, right.
        private static readonly GeoVector3[] Engineering =
        {
            new GeoVector3(0.0, 0.0, 1.0),
            new GeoVector3(1.0, -1.0, 1.0),
            new GeoVector3(0.0, -1.0, 0.0),
            new GeoVector3(1.0, 0.0, 0.0),
        };

        /// <summary>The space between viewports offered for a sheet in inches, where one in millimetres is offered 5.</summary>
        internal const double InchSpacing = 0.2;

        // A new layout of an imperial drawing has its sheet in inches, as AutoCAD 2021's -LAYOUT New gives it (group 72 = 0);
        // the units of a title block are then brought to the sheet's by INSUNITS.
        internal static bool IsImperial(CadDocument document) =>
            CadHeaderDefaults.MeasurementOf(document.Database) == DxfMeasurementValue.English;

        /// <summary>The name a new layout is offered, as LAYOUT New offers it: the first of <c>Layout1</c>, <c>Layout2</c> and on the drawing has not.</summary>
        /// <param name="document">The drawing.</param>
        /// <returns>The name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static string OfferedName(CadDocument document) =>
            CadCommands.NewLayoutName((document ?? throw new ArgumentNullException(nameof(document))).Database);

        /// <summary>
        /// The rectangles the viewports of a setup take of an area of the sheet, row by row from the top left: none, the area,
        /// four for the engineering views, or the rows and columns of an array with their spaces between.
        /// </summary>
        /// <param name="area">The area of the sheet.</param>
        /// <param name="setup">The setup.</param>
        /// <returns>The rectangles.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the setup is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the rows and columns are below 1, a space is below nought, or nothing is left of a viewport.</exception>
        public static IReadOnlyList<DisplayBox> Frames(DisplayBox area, CadLayoutSetup setup)
        {
            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            if (setup.Viewports == CadWizardViewports.None)
            {
                return new DisplayBox[0];
            }

            bool array = setup.Viewports == CadWizardViewports.Array;
            bool single = setup.Viewports == CadWizardViewports.Single;
            int rows =
                single ? 1
                : array ? setup.Rows
                : 2;
            int columns =
                single ? 1
                : array ? setup.Columns
                : 2;
            double rowSpacing = single ? 0.0 : setup.RowSpacing;
            double columnSpacing = single ? 0.0 : setup.ColumnSpacing;

            if (rows < 1 || columns < 1)
            {
                throw new ArgumentException("An array has 1 row and 1 column or more.");
            }

            if (
                !Guard.IsFinite(rowSpacing)
                || rowSpacing < 0.0
                || !Guard.IsFinite(columnSpacing)
                || columnSpacing < 0.0
            )
            {
                throw new ArgumentException("The space between viewports is nought or more.");
            }

            double width = (area.Width - (columns - 1) * columnSpacing) / columns;
            double height = (area.Height - (rows - 1) * rowSpacing) / rows;

            if (!(width > Tolerance.DefaultEqualPoint) || !(height > Tolerance.DefaultEqualPoint))
            {
                throw new ArgumentException("The viewports and the spaces between them do not fit the area.");
            }

            var frames = new List<DisplayBox>();

            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    double x = area.MinX + column * (width + columnSpacing);
                    double y = area.MaxY - height - row * (height + rowSpacing);
                    frames.Add(new DisplayBox(x, y, x + width, y + height));
                }
            }

            return frames;
        }

        /// <summary>
        /// Gets the printable area of the sheet a setup gives, in the layout's units: its lower left corner is where the title
        /// block goes. ISO A3 on its side is 410 by 263 at 0,0.
        /// </summary>
        /// <param name="setup">The setup.</param>
        /// <returns>The area.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the setup is null.</exception>
        public static DisplayBox PrintableArea(CadLayoutSetup setup)
        {
            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            // Laid on a layout of a drawing of its own, so that it is the area the new layout has.
            CadDocument scratch = CadDocument.From(CadTemplate.CreateMetric(), string.Empty);
            return MakeSheet(scratch, "Sheet", setup).PrintableBounds;
        }

        /// <summary>
        /// Makes the layout of a setup and shows it: one undo step, and nothing changed where any part is refused.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="setup">What to make it of.</param>
        /// <returns>How the new layout is set up.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the setup is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name, the sheet, the scale, the array or the title block is not one that can be used.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the drawing refuses the edit.</exception>
        public static CadLayoutInfo Create(CadDocument document, CadLayoutSetup setup)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            double sheet = 0.0;
            double units = 1.0;

            if (!IsFit(setup.Scale))
            {
                CadLayouts.ParseScale(setup.Scale, out sheet, out units);
            }

            bool own = !document.IsInGroup;
            CadGroupMark mark = own ? null : document.MarkGroup();
            document.BeginGroup(Step);

            try
            {
                CadSpace space = MakeSheet(document, setup.Name, setup);
                DisplayBox printable = space.PrintableBounds;
                var origin = new GeoPoint2(printable.MinX, printable.MinY);

                if (!string.IsNullOrWhiteSpace(setup.TitleBlock))
                {
                    if (setup.TitleBlockAsXref)
                    {
                        AttachTitleBlock(document, space, setup.TitleBlock, origin);
                    }
                    else
                    {
                        InsertTitleBlock(document, space, setup.TitleBlock, origin);
                    }
                }

                AddViewports(document, space, setup, Frames(setup.Area ?? printable, setup), sheet / units);
                CadLayouts.Written(document.ShowSpace(CadLayouts.Find(document, space.Name), Step));
                string name = space.Name;
                document.EndGroup();
                return CadLayouts.List(document).First(l => l.Name == name);
            }
            catch
            {
                if (own)
                {
                    document.CancelGroup();
                }
                else
                {
                    document.BackTo(mark);

                    if (document.IsInGroup)
                    {
                        document.EndGroup();
                    }
                }

                throw;
            }
        }

        private static bool IsFit(string scale) =>
            string.IsNullOrWhiteSpace(scale)
            || string.Equals(scale.Trim(), "fit", StringComparison.OrdinalIgnoreCase)
            || string.Equals(scale.Trim(), "Scaled to Fit", StringComparison.OrdinalIgnoreCase);

        // The layout and its page setup: the sheet on the plotter chosen, the layout itself plotted at 1:1.
        private static CadSpace MakeSheet(CadDocument document, string name, CadLayoutSetup setup)
        {
            CadPaper paper = setup.Paper ?? CadPaper.Default;
            CadLayouts.Add(document, name, CadPaper.Default.Name, setup.Landscape);
            CadSpace space = CadLayouts.Find(document, name.Trim());
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            string device = string.IsNullOrWhiteSpace(setup.Device) ? CadPlotSettings.PdfDevice : setup.Device.Trim();

            if (
                string.Equals(device, CadPlotSettings.PdfDevice, StringComparison.OrdinalIgnoreCase)
                || CadPlotSettings.IsRasterDevice(device)
            )
            {
                settings.UseDevice(device);
            }
            else
            {
                settings.UsePrinter(device);
            }

            settings.Paper = paper;
            settings.Landscape = setup.Landscape;
            settings.Area = CadPlotArea.Layout;
            settings.FitToPaper = false;
            bool inches = setup.Inches && !paper.IsPixels;
            settings.PaperUnitsKind = inches ? DxfPlotPaperUnit.Inches : DxfPlotPaperUnit.Millimeters;
            settings.PaperUnits = inches ? 25.4 : 1.0;
            settings.DrawingUnits = 1.0;
            CadLayouts.Written(settings.ApplyTo(document, space));
            return CadLayouts.Find(document, name.Trim());
        }

        // The block of the file's name, brought into the drawing where it has none, placed as INSERT places it: scaled once,
        // by the block's units and the drawing's.
        private static void InsertTitleBlock(CadDocument document, CadSpace space, string file, GeoPoint2 at)
        {
            DxfDatabase other = Read(file, out string name);

            if (!CadCommands.IsBlockName(name))
            {
                throw new ArgumentException(
                    "The title block " + file + " has a file name that no block can have: rename the file."
                );
            }

            if (!document.Database.BlockTable.Has(name))
            {
                CadEditResult brought = document.ApplyEdit(
                    Step,
                    new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Insert block", null, name) }, // not translated: the name of an edit, read by programs
                    s =>
                    {
                        using IDisposable lent = CadDefinitionWords.Measuring(s.Document, s.Database, other.ModelSpace);
                        s.Database.Insert(name, other, true);
                    }
                );
                CadLayouts.Written(brought);
            }
            else if (document.Database.BlockTable[name].IsLayout)
            {
                throw new ArgumentException("The drawing cannot hold a title block named " + name + ".");
            }

            CadMake.Run(
                document,
                "insert_block",
                new CadMakeArgs()
                    .Set("name", document.Database.BlockTable[name].Name)
                    .Set("at", new[] { at.X, at.Y })
                    .Set("layout", space.Name)
            );
        }

        // The drawing attached as XATTACH attaches it, overlay off, the path written as REFPATHTYPE's default has it.
        private static void AttachTitleBlock(CadDocument document, CadSpace space, string file, GeoPoint2 at)
        {
            var request = new CadAttachRequest(document, CadAttachKind.Xref) { FileName = file };

            if (request.Error != null)
            {
                throw new ArgumentException(request.Error);
            }

            // The words XATTACH refuses these with.
            if (CadCommands.IsThisDrawing(document, request.FileName))
            {
                throw new ArgumentException("Possible circular reference to current drawing.");
            }

            string name = request.Name;

            if (!CadCommands.IsBlockName(name))
            {
                throw new ArgumentException("Invalid xref name \"" + name + "\".");
            }

            string conflict =
                request.FileName == null || !(document.Xrefs.Read(request.FileName).Database is DxfDatabase referenced)
                    ? null
                    : document.Xrefs.FindNestedBlockConflict(referenced, Path.GetDirectoryName(request.FileName));

            if (conflict != null)
            {
                throw new ArgumentException(
                    "Name conflict between nested Xref \"" + conflict + "\" and a normal block in the current drawing."
                );
            }

            DxfBlockTableRecord existing = document.Database.BlockTable.Has(name)
                ? document.Database.BlockTable[name]
                : null;

            if (
                existing != null
                && (
                    !existing.IsFromExternalReference
                    || !string.Equals(
                        document.Xrefs.Locate(existing.PathName),
                        request.FileName,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            )
            {
                throw new ArgumentException("\"" + name + "\" is the name of a block of the drawing already.");
            }

            string saved = request.SavedPath;
            CadLayouts.Written(
                document.ApplyEdit(
                    Step,
                    new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Attach xref", null, name) }, // not translated: the name of an edit, read by programs
                    s =>
                    {
                        DxfBlockTableRecord block = existing == null ? s.Database.AttachXref(saved, name) : existing;

                        if (request.Drawing != null)
                        {
                            CadXrefLayers.Bring(
                                s.Database,
                                block.Name,
                                request.Drawing,
                                true,
                                document.Xrefs,
                                Path.GetDirectoryName(request.FileName)
                            );
                        }

                        var insert = new DxfBlockReference(new GeoPoint3(at.X, at.Y, 0.0), block);
                        s.Append(space, CadCommands.CurrentIn(s.Database, insert));
                        double factor = request.UnitFactor;
                        insert.ScaleFactors = new GeoVector3(factor, factor, factor);
                    }
                )
            );
        }

        private static DxfDatabase Read(string file, out string name)
        {
            try
            {
                name = Path.GetFileNameWithoutExtension(file);
                CadShareProbe.Shared.Demand(file);
                return CadDrawingFile.Open(file);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is NotSupportedException
                    || exception is FormatException
                    || exception is InvalidDataException
                )
            {
                throw new ArgumentException("The title block " + file + " cannot be read: " + exception.Message);
            }
        }

        private static void AddViewports(
            CadDocument document,
            CadSpace space,
            CadLayoutSetup setup,
            IReadOnlyList<DisplayBox> frames,
            double paperPerUnit
        )
        {
            if (frames.Count == 0)
            {
                return;
            }

            // What model space draws, else its limits, as MVIEW has it.
            DisplayBox model = document.GetDisplay(document.ModelSpace).ExtentsBounds;

            if (model.IsEmpty)
            {
                model = CadLimits.ModelBox(document);
            }

            GeoAabb3? solid =
                setup.Viewports == CadWizardViewports.EngineeringViews ? ModelBox3(document, model) : null;
            CadLayouts.Written(document.ApplyEdit(Step, null, s =>
                {
                    for (int i = 0; i < frames.Count; i++)
                    {
                        DisplayBox frame = frames[i];
                        DisplayBox seen = model;

                        var probe = new DxfViewport();

                        if (solid is GeoAabb3 box)
                        {
                            probe.ViewDirection = Engineering[i];
                            seen = Seen(probe, box);
                        }

                        bool empty = seen.IsEmpty;
                        var middle = empty
                            ? new GeoPoint2(0.0, 0.0)
                            : new GeoPoint2((seen.MinX + seen.MaxX) / 2.0, (seen.MinY + seen.MaxY) / 2.0);
                        double fit = empty ? 1.0 : Math.Max(seen.Height, seen.Width * frame.Height / frame.Width);
                        double height =
                            paperPerUnit > 0.0 ? frame.Height / paperPerUnit
                            : fit > 0.0 ? fit
                            : 1.0;
                        DxfViewport viewport = CadLayouts.AppendViewport(
                            s,
                            space,
                            frame,
                            middle,
                            height,
                            paperPerUnit > 0.0 ? paperPerUnit : frame.Height / height
                        );

                        if (solid.HasValue)
                        {
                            viewport.ViewDirection = Engineering[i];
                        }
                    }
                }));
        }

        // The box of what model space holds, heights and all, for the views from the sides; the flat box drawn where no
        // object gives one.
        private static GeoAabb3 ModelBox3(CadDocument document, DisplayBox drawn)
        {
            GeoAabb3? all = null;

            foreach (DxfEntity entity in document.ModelSpace.Block.OfType<DxfEntity>())
            {
                if (entity.IsErased)
                {
                    continue;
                }

                try
                {
                    GeoAabb3 box = CadSolids.ExtentsOf(entity);
                    all = all is GeoAabb3 so ? so.Union(box) : box;
                }
                catch (InvalidOperationException)
                {
                    // An object with no box (a construction line) takes no part.
                }
            }

            return all
                ?? new GeoAabb3(new GeoPoint3(drawn.MinX, drawn.MinY, 0.0), new GeoPoint3(drawn.MaxX, drawn.MaxY, 0.0));
        }

        // The box of a view's plane that the corners of the model's box make.
        private static DisplayBox Seen(DxfViewport probe, GeoAabb3 box)
        {
            var corners = new List<GeoPoint2>();

            foreach (double x in new[] { box.Min.X, box.Max.X })
            {
                foreach (double y in new[] { box.Min.Y, box.Max.Y })
                {
                    foreach (double z in new[] { box.Min.Z, box.Max.Z })
                    {
                        corners.Add(CadViewports.ToView(probe, new GeoPoint3(x, y, z)));
                    }
                }
            }

            return new DisplayBox(
                corners.Min(p => p.X),
                corners.Min(p => p.Y),
                corners.Max(p => p.X),
                corners.Max(p => p.Y)
            );
        }
    }

    internal static partial class CadCommands
    {
        /// <summary>
        /// LAYOUTWIZARD: the Create Layout wizard, shown by the window. Its Select location comes back here: the sheet chosen so
        /// far is laid and shown while two corners are asked, and taken away again. Finish makes the layout.
        /// </summary>
        private static IEnumerable<CadPrompt> LayoutWizard(CadCommandContext c)
        {
            var request = new CadLayoutWizardRequest(c.Document);

            while (true)
            {
                request.Action = CadDialogAction.Cancel;

                if (!c.Session.Request("LAYOUTWIZARD", c.Document, request))
                {
                    c.Write(CadTexts.Get("cmd.layout-wizard.layoutwizard-is-shown-by-the-window"));
                    yield break;
                }

                if (request.Action != CadDialogAction.PickPoint)
                {
                    break;
                }

                CadDocument document = c.Document;
                bool own = !document.IsInGroup;
                CadGroupMark mark = own ? null : document.MarkGroup();
                document.BeginGroup("LAYOUTWIZARD");

                try
                {
                    CadLayoutSetup chosen = request.Setup;
                    var sheet = new CadLayoutSetup
                    {
                        Name = chosen.Name,
                        Device = chosen.Device,
                        Paper = chosen.Paper,
                        Inches = chosen.Inches,
                        Landscape = chosen.Landscape,
                        TitleBlock = chosen.TitleBlock,
                        TitleBlockAsXref = chosen.TitleBlockAsXref,
                        Viewports = CadWizardViewports.None,
                    };
                    CadLayoutWizard.Create(document, sheet);
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                    if (c.Input.IsPoint)
                    {
                        GeoPoint2 first = c.Input.Point;
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                        if (c.Input.IsPoint)
                        {
                            GeoPoint2 other = c.Input.Point;
                            chosen.Area = new DisplayBox(
                                Math.Min(first.X, other.X),
                                Math.Min(first.Y, other.Y),
                                Math.Max(first.X, other.X),
                                Math.Max(first.Y, other.Y)
                            );
                        }
                    }
                }
                finally
                {
                    if (own)
                    {
                        document.CancelGroup();
                    }
                    else
                    {
                        document.BackTo(mark);

                        if (document.IsInGroup)
                        {
                            document.EndGroup();
                        }
                    }
                }
            }

            if (request.Action == CadDialogAction.Ok)
            {
                try
                {
                    CadLayoutWizard.Create(c.Document, request.Setup);
                }
                catch (Exception exception)
                    when (exception is ArgumentException || exception is InvalidOperationException)
                {
                    c.Write(exception.Message);
                }
            }
        }
    }
}
