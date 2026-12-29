using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Every core system variable outside the drawing's header tested against AutoCAD 2021's accoreconsole measurement
    /// (SETVAR / AutoLISP setvar followed by U and REDO): undone where AutoCAD undoes it, kept out of undo where AutoCAD
    /// leaves it (CONSTRAINTSOLVEMODE, ERRNO, ANNOAUTOSCALE).
    /// </summary>
    public sealed class SystemVariableUndoTableTests
    {
        public static IEnumerable<object[]> CoreVariables()
        {
            // Measured in AutoCAD 2021 accoreconsole: (name, newText, lispValue, undoneByAutoCad).
            yield return new object[] { "CONSTRAINTBARMODE", "1", 1, true };
            yield return new object[] { "CONSTRAINTBARDISPLAY", "1", 1, true };
            yield return new object[] { "CONSTRAINTINFER", "1", 1, true };
            yield return new object[] { "CONSTRAINTNAMEFORMAT", "0", 0, true };
            yield return new object[] { "CCONSTRAINTFORM", "1", 1, true };
            yield return new object[] { "DYNCONSTRAINTMODE", "0", 0, true };
            yield return new object[] { "CONSTRAINTSOLVEMODE", "0", 0, false };
            yield return new object[] { "PARAMETERCOPYMODE", "0", 0, true };
            yield return new object[] { "COPYMODE", "1", 1, true };
            yield return new object[] { "SECURELOAD", "1", 1, true };
            yield return new object[] { "TRUSTEDPATHS", "C:\\Temp", "C:\\Temp", true };
            yield return new object[] { "LEGACYCODESEARCH", "1", 1, true };
            yield return new object[] { "SETBYLAYERMODE", "0", 0, true };
            yield return new object[] { "CIRCLERAD", "5", 5.0, true };
            yield return new object[] { "POLYSIDES", "6", 6, true };
            yield return new object[] { "DONUTID", "2.5", 2.5, true };
            yield return new object[] { "DONUTOD", "5", 5.0, true };
            yield return new object[] { "TRIMEXTENDMODE", "0", 0, true };
            yield return new object[] { "EDGEMODE", "1", 1, true };
            yield return new object[] { "PROJMODE", "0", 0, true };
            yield return new object[] { "INSUNITSDEFSOURCE", "4", 4, true };
            yield return new object[] { "INSUNITSDEFTARGET", "4", 4, true };
            yield return new object[] { "ARRAYASSOCIATIVITY", "0", 0, true };
            yield return new object[] { "ARRAYTYPE", "2", 2, true };
            yield return new object[] { "EXPLMODE", "0", 0, true };
            yield return new object[] { "QAFLAGS", "1", 1, true };
            yield return new object[] { "DELOBJ", "0", 0, true };
            yield return new object[] { "CMDECHO", "0", 0, true };
            yield return new object[] { "EXPERT", "1", 1, true };
            yield return new object[] { "HIGHLIGHT", "0", 0, true };
            yield return new object[] { "PICKAUTO", "0", 0, true };
            yield return new object[] { "PICKDRAG", "0", 0, true };
            yield return new object[] { "PREVIEWFILTER", "0", 0, true };
            yield return new object[] { "DRAGMODE", "0", 0, true };
            yield return new object[] { "DRAGP1", "100", 100, true };
            yield return new object[] { "DRAGP2", "20", 20, true };
            yield return new object[] { "SELECTIONEFFECT", "0", 0, true };
            yield return new object[] { "SELECTIONAREA", "0", 0, true };
            yield return new object[] { "SELECTIONAREAOPACITY", "50", 50, true };
            yield return new object[] { "COMMANDPREVIEW", "0", 0, true };
            yield return new object[] { "PREVIEWCREATIONTRANSPARENCY", "30", 30, true };
            yield return new object[] { "DYNPIFORMAT", "1", 1, true };
            yield return new object[] { "DYNPICOORDS", "1", 1, true };
            yield return new object[] { "DYNPIVIS", "2", 2, true };
            yield return new object[] { "DYNDIVIS", "2", 2, true };
            yield return new object[] { "DYNDIGRIP", "7", 7, true };
            yield return new object[] { "DYNTOOLTIPS", "0", 0, true };
            yield return new object[] { "DYNINFOTIPS", "0", 0, true };
            yield return new object[] { "OSMODE", "5", 5, true };
            yield return new object[] { "OSNAPCOORD", "1", 1, true };
            yield return new object[] { "OSNAPZ", "1", 1, true };
            yield return new object[] { "XREFTYPE", "1", 1, true };
            yield return new object[] { "XLOADCTL", "0", 0, true };
            yield return new object[] { "LAYOUTCREATEVIEWPORT", "0", 0, true };
            yield return new object[] { "PAPERUPDATE", "1", 1, true };
            yield return new object[] { "XDWGFADECTL", "40", 40, true };
            yield return new object[] { "DBLCLKEDIT", "0", 0, true };
            yield return new object[] { "HYPERLINKOPTIONS", "0", 0, true };
            yield return new object[] { "APBOX", "1", 1, true };
            yield return new object[] { "AUTOSNAPSIZE", "8", 8, true };
            yield return new object[] { "TRACKPATH", "1", 1, true };
            yield return new object[] { "PROPOBJLIMIT", "500", 500, true };
            yield return new object[] { "OSOPTIONS", "0", 0, true };
            yield return new object[] { "HPDLGMODE", "0", 0, true };
            yield return new object[] { "HPBOUND", "0", 0, true };
            yield return new object[] { "HPBOUNDRETAIN", "1", 1, true };
            yield return new object[] { "HPNAME", "SOLID", "SOLID", true };
            yield return new object[] { "HPSCALE", "2", 2.0, true };
            yield return new object[] { "HPANG", "45", 0.7853981633974483, true };
            yield return new object[] { "HPLAYER", "0", "0", true };
            yield return new object[] { "HPASSOC", "0", 0, true };
            yield return new object[] { "HPDOUBLE", "1", 1, true };
            yield return new object[] { "HPGAPTOL", "1", 1.0, true };
            yield return new object[] { "HPISLANDDETECTION", "0", 0, true };
            yield return new object[] { "HPORIGINMODE", "1", 1, true };
            yield return new object[] { "HPSPACE", "2.5", 2.5, true };
            yield return new object[] { "HPORIGIN", "10,20", new[] { 10.0, 20.0 }, true };
            yield return new object[] { "HPSEPARATE", "1", 1, true };
            yield return new object[] { "HPMAXLINES", "5000", 5000, true };
            yield return new object[] { "HPOBJWARNING", "77", 77, true };
            yield return new object[] { "HPINHERIT", "1", 1, true };
            yield return new object[] { "BLOCKEDITLOCK", "1", 1, true };
            yield return new object[] { "BVMODE", "1", 1, true };
            yield return new object[] { "ATTIPE", "1", 1, true };
            yield return new object[] { "MAXSORT", "123", 123, true };
            yield return new object[] { "INSNAME", "QQ", "QQ", true };
            yield return new object[] { "HPDRAWORDER", "1", 1, true };
            yield return new object[] { "HPTRANSPARENCY", "50", "50", true };
            yield return new object[] { "HPBACKGROUNDCOLOR", "1", "1", true };
            yield return new object[] { "HPANNOTATIVE", "1", 1, true };
            yield return new object[] { "HPCOLOR", "1", "1", true };
            yield return new object[] { "HPISLANDDETECTIONMODE", "0", 0, true };
            yield return new object[] { "GFANG", "45", 0.7853981633974483, true };
            yield return new object[] { "GFCLR1", "1", "1", true };
            yield return new object[] { "GFCLR2", "3", "3", true };
            yield return new object[] { "GFCLRLUM", "0.5", 0.5, true };
            yield return new object[] { "GFCLRSTATE", "1", 1, true };
            yield return new object[] { "GFNAME", "2", 2, true };
            yield return new object[] { "GFSHIFT", "1", 1, true };
            yield return new object[] { "DIMLAYER", "0", "0", true };
            yield return new object[] { "TEXTLAYER", "0", "0", true };
            yield return new object[] { "TEXTFILL", "0", 0, true };
            yield return new object[] { "TEXTEVAL", "1", 1, true };
            yield return new object[] { "TSPACEFAC", "1.5", 1.5, true };
            yield return new object[] { "TSPACETYPE", "2", 2, true };
            yield return new object[] { "MTEXTCOLUMN", "0", 0, true };
            yield return new object[] { "MTEXTFIXED", "0", 0, true };
            yield return new object[] { "TEXTEDITMODE", "1", 1, true };
            yield return new object[] { "ERRNO", "7", 7, false };
            yield return new object[] { "BLIPMODE", "1", 1, true };
            yield return new object[] { "DRAWORDERCTL", "0", 0, true };
            yield return new object[] { "MENUECHO", "1", 1, true };
            yield return new object[] { "LASTPOINT", "1,2,0", new[] { 1.0, 2.0, 0.0 }, true };
            yield return new object[] { "OLEFRAME", "0", 0, true };
            yield return new object[] { "OLEHIDE", "1", 1, true };
            yield return new object[] { "OLEQUALITY", "0", 0, true };
            yield return new object[] { "XFADECTL", "50", 50, true };
            yield return new object[] { "LAYLOCKFADECTL", "70", 70, true };
            yield return new object[] { "SELECTSIMILARMODE", "0", 0, true };
            yield return new object[] { "MATCHMODE", "2", 2, true };
            yield return new object[] { "SSLOCATE", "0", 0, true };
            yield return new object[] { "SSMAUTOOPEN", "0", 0, true };
            yield return new object[] { "SSMPOLLTIME", "30", 30, true };
            yield return new object[] { "SSMSHEETSTATUS", "0", 0, true };
            yield return new object[] { "LISPINIT", "0", 0, true };
            // C63: the drafting aids of a session with no window, and USERS1 to USERS5 (AutoCAD 2021: U takes USERS back).
            yield return new object[] { "APERTURE", "20", 20, true };
            yield return new object[] { "AUTOSNAP", "39", 39, true };
            yield return new object[] { "CURSORSIZE", "50", 50, true };
            yield return new object[] { "DYNMODE", "1", 1, true };
            yield return new object[] { "PICKBOX", "8", 8, true };
            yield return new object[] { "POLARMODE", "1", 1, true };
            yield return new object[] { "POLARANG", "45", 0.7853981633974483, true };
            yield return new object[] { "USERS1", "a", "a", true };
            yield return new object[] { "USERS2", "a", "a", true };
            yield return new object[] { "USERS3", "a", "a", true };
            yield return new object[] { "USERS4", "a", "a", true };
            yield return new object[] { "USERS5", "a", "a", true };
            yield return new object[] { "ACADLSPASDOC", "1", 1, true };
            yield return new object[] { "PDFOSNAP", "0", 0, true };
            yield return new object[] { "PDFIMPORTMODE", "2", 2, true };
            yield return new object[] { "PDFIMPORTFILTER", "0", 0, true };
            yield return new object[] { "PDFIMPORTLAYERS", "1", 1, true };
            yield return new object[] { "PDFIMPORTIMAGEPATH", "Pics", "Pics", true };
            yield return new object[] { "REFPATHTYPE", "2", 2, true };
            yield return new object[] { "IMAGEHLT", "1", 1, true };
            yield return new object[] { "UOSNAP", "0", 0, true };
            yield return new object[] { "SKPOLY", "1", 1, true };
            yield return new object[] { "SKTOLERANCE", "0.25", 0.25, true };
            yield return new object[] { "MIRRHATCH", "1", 1, true };
            yield return new object[] { "NOMUTT", "1", 1, true };
            yield return new object[] { "OFFSETDIST", "5", 5.0, true };
            yield return new object[] { "OFFSETGAPTYPE", "1", 1, true };
            yield return new object[] { "PICKSTYLE", "0", 0, true };
            yield return new object[] { "SELECTIONANNODISPLAY", "0", 0, true };
            yield return new object[] { "SELECTIONCYCLING", "1", 1, true };
            yield return new object[] { "PICKFIRST", "0", 0, true };
            yield return new object[] { "PICKADD", "0", 0, true };
            yield return new object[] { "ATTREQ", "0", 0, true };
            yield return new object[] { "ATTMULTI", "0", 0, true };
            yield return new object[] { "OBJECTISOLATIONMODE", "1", 1, true };
            yield return new object[] { "ATTDIA", "1", 1, true };
            yield return new object[] { "BINDTYPE", "1", 1, true };
            yield return new object[] { "LWUNITS", "0", 0, true };
            yield return new object[] { "LWDEFAULT", "30", 30, true };
            yield return new object[] { "FILEDIA", "0", 0, true };
            yield return new object[] { "EXPORTEPLOTFORMAT", "0", 0, true };
            yield return new object[] { "CMDDIA", "0", 0, true };
            yield return new object[] { "PDFSHX", "1", 1, true };
            yield return new object[] { "TEMPOVERRIDES", "0", 0, true };
            yield return new object[] { "PLOTTRANSPARENCYOVERRIDE", "2", 2, true };
            yield return new object[] { "PSTYLEPOLICY", "0", 0, true };
            yield return new object[] { "PLOTOFFSET", "1", 1, true };
            yield return new object[] { "PLOTROTMODE", "0", 0, true };
            yield return new object[] { "BACKGROUNDPLOT", "0", 0, true };
            yield return new object[] { "PUBLISHALLSHEETS", "0", 0, true };
            yield return new object[] { "SHOWPAGESETUPFORNEWLAYOUTS", "1", 1, true };
            yield return new object[] { "PEDITACCEPT", "1", 1, true };
            yield return new object[] { "PLINECONVERTMODE", "1", 1, true };
            yield return new object[] { "PLINETYPE", "0", 0, true };
            yield return new object[] { "DIMCONTINUEMODE", "0", 0, true };
            yield return new object[] { "SPLMETHOD", "1", 1, true };
            yield return new object[] { "SPLKNOTS", "1", 1, true };
            yield return new object[] { "SPLDEGREE", "2", 2, true };
            yield return new object[] { "REVCLOUDAPPROXARCLEN", "5", 5.0, true };
            yield return new object[] { "REVCLOUDARCVARIANCE", "0", 0, true };
            yield return new object[] { "REVCLOUDCREATEMODE", "0", 0, true };
            yield return new object[] { "REVCLOUDARCSTYLE", "Calligraphy", "Calligraphy", true };
            yield return new object[] { "REVCLOUDGRIPS", "0", 0, true };
            yield return new object[] { "REVCLOUDMINARCLENGTH", "1", 1.0, true };
            yield return new object[] { "REVCLOUDMAXARCLENGTH", "2", 2.0, true };
            yield return new object[] { "ANNOAUTOSCALE", "4", 4, false };
            yield return new object[] { "WMFBKGND", "1", 1, true };
            yield return new object[] { "WMFFOREGND", "1", 1, true };
            yield return new object[] { "FIELDDISPLAY", "0", 0, true };
            yield return new object[] { "TILEMODE", "0", 0, true };
            // UCSMAN's three settings, undone by U in AutoCAD 2021 (probeB in ReviewU4ViewTests).
            yield return new object[] { "UCSSELECTMODE", "0", 0, true };
            yield return new object[] { "UCSVIEW", "0", 0, true };
            yield return new object[] { "UCSVP", "0", 0, true };
            yield return new object[] { "UCSFOLLOW", "1", 1, true };
            yield return new object[] { "CTAB", "Layout1", "Layout1", true };
            yield return new object[] { "LAYOUTREGENCTL", "0", 0, true };
            yield return new object[] { "TRIMMODE", "0", 0, true };
            yield return new object[] { "CHAMMODE", "1", 1, true };
            // Grips and CENTERMT (measured in AutoCAD 2021 accoreconsole: all undone by U with DBMOD=0).
            yield return new object[] { "GRIPBLOCK", "1", 1, true };
            yield return new object[] { "GRIPS", "0", 0, true };
            yield return new object[] { "GRIPOBJLIMIT", "25", 25, true };
            yield return new object[] { "GRIPSUBOBJMODE", "2", 2, true };
            yield return new object[] { "GRIPMULTIFUNCTIONAL", "2", 2, true };
            yield return new object[] { "GRIPSIZE", "10", 10, true };
            yield return new object[] { "GRIPCOLOR", "3", 3, true };
            yield return new object[] { "GRIPHOT", "1", 1, true };
            yield return new object[] { "GRIPHOVER", "5", 5, true };
            yield return new object[] { "GRIPCONTOUR", "7", 7, true };
            yield return new object[] { "GRIPDYNCOLOR", "30", 30, true };
            yield return new object[] { "GRIPTIPS", "0", 0, true };
            yield return new object[] { "CENTERMT", "1", 1, true };
        }

        [Theory]
        [MemberData(nameof(CoreVariables))]
        public void SetvarThenUndo_MatchesAutoCad2021_ForEveryCoreNonHeaderVariable(
            string name,
            string newText,
            object lispValue,
            bool undone
        )
        {
            Assert.NotNull(lispValue);
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);

            string before = variable.GetValue(session);
            Run(session, "SETVAR", name, newText);
            string after = variable.GetValue(session);
            Assert.NotEqual(before, after);

            if (undone)
            {
                Assert.True(document.CanUndo, name + " should record an undo step.");
                Run(session, "U");
                Assert.False(document.CanUndo, name + " should record exactly one undo step.");
                Assert.Equal(before, variable.GetValue(session));
                Assert.True(document.Redo());
                Assert.Equal(after, variable.GetValue(session));
            }
            else
            {
                // AutoCAD 2021 makes a step of the SETVAR whichever the variable, one of no edits where U does not take the value back.
                Assert.True(document.CanUndo && document.NextUndo.IsEmpty, name + " should record a step of no edits.");
                Assert.Equal(after, variable.GetValue(session));
                Run(session, "U");
                Assert.Equal(after, variable.GetValue(session));
            }
        }

        [Theory]
        [InlineData("PICKSTYLE", "0", true)]
        [InlineData("PICKADD", "0", true)]
        [InlineData("DIMLAYER", "\"0\"", true)]
        [InlineData("TEXTLAYER", "\"0\"", true)]
        [InlineData("CCONSTRAINTFORM", "1", true)]
        [InlineData("ERRNO", "7", false)]
        [InlineData("ANNOAUTOSCALE", "4", false)]
        [InlineData("CONSTRAINTSOLVEMODE", "0", false)]
        public void LispSetvarThenUndo_MatchesAutoCad2021(string name, string lispArg, bool undone)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadSystemVariable variable = session.Registry.FindVariable(name);
            string before = variable.GetValue(session);

            Run(session, "(setvar \"" + name + "\" " + lispArg + ")");
            string after = variable.GetValue(session);
            Assert.NotEqual(before, after);

            if (undone)
            {
                Assert.True(document.CanUndo);
                Run(session, "U");
                Assert.Equal(before, variable.GetValue(session));
            }
            else
            {
                Assert.False(document.CanUndo);
            }
        }

        [Fact]
        public void InMemoryVariable_UndoneAndRedoneThroughCompoundAndMultiStepEdits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.Equal(1, document.PickStyle);

            // Step 1: in-memory variable alone.
            Run(session, "PICKSTYLE", "0");
            Assert.Equal(0, document.PickStyle);

            // Step 2: LINE with transparent 'PICKADD 0 between segment 1 and segment 2 (joins LINE's undo step).
            Run(session, "LINE", P(0, 0), P(5, 0), "'PICKADD", "0", P(10, 0), Enter);
            Assert.Equal(0, document.PickAdd);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);

            // Undo Step 2 restores PICKADD (and removes LINE) while keeping PICKSTYLE 0.
            Assert.True(document.Undo());
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(2, document.PickAdd);
            Assert.Equal(0, document.PickStyle);

            // Redo Step 2 restores LINE and PICKADD 0.
            Assert.True(document.Redo());
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Equal(0, document.PickAdd);
            Assert.Equal(0, document.PickStyle);

            // Multi-step UNDO 2 restores both PICKADD and PICKSTYLE together.
            Run(session, "UNDO", "2");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(2, document.PickAdd);
            Assert.Equal(1, document.PickStyle);

            // Redoing both steps brings both variables and the LINE back.
            Assert.True(document.Redo());
            Assert.Equal(0, document.PickStyle);
            Assert.Equal(2, document.PickAdd);
            Assert.True(document.Redo());
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Equal(0, document.PickAdd);
            Assert.Equal(0, document.PickStyle);
        }

        [Fact]
        public void EveryNonHeaderWritableCoreVariable_IsCoveredByTheTable()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var covered = new HashSet<string>(
                CoreVariables().Select(r => (string)r[0]),
                System.StringComparer.OrdinalIgnoreCase
            );

            // Non-header variables that already use AlsoRecording on drawing-flagged definitions (PDFFRAME, PDFOSNAP, FRAME, UCSICON)
            // are tested separately; CVPORT needs two viewports and is tested right below. Every other writable IsInDrawing == false variable must be in CoreVariables.
            covered.Add("CVPORT");

            // RE-INIT always reads 0: setting it only reloads command aliases, so there is no value for an undo to give back.
            covered.Add("RE-INIT");
            string[] missing = session
                .Registry.Variables.Where(v => !v.IsReadOnly && !v.IsInDrawing && !covered.Contains(v.Name))
                .Select(v => v.Name)
                .ToArray();
            Assert.Empty(missing);
        }

        [Fact]
        public void Cvport_SetvarThenUndo_MatchesAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-VPORTS", "2", "V");
            int before = document.TiledViewports.Current.Id;
            int other = document.TiledViewports.Tiles.First(t => t.Id != before).Id;

            Run(session, "SETVAR", "CVPORT", other.ToString());
            Assert.Equal(other, document.TiledViewports.Current.Id);
            Assert.True(document.Undo());
            Assert.Equal(before, document.TiledViewports.Current.Id);
            Assert.True(document.Redo());
            Assert.Equal(other, document.TiledViewports.Current.Id);
        }

        [Fact]
        public void InMemoryVariableSteps_LeaveIsModifiedFalse_WhileHeaderVariablesStillMarkModified()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.False(document.IsModified);

            // Session/app variables via SETVAR stay undoable without marking the drawing modified (AutoCAD DBMOD = 0).
            Run(session, "SETVAR", "PICKSTYLE", "0");
            Assert.True(document.CanUndo);
            Assert.False(document.IsModified);

            Run(session, "SETVAR", "CMDECHO", "0");
            Assert.False(document.IsModified);

            Run(session, "SETVAR", "FILEDIA", "0");
            Assert.False(document.IsModified);

            // AutoLISP (setvar ...) leaves IsModified false too.
            Run(session, "(setvar \"CMDECHO\" 1)");
            Assert.False(document.IsModified);

            // Undoing and redoing in-memory variable steps leaves IsModified false.
            CadSystemVariable cmdecho = session.Registry.FindVariable("CMDECHO");
            Run(session, "U");
            Assert.False(document.IsModified);
            Assert.Equal("0", cmdecho.GetValue(session));

            Run(session, "U");
            Assert.False(document.IsModified);
            Run(session, "U");
            Assert.False(document.IsModified);
            Run(session, "U");
            Assert.False(document.IsModified);
            Assert.False(document.CanUndo);

            Assert.True(document.Redo());
            Assert.False(document.IsModified);

            // A drawing-stored header variable (LTSCALE) marks the drawing modified and stays modified after U (AutoCAD DBMOD = 4).
            Run(session, "SETVAR", "LTSCALE", "2");
            Assert.True(document.IsModified);
            Run(session, "U");
            Assert.True(document.IsModified);
        }

        [Fact]
        public void SavedDrawing_InMemoryVariableSetvarAndUndo_LeavesIsModifiedFalse()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "opencad2d-inmemory-save-" + Guid.NewGuid().ToString("N") + ".dxf"
            );

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Assert.True(document.IsModified);

                // Save, then SETVAR CMDECHO, then U: IsModified stays false throughout.
                document.SaveAs(path);
                Assert.False(document.IsModified);

                Run(session, "SETVAR", "CMDECHO", "0");
                Assert.False(document.IsModified);
                Assert.True(document.CanUndo);

                Run(session, "U");
                Assert.False(document.IsModified);
                Assert.Equal("1", session.Registry.FindVariable("CMDECHO").GetValue(session));

                // Saving after an in-memory step, undoing that step, and setting another in-memory variable still keeps IsModified false.
                Run(session, "SETVAR", "CMDECHO", "0");
                document.Save();
                Assert.False(document.IsModified);

                Run(session, "U");
                Assert.False(document.IsModified);

                Run(session, "SETVAR", "PICKSTYLE", "0");
                Assert.False(document.IsModified);

                // Undoing past the LINE that was saved still marks the drawing modified.
                Run(session, "U");
                Assert.False(document.IsModified);
                Run(session, "U");
                Assert.True(document.IsModified);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void DrawingStoredReplayVariable_MarksModified_WhileInGroupAndCommitted_AndReplaysOnUndoAndRedo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            bool flag = false;
            string text = "A";
            GeoPoint2 point = new GeoPoint2(1, 2);

            session.Registry.AddVariable(
                CadSystemVariable.Switch("TESTDRAWFLAG", () => flag, v => flag = v).KeptIn(CadVariableStorage.Drawing)
            );
            session.Registry.AddVariable(
                CadSystemVariable
                    .Text(
                        "TESTDRAWTEXT",
                        () => text,
                        v =>
                        {
                            text = v;
                            return true;
                        }
                    )
                    .KeptIn(CadVariableStorage.Drawing)
            );
            session.Registry.AddVariable(
                CadSystemVariable
                    .Point(
                        "TESTDRAWPT",
                        () => point,
                        v =>
                        {
                            point = v;
                            return true;
                        }
                    )
                    .KeptIn(CadVariableStorage.Drawing)
            );

            Assert.False(document.IsModified);

            // StoreMemory path (Switch): marks modified immediately and stays modified after U back to start (AutoCAD DBMOD).
            Run(session, "SETVAR", "TESTDRAWFLAG", "1");
            Assert.True(flag);
            Assert.True(document.IsModified);
            Run(session, "U");
            Assert.False(flag);
            Assert.True(document.IsModified);
            Assert.True(document.Redo());
            Assert.True(flag);
            Assert.True(document.IsModified);
            Run(session, "U");
            Assert.True(document.IsModified);

            // TakeBoolWithUndo path (Text): marks modified while inside an open group (HasDrawingRecord) and after commit.
            CadDocument textDoc = Blank();
            CadCommandSession textSession = Session(textDoc);
            textSession.Registry.AddVariable(
                CadSystemVariable
                    .Text(
                        "TESTDRAWTEXT",
                        () => text,
                        v =>
                        {
                            text = v;
                            return true;
                        }
                    )
                    .KeptIn(CadVariableStorage.Drawing)
            );
            textDoc.BeginGroup("GROUP");
            Run(textSession, "SETVAR", "TESTDRAWTEXT", "B");
            Assert.Equal("B", text);
            Assert.True(textDoc.IsModified);
            textDoc.EndGroup();
            Assert.True(textDoc.IsModified);
            Run(textSession, "U");
            Assert.Equal("A", text);
            Assert.True(textDoc.IsModified);

            // TakePointWithUndo path (Point): marks modified and replays.
            Run(session, "SETVAR", "TESTDRAWPT", "3,4");
            Assert.Equal(new GeoPoint2(3, 4), point);
            Assert.True(document.IsModified);
            Run(session, "U");
            Assert.Equal(new GeoPoint2(1, 2), point);
            Assert.True(document.IsModified);
        }
    }
}
