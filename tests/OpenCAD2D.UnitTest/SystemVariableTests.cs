using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// SETVAR and the system variables typed as commands, in AutoCAD 2021's words: each read and set where the presenter keeps
    /// it, a variable of the drawing as one undo step and written to the header as AutoCAD writes it, one of the session at once.
    /// </summary>
    public class SystemVariableTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void SetvarAsksTheNameThenTheValue_AsOneUndoStep_AndOffersTheNameGivenLast()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "SETVAR");
            Assert.Equal("Enter variable name or [?]:", session.PromptText);
            Run(session, "filletrad");
            Assert.Equal("Enter new value for FILLETRAD <10.0000>:", session.PromptText);
            Run(session, "5");

            Assert.False(session.IsRunning);
            Assert.Equal(5.0, document.Database.Filletrad);
            Assert.Equal("40=5", Header(document, "$FILLETRAD"));

            // The name given last is offered, and Enter takes it; Enter at the value keeps the value.
            Run(session, "SETVAR");
            Assert.Equal("Enter variable name or [?] <FILLETRAD>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter new value for FILLETRAD <5.0000>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal(5.0, document.Database.Filletrad);

            // The SETVAR that kept the value is a step of no edits (AutoCAD 2021 makes one of every command): the first U takes it back.
            Assert.True(document.Undo());
            Assert.Equal(5.0, document.Database.Filletrad);
            Assert.True(document.Undo());
            Assert.Equal(10.0, document.Database.Filletrad);
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void AVariablesNameTypedAlone_AsksItsValue_AndAWholeNumberOutOfRangeIsRefusedAndAskedAgain()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "SORTENTS");
            Assert.Equal("Enter new value for SORTENTS <127>:", session.PromptText);
            Run(session, "200");

            Assert.Equal("Requires an integer between 0 and 127.", session.History.Last());
            Assert.Equal("Enter new value for SORTENTS <127>:", session.PromptText);
            Run(session, "3");

            Assert.False(session.IsRunning);
            Assert.Equal(3, document.Database.SortEnts);
            Assert.Equal("280=3", Header(document, "$SORTENTS"));
        }

        [Fact]
        public void ARealOfNoughtWhereItMustBeAboveNought_IsRefusedInAutoCadsWords()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "TEXTSIZE");
            Assert.Equal("Enter new value for TEXTSIZE <2.5000>:", session.PromptText);
            Run(session, "0");
            Assert.Equal("Cannot set TEXTSIZE to that value.", session.History.Last());
            Run(session, "TEXTSIZE", "3.5");

            Assert.Equal(3.5, document.Database.Textsize);

            // TEXT offers the height TEXTSIZE gives.
            Run(session, "TEXT", P(0, 0));
            Assert.Equal("Specify height <3.5000>:", session.PromptText);
        }

        [Fact]
        public void AVariableReadOnly_SaysItsValue_AndOneUnknownIsSaidSo()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "EXTMIN");
            Assert.False(session.IsRunning);
            // AutoCAD 2021 (accoreconsole), an empty drawing at LUNITS 2 and LUPREC 4.
            Assert.Equal("EXTMIN = 1.0000E+20,1.0000E+20,1.0000E+20 (read only)", session.History.Last());

            Run(session, "SETVAR", "DWGNAME");
            Assert.Equal("DWGNAME = \"blank.dxf\" (read only)", session.History.Last());

            Run(session, "SETVAR", "DIMSTYLE");
            Assert.Equal("DIMSTYLE = \"" + document.Database.Dimstyle + "\" (read only)", session.History.Last());

            Run(session, "SETVAR", "NOSUCHVAR");
            Assert.Equal("Unknown variable name.  Type SETVAR ? for a list of variables.", session.History.Last());
            Assert.False(document.IsModified);
        }

        [Fact]
        public void SetvarQuestionMark_ListsTheVariablesAPatternOfWildcardsMatches_InOrderOfTheirNames()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "SETVAR", "?");
            Assert.Equal("Enter variable(s) to list <*>:", session.PromptText);
            int before = session.History.Count;
            Run(session, "CHAMFER?");

            Assert.Equal(
                new[]
                {
                    "CHAMFERA          0.0000",
                    "CHAMFERB          0.0000",
                    "CHAMFERC          0.0000",
                    "CHAMFERD          0",
                },
                session.History.Skip(before + 1)
            );

            Run(session, "SETVAR", "?", Enter);
            Assert.Contains(session.History, l =>
                l.StartsWith("EXTMAX ", StringComparison.Ordinal) && l.EndsWith("(read only)", StringComparison.Ordinal)
            );
            Assert.Contains(session.History, l => l.StartsWith("PDMODE            0", StringComparison.Ordinal));
        }

        [Fact]
        public void HeaderVariablesAreWritten_AsAutoCadWritesThem_EachOneUndoStep()
        {
            CadDocument document = Plan();

            CadCommandSession session = Start(document, "SETVAR", "LTSCALE");
            Assert.Equal("Enter new value for LTSCALE <1.0000>:", session.PromptText);
            Run(session, "2", "PSLTSCALE", "0", "MIRRTEXT", "1", "CHAMFERA", "4", "CLAYER", "steel", "CELWEIGHT", "35");

            Assert.Equal("40=2", Header(document, "$LTSCALE"));
            Assert.Equal("70=0", Header(document, "$PSLTSCALE"));
            Assert.Equal("70=1", Header(document, "$MIRRTEXT"));
            Assert.Equal("40=4", Header(document, "$CHAMFERA"));
            Assert.Equal("8=Steel", Header(document, "$CLAYER"));
            Assert.Equal("370=35", Header(document, "$CELWEIGHT"));
            AssertReopens(document);

            for (int i = 0; i < 6; i++)
            {
                Assert.True(document.Undo());
            }

            Assert.False(document.CanUndo);
            Assert.Equal(1.0, document.Database.Ltscale);
            Assert.Equal("0", document.Database.Clayer);
        }

        [Fact]
        public void ALayerOrALineweightNotTaken_IsRefused_AndChangesNothing()
        {
            CadDocument document = Plan();

            CadCommandSession session = Start(document, "CLAYER", "NOPE");
            Assert.Equal("Cannot find layer \"NOPE\".", session.History.Last());

            Run(session, "CELWEIGHT", "24");
            Assert.StartsWith("Requires a lineweight", session.History.Last(), StringComparison.Ordinal);

            Run(session, "CELTYPE");
            Assert.Equal("Enter new value for CELTYPE <ByLayer>:", session.PromptText);
            Run(session, Esc, "SETVAR", "CELTYPE");
            Assert.Equal("Enter new value for CELTYPE <\"ByLayer\">:", session.PromptText);
            Run(session, "DASHED");
            Assert.Equal("Linetype DASHED not found. Use the Load option to load it.", session.History.Last());
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void VariablesOfTheSession_ChangeAtOnce_WithAStepOfNoEdits()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "PICKSTYLE", "0", "SELECTIONCYCLING", "1", "OFFSETDIST", "25");

            Assert.Equal(0, document.PickStyle);
            Assert.Equal(1, document.SelectionCycling);
            Assert.Equal(25.0, session.Remembered["offset.distance"]);
            Assert.True(document.CanUndo);

            // OFFSET offers the distance OFFSETDIST gives.
            Run(session, "OFFSET");
            Assert.EndsWith("<25.0000>:", session.PromptText, StringComparison.Ordinal);
            Run(session, Esc);

            // TILEMODE 0 shows a layout, 1 model space again.
            Run(session, "TILEMODE", "0");
            Assert.False(document.CurrentSpace.IsModel);
            Run(session, "TILEMODE", "1");
            Assert.True(document.CurrentSpace.IsModel);

            // Showing another space is an undo step named TILEMODE; the three variables before it are undone after it.
            Assert.Equal("TILEMODE", document.NextUndo.Name);
            Run(session, "U");
            Run(session, "U");
            Assert.True(document.CurrentSpace.IsModel);

            // The OFFSET that Esc ended is a step of no edits (AutoCAD 2021 makes one of every command), between the variables and TILEMODE.
            Run(session, "U");
            Run(session, "U");
            Run(session, "U");
            Run(session, "U");
            Assert.Equal(1, document.PickStyle);
            Assert.Equal(2, document.SelectionCycling);
            Assert.Equal(-1.0, session.Remembered["offset.distance"]);
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void TheVariablesOfTheDefaultRegistry_AreThoseListed_AndALtsAliasStillReachesLtscale()
        {
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();

            Assert.Equal(
                new[]
                {
                    "ACADLSPASDOC",
                    "ACADVER",
                    "ANGBASE",
                    "ANGDIR",
                    "ANNOALLVISIBLE",
                    "ANNOAUTOSCALE",
                    "APBOX",
                    "APERTURE",
                    "AREA",
                    "ARRAYASSOCIATIVITY",
                    "ARRAYTYPE",
                    "ATTDIA",
                    "ATTIPE",
                    "ATTMODE",
                    "ATTMULTI",
                    "ATTREQ",
                    "AUNITS",
                    "AUPREC",
                    "AUTOSNAP",
                    "AUTOSNAPSIZE",
                    "BACKGROUNDPLOT",
                    "BINDTYPE",
                    "BLIPMODE",
                    "BLOCKEDITLOCK",
                    "BVMODE",
                    "CANNOSCALE",
                    "CANNOSCALEVALUE",
                    "CCONSTRAINTFORM",
                    "CDATE",
                    "CECOLOR",
                    "CELTSCALE",
                    "CELTYPE",
                    "CELWEIGHT",
                    "CENTERCROSSGAP",
                    "CENTERCROSSSIZE",
                    "CENTEREXE",
                    "CENTERLAYER",
                    "CENTERLTSCALE",
                    "CENTERLTYPE",
                    "CENTERMARKEXE",
                    "CENTERMT",
                    "CETRANSPARENCY",
                    "CHAMFERA",
                    "CHAMFERB",
                    "CHAMFERC",
                    "CHAMFERD",
                    "CHAMMODE",
                    "CIRCLERAD",
                    "CLAYER",
                    "CMDACTIVE",
                    "CMDDIA",
                    "CMDECHO",
                    "CMDNAMES",
                    "CMLEADERSTYLE",
                    "CMLJUST",
                    "CMLSCALE",
                    "CMLSTYLE",
                    "COMMANDPREVIEW",
                    "CONSTRAINTBARDISPLAY",
                    "CONSTRAINTBARMODE",
                    "CONSTRAINTINFER",
                    "CONSTRAINTNAMEFORMAT",
                    "CONSTRAINTRELAX",
                    "CONSTRAINTSOLVEMODE",
                    "COPYMODE",
                    "CPLOTSTYLE",
                    "CTAB",
                    "CTABLESTYLE",
                    "CURSORSIZE",
                    "CVPORT",
                    "DATE",
                    "DBLCLKEDIT",
                    "DBMOD",
                    "DELOBJ",
                    "DIMADEC",
                    "DIMALT",
                    "DIMALTD",
                    "DIMALTF",
                    "DIMALTRND",
                    "DIMALTTD",
                    "DIMALTTZ",
                    "DIMALTU",
                    "DIMALTZ",
                    "DIMAPOST",
                    "DIMARCSYM",
                    "DIMASO",
                    "DIMASSOC",
                    "DIMASZ",
                    "DIMATFIT",
                    "DIMAUNIT",
                    "DIMAZIN",
                    "DIMBLK",
                    "DIMBLK1",
                    "DIMBLK2",
                    "DIMCEN",
                    "DIMCLRD",
                    "DIMCLRE",
                    "DIMCLRT",
                    "DIMCONTINUEMODE",
                    "DIMDEC",
                    "DIMDLE",
                    "DIMDLI",
                    "DIMDSEP",
                    "DIMEXE",
                    "DIMEXO",
                    "DIMFRAC",
                    "DIMFXL",
                    "DIMFXLON",
                    "DIMGAP",
                    "DIMJOGANG",
                    "DIMJUST",
                    "DIMLAYER",
                    "DIMLDRBLK",
                    "DIMLFAC",
                    "DIMLIM",
                    "DIMLTEX1",
                    "DIMLTEX2",
                    "DIMLTYPE",
                    "DIMLUNIT",
                    "DIMLWD",
                    "DIMLWE",
                    "DIMPOST",
                    "DIMRND",
                    "DIMSAH",
                    "DIMSCALE",
                    "DIMSD1",
                    "DIMSD2",
                    "DIMSE1",
                    "DIMSE2",
                    "DIMSOXD",
                    "DIMSTYLE",
                    "DIMTAD",
                    "DIMTDEC",
                    "DIMTFAC",
                    "DIMTFILL",
                    "DIMTFILLCLR",
                    "DIMTIH",
                    "DIMTIX",
                    "DIMTM",
                    "DIMTMOVE",
                    "DIMTOFL",
                    "DIMTOH",
                    "DIMTOL",
                    "DIMTOLJ",
                    "DIMTP",
                    "DIMTSZ",
                    "DIMTVP",
                    "DIMTXSTY",
                    "DIMTXT",
                    "DIMTXTDIRECTION",
                    "DIMTZIN",
                    "DIMUPT",
                    "DIMZIN",
                    "DISPSILH",
                    "DISTANCE",
                    "DONUTID",
                    "DONUTOD",
                    "DRAGMODE",
                    "DRAGP1",
                    "DRAGP2",
                    "DRAWORDERCTL",
                    "DWGCODEPAGE",
                    "DWGNAME",
                    "DWGPREFIX",
                    "DWGTITLED",
                    "DYNCONSTRAINTMODE",
                    "DYNDIGRIP",
                    "DYNDIVIS",
                    "DYNINFOTIPS",
                    "DYNMODE",
                    "DYNPICOORDS",
                    "DYNPIFORMAT",
                    "DYNPIVIS",
                    "DYNTOOLTIPS",
                    "EDGEMODE",
                    "ELEVATION",
                    "ERRNO",
                    "EXPERT",
                    "EXPLMODE",
                    "EXPORTEPLOTFORMAT",
                    "EXPORTMODELSPACE",
                    "EXPORTPAPERSPACE",
                    "EXTMAX",
                    "EXTMIN",
                    "FACETRES",
                    "FIELDDISPLAY",
                    "FIELDEVAL",
                    "FILEDIA",
                    "FILLETRAD",
                    "FILLMODE",
                    "FRAME",
                    "GFANG",
                    "GFCLR1",
                    "GFCLR2",
                    "GFCLRLUM",
                    "GFCLRSTATE",
                    "GFNAME",
                    "GFSHIFT",
                    "GRIDDISPLAY",
                    "GRIDMAJOR",
                    "GRIDMODE",
                    "GRIDUNIT",
                    "GRIPBLOCK",
                    "GRIPCOLOR",
                    "GRIPCONTOUR",
                    "GRIPDYNCOLOR",
                    "GRIPHOT",
                    "GRIPHOVER",
                    "GRIPMULTIFUNCTIONAL",
                    "GRIPOBJLIMIT",
                    "GRIPS",
                    "GRIPSIZE",
                    "GRIPSUBOBJMODE",
                    "GRIPTIPS",
                    "HIGHLIGHT",
                    "HPANG",
                    "HPANNOTATIVE",
                    "HPASSOC",
                    "HPBACKGROUNDCOLOR",
                    "HPBOUND",
                    "HPBOUNDRETAIN",
                    "HPCOLOR",
                    "HPDLGMODE",
                    "HPDOUBLE",
                    "HPDRAWORDER",
                    "HPGAPTOL",
                    "HPINHERIT",
                    "HPISLANDDETECTION",
                    "HPISLANDDETECTIONMODE",
                    "HPLAYER",
                    "HPMAXLINES",
                    "HPNAME",
                    "HPOBJWARNING",
                    "HPORIGIN",
                    "HPORIGINMODE",
                    "HPSCALE",
                    "HPSEPARATE",
                    "HPSPACE",
                    "HPTRANSPARENCY",
                    "HYPERLINKBASE",
                    "HYPERLINKOPTIONS",
                    "IMAGEFRAME",
                    "IMAGEHLT",
                    "INSBASE",
                    "INSNAME",
                    "INSUNITS",
                    "INSUNITSDEFSOURCE",
                    "INSUNITSDEFTARGET",
                    "ISOLINES",
                    "LASTANGLE",
                    "LASTPOINT",
                    "LAYLOCKFADECTL",
                    "LAYOUTCREATEVIEWPORT",
                    "LAYOUTREGENCTL",
                    "LEGACYCODESEARCH",
                    "LIMCHECK",
                    "LIMMAX",
                    "LIMMIN",
                    "LISPINIT",
                    "LOGINNAME",
                    "LTSCALE",
                    "LUNITS",
                    "LUPREC",
                    "LWDEFAULT",
                    "LWDISPLAY",
                    "LWUNITS",
                    "MATCHMODE",
                    "MAXACTVP",
                    "MAXSORT",
                    "MEASUREMENT",
                    "MENUECHO",
                    "MILLISECS",
                    "MIRRHATCH",
                    "MIRRTEXT",
                    "MLEADERSCALE",
                    "MSLTSCALE",
                    "MTEXTCOLUMN",
                    "MTEXTFIXED",
                    "NOMUTT",
                    "OBJECTISOLATIONMODE",
                    "OFFSETDIST",
                    "OFFSETGAPTYPE",
                    "OLEFRAME",
                    "OLEHIDE",
                    "OLEQUALITY",
                    "ORTHOMODE",
                    "OSMODE",
                    "OSNAPCOORD",
                    "OSNAPZ",
                    "OSOPTIONS",
                    "PAPERUPDATE",
                    "PARAMETERCOPYMODE",
                    "PARAMETERSSTATUS",
                    "PDFFRAME",
                    "PDFIMPORTFILTER",
                    "PDFIMPORTIMAGEPATH",
                    "PDFIMPORTLAYERS",
                    "PDFIMPORTMODE",
                    "PDFOSNAP",
                    "PDFSHX",
                    "PDMODE",
                    "PDSIZE",
                    "PEDITACCEPT",
                    "PELLIPSE",
                    "PERIMETER",
                    "PICKADD",
                    "PICKAUTO",
                    "PICKBOX",
                    "PICKDRAG",
                    "PICKFIRST",
                    "PICKSTYLE",
                    "PLATFORM",
                    "PLINECONVERTMODE",
                    "PLINEGEN",
                    "PLINETYPE",
                    "PLINEWID",
                    "PLOTOFFSET",
                    "PLOTROTMODE",
                    "PLOTTRANSPARENCYOVERRIDE",
                    "POLARANG",
                    "POLARMODE",
                    "POLYSIDES",
                    "PREVIEWCREATIONTRANSPARENCY",
                    "PREVIEWFILTER",
                    "PRODUCT",
                    "PROGRAM",
                    "PROJMODE",
                    "PROPOBJLIMIT",
                    "PSLTSCALE",
                    "PSTYLEMODE",
                    "PSTYLEPOLICY",
                    "PUBLISHALLSHEETS",
                    "QAFLAGS",
                    "QTEXTMODE",
                    "RE-INIT",
                    "REFEDITNAME",
                    "REFPATHTYPE",
                    "REVCLOUDAPPROXARCLEN",
                    "REVCLOUDARCSTYLE",
                    "REVCLOUDARCVARIANCE",
                    "REVCLOUDCREATEMODE",
                    "REVCLOUDGRIPS",
                    "REVCLOUDMAXARCLENGTH",
                    "REVCLOUDMINARCLENGTH",
                    "SAVEFILE",
                    "SAVENAME",
                    "SCREENSIZE",
                    "SECURELOAD",
                    "SELECTIONANNODISPLAY",
                    "SELECTIONAREA",
                    "SELECTIONAREAOPACITY",
                    "SELECTIONCYCLING",
                    "SELECTIONEFFECT",
                    "SELECTSIMILARMODE",
                    "SETBYLAYERMODE",
                    "SHOWPAGESETUPFORNEWLAYOUTS",
                    "SKETCHINC",
                    "SKPOLY",
                    "SKTOLERANCE",
                    "SNAPANG",
                    "SNAPBASE",
                    "SNAPISOPAIR",
                    "SNAPMODE",
                    "SNAPSTYL",
                    "SNAPUNIT",
                    "SORTENTS",
                    "SPLDEGREE",
                    "SPLFRAME",
                    "SPLINESEGS",
                    "SPLINETYPE",
                    "SPLKNOTS",
                    "SPLMETHOD",
                    "SSFOUND",
                    "SSLOCATE",
                    "SSMAUTOOPEN",
                    "SSMPOLLTIME",
                    "SSMSHEETSTATUS",
                    "SSMSTATE",
                    "TDCREATE",
                    "TDINDWG",
                    "TDUCREATE",
                    "TDUPDATE",
                    "TDUSRTIMER",
                    "TDUUPDATE",
                    "TEMPOVERRIDES",
                    "TEMPPREFIX",
                    "TEXTEDITMODE",
                    "TEXTEVAL",
                    "TEXTFILL",
                    "TEXTJUSTIFY",
                    "TEXTLAYER",
                    "TEXTSIZE",
                    "TEXTSTYLE",
                    "THICKNESS",
                    "TILEMODE",
                    "TRACEWID",
                    "TRACKPATH",
                    "TRIMEXTENDMODE",
                    "TRIMMODE",
                    "TRUSTEDPATHS",
                    "TSPACEFAC",
                    "TSPACETYPE",
                    "UCSFOLLOW",
                    "UCSICON",
                    "UCSNAME",
                    "UCSORG",
                    "UCSSELECTMODE",
                    "UCSVIEW",
                    "UCSVP",
                    "UCSXDIR",
                    "UCSYDIR",
                    "UNDOCTL",
                    "UNDOMARKS",
                    "UNITMODE",
                    "UOSNAP",
                    "USERI1",
                    "USERI2",
                    "USERI3",
                    "USERI4",
                    "USERI5",
                    "USERR1",
                    "USERR2",
                    "USERR3",
                    "USERR4",
                    "USERR5",
                    "USERS1",
                    "USERS2",
                    "USERS3",
                    "USERS4",
                    "USERS5",
                    "VIEWCTR",
                    "VIEWDIR",
                    "VIEWSIZE",
                    "VIEWTWIST",
                    "VISRETAIN",
                    "VSMAX",
                    "VSMIN",
                    "WIPEOUTFRAME",
                    "WMFBKGND",
                    "WMFFOREGND",
                    "WORLDUCS",
                    "WRITESTAT",
                    "XCLIPFRAME",
                    "XDWGFADECTL",
                    "XEDIT",
                    "XFADECTL",
                    "XLOADCTL",
                    "XREFTYPE",
                },
                registry.Variables.Select(v => v.Name)
            );
            Assert.Equal("LTSCALE", registry.FindVariable("LTS").Name);
            // SAVEAS (now of the presenter's own set), DXFOUT, LAYERP, LAYERPMODE, the 13, 6, 8, 6, 6, 6 and 3 of the acad.pgp batches
            // 1, 2, 3, 5, 4b, 4a and 1b, MLINE, MLEDIT, -MLEDIT and MLSTYLE, IMAGEADJUST, -IMAGEADJUST, ATTEXT and -ATTEXT, INSERTOBJ, OLEOPEN and OLERESET, and
            // -OBJECTSCALE, AIOBJECTSCALEADD and AIOBJECTSCALEREMOVE, OBJECTSCALE, ANNORESET and ANNOUPDATE, REFEDIT, -REFEDIT, REFSET and REFCLOSE, and
            // HATCHSETORIGIN, TABLEEXPORT, VPMAX, VPMIN and REVCLOUDPROPERTIES, CENTERMARK and CENTERLINE, WMFIN, MIRROR3D, SPLINE and BLEND, OOPS and WIPEOUT, SELECTSIMILAR, ADDSELECTED and TEXTSCR,
            // and LAYMRG, -LAYMRG, LAYDEL, -LAYDEL, LAYCUR, LAYMCUR, LAYMCH, -LAYMCH, COPYTOLAYER, -COPYTOLAYER, -DIMSTYLE and DIMUPDATE, SCALETEXT, JUSTIFYTEXT, TXT2MTXT and ATTDISP, ARRAYPATH, OVERKILL and -OVERKILL, PUBLISH and -PUBLISH, STYLESMANAGER, CONVERTCTB and CONVERTPSTYLES, REVERSE, SETBYLAYER, -SETBYLAYER, CHPROP, BURST, TXTEXP and CHSPACE, ARRAYEDIT, FIELD and UPDATEFIELD, DWGPROPS, HYPERLINK, -HYPERLINK, GROUPEDIT, ATTREDEF, HATCHGENERATEBOUNDARY, HATCHSETBOUNDARY, -HATCHEDIT, MATCHCELL, EDITTABLECELL, IMAGEQUALITY, and the block authoring BPARAMETER, BACTION, BVSTATE, -BVSTATE, BVHIDE, BVSHOW, BTESTBLOCK and BAUTHORPALETTECLOSE, LAYWALK, LAYTRANS, ADCENTER and ADCCLOSE, FILL, QTEXT, LIMITS, TIME, STATUS, MULTIPLE, TRACE, SKETCH, MASSPROP, MINSERT, DIMINSPECT, -DIMINSPECT, PDFATTACH, -PDFATTACH, PDFADJUST, -PDFADJUST, PDFCLIP, PDFLAYERS, -PDFUNDERLAY, WMFOUT, PSOUT, STLOUT, SVGOUT, TOOLPALETTES, TOOLPALETTESCLOSE, BLOCKSPALETTE and BLOCKSPALETTECLOSE, the 31 parametric constraint commands, and DATALINK, DATALINKUPDATE, DATAEXTRACTION and -DATAEXTRACTION, SELECT (L8), 3DPOLY and DTEXT, and -PAGESETUP, and SYSVDLG, and CLIP and ADJUST, and HELP, and -TEXT, and LAYERCLOSE, and XPLODE, and AIMLEADEREDITADD and AIMLEADEREDITREMOVE, and -OSNAP, and DBLIST, and MREDO, and VIEWRES, and ARRAYCLOSE and -ARRAYCLOSE, and PSETUPIN and -PSETUPIN, and GRIP_STRETCH, GRIP_MOVE, GRIP_ROTATE, GRIP_SCALE and GRIP_MIRROR, and RSCRIPT, DELAY, RESUME, UNDEFINE, REDEFINE and REINIT, and CHECKUPDATES, and PLOTSTYLE and -PLOTSTYLE, and MLEADERCONTENTEDIT, and NCOPY, FLATTEN, TCOUNT, TORIENT, BLOCKREPLACE and -BLOCKREPLACE, COPYM and BCOUNT.
            // and the Block Editor's BLOOKUPTABLE, BCONSTRUCTION, BATTORDER, BGRIPSET and BCYCLEORDER, and BTABLE.
            // BCPARAMETER and -BCPARAMETER, and the later Express Tools, TCASE and -TCASE to LAYOUTMERGE and -LAYOUTMERGE (30), and SUPERHATCH, and SPACETRANS and COPYHIST, and ORTHO, SNAP and ELEV, and ABOUT, and LAYOUTWIZARD.
            // STANDARDS, -STANDARDS, CHECKSTANDARDS and -CHECKSTANDARDS.
            // DIMROTATED, which AutoCAD 2021 asks the angle of first: a command of its own, no more a name of DIMLINEAR.
            Assert.Equal(500, registry.Commands.Count);
            Assert.NotNull(registry.Find("SETVAR"));
            Assert.Null(registry.Find("PDMODE"));
            Assert.True(registry.FindVariable("PDMODE").IsInDrawing);
            Assert.True(registry.FindVariable("UCSVP").IsInDrawing);
            Assert.True(registry.FindVariable("UCSFOLLOW").IsInDrawing);
            Assert.Equal(CadVariableStorage.Drawing, registry.FindVariable("UCSVP").Storage);
            Assert.Equal(CadVariableStorage.Drawing, registry.FindVariable("UCSFOLLOW").Storage);
            Assert.False(registry.FindVariable("PICKSTYLE").IsInDrawing);
            Assert.True(registry.FindVariable("EXTMIN").IsReadOnly);
        }

        [Fact]
        public void PickfirstZero_MakesACommandAskForItsObjects_WhatIsSelectedBeforeItLeftAside()
        {
            CadDocument document = Plan();
            document.Selection.Set(new[] { "A1" });

            // PICKFIRST 1, the default: MOVE takes the line selected and asks its base point.
            CadCommandSession session = Start(document, "MOVE");
            Assert.StartsWith("Specify base point", session.PromptText, StringComparison.Ordinal);
            Run(session, Esc);

            Run(session, "PICKFIRST");
            Assert.Equal("Enter new value for PICKFIRST <1>:", session.PromptText);
            Run(session, "0");
            Assert.Equal(0, document.PickFirst);
            Assert.True(document.CanUndo);

            // PICKFIRST 0: MOVE asks "Select objects:", and moves what is picked there, not the line selected before.
            document.Selection.Set(new[] { "A1" });
            Run(session, "MOVE");
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, new[] { "A2" }, Enter, P(0, 0), P(10, 0));

            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(document, "A2").StartPoint);
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "A1").StartPoint);
        }

        [Fact]
        public void APointVariable_TakesAPointTyped_AndInsbaseKeepsItsZ()
        {
            CadDocument document = Blank();

            CadCommandSession session = Start(document, "INSBASE");
            Assert.Equal("Enter new value for INSBASE <0.0000,0.0000,0.0000>:", session.PromptText);
            Run(session, "100,50", "LIMMAX");
            Assert.Equal("Enter new value for LIMMAX <420.0000,297.0000>:", session.PromptText);
            Run(session, "841,594");

            Near(new GeoPoint3(100, 50, 0), document.Database.Insbase);
            Near(P(841, 594), document.Database.Limmax);
            Assert.True(document.Undo());
            Near(P(420, 297), document.Database.Limmax);
        }

        [Fact]
        public void LwunitsAndLwdefault_AreTypedBesideLineweightSettings_AndLwdefaultTakesOnlyALineweight()
        {
            CadDocument document = Blank();

            // Millimetres and 0.25 mm to start, as AutoCAD 2021's metric profile; the default is drawn at once.
            CadCommandSession session = Start(document, "LWUNITS");
            Assert.Equal("Enter new value for LWUNITS <1>:", session.PromptText);
            Run(session, "0");
            Assert.Equal(0.0, session.Remembered["lwunits"]);
            Run(session, "LWUNITS", "2");
            Assert.Equal(0.0, session.Remembered["lwunits"]);
            Run(session, Esc);

            Run(session, "LWDEFAULT");
            Assert.Equal("Enter new value for LWDEFAULT <25>:", session.PromptText);
            Run(session, "35");
            Assert.Equal(0.35, document.DefaultLineWeight, 9);

            // 33 hundredths is no lineweight of AutoCAD's list: refused, the default kept, and the step of the command holds no
            // edits (AutoCAD 2021 makes one of every command), on the step of the 35.
            CadUndoStep beforeRefused = document.NextUndo;
            Run(session, "LWDEFAULT", "33");
            Assert.Contains("Cannot set LWDEFAULT to that value.", session.History);
            Assert.Equal(0.35, document.DefaultLineWeight, 9);
            Assert.True(document.NextUndo.IsEmpty);
            Assert.True(document.Undo());
            Assert.Same(beforeRefused, document.NextUndo);
            Assert.True(document.Undo());
            Assert.Equal(0.25, document.DefaultLineWeight, 9);
        }

        private static string Header(CadDocument document, string name) =>
            string.Join(";", document.Database.GetHeader(name).Select(g => g.TypeCode + "=" + g.Value.Trim()));
    }
}
