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
    /// SETVAR and the system variables, in AutoCAD 2021's words: "Enter variable name or [?] &lt;OSMODE&gt;:", then "Enter
    /// new value for OSMODE &lt;4133&gt;:"; a variable's name typed alone asks the same. Each variable reads and sets the value
    /// where the presenter keeps it: the header of the drawing, as AutoCAD writes it, through the typed properties of
    /// <see cref="DxfDatabase"/>, a change one undo step; the document or the session, at once. The window adds those it keeps
    /// itself, OSMODE and the status bar's toggles among them.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddVariablesTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("SETVAR", SetVariable));
            registry.Add(new CadCommand("SYSVDLG", SystemVariablesWindow));
            AddDraftingVariablesTo(registry);
            AddMoreVariablesTo(registry);
            AddPreviewVariablesTo(registry);

            // The layer, colour, linetype, lineweight and linetype scale new objects take.
            registry.AddVariable(CadSystemVariable.Text("CLAYER", true, s => s.Document.Database.Clayer, CurrentLayer));
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "LAYLOCKFADECTL",
                        false,
                        -90,
                        90,
                        s => s.Document.LayerLockFadeControl,
                        (c, v) => c.Document.LayerLockFadeControl = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Text("CECOLOR", true, s => ColorShown(s.Document.Database.CurrentColor), CurrentColorTyped)
                    .Asking(CurrentColor)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Text("CELTYPE", true, s => s.Document.Database.Celtype, CurrentLinetypeTyped)
                    .Asking(CurrentLinetype)
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "CELWEIGHT",
                    true,
                    -3,
                    211,
                    s => (int)s.Document.Database.Celweight,
                    (c, v) => c.Database.Celweight = (DxfLineWeight)v,
                    check: LineweightRefused
                )
            );
            registry.AddVariable(
                CadSystemVariable.Transparency(
                    "CETRANSPARENCY",
                    true,
                    s => CadProperties.TransparencyCode(s.Document.Database.Cetransparency),
                    (c, v) => c.Database.Cetransparency = CadPropertyEditor.TransparencyFromCode(v),
                    "CETRANSPARENCY"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CELTSCALE",
                    true,
                    CadSystemVariable.RealBound.Positive,
                    false,
                    s => s.Document.Database.Celtscale,
                    (c, v) => c.Database.Celtscale = v
                )
            );

            // The scales of linetypes.
            registry.AddVariable(
                CadSystemVariable
                    .Number(
                        "LTSCALE",
                        true,
                        CadSystemVariable.RealBound.Positive,
                        false,
                        s => s.Document.Database.Ltscale,
                        (c, v) => c.Database.Ltscale = v
                    )
                    .Asking(LinetypeScale)
            );
            registry.AddVariable(Flag("PSLTSCALE", ReadPsltscale, WritePsltscale, "$PSLTSCALE").CoercingLispToBit());
            registry.AddVariable(
                Flag("MSLTSCALE", s => s.Document.Database.MsLtScale, (c, v) => c.Database.MsLtScale = v, "MSLTSCALE")
                    .CoercingLispToBit()
            );

            // Dimensions and text.
            registry.AddVariable(
                CadSystemVariable.Number(
                    "DIMSCALE",
                    true,
                    CadSystemVariable.RealBound.NonNegative,
                    false,
                    s => s.Document.Database.Dimscale,
                    (c, v) => c.Database.Dimscale = v
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly("DIMSTYLE", CadVariableKind.Text, s => "\"" + s.Document.Database.Dimstyle + "\"")
                    .KeptIn(CadVariableStorage.Drawing)
            );

            // The multileader style new multileaders take, and their scale: the style's until set, read as nought while that style is
            // annotative, which takes nought only (AutoCAD 2021, ms1 m3g and m3h).
            registry.AddVariable(
                CadSystemVariable.Text(
                    "CMLEADERSTYLE",
                    true,
                    s => CadMLeaderStyleEditor.Current(s.Document.Database),
                    CurrentMLeaderStyle
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "MLEADERSCALE",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => CadMLeaderStyleEditor.ScaleVariable(s.Document.Database),
                    SetMLeaderScale,
                    check: v =>
                        v < 0.0
                            ? CadTexts.Join(
                                CadTexts.Format("cmd.common.cannot-set", "MLEADERSCALE"),
                                "\n",
                                CadTexts.Get("cmd.common.invalid-mark")
                            )
                            : null,
                    sessionCheck: (s, v) =>
                        v != 0.0 && CadMLeaderStyleEditor.CurrentIsAnnotative(s.Document.Database)
                            ? CadTexts.Join(
                                CadTexts.Format("cmd.common.cannot-set", "MLEADERSCALE"),
                                "\n",
                                CadTexts.Get("cmd.common.invalid-mark")
                            )
                            : null
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "TEXTSIZE",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.Database.Textsize,
                    (c, v) => c.Database.Textsize = Math.Abs(v),
                    check: v => v == 0.0 ? CadTexts.Format("cmd.common.cannot-set", "TEXTSIZE") : null
                )
            );
            registry.AddVariable(
                CadSystemVariable.Text("TEXTSTYLE", true, s => s.Document.Database.Textstyle, CurrentTextStyle)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly("TEXTJUSTIFY", CadVariableKind.Text, s => "\"" + ReadTextJustify(s) + "\"")
                    .KeptIn(CadVariableStorage.Drawing)
                    .AllowingLispSet(SetTextJustifyFromLisp)
            );
            registry.AddVariable(
                Flag("MIRRTEXT", s => s.Document.Database.Mirrtext, (c, v) => c.Database.Mirrtext = v, "$MIRRTEXT")
            );

            // Whether MIRROR mirrors the pattern of a hatch (1) or keeps it as it was (0), kept in the drawing.
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "MIRRHATCH",
                        true,
                        0,
                        1,
                        s =>
                            ReadDrawingIntVariable(
                                s.Document.Database,
                                "MIRRHATCH",
                                0,
                                (int)Kept(s, "mirrhatch", 0.0),
                                0,
                                1
                            ),
                        (c, v) => WriteDrawingIntVariable(c.Database, "MIRRHATCH", v, n => c.Remember("mirrhatch", n)),
                        "MIRRHATCH"
                    )
                    .StoredInDictionary()
            );

            // NOMUTT, 0 or 1, kept by the session as AutoCAD keeps it per session: AutoCAD's 1 mutes the prompts a routine's
            // (command ...) writes (probe p3: ZOOM Extents then writes "_.ZOOM _E nil" alone). The presenter keeps the value and
            // mutes nothing, its history being the one place those lines are written; a routine that sets it and puts it back (the
            // maintainer's TE) runs as before.
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "NOMUTT",
                    false,
                    0,
                    1,
                    s => (int)Kept(s, "nomutt", 0.0),
                    (c, v) => c.Remember("nomutt", v)
                )
            );

            // Fillets, chamfers and offsets.
            registry.AddVariable(
                CadSystemVariable.Number(
                    "FILLETRAD",
                    true,
                    CadSystemVariable.RealBound.NonNegative,
                    false,
                    s => s.Document.Database.Filletrad,
                    (c, v) => c.Database.Filletrad = v
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CHAMFERA",
                    true,
                    CadSystemVariable.RealBound.NonNegative,
                    false,
                    s => s.Document.Database.Chamfera,
                    (c, v) => c.Database.Chamfera = v
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CHAMFERB",
                    true,
                    CadSystemVariable.RealBound.NonNegative,
                    false,
                    s => s.Document.Database.Chamferb,
                    (c, v) => c.Database.Chamferb = v
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CHAMFERC",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.Database.Chamferc,
                    (c, v) => c.Database.Chamferc = v,
                    "$CHAMFERC",
                    check: v => v < 0.0 ? CadTexts.Format("cmd.common.cannot-set", "CHAMFERC") : null
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Angle(
                        "CHAMFERD",
                        true,
                        s => s.Document.KeptReals.Chamferd.Read(s.Document.Database.Chamferd),
                        (c, v) =>
                        {
                            c.Database.Chamferd = CadUnits.NormalizeAngle(v);
                            c.Document.KeptReals.Chamferd.Keep(v, c.Database.Chamferd);
                        },
                        "$CHAMFERD",
                        true
                    )
                    .TakingAnglesAsGiven()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "CHAMMODE",
                        false,
                        0,
                        1,
                        s => ReadChamferMode(s.Document.Database),
                        (c, v) => WriteChamferMode(c.Database, v)
                    )
                    .KeptIn(CadVariableStorage.NotSaved)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "TRIMMODE",
                        false,
                        0,
                        1,
                        s => Kept(s, "trimmode", 1.0) != 0.0 ? 1 : 0,
                        (c, v) => c.Remember("trimmode", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "OFFSETDIST",
                    false,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => Kept(s, "offset.distance", -1.0),
                    (c, v) => c.Remember("offset.distance", v)
                )
            );

            // Points. AutoCAD accepts only 0..4 plus optional bitmasks 32 (circle), 64 (square) or 96 (both).
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "PDMODE",
                    true,
                    0,
                    100,
                    s => s.Document.Database.Pdmode,
                    (c, v) => c.Database.Pdmode = v,
                    check: (_, v) => (v & 31) <= 4 ? null : CadTexts.Format("cmd.common.cannot-set", "PDMODE")
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "PDSIZE",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.Database.Pdsize,
                    (c, v) => c.Database.Pdsize = v
                )
            );

            // Selection, kept by the app as AutoCAD keeps it in the registry.
            CadSystemVariable pickStyle = CadSystemVariable
                .Whole("PICKSTYLE", false, 0, 3, s => s.Document.PickStyle, (c, v) => c.Document.PickStyle = v)
                .KeptIn(CadVariableStorage.App);
            // AutoCAD 2021 (accoreconsole): (setvar "PICKSTYLE" v) accepts any integer without error, keeping the
            // previous value when v is outside 0..3, whereas command-line SETVAR still rejects out-of-range values.
            Func<CadCommandContext, object, bool> pickStyleDefault = pickStyle.SetWholeFromLisp(
                0,
                3,
                s => s.Document.PickStyle,
                (c, v) => c.Document.PickStyle = v
            );
            pickStyle.AllowingLispSet(
                (c, v) => CadSystemVariable.TryWhole(v, out int n) && (n < 0 || n > 3 || pickStyleDefault(c, n))
            );
            registry.AddVariable(pickStyle);
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "SELECTIONCYCLING",
                        false,
                        -2,
                        2,
                        s => s.Document.SelectionCycling,
                        (c, v) => c.Document.SelectionCycling = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("PICKFIRST", false, 0, 1, s => s.Document.PickFirst, (c, v) => c.Document.PickFirst = v)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("PICKADD", false, 0, 3, s => s.Document.PickAdd, (c, v) => c.Document.PickAdd = v)
                    .KeptIn(CadVariableStorage.App)
            );

            // Grips and MTEXT grip stretching, kept by the app as AutoCAD 2021 keeps them in the registry (DBMOD=0).
            registry.AddVariable(
                CadSystemVariable
                    .Whole("GRIPS", false, 0, 2, s => s.Document.Grips, (c, v) => c.Document.Grips = v)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "GRIPOBJLIMIT",
                        false,
                        0,
                        32767,
                        s => s.Document.GripObjLimit,
                        (c, v) => c.Document.GripObjLimit = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "GRIPSUBOBJMODE",
                        false,
                        0,
                        3,
                        s => s.Document.GripSubobjMode,
                        (c, v) => c.Document.GripSubobjMode = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "GRIPMULTIFUNCTIONAL",
                        false,
                        0,
                        3,
                        s => s.Document.GripMultifunctional,
                        (c, v) => c.Document.GripMultifunctional = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("GRIPSIZE", false, 1, 255, s => s.Document.GripSize, (c, v) => c.Document.GripSize = v)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("GRIPCOLOR", false, 1, 255, s => s.Document.GripColor, (c, v) => c.Document.GripColor = v)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("GRIPHOT", false, 1, 255, s => s.Document.GripHot, (c, v) => c.Document.GripHot = v)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("GRIPHOVER", false, 1, 255, s => s.Document.GripHover, (c, v) => c.Document.GripHover = v)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "GRIPCONTOUR",
                        false,
                        1,
                        255,
                        s => s.Document.GripContour,
                        (c, v) => c.Document.GripContour = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "GRIPDYNCOLOR",
                        false,
                        1,
                        255,
                        s => s.Document.GripDynamicColor,
                        (c, v) => c.Document.GripDynamicColor = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("GRIPTIPS", false, 0, 1, s => s.Document.GripTips, (c, v) => c.Document.GripTips = v)
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("CENTERMT", false, 0, 1, s => s.Document.CenterMText, (c, v) => c.Document.CenterMText = v)
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether INSERT asks the values of a block's attributes (1) or gives each its default (0).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "ATTREQ",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "attreq", 1.0),
                        (c, v) => c.Remember("attreq", v),
                        normalizeShortFromLisp: true
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether -ATTDEF offers the Multiple lines mode (1 / ON) or hides it (0 / OFF).
            registry.AddVariable(
                CadSystemVariable
                    .Switch(
                        "ATTMULTI",
                        false,
                        s => Kept(s, "attmulti", 1.0) != 0.0,
                        (c, v) => c.Remember("attmulti", v ? 1.0 : 0.0),
                        null
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether what ISOLATEOBJECTS and HIDEOBJECTS hide is hidden for the session (0) or saved hidden (1).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "OBJECTISOLATIONMODE",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, IsolationModeKey, 0.0),
                        (c, v) => c.Remember(IsolationModeKey, v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether INSERT asks those values in the Edit Attributes dialog (1) or on the command line (0).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "ATTDIA",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "attdia", 0.0),
                        (c, v) => c.Remember("attdia", v),
                        normalizeShortFromLisp: true
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            // How -XREF Bind binds an external reference: 0 Bind, its records renamed after it, 1 Insert, kept by the session.
            registry.AddVariable(
                CadSystemVariable.Whole("BINDTYPE", false, 0, 1, s => BindType(s), (c, v) => c.Remember("bindtype", v))
            );

            // The units Lineweight Settings lists the widths in, 0 inches and 1 millimetres; and the
            // Default lineweight in hundredths of a millimetre, one of AutoCAD's widths, drawn at once (the dialog's two boxes).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "LWUNITS",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, LineweightUnitsKey, 1.0),
                        (c, v) => c.Remember(LineweightUnitsKey, v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "LWDEFAULT",
                        false,
                        0,
                        211,
                        s => (int)Math.Round(s.Document.DefaultLineWeight * 100.0),
                        (c, v) => c.Document.DefaultLineWeight = v / 100.0,
                        null,
                        (c, v) =>
                            Array.IndexOf(Lineweights, v) < 0
                                ? CadTexts.Format("cmd.common.cannot-set", "LWDEFAULT")
                                : null
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether a command asks the window for a file (FILEDIA) or shows its dialog (CMDDIA, PLOT), 1, or asks on the command line, 0.
            registry.AddVariable(
                CadSystemVariable
                    .Whole("FILEDIA", false, 0, 1, s => s.FileDialogsOn ? 1 : 0, (c, v) => c.Remember("filedia", v))
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("CMDDIA", false, 0, 1, s => (int)Kept(s, "cmddia", 1.0), (c, v) => c.Remember("cmddia", v))
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether a temporary override key works (1), as Shift held turning ORTHO about, or not (0).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "TEMPOVERRIDES",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "tempoverrides", 1.0),
                        (c, v) => c.Remember("tempoverrides", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether the text of an SHX font is also written to a PDF as text a reader's search finds (1) or only as its strokes (0).
            registry.AddVariable(
                CadSystemVariable
                    .Whole("PDFSHX", false, 0, 1, s => (int)Kept(s, "pdfshx", 0.0), (c, v) => c.Remember("pdfshx", v))
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether plotting overrides each layout's Plot transparency setting: 0 never plot transparency, 1 use the plot
            // setting (AutoCAD 2021 default), 2 always plot transparency, kept in the app settings (matching AutoCAD's profile registry).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PLOTTRANSPARENCYOVERRIDE",
                        false,
                        0,
                        2,
                        s => (int)Kept(s, PlotTransparencyOverrideKey, 1.0),
                        (c, v) => c.Remember(PlotTransparencyOverrideKey, v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Plot style mode of the current drawing ($PSTYLEMODE: 1 color-dependent CTB, 0 named STB), read only.
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "PSTYLEMODE",
                        CadVariableKind.Integer,
                        s => s.Document.Database.PlotStyleMode ? "1" : "0",
                        s => new[] { s.Document.Database.PlotStyleMode ? 1.0 : 0.0 }
                    )
                    .KeptIn(CadVariableStorage.Drawing)
            );

            // Plot and publish settings matching AutoCAD 2021 defaults, ranges and storage (App registry vs Drawing).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PSTYLEPOLICY",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "pstylepolicy", 1.0),
                        (c, v) => c.Remember("pstylepolicy", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PLOTOFFSET",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "plotoffset", 0.0),
                        (c, v) => c.Remember("plotoffset", v),
                        normalizeShortFromLisp: true
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            // AutoCAD 2021 (accoreconsole): SETVAR enforces 0..2, LISP (setvar "PLOTROTMODE" v) accepts any signed
            // 16-bit integer (-32768..32767, including 3) with DBMOD 0->4 and undo, and DXF does not persist it (reopens as 2).
            CadSystemVariable plotRotMode = CadSystemVariable
                .Whole(
                    "PLOTROTMODE",
                    false,
                    0,
                    2,
                    s => (int)Kept(s, "plotrotmode", 2.0),
                    (c, v) => c.Remember("plotrotmode", v),
                    "PLOTROTMODE"
                )
                .KeptIn(CadVariableStorage.Drawing);
            plotRotMode.AllowingLispSet(
                plotRotMode.SetWholeFromLisp(
                    short.MinValue,
                    short.MaxValue,
                    s => (int)Kept(s, "plotrotmode", 2.0),
                    (c, v) => c.Remember("plotrotmode", v)
                )
            );
            registry.AddVariable(plotRotMode);
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "BACKGROUNDPLOT",
                        false,
                        0,
                        3,
                        s => (int)Kept(s, "backgroundplot", 2.0),
                        (c, v) => c.Remember("backgroundplot", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PUBLISHALLSHEETS",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "publishallsheets", 1.0),
                        (c, v) => c.Remember("publishallsheets", v),
                        normalizeShortFromLisp: true
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether the Page Setup Manager is shown when a layout is made (1) or not (0), the box at the foot of the manager.
            registry.AddVariable(
                CadSystemVariable
                    .Switch(
                        "SHOWPAGESETUPFORNEWLAYOUTS",
                        false,
                        s => Kept(s, "showpagesetupfornewlayouts", 0.0) != 0.0,
                        (c, v) => c.Remember("showpagesetupfornewlayouts", v ? 1.0 : 0.0),
                        null
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether PEDIT turns a line, an arc or a spline picked into a polyline without asking (1) or asks first (0), and
            // whether PLINE, POLYGON, DONUT and PEDIT make old-style POLYLINEs (0) or LWPOLYLINEs (1 and 2).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PEDITACCEPT",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "peditaccept", 0.0),
                        (c, v) => c.Remember("peditaccept", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PLINECONVERTMODE",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "plineconvertmode", 0.0),
                        (c, v) => c.Remember("plineconvertmode", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PLINETYPE",
                        false,
                        0,
                        2,
                        s => (int)Kept(s, "plinetype", 2.0),
                        (c, v) => c.Remember("plinetype", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // Whether DIMCONTINUE and DIMBASELINE draw in the style and on the layer of the dimension they go on from (1) or in
            // the current ones (0).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "DIMCONTINUEMODE",
                        false,
                        0,
                        1,
                        s => (int)Kept(s, "dimcontinuemode", 1.0),
                        (c, v) => c.Remember("dimcontinuemode", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // SPLINE's method (0 Fit, 1 CV), the knots a fit spline runs by (0 Chord, 1 Square root, 2 Uniform) and the degree of
            // a CV spline (3 until set), which its options change and the next SPLINE starts with, kept by the session.
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "SPLMETHOD",
                    false,
                    0,
                    1,
                    s => (int)Kept(s, "spline.method", 0.0),
                    (c, v) => c.Remember("spline.method", v)
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "SPLKNOTS",
                    false,
                    0,
                    2,
                    s => (int)Kept(s, "spline.knots", 0.0),
                    (c, v) => c.Remember("spline.knots", v)
                )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "SPLDEGREE",
                    false,
                    1,
                    10,
                    s => (int)Kept(s, "spline.degree", 3.0),
                    (c, v) => c.Remember("spline.degree", v)
                )
            );

            // REVCLOUD's approximate arc length (nought until set, kept in the drawing), whether its arcs vary about it (1) or keep to it (0), and the
            // type it starts with, 0 Freehand, 1 Rectangular, 2 Polygonal.
            registry.AddVariable(
                CadSystemVariable
                    .Number(
                        "REVCLOUDAPPROXARCLEN",
                        true,
                        CadSystemVariable.RealBound.Finite,
                        false,
                        s =>
                            ReadDrawingRealVariable(
                                s.Document.Database,
                                "REVCLOUDAPPROXARCLEN",
                                0.0,
                                Kept(s, "revcloud.approx", 0.0)
                            ),
                        (c, v) =>
                            WriteDrawingRealVariable(c.Database, "REVCLOUDAPPROXARCLEN", v, n =>
                                c.Remember("revcloud.approx", n)
                            ),
                        "REVCLOUDAPPROXARCLEN"
                    )
                    .StoredInDictionary()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Switch(
                        "REVCLOUDARCVARIANCE",
                        false,
                        s => Kept(s, "revcloud.variance", 1.0) != 0.0,
                        (c, v) => c.Remember("revcloud.variance", v ? 1.0 : 0.0),
                        null
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "REVCLOUDCREATEMODE",
                        false,
                        0,
                        2,
                        s => (int)Kept(s, "revcloud.type", 1.0),
                        (c, v) => c.Remember("revcloud.type", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // The style of its arcs (a text, "Normal" or "Calligraphy", which any text typed replaces), whether its grips show
            // (ON), and the shortest and longest arc the last Arc length or REVCLOUDPROPERTIES gave (0.5 until then), kept by the
            // session; the clouds themselves are drawn by REVCLOUDAPPROXARCLEN and REVCLOUDARCVARIANCE, as in AutoCAD 2021.
            registry.AddVariable(
                CadSystemVariable.Text(
                    "REVCLOUDARCSTYLE",
                    false,
                    s => s.RevCloudArcStyle,
                    (c, text) =>
                    {
                        c.Session.RevCloudArcStyle = text;
                        return null;
                    }
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Switch(
                        "REVCLOUDGRIPS",
                        false,
                        s => s.Document.RevCloudGrips,
                        (c, v) => c.Document.RevCloudGrips = v,
                        null
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "GRIPBLOCK",
                        false,
                        0,
                        1,
                        s => s.Document.GripBlock ? 1 : 0,
                        (c, v) => c.Document.GripBlock = v != 0
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Number(
                        "REVCLOUDMINARCLENGTH",
                        false,
                        CadSystemVariable.RealBound.Finite,
                        false,
                        s => Kept(s, "revcloud.least", 0.5),
                        (c, v) => c.Remember("revcloud.least", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Number(
                        "REVCLOUDMAXARCLENGTH",
                        false,
                        CadSystemVariable.RealBound.Finite,
                        false,
                        s => Kept(s, "revcloud.most", 0.5),
                        (c, v) => c.Remember("revcloud.most", v)
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // What the drawing shows and how it sorts.
            registry.AddVariable(
                Flag("ORTHOMODE", s => s.Document.Database.Orthomode, (c, v) => c.Database.Orthomode = v, "$ORTHOMODE")
            );
            registry.AddVariable(
                CadSystemVariable.Switch(
                    "LWDISPLAY",
                    true,
                    s => s.Document.Database.LineWeightDisplay,
                    (c, v) => c.Database.LineWeightDisplay = v,
                    "$LWDISPLAY"
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "IMAGEFRAME",
                        true,
                        0,
                        2,
                        ImageFrameOf,
                        (c, v) =>
                            (
                                ImageVariables(c.Database) ?? DxfRasterVariables.GetRasterVariables(c.Database)
                            ).ImageFrame = FrameSettingOf(v),
                        "IMAGEFRAME",
                        ImageFrameRefused
                    )
                    .Recorded(CadEditRecordKind.TableChanged)
                    .RedrawingFrames(CadFrameUsers.OfImages)
                    .Regenerating()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "XCLIPFRAME",
                        true,
                        0,
                        2,
                        s => s.Document.Database.XclipFrame,
                        (c, v) => SetXclipFrame(c.Database, v),
                        "XCLIPFRAME",
                        (c, v) =>
                            CadDrawingFile.IsBefore(c.Database, "AC1018")
                                ? CadTexts.Format("cmd.common.cannot-set", "XCLIPFRAME")
                                : null
                    )
                    .Recorded(CadEditRecordKind.TableChanged)
                    .RedrawingFrames(CadFrameUsers.OfClippedReferences)
                    .Regenerating()
                    // A header that gives none reads 2, as in AutoCAD 2021: 2 set there is written all the same.
                    .WrittenWhileAbsent(s =>
                        s.Document.Database.GetHeader("$XCLIPFRAME") == null
                        && !CadDrawingFile.IsBefore(s.Document.Database, "AC1018")
                    )
            );
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "SORTENTS",
                    true,
                    0,
                    127,
                    s => s.Document.Database.SortEnts,
                    (c, v) => c.Database.SortEnts = v
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole("TILEMODE", false, 0, 1, s => s.Document.CurrentSpace.IsModel ? 1 : 0, SetTileMode)
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Text("CTAB", false, s => s.Document.CurrentSpace.Name, CurrentLayoutTab)
                    .KeptIn(CadVariableStorage.Drawing)
                    .WithoutUndo(selfRecorded: true)
            );
            registry.AddVariable(HeaderWhole("MAXACTVP", 2, 64, d => d.Maxactvp, (d, v) => d.Maxactvp = v));
            registry.AddVariable(KeptWhole("LAYOUTREGENCTL", 0, 2, "layoutregenctl", 2));
            registry.AddVariable(
                CadSystemVariable
                    .Whole("CVPORT", false, short.MinValue, short.MaxValue, ReadCvport, SetCvport, check: CheckCvport)
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Text(
                        "CANNOSCALE",
                        true,
                        s => CadAnnotationScale.CurrentScaleName(s.Document),
                        CurrentAnnotationScale
                    )
                    .AllowingSpaces()
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly(
                    "CANNOSCALEVALUE",
                    CadVariableKind.Real,
                    s =>
                        CadAnnotationScale
                            .ScaleValueOf(s.Document.Database, CadAnnotationScale.CurrentScaleName(s.Document))
                            .ToString("0.000000000", CultureInfo.InvariantCulture),
                    s =>
                        new[]
                        {
                            CadAnnotationScale.ScaleValueOf(
                                s.Document.Database,
                                CadAnnotationScale.CurrentScaleName(s.Document)
                            ),
                        }
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "ANNOAUTOSCALE",
                        false,
                        -4,
                        4,
                        s => s.Document.AnnoAutoScale,
                        (c, v) => c.Document.AnnoAutoScale = v
                    )
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );
            registry.AddVariable(
                Flag(
                        "ANNOALLVISIBLE",
                        s => CadLayouts.AnnoAllVisibleOf(s.Document, s.Document.CurrentSpace),
                        (c, v) => CadLayouts.SetAnnoAllVisible(c.Document, c.Document.CurrentSpace, v),
                        "ANNOALLVISIBLE"
                    )
                    .StoredInDictionary()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "SELECTIONANNODISPLAY",
                        false,
                        0,
                        1,
                        s => s.Document.SelectionAnnoDisplay,
                        (c, v) => c.Document.SelectionAnnoDisplay = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // The limits, the base point and the extents.
            registry.AddVariable(
                CadSystemVariable.Point3(
                    "INSBASE",
                    true,
                    s => s.Document.Database.Insbase,
                    (c, v) => c.Database.Insbase = v,
                    "$INSBASE"
                )
            );
            registry.AddVariable(
                CadSystemVariable.Point(
                    "LIMMIN",
                    false,
                    s => LimitPoint(s, false),
                    (c, v) => c.Database.Limmin = v,
                    "$LIMMIN",
                    c => LayoutLimitReadOnlyReason(c, "LIMMIN")
                )
            );
            registry.AddVariable(
                CadSystemVariable.Point(
                    "LIMMAX",
                    false,
                    s => LimitPoint(s, true),
                    (c, v) => c.Database.Limmax = v,
                    "$LIMMAX",
                    c => LayoutLimitReadOnlyReason(c, "LIMMAX")
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "EXTMIN",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(CadZoom.ReadSpaceExtents(s.Document, false), true),
                        s => CoordinatesOf(CadZoom.ReadSpaceExtents(s.Document, false))
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "EXTMAX",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(CadZoom.ReadSpaceExtents(s.Document, true), true),
                        s => CoordinatesOf(CadZoom.ReadSpaceExtents(s.Document, true))
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );

            // What the session and the file say of themselves.
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly("UCSNAME", CadVariableKind.Text, s => "\"" + (s.Ucs.Name ?? string.Empty) + "\"")
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "UCSORG",
                        CadVariableKind.Point,
                        s => CadSystemVariable.Show(s.Ucs.Origin, true),
                        s => CoordinatesOf(s.Ucs.Origin)
                    )
                    .InUnits()
                    .KeptIn(CadVariableStorage.Drawing)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "UCSICON",
                        true,
                        0,
                        3,
                        s => s.Document.Ucs.IconBits,
                        (c, s, v) => c.Document.Ucs.SetIconBits(v, s),
                        CadDocument.UcsIconProperty
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .AlsoRecording((s, v) => s.Document.Ucs.IconBitsRecord(v), true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "UCSSELECTMODE",
                        false,
                        0,
                        1,
                        s => s.Document.Ucs.IconSelectable ? 1 : 0,
                        (c, v) => c.Document.Ucs.IconSelectable = v != 0
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "UCSVP",
                        true,
                        0,
                        1,
                        s => s.Document.Ucs.SaveWithViewport ? 1 : 0,
                        (c, s, v) => c.Document.Ucs.SetSaveWithViewport(v != 0, s),
                        "UCSVP"
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .AlsoRecording((s, v) => s.Document.Ucs.SaveWithViewportRecord(v != 0), true)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "UCSFOLLOW",
                        true,
                        0,
                        1,
                        s => s.Document.Ucs.FollowToPlan ? 1 : 0,
                        (c, s, v) => c.Document.Ucs.SetFollowToPlan(v != 0, s),
                        "UCSFOLLOW"
                    )
                    .KeptIn(CadVariableStorage.Drawing)
                    .AlsoRecording((s, v) => s.Document.Ucs.FollowToPlanRecord(v != 0), true)
            );
            // DWGCODEPAGE is the system's code page, as SYSCODEPAGE, whatever the drawing's header names: AutoCAD 2021 reads
            // "ANSI_1252" in a drawing that declares ANSI_949 on a Western system.
            registry.AddVariable(
                CadSystemVariable.ReadOnly("DWGCODEPAGE", CadVariableKind.Text, s =>
                    "\"ANSI_" + (CadCodePages.System()?.CodePage ?? 1252).ToString(CultureInfo.InvariantCulture) + "\""
                )
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("DWGNAME", CadVariableKind.Text, s => "\"" + s.Document.Title + "\"")
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("DWGTITLED", CadVariableKind.Integer, s => s.Document.HasFile ? "1" : "0")
            );
            // The bits of AutoCAD 2021: 1 the objects and tables, 4 the variables of the drawing; 0 once it is saved.
            registry.AddVariable(
                CadSystemVariable.ReadOnly("DBMOD", CadVariableKind.Integer, s =>
                    s.Document.Dbmod.ToString(CultureInfo.InvariantCulture)
                )
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("SAVENAME", CadVariableKind.Text, s =>
                    "\"" + (s.Document.SavedName ?? string.Empty) + "\""
                )
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("SAVEFILE", CadVariableKind.Text, s =>
                    "\"" + (s.Document.AutosaveFile ?? string.Empty) + "\""
                )
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("TEMPPREFIX", CadVariableKind.Text, s => "\"" + Path.GetTempPath() + "\"")
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("LOGINNAME", CadVariableKind.Text, s => "\"" + Environment.UserName + "\"")
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("WRITESTAT", CadVariableKind.Integer, s => s.Document.IsReadOnly ? "0" : "1")
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("DWGPREFIX", CadVariableKind.Text, s => "\"" + Prefix(s.Document) + "\"")
            );
            registry.AddVariable(
                CadSystemVariable
                    .Optional("HYPERLINKBASE", "none", s => s.Document.Database.HyperlinkBase, SetHyperlinkBase, true) // not translated: the word the variable shows, as INSNAME's
                    .AllowingSpaces()
                    .AcceptingLispNil()
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("DATE", CadVariableKind.Real, s =>
                    CadDocumentTimes.Julian(s.Document.Times.Clock())
                )
            );
            // The milliseconds since Windows started, a whole number that passes its largest after 24.9 days, as AutoCAD's.
            registry.AddVariable(
                CadSystemVariable.ReadOnly("MILLISECS", CadVariableKind.Integer, s =>
                    Environment.TickCount.ToString(CultureInfo.InvariantCulture)
                )
            );
            registry.AddVariable(
                CadSystemVariable.ReadOnly("CDATE", CadVariableKind.Real, s =>
                    s.Document.Times.Clock().ToString("yyyyMMdd.HHmmssfff", CultureInfo.InvariantCulture)
                )
            );
        }

        /// <summary>
        /// SETVAR: "Enter variable name or [?] &lt;OSMODE&gt;:", the variable named last offered; then its new value asked as its
        /// name typed alone would ask it in SETVAR's words. ? lists the variables a pattern of wildcards matches, * every one.
        /// </summary>
        private static IEnumerable<CadPrompt> SetVariable(CadCommandContext c)
        {
            string last = c.Session.LastVariable;
            yield return CadPrompt.ForKeywordOrText(
                CadTexts.Get("cmd.system-variables.enter-variable-name-or"),
                new[] { "?" },
                last
            );

            if (c.Input.Is("?"))
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.system-variables.enter-variable-s-to-list"), "*");
                string pattern =
                    c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
                ListVariables(c, pattern);
                yield break;
            }

            string name =
                c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim()
                : c.Input.IsNone ? last
                : null;

            if (string.IsNullOrEmpty(name))
            {
                yield break;
            }

            CadSystemVariable variable = c.Session.Registry.FindVariable(name);

            if (variable == null || !string.Equals(variable.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Get("cmd.system-variables.unknown-variable-name-type-setvar-for"));
                yield break;
            }

            c.Session.LastVariable = variable.Name;

            foreach (CadPrompt prompt in variable.Ask(c))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// SYSVDLG: asks the window to show the System Variables window, every variable with its value and where it is kept; a
        /// session with no window says that it needs the app, and that SETVAR works at the command line.
        /// </summary>
        private static IEnumerable<CadPrompt> SystemVariablesWindow(CadCommandContext c)
        {
            if (!c.Session.Request("SYSVDLG", c.Document))
            {
                c.Write(CadTexts.Get("cmd.system-variables.the-system-variables-window-needs-the"));
            }

            yield break;
        }

        /// <summary>A variable's name typed alone: its own prompts where it has them (CECOLOR, CELTYPE, LTSCALE), else SETVAR's.</summary>
        internal static IEnumerable<CadPrompt> TypedVariable(CadCommandContext c, CadSystemVariable variable)
        {
            c.Session.LastVariable = variable.Name;

            if (variable.Own == null)
            {
                return variable.Ask(c);
            }

            IEnumerable<CadPrompt> own = variable.Own(c);
            return c.Session.HasSysVarObservers ? variable.Observe(c, own) : own;
        }

        /// <summary>A variable of the registry asked as SETVAR asks it, as PTYPE with no window asks PDMODE and PDSIZE.</summary>
        private static IEnumerable<CadPrompt> AskVariable(CadCommandContext c, string name)
        {
            CadSystemVariable variable = c.Session.Registry.FindVariable(name);
            return variable == null ? Array.Empty<CadPrompt>() : variable.Ask(c);
        }

        /// <summary>
        /// The variables a pattern matches, each a line of its name and value, as SETVAR ? lists them: the names in a column
        /// of 18, the values in one of 37 where "(read only)" follows, lengths and points in LUNITS and LUPREC.
        /// </summary>
        private static void ListVariables(CadCommandContext c, string pattern)
        {
            foreach (CadSystemVariable variable in c.Session.Registry.Variables)
            {
                if (CadWildcard.IsMatch(variable.Name, pattern, true))
                {
                    string value = variable.Written(c);
                    string name = variable.Name.PadRight(Math.Max(18, variable.Name.Length + 1));
                    c.Write(
                        variable.IsReadOnly
                            ? CadTexts.Line(
                                "cmd.system-variables.read-only",
                                name + value.PadRight(Math.Max(37, value.Length + 1))
                            )
                            : name + value
                    );
                }
            }
        }

        /// <summary>A switch of the drawing, 0 or 1.</summary>
        private static CadSystemVariable Flag(
            string name,
            Func<CadCommandSession, bool> get,
            Action<CadCommandContext, bool> set,
            string record
        ) => CadSystemVariable.Whole(name, true, 0, 1, s => get(s) ? 1 : 0, (c, v) => set(c, v != 0), record);

        /// <summary>The key of LWUNITS in <see cref="CadCommandSession.Remembered"/>: 0 inches, 1 millimetres.</summary>
        private const string LineweightUnitsKey = "lwunits";

        private static double Kept(CadCommandSession session, string key, double fallback) =>
            session.Remembered.TryGetValue(key, out double value) ? value : fallback;

        /// <summary>CLAYER: a layer of the drawing made current, as AutoCAD's SETVAR CLAYER does; a frozen layer is refused with "Cannot set CLAYER to that value." then "*Invalid*".</summary>
        private static string CurrentLayer(CadCommandContext c, string typed)
        {
            string trimmed = (typed ?? string.Empty).Trim();

            if (trimmed.Length > 0 && c.Database.LayerTable.Has(trimmed) && c.Database.LayerTable[trimmed].IsFrozen)
            {
                return CadTexts.Join(
                    CadTexts.Format("cmd.common.cannot-set", "CLAYER"),
                    "\n",
                    CadTexts.Get("cmd.common.invalid-mark")
                );
            }

            c.OpenUndoStep();
            CadEditResult result = CadLayerEditor.SetCurrent(c.Document, typed);
            return result.Succeeded ? null : result.Message;
        }

        private static string ColorShown(DxfColor color) =>
            color.IsByLayer ? "BYLAYER"
            : color.IsByBlock ? "BYBLOCK"
            : color.IsByAci ? color.ColorIndex.ToString(CultureInfo.InvariantCulture)
            : "RGB:" + CadPropertyEditor.ColorName(color);

        /// <summary>Parses a CECOLOR value: ByLayer/256, ByBlock/0, a name from red to white, an index 1 to 255, or a true colour as "10,20,30" or "RGB:10,20,30".</summary>
        private static string ParseCurrentColor(string typed, out DxfColor color)
        {
            if (string.Equals(typed, "0", StringComparison.Ordinal))
            {
                color = DxfColor.ByBlock;
                return null;
            }

            if (string.Equals(typed, "256", StringComparison.Ordinal))
            {
                color = DxfColor.ByLayer;
                return null;
            }

            return CadPropertyEditor.ParseColor(
                typed.StartsWith("RGB:", StringComparison.OrdinalIgnoreCase) ? typed.Substring(4) : typed,
                out color
            );
        }

        /// <summary>CECOLOR set by SETVAR: ByLayer, ByBlock, 0, 256, a name from red to white, an index 1 to 255 or a true colour, as CECOLOR takes it.</summary>
        private static string CurrentColorTyped(CadCommandContext c, string typed)
        {
            return ParseCurrentColor(typed, out DxfColor color) == null
                ? SetCurrentColor(c, color)
                : CadTexts.Format("cmd.common.cannot-set", "CECOLOR");
        }

        /// <summary>CELTYPE set by SETVAR: ByLayer, ByBlock or a linetype loaded, as CELTYPE takes it.</summary>
        private static string CurrentLinetypeTyped(CadCommandContext c, string typed)
        {
            string name =
                string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase) ? "ByLayer"
                : string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase) ? "ByBlock"
                : c
                    .Database.LinetypeTable.Select(l => l.Name)
                    .FirstOrDefault(n => string.Equals(n, typed, StringComparison.OrdinalIgnoreCase));

            // SETVAR takes a linetype of the drawing's own with a | in its name, and none a reference brought (AutoCAD 2021).
            if (name != null && c.Database.LinetypeTable.Has(name) && c.Database.LinetypeTable[name].IsDependent)
            {
                return RefuseInvalidValue(c, "CELTYPE");
            }

            if (name == null)
            {
                return CadTexts.Format("cmd.system-variables.linetype-not-found-use-the-load", typed);
            }

            SetCurrentLinetype(c, name);
            return null;
        }

        /// <summary>A lineweight of AutoCAD's in hundredths of a millimetre, or -1 ByLayer, -2 ByBlock, -3 Default.</summary>
        private static string LineweightRefused(CadCommandContext c, int value) =>
            c.Database.IsValidLineWeight(value)
                ? null
                : CadTexts.Get("error.system-variables.requires-a-lineweight-1-bylayer-2");

        /// <summary>TEXTSTYLE: a text style of the drawing made current, one undo step; one not found refused.</summary>
        private static string CurrentTextStyle(CadCommandContext c, string typed)
        {
            string name = c
                .Database.TextStyleTable.Select(r => r.Name)
                .FirstOrDefault(n => string.Equals(n, typed, StringComparison.OrdinalIgnoreCase));

            if (name == null)
            {
                return CadTexts.Format("cmd.common.text-style-not-found", typed);
            }

            if (c.Database.TextStyleTable[name].IsDependent)
            {
                return RefuseInvalidValue(c, "TEXTSTYLE");
            }

            SetTextStyleTyped(c, name);
            return null;
        }

        /// <summary>
        /// Refuses a text system variable value with AutoCAD 2021's two-line message ("Cannot set &lt;VAR&gt; to that value."
        /// followed by "*Invalid*") on interactive/SETVAR calls while keeping AutoLISP <c>setvar</c> silent.
        /// </summary>
        private static string RefuseInvalidValue(CadCommandContext c, string name)
        {
            if (c.Session.IsActiveContext(c))
            {
                c.Write(CadTexts.Format("cmd.common.cannot-set", name));
            }

            return CadTexts.Get("cmd.common.invalid-mark");
        }

        /// <summary>
        /// INSNAME: the name of the block -INSERT offers, which an insert sets. A period is none; a name takes any character but
        /// &lt;&gt;/\":;?*|,=` (a star at its start is the explode form, <c>*B1</c>) and has no length limit, as AutoCAD 2021's
        /// console took it; a name with one of those is refused with "Cannot set INSNAME to that value." and "*Invalid*".
        /// </summary>
        private static string InsertNameTyped(CadCommandContext c, string typed)
        {
            if (typed.Length == 0)
            {
                c.Session.LastBlock = null;
                return null;
            }

            if (
                typed.Substring(typed.StartsWith("*", StringComparison.Ordinal) ? 1 : 0).IndexOfAny(BlockNameBadChars)
                >= 0
            )
            {
                return RefuseInvalidValue(c, "INSNAME");
            }

            c.Session.LastBlock = typed;
            return null;
        }

        /// <summary>Whether a typed style name is Standard, which AutoCAD's drawing always has: CMLEADERSTYLE and CTABLESTYLE make it where a drawing has none.</summary>
        private static bool IsStandardStyleName(string typed) =>
            string.Equals((typed ?? string.Empty).Trim(), "Standard", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Sets MLEADERSCALE; while the current multileader style is annotative nothing is set (the variable takes nought only
        /// then and holds the value it had, which the session check of the variable leaves at 0).
        /// </summary>
        private static void SetMLeaderScale(CadCommandContext c, double value)
        {
            if (!CadMLeaderStyleEditor.CurrentIsAnnotative(c.Database))
            {
                c.Database.MLeaderscale = value;
            }
        }

        /// <summary>
        /// CMLEADERSTYLE: a multileader style of the drawing made current, letters of either case alike, as Set Current makes it,
        /// one undo step; MLEADERSCALE then the style's scale. A name the drawing has no style of is refused as AutoCAD 2021
        /// refuses it, except Standard, which AutoCAD's drawing always has (a drawing read with none is given it on opening) and
        /// which is made here in the same undo step with the values AutoCAD gives it on opening a drawing with no style
        /// (<see cref="CadMLeaderStyleEditor.MakeStandard(DxfDatabase, bool)"/>); the current style is then the one typed.
        /// </summary>
        private static string CurrentMLeaderStyle(CadCommandContext c, string typed)
        {
            bool missing = CadMLeaderStyleEditor.Find(c.Database, typed) == null;

            if (missing && !IsStandardStyleName(typed))
            {
                return RefuseInvalidValue(c, "CMLEADERSTYLE");
            }

            c.OpenUndoStep();

            if (missing && !CadMLeaderStyleEditor.AddStandard(c.Document).Succeeded)
            {
                return RefuseInvalidValue(c, "CMLEADERSTYLE");
            }

            CadEditResult result = CadMLeaderStyleEditor.SetCurrent(c.Document, typed);
            return result.Succeeded ? null : result.Message;
        }

        /// <summary>
        /// CANNOSCALE: in Model Space sets the drawing's model-space annotation scale (with ANNOAUTOSCALE), in MSPACE of a
        /// layout viewport sets that viewport's <c>ASDK_XREC_ANNOTATION_SCALE_INFO</c> without altering Model Space or
        /// <see cref="DxfViewport.CustomScale"/>, and in Paper Space refuses any value with AutoCAD's
        /// "Cannot set CANNOSCALE to that value." and "*Invalid*".
        /// </summary>
        private static string CurrentAnnotationScale(CadCommandContext c, string typed)
        {
            if (c.Document.ActiveViewport is DxfViewport viewport)
            {
                DxfAnnotationScale vpScale = ScaleNamed(c.Database, typed);

                if (vpScale == null)
                {
                    return RefuseInvalidValue(c, "CANNOSCALE");
                }

                string vpOld = CadAnnotationScale.ViewportScaleName(c.Database, viewport);

                if (
                    string.Equals(vpOld, vpScale.Name, StringComparison.Ordinal)
                    && CadAnnotationScale.ViewportAnnotationScale(c.Database, viewport) != null
                )
                {
                    return null;
                }

                int autoScale = c.Document.AnnoAutoScale;
                string handle = viewport.Handle;
                var records = new List<CadEditRecord>
                {
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "Annotation scale", // not translated: the name of an edit, read by programs
                        vpOld,
                        vpScale.Name
                    ),
                };

                if (autoScale > 0)
                {
                    records.Add(
                        new CadEditRecord(CadEditRecordKind.SettingChanged, null, "CANNOSCALE", vpOld, vpScale.Name)
                    );
                }

                CadEditResult vpResult = c.Apply(records, s =>
                {
                    DxfViewport target = s.Document.FindEntity(handle) as DxfViewport;

                    if (target != null)
                    {
                        DxfAnnotationScale resolved = ScaleNamed(s.Database, vpScale.Name);
                        CadAnnotationScale.SetViewportAnnotationScale(s.Database, target, resolved);

                        if (autoScale > 0 && resolved != null)
                        {
                            CadAnnotationScale.ApplyAutoScale(s.Database, resolved, autoScale);
                        }
                    }
                });
                return vpResult.Succeeded ? null : string.Empty;
            }

            // In Paper Space (outside any model viewport), CANNOSCALE is fixed at "1:1" and rejects every value.
            if (c.Document.CurrentSpace != null && !c.Document.CurrentSpace.IsModel)
            {
                return RefuseInvalidValue(c, "CANNOSCALE");
            }

            string old = c.Database.Cannoscale;

            if (string.Equals(old, typed, StringComparison.Ordinal))
            {
                return null;
            }

            DxfAnnotationScale scale = ScaleNamed(c.Database, typed);

            // A name the drawing's list does not hold is refused as AutoCAD refuses it, not with the library's exception text.
            if (scale == null)
            {
                return RefuseInvalidValue(c, "CANNOSCALE");
            }

            string canonical = scale.Name;

            if (string.Equals(old, canonical, StringComparison.Ordinal))
            {
                return null;
            }

            CadEditResult result = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "CANNOSCALE", old, canonical) },
                s => CadAnnotationScale.Set(s.Database, canonical, c.Document.AnnoAutoScale)
            );
            return result.Succeeded ? null : string.Empty;
        }

        /// <summary>PSLTSCALE: read per layout from bit 1 of AcDbLayout group 70 (falling back to $PSLTSCALE on R12).</summary>
        private static bool ReadPsltscale(CadCommandSession session)
        {
            DxfLayout layout = CadPlotSettings.LayoutOf(session.Document, session.Document.CurrentSpace);
            return layout != null ? CadLayouts.PaperSpaceLinetypeScaleOf(layout) : session.Document.Database.Psltscale;
        }

        /// <summary>PSLTSCALE: writes bit 1 of AcDbLayout group 70 on the current layout and syncs $PSLTSCALE.</summary>
        private static void WritePsltscale(CadCommandContext c, bool value)
        {
            DxfLayout layout = CadPlotSettings.LayoutOf(c.Document, c.Document.CurrentSpace);

            if (layout != null)
            {
                CadLayouts.SetPaperSpaceLinetypeScale(layout, value);
            }

            c.Database.Psltscale = value;
        }

        /// <summary>TILEMODE: 1 shows model space, 0 the last active layout (or default paper space), as AutoCAD 2021 does; the selection, which belongs to a space, cleared.</summary>
        private static void SetTileMode(CadCommandContext c, int value)
        {
            CadSpace space = value == 1 ? c.Document.ModelSpace : c.Document.DefaultPaperSpace();

            if (space != null)
            {
                c.Document.ShowSpace(space, "TILEMODE");
            }
        }

        /// <summary>
        /// CTAB: the layout shown, as a tab clicked, one undo step named CTAB; the name read in letters of either case and
        /// spelled as the layout spells it. A name that is no layout's, with wildcards and "?" and "." too, is refused as
        /// AutoCAD 2021 refuses it: "Cannot set CTAB to that value."
        /// </summary>
        private static string CurrentLayoutTab(CadCommandContext c, string typed)
        {
            string name = typed == null ? string.Empty : typed.Trim();
            CadSpace space = c.Document.Spaces.FirstOrDefault(s =>
                !s.IsBlockEditor && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)
            );

            if (space == null)
            {
                return CadTexts.Format("cmd.common.cannot-set", "CTAB");
            }

            CadEditResult result = c.Document.ShowSpace(space, "CTAB");
            return result.Succeeded ? null : result.Message;
        }

        /// <summary>CVPORT: 1 on a layout's paper, the active viewport's number (2+) in MSPACE, or the current tiled viewport's id in Model space.</summary>
        private static int ReadCvport(CadCommandSession session)
        {
            CadDocument document = session.Document;

            if (document.CurrentSpace.IsModel)
            {
                return document.TiledViewports.Current.Id;
            }

            return document.ActiveViewport != null ? document.ActiveViewport.Number : 1;
        }

        /// <summary>Checks whether CVPORT can be set to <paramref name="value"/> in the current space, matching AutoCAD 2021.</summary>
        private static string CheckCvport(CadCommandContext c, int value)
        {
            CadDocument document = c.Document;

            if (document.CurrentSpace.IsModel)
            {
                return document.TiledViewports.Tiles.Any(t => t.Id == value)
                    ? null
                    : CadTexts.Format("cmd.common.cannot-set", "CVPORT");
            }

            if (document.ActiveViewport != null)
            {
                return value >= 2 && document.EnterableViewports.Any(v => v.Number == value)
                    ? null
                    : CadTexts.Format("cmd.common.cannot-set", "CVPORT");
            }

            return value == 1 ? null : CadTexts.Format("cmd.common.cannot-set", "CVPORT");
        }

        /// <summary>Switches the active tiled viewport in Model space or the active floating viewport in MSPACE.</summary>
        private static void SetCvport(CadCommandContext c, int value)
        {
            CadDocument document = c.Document;

            if (document.CurrentSpace.IsModel)
            {
                document.TiledViewports.MakeCurrent(value);
                return;
            }

            if (document.ActiveViewport != null)
            {
                DxfViewport target = document.EnterableViewports.FirstOrDefault(v => v.Number == value);

                if (target != null)
                {
                    document.EnterViewport(target.Handle);
                }
            }
        }

        private static void SetXclipFrame(DxfDatabase database, int value)
        {
            // The library writes a number only where it differs from the one read, 2 for a header that gives none: that
            // header is written by way of another number.
            if (database.GetHeader("$XCLIPFRAME") == null && value == database.XclipFrame)
            {
                database.XclipFrame = 0;
            }

            database.XclipFrame = value;
        }

        private static DxfRasterVariables ImageVariables(DxfDatabase database) =>
            database.NamedObjectsDictionary?.Contains("ACAD_IMAGE_VARS") == true
                ? database.NamedObjectsDictionary.GetAt("ACAD_IMAGE_VARS") as DxfRasterVariables
                : null;

        /// <summary>
        /// IMAGEFRAME as the drawing keeps it: 0 for frames off, 2 for frames shown and not plotted (70 of 3, as AutoCAD 2021
        /// writes IMAGEFRAME 2), 1 otherwise, and where the drawing keeps no variables of images.
        /// </summary>
        internal static int ImageFrameOf(DxfDatabase database)
        {
            DxfRasterVariables variables = ImageVariables(database);
            DxfFrameSetting frame = variables == null ? DxfFrameSetting.ImageFrameAbove : variables.ImageFrame;
            return frame == DxfFrameSetting.ImageFrameOff ? 0
                : frame == DxfFrameSetting.ImageFrameOnNoPlot ? 2
                : 1;
        }

        private static int ImageFrameOf(CadCommandSession session) => ImageFrameOf(session.Document.Database);

        /// <summary>The setting of RASTERVARIABLES AutoCAD 2021 writes for an IMAGEFRAME: 0 off, 1 above, 2 shown and not plotted (3).</summary>
        private static DxfFrameSetting FrameSettingOf(int value) =>
            value == 0 ? DxfFrameSetting.ImageFrameOff
            : value == 2 ? DxfFrameSetting.ImageFrameOnNoPlot
            : DxfFrameSetting.ImageFrameAbove;

        /// <summary>
        /// A drawing with no objects, as one of R12, cannot keep IMAGEFRAME; any other is given its variables of images where it
        /// has none, as AutoCAD 2021 makes them when IMAGEFRAME is first changed.
        /// </summary>
        private static string ImageFrameRefused(CadCommandContext c, int value) =>
            c.Database.NamedObjectsDictionary == null
                ? CadTexts.Get("error.system-variables.imageframe-is-kept-in-the-drawings")
                : null;

        /// <summary>The folder of the drawing's file with its separator, as AutoCAD's DWGPREFIX; the user's documents for a drawing not saved yet.</summary>
        private static string Prefix(CadDocument document)
        {
            string folder;

            if (document.HasFile && !string.IsNullOrEmpty(document.FileName))
            {
                string full = Path.GetFullPath(document.FileName);
                folder = Path.GetDirectoryName(full) ?? Path.GetPathRoot(full);
            }
            else
            {
                folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }

            if (string.IsNullOrEmpty(folder))
            {
                folder = Directory.GetCurrentDirectory();
            }

            return folder.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? folder
                : folder + Path.DirectorySeparatorChar;
        }

        /// <summary>The lower-left or upper-right limit of the working space, matching <see cref="CadLimits.Of"/>.</summary>
        private static GeoPoint3 LimitPoint(CadCommandSession session, bool upper)
        {
            CadLimits.Of(session.Document, out GeoPoint2 min, out GeoPoint2 max);
            return P3(upper ? max : min);
        }

        /// <summary>Refusal sentence when <c>LIMMIN</c> or <c>LIMMAX</c> is written in a layout (paper background always shown), matching AutoCAD 2021.</summary>
        private static string LayoutLimitReadOnlyReason(CadCommandContext c, string name) =>
            c.Space.IsModel ? null : CadTexts.Format("cmd.system-variables.cannot-set-when-paper-margins-or", name);

        /// <summary>HYPERLINKBASE: the drawing's <c>$HYPERLINKBASE</c> path, one undo step; "." clears to empty.</summary>
        private static string SetHyperlinkBase(CadCommandContext c, string value)
        {
            if (SinceR2000(c, "HYPERLINKBASE") is string older)
            {
                return older;
            }

            if (value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0)
            {
                return CadTexts.Format("cmd.common.cannot-set", "HYPERLINKBASE");
            }

            string old = c.Database.HyperlinkBase;

            if (string.Equals(old, value, StringComparison.Ordinal))
            {
                return null;
            }

            CadEditResult result = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$HYPERLINKBASE", old, value) },
                s => s.Database.HyperlinkBase = value
            );
            return result.Succeeded ? null : result.Message;
        }

        /// <summary>The three coordinates of a point, as CAL's getvar takes them.</summary>
        private static double[] CoordinatesOf(GeoPoint3 point) => new[] { point.X, point.Y, point.Z };
    }
}
