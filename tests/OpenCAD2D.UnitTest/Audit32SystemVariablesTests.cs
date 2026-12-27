using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit32 parity tests against AutoCAD 2021 for system variables: types, bounds, prompts, storage, and defaults.
    /// </summary>
    public sealed class Audit32SystemVariablesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "oc2d-a32var-" + Guid.NewGuid().ToString("N")
        );

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        private static CadCommandSession StartSession(CadDocument document = null)
        {
            CadCommandSession session = Session(document ?? Blank());
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static object LispGet(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).ValueForLisp(session);

        private static bool LispSet(CadCommandSession session, string name, object value) =>
            session.Registry.FindVariable(name).SetFromLisp(session, value);

        [Fact]
        public void H2_Cetransparency_IsIntegerInLispAndAcceptsNegativeCodesAndUnquotedPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            CadSystemVariable variable = session.Registry.FindVariable("CETRANSPARENCY");
            Assert.NotNull(variable);
            Assert.Equal(CadVariableKind.Integer, variable.Kind);
            Assert.Equal(-1, LispGet(session, "CETRANSPARENCY"));

            Run(session, "SETVAR", "CETRANSPARENCY");
            Assert.Equal("Enter new value for CETRANSPARENCY <ByLayer>:", session.PromptText);
            Run(session, "-2");
            Assert.False(session.IsRunning);
            Assert.Equal(-2, LispGet(session, "CETRANSPARENCY"));
            Assert.True(document.Database.Cetransparency.IsByBlock);

            Run(session, "SETVAR", "CETRANSPARENCY");
            Assert.Equal("Enter new value for CETRANSPARENCY <ByBlock>:", session.PromptText);
            Run(session, "-1");
            Assert.Equal(-1, LispGet(session, "CETRANSPARENCY"));
            Assert.True(document.Database.Cetransparency.IsByLayer);

            Run(session, "SETVAR", "CETRANSPARENCY", "91");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 90 or ByLayer/ByBlock.", session.History.Last());
            Run(session, "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 90 or ByLayer/ByBlock.", session.History.Last());
            Run(session, "50");
            Assert.False(session.IsRunning);
            Assert.Equal(50, LispGet(session, "CETRANSPARENCY"));

            // AutoLISP setvar takes integers (-2, -1, 0..90) and rejects strings or out-of-range numbers.
            Assert.True(LispSet(session, "CETRANSPARENCY", -2));
            Assert.Equal(-2, LispGet(session, "CETRANSPARENCY"));
            Assert.True(LispSet(session, "CETRANSPARENCY", 30));
            Assert.Equal(30, LispGet(session, "CETRANSPARENCY"));
            Assert.False(LispSet(session, "CETRANSPARENCY", "ByLayer"));
            Assert.False(LispSet(session, "CETRANSPARENCY", 91));
            Assert.False(LispSet(session, "CETRANSPARENCY", -3));
        }

        [Theory]
        [InlineData("DIMLAYER")]
        [InlineData("HPLAYER")]
        [InlineData("TEXTLAYER")]
        public void H3_LayerOverrideVariables_ReturnDotInLisp_PromptUseCurrent_AndPersistInDrawing(string name)
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, name + ".dxf");

            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            Assert.Equal(CadVariableStorage.Drawing, variable.Storage);

            // Unset: AutoLISP reads ".", while SETVAR prompts <"use current">.
            Assert.Equal(".", LispGet(session, name));
            Run(session, "SETVAR", name);
            Assert.Equal(
                "Enter new value for " + name + ", or . for use current <\"use current\">:",
                session.PromptText
            );
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal("0", LispGet(session, name));
            Assert.True(document.IsModified);

            // Persists across DXF save and reopen.
            document.SaveAs(path);
            CadDocument reopened = CadDocument.Open(path);
            CadCommandSession reopenedSession = StartSession(reopened);
            Assert.Equal("0", LispGet(reopenedSession, name));

            // Resetting with "." restores "." in LISP and <"use current"> in prompt.
            Run(reopenedSession, "SETVAR", name, ".");
            Assert.Equal(".", LispGet(reopenedSession, name));
            Run(reopenedSession, "SETVAR", name);
            Assert.Equal(
                "Enter new value for " + name + ", or . for use current <\"use current\">:",
                reopenedSession.PromptText
            );
            Run(reopenedSession, Esc);
        }

        [Fact]
        public void H3_HatchSettingsCloneAssignedToDocument_PersistsLayerIntoHplayer()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            CadHatchSettings copy = document.HatchSettings.Clone();
            copy.Layer = "0";
            document.HatchSettings = copy;

            Assert.Equal("0", document.HatchSettings.Layer);
            Assert.Equal("0", LispGet(session, "HPLAYER"));
        }

        [Fact]
        public void H4_Lispinit_IsWritableZeroOrOneAndUndone()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            CadSystemVariable variable = session.Registry.FindVariable("LISPINIT");
            Assert.NotNull(variable);
            Assert.False(variable.IsReadOnly);
            Assert.Equal(1, LispGet(session, "LISPINIT"));

            Run(session, "SETVAR", "LISPINIT");
            Assert.Equal("Enter new value for LISPINIT <1>:", session.PromptText);
            Run(session, "2");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal(0, LispGet(session, "LISPINIT"));
            Assert.False(document.IsModified);

            // AutoCAD 2021 undoes LISPINIT with U.
            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Equal(1, LispGet(session, "LISPINIT"));

            Assert.True(LispSet(session, "LISPINIT", 0));
            Assert.Equal(0, LispGet(session, "LISPINIT"));
            Assert.False(LispSet(session, "LISPINIT", 2));
        }

        [Fact]
        public void H5_Usrtimer_IsNotARegisteredSystemVariable()
        {
            CadCommandSession session = StartSession();

            Assert.Null(session.Registry.FindVariable("USRTIMER"));
            Run(session, "SETVAR", "USRTIMER");
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, line =>
                line.IndexOf("Unknown variable name", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }

        [Theory]
        [InlineData("CENTERMARKEXE", "ON")]
        [InlineData("LEGACYCODESEARCH", "OFF")]
        [InlineData("SHOWPAGESETUPFORNEWLAYOUTS", "OFF")]
        [InlineData("WMFBKGND", "OFF")]
        [InlineData("WMFFOREGND", "OFF")]
        public void H6_SwitchVariables_PromptOnOff_AcceptOnOff_AndRefuseWithSwitchMessage(
            string name,
            string defaultShown
        )
        {
            CadCommandSession session = StartSession();

            Run(session, "SETVAR", name);
            Assert.Equal("Enter new value for " + name + " <" + defaultShown + ">:", session.PromptText);
            Run(session, "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires 0 or 1 only, or option keyword.", session.History.Last());

            string flip = defaultShown == "ON" ? "OFF" : "ON";
            int expected = flip == "ON" ? 1 : 0;
            Run(session, flip);
            Assert.False(session.IsRunning);
            Assert.Equal(expected, LispGet(session, name));
        }

        [Fact]
        public void H7_Cecolor_ShowsAciDigitsFor1To7_AndAccepts0And256()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            Run(session, "SETVAR", "CECOLOR", "red");
            Assert.Equal("1", LispGet(session, "CECOLOR"));
            Assert.Equal("\"1\"", session.Registry.FindVariable("CECOLOR").GetValue(session));

            Run(session, "SETVAR", "CECOLOR", "white");
            Assert.Equal("7", LispGet(session, "CECOLOR"));

            Run(session, "SETVAR", "CECOLOR", "0");
            Assert.Equal("BYBLOCK", LispGet(session, "CECOLOR"));
            Assert.True(document.Database.Cecolor.IsByBlock);

            Run(session, "SETVAR", "CECOLOR", "256");
            Assert.Equal("BYLAYER", LispGet(session, "CECOLOR"));
            Assert.True(document.Database.Cecolor.IsByLayer);

            Assert.True(LispSet(session, "CECOLOR", "0"));
            Assert.Equal("BYBLOCK", LispGet(session, "CECOLOR"));
            Assert.True(LispSet(session, "CECOLOR", "256"));
            Assert.Equal("BYLAYER", LispGet(session, "CECOLOR"));

            Run(session, "SETVAR", "CECOLOR", "257");
            Assert.False(session.IsRunning);
            Assert.Contains("Cannot set CECOLOR to that value.", session.History);
        }

        [Theory]
        [InlineData("DIMRND", "-1")]
        [InlineData("DIMALTRND", "-1")]
        [InlineData("DIMALTF", "0")]
        [InlineData("DIMALTF", "-1")]
        [InlineData("DIMTFAC", "0")]
        [InlineData("DIMTFAC", "-1")]
        [InlineData("DIMTXT", "0")]
        [InlineData("DIMTXT", "-1")]
        [InlineData("DIMLFAC", "0")]
        public void H8_DimensionRealVariables_RefuseOutOfRangeValues(string name, string bad)
        {
            CadCommandSession session = StartSession();
            double before = (double)LispGet(session, name);

            Run(session, "SETVAR", name, bad);
            Assert.False(session.IsRunning);
            Assert.Contains("Cannot set " + name + " to that value.", session.History);
            Assert.Equal(before, (double)LispGet(session, name), 12);

            Assert.False(LispSet(session, name, double.Parse(bad, System.Globalization.CultureInfo.InvariantCulture)));
            Assert.Equal(before, (double)LispGet(session, name), 12);
        }

        [Fact]
        public void H8_Dimlfac_AcceptsNegativeValues()
        {
            CadCommandSession session = StartSession();

            Run(session, "SETVAR", "DIMLFAC", "-1");
            Assert.False(session.IsRunning);
            Assert.Equal(-1.0, (double)LispGet(session, "DIMLFAC"), 12);
        }

        [Fact]
        public void M1_CoreIntegerBounds_AcceptPickadd3AndParametercopymode4()
        {
            CadCommandSession session = StartSession();

            Run(session, "SETVAR", "PICKADD", "3");
            Assert.False(session.IsRunning);
            Assert.Equal(3, LispGet(session, "PICKADD"));

            Run(session, "SETVAR", "PARAMETERCOPYMODE", "4");
            Assert.False(session.IsRunning);
            Assert.Equal(4, LispGet(session, "PARAMETERCOPYMODE"));
        }

        [Fact]
        public void M2_CoreIntegerBounds_RefuseOutOfRangeValues()
        {
            CadCommandSession session = StartSession();

            Run(session, "SETVAR", "CONSTRAINTSOLVEMODE", "2");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, Esc);
            // AutoCAD 2021 (accoreconsole): (setvar "CONSTRAINTSOLVEMODE" 2) is taken and reads back 2.
            Assert.True(LispSet(session, "CONSTRAINTSOLVEMODE", 2));

            Run(session, "SETVAR", "CONSTRAINTBARMODE", "0");
            Assert.False(session.IsRunning);
            Assert.Contains("Requires an integer between 0 and 4095.", session.History);
            Assert.Contains("Cannot set CONSTRAINTBARMODE to that value.", session.History);
            Assert.False(LispSet(session, "CONSTRAINTBARMODE", 0));
            Assert.True(LispSet(session, "CONSTRAINTBARMODE", 1));

            Run(session, "SETVAR", "PDMODE", "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 100.", session.History.Last());
            Run(session, "101");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 100.", session.History.Last());
            Run(session, Esc);
            Assert.False(LispSet(session, "PDMODE", -1));
            Assert.False(LispSet(session, "PDMODE", 101));

            Run(session, "SETVAR", "ERRNO", "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 32767.", session.History.Last());
            Run(session, Esc);
            // AutoCAD 2021 (probe_errno.out.txt): SETVAR refuses negative ERRNO, while AutoLISP (setvar "ERRNO" -5) accepts short range.
            Assert.True(LispSet(session, "ERRNO", -5));
            Assert.Equal(-5, LispGet(session, "ERRNO"));
            Assert.False(LispSet(session, "ERRNO", 40000));

            Run(session, "SETVAR", "MENUECHO", "16");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 15.", session.History.Last());
            Run(session, Esc);
            Assert.False(LispSet(session, "MENUECHO", 16));
        }

        [Fact]
        public void M3_CenterVariables_MatchAutoCadPromptsValidationAndRepromptMessages()
        {
            CadCommandSession session = StartSession();

            // CENTERCROSSSIZE refuses 0 and 0x with "Invalid format" and re-prompts.
            Run(session, "SETVAR", "CENTERCROSSSIZE", "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid format", session.History.Last());
            Run(session, "0x");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid format", session.History.Last());
            Run(session, "2.5");
            Assert.False(session.IsRunning);
            Assert.Equal("2.5", LispGet(session, "CENTERCROSSSIZE"));
            Assert.False(LispSet(session, "CENTERCROSSSIZE", "0"));
            Assert.False(LispSet(session, "CENTERCROSSSIZE", "0x"));

            // CENTERCROSSGAP accepts 0 and 0x, refuses -1/abc with "Invalid format" and re-prompts.
            Run(session, "SETVAR", "CENTERCROSSGAP", "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid format", session.History.Last());
            Run(session, "0x");
            Assert.False(session.IsRunning);
            Assert.Equal("0x", LispGet(session, "CENTERCROSSGAP"));
            Run(session, "SETVAR", "CENTERCROSSGAP", "0");
            Assert.False(session.IsRunning);
            Assert.Equal("0", LispGet(session, "CENTERCROSSGAP"));

            // CENTERLTYPE prompts ", or . for use current", accepts ".", refuses unknown with "Invalid input for CENTERLTYPE" and re-prompts.
            Run(session, "SETVAR", "CENTERLTYPE");
            Assert.Equal("Enter new value for CENTERLTYPE, or . for use current <\"Center2\">:", session.PromptText);
            Run(session, "nosuchlt");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid input for CENTERLTYPE", session.History.Last());
            Run(session, ".");
            Assert.False(session.IsRunning);
            Assert.Equal(".", LispGet(session, "CENTERLTYPE"));

            // CENTERLTSCALE refuses <= 0 with "Invalid input for CENTERLTSCALE" and re-prompts.
            Run(session, "SETVAR", "CENTERLTSCALE", "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid input for CENTERLTSCALE", session.History.Last());
            Run(session, "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid input for CENTERLTSCALE", session.History.Last());
            Run(session, "2");
            Assert.False(session.IsRunning);
            Assert.Equal(2.0, (double)LispGet(session, "CENTERLTSCALE"), 12);

            // CENTERLAYER prompts ", or . for use current <\"use current\">:", reads "." in LISP, refuses bad/name and re-prompts.
            Assert.Equal(".", LispGet(session, "CENTERLAYER"));
            Run(session, "SETVAR", "CENTERLAYER");
            Assert.Equal(
                "Enter new value for CENTERLAYER, or . for use current <\"use current\">:",
                session.PromptText
            );
            Run(session, "bad/name");
            Assert.True(session.IsRunning);
            Assert.Equal("Cannot set CENTERLAYER to that value.", session.History.Last());
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal("0", LispGet(session, "CENTERLAYER"));
        }

        [Fact]
        public void M4_Templates_MatchAutoCadMetricAndImperialDefaults()
        {
            DxfDatabase metricDb = CadTemplate.CreateMetric();
            CadCommandSession metric = StartSession(CadDocument.From(metricDb, "metric.dxf"));
            Assert.Equal(2, LispGet(metric, "XCLIPFRAME"));
            Assert.Equal(3, LispGet(metric, "FRAME"));
            Assert.Equal(3.5, (double)LispGet(metric, "CENTEREXE"), 12);

            DxfDatabase imperialDb = CadTemplate.CreateImperial();
            CadCommandSession imperial = StartSession(CadDocument.From(imperialDb, "imperial.dxf"));
            Assert.Equal(2, LispGet(imperial, "XCLIPFRAME"));
            Assert.Equal(3, LispGet(imperial, "FRAME"));
            Assert.Equal(1.0, (double)LispGet(imperial, "CMLSCALE"), 12);
            Assert.Equal(0.1, (double)LispGet(imperial, "SKETCHINC"), 12);

            DxfViewportTableRecord active = imperialDb.ViewportTable["*Active"];
            Assert.Equal(0.5, active.SnapIncrements.X, 12);
            Assert.Equal(0.5, active.SnapIncrements.Y, 12);
            Assert.Equal(0.5, active.GridIncrements.X, 12);
            Assert.Equal(0.5, active.GridIncrements.Y, 12);
        }

        [Fact]
        public void M6_RealSignHandling_SketchincRevcloudAndTextsizeMatchAutoCad()
        {
            CadCommandSession session = StartSession();

            Run(session, "SETVAR", "SKETCHINC", "0");
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, (double)LispGet(session, "SKETCHINC"), 12);
            Run(session, "SETVAR", "SKETCHINC", "-1");
            Assert.False(session.IsRunning);
            Assert.Equal(-1.0, (double)LispGet(session, "SKETCHINC"), 12);
            Assert.True(LispSet(session, "SKETCHINC", 0.0));
            Assert.True(LispSet(session, "SKETCHINC", -2.5));
            Assert.Equal(-2.5, (double)LispGet(session, "SKETCHINC"), 12);

            Run(session, "SETVAR", "REVCLOUDAPPROXARCLEN", "-1");
            Assert.False(session.IsRunning);
            Assert.Equal(-1.0, (double)LispGet(session, "REVCLOUDAPPROXARCLEN"), 12);
            Assert.True(LispSet(session, "REVCLOUDAPPROXARCLEN", -3.0));
            Assert.Equal(-3.0, (double)LispGet(session, "REVCLOUDAPPROXARCLEN"), 12);

            Run(session, "SETVAR", "TEXTSIZE", "-3.5");
            Assert.False(session.IsRunning);
            Assert.Equal(3.5, (double)LispGet(session, "TEXTSIZE"), 12);
            Assert.True(LispSet(session, "TEXTSIZE", -4.25));
            Assert.Equal(4.25, (double)LispGet(session, "TEXTSIZE"), 12);

            Run(session, "SETVAR", "TEXTSIZE", "0");
            Assert.False(session.IsRunning);
            Assert.Contains("Cannot set TEXTSIZE to that value.", session.History);
            Assert.Equal(4.25, (double)LispGet(session, "TEXTSIZE"), 12);
            Assert.False(LispSet(session, "TEXTSIZE", 0.0));
        }

        [Fact]
        public void M7_ElevenDrawingVariables_ReportDrawingStorageAndPersistAcrossSaveAndReopen()
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, "m7-vars.dxf");

            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            string[] drawingVars =
            {
                "MIRRHATCH",
                "REVCLOUDAPPROXARCLEN",
                "TILEMODE",
                "CTAB",
                "DIMLAYER",
                "HPLAYER",
                "TEXTLAYER",
                "OLEFRAME",
                "PDFFRAME",
                "SKPOLY",
                "SKTOLERANCE",
            };

            foreach (string name in drawingVars)
            {
                CadSystemVariable v = session.Registry.FindVariable(name);
                Assert.NotNull(v);
                Assert.Equal(CadVariableStorage.Drawing, v.Storage);
            }

            Run(session, "SETVAR", "MIRRHATCH", "1");
            Run(session, "SETVAR", "REVCLOUDAPPROXARCLEN", "5");
            Run(session, "SETVAR", "OLEFRAME", "1");
            Run(session, "SETVAR", "PDFFRAME", "2");
            Run(session, "SETVAR", "SKPOLY", "2");
            Run(session, "SETVAR", "SKTOLERANCE", "0.25");

            document.SaveAs(path);
            CadDocument reopened = CadDocument.Open(path);
            CadCommandSession again = StartSession(reopened);

            Assert.Equal(1, LispGet(again, "MIRRHATCH"));
            Assert.Equal(5.0, (double)LispGet(again, "REVCLOUDAPPROXARCLEN"), 12);
            Assert.Equal(1, LispGet(again, "OLEFRAME"));
            Assert.Equal(2, LispGet(again, "PDFFRAME"));
            Assert.Equal(2, LispGet(again, "SKPOLY"));
            Assert.Equal(0.25, (double)LispGet(again, "SKTOLERANCE"), 12);
        }

        [Fact]
        public void M8_CoreRegistryVariables_ReportAppStorage()
        {
            CadCommandSession session = StartSession();

            string[] registryVars =
            {
                "ANNOAUTOSCALE",
                "ATTDIA",
                "ATTREQ",
                "BLIPMODE",
                "CCONSTRAINTFORM",
                "CMDDIA",
                "CONSTRAINTBARDISPLAY",
                "CONSTRAINTBARMODE",
                "CONSTRAINTINFER",
                "CONSTRAINTNAMEFORMAT",
                "CONSTRAINTSOLVEMODE",
                "COPYMODE",
                "DIMCONTINUEMODE",
                "DYNCONSTRAINTMODE",
                "FIELDDISPLAY",
                "FILEDIA",
                "HPASSOC",
                "HPDLGMODE",
                "HPGAPTOL",
                "HPORIGINMODE",
                "LWDEFAULT",
                "LWUNITS",
                "OBJECTISOLATIONMODE",
                "OLEHIDE",
                "OLEQUALITY",
                "PARAMETERCOPYMODE",
                "PARAMETERSSTATUS",
                "PDFOSNAP",
                "PDFSHX",
                "PEDITACCEPT",
                "PICKADD",
                "PICKAUTO",
                "PICKDRAG",
                "PICKFIRST",
                "PICKSTYLE",
                "PLINECONVERTMODE",
                "PLINETYPE",
                "REVCLOUDARCVARIANCE",
                "REVCLOUDCREATEMODE",
                "REVCLOUDGRIPS",
                "SELECTIONCYCLING",
                "SELECTSIMILARMODE",
                "SETBYLAYERMODE",
                "SHOWPAGESETUPFORNEWLAYOUTS",
                "TRIMEXTENDMODE",
                "UCSSELECTMODE",
                "XFADECTL",
            };

            foreach (string name in registryVars)
            {
                CadSystemVariable v = session.Registry.FindVariable(name);
                Assert.NotNull(v);
                Assert.Equal(CadVariableStorage.App, v.Storage);
            }

            // PDFOSNAP must not mark the drawing modified (DBMOD = 0 in AutoCAD 2021).
            Assert.False(session.Document.IsModified);
            Run(session, "SETVAR", "PDFOSNAP", "0");
            Assert.False(session.Document.IsModified);
        }

        [Fact]
        public void M9_PlanarPointVariables_Refuse3DPoints_While3DPointVariablesAcceptThem()
        {
            CadCommandSession session = StartSession();

            Run(session, "SETVAR", "LIMMIN", "1,2,3");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid 2D point.", session.History.Last());
            Run(session, "1,2");
            Assert.False(session.IsRunning);

            Run(session, "SETVAR", "LIMMAX", "10,20,30");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid 2D point.", session.History.Last());
            Run(session, "10,20");
            Assert.False(session.IsRunning);

            // 3D point variables still accept x,y,z.
            Run(session, "SETVAR", "INSBASE", "1,2,3");
            Assert.False(session.IsRunning);
            Run(session, "SETVAR", "LASTPOINT", "4,5,6");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void L3_Hpname_RefusesDotAndGradientNames()
        {
            CadCommandSession session = StartSession();
            string before = (string)LispGet(session, "HPNAME");

            Run(session, "SETVAR", "HPNAME", ".");
            Assert.False(session.IsRunning);
            Assert.Contains("Cannot set HPNAME to that value.", session.History);
            Assert.Equal(before, LispGet(session, "HPNAME"));
            Assert.False(LispSet(session, "HPNAME", "."));

            Run(session, "SETVAR", "HPNAME", "GR_LINEAR");
            Assert.False(session.IsRunning);
            Assert.Contains("Cannot set HPNAME to that value.", session.History);
            Assert.Equal(before, LispGet(session, "HPNAME"));
            Assert.False(LispSet(session, "HPNAME", "GR_LINEAR"));
        }

        [Fact]
        public void Round2_Hpname_AfterGradient_AgreesWithAutoCad_RoundTripsInLisp_AndUndoesCleanly()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            // Activate a gradient the same way GRADIENT does (with a non-default gradient name too).
            CadHatchSettings grad = document.HatchSettings.Clone();
            grad.Type = CadHatchType.Gradient;
            grad.GradientName = "GR_CYLIN";
            document.HatchSettings = grad;

            // AutoCAD 2021 (probe_r3_hpname.out.txt): HPNAME stays the pattern name after a gradient, never GR_*.
            string afterGrad = (string)LispGet(session, "HPNAME");
            Assert.Equal("ANSI31", afterGrad);
            Assert.Equal(CadHatchType.Gradient, document.HatchSettings.Type);

            // SETVAR HPNAME SOLID then U restores the whole hatch choice (Type == Gradient and GradientName).
            Run(session, "SETVAR", "HPNAME", "SOLID");
            Assert.Equal("SOLID", LispGet(session, "HPNAME"));
            Assert.Equal(CadHatchType.Solid, document.HatchSettings.Type);
            Run(session, "U");
            Assert.Equal("ANSI31", LispGet(session, "HPNAME"));
            Assert.Equal(CadHatchType.Gradient, document.HatchSettings.Type);
            Assert.Equal("GR_CYLIN", document.HatchSettings.GradientName);
            Run(session, "REDO");
            Assert.Equal("SOLID", LispGet(session, "HPNAME"));
            Assert.Equal(CadHatchType.Solid, document.HatchSettings.Type);

            // AutoCAD 2021 (probe_r3_hpname.out.txt): after SETVAR HPNAME SOLID then a gradient, HPNAME stays "SOLID".
            CadHatchSettings gradFromSolid = document.HatchSettings.Clone();
            gradFromSolid.Type = CadHatchType.Gradient;
            gradFromSolid.GradientName = "GR_SPHER";
            document.HatchSettings = gradFromSolid;
            Assert.Equal("SOLID", LispGet(session, "HPNAME"));
            Assert.Equal(CadHatchType.Gradient, document.HatchSettings.Type);
            Run(session, "SETVAR", "HPNAME", "ANSI37");
            Assert.Equal("ANSI37", LispGet(session, "HPNAME"));
            Assert.Equal(CadHatchType.Pattern, document.HatchSettings.Type);
            Run(session, "U");
            Assert.Equal("SOLID", LispGet(session, "HPNAME"));
            Assert.Equal(CadHatchType.Gradient, document.HatchSettings.Type);
            Assert.Equal("GR_SPHER", document.HatchSettings.GradientName);

            // AutoCAD 2021 (probe_r3_hpname.out.txt): after SETVAR HPNAME _USER then a gradient, HPNAME stays "_USER".
            Run(session, "SETVAR", "HPNAME", "_USER");
            CadHatchSettings gradFromUser = document.HatchSettings.Clone();
            gradFromUser.Type = CadHatchType.Gradient;
            document.HatchSettings = gradFromUser;
            Assert.Equal("_USER", LispGet(session, "HPNAME"));
            Assert.Equal(CadHatchType.Gradient, document.HatchSettings.Type);

            // AutoLISP save-and-restore round-trip succeeds (and U restores the gradient type).
            Assert.True(LispSet(session, "HPNAME", (string)LispGet(session, "HPNAME")));
            Assert.Equal(CadHatchType.UserDefined, document.HatchSettings.Type);
            Run(session, "U");
            Assert.Equal(CadHatchType.Gradient, document.HatchSettings.Type);
            Assert.Equal("_USER", LispGet(session, "HPNAME"));

            // GR_LINEAR remains refused.
            Assert.False(LispSet(session, "HPNAME", "GR_LINEAR"));
        }

        private CadDocument OpenDxfText(string fileName, string dxf)
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, fileName);
            File.WriteAllText(path, dxf);
            return CadDocument.Open(path);
        }

        // The drawing as its file is, a DXF of R12 left of R12: opened by CadDocument.Open it is brought to AutoCAD 2018, which
        // has the dictionary these cases are without.
        private CadDocument UnconvertedDxfText(string fileName, string dxf)
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, fileName);
            File.WriteAllText(path, dxf);
            return CadDocument.From(DxfDatabase.Open(path), fileName);
        }

        private CadDocument MinimalEntitiesOnlyDxf() =>
            UnconvertedDxfText("minimal.dxf", "0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n");

        private CadDocument MinimalR12Dxf() =>
            UnconvertedDxfText(
                "r12.dxf",
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
            );

        [Theory]
        [InlineData("HPLAYER", "0", ".")]
        [InlineData("DIMLAYER", "0", ".")]
        [InlineData("TEXTLAYER", "0", ".")]
        [InlineData("MIRRHATCH", "1", 0)]
        [InlineData("REVCLOUDAPPROXARCLEN", "5", 0.0)]
        [InlineData("SKTOLERANCE", "0.25", 0.5)]
        [InlineData("OLEFRAME", "1", 2)]
        [InlineData("PDFFRAME", "2", 1)]
        public void Round2_DrawingDictionaryVariables_UndoAndRedoOnDrawingsWithoutDictionary(
            string name,
            string typed,
            object expectedInitial
        )
        {
            foreach (CadDocument document in new[] { MinimalEntitiesOnlyDxf(), MinimalR12Dxf() })
            {
                CadCommandSession session = StartSession(document);
                Assert.False(CadCommands.CanWriteDictionaryVariable(document.Database));
                Assert.Equal(expectedInitial, LispGet(session, name));

                Run(session, "SETVAR", name, typed);
                Assert.False(session.IsRunning);
                Assert.NotEqual(expectedInitial, LispGet(session, name));
                object changed = LispGet(session, name);

                Run(session, "U");
                Assert.Equal(expectedInitial, LispGet(session, name));

                Run(session, "REDO");
                Assert.Equal(changed, LispGet(session, name));
            }
        }

        [Fact]
        public void Round2_M7_DrawingVariables_SurviveDwgSaveAndReopen_AndSkpolyOneBitLimitIsObserved()
        {
            Directory.CreateDirectory(_folder);
            string dwgPath = Path.Combine(_folder, "m7-vars.dwg");

            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            Run(session, "SETVAR", "DIMLAYER", "0");
            Run(session, "SETVAR", "HPLAYER", "0");
            Run(session, "SETVAR", "TEXTLAYER", "0");
            Run(session, "SETVAR", "MIRRHATCH", "1");
            Run(session, "SETVAR", "REVCLOUDAPPROXARCLEN", "5");
            Run(session, "SETVAR", "OLEFRAME", "1");
            Run(session, "SETVAR", "PDFFRAME", "2");
            Run(session, "SETVAR", "SKPOLY", "1");
            Run(session, "SETVAR", "SKTOLERANCE", "0.25");

            document.SaveAs(dwgPath);
            CadDocument reopened = CadDocument.Open(dwgPath);
            CadCommandSession again = StartSession(reopened);

            Assert.Equal("0", LispGet(again, "DIMLAYER"));
            Assert.Equal("0", LispGet(again, "HPLAYER"));
            Assert.Equal("0", LispGet(again, "TEXTLAYER"));
            Assert.Equal(1, LispGet(again, "MIRRHATCH"));
            Assert.Equal(5.0, (double)LispGet(again, "REVCLOUDAPPROXARCLEN"), 12);
            Assert.Equal(1, LispGet(again, "OLEFRAME"));
            Assert.Equal(2, LispGet(again, "PDFFRAME"));
            Assert.Equal(1, LispGet(again, "SKPOLY"));
            Assert.Equal(0.25, (double)LispGet(again, "SKTOLERANCE"), 12);
        }

        [Fact]
        public void Round3_ConstraintBarMode_LispSetZero_WritesRangeMessageMatchingAutoCad()
        {
            CadCommandSession session = StartSession();
            int before = session.History.Count;

            // AutoCAD 2021 (probe_edges.out.txt:268-271) writes the range message for (setvar "CONSTRAINTBARMODE" 0).
            Assert.False(LispSet(session, "CONSTRAINTBARMODE", 0));
            Assert.Equal(before + 1, session.History.Count);
            Assert.Equal("Requires an integer between 0 and 4095.", session.History.Last());
        }

        [Fact]
        public void Round3_ExportVariables_ReadStoredDictionaryValueOnAc1015DxfWithoutClassesSection()
        {
            string dxf =
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1015\n  9\n$HANDSEED\n  5\n100\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nOBJECTS\n"
                + "  0\nDICTIONARY\n  5\nC\n330\n0\n100\nAcDbDictionary\n281\n1\n  3\nAcDbVariableDictionary\n350\n50\n"
                + "  0\nDICTIONARY\n  5\n50\n330\nC\n100\nAcDbDictionary\n281\n1\n  3\nEXPORTMODELSPACE\n350\n51\n  3\nEXPORTPAPERSPACE\n350\n52\n"
                + "  0\nDICTIONARYVAR\n  5\n51\n330\n50\n100\nDictionaryVariables\n280\n0\n  1\n1\n"
                + "  0\nDICTIONARYVAR\n  5\n52\n330\n50\n100\nDictionaryVariables\n280\n0\n  1\n1\n"
                + "  0\nENDSEC\n  0\nEOF\n";

            CadDocument document = OpenDxfText("ac1015-no-classes.dxf", dxf);
            CadCommandSession session = StartSession(document);

            Assert.False(CadCommands.CanWriteDictionaryVariable(document.Database));
            Assert.Equal(1, LispGet(session, "EXPORTMODELSPACE"));
            Assert.Equal(1, LispGet(session, "EXPORTPAPERSPACE"));

            // -EXPORT default plot area follows EXPORTMODELSPACE = 1 (Extents), not Display.
            Run(session, "-EXPORT", "Pdf");
            Assert.True(session.IsRunning);
            Assert.Contains("<Extents>", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void Merge_SetvarOnAc1015DxfWithoutClassesSection_TakesEffectEvenWhenTheDrawingStoresAValue()
        {
            // A drawing that cannot write DICTIONARYVAR keeps MIRRHATCH and HPLAYER in memory: a stored value must not
            // hide what SETVAR sets afterwards (only EXPORTMODELSPACE and EXPORTPAPERSPACE read the stored value).
            string dxf =
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1015\n  9\n$HANDSEED\n  5\n100\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nTABLES\n  0\nTABLE\n  2\nLAYER\n 70\n2\n  0\nLAYER\n  2\n0\n 70\n0\n 62\n7\n  6\nCONTINUOUS\n"
                + "  0\nLAYER\n  2\nHL\n 70\n0\n 62\n7\n  6\nCONTINUOUS\n  0\nENDTAB\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nOBJECTS\n"
                + "  0\nDICTIONARY\n  5\nC\n330\n0\n100\nAcDbDictionary\n281\n1\n  3\nAcDbVariableDictionary\n350\n50\n"
                + "  0\nDICTIONARY\n  5\n50\n330\nC\n100\nAcDbDictionary\n281\n1\n  3\nMIRRHATCH\n350\n51\n  3\nHPLAYER\n350\n52\n"
                + "  0\nDICTIONARYVAR\n  5\n51\n330\n50\n100\nDictionaryVariables\n280\n0\n  1\n0\n"
                + "  0\nDICTIONARYVAR\n  5\n52\n330\n50\n100\nDictionaryVariables\n280\n0\n  1\n.\n"
                + "  0\nENDSEC\n  0\nEOF\n";

            CadDocument document = OpenDxfText("ac1015-no-classes-set.dxf", dxf);
            CadCommandSession session = StartSession(document);

            Assert.False(CadCommands.CanWriteDictionaryVariable(document.Database));
            Run(session, "SETVAR", "MIRRHATCH", "1");
            Assert.Equal(1, LispGet(session, "MIRRHATCH"));
            Run(session, "SETVAR", "HPLAYER", "HL");
            Assert.Equal("HL", LispGet(session, "HPLAYER"));
        }

        [Fact]
        public void Round2_HatchLayer_WritesHplayerInsideUndoStep_AndHatchEditLayerLeavesHplayerUnchanged()
        {
            // -HATCH LAyer writes HPLAYER inside an undoable step and marks the drawing modified.
            CadDocument doc1 = Blank();
            doc1.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "HL", ColorIndex = 7 });
            CadCommandSession s1 = StartSession(doc1);
            Assert.False(doc1.IsModified);

            Run(s1, "-HATCH", "LA", "HL", Enter);
            Assert.Equal("HL", LispGet(s1, "HPLAYER"));
            Assert.True(doc1.IsModified);
            Assert.True(doc1.CanUndo);

            Run(s1, "U");
            Assert.Equal(".", LispGet(s1, "HPLAYER"));

            // On an R12 DXF with a layer table and no variable dictionary, -HATCH LAyer uses StoreMemory (undoable, leaves drawing clean).
            CadDocument r12 = UnconvertedDxfText(
                "r12-layer.dxf",
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n"
                    + "0\nSECTION\n2\nTABLES\n"
                    + "0\nTABLE\n2\nLTYPE\n70\n1\n0\nLTYPE\n2\nCONTINUOUS\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0.0\n0\nENDTAB\n"
                    + "0\nTABLE\n2\nLAYER\n70\n2\n"
                    + "0\nLAYER\n2\n0\n70\n0\n62\n7\n6\nCONTINUOUS\n"
                    + "0\nLAYER\n2\nHL\n70\n0\n62\n7\n6\nCONTINUOUS\n"
                    + "0\nENDTAB\n0\nENDSEC\n"
                    + "0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
            );
            Assert.False(CadCommands.CanWriteDictionaryVariable(r12.Database));
            CadCommandSession sr = StartSession(r12);
            Run(sr, "-HATCH", "LA", "HL", Enter);
            Assert.Equal("HL", LispGet(sr, "HPLAYER"));
            Assert.False(r12.IsModified);
            Assert.True(r12.CanUndo);
            Run(sr, "U");
            Assert.Equal(".", LispGet(sr, "HPLAYER"));
            Run(sr, "REDO");
            Assert.Equal("HL", LispGet(sr, "HPLAYER"));

            // -HATCHEDIT LAyer changes only the hatch and does not touch HPLAYER or add a DICTIONARYVAR.
            Directory.CreateDirectory(_folder);
            string beforePath = Path.Combine(_folder, "hatchedit-before.dxf");
            string afterPath = Path.Combine(_folder, "hatchedit-after.dxf");
            CadDocument doc2 = Blank();
            doc2.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "HL", ColorIndex = 7 });
            CadCommandSession s2 = StartSession(doc2);
            Run(s2, "RECTANG", "0,0", "10,10");
            Run(s2, "-HATCH", "5,5", Enter);
            doc2.SaveAs(beforePath);
            Assert.DoesNotContain("HPLAYER", File.ReadAllText(beforePath));

            DxfHatch hatch = doc2.Database.ModelSpace.OfType<DxfHatch>().Single();
            Run(s2, "-HATCHEDIT", "L", "LA", "HL");
            Assert.Equal("HL", hatch.Layer);
            Assert.Equal(".", LispGet(s2, "HPLAYER"));
            doc2.SaveAs(afterPath);
            Assert.DoesNotContain("HPLAYER", File.ReadAllText(afterPath));
        }
    }
}
