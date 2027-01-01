using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The system variables the window keeps, added to each command line beside those of the drawing: OSMODE and the status
    /// bar's toggles (ORTHOMODE, SNAPMODE, GRIDMODE, DYNMODE), the snap's SNAPBASE, SNAPANG, GRIDMAJOR, SNAPSTYL and
    /// SNAPISOPAIR, SNAPUNIT, GRIDUNIT and GRIDDISPLAY, written into the drawing's <c>*Active</c> viewport (in a layout's
    /// paper space into its viewport 1, through a viewport into that viewport, as AutoCAD 2021 keeps them), SNAPTYPE,
    /// POLARDIST, GRIDSTYLE and SNAPGRIDLEGACY of the settings file, AUTOSNAP, POLARANG, POLARMODE and POLARADDANG,
    /// PICKBOX, GRIPSIZE, GRIPMULTIFUNCTIONAL, APERTURE, ZOOMWHEEL, SHORTCUTMENU, INPUTHISTORYMODE and GRIPDYNCOLOR of Global settings, INPUTSEARCHDELAY, INPUTSEARCHOPTIONFLAGS, CLIPROMPTLINES and CLISTATE of the command line's
    /// Input Search Options, and LWDISPLAY. Each is set at once and the status bar and the canvas follow; those of the snap,
    /// the grid and ORTHO written into the drawing (ORTHOMODE, SNAPMODE, GRIDMODE, SNAPUNIT, GRIDUNIT and the rest of
    /// <see cref="RecordDrafting"/>) record their own drawing undo step each, LWDISPLAY records a lightweight replay undo step
    /// that marks the drawing modified (since it writes <c>$LWDISPLAY</c> into the header), and the rest (OSMODE, AUTOSNAP,
    /// DYNMODE and those of the settings file) record a lightweight in-memory undo step that leaves the drawing unmodified,
    /// matching AutoCAD 2021 (only POLARADDANG and SMALLTEXTBARS have no undo step). ORTHOMODE, SNAPMODE, GRIDMODE and LWDISPLAY are written into the drawing shown as well, as
    /// AutoCAD saves them there. A variable typed does not turn ORTHO or POLAR off as the keys do, as in AutoCAD.
    /// </summary>
    public sealed partial class MainViewModel
    {
        // OSMODE's bit that keeps the object snaps ticked but off, as F3 leaves them.
        private const int SnapsOff = 16384;

        // DYNMODE as last set, its sign aside: which of pointer and dimensional input F12 brings back.
        private int _dynamicMode = 3;

        // SELECTIONCYCLING kept while no drawing is open.
        private int _selectionCycling = 2;

        // Bits of AUTOSNAP outside the six toggles (0..63), preserved across reads/writes as AutoCAD keeps -32768..32767.
        private int _autosnapExtra;

        /// <summary>Adds the variables of the window to a command line's registry, ORTHOMODE and LWDISPLAY of the drawing replaced by those the window draws by.</summary>
        /// <param name="registry">The registry of the command line.</param>
        /// <param name="file">The drawing of the command line, whose snap, grid, ORTHO and lineweights its variables are.</param>
        private void AddWindowVariables(CadCommandRegistry registry, KnownFile file)
        {
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "OSMODE",
                        0,
                        32767,
                        () => (int)SnapModes | (FindToggle("OSNAP").IsOn ? 0 : SnapsOff),
                        SetOsmode
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "ORTHOMODE",
                        0,
                        1,
                        Of(file, () => FindToggle("ORTHO").IsOn ? 1 : 0),
                        Of<int>(file, SetOrthomode)
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
                    .SettingTheSameValue()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("SNAPMODE", 0, 2, Of(file, SnapMode), Of<int>(file, SetSnapMode))
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "GRIDMODE",
                        0,
                        1,
                        Of(file, () => FindToggle("GRID").IsOn ? 1 : 0),
                        Of<int>(file, v => SetToggle(FindToggle("GRID"), v != 0))
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Point("SNAPUNIT", Of(file, SnapUnit), Of<GeoPoint2>(file, TakeSnapUnit))
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Point(
                        "GRIDUNIT",
                        Of(file, () => new GeoPoint2(Layout.GridX, Layout.GridY)),
                        Of<GeoPoint2>(file, TakeGridUnit)
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Distance("POLARDIST", () => _settings.PolarDistance, SetPolarDistance)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("SNAPTYPE", 0, 1, () => _settings.PolarSnap ? 1 : 0, v => SetPolarSnap(v != 0))
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("GRIDSTYLE", 0, 7, () => _settings.GridStyle, SetGridStyle)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("GRIDDISPLAY", 0, 15, Of(file, () => GridDisplay), Of<int>(file, SetGridDisplay))
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("SNAPGRIDLEGACY", 0, 1, () => SnapGridLegacy ? 1 : 0, v => SetSnapGridLegacy(v != 0))
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Point(
                        "SNAPBASE",
                        Of(file, () => SnapBase),
                        Of<GeoPoint2>(file, v =>
                            ChangeDrafting(
                                "SNAPBASE",
                                s => s.SnapBase = v,
                                a => a.SnapBase = v,
                                p => p.SnapBasePoint = v
                            )
                        )
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Angle(
                        "SNAPANG",
                        Of(file, () => SnapAngle),
                        Of<double>(file, v =>
                            ChangeDrafting("SNAPANG", s => s.SnapAngle = v, a => a.SnapAngle = v, p => p.SnapAngle = v)
                        )
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("GRIDMAJOR", 1, 100, Of(file, () => GridMajor), Of<int>(file, SetGridMajor))
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "SNAPSTYL",
                        0,
                        1,
                        Of(file, () => Layout.Isometric ? 1 : 0),
                        Of<int>(file, v => SetIsometricSnap(v != 0))
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "SNAPISOPAIR",
                        0,
                        2,
                        Of(file, () => Layout.Isoplane),
                        Of<int>(file, v =>
                            ChangeDrafting(
                                "SNAPISOPAIR",
                                s => s.Isoplane = v,
                                a => a.SnapPair = v,
                                p => p.SnapIsoPair = v
                            )
                        )
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Angle(
                        "POLARANG",
                        false,
                        s => _settings.PolarAngle * Math.PI / 180.0,
                        (c, v) => SetPolarAngle(Math.Round(v * 180.0 / Math.PI, 9)),
                        null,
                        true
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("POLARMODE", 0, 15, () => _settings.PolarMode, SetPolarMode)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Text("POLARADDANG", () => _settings.PolarAddedAngles, SetPolarAddedAngles)
                    .KeptIn(CadVariableStorage.App)
                    .AllowingSpaces()
                    .WithoutUndo()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("AUTOSNAP", -32768, 32767, Autosnap, SetAutosnap)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable.Integer("DYNMODE", -3, 3, DynamicMode, SetDynamicMode).KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("DYNPROMPT", 0, 1, () => _settings.DynamicPrompt ? 1 : 0, SetDynamicPrompt)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "STANDARDSVIOLATION",
                        0,
                        2,
                        () => _settings.StandardsNotification,
                        v =>
                        {
                            ChangeSettings(s => s.StandardsNotification = v);
                            RaiseStandards();
                        }
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(QuickPropertiesVariable());
            registry.AddVariable(QuickPropertiesLocationVariable());
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "PICKBOX",
                        0,
                        50,
                        () => _settings.PickboxPixels,
                        v => ChangeSettings(s => s.PickboxPixels = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("GRIPSIZE", 1, 255, () => _settings.GripSize, v => ChangeSettings(s => s.GripSize = v))
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "GRIPMULTIFUNCTIONAL",
                        0,
                        3,
                        () => _settings.GripMultifunctional,
                        v => ChangeSettings(s => s.GripMultifunctional = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "SELECTIONPREVIEW",
                        0,
                        3,
                        () => _settings.SelectionPreview,
                        v => ChangeSettings(s => s.SelectionPreview = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "APERTURE",
                        1,
                        50,
                        () => _settings.AperturePixels,
                        v => ChangeSettings(s => s.AperturePixels = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "ZOOMWHEEL",
                        0,
                        1,
                        () => _settings.WheelZoomReversed ? 1 : 0,
                        v => ChangeSettings(s => s.WheelZoomReversed = v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "INPUTSEARCHDELAY",
                        100,
                        10000,
                        () => _settings.AutoCompleteDelay,
                        v => ChangeSettings(s => s.AutoCompleteDelay = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "INPUTSEARCHOPTIONFLAGS",
                        0,
                        31,
                        () => _settings.InputSearchFlags,
                        v => ChangeSettings(s => s.InputSearchFlags = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "CLIPROMPTLINES",
                        GlobalSettings.CommandPromptLinesLeast,
                        GlobalSettings.CommandPromptLinesMost,
                        () => _settings.CommandPromptLines,
                        v => ChangeSettings(s => s.CommandPromptLines = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            // CLISTATE, read only: whether the command line is shown, floating or docked.
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "CLISTATE",
                        CadVariableKind.Integer,
                        s => IsCommandLineShown ? "1" : "0",
                        s => new[] { IsCommandLineShown ? 1.0 : 0.0 }
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "GRIPDYNCOLOR",
                        1,
                        255,
                        () => _settings.GripDynamicColor,
                        v => ChangeSettings(s => s.GripDynamicColor = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Switch("LWDISPLAY", Of(file, () => ShowLineWeights), Of<bool>(file, SetLineWeightDisplay))
                    .KeptIn(CadVariableStorage.Drawing)
                    // A drawing that says nothing is shown with the window's lineweights, and read by AutoCAD with none.
                    .WrittenWhileAbsent(s =>
                        s.Document.Database.GetHeader("$LWDISPLAY") == null
                        && string.CompareOrdinal(s.Document.Database.Version ?? "AC1032", "AC1015") >= 0
                    )
            );

            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "TRANSPARENCYDISPLAY",
                        0,
                        1,
                        () => _settings.TransparencyDisplay ? 1 : 0,
                        v => ChangeSettings(s => s.TransparencyDisplay = v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );

            // SMALLTEXTBARS is OpenCAD2D's own (AutoCAD has no switch for it): Global settings' choice of drawing a text too
            // small to read as a bar of its colour, as AutoCAD does, or leaving the smallest out.
            registry.AddVariable(
                CadSystemVariable
                    .Switch(
                        "SMALLTEXTBARS",
                        () => _settings.SmallTextAsBars,
                        v => ChangeSettings(s => s.SmallTextAsBars = v)
                    )
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "TABLEINDICATOR",
                        0,
                        1,
                        () => _settings.TableIndicator ? 1 : 0,
                        v => ChangeSettings(s => s.TableIndicator = v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("LAYOUTTAB", 0, 1, () => AreSpaceTabsShown ? 1 : 0, v => SetSpaceTabsShown(v != 0))
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "FILETABPREVIEW",
                        0,
                        1,
                        () => _settings.FileTabPreview ? 1 : 0,
                        v => ChangeSettings(s => s.FileTabPreview = v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );
            // FILETABTHUMBHOVER, read only 0: hovering a preview never shows its drawing on the canvas.
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly("FILETABTHUMBHOVER", CadVariableKind.Integer, s => "0", s => new[] { 0.0 })
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "STARTMODE",
                        0,
                        1,
                        () => _settings.StartTabShown ? 1 : 0,
                        v =>
                        {
                            ChangeSettings(s => s.StartTabShown = v != 0);
                            SyncFileTabs();
                            LeaveStartWithoutItsTab();
                        }
                    )
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );
            // FILETABSTATE, read only: whether the file tabs are shown.
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "FILETABSTATE",
                        CadVariableKind.Integer,
                        s => IsFileTabsShown ? "1" : "0",
                        s => new[] { IsFileTabsShown ? 1.0 : 0.0 }
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            // TOOLTIPS and CURSORSIZE: Options' Show ToolTips and Crosshair size, kept on this machine as AutoCAD keeps them.
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "TOOLTIPS",
                        0,
                        1,
                        () => _settings.ShowToolTips ? 1 : 0,
                        v => ChangeSettings(s => s.ShowToolTips = v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "CURSORSIZE",
                        1,
                        100,
                        () => (int)Math.Round(_settings.CrosshairPercent),
                        v => ChangeSettings(s => s.CrosshairPercent = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // DEFLPLSTYLE and DEFPLSTYLE: the plot styles layer 0 and a new object take in a drawing plotted by named styles.
            registry.AddVariable(
                CadSystemVariable
                    .Text(
                        "DEFLPLSTYLE",
                        () => _settings.DefaultLayerPlotStyle,
                        v =>
                        {
                            ChangeSettings(s => s.DefaultLayerPlotStyle = v);
                            return true;
                        }
                    )
                    .KeptIn(CadVariableStorage.App)
                    .AllowingSpaces()
                    .WithoutUndo()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Text(
                        "DEFPLSTYLE",
                        () => _settings.DefaultObjectPlotStyle,
                        v =>
                        {
                            ChangeSettings(s => s.DefaultObjectPlotStyle = v);
                            return true;
                        }
                    )
                    .KeptIn(CadVariableStorage.App)
                    .AllowingSpaces()
                    .WithoutUndo()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "SHORTCUTMENU",
                        0,
                        31,
                        () => _settings.ShortcutMenu,
                        v => ChangeSettings(s => s.ShortcutMenu = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "SHORTCUTMENUDURATION",
                        GlobalSettings.ShortcutMenuDurationLeast,
                        GlobalSettings.ShortcutMenuDurationMost,
                        () => _settings.ShortcutMenuDuration,
                        v => ChangeSettings(s => s.ShortcutMenuDuration = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "INPUTHISTORYMODE",
                        0,
                        15,
                        () => _settings.InputHistoryMode,
                        v => ChangeSettings(s => s.InputHistoryMode = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // SAVETIME and ZOOMFACTOR: Global settings' autosave interval and wheel zoom step, as AutoCAD keeps them for the user.
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "SAVETIME",
                        0,
                        600,
                        () => _settings.AutosaveMinutes,
                        v => ChangeSettings(s => s.AutosaveMinutes = v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            // ISAVEBAK: whether a save keeps the file it replaces as plan.bak, as AutoCAD keeps it for the user (Global settings' saveBackup).
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "ISAVEBAK",
                        0,
                        1,
                        () => _settings.SaveBackup ? 1 : 0,
                        v => ChangeSettings(s => s.SaveBackup = v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "ZOOMFACTOR",
                        3,
                        100,
                        () =>
                            Math.Max(
                                3,
                                Math.Min(100, (int)Math.Round((_settings.WheelZoomFactor - 1.0) * WheelStepsPerFactor))
                            ),
                        v => ChangeSettings(s => s.WheelZoomFactor = 1.0 + v / WheelStepsPerFactor)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
        }

        // ZOOMFACTOR 60, AutoCAD's start, is the wheel step of 1.5 Global settings starts at: the step is 1 + ZOOMFACTOR / 120.
        private const double WheelStepsPerFactor = 120.0;

        /// <summary>
        /// Gets or sets something a drawing keeps as though it were the one shown: its own command line reaches it while another
        /// is, when a program (Remote, MCP) or a startup file of AutoLISP asks. The window takes that drawing's snap, grid and
        /// ORTHO for the call and takes back those of the drawing shown, so that ORTHOMODE set on a drawing behind changes
        /// nothing on the screen.
        /// </summary>
        private T For<T>(KnownFile file, Func<T> ask)
        {
            if (ReferenceEquals(file, _current) || file.Document == null)
            {
                return ask();
            }

            KnownFile shown = _current;
            _current = file;

            try
            {
                LoadDrafting();
                return ask();
            }
            finally
            {
                _current = shown;

                if (shown != null)
                {
                    LoadDrafting();
                }
            }
        }

        /// <summary>The getter of a variable a drawing keeps: see <see cref="For{T}"/>.</summary>
        private Func<T> Of<T>(KnownFile file, Func<T> get) => () => For(file, get);

        /// <summary>The setter of a variable a drawing keeps: see <see cref="For{T}"/>.</summary>
        private Action<T> Of<T>(KnownFile file, Action<T> set) => value => For(file, () =>
                {
                    set(value);
                    return true;
                });

        /// <summary>The setter of a variable a drawing keeps that may refuse the value: see <see cref="For{T}"/>.</summary>
        private Func<T, bool> Of<T>(KnownFile file, Func<T, bool> take) => value => For(file, () => take(value));

        /// <summary>
        /// SNAPMODE as AutoCAD 2021 reads it: 0 off, 1 on, and 2, which AutoCAD takes and reads back though its help lists only
        /// 0 and 1, kept while SNAP stays on as it was set, by each space apart as AutoCAD keeps it by viewport: model space,
        /// a layout's paper and each viewport worked through.
        /// </summary>
        private int SnapMode() =>
            !FindToggle("SNAP").IsOn ? 0
            : SnapModeTwo.Contains(SnapModeSpace()) ? 2
            : 1;

        /// <summary>SNAPMODE set: SNAP on for 1 and 2, off for 0, and 2 kept for the space shown alone.</summary>
        private void SetSnapMode(int value)
        {
            SetToggle(FindToggle("SNAP"), value != 0);

            if (value == 2)
            {
                SnapModeTwo.Add(SnapModeSpace());
            }
            else
            {
                SnapModeTwo.Remove(SnapModeSpace());
            }
        }

        /// <summary>The spaces of the drawing shown, or of the window where none is open, whose SNAPMODE was set to 2.</summary>
        private HashSet<string> SnapModeTwo => (_current?.Drafting ?? _windowDrafting).SnapModeTwo;

        /// <summary>
        /// The space whose SNAPMODE is read and set, as AutoCAD keeps it by viewport: the handle of the viewport whose snap the
        /// space shown has (the one worked through, or a layout's viewport 1), the layout's name for one with no viewport 1,
        /// empty for model space and the Block Editor.
        /// </summary>
        private string SnapModeSpace()
        {
            DxfViewport own = DraftingViewport();

            if (own != null)
            {
                return own.Handle;
            }

            CadSpace paper = PaperShown();
            return paper != null ? CadTexts.Format("ui.main.layout-2", paper.Name) : string.Empty;
        }

        /// <summary>
        /// SNAPUNIT as AutoCAD reads it: the drawing's snap spacing, the Y doubled while the snap is isometric, as AutoCAD keeps
        /// half the vertical spacing; SNAP Style Isometric 5 reads 8.6603,5.0000.
        /// </summary>
        private GeoPoint2 SnapUnit() => new GeoPoint2(Snap.GridX, Layout.Isometric ? 2.0 * Snap.GridY : Snap.GridY);

        /// <summary>
        /// SNAPUNIT set: both spacings above nought, kept as typed, so that 4,6 set while the snap is isometric reads 4,12 as
        /// AutoCAD's does; 0,5 or -1,1 refused.
        /// </summary>
        private bool TakeSnapUnit(GeoPoint2 value)
        {
            if (!(value.X > 0.0) || !(value.Y > 0.0))
            {
                return false;
            }

            SetSnapSpacing(value.X, value.Y);
            return true;
        }

        /// <summary>GRIDUNIT set: each spacing kept without its sign, as AutoCAD keeps -2,3 as 2,3; nought for the snap's.</summary>
        private bool TakeGridUnit(GeoPoint2 value)
        {
            SetGridSpacing(Math.Abs(value.X), Math.Abs(value.Y));
            return true;
        }

        /// <summary>
        /// DYNMODE as AutoCAD reads it: 1 pointer input, 2 dimensional input, 3 both, the value made negative while DYN is off
        /// so that F12 brings the same back, and 0 all off, which F12 turns to 3. The presenter's one box of dynamic input
        /// shows both whichever of 1 to 3 is set.
        /// </summary>
        private int DynamicMode()
        {
            int kept = Math.Abs(_dynamicMode);
            return DynamicInput.IsOn ? (kept == 0 ? 3 : kept) : -kept;
        }

        /// <summary>Gets DYNMODE as currently active, including its sign while DYN is off.</summary>
        internal int DynamicModeValue => DynamicMode();

        /// <summary>DYNMODE set: DYN on for 1 to 3, off for 0 and below, the value kept for F12.</summary>
        internal void SetDynamicMode(int value)
        {
            _dynamicMode = Math.Max(-3, Math.Min(3, value));
            SetToggle(DynamicInput, _dynamicMode > 0);
            RaiseDynamicInput();
        }

        /// <summary>DYNPROMPT set: 1 shows command prompting and input near the crosshairs, 0 hides them.</summary>
        internal void SetDynamicPrompt(int value)
        {
            bool on = value != 0;
            ChangeSettings(s => s.DynamicPrompt = on);

            if (!on)
            {
                CloseDynamicInputMenu();
            }

            RaiseDynamicInput();
        }

        /// <summary>
        /// Gets or sets SELECTIONCYCLING (-2 to 2) on the open drawing, or on the window while no drawing is open.
        /// Positive turns selection cycling on (1 Shift+Space, 2 also shows the list box); 0 and negative keep it off.
        /// </summary>
        internal int SelectionCycling
        {
            get => _current != null ? _current.Document.SelectionCycling : _selectionCycling;
            set
            {
                int clamped = Math.Max(-2, Math.Min(2, value));
                _selectionCycling = clamped;

                if (_current != null)
                {
                    _current.Document.SelectionCycling = clamped;
                }
            }
        }

        /// <summary>Applies a settings change from an auxiliary dialog such as Drafting Settings and raises notifications to save.</summary>
        internal void UpdateGlobalSettings(Action<GlobalSettings> change) => ChangeSettings(change);

        /// <summary>
        /// ORTHOMODE set: ORTHO follows, and 1 turns POLAR off, when ORTHOMODE is 1 already too (AUTOSNAP 63 to 55), as
        /// AutoCAD 2021 does; 0 leaves POLAR as it is.
        /// </summary>
        private void SetOrthomode(int value)
        {
            StatusToggleViewModel ortho = FindToggle("ORTHO");
            SetToggle(ortho, value != 0);
            TurnOffOtherOfOrthoAndPolar(ortho);
        }

        /// <summary>OSMODE set: the snaps of its bits ticked, and OSNAP off where it holds 16384, as AutoCAD reads it.</summary>
        private void SetOsmode(int value)
        {
            SnapModes = (CadSnapModes)(value & (SnapsOff - 1));
            SetToggle(FindToggle("OSNAP"), (value & SnapsOff) == 0);
        }

        /// <summary>
        /// AUTOSNAP as AutoCAD reads it: 1 the marker, 2 the snap's tooltip, 4 the magnet, 8 POLAR, 16 OTRACK, 32 the tooltips
        /// of polar, tracking and ortho; 63 with everything on.
        /// </summary>
        private int Autosnap() =>
            _autosnapExtra
            | (Snap.ShowsMarker ? 1 : 0)
            | (Snap.ShowsSnapTip ? 2 : 0)
            | (Snap.Magnet ? 4 : 0)
            | (FindToggle("POLAR").IsOn ? 8 : 0)
            | (FindToggle("OTRACK").IsOn ? 16 : 0)
            | (Snap.ShowsTrackingTip ? 32 : 0);

        /// <summary>AUTOSNAP set: the canvas draws the marker, the tips and the magnet by its bits 1, 2, 4 and 32, POLAR follows 8 and OTRACK 16, and upper/sign bits are preserved.</summary>
        private void SetAutosnap(int value)
        {
            _autosnapExtra = value & ~63;
            Snap.ShowsMarker = (value & 1) != 0;
            Snap.ShowsSnapTip = (value & 2) != 0;
            Snap.Magnet = (value & 4) != 0;
            Snap.ShowsTrackingTip = (value & 32) != 0;
            SetToggle(FindToggle("POLAR"), (value & 8) != 0);
            SetToggle(FindToggle("OTRACK"), (value & 16) != 0);
        }

        /// <summary>POLARMODE set: the snaps follow it and the window keeps it in the settings file, as POLARANG.</summary>
        internal void SetPolarMode(int value)
        {
            ApplyPolarMode(value);
            ChangeSettings(s => s.PolarMode = value);
        }

        /// <summary>
        /// POLARMODE's bits the snaps follow: 1 polar angles counted from the last segment, 2 tracking on every polar angle, 4
        /// the additional angles of POLARADDANG, 8 points acquired only with Shift held.
        /// </summary>
        private void ApplyPolarMode(int value)
        {
            Snap.PolarFromLastSegment = (value & 1) != 0;
            Snap.TracksPolarAngles = (value & 2) != 0;
            Snap.AdditionalPolarAngles =
                (value & 4) != 0 && CadUnits.TryAngles(_settings.PolarAddedAngles, 0, out double[] added)
                    ? added
                    : Array.Empty<double>();
            Snap.AcquiresWithShift = (value & 8) != 0;
        }

        /// <summary>
        /// POLARADDANG set, as AutoCAD takes it: up to ten angles parted by semicolons, read in the drawing's angle units and
        /// kept from nought up to a whole turn, written as the drawing writes angles (AUNITS, AUPREC), so that "33.5;-10" is
        /// kept as "34;350" at AUPREC 0; the window keeps it in the settings file, and the snaps hold it while POLARMODE has 4.
        /// </summary>
        internal bool SetPolarAddedAngles(string typed)
        {
            DxfDatabase database = _current?.Document.Database;
            int aunits = database?.Aunits ?? 0;

            if (!CadUnits.TryAngles(typed, aunits, out double[] angles))
            {
                return false;
            }

            int auprec = database?.Auprec ?? 0;
            string kept = string.Join(";", Array.ConvertAll(angles, a => CadUnits.Angle(a, aunits, auprec)));
            ChangeSettings(s => s.PolarAddedAngles = kept);
            ApplyPolarMode(_settings.PolarMode);
            return true;
        }

        /// <summary>
        /// The polar increment, in degrees, set for the snaps and in the settings in use, as POLARANG and Drafting Settings set
        /// it; the window keeps it in the settings file (<see cref="SettingsChanged"/>).
        /// </summary>
        internal void SetPolarAngle(double degrees)
        {
            Snap.PolarAngle = degrees * Math.PI / 180.0;
            ChangeSettings(s => s.PolarAngle = degrees);
        }

        /// <summary>
        /// Raised when a value of Global settings is changed from the command line or a dialog other than Global settings:
        /// PICKBOX, GRIPSIZE, GRIPMULTIFUNCTIONAL, APERTURE, GRIPDYNCOLOR, LWDISPLAY, POLARANG, the increment of Drafting Settings, the command line's Input
        /// Settings; and when what the settings remember changes: a command used, a misspelling corrected, a file opened or
        /// pinned. The window keeps the settings in use in the settings file, as it keeps DYN and OSMODE.
        /// </summary>
        public event EventHandler SettingsChanged;

        /// <summary>A value of Global settings changed in the settings in use, given to the canvas as settings applied are, and raised to be kept.</summary>
        private void ChangeSettings(Action<GlobalSettings> change)
        {
            bool transparency = _settings.TransparencyDisplay;
            change(_settings);
            bool redraws = transparency != _settings.TransparencyDisplay;

            foreach (KnownFile file in _files.Values)
            {
                if (file.Document != null)
                {
                    file.Document.GripSize = _settings.GripSize;
                    file.Document.GripMultifunctional = _settings.GripMultifunctional;
                    file.Document.GripDynamicColor = _settings.GripDynamicColor;
                    file.Document.TransparencyDisplay = _settings.TransparencyDisplay;
                }
            }

            if (redraws)
            {
                SyncStatusBarControls();
                Revision++;
            }

            Raise(nameof(Settings));
            SettingsApplied?.Invoke(this, EventArgs.Empty);
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
