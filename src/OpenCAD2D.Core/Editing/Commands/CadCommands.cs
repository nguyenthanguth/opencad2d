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
    /// The commands of C2, each a body of a few lines that asks AutoCAD's prompts in AutoCAD's words: the view commands here,
    /// the edit commands in CadCommands.Edit.cs, the draw commands in CadCommands.Draw.cs and the dimensions in
    /// CadCommands.Dimension.cs.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("ZOOM", Zoom));
            registry.Add(new CadCommand("PAN", Pan));
            registry.Add(new CadCommand("REGEN", Regen));
            registry.Add(new CadCommand("VIEWRES", Viewres));
            registry.Add(new CadCommand("PROPERTIES", c => Ask(c, "PROPERTIES")));
            registry.Add(new CadCommand("OPTIONS", c => Ask(c, "OPTIONS")));
            registry.Add(new CadCommand("CHECKUPDATES", c => Ask(c, "CHECKUPDATES")));
            registry.Add(new CadCommand("ABOUT", c => Ask(c, "ABOUT")));
            registry.Add(new CadCommand("LAYOUTWIZARD", LayoutWizard));
            registry.Add(new CadCommand("QSAVE", QuickSave));

            registry.Add(new CadCommand("MOVE", Move, true));
            registry.Add(new CadCommand("COPY", Copy, true));
            AddCopyModesTo(registry);
            AddSelectSimilarTo(registry);
            AddTextWindowTo(registry);
            AddHelpTo(registry);
            registry.Add(new CadCommand("ERASE", Erase, true));
            registry.Add(new CadCommand("SELECT", SelectObjectsOnly, true));
            registry.Add(new CadCommand("OOPS", Oops));
            AddWipeoutTo(registry);
            registry.Add(new CadCommand("ROTATE", Rotate, true));
            registry.Add(new CadCommand("SCALE", Scale, true));
            registry.Add(new CadCommand("MIRROR", Mirror, true));
            registry.Add(new CadCommand("MIRROR3D", Mirror3D, true));
            registry.Add(new CadCommand("EXPLODE", Explode, true));
            registry.Add(new CadCommand("XPLODE", XPlode, true));
            registry.Add(new CadCommand("MATCHPROP", MatchProperties, true));
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "MATCHMODE",
                        false,
                        0,
                        CadPropertyMatcher.AllMode,
                        s => MatchMode(s),
                        (c, v) => c.Remember(MatchModeKey, v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.Add(new CadCommand("LAYER", Layer));
            registry.Add(new CadCommand("-LAYER", LayerTyped));
            registry.Add(new CadCommand("LAYERCLOSE", LayerClose));
            registry.Add(new CadCommand("LAYERSTATE", LayerStateManager));
            registry.Add(new CadCommand("VIEW", ViewManager));
            registry.Add(new CadCommand("-VIEW", ViewTyped));
            registry.Add(new CadCommand("-OSNAP", OsnapTyped));
            registry.Add(new CadCommand("UNDO", Undo));
            registry.Add(new CadCommand("U", UndoOne));
            registry.Add(new CadCommand("REDO", Redo));
            registry.Add(new CadCommand("MREDO", MultiRedo));

            registry.Add(new CadCommand("LINE", Line));
            registry.Add(new CadCommand("PLINE", Polyline));
            registry.Add(new CadCommand("3DPOLY", Polyline3d));
            registry.Add(new CadCommand("CIRCLE", Circle));
            registry.Add(new CadCommand("ARC", Arc));
            registry.Add(new CadCommand("RECTANG", Rectangle));
            registry.Add(new CadCommand("TEXT", Text));
            registry.Add(new CadCommand("-TEXT", c => TextBody(c, true)));
            registry.Add(new CadCommand("DTEXT", Text));
            registry.Add(new CadCommand("MTEXT", MText));
            registry.Add(new CadCommand("MLEADER", MLeader));
            registry.Add(new CadCommand("MLEADERSTYLE", MLeaderStyleDialog));
            registry.Add(new CadCommand("LEADER", Leader));
            registry.Add(new CadCommand("QLEADER", QuickLeader));
            registry.Add(new CadCommand("TOLERANCE", FeatureControlFrame));
            registry.Add(new CadCommand("MVIEW", MView));
            registry.Add(new CadCommand("MSPACE", ModelSpaceThrough));
            registry.Add(new CadCommand("PSPACE", PaperSpace));

            registry.Add(new CadCommand("DIMLINEAR", DimLinear));
            registry.Add(new CadCommand("DIMALIGNED", DimAligned));
            registry.Add(new CadCommand("DIMROTATED", DimRotated));
            registry.Add(new CadCommand("DIMRADIUS", c => DimRadial(c, false)));
            registry.Add(new CadCommand("DIMDIAMETER", c => DimRadial(c, true)));
            registry.Add(new CadCommand("DIMANGULAR", DimAngular));
            registry.Add(new CadCommand("DIMARC", DimArc));
            registry.Add(new CadCommand("DIMCONTINUE", DimContinue));
            registry.Add(new CadCommand("DIMBASELINE", DimBaseline));
            registry.Add(new CadCommand("QDIM", QuickDimension));
            registry.Add(new CadCommand("DIMEDIT", DimEdit));
            registry.Add(new CadCommand("DIMTEDIT", DimTextEdit));
            registry.Add(new CadCommand("DIMSPACE", DimSpace));
            registry.Add(new CadCommand("DIMBREAK", DimBreak));
            registry.Add(new CadCommand("DIMORDINATE", DimOrdinate));
            registry.Add(new CadCommand("DIMJOGLINE", DimJogLine));
            registry.Add(new CadCommand("DIMJOGGED", DimJogged));
            registry.Add(new CadCommand("DIM", Dim));
            AddDimensionAssociationTo(registry);

            AddToggleCommands(registry);
            registry.Add(new CadCommand("ELLIPSE", Ellipse));
            registry.Add(new CadCommand("SPLINE", Spline));
            registry.Add(new CadCommand("BLEND", Blend));
            registry.Add(new CadCommand("POINT", Point));
            registry.Add(new CadCommand("LAYOUT", LayoutTyped));
            registry.Add(new CadCommand("DIST", Dist));
            registry.Add(new CadCommand("AREA", Area));
            registry.Add(new CadCommand("ID", Id));
            registry.Add(new CadCommand("LIST", ListObjects, true));
            registry.Add(new CadCommand("DBLIST", DbList));

            registry.Add(new CadCommand("XLINE", XLine));
            registry.Add(new CadCommand("RAY", Ray));
            registry.Add(new CadCommand("POLYGON", Polygon));
            registry.Add(new CadCommand("DONUT", Donut));
            registry.Add(new CadCommand("SELECTALL", SelectAll));
            registry.Add(new CadCommand("LAYOFF", LayerOff));
            registry.Add(new CadCommand("LAYON", c => LayersAll(c, false)));
            registry.Add(new CadCommand("LAYFRZ", LayerFreeze));
            registry.Add(new CadCommand("LAYTHW", c => LayersAll(c, true)));
            registry.Add(new CadCommand("LAYLCK", c => LayerLock(c, true)));
            registry.Add(new CadCommand("LAYULK", c => LayerLock(c, false)));
            registry.Add(new CadCommand("LAYISO", LayerIsolate, true));
            registry.Add(new CadCommand("LAYUNISO", LayerUnisolate));
            registry.Add(new CadCommand("LAYERP", LayerPrevious));
            registry.Add(new CadCommand("LAYERPMODE", LayerPreviousMode));
            AddLayerMergeTo(registry);
            AddLayerWalkTo(registry);
            AddLayerTranslateTo(registry);
            AddCadStandardsTo(registry);
            AddSheetSetFilesTo(registry);
            AddDesignCenterTo(registry);
            AddSheetSetsTo(registry);
            AddToolPalettesTo(registry);
            AddLayerCopyTo(registry);
            AddDimStyleTypedTo(registry);
            registry.Add(new CadCommand("VPLAYER", ViewportLayer));
            registry.Add(new CadCommand("LAYVPI", LayerViewportIsolate));
            registry.Add(new CadCommand("VPSCALE", ViewportScale));
            registry.Add(new CadCommand("SPACETRANS", SpaceTranslate));
            registry.Add(new CadCommand("VPCLIP", ViewportClip));
            registry.Add(new CadCommand("XCLIP", XClip, true));
            registry.Add(new CadCommand("-SCALELISTEDIT", ScaleListEdit));
            registry.Add(new CadCommand("SCALELISTEDIT", ScaleListDialog));
            registry.Add(new CadCommand("-OBJECTSCALE", ObjectScale, true));
            registry.Add(new CadCommand("OBJECTSCALE", ObjectScaleDialog, true));
            registry.Add(new CadCommand("AIOBJECTSCALEADD", AnnotationScaleAdd, true));
            registry.Add(new CadCommand("AIOBJECTSCALEREMOVE", AnnotationScaleRemove, true));
            registry.Add(new CadCommand("ANNORESET", AnnoReset, true));
            registry.Add(new CadCommand("ANNOUPDATE", AnnoUpdate, true));
            registry.Add(new CadCommand("MEASUREGEOM", MeasureGeom));
            registry.Add(new CadCommand("UNITS", Units));
            registry.Add(new CadCommand("-UNITS", UnitsTyped));
            registry.Add(new CadCommand("SCRIPT", Script));
            registry.Add(new CadCommand("RSCRIPT", RepeatScript));
            registry.Add(new CadCommand("DELAY", Delay));
            registry.Add(new CadCommand("RESUME", ResumeScript));
            registry.Add(new CadCommand("UNDEFINE", Undefine));
            registry.Add(new CadCommand("REDEFINE", Redefine));
            registry.Add(new CadCommand("REINIT", Reinit));
            registry.Add(new CadCommand("RECOVER", Recover));
            registry.Add(new CadCommand("AUDIT", Audit));
            registry.Add(new CadCommand("UCS", Ucs));
            registry.Add(new CadCommand("UCSICON", UcsIcon));
            registry.Add(new CadCommand("PLAN", Plan));
            registry.Add(new CadCommand("UCSMAN", UcsManager));
            registry.Add(new CadCommand("LINETYPE", Linetype));
            registry.Add(new CadCommand("-LINETYPE", LinetypeTyped));
            registry.Add(new CadCommand("HATCH", Hatch));
            registry.Add(new CadCommand("HATCHEDIT", HatchEdit, true));
            registry.Add(new CadCommand("BOUNDARY", Boundary));
            registry.Add(new CadCommand("STYLE", StyleDialog));
            registry.Add(new CadCommand("-STYLE", StyleTyped));
            registry.Add(new CadCommand("DIMSTYLE", DimStyleDialog));
            AddTablesTo(registry);
            AddTableCellsTo(registry);
            registry.Add(new CadCommand("PTYPE", PointStyle));
            registry.Add(new CadCommand("OFFSET", Offset));
            registry.Add(new CadCommand("FILLET", Fillet));
            registry.Add(new CadCommand("CHAMFER", Chamfer));
            registry.Add(new CadCommand("STRETCH", Stretch, true));
            registry.Add(new CadCommand("ARRAY", ArrayAny, true));
            registry.Add(new CadCommand("ARRAYRECT", ArrayRectangular, true));
            registry.Add(new CadCommand("ARRAYPOLAR", ArrayPolar, true));
            registry.Add(new CadCommand("ARRAYPATH", ArrayPathCommand, true));
            registry.Add(new CadCommand("ARRAYEDIT", ArrayEdit, true));
            registry.Add(new CadCommand("ARRAYCLOSE", ArrayClose));
            registry.Add(new CadCommand("-ARRAYCLOSE", ArrayCloseTyped));
            registry.Add(new CadCommand("-ARRAY", ArrayTyped, true));
            registry.Add(new CadCommand("OVERKILL", OverkillDialog, true));
            registry.Add(new CadCommand("-OVERKILL", OverkillTyped, true));
            registry.Add(new CadCommand("ALIGN", Align, true));
            registry.Add(new CadCommand("TRIM", Trim, true));
            registry.Add(new CadCommand("EXTEND", ExtendCommand, true));
            registry.Add(new CadCommand("BREAK", Break));
            registry.Add(new CadCommand("BREAKATPOINT", BreakAtPoint));
            registry.Add(new CadCommand("JOIN", Join, true));
            registry.Add(new CadCommand("LENGTHEN", Lengthen));
            registry.Add(new CadCommand("PEDIT", Pedit, true));
            registry.Add(new CadCommand("REVCLOUD", RevCloud));
            registry.Add(new CadCommand("REVCLOUDPROPERTIES", RevCloudProperties));
            AddBlocksTo(registry);
            AddBlockEditorTo(registry);
            AddBlockAuthoringTo(registry);
            AddRefEditTo(registry);
            registry.Add(new CadCommand("COPYCLIP", CopyClip, true));
            registry.Add(new CadCommand("CUTCLIP", CutClip, true));
            registry.Add(new CadCommand("COPYBASE", CopyBase, true));
            registry.Add(new CadCommand("PASTECLIP", PasteClip));
            registry.Add(new CadCommand("PASTEBLOCK", PasteBlock));
            registry.Add(new CadCommand("PASTEORIG", PasteOrig));
            registry.Add(new CadCommand("COPYHIST", CopyHistory));
            registry.Add(new CadCommand("PASTESPEC", PasteSpecial));
            registry.Add(new CadCommand("TEXTEDIT", TextEdit, true));
            // AutoCAD 2021's MLEADERCONTENTEDIT runs TEXTEDIT (probed: it starts ".TEXTEDIT").
            registry.Add(new CadCommand("MLEADERCONTENTEDIT", TextEdit, true));
            registry.Add(new CadCommand("MTEDIT", MTextEdit));
            AddPlotTo(registry);
            AddPlotStyleCommandsTo(registry);
            AddImageOutTo(registry);
            AddOleTo(registry);
            AddWmfTo(registry);
            AddExportTo(registry);
            AddSaveAsTo(registry);
            registry.Add(new CadCommand("QSELECT", QuickSelect));
            registry.Add(new CadCommand("FIND", Find, true));
            registry.Add(new CadCommand("DRAWORDER", DrawOrder, true));
            registry.Add(new CadCommand("TEXTTOFRONT", TextToFront));
            AddAnnotation2To(registry);
            registry.Add(new CadCommand("GROUP", Group, true));
            registry.Add(new CadCommand("-GROUP", GroupTyped));
            registry.Add(new CadCommand("UNGROUP", Ungroup, true));
            registry.Add(new CadCommand("CLASSICGROUP", GroupManager));
            registry.Add(new CadCommand("PURGE", Purge));
            registry.Add(new CadCommand("-PURGE", PurgeTyped));
            AddXrefsTo(registry);
            AddPdfTo(registry);
            AddMlineTo(registry);
            AddShapesBatchTo(registry);
            AddBatchFourBTo(registry);
            AddViewUtilityTo(registry);
            AddVariablesTo(registry);
            AddPgpBasicsTo(registry);
            AddOutputBatchTo(registry);
            AddPublishTo(registry);
            AddPgpBatch1bTo(registry);
            AddCenterMarksTo(registry);
            AddGeometricConstraintsTo(registry);
            AddConstraintToolsTo(registry);
            AddDimensionalConstraintsTo(registry);
            AddPgpR32To(registry);
            AddHatchOriginTo(registry);
            AddHatchBoundariesTo(registry);
            AddTableExportTo(registry);
            AddDataLinksTo(registry);
            AddViewportMaximizeTo(registry);
            AddModify3To(registry);
            AddMisc2To(registry);
            AddSmall3To(registry);
            AddGripModeCommandsTo(registry);
            AddExpressTo(registry);
            AddEtransmitTo(registry);
        }

        /// <summary>A point of the plan in space, at nought height.</summary>
        internal static GeoPoint3 P3(GeoPoint2 point) => new GeoPoint3(point.X, point.Y, 0.0);

        internal static string Length(double value) => CadCommandContext.Length(value);

        /// <summary>Numbers as the owner contract writes them (<see cref="CadEditKind"/>): invariant, to the bit, separated by commas.</summary>
        internal static string Values(params double[] numbers)
        {
            var texts = new string[numbers.Length];

            for (int i = 0; i < numbers.Length; i++)
            {
                texts[i] = numbers[i].ToString("R", CultureInfo.InvariantCulture);
            }

            return string.Join(",", texts);
        }

        /// <summary>The handle of the first entity an edit added, or null.</summary>
        internal static string AddedHandle(CadEditResult result)
        {
            foreach (CadEditRecord record in result.Records)
            {
                if (record.Kind == CadEditRecordKind.Added)
                {
                    return record.Handle;
                }
            }

            return null;
        }

        /// <summary>Gives a new entity the current layer, colour, linetype, lineweight and plot style of the drawing, as AutoCAD draws one.</summary>
        internal static T Current<T>(CadCommandContext c, T entity)
            where T : DxfEntity => CurrentIn(c.Database, entity);

        /// <summary>Gives a new entity the current layer, colour, linetype, lineweight and plot style (CPLOTSTYLE) of a drawing, as AutoCAD's <c>SetDatabaseDefaults</c> does.</summary>
        internal static T CurrentIn<T>(DxfDatabase database, T entity)
            where T : DxfEntity
        {
            entity.SetDatabaseDefaults(database);
            CadCurrentPlotStyle.Give(entity, database);
            return entity;
        }

        // Whether a file the user named is there. A server that does not answer is said, and its file is not looked into,
        // which would hold the window for Windows' own wait.
        private static bool FileThere(CadCommandContext c, string path)
        {
            if (!CadShareProbe.Shared.Answers(path, CadShareProbe.CommandWait))
            {
                c.Write(CadShareProbe.Shared.NotAnswered(path));
                return false;
            }

            return File.Exists(path);
        }

        // Says a server that does not answer, before anything looks for a file there or writes one.
        private static bool Unanswered(CadCommandContext c, string path)
        {
            string silent = CadShareProbe.Shared.Silence(path);

            if (silent != null)
            {
                c.Write(silent);
            }

            return silent != null;
        }

        private static IEnumerable<CadPrompt> Ask(CadCommandContext c, string name)
        {
            if (!c.Session.Request(name))
            {
                c.Write(CadTexts.Format("cmd.commands.is-shown-by-the-window", name));
            }

            yield break;
        }

        /// <summary>
        /// QSAVE (Ctrl+S): the drawing saved to its file, a DWG back as a DWG. One with no file yet asks the window for its Save
        /// As dialog; with FILEDIA 0, SAVEAS's questions on the command line instead (<see cref="SaveAsTyped"/>), and the file
        /// handed to the window to save, or saved here with no window.
        /// </summary>
        private static IEnumerable<CadPrompt> QuickSave(CadCommandContext c)
        {
            // Asked before anything looks at the file: a share that is gone holds the window for some 20 seconds.
            string silent = c.Document.HasFile ? CadShareProbe.Shared.Silence(c.Document.FileName) : null;

            if (silent != null)
            {
                c.Write(CadTexts.Format("cmd.common.cannot-save", c.Document.FileName, silent));
                yield break;
            }

            // A hold lost and the file written since makes the drawing read-only here, the window saying why.
            c.Document.CheckHold();

            // AutoCAD 2021 says this alone and offers no Save As: SAVE or SAVEAS saves it elsewhere.
            if (c.Document.IsReadOnly)
            {
                c.Write(CadDrawingLock.WriteProtected);

                // A person gets AutoCAD's box too; a script, a routine or a program only the line.
                if (c.Session.FileDialogs)
                {
                    c.Session.Request("ALERT", null, CadDrawingLock.WriteProtectedNotice);
                }

                yield break;
            }

            // With FILEDIA 0, or for a routine or a script, a file of the other container than Options' "Save as" is asked about.
            bool asks = !c.Session.FileDialogs && c.Document.AsksSaveFormat;

            if (!c.Document.NeedsSaveAs && !asks)
            {
                try
                {
                    c.Document.SavingInGroup(() => c.Document.Save(KeepsBackup(c), VariableLookup(c.Session)));
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                    )
                {
                    WriteNotSaved(c, c.Document.FileName, exception);
                    yield break;
                }

                c.Write(CadTexts.Format("cmd.commands.saved", c.Document.FileName));
                SayLeftOut(c);
                yield break;
            }

            if (c.Session.FileDialogs)
            {
                if (!c.Session.Request("QSAVE"))
                {
                    c.Write(
                        c.Document.HasFile
                            ? CadTexts.Get("cmd.commands.the-drawing-was-opened-from-a")
                            : CadTexts.Get("cmd.commands.the-drawing-has-no-file-yet")
                    );
                }

                yield break;
            }

            // A drawing brought from R12 is offered its own name as a DWG, as AutoCAD offers it.
            string offered =
                asks ? c.Document.FileName
                : c.Document.HasFile ? Path.ChangeExtension(c.Document.FileName, ".dwg")
                : c.Document.Title;

            foreach (CadPrompt prompt in SaveAsTyped(c, offered))
            {
                yield return prompt;
            }
        }

        /// <summary>"Left out of the DWG: IMAGE 1." where the drawing was just saved as a DWG that left something out.</summary>
        internal static void SayLeftOut(CadCommandContext c) => SayLeftOut(c.Document, c.Write);

        internal static void SayLeftOut(CadDocument document, Action<string> write)
        {
            if (document.LeftOutOfDwg.Length > 0)
            {
                write(CadTexts.Format("cmd.commands.left-out-of-the-dwg", document.LeftOutOfDwg));
            }

            foreach (string sentence in document.LeftOutOfDxf)
            {
                write(sentence);
            }
        }

        private static IEnumerable<CadPrompt> Regen(CadCommandContext c)
        {
            c.Write(
                c.Document.WorkingSpace.IsModel
                    ? CadTexts.Get("cmd.common.regenerating")
                    : CadTexts.Get("cmd.commands.regenerating-layout")
            );
            CadZoom.Regen(c.Session, stoppable: true);
            yield break;
        }

        private static IEnumerable<CadPrompt> RegenAll(CadCommandContext c)
        {
            if (!c.Document.CurrentSpace.IsModel)
            {
                c.Write(CadTexts.Get("cmd.commands.regenerating-layout"));
            }

            c.Write(CadTexts.Get("cmd.common.regenerating"));
            CadZoom.Regen(c.Session, stoppable: true);
            yield break;
        }

        private const string ViewresFastZoomKey = "viewres.fast";
        internal const string ViewresPercentKey = "viewres.percent";

        /// <summary>VIEWRES: asks fast zooms and circle zoom percent (1-20000), remembering the last setting and regenerating when changed.</summary>
        private static IEnumerable<CadPrompt> Viewres(CadCommandContext c)
        {
            bool fastBefore = c.Remembered(ViewresFastZoomKey, 1.0) != 0.0;
            yield return CadPrompt
                .ForKeyword(
                    CadTexts.Get("cmd.commands.do-you-want-fast-zooms"),
                    new[] { "Yes", "No" },
                    fastBefore ? "Y" : "N"
                )
                .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            bool fast = c.Input.Is("Yes");
            int current = (int)Math.Round(c.Remembered(ViewresPercentKey, 100.0));
            int next = current;

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.commands.enter-circle-zoom-percent-1-20000"),
                    current.ToString(CultureInfo.InvariantCulture)
                );

                if (c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                if (
                    int.TryParse(
                        c.Input.Text.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int parsed
                    )
                    && parsed >= 1
                    && parsed <= 20000
                )
                {
                    next = parsed;
                    break;
                }

                c.Write(CadTexts.Get("cmd.commands.requires-an-integer-between-1-and"));
            }

            c.Remember(ViewresFastZoomKey, fast ? 1.0 : 0.0);
            c.Remember(ViewresPercentKey, next);

            if (next != current || fast != fastBefore)
            {
                c.Write(
                    c.Document.WorkingSpace.IsModel
                        ? CadTexts.Get("cmd.common.regenerating")
                        : CadTexts.Get("cmd.commands.regenerating-layout")
                );
                CadZoom.Regen(c.Session);
            }
        }

        /// <summary>The options of ZOOM, in the order AutoCAD 2021 lists them.</summary>
        private static readonly string[] ZoomOptions =
        {
            "All",
            "Center",
            "Dynamic",
            "Extents",
            "Previous",
            "Scale",
            "Window",
            "Object",
        };

        /// <summary>AutoCAD 2021's refusal for non-numeric text (or a nested 'ZOOM) at ZOOM's main prompt.</summary>
        internal static string ZoomRefusal => CadTexts.Get("cmd.commands.requires-a-distance-numberx-or-option");

        private static string ZoomSubRefusal => CadTexts.Get("cmd.commands.requires-a-distance-or-numberx");

        private static string PositiveNonZero => CadTexts.Get("cmd.common.value-positive-nonzero");

        /// <summary>
        /// Reads a ZOOM scale answer: a positive finite factor (or fraction such as <c>1/50</c>), optionally followed by
        /// <c>X</c> (relative to the current view) or <c>XP</c> (paper-space scale through an unlocked viewport, or
        /// relative to the current view outside one, as AutoCAD 2021 treats it). Sets <paramref name="nonPositive"/>
        /// for a valid number that is nought or negative.
        /// </summary>
        private static bool TryZoomScale(
            string text,
            out double factor,
            out bool paper,
            out bool relative,
            out bool nonPositive
        )
        {
            string typed = text.Trim();
            paper = typed.EndsWith("XP", StringComparison.OrdinalIgnoreCase);
            relative = !paper && typed.EndsWith("X", StringComparison.OrdinalIgnoreCase);
            string number = typed.Substring(
                0,
                typed.Length
                    - (
                        paper ? 2
                        : relative ? 1
                        : 0
                    )
            );

            if (!TryFactor(number, out factor, out nonPositive))
            {
                paper = false;
                relative = false;
                return false;
            }

            return true;
        }

        private static IEnumerable<CadPrompt> Zoom(CadCommandContext c)
        {
            // Through an unlocked viewport the viewport's view is zoomed; through one whose display is locked, the paper is
            // zoomed (with AutoCAD's space-switch notices) while keeping ActiveViewport so Object/Center still map model picks
            // onto the paper through the locked viewport.
            DxfViewport through = c.Document.ActiveViewport;
            bool lockedViewport = through != null && c.Document.IsViewLocked(through);

            if (lockedViewport)
            {
                c.Write(CadTexts.Get("cmd.commands.viewport-is-view-locked-switching-to"));
            }

            try
            {
                foreach (CadPrompt prompt in ZoomCore(c, through))
                {
                    yield return prompt;
                }
            }
            finally
            {
                if (lockedViewport)
                {
                    c.Write(CadTexts.Get("cmd.commands.switching-back-to-model-space"));
                }
            }
        }

        private static IEnumerable<CadPrompt> ZoomCore(CadCommandContext c, DxfViewport through)
        {
            bool intoViewport = through != null && !c.Document.IsViewLocked(through);
            string viewportHandle = intoViewport ? through.Handle : null;

            bool TryViewport(out DxfViewport current)
            {
                current = c.Document.FindEntity(viewportHandle) as DxfViewport;
                return current != null;
            }

            double typedFactor = 0.0;
            bool typedPaper = false;
            bool typedRelative = false;

            while (true)
            {
                // AutoCAD 2021 writes a comma before the "or" and breaks the line there, the options on the second.
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.commands.specify-corner-of-window-enter-a"),
                        null,
                        ZoomOptions,
                        "real time",
                        true
                    )
                    .BreakingBeforeKeywords();

                if (c.Input.Kind == CadInputKind.Text)
                {
                    if (
                        !TryZoomScale(
                            c.Input.Text,
                            out typedFactor,
                            out typedPaper,
                            out typedRelative,
                            out bool nonPositive
                        )
                    )
                    {
                        c.Write(nonPositive ? PositiveNonZero : ZoomRefusal);
                        continue;
                    }
                }

                break;
            }

            if (c.Input.IsNone)
            {
                // Real-time zoom, which a window runs; with none, a script or a routine, the view is as it was.
                if (c.Session.CanRunRealtime)
                {
                    foreach (CadPrompt prompt in Realtime(c, CadRealtimeMode.Zoom))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                c.Write(CadTexts.Get("cmd.commands.real-time-zoom-is-the-mouse"));
                yield break;
            }

            if (c.Input.Is("Dynamic"))
            {
                c.Write(CadTexts.Get("cmd.commands.dynamic-zoom-is-the-windows-rubber"));
                yield break;
            }

            // The window's view, or the session's own where there is no window, as the console has one.
            CadView view = intoViewport ? null : c.Session.CommandView;
            DisplayBox before = intoViewport ? DisplayBox.Empty : view.VisibleBox;
            CadSpace shown = c.Document.CurrentSpace;
            DxfViewport viewport = null;

            if (intoViewport && !TryViewport(out viewport))
            {
                yield break;
            }

            GeoPoint2 wasCenter = intoViewport ? viewport.ViewCenter : default;
            double wasHeight = intoViewport ? viewport.ViewHeight : 0.0;
            GeoPoint2 center = wasCenter;
            double height = wasHeight;
            CadSpace extentsSpace = null;

            if (c.Input.Is("All") || c.Input.Is("Extents"))
            {
                bool all = c.Input.Is("All");
                extentsSpace = intoViewport ? c.Document.ModelSpace : shown;
                DisplayBox targetBox = intoViewport
                    ? (all ? CadZoom.ModelAllBox(c.Document) : CadZoom.ModelExtents(c.Document))
                    : (all ? CadZoom.AllBox(c.Document, shown) : CadZoom.Extents(c.Document, shown));

                if (intoViewport)
                {
                    CadZoom.FitViewport(viewport, targetBox, ref center, ref height);
                }
                else
                {
                    view.ZoomTo(targetBox, CadZoom.ExtentsMarginFraction);
                }
            }
            else if (c.Input.Is("Object"))
            {
                foreach (CadPrompt prompt in c.SelectObjectsIncludingLocked(true))
                {
                    yield return prompt;
                }

                // AutoCAD 2021 lets transparent 'ZOOM Object ask "Select objects:", then refuses to zoom and resumes the outer
                // command. A command nested by a host via BeginNested (e.g. a Remote tool) is a top-level command, not a
                // transparent 'ZOOM, so !IsNested lets it zoom normally.
                if (c.Session.IsTransparent && !c.Session.IsNested)
                {
                    c.Write(CadTexts.Get("cmd.commands.requires-a-regen-cannot-be-transparent"));
                    yield break;
                }

                extentsSpace = through != null ? c.Document.ModelSpace : shown;

                // The box of what is selected, as the objects draw it; nothing selected leaves the view as it was.
                DisplayBox box = CadZoom.ObjectsBox(
                    c.Document,
                    through != null ? c.Document.ModelSpace : shown,
                    c.Selected
                );

                if (box.IsEmpty)
                {
                    CadZoom.UpdateSpaceExtents(c.Document, extentsSpace, joinsPrevious: false);
                    yield break;
                }

                if (intoViewport)
                {
                    if (!TryViewport(out viewport))
                    {
                        yield break;
                    }

                    CadViewports.Fit(viewport, box, out center, out height);
                }
                else
                {
                    if (through != null)
                    {
                        GeoPoint2 p0 = CadViewports.ToPaper(through, new GeoPoint2(box.MinX, box.MinY));
                        GeoPoint2 p1 = CadViewports.ToPaper(through, new GeoPoint2(box.MaxX, box.MinY));
                        GeoPoint2 p2 = CadViewports.ToPaper(through, new GeoPoint2(box.MaxX, box.MaxY));
                        GeoPoint2 p3 = CadViewports.ToPaper(through, new GeoPoint2(box.MinX, box.MaxY));
                        box = new DisplayBox(
                            Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X)),
                            Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y)),
                            Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X)),
                            Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y))
                        );
                    }

                    view.ZoomTo(box, CadZoom.ExtentsMarginFraction);
                }
            }
            else if (c.Input.Is("Center"))
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.commands.specify-center-point"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 centre = c.Input.Point;

                if (!intoViewport && through != null)
                {
                    centre = CadViewports.ToPaper(through, centre);
                }

                if (intoViewport)
                {
                    if (!TryViewport(out viewport))
                    {
                        yield break;
                    }

                    height = viewport.ViewHeight;
                }
                else
                {
                    height = view.Height / view.PixelsPerUnit;
                }

                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.commands.enter-magnification-or-height"),
                        null,
                        null,
                        Length(c, height),
                        true
                    );

                    if (c.Input.IsNone)
                    {
                        break;
                    }

                    if (c.Input.IsPoint)
                    {
                        GeoPoint2 first = c.Input.Point;
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-second-point"), first);

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        double measured = (c.Input.Point - first).Length;

                        if (
                            !(measured > c.Session.Tolerance.EqualPoint)
                            || double.IsNaN(measured)
                            || double.IsInfinity(measured)
                        )
                        {
                            c.Write(PositiveNonZero);
                            continue;
                        }

                        height = measured;
                        break;
                    }

                    if (c.Input.Kind != CadInputKind.Text)
                    {
                        yield break;
                    }

                    // A number is the height of the view; nX (and nXP outside an unlocked viewport) is the height now, over n (3X from 30 is 10); nXP in an unlocked viewport sets its paper scale.
                    if (
                        TryZoomScale(
                            c.Input.Text,
                            out double factor,
                            out bool paper,
                            out bool relative,
                            out bool nonPositive
                        )
                    )
                    {
                        double next =
                            paper && intoViewport ? viewport.Height / factor
                            : relative || paper ? height / factor
                            : factor;

                        if (!(next > c.Session.Tolerance.EqualPoint) || double.IsNaN(next) || double.IsInfinity(next))
                        {
                            c.Write(PositiveNonZero);
                            continue;
                        }

                        height = next;
                        break;
                    }

                    c.Write(nonPositive ? PositiveNonZero : ZoomSubRefusal);
                }

                if (intoViewport)
                {
                    center = CadViewports.ToView(viewport, centre);
                }
                else
                {
                    view.ZoomToHeight(centre.X, centre.Y, height);
                }
            }
            else if (c.Input.Is("Scale"))
            {
                double factor;
                bool paper;
                bool relative;

                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.commands.enter-a-scale-factor-nx-or"),
                        null,
                        null,
                        null,
                        true
                    );

                    if (c.Input.Kind != CadInputKind.Text)
                    {
                        yield break;
                    }

                    if (TryZoomScale(c.Input.Text, out factor, out paper, out relative, out bool nonPositive))
                    {
                        break;
                    }

                    c.Write(nonPositive ? PositiveNonZero : ZoomSubRefusal);
                }

                DisplayBox limits = intoViewport
                    ? CadLimits.ModelBox(c.Document)
                    : CadZoom.SpaceLimits(c.Document, shown);
                DisplayBox extents = intoViewport
                    ? CadZoom.ModelExtents(c.Document)
                    : CadZoom.Extents(c.Document, shown);

                if (intoViewport)
                {
                    CadZoom.ScaleViewport(viewport, limits, extents, factor, paper, relative, ref center, ref height);

                    if (!(height > c.Session.Tolerance.EqualPoint) || double.IsNaN(height) || double.IsInfinity(height))
                    {
                        c.Write(PositiveNonZero);
                        yield break;
                    }
                }
                else
                {
                    CadZoom.Scaled(view, limits, extents, factor, relative || paper);
                }
            }
            else if (c.Input.Kind == CadInputKind.Text)
            {
                DisplayBox limits = intoViewport
                    ? CadLimits.ModelBox(c.Document)
                    : CadZoom.SpaceLimits(c.Document, shown);
                DisplayBox extents = intoViewport
                    ? CadZoom.ModelExtents(c.Document)
                    : CadZoom.Extents(c.Document, shown);

                if (intoViewport)
                {
                    CadZoom.ScaleViewport(
                        viewport,
                        limits,
                        extents,
                        typedFactor,
                        typedPaper,
                        typedRelative,
                        ref center,
                        ref height
                    );

                    if (!(height > c.Session.Tolerance.EqualPoint) || double.IsNaN(height) || double.IsInfinity(height))
                    {
                        c.Write(PositiveNonZero);
                        yield break;
                    }
                }
                else
                {
                    CadZoom.Scaled(view, limits, extents, typedFactor, typedRelative || typedPaper);
                }
            }
            else if (c.Input.Is("Previous"))
            {
                bool restored = intoViewport
                    ? CadZoom.PreviousOfViewport(c.Session, c.Command.Name, viewportHandle)
                    : CadZoom.PreviousOfSpace(c.Session, shown, view, before);

                if (!restored)
                {
                    c.Write(CadTexts.Get("cmd.commands.no-previous-view-saved"));
                }

                yield break;
            }
            else if (c.Input.IsPoint || c.Input.Is("Window"))
            {
                GeoPoint2 first;

                if (c.Input.IsPoint)
                {
                    first = c.Input.Point;
                }
                else
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    first = c.Input.Point;
                }

                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 second = c.Input.Point;

                // Corners picked through a locked viewport are points of model space, shown on the paper where it zooms.
                if (!intoViewport && through != null)
                {
                    first = CadViewports.ToPaper(through, first);
                    second = CadViewports.ToPaper(through, second);
                }

                DisplayBox box = CadZoom.Window(first, second);

                if (CadZoom.IsFlat(box))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    yield break;
                }

                if (intoViewport)
                {
                    if (!TryViewport(out viewport))
                    {
                        yield break;
                    }

                    CadViewports.Fit(viewport, box, out center, out height);
                }
                else
                {
                    view.ZoomTo(box, 0.0);
                }
            }
            else
            {
                yield break;
            }

            bool viewRecorded;

            if (intoViewport)
            {
                CadEditResult moved = CadZoom.SetViewport(
                    c.Session,
                    c.Command.Name,
                    viewportHandle,
                    center,
                    height,
                    wasCenter,
                    wasHeight
                );
                viewRecorded = moved.Succeeded && moved.Records.Count > 0;
            }
            else
            {
                CadEditResult moved = c.Session.RecordSpaceView(shown, view, before, "ZOOM", false);
                viewRecorded = moved.Succeeded && moved.Records.Count > 0;
            }

            if (extentsSpace != null)
            {
                CadZoom.UpdateSpaceExtents(c.Document, extentsSpace, joinsPrevious: viewRecorded);
            }
        }

        /// <summary>
        /// A scale factor typed, as 2, 0.5 or 1/50: a finite number above nought. Sets <paramref name="nonPositive"/> when
        /// the text is a finite number (or fraction with a positive denominator) that is nought or negative.
        /// </summary>
        private static bool TryFactor(string text, out double factor, out bool nonPositive)
        {
            factor = 0.0;
            nonPositive = false;
            int slash = text.IndexOf('/');

            if (slash > 0)
            {
                if (
                    !double.TryParse(
                        text.Substring(0, slash),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double over
                    )
                    || !double.TryParse(
                        text.Substring(slash + 1),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double under
                    )
                    || double.IsNaN(over)
                    || double.IsInfinity(over)
                    || !(under > 0.0)
                    || double.IsInfinity(under)
                )
                {
                    return false;
                }

                factor = over / under;
            }
            else if (!CadUnits.TryReal(text, out factor))
            {
                return false;
            }

            if (double.IsNaN(factor) || double.IsInfinity(factor))
            {
                return false;
            }

            if (factor <= 0.0)
            {
                nonPositive = true;
                return false;
            }

            return true;
        }

        private static IEnumerable<CadPrompt> Pan(CadCommandContext c) =>
            c.Session.CanRunRealtime ? Realtime(c, CadRealtimeMode.Pan) : PanBody(c, false);

        /// <summary>
        /// Real-time PAN, and ZOOM's <c>&lt;real time&gt;</c> (Enter at its first prompt), as AutoCAD 2021 runs them: the command
        /// line shows "Press ESC or ENTER to exit, or right-click to display shortcut menu." and the window moves the view with the
        /// mouse (<see cref="CadPrompt.Realtime"/>) until Esc, Enter or Space. The shortcut menu's Pan and Zoom switch the mode and
        /// Zoom Original puts the view back as it was when the command began; Zoom Window and Zoom Extents run 'ZOOM inside it.
        /// The whole run is one view change, one undo step and one entry on the ZOOM Previous list, as a two-point PAN is; through
        /// a viewport the window writes the view of the viewport itself, as it does for the wheel.
        /// </summary>
        private static IEnumerable<CadPrompt> Realtime(CadCommandContext c, CadRealtimeMode mode)
        {
            string name = mode == CadRealtimeMode.Zoom ? "ZOOM" : "PAN";
            CadView view = c.Session.CommandView;
            CadSpace shown = c.Document.CurrentSpace;
            DisplayBox started = view.VisibleBox;
            DxfViewport through = c.Document.ActiveViewport;
            string handle = through != null && !c.Document.IsViewLocked(through) ? through.Handle : null;
            GeoPoint2 startedCenter = handle != null ? through.ViewCenter : default;
            double startedHeight = handle != null ? through.ViewHeight : 0.0;

            bool recorded = false;

            try
            {
                while (true)
                {
                    yield return CadPrompt.ForRealtime(mode);

                    if (c.Input.Is("Pan"))
                    {
                        mode = CadRealtimeMode.Pan;
                    }
                    else if (c.Input.Is("Zoom"))
                    {
                        mode = CadRealtimeMode.Zoom;
                    }
                    else if (c.Input.Is("Original"))
                    {
                        if (handle == null)
                        {
                            view.ZoomTo(started, 0.0);
                        }
                        else if (c.Document.FindEntity(handle) is DxfViewport viewport)
                        {
                            CadZoom.SetViewport(
                                c.Session,
                                name,
                                handle,
                                startedCenter,
                                startedHeight,
                                viewport.ViewCenter,
                                viewport.ViewHeight
                            );
                        }
                    }
                    else
                    {
                        break;
                    }
                }

                // Through a viewport the window has written its view already; a paper or model space view is recorded once, here.
                if (handle == null)
                {
                    recorded = true;
                    c.Session.RecordSpaceView(shown, view, started, name, false);
                }
            }
            finally
            {
                // The command ended by a cancel that came from inside (Esc at the corners of Zoom Window) is disposed with its undo
                // step closed already: the view it left is a step of its own then, as the view of any zoom is.
                if (!recorded && handle == null)
                {
                    c.Document.RecordSpaceView(shown, view, started, name, false);
                }
            }
        }

        /// <summary>
        /// -PAN, and PAN where no window runs it in real time (<see cref="CadCommandSession.CanRunRealtime"/>: a script, AutoLISP's
        /// <c>command</c>, a program): the base point or displacement, then the second point. Typed as -PAN, Enter at the first prompt is
        /// refused, "Requires two points, or a displacement followed by ENTER.", and the prompt asked again, as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> PanBody(CadCommandContext c, bool typed)
        {
            DxfViewport through = c.Document.ActiveViewport;

            if (through != null && !c.Document.IsViewLocked(through))
            {
                // Through a viewport its view is panned, one undo step; the paper stays.
                string handle = through.Handle;

                foreach (CadPrompt prompt in PanBase(c, typed))
                {
                    yield return prompt;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 start = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-second-point"), start);

                if (!c.Input.IsPoint && !c.Input.IsNone)
                {
                    yield break;
                }

                GeoVector2 shift = c.Input.IsPoint ? c.Input.Point - start : AsDisplacement(c, start);

                if (!(c.Document.FindEntity(handle) is DxfViewport viewport))
                {
                    yield break;
                }

                // The view's centre is kept turned by its twist: the shift of model space turned with it.
                CadZoom.SetViewport(
                    c.Session,
                    c.Command.Name,
                    handle,
                    CadZoom.PannedCenter(viewport, shift),
                    viewport.ViewHeight,
                    viewport.ViewCenter,
                    viewport.ViewHeight
                );
                yield break;
            }

            CadView view = c.Session.CommandView;

            foreach (CadPrompt prompt in PanBase(c, typed))
            {
                yield return prompt;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 from = c.Input.Point;
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-second-point"), from);

            if (!c.Input.IsPoint && !c.Input.IsNone)
            {
                yield break;
            }

            GeoVector2 move = c.Input.IsPoint ? c.Input.Point - from : AsDisplacement(c, from);

            // A displacement through a locked viewport is of model space, the paper moving by it at the viewport's scale.
            if (through != null)
            {
                move = CadZoom.OnPaper(through, move);
            }

            DisplayBox was = view.VisibleBox;
            CadZoom.Pan(view, move);
            c.Session.RecordSpaceView(c.Document.CurrentSpace, view, was, "PAN", false);
        }

        /// <summary>
        /// -OSNAP: prints "Current osnap modes: ..." when any running mode bit (1..8192) is active, prompts for a
        /// comma-separated list of object snap modes (including NONE/OFF, or empty Enter to clear OSMODE to 0),
        /// re-prompts on invalid mode names, and clears bit 16384 when setting modes (matching AutoCAD 2021).
        /// </summary>
        private static IEnumerable<CadPrompt> OsnapTyped(CadCommandContext c)
        {
            CadSystemVariable osmodeVar = c.Session.Registry.FindVariable("OSMODE");
            double[] currentVals = osmodeVar?.GetNumbers(c.Session);
            int currentMode = currentVals != null && currentVals.Length > 0 ? (int)currentVals[0] : 0;
            string current = CadCommandSession.FormatShortSnapModeList((CadSnapModes)(currentMode & 16383));

            if (current.Length > 0)
            {
                c.Write(CadTexts.Format("cmd.commands.current-osnap-modes", current));
            }

            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.commands.enter-list-of-object-snap-modes"));

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                {
                    osmodeVar?.SetFromLisp(c.Session, 0);
                    yield break;
                }

                if (!CadCommandSession.TryParseSnapModeList(c.Input.Text, out CadSnapModes modes))
                {
                    c.Write(CadTexts.Get("cmd.commands.invalid-object-snap-modes"));
                    continue;
                }

                osmodeVar?.SetFromLisp(c.Session, (int)modes);
                yield break;
            }
        }

        private static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        /// <summary>A length formatted in the drawing's LUNITS, LUPREC and UNITMODE, as AutoCAD offers length defaults.</summary>
        private static string Length(CadCommandContext c, double value) => c.FormatLength(value);

        /// <summary>
        /// A direction as the default of a prompt for one, counted as the drawing counts angles and formatted in its AUNITS and
        /// AUPREC: from ANGBASE, clockwise with ANGDIR 1, so that east is offered as 90 where angles are counted from north in
        /// degrees, or as 0d0'0", 0.00g, 0.0000r or E according to AUNITS.
        /// </summary>
        private static string Counted(CadCommandContext c, double direction) =>
            CadUnits.Angle(c.Session.CountAngle(direction), c.Database.Aunits, c.Database.Auprec);
    }
}
