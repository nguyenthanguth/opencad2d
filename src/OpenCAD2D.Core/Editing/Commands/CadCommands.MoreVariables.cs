using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The system variables an AutoCAD user types most that SETVAR lacked, each with the range, the refusal and the start
    /// AutoCAD 2021 gives it (checked in its console). The units of the drawing, LUNITS, LUPREC, AUNITS, AUPREC, ANGBASE,
    /// ANGDIR and INSUNITS, are the header's own and what UNITS sets; PLINEWID is the width PLINE starts at and PLINEGEN is
    /// given to the polylines PLINE, RECTANG and POLYGON make; FILLMODE 0 draws solids and wide polylines by their outlines
    /// and hides hatches; HPNAME, HPSCALE, HPANG, HPLAYER, HPASSOC, HPDOUBLE, HPGAPTOL, HPISLANDDETECTION and HPORIGINMODE are the
    /// settings of the next hatch (<see cref="CadDocument.HatchSettings"/>); DIMLAYER is the layer new dimensions go on and
    /// TEXTLAYER the layer new text (TEXT and MTEXT) goes on;
    /// CIRCLERAD, POLYSIDES, TRIMEXTENDMODE and ARRAYASSOCIATIVITY are what CIRCLE, POLYGON, TRIM, EXTEND and the array
    /// commands start with. EXPERT (0..5) suppresses confirmation prompts across -LAYER, -BLOCK, -INSERT, SAVEAS/SAVE, -WBLOCK,
    /// -LINETYPE, UCS, -VPORTS, -VIEW and -DIMSTYLE as in AutoCAD 2021. Those the presenter has no behaviour for, CMDECHO, HIGHLIGHT, PICKAUTO, PICKDRAG, OSNAPZ,
    /// ELEVATION, THICKNESS, MEASUREMENT,
    /// UNITMODE, LIMCHECK, SPLFRAME, SPLINETYPE, SPLINESEGS, QTEXTMODE, ATTMODE and USERI1 to USERI5 and USERR1 to USERR5, keep
    /// their value where AutoCAD does, in the drawing's header or for the session. DISTANCE, AREA and PERIMETER give the last
    /// measure DIST and AREA made, and LASTPOINT the last point given, in the user coordinate system. What AutoLISP routines
    /// ask of the program: PRODUCT, which is "OpenCAD2D" where AutoCAD gives "AutoCAD", ACADVER "24.0", the version of
    /// AutoCAD whose behaviour the presenter follows, CMDACTIVE and CMDNAMES for what runs, LISPINIT, BLIPMODE and MENUECHO, and
    /// the axes of the user coordinate system, UCSXDIR and UCSYDIR.
    /// </summary>
    internal static partial class CadCommands
    {
        internal const string TextEvalKey = "text.eval";

        /// <summary>The key LAYOUTCREATEVIEWPORT is kept under in a session: 1 makes a viewport in a new layout, 0 does not.</summary>
        internal const string LayoutCreateViewportKey = "layoutcreateviewport";

        /// <summary>The key PAPERUPDATE is kept under in a session: 1 takes the plot device's paper size when the device is changed, 0 keeps the layout's.</summary>
        internal const string PaperUpdateKey = "paperupdate";

        /// <summary>The key XDWGFADECTL is kept under in a session: the fade of external references, 50 by default, negative while the fade is off.</summary>
        internal const string XrefFadeKey = "xdwgfadectl";

        private const string TextFillKey = "text.fill";

        private const string TSpaceFacKey = "mtext.spacing";

        private const string TSpaceTypeKey = "mtext.tspaceType";

        private const string MTextColumnKey = "mtext.column";

        private const string MTextFixedKey = "mtext.fixed";

        private const string TextEditModeKey = "textedit.single";

        /// <summary>Whether EXPERT is at least <paramref name="level"/> (1..5), suppressing AutoCAD 2021's confirmation prompts up to that level.</summary>
        internal static bool ExpertAtLeast(CadCommandContext c, int level) => Kept(c.Session, "expert", 0.0) >= level;

        private static void AddMoreVariablesTo(CadCommandRegistry registry)
        {
            // The units of the drawing: how lengths and angles are shown, the direction of angle nought and the unit it is in.
            registry.AddVariable(HeaderWhole("LUNITS", 1, 5, d => d.Lunits, (d, v) => d.Lunits = v));
            registry.AddVariable(HeaderWhole("LUPREC", 0, 8, d => d.Luprec, (d, v) => d.Luprec = v));
            registry.AddVariable(HeaderWhole("AUNITS", 0, 4, d => d.Aunits, (d, v) => d.Aunits = v));
            registry.AddVariable(HeaderWhole("AUPREC", 0, 8, d => d.Auprec, (d, v) => d.Auprec = v));
            registry.AddVariable(
                CadSystemVariable
                    .Angle(
                        "ANGBASE",
                        true,
                        s => s.Document.KeptReals.Angbase.Read(s.Document.Database.Angbase),
                        (c, v) =>
                        {
                            double turned = CadUnits.NormalizeAngle(v);
                            c.Database.Angbase = turned;

                            // An angle within one turn is read as the drawing holds it (in degrees), as it was.
                            double held = c.Database.Angbase;
                            c.Document.KeptReals.Angbase.Keep(turned.Equals(v) ? held : v, held);
                        },
                        "$ANGBASE",
                        true
                    )
                    .TakingAnglesAsGiven()
            );
            registry.AddVariable(
                Flag("ANGDIR", s => s.Document.Database.Angdir, (c, v) => c.Database.Angdir = v, "$ANGDIR")
            );
            registry.AddVariable(
                HeaderWhole(
                    "INSUNITS",
                    0,
                    24,
                    d => (int)d.Insunits,
                    (d, v) => SetInsunits(d, (DxfUnits)v),
                    (c, v) => SinceR2000(c, "INSUNITS")
                )
            );
            registry.AddVariable(
                KeptWhole("INSUNITSDEFSOURCE", 0, 24, InsunitsDefSourceKey, 1).KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                KeptWhole("INSUNITSDEFTARGET", 0, 24, InsunitsDefTargetKey, 1).KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                HeaderWhole(
                    "MEASUREMENT",
                    0,
                    1,
                    d => (int)CadHeaderDefaults.MeasurementOf(d),
                    (d, v) => d.Measurement = (DxfMeasurementValue)v,
                    (c, v) => SinceR2000(c, "MEASUREMENT")
                )
            );
            registry.AddVariable(HeaderWhole("UNITMODE", 0, 1, d => d.Unitmode, (d, v) => d.Unitmode = v));

            // The width and the linetype generation of the polylines PLINE makes, and what the header keeps for new objects.
            registry.AddVariable(
                CadSystemVariable.Number(
                    "PLINEWID",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.Database.Plinewid,
                    (c, v) => c.Database.Plinewid = v,
                    check: v => v < 0.0 ? CadTexts.Get("cmd.more-variables.cannot-set-plinewid-to-that-value") : null
                )
            );
            registry.AddVariable(
                Flag("PLINEGEN", s => s.Document.Database.Plinegen, (c, v) => c.Database.Plinegen = v, "$PLINEGEN")
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PELLIPSE",
                        true,
                        0,
                        1,
                        s =>
                            ReadDrawingIntVariable(
                                s.Document.Database,
                                "PELLIPSE",
                                0,
                                (int)Kept(s, PellipseKey, 0.0),
                                0,
                                1
                            ),
                        (c, v) => WriteDrawingIntVariable(c.Database, "PELLIPSE", v, n => c.Remember(PellipseKey, n)),
                        "PELLIPSE"
                    )
                    .StoredInDictionary()
            );
            registry.AddVariable(
                Flag("FILLMODE", s => s.Document.Database.Fillmode, (c, v) => c.Database.Fillmode = v, "$FILLMODE")
            );
            // How many lines a curved face of a solid is drawn with: taken up at the next regeneration, as in AutoCAD.
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "ISOLINES",
                        true,
                        0,
                        2047,
                        s => CadSolids.IsolinesOf(s.Document.Database),
                        (c, v) => WriteDrawingIntVariable(c.Database, "ISOLINES", v, null),
                        "ISOLINES"
                    )
                    .StoredInDictionary()
            );
            registry.AddVariable(
                Flag("DISPSILH", s => s.Document.Database.DispSilh, (c, v) => c.Database.DispSilh = v, "$DISPSILH")
            );
            // How finely STLOUT cuts curved faces into triangles, kept in a DWG; a DXF holds none, as AutoCAD's.
            registry.AddVariable(
                CadSystemVariable.Number(
                    "FACETRES",
                    true,
                    CadSystemVariable.RealBound.Positive,
                    false,
                    s => s.Document.Database.Facetres,
                    (c, v) => c.Database.Facetres = v,
                    most: 10.0,
                    check: v => v < 0.01 ? CadTexts.Get("cmd.more-variables.cannot-set-facetres-to-that-value") : null
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "ELEVATION",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s =>
                        s.Document.WorkingSpace.IsModel
                            ? s.Document.Database.Elevation
                            : s.Document.Database.Pelevation,
                    (c, v) =>
                    {
                        if (c.Space.IsModel)
                        {
                            c.Database.Elevation = v;
                        }
                        else
                        {
                            c.Database.Pelevation = v;
                        }
                    }
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "THICKNESS",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.Database.Thickness,
                    (c, v) => c.Database.Thickness = v
                )
            );
            registry.AddVariable(
                Flag("LIMCHECK", s => s.Document.Database.Limcheck, (c, v) => c.Database.Limcheck = v, "$LIMCHECK")
            );
            registry.AddVariable(
                Flag("SPLFRAME", s => s.Document.Database.Splframe, (c, v) => c.Database.Splframe = v, "$SPLFRAME")
            );
            registry.AddVariable(
                Flag("QTEXTMODE", s => s.Document.Database.Qtextmode, (c, v) => c.Database.Qtextmode = v, "$QTEXTMODE")
            );
            registry.AddVariable(
                Flag("VISRETAIN", s => s.Document.Database.Visretain, (c, v) => c.Database.Visretain = v, "$VISRETAIN")
            );
            registry.AddVariable(
                HeaderWhole(
                    "XEDIT",
                    0,
                    1,
                    d => d.XrefEditEnabled ? 1 : 0,
                    (d, v) => d.XrefEditEnabled = v != 0,
                    (c, v) => SinceR2000(c, "XEDIT")
                )
            );
            registry.AddVariable(HeaderWhole("ATTMODE", 0, 2, d => d.Attmode, (d, v) => d.Attmode = v));

            // AutoCAD takes any whole number of 0 to 32767 for the spline of a fitted polyline and any of -32768 to 32767 but
            // nought for its segments; the header holds 5 or 6, and -32768 to 32767 but nought.
            registry.AddVariable(
                HeaderWhole(
                    "SPLINETYPE",
                    0,
                    short.MaxValue,
                    d => d.Splinetype,
                    (d, v) => d.Splinetype = v,
                    (c, v) =>
                        v == 5 || v == 6 ? null : CadTexts.Get("cmd.more-variables.cannot-set-splinetype-to-that-value")
                )
            );
            registry.AddVariable(
                HeaderWhole(
                    "SPLINESEGS",
                    short.MinValue,
                    short.MaxValue,
                    d => d.Splinesegs,
                    (d, v) => d.Splinesegs = v,
                    (c, v) => v == 0 ? CadTexts.Get("cmd.more-variables.cannot-set-splinesegs-to-that-value") : null
                )
            );

            // The five whole numbers and the five reals the drawing keeps for programs, and the five texts kept while it is open.
            AddUserVariablesTo(registry);
            AddUserTextsTo(registry);

            // The drafting aids programs save and put back, as a session with no window keeps them; a window puts its own
            // settings under these names.
            AddDraftingAidsTo(registry);

            // What CIRCLE, POLYGON, TRIM, EXTEND and the array commands start with, kept by the session as the commands keep it.
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CIRCLERAD",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => Kept(s, "circle", 0.0),
                    (c, v) => c.Remember("circle", v),
                    check: v => v < 0.0 ? CadTexts.Get("cmd.more-variables.cannot-set-circlerad-to-that-value") : null
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "POLYSIDES",
                    false,
                    3,
                    1024,
                    s => (int)Kept(s, "polygon.sides", 4.0),
                    (c, v) => c.Remember("polygon.sides", v)
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "DONUTID",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => Kept(s, DonutInsideKey, 0.5),
                    (c, v) => c.Remember(DonutInsideKey, v),
                    check: v => v < 0.0 ? CadTexts.Get("cmd.more-variables.cannot-set-donutid-to-that-value") : null
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "DONUTOD",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => Kept(s, DonutOutsideKey, 1.0),
                    (c, v) => c.Remember(DonutOutsideKey, v),
                    check: v => v <= 0.0 ? CadTexts.Get("cmd.more-variables.cannot-set-donutod-to-that-value") : null
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "TRIMEXTENDMODE",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, ModeKey, 1.0),
                        (c, v) => c.Remember(ModeKey, v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(KeptWhole("EDGEMODE", 0, 1, EdgeKey, 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("PROJMODE", 0, 2, ProjectionKey, 1).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                KeptWhole("ARRAYASSOCIATIVITY", 0, 1, ArrayAssociativityKey, 1).KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(KeptWhole("ARRAYTYPE", 0, 2, ArrayTypeKey, 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("EXPLMODE", 0, 1, "explmode", 1));
            registry.AddVariable(KeptWhole("QAFLAGS", 0, 32767, "qaflags", 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("DELOBJ", -3, 3, DelobjKey, 3).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("OFFSETGAPTYPE", 0, 2, OffsetGapTypeKey, 0).KeptIn(CadVariableStorage.App));

            // EXPERT (0..5) suppresses confirmation prompts at levels 1..5, matching AutoCAD 2021.
            registry.AddVariable(KeptWhole("EXPERT", 0, 5, "expert", 0));

            // Kept by the session with no behaviour behind them in the presenter, as AutoCAD starts them.
            registry.AddVariable(KeptWhole("CMDECHO", 0, 1, "cmdecho", 1));
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "RE-INIT",
                    false,
                    0,
                    31,
                    _ => 0,
                    (c, v) =>
                    {
                        if ((v & 16) != 0)
                        {
                            ReloadPgpEverywhere(c);
                        }
                    }
                )
            );
            registry.AddVariable(KeptWhole("HIGHLIGHT", 0, 1, "highlight", 1));
            registry.AddVariable(KeptWhole("PICKAUTO", -7, 7, "pickauto", 5).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("PICKDRAG", 0, 2, "pickdrag", 2).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("PREVIEWFILTER", 0, 63, "previewfilter", 3).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("OSNAPZ", 0, 1, "osnapz", 0));
            // The running object snaps of a session with no window (a script, AutoLISP, the MCP server, a Python tool): none, so that
            // typed points stay exact; -OSNAP and the routines that save OSMODE, set it and put it back find it. A window adds its own,
            // which replaces this.
            registry.AddVariable(KeptWhole("OSMODE", 0, 32767, "osmode", 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("XREFTYPE", 0, 1, XrefTypeKey, 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("XLOADCTL", 0, 2, "xloadctl", 2).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                KeptWhole("LAYOUTCREATEVIEWPORT", 0, 1, LayoutCreateViewportKey, 1).KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(KeptWhole("PAPERUPDATE", 0, 1, PaperUpdateKey, 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("XDWGFADECTL", -90, 90, XrefFadeKey, 50).KeptIn(CadVariableStorage.App));
            // The variables of Options' System, User Preferences, Drafting and Selection tabs that AutoCAD keeps in the registry and
            // the canvas and the Properties palette read through the settings.
            registry.AddVariable(KeptWhole("DBLCLKEDIT", 0, 1, "dblclkedit", 1).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                KeptWhole("HYPERLINKOPTIONS", 0, 1, "hyperlinkoptions", 1).KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(KeptWhole("APBOX", 0, 1, "apbox", 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("AUTOSNAPSIZE", 1, 20, "autosnapsize", 5).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("TRACKPATH", 0, 3, "trackpath", 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                KeptWhole("PROPOBJLIMIT", 0, 32767, "propobjlimit", 25000).KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(KeptWhole("OSNAPCOORD", 0, 2, "osnapcoord", 2).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "OSOPTIONS",
                        false,
                        0,
                        7,
                        s => s.Document.OsnapOptions,
                        (c, v) => c.Document.OsnapOptions = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(KeptWhole("REFPATHTYPE", 0, 2, RefPathTypeKey, 1).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("IMAGEHLT", 0, 1, "imagehlt", 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                KeptWhole("UOSNAP", 0, 2, "uosnap", 1)
                    .KeptIn(CadVariableStorage.App)
                    .RefusingRange("Requires 0 or 1 only")
            );

            // How HATCH shows its settings: the command line alone (0), the Hatch dialog (1) or the Hatch Creation tab (2).
            registry.AddVariable(KeptWhole("HPDLGMODE", 0, 2, HatchDialogModeKey, 2).KeptIn(CadVariableStorage.App));

            // Object type BOUNDARY and -BOUNDARY create: 1 polyline (default), 0 region.
            registry.AddVariable(KeptWhole("HPBOUND", 0, 1, BoundaryObjectTypeKey, 1));

            // Whether HATCH keeps a polyline of each boundary it found, which -HATCH's Retain boundary sets too.
            registry.AddVariable(KeptWhole("HPBOUNDRETAIN", 0, 1, HatchRetainKey, 0));

            // The settings of the next hatch, which the hatch dialog and -HATCH hold too.
            registry.AddVariable(
                CadSystemVariable.Text(
                    "HPNAME",
                    false,
                    s => HatchNameOf(s.Document.HatchSettings),
                    HatchNameTyped,
                    customUndo: true
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "HPSCALE",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.HatchSettings.Scale,
                    (c, v) => c.Document.HatchSettings.Scale = v,
                    check: v => v > 0.0 ? null : CadTexts.Get("cmd.more-variables.cannot-set-hpscale-to-that-value")
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Angle(
                        "HPANG",
                        false,
                        s => s.Document.HatchSettings.AngleKept,
                        (c, v) => c.Document.HatchSettings.AngleKept = v,
                        null,
                        true
                    )
                    .TakingAnglesAsGiven()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Optional(
                        "HPLAYER",
                        "use current", // not translated: the value a variable shows, read by programs
                        s => s.Document.HatchSettings.Layer ?? "use current", // not translated: the value a variable shows, read by programs
                        (c, typed) =>
                            WriteDrawingLayerVariable(c, "HPLAYER", typed, v =>
                                c.Document.HatchSettings.SetLayerMemory(v)
                            ),
                        true,
                        lispNone: "."
                    )
                    .StoredInDictionary()
                    .AllowingSpaces()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "HPASSOC",
                        false,
                        0,
                        1,
                        s => s.Document.HatchSettings.Associative ? 1 : 0,
                        (c, v) => c.Document.HatchSettings.Associative = v != 0
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "HPDOUBLE",
                    false,
                    0,
                    1,
                    s => s.Document.HatchSettings.Double ? 1 : 0,
                    (c, v) => c.Document.HatchSettings.Double = v != 0
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Number(
                        "HPGAPTOL",
                        false,
                        CadSystemVariable.RealBound.Finite,
                        false,
                        s => s.Document.HatchSettings.GapTolerance,
                        (c, v) => c.Document.HatchSettings.GapTolerance = v,
                        check: v =>
                            v < 0.0 || v > 5000.0
                                ? CadTexts.Get("cmd.more-variables.cannot-set-hpgaptol-to-that-value")
                                : null
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "HPISLANDDETECTION",
                    false,
                    0,
                    2,
                    s => (int)s.Document.HatchSettings.IslandStyle,
                    (c, v) => c.Document.HatchSettings.IslandStyle = (DxfHatchStyle)v
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "HPORIGINMODE",
                        false,
                        0,
                        5,
                        s => (int)s.Document.HatchSettings.OriginMode,
                        (c, v) => c.Document.HatchSettings.OriginMode = (CadHatchOriginMode)v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "HPSPACE",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.HatchSettings.Spacing,
                    (c, v) => c.Document.HatchSettings.Spacing = v,
                    check: v => v > 0.0 ? null : CadTexts.Get("cmd.more-variables.cannot-set-hpspace-to-that-value")
                )
            );
            CadSystemVariable hatchOrigin = CadSystemVariable.Point(
                "HPORIGIN",
                false,
                false,
                s => new GeoPoint3(s.Document.HatchSettings.OriginX, s.Document.HatchSettings.OriginY, 0.0),
                (c, p) =>
                {
                    c.Document.HatchSettings.OriginX = p.X;
                    c.Document.HatchSettings.OriginY = p.Y;
                },
                null
            );
            hatchOrigin.KeptInUcs = true;
            registry.AddVariable(hatchOrigin);
            registry.AddVariable(KeptWhole("HPSEPARATE", 0, 1, HatchSeparateKey, 0));
            registry.AddVariable(KeptWhole("HPDRAWORDER", 0, 4, HatchOrderKey, 3));

            // Variables AutoCAD 2021 keeps that nothing here acts on, as its console gave them: the range and the words of a
            // refusal, a value of the app (HPMAXLINES, ATTIPE, MAXSORT) kept from one run to the next, the rest for this run.
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "HPMAXLINES",
                        false,
                        0,
                        int.MaxValue,
                        s => (int)Kept(s, "hatch.maxlines", 100000),
                        (c, v) => c.Remember("hatch.maxlines", v),
                        check: (c, v) => v < 100 || v > 10000000 ? RefuseInvalidValue(c, "HPMAXLINES") : null
                    )
                    .RefusingRange(CadTexts.Get("cmd.common.requires-integer"))
                    .WithRule(CadTexts.Get("cmd.more-variables.a-whole-number-from-100-to"))
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "HPOBJWARNING",
                        false,
                        0,
                        int.MaxValue,
                        s => (int)Kept(s, "hatch.objwarning", 10000),
                        (c, v) => c.Remember("hatch.objwarning", v),
                        check: (c, v) => v < 1 ? RefuseInvalidValue(c, "HPOBJWARNING") : null
                    )
                    .RefusingRange(CadTexts.Get("cmd.common.requires-integer"))
                    .WithRule(CadTexts.Get("cmd.more-variables.a-whole-number-from-1-to"))
            );
            registry.AddVariable(KeptWhole("HPINHERIT", 0, 1, HatchInheritKey, 0));
            registry.AddVariable(KeptWhole("BLOCKEDITLOCK", 0, 1, "blockeditlock", 0));
            registry.AddVariable(
                CadSystemVariable
                    .Switch(
                        "ATTIPE",
                        false,
                        s => Kept(s, "attipe", 0.0) != 0.0,
                        (c, v) => c.Remember("attipe", v ? 1.0 : 0.0),
                        null
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(KeptWhole("MAXSORT", 0, 32767, "maxsort", 1000).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                CadSystemVariable.Number(
                    "TRACEWID",
                    true,
                    CadSystemVariable.RealBound.NonNegative,
                    false,
                    s => s.Document.Database.Tracewid,
                    (c, v) => c.Database.Tracewid = v
                )
            );

            // INSNAME is the block -INSERT offers, which an insert sets.
            registry.AddVariable(
                CadSystemVariable.Optional("INSNAME", "none", s => s.LastBlock ?? string.Empty, InsertNameTyped) // not translated: the value a variable shows, read by programs
            );
            registry.AddVariable(
                CadSystemVariable.Optional(
                    "HPTRANSPARENCY",
                    "use current", // not translated: the value a variable shows, read by programs
                    s => FormatHatchTransparency(s.Document.HatchSettings.Transparency, "use current"), // not translated: the value a variable shows, read by programs
                    (c, typed) =>
                    {
                        if (!TryParseHatchTransparency(typed.Trim(), true, out DxfTransparency? parsed))
                        {
                            return CadTexts.Get("cmd.more-variables.cannot-set-hptransparency-to-that-value");
                        }

                        c.Document.HatchSettings.Transparency = parsed;
                        return null;
                    },
                    lispNone: "."
                )
            );
            registry.AddVariable(
                CadSystemVariable.Optional(
                    "HPBACKGROUNDCOLOR",
                    "none", // not translated: the value a variable shows, read by programs
                    s =>
                        s.Document.HatchSettings.BackgroundColor == null
                            ? "none"
                            : FormatHatchColorVariable(s.Document.HatchSettings.BackgroundColor),
                    (c, typed) =>
                    {
                        if (string.IsNullOrEmpty(typed))
                        {
                            c.Document.HatchSettings.BackgroundColor = null;
                            return null;
                        }

                        if (!TryParseHatchColorVariable(typed, false, out DxfColor color))
                        {
                            return CadTexts.Get("cmd.more-variables.cannot-set-hpbackgroundcolor-to-that-value");
                        }

                        c.Document.HatchSettings.BackgroundColor = color;
                        return null;
                    },
                    lispNone: "."
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "HPANNOTATIVE",
                    false,
                    0,
                    1,
                    s => s.Document.HatchSettings.Annotative ? 1 : 0,
                    (c, v) => c.Document.HatchSettings.Annotative = v != 0
                )
            );
            registry.AddVariable(
                CadSystemVariable.Optional(
                    "HPCOLOR",
                    "use current", // not translated: the value a variable shows, read by programs
                    s =>
                        s.Document.HatchSettings.Color == null
                            ? "use current" // not translated: the value a variable shows, read by programs
                            : FormatHatchColorVariable(s.Document.HatchSettings.Color),
                    (c, typed) =>
                    {
                        if (string.IsNullOrEmpty(typed))
                        {
                            c.Document.HatchSettings.Color = null;
                            return null;
                        }

                        if (!TryParseHatchColorVariable(typed, true, out DxfColor color))
                        {
                            return CadTexts.Get("cmd.more-variables.cannot-set-hpcolor-to-that-value");
                        }

                        c.Document.HatchSettings.Color = color;
                        return null;
                    },
                    lispNone: "."
                )
            );
            registry.AddVariable(KeptWhole("HPISLANDDETECTIONMODE", 0, 1, HatchIslandsKey, 1));
            registry.AddVariable(
                CadSystemVariable
                    .Angle(
                        "GFANG",
                        false,
                        s => s.Document.HatchSettings.GradientAngleKept,
                        (c, v) => c.Document.HatchSettings.GradientAngleKept = v,
                        null,
                        true
                    )
                    .TakingAnglesAsGiven()
            );
            registry.AddVariable(
                CadSystemVariable.Text(
                    "GFCLR1",
                    false,
                    s => FormatHatchColorVariable(s.Document.HatchSettings.GradientColor1),
                    (c, typed) =>
                    {
                        if (!TryParseHatchColorVariable(typed, false, out DxfColor color))
                        {
                            return CadTexts.Get("cmd.more-variables.cannot-set-gfclr1-to-that-value");
                        }

                        c.Document.HatchSettings.GradientColor1 = color;
                        return null;
                    }
                )
            );
            registry.AddVariable(
                CadSystemVariable.Text(
                    "GFCLR2",
                    false,
                    s => FormatHatchColorVariable(s.Document.HatchSettings.GradientColor2),
                    (c, typed) =>
                    {
                        if (!TryParseHatchColorVariable(typed, false, out DxfColor color))
                        {
                            return CadTexts.Get("cmd.more-variables.cannot-set-gfclr2-to-that-value");
                        }

                        c.Document.HatchSettings.GradientColor2 = color;
                        return null;
                    }
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "GFCLRLUM",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.HatchSettings.GradientTint,
                    (c, v) => c.Document.HatchSettings.GradientTint = v,
                    check: v =>
                        v < 0.0 || v > 1.0 ? CadTexts.Get("cmd.more-variables.cannot-set-gfclrlum-to-that-value") : null
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "GFCLRSTATE",
                    false,
                    0,
                    1,
                    s => s.Document.HatchSettings.GradientOneColor ? 1 : 0,
                    (c, v) => c.Document.HatchSettings.GradientOneColor = v != 0
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "GFNAME",
                    false,
                    1,
                    9,
                    s => GradientNumberOf(s.Document.HatchSettings.GradientName),
                    (c, v) => c.Document.HatchSettings.GradientName = GradientNamesByNumber[v - 1]
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "GFSHIFT",
                    false,
                    0,
                    1,
                    s => s.Document.HatchSettings.GradientCentered ? 0 : 1,
                    (c, v) => c.Document.HatchSettings.GradientCentered = v == 0
                )
            );

            // The layer new dimensions go on, which DIM's LAyer sets too; "." for the current layer.
            registry.AddVariable(
                CadSystemVariable
                    .Optional(
                        "DIMLAYER",
                        "use current", // not translated: the value a variable shows, read by programs
                        s => s.DimLayer ?? "use current", // not translated: the value a variable shows, read by programs
                        (c, typed) =>
                            WriteDrawingLayerVariable(c, "DIMLAYER", typed, v => c.Session.SetDimLayerMemory(v)),
                        true,
                        lispNone: "."
                    )
                    .StoredInDictionary()
                    .AllowingSpaces()
            );

            // The layer new text goes on, as DIMLAYER is for dimensions; "." for the current layer. TEXT and MTEXT take it.
            registry.AddVariable(
                CadSystemVariable
                    .Optional(
                        "TEXTLAYER",
                        "use current", // not translated: the value a variable shows, read by programs
                        s => s.TextLayer ?? "use current", // not translated: the value a variable shows, read by programs
                        (c, typed) =>
                            WriteDrawingLayerVariable(c, "TEXTLAYER", typed, v => c.Session.SetTextLayerMemory(v)),
                        true,
                        lispNone: "."
                    )
                    .StoredInDictionary()
                    .AllowingSpaces()
            );

            // Text display, evaluation, MTEXT line spacing/columns/editor and TEXTEDIT repeat mode, as AutoCAD 2021 keeps them.
            registry.AddVariable(KeptWhole("TEXTFILL", 0, 1, TextFillKey, 1).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("TEXTEVAL", 0, 1, TextEvalKey, 0));
            registry.AddVariable(
                CadSystemVariable.Number(
                    "TSPACEFAC",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => Kept(s, TSpaceFacKey, 1.0),
                    (c, v) => c.Remember(TSpaceFacKey, v),
                    check: v =>
                        v < 0.25 || v > 4.0
                            ? CadTexts.Get("cmd.more-variables.cannot-set-tspacefac-to-that-value")
                            : null
                )
            );
            registry.AddVariable(KeptWhole("TSPACETYPE", 1, 2, TSpaceTypeKey, 1));
            registry.AddVariable(KeptWhole("MTEXTCOLUMN", 0, 2, MTextColumnKey, 2));
            registry.AddVariable(KeptWhole("MTEXTFIXED", 0, 2, MTextFixedKey, 2).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("TEXTEDITMODE", 0, 1, TextEditModeKey, 0).KeptIn(CadVariableStorage.App));

            // What the commands measured and the last point, for the user to read.
            registry.AddVariable(MeasuredVariable("DISTANCE", DistanceKey));
            registry.AddVariable(MeasuredVariable("AREA", AreaKey));
            registry.AddVariable(MeasuredVariable("PERIMETER", PerimeterKey));
            registry.AddVariable(
                CadSystemVariable
                    .Point3(
                        "LASTPOINT",
                        false,
                        s => s.Ucs.ToUcs(s.LastPoint3),
                        (c, v) => c.Session.SetLastPoint(c.Session.Ucs.ToWorld(v)),
                        inUcs: true
                    )
                    .KeptIn(CadVariableStorage.NotSaved)
            );

            // What AutoLISP routines ask of the program: which one it is, and what is running.
            registry.AddVariable(CadSystemVariable.ReadOnly("PRODUCT", CadVariableKind.Text, s => "\"OpenCAD2D\""));
            registry.AddVariable(CadSystemVariable.ReadOnly("ACADVER", CadVariableKind.Text, s => "\"24.0\""));

            // PROGRAM and PLATFORM read as AutoCAD 2021's console gives them (probe q6), so that a routine that tests them takes
            // AutoCAD's path; PRODUCT is the one that tells the programs apart. ERRNO is the number AutoLISP's failing functions
            // leave in AutoCAD, 0 at the start, here kept as set: AutoCAD takes a whole number of a short's range (probe p5: -5 and
            // 7 taken, 40000, 2.5 and "x" refused); the bounds are ours.
            registry.AddVariable(CadSystemVariable.ReadOnly("PROGRAM", CadVariableKind.Text, s => "\"acad\""));
            registry.AddVariable(
                CadSystemVariable.ReadOnly("PLATFORM", CadVariableKind.Text, s =>
                    "\"Microsoft Windows NT Version 6.2 (x64)\"" // not translated: the value a variable shows, read by programs
                )
            );
            registry.AddVariable(
                KeptWhole("ERRNO", 0, short.MaxValue, "errno", 0)
                    .WithoutUndo()
                    .AllowingLispSet(
                        (c, v) =>
                        {
                            if (
                                !CadSystemVariable.TryWhole(v, out int number)
                                || number < short.MinValue
                                || number > short.MaxValue
                            )
                            {
                                return false;
                            }

                            c.Remember("errno", number);
                            return true;
                        }
                    )
            );

            // The centre of the view in the user coordinate system (the origin where the session has no canvas, which is ours: the
            // console's own 3.8274,0,0 is its default window), and the state of UNDO as the bits AutoCAD adds (probe p5): 1 on, 2
            // One, 4 Auto, 8 a group open, 16 Combine, 32 Layer; None is 0.
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "VIEWCTR",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(ViewCentre(s), true),
                        s => new[] { ViewCentre(s).X, ViewCentre(s).Y, ViewCentre(s).Z }
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            // The end of the last line or arc drawn, the way it ran there, against the X axis of the UCS: the way Enter at ARC
            // goes on. 0 until one is drawn; a circle, a rectangle or an entmake leaves it, as AutoCAD 2021 does.
            registry.AddVariable(
                CadSystemVariable.ReadOnly(
                    "LASTANGLE",
                    CadVariableKind.Real,
                    s => CadUnits.Angle(LastAngle(s), s.Document.Database.Aunits, s.Document.Database.Auprec),
                    s => new[] { LastAngle(s) }
                )
            );
            // The angle of the snap of the viewport worked in, which the drawing keeps; a window registers its own over this one.
            registry.AddVariable(
                CadSystemVariable
                    .Angle("SNAPANG", true, SnapAngle, (c, v) =>
                        WriteDrafting(c, viewport => viewport.SnapAngle = v, tile => tile.SnapAngle = v)
                    )
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "VIEWSIZE",
                        CadVariableKind.Real,
                        s => CadSystemVariable.Show(ViewSize(s), false),
                        s => new[] { ViewSize(s) }
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "VIEWTWIST",
                        CadVariableKind.Real,
                        s => CadUnits.Angle(ViewTwist(s), s.Document.Database.Aunits, s.Document.Database.Auprec),
                        s => new[] { ViewTwist(s) }
                    )
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "VIEWDIR",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(ViewDirectionInUcs(s), true),
                        s => CoordinatesOf(ViewDirectionInUcs(s))
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "SCREENSIZE",
                        CadVariableKind.Point,
                        s =>
                        {
                            GeoVector2 size = ScreenSize(s);
                            return CadSystemVariable.Show(new GeoPoint3(size.X, size.Y, 0.0), false);
                        },
                        s =>
                        {
                            GeoVector2 size = ScreenSize(s);
                            return new[] { size.X, size.Y };
                        }
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.NotSaved)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "VSMIN",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(VirtualScreenCorner(s, max: false), true),
                        s => CoordinatesOf(VirtualScreenCorner(s, max: false))
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "VSMAX",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(VirtualScreenCorner(s, max: true), true),
                        s => CoordinatesOf(VirtualScreenCorner(s, max: true))
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "WORLDUCS",
                        CadVariableKind.Integer,
                        s => s.Ucs.IsWorld ? "1" : "0",
                        s => new double[] { s.Ucs.IsWorld ? 1 : 0 }
                    )
                    .KeptIn(CadVariableStorage.NotSaved)
            );
            registry.AddVariable(KeptWhole("UCSVIEW", 0, 1, UcsViewKey, 1).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                CadSystemVariable.ReadOnly(
                    "UNDOCTL",
                    CadVariableKind.Integer,
                    s => UndoBits(s.Document).ToString(CultureInfo.InvariantCulture),
                    s => new double[] { UndoBits(s.Document) }
                )
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly(
                    "UNDOMARKS",
                    CadVariableKind.Integer,
                    s => s.Document.UndoMarkCount.ToString(CultureInfo.InvariantCulture),
                    s => new double[] { s.Document.UndoMarkCount }
                )
            );
            registry.AddVariable(KeptWhole("LISPINIT", 0, 1, "lispinit", 1).KeptIn(CadVariableStorage.App));

            // Whether acad.lsp is loaded into every drawing that is opened (1) or into the first one only (0, AutoCAD 2021's start, fp3 a5).
            registry.AddVariable(KeptWhole("ACADLSPASDOC", 0, 1, "acadlspasdoc", 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(
                CadSystemVariable.ReadOnly(
                    "CMDACTIVE",
                    CadVariableKind.Integer,
                    s => CommandsActive(s).ToString(CultureInfo.InvariantCulture),
                    s => new double[] { CommandsActive(s) }
                )
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("CMDNAMES", CadVariableKind.Text, s =>
                    "\"" + (s.ActiveCommand?.Name ?? string.Empty) + "\""
                )
            );
            registry.AddVariable(KeptWhole("BLIPMODE", 0, 1, "blipmode", 0).KeptIn(CadVariableStorage.App));
            registry.AddVariable(KeptWhole("MENUECHO", 0, 15, "menuecho", 0));
            registry.AddVariable(KeptWhole("DRAWORDERCTL", 0, 3, "draworderctl", 3).KeptIn(CadVariableStorage.Drawing));

            // The axes of the user coordinate system, in the world's.
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "UCSXDIR",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(P3(s.Ucs.XAxis), true),
                        s => CoordinatesOf(P3(s.Ucs.XAxis))
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "UCSYDIR",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(P3(s.Ucs.YAxis), true),
                        s => CoordinatesOf(P3(s.Ucs.YAxis))
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );

            // The dimension variables, which the header holds as those new dimensions take.
            AddDimVariablesTo(registry);

            // The gate in front of the files of code: SECURELOAD, TRUSTEDPATHS and LEGACYCODESEARCH.
            AddLoadSecurityVariablesTo(registry);
        }

        /// <summary>
        /// CMDACTIVE: 1 while a command runs, 2 while a transparent one does too, and 4 while a script runs, as AutoCAD 2021
        /// sums them.
        /// </summary>
        private static int CommandsActive(CadCommandSession session) =>
            (session.ActiveCommand != null ? 1 : 0)
            | (session.HasTransparentCommand ? 2 : 0)
            | (session.IsScriptRunning || session.IsScriptPending ? 4 : 0);

        /// <summary>The view VIEWCTR and VIEWSIZE read from: the canvas's work view, or the session's headless console view.</summary>
        private static CadView ActiveView(CadCommandSession session) => session.WorkView ?? session.CommandView;

        /// <summary>LASTANGLE: the way the last line or arc drawn ran at its end, counted from the X axis of the UCS; 0 where none was.</summary>
        private static double LastAngle(CadCommandSession session)
        {
            if (!(session.LastSegment is GeoVector2 way))
            {
                return 0.0;
            }

            GeoPoint3 end = session.Ucs.ToUcs(new GeoPoint3(way.X, way.Y, 0.0));
            GeoPoint3 start = session.Ucs.ToUcs(new GeoPoint3(0.0, 0.0, 0.0));
            return Math.Atan2(end.Y - start.Y, end.X - start.X);
        }

        /// <summary>SNAPANG: the snap angle of the viewport worked in, in radians.</summary>
        private static double SnapAngle(CadCommandSession session) =>
            ReadDrafting(session, viewport => viewport.SnapAngle, tile => tile.SnapAngle, 0.0);

        private static IEnumerable<DxfViewportTableRecord> ActiveTiles(DxfDatabase database) =>
            database.ViewportTable.Where(r => string.Equals(r.Name, "*Active", StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// VIEWCTR: the point of the drawing at the centre of the view worked in, in the user coordinate system (the active
        /// viewport's view centre in MSPACE), its Z the ELEVATION, as AutoCAD 2021 gives it: (5, 5, 7.5) at ELEVATION 7.5.
        /// </summary>
        private static GeoPoint3 ViewCentre(CadCommandSession session)
        {
            if (session.Document.ActiveViewport is DxfViewport viewport && viewport.ViewHeight > 0.0)
            {
                GeoPoint2 center = CadViewports.FromView(viewport, viewport.ViewCenter);
                return AtElevation(session, center.X, center.Y);
            }

            // With no window the view is the session's own (CommandView): the drawing's saved active view (the origin
            // when it has none) until a ZOOM or a PAN moves it.
            CadView view = ActiveView(session);
            return AtElevation(session, view.CenterX, view.CenterY);
        }

        private static GeoPoint3 AtElevation(CadCommandSession session, double x, double y)
        {
            GeoPoint3 point = session.Ucs.ToUcs(new GeoPoint3(x, y, 0.0));
            DxfDatabase database = session.Document.Database;
            return new GeoPoint3(
                point.X,
                point.Y,
                session.Document.WorkingSpace.IsModel ? database.Elevation : database.Pelevation
            );
        }

        /// <summary>VIEWSIZE: the height of the view worked in, in drawing units (the active viewport's view height in MSPACE).</summary>
        private static double ViewSize(CadCommandSession session)
        {
            if (session.Document.ActiveViewport is DxfViewport viewport && viewport.ViewHeight > 0.0)
            {
                return viewport.ViewHeight;
            }

            CadView view = ActiveView(session);
            return view.Height / view.PixelsPerUnit;
        }

        /// <summary>
        /// SCREENSIZE: the pixels of the view worked in; through a viewport of a layout the viewport's, its size on the paper
        /// by the pixels the layout's view gives a unit, and no more than that view's: a viewport 250 by 200 in a view of
        /// 1.798 pixels to the millimetre is 449 by 359, as AutoCAD 2021 answers to within its border of two pixels.
        /// </summary>
        private static GeoVector2 ScreenSize(CadCommandSession session)
        {
            if (!TryViewportPixels(session, out GeoVector2 pixels))
            {
                CadView view = ActiveView(session);
                return new GeoVector2(view.Width, view.Height);
            }

            CadView paper = session.CommandView;
            return new GeoVector2(Math.Min(pixels.X, paper.Width), Math.Min(pixels.Y, paper.Height));
        }

        // The pixels of the viewport worked in, whole ones, the part off the screen among them; false in no viewport.
        private static bool TryViewportPixels(CadCommandSession session, out GeoVector2 pixels)
        {
            pixels = default;

            if (!(session.Document.ActiveViewport is DxfViewport viewport))
            {
                return false;
            }

            double scale = session.CommandView.PixelsPerUnit;
            pixels = new GeoVector2(
                Math.Max(1.0, Math.Floor(viewport.Width * scale + 1E-6)),
                Math.Max(1.0, Math.Floor(viewport.Height * scale + 1E-6))
            );
            return viewport.Width > 0.0 && viewport.Height > 0.0;
        }

        /// <summary>
        /// The rise a line is taken within by a boundary picked in the view worked in, as AutoCAD 2021 takes it: half a pixel,
        /// VIEWSIZE over the height of SCREENSIZE over 2 (0.187 in a view 200 high on a screen 534 pixels high). Through a
        /// viewport both are the viewport's, its own pixels and not the canvas's: 0.333 through one 300 pixels high that
        /// shows 200.
        /// </summary>
        internal static double ClimbAllowed(CadCommandSession session) =>
            ViewSize(session)
            / (TryViewportPixels(session, out GeoVector2 pixels) ? pixels.Y : ActiveView(session).Height)
            / 2.0;

        /// <summary>VIEWTWIST: the view twist angle of the current viewport, in radians.</summary>
        private static double ViewTwist(CadCommandSession session)
        {
            if (session.Document.ActiveViewport is DxfViewport viewport)
            {
                return viewport.TwistAngle;
            }

            return ActiveView(session).Twist;
        }

        /// <summary>VIEWDIR: the view direction vector in the current UCS.</summary>
        private static GeoPoint3 ViewDirectionInUcs(CadCommandSession session)
        {
            GeoVector3 world =
                session.Document.ActiveViewport is DxfViewport viewport && viewport.ViewDirection.Length > 1E-12
                    ? viewport.ViewDirection
                    : GeoVector3.ZAxis;
            CadUcs ucs = session.Ucs;
            return new GeoPoint3(world.DotProduct(ucs.XAxis), world.DotProduct(ucs.YAxis), world.DotProduct(ucs.ZAxis));
        }

        /// <summary>VSMIN / VSMAX: the lower-left or upper-right corner of the visible area of the current view in the current UCS (the presenter has no separate virtual screen).</summary>
        private static GeoPoint3 VirtualScreenCorner(CadCommandSession session, bool max)
        {
            DisplayBox box;

            if (
                session.Document.ActiveViewport is DxfViewport viewport
                && viewport.ViewHeight > 0.0
                && viewport.Height > 0.0
                && viewport.Width > 0.0
            )
            {
                GeoPoint2 center = CadViewports.FromView(viewport, viewport.ViewCenter);
                double halfH = viewport.ViewHeight / 2.0;
                double halfW = halfH * viewport.Width / viewport.Height;
                box = new DisplayBox(center.X - halfW, center.Y - halfH, center.X + halfW, center.Y + halfH);
            }
            else
            {
                box = ActiveView(session).VisibleBox;
            }

            return session.Ucs.ToUcs(new GeoPoint3(max ? box.MaxX : box.MinX, max ? box.MaxY : box.MinY, 0.0));
        }

        /// <summary>The key of UCSVIEW in <see cref="CadCommandSession.Remembered"/>: 1 saves current UCS with named views, 0 does not.</summary>
        internal const string UcsViewKey = "ucsview";

        /// <summary>Whether UCSVIEW is currently enabled (1 by default).</summary>
        internal static bool UcsViewEnabled(CadCommandSession session) => Kept(session, UcsViewKey, 1.0) != 0.0;

        /// <summary>UNDOCTL: the bits of UNDO's state, preserving Combine (16) and Layer (32) when Control is None.</summary>
        private static int UndoBits(CadDocument document) =>
            (
                document.UndoControl == CadUndoControl.None
                    ? 0
                    : 1
                        | (document.UndoControl == CadUndoControl.One ? 2 : 0)
                        | (document.UndoAuto ? 4 : 0)
                        | (document.IsUndoGroupOpen || document.IsGroupLeftOpen ? 8 : 0)
            )
            | (document.UndoCombine ? 16 : 0)
            | (document.UndoLayer ? 32 : 0);

        private static GeoPoint3 P3(GeoVector3 vector) => new GeoPoint3(vector.X, vector.Y, vector.Z);

        /// <summary>The key of XREFTYPE in <see cref="CadCommandSession.Remembered"/>: 0 Attach, 1 Overlay.</summary>
        private const string XrefTypeKey = "xreftype";

        /// <summary>The key of REFPATHTYPE in <see cref="CadCommandSession.Remembered"/>: 0 No path, 1 Relative, 2 Full.</summary>
        internal const string RefPathTypeKey = "refpathtype";

        /// <summary>The default path type for attaching references, images and PDF underlays from REFPATHTYPE (default Relative).</summary>
        internal static CadPathType DefaultRefPathType(CadCommandSession session)
        {
            int mode = (int)Kept(session, RefPathTypeKey, 1.0);
            return mode == 0 ? CadPathType.None
                : mode == 2 ? CadPathType.Full
                : CadPathType.Relative;
        }

        /// <summary>The key INSUNITSDEFSOURCE is kept under in <see cref="CadCommandSession.Remembered"/> (default 1 = Inches).</summary>
        internal const string InsunitsDefSourceKey = "insunitsdefsource";

        /// <summary>The key INSUNITSDEFTARGET is kept under in <see cref="CadCommandSession.Remembered"/> (default 1 = Inches).</summary>
        internal const string InsunitsDefTargetKey = "insunitsdeftarget";

        /// <summary>The key of the distance DIST measured last in <see cref="CadCommandSession.Remembered"/>.</summary>
        private const string DistanceKey = "measured.distance";

        /// <summary>The key of the area AREA measured last.</summary>
        private const string AreaKey = "measured.area";

        /// <summary>The key of the perimeter, or length, AREA measured last.</summary>
        private const string PerimeterKey = "measured.perimeter";

        private const string PellipseKey = "pellipse";
        private const string DelobjKey = "delobj";

        /// <summary>Gets whether ELLIPSE creates a 16-vertex heavy 2D polyline instead of a true ellipse (PELLIPSE = 1).</summary>
        private static bool PlineEllipse(CadCommandSession session) =>
            ReadDrawingIntVariable(session.Document.Database, "PELLIPSE", 0, (int)Kept(session, PellipseKey, 0.0), 0, 1)
            != 0;

        /// <summary>Gets whether REGION, SPLINE Object and REVCLOUD Object erase their defining source objects (DELOBJ != 0).</summary>
        private static bool EraseDefiningObjects(CadCommandSession session) => (int)Kept(session, DelobjKey, 3.0) != 0;

        /// <summary>Keeps the area and the perimeter, or length, AREA found, for AREA and PERIMETER to give.</summary>
        private static void KeepArea(CadCommandContext c, double area, double perimeter)
        {
            c.Remember(AreaKey, area);
            c.Remember(PerimeterKey, perimeter);
        }

        /// <summary>A measure kept by the session, to be read: shown to four places, as AutoCAD shows DISTANCE.</summary>
        private static CadSystemVariable MeasuredVariable(string name, string key) =>
            CadSystemVariable
                .ReadOnly(
                    name,
                    CadVariableKind.Real,
                    s => CadSystemVariable.Show(Kept(s, key, 0.0), false),
                    s => new[] { Kept(s, key, 0.0) }
                )
                .InUnits();

        /// <summary>A whole number of the drawing's header: the change is one undo step, written as the header writes it.</summary>
        private static CadSystemVariable HeaderWhole(
            string name,
            int least,
            int most,
            Func<DxfDatabase, int> get,
            Action<DxfDatabase, int> set,
            Func<CadCommandContext, int, string> check = null
        ) =>
            CadSystemVariable.Whole(
                name,
                true,
                least,
                most,
                s => get(s.Document.Database),
                (c, v) => set(c.Database, v),
                null,
                check
            );

        /// <summary>A whole number the session keeps under a key, from AutoCAD's start.</summary>
        private static CadSystemVariable KeptWhole(string name, int least, int most, string key, int start) =>
            CadSystemVariable.Whole(
                name,
                false,
                least,
                most,
                s => (int)Kept(s, key, start),
                (c, v) => c.Remember(key, v)
            );

        /// <summary>A variable of R2000 and later: a drawing of R12 has none, and says so as XCLIPFRAME does.</summary>
        private static string SinceR2000(CadCommandContext c, string name) =>
            CadDrawingFile.IsBefore(c.Database, "AC1015")
                ? CadTexts.Format("cmd.more-variables.is-kept-in-a-drawing-of", name)
                : null;

        /// <summary>USERI1 to USERI5, whole numbers of -32768 to 32767, and USERR1 to USERR5, reals, as the header keeps them.</summary>
        private static void AddUserVariablesTo(CadCommandRegistry registry)
        {
            Func<DxfDatabase, int>[] whole =
            {
                d => d.Useri1,
                d => d.Useri2,
                d => d.Useri3,
                d => d.Useri4,
                d => d.Useri5,
            };
            Action<DxfDatabase, int>[] setWhole =
            {
                (d, v) => d.Useri1 = v,
                (d, v) => d.Useri2 = v,
                (d, v) => d.Useri3 = v,
                (d, v) => d.Useri4 = v,
                (d, v) => d.Useri5 = v,
            };
            Func<DxfDatabase, double>[] real =
            {
                d => d.Userr1,
                d => d.Userr2,
                d => d.Userr3,
                d => d.Userr4,
                d => d.Userr5,
            };
            Action<DxfDatabase, double>[] setReal =
            {
                (d, v) => d.Userr1 = v,
                (d, v) => d.Userr2 = v,
                (d, v) => d.Userr3 = v,
                (d, v) => d.Userr4 = v,
                (d, v) => d.Userr5 = v,
            };

            for (int i = 0; i < 5; i++)
            {
                Func<DxfDatabase, int> getWhole = whole[i];
                Action<DxfDatabase, int> putWhole = setWhole[i];
                Func<DxfDatabase, double> getReal = real[i];
                Action<DxfDatabase, double> putReal = setReal[i];
                string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                registry.AddVariable(HeaderWhole("USERI" + number, short.MinValue, short.MaxValue, getWhole, putWhole));
                registry.AddVariable(
                    CadSystemVariable.Number(
                        "USERR" + number,
                        true,
                        CadSystemVariable.RealBound.Finite,
                        false,
                        s => getReal(s.Document.Database),
                        (c, v) => putReal(c.Database, v)
                    )
                );
            }
        }

        /// <summary>
        /// USERS1 to USERS5, any words, spaces and all, a period for none: kept by the drawing while it is open and saved in no
        /// file, as AutoCAD 2021's.
        /// </summary>
        private static void AddUserTextsTo(CadCommandRegistry registry)
        {
            for (int i = 0; i < 5; i++)
            {
                int index = i;
                registry.AddVariable(
                    CadSystemVariable
                        .Optional(
                            "USERS" + (index + 1).ToString(CultureInfo.InvariantCulture),
                            "none", // not translated: the value a variable shows, read by programs
                            s => s.Document.UserTexts[index] ?? string.Empty,
                            (c, typed) =>
                            {
                                c.Document.UserTexts[index] = typed;
                                return null;
                            }
                        )
                        .AllowingSpaces()
                        .KeepingItsWords()
                );
            }
        }

        /// <summary>
        /// AUTOSNAP, PICKBOX, APERTURE, CURSORSIZE, POLARANG, POLARMODE and DYNMODE, with the ranges and from the values of
        /// AutoCAD 2021. A window has them of its settings and replaces these (one setting, two names).
        /// </summary>
        private static void AddDraftingAidsTo(CadCommandRegistry registry)
        {
            (string Name, int Least, int Most, int Start)[] aids =
            {
                ("APERTURE", 1, 50, 10),
                ("AUTOSNAP", short.MinValue, short.MaxValue, 63),
                ("CURSORSIZE", 1, 100, 5),
                ("DYNMODE", -3, 3, 3),
                ("PICKBOX", 0, 50, 3),
                ("POLARMODE", 0, 15, 0),
            };

            foreach ((string name, int least, int most, int start) in aids)
            {
                registry.AddVariable(
                    KeptWhole(name, least, most, name.ToLowerInvariant(), start).KeptIn(CadVariableStorage.App)
                );
            }

            registry.AddVariable(
                CadSystemVariable
                    .Angle(
                        "POLARANG",
                        false,
                        s => Kept(s, "polarang", Math.PI / 2.0),
                        (c, v) => c.Remember("polarang", v),
                        null,
                        true
                    )
                    .KeptIn(CadVariableStorage.App)
                    .TakingAnglesAsGiven()
            );
        }

        /// <summary>Writes a layer-override variable (DIMLAYER, HPLAYER, TEXTLAYER) into <c>AcDbVariableDictionary</c> as one drawing undo step, or into session memory on drawings without <c>DICTIONARYVAR</c>.</summary>
        internal static string WriteDrawingLayerVariable(
            CadCommandContext c,
            string name,
            string typed,
            Action<string> setMemory
        )
        {
            string next = string.IsNullOrEmpty(typed) || typed == "." ? null : typed;

            if (CanWriteDictionaryVariable(c.Database))
            {
                string previous = ReadDrawingLayerVariable(c.Database, name, null);
                WriteDictionaryVariableStep(c, name, previous ?? ".", next ?? ".");
            }

            setMemory(next);
            return null;
        }

        /// <summary>AutoCAD 2021's GFNAME 1..9 order (measured in accoreconsole): LINEAR, CYLINDER, INVCYLINDER, SPHERICAL, HEMISPHERICAL, CURVED, INVSPHERICAL, INVHEMISPHERICAL, INVCURVED.</summary>
        private static readonly string[] GradientNamesByNumber =
        {
            "GR_LINEAR",
            "GR_CYLIN",
            "GR_INVCYL",
            "GR_SPHER",
            "GR_HEMISP",
            "GR_CURVED",
            "GR_INVSPH",
            "GR_INVHEM",
            "GR_INVCUR",
        };

        private static int GradientNumberOf(string name)
        {
            int index = Array.FindIndex(GradientNamesByNumber, n =>
                string.Equals(n, name?.Trim(), StringComparison.OrdinalIgnoreCase)
            );
            return index >= 0 ? index + 1 : 1;
        }

        /// <summary>Formats a hatch or gradient colour variable value as AutoCAD 2021 returns it: BYLAYER, BYBLOCK, ACI digits, or RGB:r,g,b.</summary>
        private static string FormatHatchColorVariable(DxfColor color) =>
            color.IsByLayer ? "BYLAYER"
            : color.IsByBlock ? "BYBLOCK"
            : color.IsByColor
                ? "RGB:"
                    + color.Red.ToString(CultureInfo.InvariantCulture)
                    + ","
                    + color.Green.ToString(CultureInfo.InvariantCulture)
                    + ","
                    + color.Blue.ToString(CultureInfo.InvariantCulture)
            : color.ColorIndex.ToString(CultureInfo.InvariantCulture);

        /// <summary>Parses a hatch or gradient colour variable value: ACI 1..255, standard colour name, RGB:r,g,b, and (when allowed) ByLayer/256 and ByBlock/0.</summary>
        private static bool TryParseHatchColorVariable(string typed, bool allowByLayerOrBlock, out DxfColor color)
        {
            color = null;
            string text = (typed ?? string.Empty).Trim();

            if (text.Length == 0)
            {
                return false;
            }

            if (text.StartsWith("RGB:", StringComparison.OrdinalIgnoreCase))
            {
                return CadPropertyEditor.ParseColor(text.Substring(4).Trim(), out color) == null && color.IsByColor;
            }

            if (allowByLayerOrBlock)
            {
                if (string.Equals(text, "0", StringComparison.Ordinal))
                {
                    color = DxfColor.ByBlock;
                    return true;
                }

                if (string.Equals(text, "256", StringComparison.Ordinal))
                {
                    color = DxfColor.ByLayer;
                    return true;
                }
            }

            if (CadPropertyEditor.ParseColor(text, out color) != null || color.IsByColor)
            {
                color = null;
                return false;
            }

            if (!allowByLayerOrBlock && (color.IsByLayer || color.IsByBlock))
            {
                color = null;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Parses a hatch pattern name with an optional island-style suffix (<c>,N</c>, <c>,O</c>, <c>,I</c>), accepting
        /// <c>SOLID</c>, <c>U</c>/<c>_U</c>/<c>_USER</c>, built-in patterns, or custom <c>.pat</c> files on the support path.
        /// </summary>
        private static bool TryParseHatchPatternSpec(
            string typed,
            CadDocument document,
            out CadHatchType type,
            out string patternName,
            out DxfHatchStyle? style,
            out bool badStyle
        )
        {
            type = CadHatchType.Pattern;
            patternName = null;
            style = null;
            badStyle = false;
            string name = (typed ?? string.Empty).Trim();
            int comma = name.IndexOf(',');

            if (comma >= 0)
            {
                string suffix = name.Substring(comma + 1).Trim().ToUpperInvariant();

                if (suffix == "N")
                {
                    style = DxfHatchStyle.Normal;
                }
                else if (suffix == "O")
                {
                    style = DxfHatchStyle.Outer;
                }
                else if (suffix == "I")
                {
                    style = DxfHatchStyle.Ignore;
                }
                else
                {
                    badStyle = true;
                    return false;
                }

                name = name.Substring(0, comma).Trim();
            }

            string upper = name.ToUpperInvariant();

            if (upper == "SOLID")
            {
                type = CadHatchType.Solid;
                return true;
            }

            if (upper == "U" || upper == "_U" || upper == "_USER")
            {
                type = CadHatchType.UserDefined;
                return true;
            }

            if (name.Length > 0 && CadHatchSettings.KnowsPattern(document, name))
            {
                type = CadHatchType.Pattern;
                patternName = CadPatternFile.FindBuiltIn(upper)?.Name.ToUpperInvariant() ?? upper;
                return true;
            }

            return false;
        }

        /// <summary>HPNAME as AutoCAD 2021 holds it: SOLID, _USER for lines made by the user, else the pattern name (kept apart from gradient fills).</summary>
        // A name typed with a leading underscore is read back so, _SOLID or _U, as AutoCAD 2021 keeps it, while it still names
        // the fill there is.
        private static string HatchNameOf(CadHatchSettings settings)
        {
            string name =
                settings.PatternType == CadHatchType.Solid ? "SOLID"
                : settings.PatternType == CadHatchType.UserDefined ? "_USER"
                : settings.PatternName;
            string typed = settings.GlobalName;
            string bare = typed?.Substring(1);
            return
                typed != null
                && (
                    string.Equals(bare, name, StringComparison.OrdinalIgnoreCase)
                    || (name == "_USER" && (bare == "U" || bare == "USER"))
                )
                ? typed
                : name;
        }

        /// <summary>
        /// HPNAME set: SOLID, U, _U or _USER for lines made by the user, or a built-in or support-path pattern, with an
        /// optional island-style suffix (,N, ,O or ,I), in letters of either case; "." and gradient names (GR_*) are refused as AutoCAD 2021 refuses them.
        /// Records a lightweight replay step that restores the full hatch choice (type, pattern kind/name, gradient name and island style) on U.
        /// </summary>
        private static string HatchNameTyped(CadCommandContext c, string typed)
        {
            CadHatchSettings settings = c.Document.HatchSettings;
            string spec = typed.Trim();

            // _ANSI31 is ANSI31 under its global name; _U and _USER are names of their own.
            if (
                spec.StartsWith("_", StringComparison.Ordinal)
                && !spec.StartsWith("_U", StringComparison.OrdinalIgnoreCase)
            )
            {
                spec = spec.Substring(1);
            }

            if (
                !TryParseHatchPatternSpec(
                    spec,
                    c.Document,
                    out CadHatchType nextType,
                    out string parsedName,
                    out DxfHatchStyle? nextStyle,
                    out _
                )
            )
            {
                return CadTexts.Get("cmd.more-variables.cannot-set-hpname-to-that-value");
            }

            string bareName = typed.Split(',')[0].Trim();
            settings.GlobalName = bareName.StartsWith("_", StringComparison.Ordinal)
                ? bareName.ToUpperInvariant()
                : null;

            string nextPatternName = nextType == CadHatchType.Pattern ? parsedName : settings.PatternName;
            string nextPatternFile = nextType == CadHatchType.Pattern ? null : settings.PatternFile;
            DxfHatchStyle oldStyle = settings.IslandStyle;
            DxfHatchStyle resolvedStyle = nextStyle ?? oldStyle;

            CadHatchType oldType = settings.Type;
            CadHatchType oldPatternType = settings.PatternType;
            string oldPatternName = settings.PatternName;
            string oldPatternFile = settings.PatternFile;
            string oldGradientName = settings.GradientName;

            if (
                oldType == nextType
                && oldPatternType == nextType
                && oldStyle == resolvedStyle
                && string.Equals(oldPatternName, nextPatternName, StringComparison.Ordinal)
                && string.Equals(oldPatternFile, nextPatternFile, StringComparison.Ordinal)
            )
            {
                return null;
            }

            string oldShown = "\"" + HatchNameOf(settings) + "\"";
            string newShown =
                "\""
                + (
                    nextType == CadHatchType.Solid ? "SOLID"
                    : nextType == CadHatchType.UserDefined ? "_USER"
                    : nextPatternName
                )
                + "\"";
            CadSystemVariable.StoreMemory(
                c,
                "HPNAME",
                oldShown,
                newShown,
                () =>
                {
                    c.Document.HatchSettings.RestoreFillChoice(
                        nextType,
                        nextType,
                        nextPatternName,
                        nextPatternFile,
                        oldGradientName
                    );
                    c.Document.HatchSettings.IslandStyle = resolvedStyle;
                },
                () =>
                {
                    c.Document.HatchSettings.RestoreFillChoice(
                        oldType,
                        oldPatternType,
                        oldPatternName,
                        oldPatternFile,
                        oldGradientName
                    );
                    c.Document.HatchSettings.IslandStyle = oldStyle;
                },
                false
            );
            return null;
        }
    }
}
