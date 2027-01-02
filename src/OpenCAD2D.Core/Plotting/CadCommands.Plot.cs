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
    /// PLOT, PREVIEW and PAGESETUP, which the window shows as the Plot dialog and the preview, and -PLOT, AutoCAD's plot on
    /// the command line: its detailed configuration asks the layout, the device, the sheet and its units, the turn, the area,
    /// the scale, the offset, the plot styles and the lineweights in AutoCAD 2021's words, then the file, whether to save the
    /// page setup, and whether to go on. The file is written by the window, which holds the PDF writer.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] PlotYesNo = { "Yes", "No" };

        internal static void AddPlotTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("PLOT", c => PlotDialog(c, "PLOT")));
            registry.Add(new CadCommand("-PLOT", c => PlotTyped(c, false)));
            registry.Add(new CadCommand("-PAGESETUP", c => PlotTyped(c, true)));
            registry.Add(new CadCommand("PREVIEW", c => PlotDialog(c, "PREVIEW")));
            registry.Add(new CadCommand("PAGESETUP", c => PlotDialog(c, "PAGESETUP")));
            registry.Add(new CadCommand("PSETUPIN", PageSetupInDialog));
            registry.Add(new CadCommand("-PSETUPIN", PageSetupInTyped));
            registry.Add(new CadCommand("STYLESMANAGER", StylesManager));
        }

        /// <summary>
        /// PLOT, PREVIEW and PAGESETUP: the window's dialog or preview, handed the space's page setup. A dialog closed for its
        /// Window&lt; button has the window picked here, "Specify first corner:" and "Specify opposite corner:", and is shown
        /// again with it. With no window to show them, or CMDDIA 0, PLOT asks -PLOT's prompts, as AutoCAD's PLOT with CMDDIA 0.
        /// </summary>
        private static IEnumerable<CadPrompt> PlotDialog(CadCommandContext c, string name)
        {
            CadSpace space = c.Document.CurrentSpace;
            CadPlotSettings read = CadPlotSettings.Read(c.Document, space);
            WithOutputOptions(c, read);
            var job = new CadPlotJob(space, read, DisplayOf(c, space), null);
            bool dialogs = name != "PLOT" || Kept(c.Session, "cmddia", 1.0) != 0.0;

            while (true)
            {
                if (!dialogs || !c.Session.Request(name, c.Document, job))
                {
                    if (name != "PLOT")
                    {
                        c.Write(CadTexts.Format("cmd.plot.is-shown-by-the-window", name));
                        yield break;
                    }

                    foreach (CadPrompt prompt in PlotTyped(c, false))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (job.AsksFile)
                {
                    // FILEDIA 0: OK of the dialog leaves the file to the command line, as AutoCAD asks it.
                    string extension = PlotExtension(job.Settings.DeviceName);
                    string offered = Path.ChangeExtension(PlotFileName(c.Document, space), extension);
                    yield return PlotFilePrompt(offered);
                    string file = ResolvePlotFile(c, offered, extension);

                    if (c.Session.Request("-PLOT", c.Document, new CadPlotJob(space, job.Settings, job.Display, file)))
                    {
                        c.Write(CadTexts.Line("cmd.plot.plot-written-to", file));
                    }

                    yield break;
                }

                if (!job.PicksWindow)
                {
                    yield break;
                }

                job.PicksWindow = false;
                c.Write(CadTexts.Get("cmd.plot.specify-window-for-printing"));
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                if (c.Input.IsPoint)
                {
                    // A layout's plot window is in paper coordinates. A corner picked on the canvas through a viewport is a model
                    // point, taken to where it stands on the paper as soon as it is given; one typed is a paper point already.
                    GeoPoint2 first = c.Input.Point;
                    GeoPoint2? firstPicked = c.Input.Text == null && !c.Input.IsTypedPoint ? first : (GeoPoint2?)null;
                    GeoPoint2 a = OnPaper(c.Document, c.Input, null, default);
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                    if (c.Input.IsPoint)
                    {
                        // The canvas draws the rectangle between the corners in screen axes, which are the paper's even for a
                        // viewport twisted by DVIEW, so the window is the box of the two points on the paper.
                        GeoPoint2 b = OnPaper(c.Document, c.Input, firstPicked, a);
                        job.Settings.Area = CadPlotArea.Window;
                        job.Settings.Window = new DisplayBox(
                            Math.Min(a.X, b.X),
                            Math.Min(a.Y, b.Y),
                            Math.Max(a.X, b.X),
                            Math.Max(a.Y, b.Y)
                        );
                    }
                }
            }
        }

        /// <summary>
        /// A point answered at a prompt as a point of the paper: one picked on the canvas through the viewport worked in (a layout
        /// after MSPACE) is a model point, taken to where the plot shows it, that is, the viewport as it stands with VPMAX taken
        /// back (the plot is laid as before VPMAX); one typed (its answer keeps its text), or picked where no viewport is worked
        /// through, is as it is, as is one of the tooltip's fields or built by FROM, M2P or a filter from typed points alone
        /// (AutoCAD 2021 takes a corner of 15,25 built by FROM and one of 110,120 built by M2P as paper points). A point typed relative to the corner given before it (@300,100) is the app's choice: that many
        /// paper units from where that corner stands on the paper, whatever the viewport's scale, its axes the typed ones, that is
        /// the UCS's, as the viewport shows them (a viewport twisted by 30 degrees shows the UCS's X axis turned 30 degrees on
        /// the paper). AutoCAD takes typed corners as they are; a relative corner after a picked one is not something its
        /// console can be shown.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="input">The answer.</param>
        /// <param name="first">
        /// The corner given before this one, as the session has it, when it was picked on the canvas; null for the first corner
        /// and for one typed (a paper point already, so a point typed after it is the typed one).
        /// </param>
        /// <param name="firstOnPaper">Where that corner stands on the paper.</param>
        private static GeoPoint2 OnPaper(CadDocument document, CadInput input, GeoPoint2? first, GeoPoint2 firstOnPaper)
        {
            DxfViewport active = document.ActiveViewport;
            bool typed = input.Text != null || input.IsTypedPoint;
            bool relative =
                first.HasValue
                && (
                    input.IsTypedRelative
                    || input.Text != null && input.Text.TrimStart().StartsWith("@", StringComparison.Ordinal)
                );

            if (active == null || (typed && !relative))
            {
                return input.Point;
            }

            using (document.MinimizedForOutput())
            {
                foreach (DisplayItem2 item in document.GetDisplay(document.CurrentSpace).Items)
                {
                    if (!(item is DisplayViewport2 viewport) || viewport.Handle != active.Handle)
                    {
                        continue;
                    }

                    Affine2 toPaper = viewport.ModelToPaper;

                    if (!relative)
                    {
                        return new GeoPoint2(
                            toPaper.X(input.Point.X, input.Point.Y),
                            toPaper.Y(input.Point.X, input.Point.Y)
                        );
                    }

                    // The session worked the typed offset out from the model point given before: its world vector. The viewport
                    // turns it as it turns the model (its twist) and does not scale it.
                    double dx = input.Point.X - first.Value.X;
                    double dy = input.Point.Y - first.Value.Y;
                    double scale = Math.Sqrt(
                        Math.Pow(toPaper.X(1.0, 0.0) - toPaper.X(0.0, 0.0), 2.0)
                            + Math.Pow(toPaper.Y(1.0, 0.0) - toPaper.Y(0.0, 0.0), 2.0)
                    );

                    return scale > 0.0
                        ? new GeoPoint2(
                            firstOnPaper.X + (toPaper.X(dx, dy) - toPaper.X(0.0, 0.0)) / scale,
                            firstOnPaper.Y + (toPaper.Y(dx, dy) - toPaper.Y(0.0, 0.0)) / scale
                        )
                        : input.Point;
                }
            }

            return input.Point;
        }

        /// <summary>
        /// -PLOT: AutoCAD's prompts, the detailed configuration or a page setup, then the file the window writes. -PAGESETUP, as
        /// AutoCAD 2021 has it, asks the same from the output device to the last of the page's questions for the current layout,
        /// always in detail, and keeps the answers in the layout: nothing is plotted, no layout, file or setup is asked.
        /// </summary>
        private static IEnumerable<CadPrompt> PlotTyped(CadCommandContext c, bool pageSetupOnly)
        {
            bool detailed = pageSetupOnly;

            if (!pageSetupOnly)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.detailed-plot-configuration"),
                    PlotYesNo,
                    "No"
                );
                detailed = c.Input.Is("Yes");
            }

            // The current layout, even with a viewport worked through (WorkingSpace is then Model): its page, its name offered.
            CadSpace space = c.Document.CurrentSpace;

            while (!pageSetupOnly)
            {
                yield return CadPrompt
                    .ForKeywordOrText(CadTexts.Get("cmd.plot.enter-a-layout-name-or"), new[] { "?" }, space.Name)
                    .AllowingSpaces();

                if (c.Input.Is("?"))
                {
                    c.Write(CadTexts.Get("cmd.plot.layout-s-in-drawing"));
                    var names = c.Document.Spaces.Select(each => each.Name).ToList();
                    names.Sort(
                        (a, b) =>
                        {
                            int byName = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                            return byName != 0 ? byName : string.CompareOrdinal(a, b);
                        }
                    );

                    foreach (string name in names)
                    {
                        c.Write(name);
                    }

                    continue;
                }

                if (
                    c.Input.Kind == CadInputKind.Text
                    && !string.Equals(c.Input.Text.Trim(), space.Name, StringComparison.OrdinalIgnoreCase)
                )
                {
                    CadSpace named = SpaceNamed(c.Document, c.Input.Text.Trim());

                    if (named == null)
                    {
                        c.Write(CadTexts.Format("cmd.plot.not-found", c.Input.Text.Trim()));
                        continue;
                    }

                    space = named;
                }

                break;
            }

            CadPlotSettings settings = CadPlotSettings.Read(c.Document, space);
            string appliedSetupName = string.Empty;

            if (!detailed)
            {
                while (true)
                {
                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.plot.enter-a-page-setup-name"))
                        .ShowingEmptyDefault()
                        .AllowingSpaces();

                    if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                    {
                        break;
                    }

                    string typedSetup = c.Input.Text.Trim();
                    CadPlotSettings named = CadPlotSettings.ReadPageSetup(c.Document, space, typedSetup);

                    if (named != null)
                    {
                        // AutoCAD keeps a page setup to the kind of space it was made in and asks again.
                        string kind = CadPlotSettings.PageSetupRefusedIn(
                            CadPlotSettings.PageSetupIsModel(c.Document.Database, typedSetup),
                            space.IsModel
                        );

                        if (kind != null)
                        {
                            c.Write(kind);
                            continue;
                        }

                        settings = named;
                        appliedSetupName = CadPlotSettings
                            .PageSetupNames(c.Document)
                            .FirstOrDefault(n => string.Equals(n, typedSetup, StringComparison.OrdinalIgnoreCase))
                            ?? typedSetup;
                        break;
                    }

                    c.Write(CadTexts.Format("cmd.plot.not-found", typedSetup));
                }
            }

            settings.PageSetupName = appliedSetupName;
            bool wasTurned = CadPlotPage.IsTurned(settings);

            // The printers of Windows the window has, by name: none where nothing answers, as a host with no printers.
            var printers = new List<CadPlotPrinter>();
            c.Session.Ask("PLOTPRINTERS", c.Document, printers);

            // The page setup's own device where it is one of the presenter's or a printer this computer has, else None/PDF.
            CadPlotPrinter chosen = PrinterNamed(
                printers,
                settings.IsPrinter ? settings.DeviceName
                    : settings.IsRaster ? null
                    : settings.SavedPlotter
            );
            string device =
                chosen != null ? chosen.Name
                : settings.IsRaster ? settings.DeviceName
                : settings.HasNoneDevice ? "None"
                : CadPlotSettings.PdfDevice;

            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(CadTexts.Get("cmd.plot.enter-an-output-device-name-or"), new[] { "?" }, device)
                    .AllowingSpaces();

                if (c.Input.Is("?"))
                {
                    c.Write(CadTexts.Get("cmd.plot.available-plot-devices"));
                    c.Write("  \"" + CadPlotSettings.PdfDevice + "\"");
                    c.Write("  \"" + CadPlotSettings.PngDevice + "\"");
                    c.Write("  \"" + CadPlotSettings.JpgDevice + "\"");

                    foreach (CadPlotPrinter each in printers)
                    {
                        c.Write("  \"" + each.Name + "\"");
                    }

                    continue;
                }

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string typed = c.Input.Text.Trim();
                    bool isNone = string.Equals(typed, "None", StringComparison.OrdinalIgnoreCase);

                    if (isNone)
                    {
                        if (!pageSetupOnly)
                        {
                            c.Write(CadTexts.Get("cmd.plot.can-not-use-none-device-for"));
                            yield break;
                        }

                        chosen = null;
                        device = "None";
                        break;
                    }

                    bool builtIn =
                        string.Equals(typed, CadPlotSettings.PdfDevice, StringComparison.OrdinalIgnoreCase)
                        || CadPlotSettings.IsRasterDevice(typed);
                    CadPlotPrinter printer = builtIn ? null : PrinterNamed(printers, typed);

                    if (!builtIn && printer == null)
                    {
                        c.Write(CadTexts.Format("cmd.plot.not-found", typed));
                        continue;
                    }

                    chosen = printer;
                    device = typed;
                }
                else
                {
                    if (string.Equals(device, "None", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!pageSetupOnly)
                        {
                            c.Write(CadTexts.Get("cmd.plot.can-not-use-none-device-for"));
                            yield break;
                        }

                        chosen = null;
                    }
                    else
                    {
                        chosen = PrinterNamed(printers, device);
                    }
                }

                break;
            }

            IReadOnlyList<CadPaper> sheets = null;

            if (chosen != null)
            {
                // The sheets are the printer's own, and the plot stays on a sheet of its size where it has one.
                sheets = chosen.Papers();
                settings.UsePrinter(chosen.Name);
                settings.Paper = CadPaper.ClosestIn(
                    sheets,
                    settings.Paper.IsPixels ? CadPaper.Default : settings.Paper
                );
            }
            else if (pageSetupOnly && string.Equals(device, "None", StringComparison.OrdinalIgnoreCase))
            {
                settings.UseNoneDevice();
            }
            else
            {
                settings.UseDevice(device);
            }

            WithOutputOptions(c, settings);

            if (detailed)
            {
                bool cancelled = false;

                foreach (CadPrompt prompt in PlotDetails(c, space, settings, sheets, wasTurned, () => cancelled = true))
                {
                    yield return prompt;
                }

                if (cancelled)
                {
                    yield break;
                }
            }

            if (pageSetupOnly)
            {
                c.Apply(CadPlotSettings.Planned(space), settings.EditOf(space, DisplayOf(c, space)));
                yield break;
            }

            string file = null;

            if (chosen != null)
            {
                // A printer prints; a file is not written through a printer's driver, as the Plot dialog says.
                while (true)
                {
                    yield return CadPrompt
                        .ForKeyword(CadTexts.Get("cmd.plot.write-the-plot-to-a-file"), PlotYesNo, "N")
                        .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                    if (!c.Input.Is("Yes"))
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.plot.plot-to-file-is-not-supported"));
                }
            }
            else
            {
                string extension = PlotExtension(settings.DeviceName);
                string offered = Path.ChangeExtension(PlotFileName(c.Document, space), extension);
                yield return PlotFilePrompt(offered);
                file = ResolvePlotFile(c, offered, extension);
            }

            bool save;
            bool asksShadeQuality =
                space.IsModel
                && (
                    settings.ShadePlot == DxfPlotSettingsShadePlotType.VisualStyle
                    || settings.ShadePlot == DxfPlotSettingsShadePlotType.Rendered
                );

            if (asksShadeQuality)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.save-changes-to-page-setup-or"),
                    new[] { "Yes", "No", "Quality" },
                    "N"
                );

                if (c.Input.Is("Quality"))
                {
                    foreach (CadPrompt prompt in PlotShadeQuality(c, settings))
                    {
                        yield return prompt;
                    }

                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.plot.save-changes-to-page-setup"),
                        PlotYesNo,
                        "No"
                    );
                    save = c.Input.Is("Yes");
                }
                else
                {
                    save = c.Input.Is("Yes");
                }
            }
            else
            {
                // AutoCAD writes these two with a one-letter default, the first with a question mark after its keywords and no colon.
                yield return CadPrompt
                    .ForKeyword(CadTexts.Get("cmd.plot.save-changes-to-page-setup-2"), PlotYesNo, "N")
                    .WithWordsAfterKeywords("?")
                    .WithoutColon()
                    .Refusing(CadTexts.Get("cmd.common.yes-or-no"));
                save = c.Input.Is("Yes");
            }

            yield return CadPrompt
                .ForKeyword(CadTexts.Get("cmd.plot.proceed-with-plot"), PlotYesNo, "Y")
                .Refusing(CadTexts.Get("cmd.common.yes-or-no"));
            bool proceed = !c.Input.Is("No");
            DisplayBox display = DisplayOf(c, space);

            if (save)
            {
                c.Apply(CadPlotSettings.Planned(space), settings.EditOf(space, display));
            }

            if (!proceed)
            {
                yield break;
            }

            if (settings.Area == CadPlotArea.Window && !settings.HasValidWindow)
            {
                c.Write(CadTexts.Get("cmd.plot.invalid-window"));
                yield break;
            }

            CadPlotPage page = CadPlotPage.Compute(c.Document, space, settings, display);

            if (page.IsEmpty)
            {
                c.Write(CadTexts.Get("cmd.plot.nothing-to-plot-the-plot-area"));
                yield break;
            }

            string area = settings.IsRaster
                ? CadTexts.Format(
                    "cmd.plot.effective-plotting-area-pixels",
                    Mm(page.Area.Width * page.Scale),
                    Mm(page.Area.Height * page.Scale)
                )
                : CadTexts.Format(
                    "cmd.plot.effective-plotting-area",
                    Mm(page.Area.Width * page.Scale),
                    Mm(page.Area.Height * page.Scale)
                );

            if (chosen != null && file == null)
            {
                // The window prints it and says where it went, or why it did not.
                c.Write(area);

                if (!c.Session.Request("-PLOT", c.Document, new CadPlotJob(space, settings, display, null)))
                {
                    c.Write(CadTexts.Get("cmd.plot.printing-needs-the-windows-printers-nothing"));
                }

                yield break;
            }

            var plotJob = new CadPlotJob(space, settings, display, file);

            if (!c.Session.Request("-PLOT", c.Document, plotJob))
            {
                c.Write(
                    settings.IsRaster
                        ? CadTexts.Get("cmd.plot.plotting-to-a-file-needs-the-windows-image-writer")
                        : CadTexts.Get("cmd.plot.plotting-to-a-file-needs-the-windows-pdf-writer")
                );
                yield break;
            }

            if (plotJob.Failed)
            {
                yield break;
            }

            c.Write(area);
            c.Write(CadTexts.Format("cmd.plot.plot-written-to", file));
        }

        /// <summary>
        /// What a plot of <see cref="CadPlotArea.Display"/> takes of a space: the live view of the space (the canvas's view
        /// where <paramref name="space"/> is the current space of <paramref name="document"/>, else the view the window keeps
        /// of that space via <see cref="CadCommandSession.ViewOfSpace"/>) when <paramref name="document"/> is the session's
        /// open drawing, else for a layout its saved view from paper-space viewport 1 (centre via
        /// <see cref="CadViewports.FromView"/>, view height and aspect), as AutoCAD 2021 plots the live view for PLOT,
        /// -EXPORT and PUBLISH of an open drawing and viewport 1's saved view for a closed or never-shown layout; empty, the
        /// space's extents, where none is kept.
        /// </summary>
        internal static DisplayBox DisplayOf(CadCommandSession session, CadDocument document, CadSpace space)
        {
            bool open = session != null && ReferenceEquals(document, session.Document);
            CadView view =
                !open ? null
                : ReferenceEquals(space, document.CurrentSpace) ? session.View
                : session.ViewOfSpace?.Invoke(space);

            if (view != null)
            {
                return view.VisibleBox;
            }

            return SavedLayoutView(space, open ? session.View : null);
        }

        private static DisplayBox DisplayOf(CadCommandContext c, CadSpace space) =>
            DisplayOf(c.Session, c.Document, space);

        /// <summary>
        /// Reads the saved centre and view height of a layout's paper-space viewport 1 (<see cref="DxfViewport.Number"/> == 1).
        /// Returns false for model space or a layout with no valid, finite viewport 1.
        /// </summary>
        internal static bool TrySavedLayoutView(
            CadSpace space,
            out GeoPoint2 center,
            out double height,
            out DxfViewport sheet
        )
        {
            center = default;
            height = 0.0;
            sheet = null;

            if (space == null || space.IsModel || space.Layout == null)
            {
                return false;
            }

            DxfViewport found = space.Layout.GetViewports().FirstOrDefault(v => v.Number == 1 && !v.IsErased);

            if (found == null || !(found.ViewHeight > 0.0) || !Guard.IsFinite(found.ViewHeight))
            {
                return false;
            }

            GeoPoint2 resolved = CadViewports.FromView(found, found.ViewCenter);

            if (!Guard.IsFinite(resolved.X) || !Guard.IsFinite(resolved.Y))
            {
                return false;
            }

            center = resolved;
            height = found.ViewHeight;
            sheet = found;
            return true;
        }

        /// <summary>
        /// The saved view of a layout's paper-space viewport 1: a box of its view height and aspect (<c>Width / Height</c>,
        /// falling back to <paramref name="referenceView"/>'s aspect or 1:1) centred on
        /// <see cref="CadViewports.FromView"/> of its <c>ViewCenter</c>. Empty for model space or a layout with no valid
        /// viewport 1.
        /// </summary>
        internal static DisplayBox SavedLayoutView(CadSpace space, CadView referenceView = null)
        {
            if (!TrySavedLayoutView(space, out GeoPoint2 center, out double height, out DxfViewport sheet))
            {
                return DisplayBox.Empty;
            }

            double aspect =
                sheet.Width > 0.0
                && sheet.Height > 0.0
                && !double.IsInfinity(sheet.Width)
                && !double.IsInfinity(sheet.Height)
                    ? sheet.Width / sheet.Height
                : referenceView != null && referenceView.Width > 0.0 && referenceView.Height > 0.0
                    ? referenceView.Width / referenceView.Height
                : 1.0;
            double halfHeight = height / 2.0;
            double halfWidth = halfHeight * aspect;
            return new DisplayBox(
                center.X - halfWidth,
                center.Y - halfHeight,
                center.X + halfWidth,
                center.Y + halfHeight
            );
        }

        /// <summary>The printer of Windows of a name, letters of either case the same; null for none, or where the name is empty.</summary>
        private static CadPlotPrinter PrinterNamed(IReadOnlyList<CadPlotPrinter> printers, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (CadPlotPrinter printer in printers)
            {
                if (string.Equals(printer.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return printer;
                }
            }

            return null;
        }

        /// <summary>The prompts of -PLOT's detailed configuration after the device, each setting what it asks.</summary>
        private static IEnumerable<CadPrompt> PlotDetails(
            CadCommandContext c,
            CadSpace space,
            CadPlotSettings settings,
            IReadOnlyList<CadPaper> sheets,
            bool wasTurned,
            Action cancel
        )
        {
            foreach (CadPrompt prompt in PlotPaperSize(c, settings, sheets))
            {
                yield return prompt;
            }

            double oldUnit = settings.PaperUnitsKind == DxfPlotPaperUnit.Inches ? 25.4 : 1.0;
            bool nonePixels = settings.IsNoneDevice && settings.NoneMedia != null && settings.NoneMedia.IsPixels;
            bool inches;
            string units;

            if (nonePixels)
            {
                settings.PaperUnitsKind = DxfPlotPaperUnit.Pixels;
                inches = false;
                units = "pixels";
            }
            else if (settings.IsRaster)
            {
                // An image is measured in pixels alone, as AutoCAD's raster devices are.
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.enter-paper-units"),
                    new[] { "Pixels" },
                    "Pixels"
                );
                inches = false;
                units = "Pixels";
            }
            else
            {
                bool measurementInches =
                    CadHeaderDefaults.MeasurementOf(c.Document.Database) == DxfMeasurementValue.English;
                string defaultPaperUnit = measurementInches ? "Inches" : "Millimeters";
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.enter-paper-units"),
                    new[] { "Inches", "Millimeters" },
                    defaultPaperUnit
                );
                inches = c.Input.IsNone ? measurementInches : c.Input.Is("Inches");
                settings.PaperUnitsKind = inches ? DxfPlotPaperUnit.Inches : DxfPlotPaperUnit.Millimeters;
                double newUnit = inches ? 25.4 : 1.0;

                if (oldUnit != newUnit)
                {
                    // AutoCAD keeps the plot scale ratio in the new paper units (e.g. 1:2 MM stays 1:2 Inches).
                    bool wasStandard = settings.UseStandardScale;
                    settings.PaperUnits = settings.PaperUnits * (newUnit / oldUnit);
                    settings.UseStandardScale = wasStandard;
                }

                units = inches ? "Inches" : "Millimeters";
            }

            if (!settings.IsRaster)
            {
                // AutoCAD derives the default orientation from the previous PlotRotation against the new sheet's aspect.
                settings.Landscape = (settings.Paper.Width >= settings.Paper.Height) != wasTurned;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.plot.enter-drawing-orientation"),
                new[] { "Portrait", "Landscape" },
                settings.Landscape ? "Landscape" : "Portrait"
            );
            settings.Landscape = c.Input.IsNone ? settings.Landscape : c.Input.Is("Landscape");
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.plot.plot-upside-down"),
                PlotYesNo,
                settings.UpsideDown ? "Yes" : "No"
            );
            settings.UpsideDown = c.Input.IsNone ? settings.UpsideDown : c.Input.Is("Yes");

            string[] areas = space.IsModel
                ? new[] { "Display", "Extents", "Limits", "View", "Window" }
                : new[] { "Display", "Extents", "Layout", "View", "Window" };
            CadPlotArea current =
                space.IsModel && settings.Area == CadPlotArea.Layout ? CadPlotArea.Extents : settings.Area;
            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.plot.enter-plot-area"), areas, current.ToString());

            if (!c.Input.IsNone)
            {
                settings.Area = (CadPlotArea)Enum.Parse(typeof(CadPlotArea), c.Input.Text);
            }

            if (settings.Area == CadPlotArea.View)
            {
                // As AutoCAD asks it, with views or none: a name not among the drawing's, or none, asks again.
                IReadOnlyList<string> views = CadPlotSettings.ViewNames(c.Document, space);

                while (true)
                {
                    yield return CadPrompt
                        .ForString(
                            CadTexts.Get("cmd.plot.enter-view-name"),
                            settings.ViewName.Length > 0 ? settings.ViewName : null
                        )
                        .ShowingEmptyDefault()
                        .AllowingSpaces();
                    string typed =
                        c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : settings.ViewName;

                    if (typed.Length == 0)
                    {
                        c.Write(CadTexts.Get("cmd.plot.no-view-specified-you-must-enter"));
                        continue;
                    }

                    string found = views.FirstOrDefault(v =>
                        string.Equals(v, typed, StringComparison.OrdinalIgnoreCase)
                    );

                    if (found == null)
                    {
                        c.Write(CadTexts.Format("cmd.plot.not-found", typed));
                        continue;
                    }

                    settings.ViewName = found;
                    break;
                }
            }

            if (settings.Area == CadPlotArea.Window)
            {
                DisplayBox window = settings.Window;
                GeoPoint2 first = window.IsEmpty ? default(GeoPoint2) : new GeoPoint2(window.MinX, window.MinY);
                GeoPoint2 second = window.IsEmpty ? default(GeoPoint2) : new GeoPoint2(window.MaxX, window.MaxY);
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.plot.enter-lower-left-corner-of-window"),
                    null,
                    null,
                    Corner(first)
                );
                GeoPoint2? given = c.Input.IsPoint ? c.Input.Point : (GeoPoint2?)null;
                GeoPoint2? givenPicked =
                    c.Input.IsPoint && c.Input.Text == null && !c.Input.IsTypedPoint ? given : null;

                // Picks are model points only where the plotted space is the one worked in; of another space they are its own.
                bool through = ReferenceEquals(space, c.Document.CurrentSpace);
                first = c.Input.IsPoint && through ? OnPaper(c.Document, c.Input, null, default) : given ?? first;
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.plot.enter-upper-right-corner-of-window"),
                    given ?? first,
                    null,
                    Corner(second)
                );
                second = c.Input.IsPoint
                    ? (through ? OnPaper(c.Document, c.Input, givenPicked, first) : c.Input.Point)
                    : second;

                if (first.X == 0.0 && first.Y == 0.0 && second.X == 0.0 && second.Y == 0.0)
                {
                    // AutoCAD 2021 cancels -PAGESETUP and detailed -PLOT right after (0,0)-(0,0) without saving or plotting.
                    cancel();
                    yield break;
                }

                settings.Window = new DisplayBox(
                    Math.Min(first.X, second.X),
                    Math.Min(first.Y, second.Y),
                    Math.Max(first.X, second.X),
                    Math.Max(first.Y, second.Y)
                );
            }

            double unit = inches ? 25.4 : 1.0;

            foreach (CadPrompt prompt in PlotScale(c, settings, unit, units))
            {
                yield return prompt;
            }

            while (true)
            {
                // A plot of the layout's own area is not centred: AutoCAD offers no Center for it.
                bool centres = settings.Area != CadPlotArea.Layout;
                string offset =
                    centres && settings.Centered
                        ? "Center"
                        : Mm(settings.OffsetX / unit) + "," + Mm(settings.OffsetY / unit);
                yield return centres
                    ? CadPrompt.ForKeywordOrText(
                        CadTexts.Get("cmd.plot.enter-plot-offset-x-y-or"),
                        new[] { "Center" },
                        offset
                    )
                    : CadPrompt.ForString(CadTexts.Get("cmd.plot.enter-plot-offset-x-y"), offset);

                if (centres && c.Input.Is("Center"))
                {
                    settings.Centered = true;
                }
                else if (c.Input.Kind == CadInputKind.Text)
                {
                    if (
                        !TryPair(c.Input.Text, out double x, out double y)
                        || !Guard.IsFinite(x * unit)
                        || !Guard.IsFinite(y * unit)
                    )
                    {
                        c.Write(CadTexts.Format("cmd.plot.not-a-valid-offset", c.Input.Text.Trim()));
                        continue;
                    }

                    settings.Centered = false;
                    settings.OffsetX = x * unit;
                    settings.OffsetY = y * unit;
                }

                break;
            }

            foreach (CadPrompt prompt in PlotStyles(c, settings))
            {
                yield return prompt;
            }

            if (space.IsModel)
            {
                string defaultShade =
                    settings.ShadePlot == DxfPlotSettingsShadePlotType.Wireframe ? "Legacy wireframe" // not translated: a keyword, or the name of a visual style
                    : settings.ShadePlot == DxfPlotSettingsShadePlotType.Hidden ? "Legacy hidden" // not translated: a keyword, or the name of a visual style
                    : settings.ShadePlot == DxfPlotSettingsShadePlotType.VisualStyle ? "Visual styles" // not translated: a keyword, or the name of a visual style
                    : settings.ShadePlot == DxfPlotSettingsShadePlotType.Rendered ? "Rendered"
                    : "As displayed"; // not translated: a keyword, or the name of a visual style
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.enter-shade-plot-setting"),
                    new[] { "As displayed", "legacy Wireframe", "legacy Hidden", "Visual styles", "Rendered" },
                    defaultShade
                );

                if (!c.Input.IsNone)
                {
                    settings.ShadePlot =
                        c.Input.Is("legacy Wireframe") ? DxfPlotSettingsShadePlotType.Wireframe
                        : c.Input.Is("legacy Hidden") ? DxfPlotSettingsShadePlotType.Hidden
                        : c.Input.Is("Visual styles") ? DxfPlotSettingsShadePlotType.VisualStyle
                        : c.Input.Is("Rendered") ? DxfPlotSettingsShadePlotType.Rendered
                        : DxfPlotSettingsShadePlotType.AsDisplayed;

                    if (settings.ShadePlot == DxfPlotSettingsShadePlotType.VisualStyle)
                    {
                        foreach (CadPrompt prompt in PlotVisualStyle(c, settings))
                        {
                            yield return prompt;
                        }
                    }
                }
            }
            else
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.scale-lineweights-with-plot-scale"),
                    PlotYesNo,
                    settings.ScaleLineweights ? "Yes" : "No"
                );
                settings.ScaleLineweights = c.Input.IsNone ? settings.ScaleLineweights : c.Input.Is("Yes");

                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.plot-paper-space-first"),
                    PlotYesNo,
                    settings.PlotPaperSpaceFirst ? "Yes" : "No"
                );
                settings.PlotPaperSpaceFirst = c.Input.IsNone ? settings.PlotPaperSpaceFirst : c.Input.Is("Yes");

                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.plot.hide-paperspace-objects"),
                    PlotYesNo,
                    settings.HidePaperSpaceObjects ? "Yes" : "No"
                );
                settings.HidePaperSpaceObjects = c.Input.IsNone ? settings.HidePaperSpaceObjects : c.Input.Is("Yes");
            }
        }

        /// <summary>"Enter paper size or [?]", a sheet for the PDF device, an image's size for a raster one, AutoCAD's 46 media for None, or a printer's own list for Windows printers.</summary>
        private static IEnumerable<CadPrompt> PlotPaperSize(
            CadCommandContext c,
            CadPlotSettings settings,
            IReadOnlyList<CadPaper> sheets = null
        )
        {
            while (true)
            {
                string offered =
                    settings.IsNoneDevice ? (settings.NoneMedia?.Label ?? settings.Paper.Label)
                    : sheets == null ? settings.Paper.Label
                    : settings.Paper.Name;
                yield return CadPrompt
                    .ForKeywordOrText(CadTexts.Get("cmd.plot.enter-paper-size-or"), new[] { "?" }, offered)
                    .AllowingSpaces();

                if (c.Input.Is("?"))
                {
                    c.Write(CadTexts.Get("cmd.plot.available-media-sizes"));

                    if (settings.IsNoneDevice)
                    {
                        foreach (CadPlotSettings.NoneMediaEntry each in CadPlotSettings.NoneDeviceMedia)
                        {
                            c.Write("  \"" + each.Label + "\"");
                        }
                    }
                    else
                    {
                        foreach (
                            CadPaper each in sheets ?? (settings.IsRaster ? CadPaper.PixelSizes : CadPaper.Standard)
                        )
                        {
                            c.Write("  \"" + (sheets == null ? each.Label : each.Name) + "\"");
                        }
                    }

                    continue;
                }

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string typed = c.Input.Text.Trim();

                    if (settings.IsNoneDevice)
                    {
                        CadPlotSettings.NoneMediaEntry noneEntry = CadPlotSettings.FindNoneMedia(typed);

                        if (noneEntry == null)
                        {
                            c.Write(CadTexts.Format("cmd.plot.not-found", typed));
                            continue;
                        }

                        settings.NoneMedia = noneEntry;
                        settings.Paper = noneEntry.Paper;
                        break;
                    }

                    // A raster device takes an image's size, the listed ones or the user's own "2480 x 1754".
                    CadPaper paper = settings.IsRaster
                        ? PixelsNamed(typed)
                        : PaperNamed(typed, sheets ?? CadPaper.Standard);

                    if (paper == null)
                    {
                        c.Write(CadTexts.Format("cmd.plot.not-found", typed));
                        continue;
                    }

                    settings.Paper = paper;
                }

                break;
            }
        }

        /// <summary>"Enter plot scale (Plotted Millimeters=Drawing Units) or [Fit]", in the paper units given.</summary>
        private static IEnumerable<CadPrompt> PlotScale(
            CadCommandContext c,
            CadPlotSettings settings,
            double unit,
            string units
        )
        {
            while (true)
            {
                double scalePaper = settings.PaperUnits / unit;
                string scale;

                if (settings.FitToPaper)
                {
                    scale = "Fit";
                }
                else if (settings.UseStandardScale)
                {
                    DxfStdScaleType std = CadPlotSettings.Standard(scalePaper, settings.DrawingUnits);
                    scale =
                        std != DxfStdScaleType.ScaleToFit
                            ? CadPlotSettings.StandardScaleLabel(std)
                            : Number(scalePaper) + "=" + Number(settings.DrawingUnits);
                }
                else
                {
                    scale = Number(scalePaper) + "=" + Number(settings.DrawingUnits);
                }

                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Format("cmd.plot.enter-plot-scale-plotted-drawing-units", units),
                    new[] { "Fit" },
                    scale
                );

                if (c.Input.Is("Fit"))
                {
                    settings.FitToPaper = true;
                }
                else if (c.Input.Kind == CadInputKind.Text)
                {
                    if (
                        !TryRatio(c.Input.Text, out double paper, out double drawing)
                        || !Guard.IsFinite(paper * unit)
                        || !(paper * unit / drawing > 0.0)
                        || !Guard.IsFinite(paper * unit / drawing)
                    )
                    {
                        c.Write(CadTexts.Format("cmd.plot.not-a-valid-scale", c.Input.Text.Trim()));
                        continue;
                    }

                    settings.FitToPaper = false;
                    settings.PaperUnits = paper * unit;
                    settings.DrawingUnits = drawing;
                    settings.UseStandardScale = CadPlotSettings.Standard(paper, drawing) != DxfStdScaleType.ScaleToFit;
                }

                break;
            }
        }

        /// <summary>"Plot with plot styles?", "Enter plot style table name or [?] (enter . for none)" and "Plot with lineweights?".</summary>
        private static IEnumerable<CadPrompt> PlotStyles(CadCommandContext c, CadPlotSettings settings)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.plot.plot-with-plot-styles"),
                PlotYesNo,
                settings.PlotWithPlotStyles ? "Yes" : "No"
            );
            settings.PlotWithPlotStyles = c.Input.IsNone ? settings.PlotWithPlotStyles : c.Input.Is("Yes");

            string silent = CadShareProbe.Shared.Silence(c.Document.PlotStyleFolder);

            if (silent != null)
            {
                c.Write(silent);
            }

            while (true)
            {
                // The tables of the document's folder, the named ones (.stb) and then the colour-dependent ones (.ctb),
                // whichever the drawing plots by, then those beside the drawing, as AutoCAD 2021 lists them.
                IReadOnlyList<string> names = StyleTablesListed(
                    StyleTablesListed(
                        CadPlotStyleFolder
                            .Names(c.Document.PlotStyleFolder, true)
                            .Concat(CadPlotStyleFolder.Names(c.Document.PlotStyleFolder, false))
                            .ToList(),
                        c.Document.DrawingFolder,
                        true
                    ),
                    c.Document.DrawingFolder,
                    false
                );
                yield return CadPrompt
                    .ForKeywordOrText(
                        CadTexts.Get("cmd.plot.enter-plot-style-table-name-or"),
                        new[] { "?" },
                        settings.StyleSheet.Length == 0 ? null : settings.StyleSheet
                    )
                    .WithWordsAfterKeywords(CadTexts.Join(" ", CadTexts.Get("cmd.plot.enter-for-none")))
                    .ShowingEmptyDefault()
                    .AllowingSpaces();

                if (c.Input.Is("?"))
                {
                    c.Write(CadTexts.Get("cmd.plot.available-plot-style-tables"));

                    foreach (string name in names)
                    {
                        c.Write("  \"" + name + "\"");
                    }

                    continue;
                }

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string typed = c.Input.Text.Trim();

                    if (typed == ".")
                    {
                        settings.StyleSheet = string.Empty;
                        settings.PlotWithPlotStyles = false;
                        break;
                    }

                    string chosen = StyleTableTyped(c.Document, typed);

                    if (chosen == null)
                    {
                        c.Write(CadTexts.Format("cmd.plot.not-found", typed));
                        continue;
                    }

                    settings.StyleSheet = chosen;
                }

                break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.plot.plot-with-lineweights"),
                PlotYesNo,
                settings.PlotLineweights ? "Yes" : "No"
            );
            settings.PlotLineweights = c.Input.IsNone ? settings.PlotLineweights : c.Input.Is("Yes");
        }

        /// <summary>
        /// The tables a list of plot style tables shows: those of the plot style folder, then those beside the drawing's file
        /// that the folder has none of the name of (AutoCAD 2021, c56: <c>-PLOT</c>'s <c>?</c> writes <c>c56side.ctb</c>
        /// after the folder's tables).
        /// </summary>
        /// <param name="folder">The names of the plot style folder.</param>
        /// <param name="drawingFolder">The folder of the drawing's file; null for a drawing with none.</param>
        /// <param name="named">True for named tables (.stb), false for colour-dependent ones (.ctb).</param>
        internal static IReadOnlyList<string> StyleTablesListed(
            IReadOnlyList<string> folder,
            string drawingFolder,
            bool named
        )
        {
            // Names(null) would give the built-in tables.
            if (string.IsNullOrEmpty(drawingFolder))
            {
                return folder;
            }

            var names = new List<string>(folder);
            var listed = new HashSet<string>(folder, StringComparer.OrdinalIgnoreCase);
            names.AddRange(CadPlotStyleFolder.Names(drawingFolder, named).Where(n => !listed.Contains(n)));
            return names;
        }

        // The table a typed name means; null for none. AutoCAD 2021: a name that ends in neither .ctb nor .stb takes the
        // extension of the drawing's kind, and one that does may be of either kind. A table of the folder is known by its
        // file's name, letters of either case the same, and kept as the folder spells it. A full path is kept as typed, and
        // is known by a file at that path or by the file's name alone.
        private static string StyleTableTyped(CadDocument document, string typed)
        {
            bool named = typed.EndsWith(CadPlotStyleSheet.NamedExtension, StringComparison.OrdinalIgnoreCase);
            string file = typed;

            if (
                !named && !typed.EndsWith(CadPlotStyleSheet.ColorDependentExtension, StringComparison.OrdinalIgnoreCase)
            )
            {
                named = !document.Database.PlotStyleMode;
                file += named ? CadPlotStyleSheet.NamedExtension : CadPlotStyleSheet.ColorDependentExtension;
            }

            bool path = CadPlotStyleFolder.IsFullPath(file);
            string leaf = path ? CadPlotStyleFolder.Leaf(file) : file;
            string found = null;

            // The plot style folder, then the folder of the drawing, a path to nowhere being its file's name alone.
            foreach (
                string name in CadPlotStyleFolder
                    .Names(document.PlotStyleFolder, named)
                    .Concat(
                        document.DrawingFolder == null
                            ? Enumerable.Empty<string>()
                            : CadPlotStyleFolder.Names(document.DrawingFolder, named)
                    )
            )
            {
                if (string.Equals(name, leaf, StringComparison.OrdinalIgnoreCase))
                {
                    found = found ?? name;
                }
            }

            if (!path)
            {
                return found;
            }

            return found != null || (CadShareProbe.Shared.Answers(file, CadShareProbe.CommandWait) && File.Exists(file))
                ? file
                : null;
        }

        private static CadSpace SpaceNamed(CadDocument document, string name)
        {
            foreach (CadSpace each in document.Spaces)
            {
                if (string.Equals(each.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return each;
                }
            }

            return null;
        }

        /// <summary>A sheet of the list by its label, its name, or the name a DXF keeps, letters of either case the same.</summary>
        private static CadPaper PaperNamed(string typed, IReadOnlyList<CadPaper> sheets)
        {
            foreach (CadPaper paper in sheets)
            {
                if (
                    string.Equals(typed, paper.Label, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, paper.Name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, paper.CanonicalName, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return paper;
                }
            }

            return null;
        }

        /// <summary>The extension of a plotter's file: .png, .jpg or .pdf.</summary>
        internal static string PlotExtension(string device) =>
            string.Equals(device, CadPlotSettings.PngDevice, StringComparison.OrdinalIgnoreCase) ? ".png"
            : string.Equals(device, CadPlotSettings.JpgDevice, StringComparison.OrdinalIgnoreCase) ? ".jpg"
            : ".pdf";

        /// <summary>
        /// The size of an image typed at -PLOT's paper size: a listed one by its label or name, or the user's own as
        /// "2480 x 1754", "2480x1754" or "2480 x 1754 Pixels", each side 16 to 8 000; null for none.
        /// </summary>
        private static CadPaper PixelsNamed(string typed)
        {
            foreach (CadPaper paper in CadPaper.PixelSizes)
            {
                if (
                    string.Equals(typed, paper.Label, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, paper.Name, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return paper;
                }
            }

            string size = typed.Trim();

            if (size.EndsWith("Pixels", StringComparison.OrdinalIgnoreCase))
            {
                size = size.Substring(0, size.Length - "Pixels".Length);
            }

            string[] sides = size.Split(new[] { 'x', 'X' }, StringSplitOptions.None);

            if (
                sides.Length == 2
                && int.TryParse(sides[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int width)
                && int.TryParse(sides[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int height)
                && width >= CadPaper.MinPixels
                && width <= CadPaper.MaxPixels
                && height >= CadPaper.MinPixels
                && height <= CadPaper.MaxPixels
            )
            {
                return CadPaper.Pixels(width, height);
            }

            return null;
        }

        /// <summary>The file a plot is offered as: the drawing's name and the space's beside the drawing, in Documents for a drawing of no file.</summary>
        private static string PlotFileName(CadDocument document, CadSpace space)
        {
            string folder = document.HasFile
                ? Path.GetDirectoryName(document.FileName)
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string name = CadPublishList.SafeFileName(
                Path.GetFileNameWithoutExtension(document.Title) + "-" + space.Name
            );
            return Path.Combine(folder ?? string.Empty, name + ".pdf");
        }

        private static readonly string[] PlotVisualStyleKeywords =
        {
            "Wireframe",
            "Hidden",
            "Realistic",
            "Conceptual",
            "Shaded",
            "shade with Edges", // not translated: a keyword, or the name of a visual style
            "shades of Grey", // not translated: a keyword, or the name of a visual style
            "SKetchy",
            "X-ray",
            "Other",
        };

        private static readonly (string Keyword, string Name)[] StandardVisualStyles =
        {
            ("Wireframe", "Wireframe"),
            ("Hidden", "Hidden"),
            ("Realistic", "Realistic"),
            ("Conceptual", "Conceptual"),
            ("Shaded", "Shaded"),
            ("shade with Edges", "Shaded with edges"), // not translated: a keyword, or the name of a visual style
            ("shades of Grey", "Shades of Gray"), // not translated: a keyword, or the name of a visual style
            ("SKetchy", "Sketchy"),
            ("X-ray", "X-Ray"),
        };

        /// <summary>Sub-prompt after choosing Visual styles for Model's shade plot setting.</summary>
        private static IEnumerable<CadPrompt> PlotVisualStyle(CadCommandContext c, CadPlotSettings settings)
        {
            string defaultStyle = VisualStylePromptDefault(settings.ShadePlotVisualStyle);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                PlotVisualStyleKeywords,
                defaultStyle
            );

            if (c.Input.Is("Other"))
            {
                List<string> available = AvailableVisualStyles(c.Document.Database);

                while (true)
                {
                    yield return CadPrompt
                        .ForKeywordOrText(CadTexts.Get("cmd.plot.enter-a-visual-style-name-or"), new[] { "?" }, null)
                        .AllowingSpaces();

                    if (c.Input.Is("?"))
                    {
                        foreach (string styleName in available)
                        {
                            c.Write("  \"" + styleName + "\"");
                        }

                        continue;
                    }

                    string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;
                    string found = available.FirstOrDefault(v =>
                        string.Equals(v, typed, StringComparison.OrdinalIgnoreCase)
                    );

                    if (found == null)
                    {
                        c.Write(CadTexts.Format("cmd.plot.the-visual-style-does-not-exist", typed));
                        continue;
                    }

                    settings.ShadePlotVisualStyle = found;
                    yield break;
                }
            }

            if (c.Input.IsNone)
            {
                settings.ShadePlotVisualStyle = defaultStyle;
                yield break;
            }

            foreach ((string Keyword, string Name) entry in StandardVisualStyles)
            {
                if (c.Input.Is(entry.Keyword))
                {
                    settings.ShadePlotVisualStyle = entry.Name;
                    yield break;
                }
            }

            settings.ShadePlotVisualStyle = "Realistic";
        }

        private static string VisualStylePromptDefault(string saved)
        {
            if (string.IsNullOrEmpty(saved))
            {
                return "Realistic";
            }

            foreach ((string Keyword, string Name) entry in StandardVisualStyles)
            {
                if (string.Equals(saved, entry.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Name;
                }
            }

            if (string.Equals(saved, "3dWireframe", StringComparison.OrdinalIgnoreCase))
            {
                return "Wireframe";
            }

            if (string.Equals(saved, "3dHidden", StringComparison.OrdinalIgnoreCase))
            {
                return "Hidden";
            }

            return "Realistic";
        }

        private static List<string> AvailableVisualStyles(DxfDatabase database)
        {
            var names = new List<string>();

            foreach ((string Keyword, string Name) entry in StandardVisualStyles)
            {
                names.Add(entry.Name);
            }

            DxfDBDictionary dict = database?.VisualStyleDictionary;

            if (dict != null)
            {
                foreach (DxfDBDictionaryEntry entry in dict)
                {
                    if (
                        !string.IsNullOrEmpty(entry.Key)
                        && !entry.Key.StartsWith("2d", StringComparison.OrdinalIgnoreCase)
                        && !entry.Key.StartsWith("3d", StringComparison.OrdinalIgnoreCase)
                        && !names.Exists(n => string.Equals(n, entry.Key, StringComparison.OrdinalIgnoreCase))
                    )
                    {
                        names.Add(entry.Key);
                    }
                }
            }

            names.Sort(
                (a, b) =>
                {
                    int byName = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a, b);
                }
            );
            return names;
        }

        /// <summary>"Enter shade plot quality" and optional "Enter custom dpi" for Model Visual styles / Rendered.</summary>
        private static IEnumerable<CadPrompt> PlotShadeQuality(CadCommandContext c, CadPlotSettings settings)
        {
            string defaultQuality =
                settings.ShadePlotResLevel == DxfShadePlotResLevel.Draft ? "Draft"
                : settings.ShadePlotResLevel == DxfShadePlotResLevel.Preview ? "Preview"
                : settings.ShadePlotResLevel == DxfShadePlotResLevel.Presentation ? "Presentation"
                : settings.ShadePlotResLevel == DxfShadePlotResLevel.Maximum ? "Maximum"
                : settings.ShadePlotResLevel == DxfShadePlotResLevel.Custom ? "Custom"
                : "Normal";
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.plot.enter-shade-plot-quality"),
                new[] { "Draft", "Preview", "Normal", "pResentation", "Maximum", "Custom" },
                defaultQuality
            );

            if (!c.Input.IsNone)
            {
                settings.ShadePlotResLevel =
                    c.Input.Is("Draft") ? DxfShadePlotResLevel.Draft
                    : c.Input.Is("Preview") ? DxfShadePlotResLevel.Preview
                    : c.Input.Is("pResentation") ? DxfShadePlotResLevel.Presentation
                    : c.Input.Is("Maximum") ? DxfShadePlotResLevel.Maximum
                    : c.Input.Is("Custom") ? DxfShadePlotResLevel.Custom
                    : DxfShadePlotResLevel.Normal;
            }

            if (settings.ShadePlotResLevel != DxfShadePlotResLevel.Custom)
            {
                yield break;
            }

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(
                        CadTexts.Get("cmd.plot.enter-custom-dpi"),
                        null,
                        settings.ShadePlotCustomDpi.ToString(CultureInfo.InvariantCulture)
                    )
                    .Refusing(CadTexts.Get("error.plot.requires-an-integer-between-100-and"));

                if (c.Input.IsNone)
                {
                    yield break;
                }

                int dpi = (int)Math.Round(c.Input.Number);

                if (dpi < 100 || dpi > 300)
                {
                    c.Write(CadTexts.Get("cmd.plot.requires-an-integer-between-100-and"));
                    continue;
                }

                settings.ShadePlotCustomDpi = (short)dpi;
                yield break;
            }
        }

        private static CadPrompt PlotFilePrompt(string offered) =>
            CadPrompt.ForString(CadTexts.Get("cmd.common.enter-file-name"), offered).AllowingSpaces();

        private static string ResolvePlotFile(CadCommandContext c, string offered, string extension)
        {
            string file =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0
                    ? c.Input.Text.Trim().Trim('"')
                    : offered;

            if (!string.IsNullOrEmpty(extension) && !file.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                file += extension;
            }

            if (!Path.IsPathRooted(file))
            {
                string folder = Path.GetDirectoryName(offered) ?? string.Empty;

                if (folder.Length > 0)
                {
                    file = Path.Combine(folder, file);
                }
            }

            return file;
        }

        /// <summary>
        /// A scale typed as <c>1=20</c>, <c>1:20</c>, single number (<c>2</c>, <c>0.5</c>), fraction (<c>1/2</c>,
        /// <c>1/2=1</c>) or architectural feet-and-inches (<c>1/8"=1'</c>, <c>1/8"=1'-0"</c>), parsed through
        /// <see cref="CadUnits.TryLength"/>.
        /// </summary>
        private static bool TryRatio(string typed, out double paper, out double drawing)
        {
            paper = 0.0;
            drawing = 0.0;
            string trimmed = (typed ?? string.Empty).Trim();

            if (trimmed.Length == 0)
            {
                return false;
            }

            string[] parts = trimmed.Split('=', ':');

            if (parts.Length == 1)
            {
                if (
                    !CadUnits.TryLength(trimmed, 2, out double factor)
                    || !(factor > 0.0)
                    || !Guard.IsFinite(factor)
                    || !Guard.IsFinite(1.0 / factor)
                )
                {
                    return false;
                }

                paper = 1.0;
                drawing = 1.0 / factor;
                return true;
            }

            if (parts.Length != 2)
            {
                return false;
            }

            string left = parts[0].Trim();
            string right = parts[1].Trim();

            if (
                !CadUnits.TryLength(left, 4, out double leftVal)
                || !CadUnits.TryLength(right, 4, out double rightVal)
                || !(leftVal > 0.0)
                || !(rightVal > 0.0)
                || !Guard.IsFinite(leftVal)
                || !Guard.IsFinite(rightVal)
            )
            {
                return false;
            }

            bool normalize =
                left.IndexOf('\'') >= 0
                || left.IndexOf('"') >= 0
                || left.IndexOf('/') >= 0
                || right.IndexOf('\'') >= 0
                || right.IndexOf('"') >= 0
                || right.IndexOf('/') >= 0;

            if (normalize)
            {
                double denom = rightVal / leftVal;

                if (!(denom > 0.0) || !Guard.IsFinite(denom))
                {
                    return false;
                }

                paper = 1.0;
                drawing = denom;
            }
            else
            {
                paper = leftVal;
                drawing = rightVal;
            }

            return true;
        }

        /// <summary>An offset typed as x,y, both finite.</summary>
        private static bool TryPair(string typed, out double x, out double y)
        {
            x = 0.0;
            y = 0.0;
            string[] parts = typed.Split(',');
            return parts.Length == 2
                && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                && !double.IsInfinity(x)
                && !double.IsInfinity(y)
                && !double.IsNaN(x)
                && !double.IsNaN(y);
        }

        private static string Corner(GeoPoint2 point) =>
            point.X.ToString("0.000000", CultureInfo.InvariantCulture)
            + ","
            + point.Y.ToString("0.000000", CultureInfo.InvariantCulture);

        private static string Mm(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
