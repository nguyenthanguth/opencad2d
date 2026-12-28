using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;
using OpenCAD2D.Wpf;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools that put the drawing on paper or in another file, clean it, check it and move what is shown: plot, SVG, save as, purge, audit and zoom.</summary>
    internal sealed partial class DrawingTools
    {
        private const string OverwriteText =
            "True to replace a file that is there already; a file that is there is refused otherwise.";

        private const string TextText =
            "canvas (the default) draws a text under 5 pixels high as a solid bar, as the app's canvas does on a sheet zoomed out; full (or 0) draws every text in its letters however small; a non-negative finite number (such as 2.5) draws text below that many pixels as small text and at or above it in full (a note 150 mm high on a sheet 64 m across at 1800 pixels is 4.2 pixels: a bar at canvas or 5, its letters at 3 or full). Negative, NaN, infinite or other values are refused.";

        private const string BackgroundText =
            "white (the default) draws on white with colour 7 black, as on paper; dark draws on the app canvas's own black with colour 7 white, as the canvas shows it, so that colours 2 (yellow) and 9 (light grey) read. Anything else is refused.";

        private const string PlotStyleText =
            "The plot style table for this output only, as PLOT's plot style table: monochrome.ctb (every colour black), grayscale.ctb (every colour as the grey of its brightness), the name of another table of the drawing's plot style folder, or none (the objects' own colours). Lineweights are kept. The page setups and the drawing are not changed and there is nothing to undo; the layers keep their colours, and an object of a direct colour is plotted by the table as one of its layer is. Where left out the page setup's own table is used, as before. A name the drawing has not is refused, listing the names there are.";

        private const string PlotPreviewText =
            "True to draw what a plot draws instead of what the canvas does: no layer whose plot is off (Defpoints, a layer with plottable false) and no viewport frame on one, the colours through the plot style table of the page setup (or plot_style), on white paper. The size, the part and the lineweights stay the canvas's. False (the default) draws every layer, as before. Not with background dark.";

        private const string PreviewStyleText =
            "With plot_preview only: the plot style table to draw through, as plot_pdf's plot_style (monochrome.ctb, grayscale.ctb, another table of the drawing's plot style folder, or none); the page setup's own table where left out. A name the drawing has not is refused, listing the names there are.";

        [WritesFile]
        [McpServerTool(Name = "plot_pdf", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Plots a layout (or model space) to a PDF file of one page, as PLOT to the PDF plotter does (model space where layout is left out, whatever layout is shown, as in the other tools): the layout's own page setup (its sheet and scale), lines at their lineweights, text as text. A space never set up is fitted to an A3 sheet (a layout with no sheet in an imperial drawing to ANSI A). An empty space plotted by Extents or Display writes a blank page of the chosen sheet with area null (an attached app showing that space plots its view, area being the view). box plots only that window of the space, as PLOT's Window plot area (in the units of the space: millimetres of the sheet for a layout), so one drawing of a model space that holds several is plotted on its own, at its scale, with none of the words of the others; the plot is centred on the sheet where the setup centres the plot (a space never set up does). paper, scale or fit change the setup for this plot only and are not written into the drawing: paper is a sheet of the plotter's list (A0 to A4, ANSI A to E) and the plot is fitted to it unless a scale is given too; scale is 1:10 or 2:1, on the sheet the layout has or the paper given; fit fills the sheet. plot_style plots with the plot style table named (monochrome.ctb for black, grayscale.ctb for greys, none for the colours of the objects) for this plot only. The text of an SHX font is also written as invisible text over its strokes, so that a PDF reader's search and a program that reads the plot back find the words. An attached server has the app plot its own drawing as it stands, changes not saved included; no copy of the drawing is sent and the app's drawing and file are not touched. Refused with --read-only."
        )]
        public PlotResult PlotPdf(
            [Description("The PDF file to write; .pdf is added where there is no extension.")] string path,
            [Description(
                "The layout, or Model; model space where left out (the open block while the Block Editor is open), as in the other tools."
            )]
                string layout = null,
            [Description("The sheet, as A3 or ISO A3.")] string paper = null,
            [Description("The scale, as 1:10 (paper millimetres to drawing units).")] string scale = null,
            [Description("True to fit the plot to the sheet.")] bool fit = false,
            [Description(
                "The window to plot, [minX, minY, maxX, maxY] in the units of the layout (millimetres, as the other boxes), the corners in either order, wider and higher than 0.001; the plot area the layout's setup has where left out."
            )]
                double[] box = null,
            [Description(OverwriteText)] bool overwrite = false,
            [Description(PlotStyleText)] string plot_style = null,
            CancellationToken cancel = default
        ) => _session.Run("plot_pdf", true, drawing =>
            {
                RequireEditorClosed(drawing);
                // What the plot needs is checked before the file's folder is made: a plot that is refused leaves no folder behind.
                (string space, DisplayBox? window) = CheckPlot(drawing, layout, box, paper, scale, fit);
                string style = PlotStyleOf(drawing, plot_style);

                string full = McpKit.Target(path, ".pdf", overwrite, drawing.Path, false);
                CadRemotePlottedPage page = McpOutput.Plot(
                    drawing,
                    full,
                    overwrite,
                    new CadRemotePlotRequest
                    {
                        Layout = space,
                        Box = Corners(window),
                        Paper = paper,
                        Scale = scale,
                        Fit = fit,
                        PlotStyle = style,
                    },
                    cancel
                );
                return new PlotResult
                {
                    Path = full,
                    Layout = space,
                    Bytes = new FileInfo(full).Length,
                    Sheet = page.Sheet.Select(EntityDescriber.R).ToArray(),
                    Scale = page.Scale,
                    Area = page.Area?.Select(EntityDescriber.R).ToArray(),
                    Warning = page.Warning,
                };
            });

        /// <summary>A window as <c>[minX, minY, maxX, maxY]</c>; null for none.</summary>
        private static double[] Corners(DisplayBox? window) =>
            window.HasValue
                ? new[] { window.Value.MinX, window.Value.MinY, window.Value.MaxX, window.Value.MaxY }
                : null;

        /// <summary>
        /// Checks what a plot is asked for, as <c>plot_pdf</c> and each sheet of <c>publish_pdf</c> are: the layout is in the drawing, the box is a
        /// window of some width and height, scale and fit are not both given, the sheet and the scale are ones the plotter knows.
        /// </summary>
        private static (string Space, DisplayBox? Window) CheckPlot(
            IDrawingBackend drawing,
            string layout,
            double[] box,
            string paper,
            string scale,
            bool fit
        )
        {
            string space = Layout(drawing, layout);
            DisplayBox? window = Box("box", box);

            if (window.HasValue && !(window.Value.Width > Tol.EqualPoint))
            {
                throw new ArgumentException(
                    "The box is a window wider than 0.001 mm, [minX, minY, maxX, maxY]; a window of no width plots nothing, not "
                        + string.Join(", ", box.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)))
                        + "."
                );
            }

            if (window.HasValue && !(window.Value.Height > Tol.EqualPoint))
            {
                throw new ArgumentException(
                    "The box is a window higher than 0.001 mm, [minX, minY, maxX, maxY]; a window of no height plots nothing, not "
                        + string.Join(", ", box.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture)))
                        + "."
                );
            }

            if (scale != null && fit)
            {
                throw new ArgumentException(
                    "Give a scale or fit, not both: a scale is how big the drawing is plotted."
                );
            }

            if (paper != null)
            {
                CadLayouts.Paper(paper);
            }

            if (scale != null)
            {
                CadLayouts.ParseScale(scale, out _, out _);
            }

            return (space, window);
        }

        /// <summary>
        /// The plot style table a plot is asked for, as <see cref="CadPlot"/> takes it: null where none is asked for (the page setup's
        /// own), empty for <c>none</c>, else the name of a table of the drawing's plot style folder as the folder spells it (the
        /// built-in tables where the drawing has no folder), letters of either case the same.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown for a name that is none of them, with the names there are.</exception>
        private static string PlotStyleOf(IDrawingBackend drawing, string plotStyle)
        {
            if (plotStyle == null)
            {
                return null;
            }

            string wanted = plotStyle.Trim();

            if (wanted.Length == 0)
            {
                throw new ArgumentException("A plot style table name is not empty: give none or a table name.");
            }

            if (string.Equals(wanted, "none", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            // The app finds the name in its own plot style folder, which is not this process's: it is passed as given and the app refuses
            // one it has not (an older app is asked for a copy, which this process checks against the folder it has).
            if (drawing is RemoteBackend app && app.AppHas("plotStyle"))
            {
                return wanted;
            }

            string folder = (drawing as LocalBackend)?.Document.PlotStyleFolder;
            List<string> names = CadPlotStyleFolder
                .Names(folder, false)
                .Concat(CadPlotStyleFolder.Names(folder, true))
                .ToList();
            return names.FirstOrDefault(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException(
                    "The drawing has no plot style table "
                        + plotStyle
                        + ": give none or one of "
                        + string.Join(", ", names)
                        + "."
                );
        }

        /// <summary>
        /// Checks what a picture of what a plot draws is asked for and gives its plot style table as <see cref="PlotStyleOf"/> does:
        /// a plot style needs the preview, and the preview is on white paper, not the canvas's dark ground.
        /// </summary>
        private static string PreviewStyle(
            IDrawingBackend drawing,
            bool plotPreview,
            string plotStyle,
            string background
        )
        {
            if (!plotPreview)
            {
                if (plotStyle != null)
                {
                    throw new ArgumentException(
                        "plot_style is the table of a plot_preview: give plot_preview true to draw through it."
                    );
                }

                return null;
            }

            if (
                !string.IsNullOrWhiteSpace(background)
                && !string.Equals(background.Trim(), "white", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new ArgumentException(
                    "plot_preview draws on white paper: leave background out or give white, not " + background + "."
                );
            }

            return PlotStyleOf(drawing, plotStyle);
        }

        /// <summary>The most sheets one <c>publish_pdf</c> takes.</summary>
        private const int MostSheets = 100;

        [WritesFile]
        [McpServerTool(
            Name = "publish_pdf",
            ReadOnly = false,
            Destructive = true,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Plots several sheets to ONE PDF file of a page each, in the order given, as PUBLISH to a multi-sheet PDF does (1 to 100 sheets). Each sheet takes what plot_pdf takes: layout (or Model), box, paper, scale, fit and plot_style, with the same meanings, and is plotted as plot_pdf plots it, a page of the size of its own sheet; the plot_style of the call is the table of every sheet that gives none of its own (monochrome.ctb for a black and white set, whatever colours the layers have). Several sheets may be of one space: the frames KT-01 to KT-07 drawn side by side in one model space are seven sheets of [{\"box\": [...frame 1 with its margin...], \"scale\": \"1:100\", \"paper\": \"A3\"}, ...], each page holding only the words and lines of its own window. Every sheet is checked before any file or folder is made: a sheet that is wrong (a layout the drawing has not, a box that is no window, a scale with fit, a sheet the plotter does not list, an invalid saved Window plot area) refuses the whole call, in words that name the sheet by its place; an empty space plotted by Extents or Display (or a box over nothing) plots a blank page, as plot_pdf does. Answers the file and, for each page, its layout, sheet size in millimetres, scale and the part of the drawing on it (area is null for a blank page of an empty space with no view shown; an attached app showing it plots its view). An attached server has the app plot its own drawing as it stands, changes not saved included; no copy of the drawing is sent and the app's drawing and file are not touched. Written last in a plan, as plot_pdf is. Refused with --read-only."
        )]
        public PublishResult PublishPdf(
            [Description("The PDF file to write; .pdf is added where there is no extension.")] string path,
            [Description(
                "The sheets, one page each, in order: {layout, box, paper, scale, fit, plot_style}, each as plot_pdf takes it; {} is model space as its setup has it."
            )]
                PublishSheet[] sheets,
            [Description(OverwriteText)] bool overwrite = false,
            [Description(PlotStyleText + " A sheet's own plot_style wins over this one.")] string plot_style = null,
            CancellationToken cancel = default
        ) => _session.Run("publish_pdf", true, drawing =>
            {
                RequireEditorClosed(drawing);
                if (sheets == null || sheets.Length == 0)
                {
                    throw new ArgumentException(
                        "Give the sheets to publish: a list of 1 to "
                            + MostSheets
                            + ", each {layout, box, paper, scale, fit, plot_style}."
                    );
                }

                if (sheets.Length > MostSheets)
                {
                    throw new ArgumentException(
                        "A publish takes "
                            + MostSheets
                            + " sheets at most, not "
                            + sheets.Length.ToString(CultureInfo.InvariantCulture)
                            + ": publish the rest to a second file."
                    );
                }

                // Every sheet and the command-level plot_style are checked before the file's folder is made: a publish that is refused leaves no file and no folder.
                string defaultPlotStyle = PlotStyleOf(drawing, plot_style);
                var checkedSheets = new List<(string Space, DisplayBox? Window)>();
                var styles = new List<string>();

                for (int i = 0; i < sheets.Length; i++)
                {
                    PublishSheet sheet = sheets[i];

                    if (sheet == null)
                    {
                        throw new ArgumentException(
                            "Sheet "
                                + (i + 1).ToString(CultureInfo.InvariantCulture)
                                + ": give a sheet object {layout, box, paper, scale, fit, plot_style}."
                        );
                    }

                    try
                    {
                        checkedSheets.Add(
                            CheckPlot(drawing, sheet.Layout, sheet.Box, sheet.Paper, sheet.Scale, sheet.Fit)
                        );
                        styles.Add(sheet.PlotStyle != null ? PlotStyleOf(drawing, sheet.PlotStyle) : defaultPlotStyle);
                    }
                    catch (ArgumentException exception)
                    {
                        throw new ArgumentException(
                            "Sheet " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + exception.Message
                        );
                    }
                }

                var requests = new List<CadRemotePlotRequest>();

                for (int i = 0; i < sheets.Length; i++)
                {
                    requests.Add(
                        new CadRemotePlotRequest
                        {
                            Layout = checkedSheets[i].Space,
                            Box = Corners(checkedSheets[i].Window),
                            Paper = sheets[i].Paper,
                            Scale = sheets[i].Scale,
                            Fit = sheets[i].Fit,
                            PlotStyle = styles[i],
                        }
                    );
                }

                // Every sheet is planned before the file's folder is made (by the plot itself): a publish that is refused leaves none.
                string full = McpKit.Target(path, ".pdf", overwrite, drawing.Path, false);
                IReadOnlyList<CadRemotePlottedPage> pages = McpOutput.Publish(
                    drawing,
                    full,
                    overwrite,
                    requests,
                    defaultPlotStyle,
                    cancel
                );
                return new PublishResult
                {
                    Path = full,
                    Bytes = new FileInfo(full).Length,
                    Pages = pages
                        .Select(
                            (page, index) =>
                                new PublishedPage
                                {
                                    Page = index + 1,
                                    Layout = page.Layout,
                                    Sheet = page.Sheet.Select(EntityDescriber.R).ToArray(),
                                    Scale = page.Scale,
                                    Area = page.Area?.Select(EntityDescriber.R).ToArray(),
                                    Warning = page.Warning,
                                }
                        )
                        .ToList(),
                };
            });

        /// <summary>Validates common render options and builds a <see cref="RenderRequest"/> shared by <c>render_png</c> and <c>export_svg</c>.</summary>
        private static RenderRequest BuildRenderRequest(
            IDrawingBackend drawing,
            double[] box,
            string layout,
            int width,
            int height,
            double dpi,
            string background,
            JsonElement? text,
            bool plotPreview,
            string plotStyle
        )
        {
            double[] part = Normalised("box", box);
            RenderOptions.Ground(background);
            string textOption = RenderOptions.TextValue(text);
            string style = PreviewStyle(drawing, plotPreview, plotStyle, background);

            if (width < 0 || height < 0 || dpi < 0.0 || double.IsNaN(dpi))
            {
                throw new ArgumentException("A size is not negative.");
            }

            return new RenderRequest
            {
                Layout = Layout(drawing, layout),
                Box = part,
                Width = width,
                Height = height,
                Dpi = dpi,
                Background = background,
                Text = textOption,
                PlotPreview = plotPreview,
                PlotStyle = style,
            };
        }

        [WritesFile]
        [McpServerTool(Name = "export_svg", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Draws a layout (or a part of it) to an SVG file, as the app's canvas draws it on a white ground (colour 7 black, as on paper) or, with background dark, on the canvas's own black ground with colour 7 white: vectors, text as text, at the canvas's level of detail (a text under 5 pixels high is a solid bar). Size, box, plot_preview and plot_style as render_png; on a drawing file, where no box is given, the view zoom_window or zoom_object set is drawn. An attached server has the app draw its own drawing as it stands, changes not saved included; no copy of it is sent. Refused with --read-only."
        )]
        public FileResult ExportSvg(
            [Description("The SVG file to write; .svg is added where there is no extension.")] string path,
            [Description(
                "The part to draw, [minX, minY, maxX, maxY] in millimetres; all of the layout where left out."
            )]
                double[] box = null,
            [Description("The layout; model space where left out (the open block while the Block Editor is open).")]
                string layout = null,
            [Description("Width of the picture in pixels.")] int width = 0,
            [Description("Height of the picture in pixels.")] int height = 0,
            [Description(
                "Pixels to an inch of paper for a layout, where width and height are left out (1024 pixels wide when width, height and dpi are all left out)."
            )]
                double dpi = 0.0,
            [Description(OverwriteText)] bool overwrite = false,
            [Description(BackgroundText)] string background = null,
            [Description(TextText)] JsonElement? text = null,
            [Description(PlotPreviewText)] bool plot_preview = false,
            [Description(PreviewStyleText)] string plot_style = null,
            CancellationToken cancel = default
        ) => _session.Run("export_svg", true, drawing =>
            {
                RenderRequest request = BuildRenderRequest(
                    drawing,
                    box,
                    layout,
                    width,
                    height,
                    dpi,
                    background,
                    text,
                    plot_preview,
                    plot_style
                );
                string full = McpKit.Target(path, ".svg", overwrite, drawing.Path, false);
                McpOutput.Svg(drawing, full, overwrite, request, cancel);
                return new FileResult
                {
                    Path = full,
                    Layout = request.Layout,
                    Bytes = new FileInfo(full).Length,
                };
            });

        [WritesFile]
        [McpServerTool(Name = "save_as", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Writes a COPY of the drawing as a DXF or a DWG of a version of AutoCAD, as the core's writers do, and leaves the open drawing as it is: its own file, its name and its unsaved changes, so the drawing is still marked modified afterwards, as nothing was saved (save with a path is the tool that moves the drawing to a new file). An attached server has the app write the copy of its own drawing as it stands, changes not saved included, and never touches the app's drawing or file. A file that is there is refused unless overwrite is true, and the drawing's own file is always refused (save writes it). Refused with --read-only."
        )]
        public SaveAsResult SaveAs(
            [Description("The file to write.")] string path,
            [Description("dxf or dwg; taken from the path's extension where left out.")] string format = null,
            [Description(
                "The version: 2000, 2004, 2007, 2010, 2013 or 2018 (or its code, as AC1032), and 12 for a DXF; the drawing's own for a DXF, 2018 for a DWG, where left out."
            )]
                string version = null,
            [Description(OverwriteText)] bool overwrite = false
        ) => _session.Run("save_as", true, drawing =>
            {
                RequireEditorClosed(drawing);
                string kind = Format(path, format);
                string code = McpKit.VersionCode(version);

                if (kind == "dwg" && code == "AC1009")
                {
                    throw new ArgumentException(
                        "Version 12 is a DXF version: a DWG is written as 2000 or later (2018 where left out)."
                    );
                }

                string full = McpKit.Target(path, "." + kind, overwrite, drawing.Path, createFolder: false);
                (drawing as LocalBackend)?.RefuseOverRecovered(full);
                IReadOnlyList<string> left =
                    drawing is RemoteBackend app && app.AppHas(RemoteOps.SaveCopy)
                        ? McpOutput.SaveCopy(drawing, full, kind, code, overwrite)
                        : McpOutput.WithOutputFolder(full, () =>
                            McpOutput.SaveCopy(drawing, full, kind, code, overwrite)
                        );
                string writtenVersion = code
                    ?? (
                        kind == "dwg"
                            ? "AC1032"
                            : Convert.ToString(drawing.Variable("ACADVER"), CultureInfo.InvariantCulture)
                    );
                return new SaveAsResult
                {
                    Path = full,
                    Format = kind,
                    Version = writtenVersion,
                    Bytes = new FileInfo(full).Length,
                    LeftOut = left,
                };
            });

        private static string Format(string path, string format)
        {
            string wanted = format?.Trim().TrimStart('.').ToLowerInvariant();

            if (wanted == null || wanted.Length == 0)
            {
                wanted = Path.GetExtension((path ?? string.Empty).Trim()).TrimStart('.').ToLowerInvariant();
            }

            if (wanted != "dxf" && wanted != "dwg")
            {
                throw new ArgumentException(
                    "The format is dxf or dwg: give format, or a path that ends in .dxf or .dwg."
                );
            }

            return wanted;
        }

        private static readonly Dictionary<string, string> PurgeKeywords = new Dictionary<string, string>(
            StringComparer.Ordinal
        )
        {
            ["all"] = "All",
            ["blocks"] = "Blocks",
            ["dimension_styles"] = "Dimstyles",
            ["empty_text"] = "Empty text objects",
            ["groups"] = "Groups",
            ["layers"] = "LAyers",
            ["linetypes"] = "LTypes",
            ["multileader_styles"] = "MUltileaderstyles",
            ["plot_styles"] = "Plotstyles",
            ["shapes"] = "SHapes",
            ["table_styles"] = "Tablestyles",
            ["text_styles"] = "textSTyles",
            ["zero_length"] = "Zero-length geometry",
        };

        /// <summary>The words the command says for what it deleted, one to many, to count by one name.</summary>
        private static readonly string[][] PurgedNames =
        {
            new[] { "block", "blocks" },
            new[] { "layer", "layers" },
            new[] { "linetype", "linetypes" },
            new[] { "text style", "text styles" },
            new[] { "shape file", "shape files" },
            new[] { "dimension style", "dimension styles" },
            new[] { "plotstyle", "plotstyles" },
            new[] { "table style", "table styles" },
            new[] { "multileader style", "multileader styles" },
            new[] { "group", "groups" },
            new[] { "registered application", "registered applications" },
            new[] { "zero-length geometry object", "zero-length geometry objects" },
            new[] { "empty text object", "empty text objects" },
        };

        [McpServerTool(Name = "purge", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Purges what nothing uses, as -PURGE does: unused blocks, layers, linetypes, text styles, dimension styles, groups, multileader styles, table styles, plot styles and shapes, repeatedly so that a block holding the only reference to another takes that one with it, and with zero_length the lines, arcs and polylines of no length and with empty_text the texts of no content. What AutoCAD keeps is kept (layer 0, the current layer and styles, Standard, but for the dimension style Standard, which goes where nothing is drawn in it or in a style of its kinds, as Standard$0, and it is not current). It types fixed -PURGE input into the command session (the kind, *, no questions), never free text. Each call is the undo steps of the command. Refused with --read-only, and in an app that has a command running."
        )]
        public PurgeResult Purge(
            [Description(
                "What to purge, as [\"blocks\", \"layers\"]: blocks, layers, linetypes, text_styles, dimension_styles, groups, multileader_styles, table_styles, plot_styles, shapes, zero_length, empty_text, or all (every named kind)."
            )]
                string[] kinds
        ) => _session.Run("purge", true, drawing =>
            {
                if (kinds == null || kinds.Length == 0)
                {
                    throw new ArgumentException(
                        "Give at least one kind to purge: " + string.Join(", ", PurgeKeywords.Keys) + "."
                    );
                }

                var keywords = new List<string>();

                foreach (string kind in kinds)
                {
                    string name = (kind ?? string.Empty).Trim().ToLowerInvariant();

                    if (!PurgeKeywords.TryGetValue(name, out string keyword))
                    {
                        throw new ArgumentException(
                            "The kind " + kind + " is not one to purge: " + string.Join(", ", PurgeKeywords.Keys) + "."
                        );
                    }

                    if (!keywords.Contains(keyword))
                    {
                        keywords.Add(keyword);
                    }
                }

                var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var messages = new List<string>();

                foreach (string keyword in keywords)
                {
                    bool entities = keyword == "Zero-length geometry" || keyword == "Empty text objects";
                    string answer = TypeFixed(
                        drawing,
                        entities ? "-PURGE\n" + keyword.Substring(0, 1) : "-PURGE\n" + keyword + "\n*\nNo"
                    );

                    foreach (string line in answer.Replace("\r", string.Empty).Split('\n'))
                    {
                        string said = line.Trim();

                        if (said.Length == 0 || said.StartsWith("Nested items", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        messages.Add(said);
                        Match deleted = Regex.Match(said, @"^(\d+) (.+) deleted\.$", RegexOptions.CultureInvariant);

                        if (deleted.Success)
                        {
                            int number = int.Parse(deleted.Groups[1].Value, CultureInfo.InvariantCulture);

                            if (number > 0)
                            {
                                string label = deleted.Groups[2].Value;
                                string[] names = PurgedNames.FirstOrDefault(n => n[0] == label || n[1] == label);
                                string key = names == null ? label : names[1];
                                counts[key] = (counts.TryGetValue(key, out int before) ? before : 0) + number;
                            }
                        }
                    }
                }

                return new PurgeResult
                {
                    Purged = counts,
                    Total = counts.Values.Sum(),
                    Messages = messages,
                };
            });

        /// <summary>Types a fixed command text on the drawing's command line, refused in an app where a command already waits for the user's answer.</summary>
        private static string TypeFixed(IDrawingBackend drawing, string text)
        {
            if (drawing is RemoteBackend remote)
            {
                remote.RefuseWhileRunning();
                return remote.RunFixed(text);
            }

            return drawing.RunCommand(text);
        }

        // AUDIT with Yes, which a cancelled request stops: the command is then taken back as at Esc, and leaves no step.
        private static void TypeFix(IDrawingBackend drawing, IProgress<double> progress, CancellationToken cancel)
        {
            if (drawing is RemoteBackend attached)
            {
                // The app's own command is stopped, and says how far it is.
                attached.Watched(() => TypeFixed(drawing, "AUDIT\nYes"), progress, cancel);
                return;
            }

            bool stopped = false;
            CadProgress.StopAsked = () => stopped = cancel.IsCancellationRequested;

            try
            {
                TypeFixed(drawing, "AUDIT\nYes");
            }
            catch (Exception) when (stopped)
            {
                throw new OperationCanceledException(cancel);
            }
            finally
            {
                CadProgress.StopAsked = null;
            }

            if (stopped)
            {
                throw new OperationCanceledException(cancel);
            }
        }

        [ReadOnlyAllowed(WritesWhen = "fix")]
        [McpServerTool(Name = "audit", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "Checks the drawing for errors, as AUDIT does, and counts them by kind with the first sentences it says (a block reference of a block the drawing has not, a handle two records share, a layer a record names that is not there). With fix true it also fixes what it can, as AUDIT with Yes, as one undo step, then audits again; the fix is refused with --read-only, and in an app that has a command running. The check alone writes nothing and is allowed everywhere."
        )]
        public AuditResult Audit(
            [Description("True to fix what can be fixed.")] bool fix = false,
            IProgress<ProgressNotificationValue> progress = null,
            CancellationToken cancel = default
        ) => _session.Run("audit", fix, drawing =>
            {
                var told = new McpProgress(progress, "Auditing");
                AuditRows audit = McpOutput.Audit(drawing, told.Part(0.0, fix ? 0.4 : 1.0), cancel);
                int remaining = audit.Found;

                if (fix && audit.Found > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    TypeFix(drawing, told.Part(0.4, 0.6), cancel);
                    told.Report(0.6);
                    remaining = McpOutput.Audit(drawing, told.Part(0.6, 1.0)).Found;
                }
                else
                {
                    // Nothing to fix: the work is done, and its progress at the total.
                    told.Report(1.0);
                }

                return new AuditResult
                {
                    Found = audit.Found,
                    Fixed = fix,
                    Remaining = remaining,
                    Kinds = audit.Kinds,
                    Messages = audit.Messages,
                };
            });

        [ReadOnlyAllowed]
        [McpServerTool(
            Name = "zoom_extents",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Shows everything of the layout. Attached to an app it is ZOOM Extents of the app's window (the drawing and layout the user has on screen), and the app's view moves, so it is refused with --read-only; on a drawing file it clears the view render_png and export_svg use when no box is given. Gives the part of the drawing now shown."
        )]
        public ZoomResult ZoomExtents(
            [Description(
                "The layout, on a drawing file; model space where left out. An app zooms the layout it shows."
            )]
                string layout = null
        ) => _session.Run("zoom_extents", false, drawing =>
            {
                string space = Layout(drawing, layout);

                if (McpKit.IsApp(drawing))
                {
                    CadRemoteDocument app = ZoomApp(drawing, "zoom_extents");
                    app.ZoomExtents();
                    return AppView(app);
                }

                McpViews.Set(McpKit.Snapshot(drawing), space, null);
                return new ZoomResult { View = "render", Box = Rounded(McpKit.Union(drawing.Bounds(space))) };
            });

        [ReadOnlyAllowed]
        [McpServerTool(
            Name = "zoom_window",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Shows a window of the drawing, as ZOOM Window. Attached to an app it moves the app's view (refused with --read-only, and when the drawing is not the one shown); on a drawing file it sets the view render_png and export_svg use when no box is given. Gives the part of the drawing now shown."
        )]
        public ZoomResult ZoomWindow(
            [Description("The window, [minX, minY, maxX, maxY] in millimetres.")] double[] box,
            [Description(
                "The layout, on a drawing file; model space where left out (the open block while the Block Editor is open)."
            )]
                string layout = null
        ) => _session.Run("zoom_window", false, drawing =>
            {
                DisplayBox window = Box("box", box)
                    ?? throw new ArgumentException("Give the window: box is [minX, minY, maxX, maxY].");

                if (!(window.Width > 0.0) || !(window.Height > 0.0))
                {
                    throw new ArgumentException("The window has a width and a height above nought.");
                }

                string space = Layout(drawing, layout);

                if (McpKit.IsApp(drawing))
                {
                    CadRemoteDocument app = ZoomApp(drawing, "zoom_window");
                    app.ZoomWindow(new GeoPoint2(window.MinX, window.MinY), new GeoPoint2(window.MaxX, window.MaxY));
                    return AppView(app);
                }

                var view = new[] { window.MinX, window.MinY, window.MaxX, window.MaxY };
                McpViews.Set(McpKit.Snapshot(drawing), space, view);
                return new ZoomResult { View = "render", Box = Rounded(view) };
            });

        [ReadOnlyAllowed]
        [McpServerTool(
            Name = "zoom_object",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Shows entities with a margin of 1/180 of the view on each side, as ZOOM Object. Attached to an app it moves the app's view (refused with --read-only, and when the drawing is not the one shown); on a drawing file it sets the view render_png and export_svg use when no box is given, the entities' box grown by 1/178 of its longer side each way (a box 1 780 long is shown as 1 800 long), 1 mm for an entity with no size. Gives the part of the drawing now shown."
        )]
        public ZoomResult ZoomObject(
            [Description(HandlesText)] string[] handles,
            [Description(
                "The layout, on a drawing file; model space where left out (the open block while the Block Editor is open)."
            )]
                string layout = null
        ) => _session.Run("zoom_object", false, drawing =>
            {
                List<string> list = Handles(handles);
                string space = Layout(drawing, layout);

                if (McpKit.IsApp(drawing))
                {
                    CadRemoteDocument app = ZoomApp(drawing, "zoom_object");
                    app.ZoomObjects(list);
                    return AppView(app);
                }

                var inSpace = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int from = 0; from < list.Count; from += MostPageSize)
                {
                    List<string> page = list.Skip(from).Take(MostPageSize).ToList();
                    CadRemoteFindResult found = Q(drawing)
                        .Find(
                            new CadRemoteFindRequest
                            {
                                Layout = space,
                                Handles = page,
                                Take = page.Count,
                            }
                        );
                    inSpace.UnionWith(found.Rows.Select(r => r.Handle));
                }

                string missing = list.FirstOrDefault(h => !inSpace.Contains(h));

                if (missing != null)
                {
                    throw new ArgumentException("The layout " + space + " has no object " + missing + ".");
                }

                double[] box = McpKit.Union(drawing.BoundsOf(list));

                if (box == null)
                {
                    throw new ArgumentException("None of those entities draws anything: there is nothing to show.");
                }

                double spanX = box[2] - box[0];
                double spanY = box[3] - box[1];

                // As ZOOM Object leaves 1/180 of the view on each side: the longer side takes 89/90 of it, so 1/178 of that side
                // each way; an object with no size is given 1 mm.
                double longer = Math.Max(spanX, spanY);
                double margin = longer > 0.0 ? longer / 178.0 : 1.0;
                var view = new[] { box[0] - margin, box[1] - margin, box[2] + margin, box[3] + margin };
                EntityFactory.Finite("The view box", view);
                McpViews.Set(McpKit.Snapshot(drawing), space, view);
                return new ZoomResult { View = "render", Box = Rounded(view) };
            });

        /// <summary>The app's drawing of an attached server, for a tool that moves the app's view: refused where the server is read-only.</summary>
        private CadRemoteDocument ZoomApp(IDrawingBackend drawing, string tool)
        {
            if (_session.Options.ReadOnly)
            {
                throw new McpException(
                    tool
                        + " is refused: this server was started with --read-only, and it would move the view the user has on screen. Use render_png with a box to look at a part."
                );
            }

            return McpKit.App(drawing, tool, "it is for an app.");
        }

        private static ZoomResult AppView(CadRemoteDocument app)
        {
            CadRemoteExtents view = app.CurrentView;
            return new ZoomResult
            {
                View = "app",
                Box = Rounded(new[] { view.Min.X, view.Min.Y, view.Max.X, view.Max.Y }),
            };
        }

        private static double[] Rounded(double[] box) => box?.Select(EntityDescriber.R).ToArray();
    }
}
