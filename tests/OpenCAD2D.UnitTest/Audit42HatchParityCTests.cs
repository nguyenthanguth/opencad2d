using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests against AutoCAD 2021 for audit42 package hat42c: AREA on hatches, hatch/gradient system variables,
    /// HPNAME parsing, -HATCHEDIT prompts, LIST on hatches, HATCH from AutoLISP, GRADIENT prompt, and EXPLODE messages.
    /// </summary>
    public class Audit42HatchParityCTests
    {
        private static CadDocument Blank() => CadDocument.From(new DxfDatabase("AC1027"), "hat42c.dxf");

        private static CadCommandSession StartSession(CadDocument document = null)
        {
            CadCommandSession session = Session(document ?? Blank());
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static object LispGet(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).ValueForLisp(session);

        #region Row 3: AREA on hatches

        [Theory]
        [InlineData(0, "Area = 7300.0000, Perimeter = 760.0000", 7300.0, 760.0)]
        [InlineData(1, "Area = 6400.0000, Perimeter = 640.0000", 6400.0, 640.0)]
        [InlineData(2, "Area = 10000.0000, Perimeter = 400.0000", 10000.0, 400.0)]
        public void Row03_AreaObjectOnHatch_RespectsIslandStyle_AndSetsVariables(
            int islandStyle,
            string expectedLine,
            double expectedArea,
            double expectedPerimeter
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "100,100");
            Run(session, "RECTANG", "20,20", "80,80");
            Run(session, "RECTANG", "35,35", "65,65");
            Run(session, "SETVAR", "HPISLANDDETECTION", islandStyle.ToString());
            Run(session, "-HATCH", "10,10", Enter);

            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Run(session, "AREA", "O", new[] { hatch.Handle });

            Assert.False(session.IsRunning);
            Assert.Equal(expectedLine, session.History.Last());
            Assert.Equal(expectedArea, (double)LispGet(session, "AREA"), 4);
            Assert.Equal(expectedPerimeter, (double)LispGet(session, "PERIMETER"), 4);
        }

        [Fact]
        public void Row03_AreaObjectOnCircleHatch_AndAddSubtractModes_MatchAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "CIRCLE", "50,50", "20");
            Run(session, "RECTANG", "0,0", "10,10");
            Run(session, "-HATCH", "50,50", Enter);
            DxfHatch circleHatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Run(session, "-HATCH", "5,5", Enter);
            DxfHatch squareHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();

            // AutoCAD 2021 reports "Perimeter" (not "Circumference") even when the hatch boundary is a circle.
            Run(session, "AREA", "O", new[] { circleHatch.Handle });
            Assert.Equal("Area = 1256.6371, Perimeter = 125.6637", session.History.Last());

            // Add and subtract modes accept hatches and update Total area + AREA sysvar.
            Run(
                session,
                "AREA",
                "A",
                "O",
                new[] { circleHatch.Handle },
                Enter,
                "S",
                "O",
                new[] { squareHatch.Handle },
                Enter,
                Enter
            );
            Assert.False(session.IsRunning);
            Assert.Contains("Total area = 1156.6371", session.History);
            Assert.Equal(Math.PI * 400.0 - 100.0, (double)LispGet(session, "AREA"), 4);
        }

        #endregion

        #region Row 8: Missing hatch and gradient system variables

        private static bool LispSet(CadCommandSession session, string name, object value) =>
            session.Registry.FindVariable(name).SetFromLisp(session, value);

        [Fact]
        public void Row08_AllSixteenHatchAndGradientVariables_AreRegisteredWithAutoCadDefaultsAndBounds()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            string[] names =
            {
                "HPSPACE",
                "HPORIGIN",
                "HPSEPARATE",
                "HPDRAWORDER",
                "HPTRANSPARENCY",
                "HPBACKGROUNDCOLOR",
                "HPANNOTATIVE",
                "HPCOLOR",
                "HPISLANDDETECTIONMODE",
                "GFANG",
                "GFCLR1",
                "GFCLR2",
                "GFCLRLUM",
                "GFCLRSTATE",
                "GFNAME",
                "GFSHIFT",
            };

            foreach (string name in names)
            {
                Assert.NotNull(session.Registry.FindVariable(name));
            }

            // Defaults
            Assert.Equal(1.0, (double)LispGet(session, "HPSPACE"), 9);
            Assert.Equal(new[] { 0.0, 0.0 }, (double[])LispGet(session, "HPORIGIN"));
            Assert.Equal(0, LispGet(session, "HPSEPARATE"));
            Assert.Equal(3, LispGet(session, "HPDRAWORDER"));
            Assert.Equal(".", LispGet(session, "HPTRANSPARENCY"));
            Assert.Equal(".", LispGet(session, "HPBACKGROUNDCOLOR"));
            Assert.Equal(0, LispGet(session, "HPANNOTATIVE"));
            Assert.Equal(".", LispGet(session, "HPCOLOR"));
            Assert.Equal(1, LispGet(session, "HPISLANDDETECTIONMODE"));
            Assert.Equal(0.0, (double)LispGet(session, "GFANG"), 9);
            Assert.Equal(1.0, (double)LispGet(session, "GFCLRLUM"), 9);
            Assert.Equal(0, LispGet(session, "GFCLRSTATE"));
            Assert.Equal(1, LispGet(session, "GFNAME"));
            Assert.Equal(0, LispGet(session, "GFSHIFT"));

            // HPSPACE > 0
            Assert.False(LispSet(session, "HPSPACE", 0.0));
            Assert.False(LispSet(session, "HPSPACE", -1.0));
            Assert.True(LispSet(session, "HPSPACE", 2.5));
            Assert.Equal(2.5, document.HatchSettings.Spacing, 9);

            // HPORIGIN (2D point)
            Assert.True(LispSet(session, "HPORIGIN", new[] { 10.0, 20.0 }));
            Assert.Equal(new[] { 10.0, 20.0 }, (double[])LispGet(session, "HPORIGIN"));
            Assert.Equal(10.0, document.HatchSettings.OriginX, 9);
            Assert.Equal(20.0, document.HatchSettings.OriginY, 9);

            // HPSEPARATE (0..1), HPDRAWORDER (0..4), HPISLANDDETECTIONMODE (0..1), HPANNOTATIVE (0..1)
            Assert.False(LispSet(session, "HPSEPARATE", 2));
            Assert.True(LispSet(session, "HPSEPARATE", 1));
            Assert.Equal(1, LispGet(session, "HPSEPARATE"));

            Assert.False(LispSet(session, "HPDRAWORDER", 5));
            Assert.True(LispSet(session, "HPDRAWORDER", 1));
            Assert.Equal(1, LispGet(session, "HPDRAWORDER"));

            Assert.False(LispSet(session, "HPISLANDDETECTIONMODE", 2));
            Assert.True(LispSet(session, "HPISLANDDETECTIONMODE", 0));
            Assert.Equal(0, LispGet(session, "HPISLANDDETECTIONMODE"));

            Assert.True(LispSet(session, "HPANNOTATIVE", 1));
            Assert.True(document.HatchSettings.Annotative);

            // HPTRANSPARENCY
            Assert.False(LispSet(session, "HPTRANSPARENCY", "91"));
            Assert.False(LispSet(session, "HPTRANSPARENCY", "use current"));
            Assert.True(LispSet(session, "HPTRANSPARENCY", "ByLayer"));
            Assert.Equal("ByLayer", LispGet(session, "HPTRANSPARENCY"));
            Assert.True(LispSet(session, "HPTRANSPARENCY", "50"));
            Assert.Equal("50", LispGet(session, "HPTRANSPARENCY"));
            Assert.True(LispSet(session, "HPTRANSPARENCY", "."));
            Assert.Equal(".", LispGet(session, "HPTRANSPARENCY"));
            Assert.Null(document.HatchSettings.Transparency);

            // HPBACKGROUNDCOLOR (rejects ByLayer/None, accepts ACI/name/RGB:/.)
            Assert.False(LispSet(session, "HPBACKGROUNDCOLOR", "ByLayer"));
            Assert.False(LispSet(session, "HPBACKGROUNDCOLOR", "None"));
            Assert.True(LispSet(session, "HPBACKGROUNDCOLOR", "red"));
            Assert.Equal("1", LispGet(session, "HPBACKGROUNDCOLOR"));
            Assert.True(LispSet(session, "HPBACKGROUNDCOLOR", "RGB:255,10,20"));
            Assert.Equal("RGB:255,10,20", LispGet(session, "HPBACKGROUNDCOLOR"));
            Assert.True(LispSet(session, "HPBACKGROUNDCOLOR", "."));
            Assert.Equal(".", LispGet(session, "HPBACKGROUNDCOLOR"));

            // HPCOLOR (accepts ByLayer/256/ByBlock/0/ACI/name/RGB:/.)
            Assert.False(LispSet(session, "HPCOLOR", "use current"));
            Assert.True(LispSet(session, "HPCOLOR", "256"));
            Assert.Equal("BYLAYER", LispGet(session, "HPCOLOR"));
            Assert.True(LispSet(session, "HPCOLOR", "red"));
            Assert.Equal("1", LispGet(session, "HPCOLOR"));
            Assert.True(LispSet(session, "HPCOLOR", "RGB:10,20,30"));
            Assert.Equal("RGB:10,20,30", LispGet(session, "HPCOLOR"));
            Assert.True(LispSet(session, "HPCOLOR", "."));
            Assert.Equal(".", LispGet(session, "HPCOLOR"));

            // Gradient variables: GFANG, GFCLR1, GFCLR2, GFCLRLUM, GFCLRSTATE, GFNAME (AutoCAD 1..9 order), GFSHIFT
            Assert.True(LispSet(session, "GFANG", Math.PI / 2.0));
            Assert.Equal(Math.PI / 2.0, (double)LispGet(session, "GFANG"), 6);

            Assert.False(LispSet(session, "GFCLR1", "ByLayer"));
            Assert.True(LispSet(session, "GFCLR1", "red"));
            Assert.Equal("1", LispGet(session, "GFCLR1"));
            Assert.True(LispSet(session, "GFCLR1", "RGB:001,002,003"));
            Assert.Equal("RGB:1,2,3", LispGet(session, "GFCLR1"));

            Assert.True(LispSet(session, "GFCLR2", "2"));
            Assert.Equal("2", LispGet(session, "GFCLR2"));

            Assert.False(LispSet(session, "GFCLRLUM", -0.1));
            Assert.False(LispSet(session, "GFCLRLUM", 1.1));
            Assert.True(LispSet(session, "GFCLRLUM", 0.5));
            Assert.Equal(0.5, document.HatchSettings.GradientTint, 9);

            Assert.False(LispSet(session, "GFCLRSTATE", 2));
            Assert.True(LispSet(session, "GFCLRSTATE", 1));
            Assert.True(document.HatchSettings.GradientOneColor);

            Assert.False(LispSet(session, "GFNAME", 0));
            Assert.False(LispSet(session, "GFNAME", 10));
            string[] expectedGradientOrder =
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
            for (int i = 1; i <= 9; i++)
            {
                Assert.True(LispSet(session, "GFNAME", i));
                Assert.Equal(i, LispGet(session, "GFNAME"));
                Assert.Equal(expectedGradientOrder[i - 1], document.HatchSettings.GradientName);
            }

            Assert.False(LispSet(session, "GFSHIFT", 2));
            Assert.True(LispSet(session, "GFSHIFT", 1));
            Assert.False(document.HatchSettings.GradientCentered);
        }

        [Fact]
        public void Row08_Gfang_IsIndependentOfHpang_AndEachDrivesItsOwnFillCommand()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "40,30");

            Assert.Equal(0.0, (double)LispGet(session, "HPANG"), 9);
            Assert.Equal(0.0, (double)LispGet(session, "GFANG"), 9);

            // Setting GFANG must not mutate HPANG.
            Assert.True(LispSet(session, "GFANG", Math.PI / 6.0));
            Assert.Equal(Math.PI / 6.0, (double)LispGet(session, "GFANG"), 9);
            Assert.Equal(0.0, (double)LispGet(session, "HPANG"), 9);

            // Setting HPANG must not mutate GFANG.
            Assert.True(LispSet(session, "HPANG", Math.PI / 4.0));
            Assert.Equal(Math.PI / 4.0, (double)LispGet(session, "HPANG"), 9);
            Assert.Equal(Math.PI / 6.0, (double)LispGet(session, "GFANG"), 9);

            // HATCH uses HPANG while GRADIENT uses GFANG.
            Run(session, "-HATCH", "20,15", Enter);
            DxfHatch patternHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.False(patternHatch.IsGradient);
            Assert.Equal(Math.PI / 4.0, patternHatch.PatternAngle, 6);

            Run(session, "GRADIENT", "20,15", Enter);
            DxfHatch gradientHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.True(gradientHatch.IsGradient);
            Assert.Equal(Math.PI / 6.0, gradientHatch.GradientAngle, 6);
            Assert.Equal(Math.PI / 4.0, (double)LispGet(session, "HPANG"), 9);
            Assert.Equal(Math.PI / 6.0, (double)LispGet(session, "GFANG"), 9);

            // CadHatchSettings.Angle stays the pattern angle regardless of Type, and GradientAngle is its own property.
            var initializerCheck = new CadHatchSettings { Angle = 30.0, Type = CadHatchType.Gradient };
            Assert.Equal(30.0, initializerCheck.Angle, 9);
            Assert.Equal(0.0, initializerCheck.GradientAngle, 9);

            CadHatchSettings readGradient = CadHatchSettings.Of(gradientHatch);
            Assert.Equal(30.0, readGradient.GradientAngle, 6);
            Assert.Equal(0.0, readGradient.Angle, 9);
        }

        #endregion

        #region Row 15: HPNAME parsing and -HATCH Properties style suffixes

        [Fact]
        public void Row15_Hpname_AcceptsUnderscoreU_StyleSuffixes_AndCustomPatOnSupportPath()
        {
            string tempDir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "opencad2d-hat42c-pat-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(tempDir);

            try
            {
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(tempDir, "MYCUSTOM.pat"),
                    "*MYCUSTOM, Custom pattern\n0, 0,0, 0,10\n"
                );
                CadDocument document = Blank();
                document.SupportFolders = new[] { tempDir };
                CadCommandSession session = StartSession(document);

                // _U accepted for user-defined
                Assert.True(LispSet(session, "HPNAME", "_U"));
                Assert.Equal(CadHatchType.UserDefined, document.HatchSettings.Type);

                // Style suffixes ,I / ,N / ,O update HPISLANDDETECTION and undo cleanly
                Assert.True(LispSet(session, "HPNAME", "ANSI31,I"));
                Assert.Equal("ANSI31", LispGet(session, "HPNAME"));
                Assert.Equal(2, LispGet(session, "HPISLANDDETECTION"));

                Assert.True(LispSet(session, "HPNAME", "ANSI31,N"));
                Assert.Equal(0, LispGet(session, "HPISLANDDETECTION"));

                Assert.True(LispSet(session, "HPNAME", "ANSI31,O"));
                Assert.Equal(1, LispGet(session, "HPISLANDDETECTION"));

                // Invalid suffix refused without mutating state
                Assert.False(LispSet(session, "HPNAME", "ANSI31,X"));
                Assert.Equal("ANSI31", LispGet(session, "HPNAME"));
                Assert.Equal(1, LispGet(session, "HPISLANDDETECTION"));

                // _U,I and SOLID,N
                Assert.True(LispSet(session, "HPNAME", "_U,I"));
                Assert.Equal(CadHatchType.UserDefined, document.HatchSettings.Type);
                Assert.Equal(2, LispGet(session, "HPISLANDDETECTION"));

                Assert.True(LispSet(session, "HPNAME", "SOLID,N"));
                Assert.Equal(CadHatchType.Solid, document.HatchSettings.Type);
                Assert.Equal(0, LispGet(session, "HPISLANDDETECTION"));

                // Custom .pat on support path (with and without suffix)
                Assert.True(LispSet(session, "HPNAME", "MYCUSTOM,I"));
                Assert.Equal("MYCUSTOM", LispGet(session, "HPNAME"));
                Assert.Equal(2, LispGet(session, "HPISLANDDETECTION"));

                // Undo restores both pattern and island style
                Run(session, "U");
                Assert.Equal("SOLID", LispGet(session, "HPNAME"));
                Assert.Equal(0, LispGet(session, "HPISLANDDETECTION"));

                // Gradient names remain refused
                Assert.False(LispSet(session, "HPNAME", "GR_LINEAR"));
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }
        }

        [Fact]
        public void Row15_HatchPropertiesTyped_AcceptsStyleSuffix_AndRefusesBadStyleSuffix()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "100,100");
            Run(session, "RECTANG", "30,30", "70,70");

            // -HATCH -> Properties -> ANSI31,I sets Ignore style (75 = 2) and HPISLANDDETECTION = 2
            Run(session, "-HATCH", "P", "ANSI31,I", "1", "0", "10,10", Enter);
            Assert.False(session.IsRunning);
            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Assert.Equal(DxfHatchStyle.Ignore, hatch.HatchStyle);
            Assert.Equal(2, LispGet(session, "HPISLANDDETECTION"));

            // Invalid style suffix writes AutoCAD's Improper hatch style message and reprompts
            Run(session, "-HATCH", "P", "ANSI31,X");
            Assert.Contains("Improper hatch style.  Must be:", session.History);
            Assert.Equal("Enter a pattern name or [?/Solid/User defined/Gradient] <ANSI31>:", session.PromptText);
            Run(session, Esc);
        }

        #endregion

        #region Row 9: -HATCHEDIT single-pick selection and Origin prompts

        [Fact]
        public void Row09_HatchEditTyped_SingleSelectsHatch_AndWorksFromAutoLispWithoutExtraEnter()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "100,100");
            Run(session, "-HATCH", "50,50", Enter);
            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();

            Run(session, "-HATCHEDIT");
            Assert.Equal("Select hatch object:", session.PromptText);
            session.FeedSelection(new[] { hatch.Handle });
            Assert.StartsWith("Enter hatch option [", session.PromptText, StringComparison.Ordinal);
            Run(session, Esc);

            // AutoLISP (command "_.-HATCHEDIT" h "_DI") finishes without an extra Enter after entity pick
            Run(session, "(command \"_.-HATCHEDIT\" (entlast) \"_DI\")");
            Assert.False(session.IsRunning);
            Assert.False(hatch.Associative);
            Assert.Contains("Hatch boundary associativity removed.", session.History);
        }

        [Fact]
        public void Row09_HatchEditTyped_OriginPrompts_AndStoreAsDefaultOrigin_MatchAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "100,100");
            Run(session, "-HATCH", "50,50", Enter);
            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();

            // Set new origin -> Store as default origin? Yes -> updates HPORIGIN
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "O");
            Assert.Equal(
                "[Use current origin/Set new origin/Default to boundary extents] <Use current origin>:",
                session.PromptText
            );
            Run(session, "S");
            Assert.Equal("Select point:", session.PromptText);
            Run(session, "15,25");
            Assert.Equal("Store as default origin? [Yes/No] <N>:", session.PromptText);
            Run(session, "Y");

            Assert.False(session.IsRunning);
            Assert.Equal(15.0, CadHatchOrigin.Of(hatch).X, 6);
            Assert.Equal(25.0, CadHatchOrigin.Of(hatch).Y, 6);
            Assert.Equal(new[] { 15.0, 25.0 }, (double[])LispGet(session, "HPORIGIN"));
            Assert.Equal(0, LispGet(session, "HPORIGINMODE"));

            // Default to boundary extents -> Center -> Store as default origin? Yes -> HPORIGIN=(50,50), preserves HPORIGINMODE=1 (AutoCAD 2021)
            Assert.True(LispSet(session, "HPORIGINMODE", 1));
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "O", "D");
            Assert.Equal("[bottom Left/bottom Right/top rIght/top lEft/Center] <bottom Left>:", session.PromptText);
            Run(session, "C");
            Assert.Equal("Store as default origin? [Yes/No] <Y>:", session.PromptText);
            Run(session, "Y");

            Assert.False(session.IsRunning);
            Assert.Equal(50.0, CadHatchOrigin.Of(hatch).X, 6);
            Assert.Equal(50.0, CadHatchOrigin.Of(hatch).Y, 6);
            Assert.Equal(new[] { 50.0, 50.0 }, (double[])LispGet(session, "HPORIGIN"));
            Assert.Equal(1, LispGet(session, "HPORIGINMODE"));

            // Set new origin -> Store as default origin? No -> keeps HPORIGIN unchanged
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "O", "S", "12,34", "N");
            Assert.False(session.IsRunning);
            Assert.Equal(12.0, CadHatchOrigin.Of(hatch).X, 6);
            Assert.Equal(34.0, CadHatchOrigin.Of(hatch).Y, 6);
            Assert.Equal(new[] { 50.0, 50.0 }, (double[])LispGet(session, "HPORIGIN"));

            // Use current origin exits immediately without asking Store as default origin?
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "O", "U");
            Assert.False(session.IsRunning);
        }

        #endregion

        #region Row 18: LIST on hatches

        [Fact]
        public void Row18_ListOnPatternSolidUserAndGradientHatches_MatchesAutoCad2021Format()
        {
            CadDocument document = Blank();
            document.Database.Auprec = 0;
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "40,30");

            // 1. Pattern hatch: ANSI31, scale 2, angle 30, origin (10,5), associative
            Run(session, "SETVAR", "HPORIGIN", "10,5");
            Run(session, "-HATCH", "P", "ANSI31", "2", "30", "20,15", Enter);
            DxfHatch patternHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();

            Run(session, "LIST", new[] { patternHatch.Handle }, Enter);
            Assert.Contains("                 Hatch pattern ANSI31", session.History);
            Assert.Contains("                 Annotative: No", session.History);
            Assert.Contains("                 Hatch scale    2.0000", session.History);
            Assert.Contains("                 Hatch angle     30", session.History);
            Assert.Contains("                 Associative", session.History);
            Assert.Contains("                 Area      1200.0000", session.History);
            Assert.Contains("                 Origin    X=  10.0000  Y=   5.0000  Z=   0.0000", session.History);

            // Non-associative pattern hatch reports "Not associative"
            Run(session, "-HATCHEDIT", new[] { patternHatch.Handle }, "DI");
            int mark = session.History.Count;
            Run(session, "LIST", new[] { patternHatch.Handle }, Enter);
            Assert.Contains("                 Not associative", session.History.Skip(mark));

            // 2. Gradient hatch: angle 45, Not Centered vs Centered
            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "45", "N", "20,15", Enter);
            DxfHatch gradNotCentered = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            mark = session.History.Count;
            Run(session, "LIST", new[] { gradNotCentered.Handle }, Enter);
            List<string> gradLines = session.History.Skip(mark).ToList();
            Assert.Contains("                 Hatch pattern GRADIENT", gradLines);
            Assert.Contains("                 Annotative: No", gradLines);
            Assert.Contains("                 Gradient Angle     45", gradLines);
            Assert.Contains("                 Gradient Not Centered", gradLines);
            Assert.Contains("                 Associative", gradLines);
            Assert.Contains("                 Area      1200.0000", gradLines);

            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "45", "Y", "20,15", Enter);
            DxfHatch gradCentered = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            mark = session.History.Count;
            Run(session, "LIST", new[] { gradCentered.Handle }, Enter);
            Assert.Contains("                 Gradient Centered", session.History.Skip(mark));

            // 3. User-defined hatch: angle 15, spacing 4
            Run(session, "-HATCH", "P", "U", "15", "4", "N", "20,15", Enter);
            DxfHatch userHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            mark = session.History.Count;
            Run(session, "LIST", new[] { userHatch.Handle }, Enter);
            List<string> userLines = session.History.Skip(mark).ToList();
            Assert.Contains("                 Hatch pattern U", userLines);
            Assert.Contains("                 Annotative: No", userLines);
            Assert.Contains("                 Hatch spacing for user pattern    4.0000", userLines);
            Assert.Contains("                 Hatch angle     15", userLines);

            // 4. Solid hatch
            Run(session, "-HATCH", "P", "S", "20,15", Enter);
            DxfHatch solidHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            mark = session.History.Count;
            Run(session, "LIST", new[] { solidHatch.Handle }, Enter);
            List<string> solidLines = session.History.Skip(mark).ToList();
            Assert.Contains("                 Hatch pattern SOLID", solidLines);
            Assert.Contains("                 Associative", solidLines);
            Assert.Contains("                 Area      1200.0000", solidLines);
            Assert.DoesNotContain(solidLines, l => l.Contains("Hatch scale"));
        }

        #endregion

        #region Row 20: HATCH from AutoLISP (command "_.HATCH" ...)

        [Fact]
        public void Row20_HatchFromAutoLisp_UsesClassicPatternThenSelectObjectsAndDirectHatchPrompts()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "50,50");
            DxfPolyline rect = document.ModelSpace.Block.OfType<DxfPolyline>().Single();

            // 1. Pattern hatch: (command "_.HATCH" "ANSI31" "2" "30" ent "")
            Run(session, "(setq *r* (entlast))");
            Run(session, "(command \"_.HATCH\" \"ANSI31\" \"2\" \"30\" *r* \"\")");
            Assert.False(session.IsRunning);
            DxfHatch patHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.Equal("ANSI31", patHatch.PatternName);
            Assert.Equal(2.0, patHatch.PatternScale, 6);
            Assert.Equal(30.0 * Math.PI / 180.0, patHatch.PatternAngle, 6);
            Assert.False(patHatch.Associative);

            // 2. Solid hatch: (command "_.HATCH" "_S" ent "")
            Run(session, "(command \"_.HATCH\" \"_S\" *r* \"\")");
            Assert.False(session.IsRunning);
            DxfHatch solidHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.True(solidHatch.IsSolidFill);
            Assert.False(solidHatch.Associative);

            // 3. User-defined hatch: (command "_.HATCH" "_U" "45" "5" "_Y" ent "")
            Run(session, "(command \"_.HATCH\" \"_U\" \"45\" \"5\" \"_Y\" *r* \"\")");
            Assert.False(session.IsRunning);
            DxfHatch userHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.Equal(DxfHatchPatternType.UserDefined, userHatch.PatternType);
            Assert.Equal(5.0, userHatch.PatternSpace, 6);
            Assert.True(userHatch.PatternDouble);

            // 4. Direct hatch when Enter is given at Select objects (with OSMODE 0 so OSNAPCOORD 2 does not snap
            //    the literal corners to the surrounding 50x50 rectangle's midpoint, matching AutoCAD 2021):
            Run(session, "(setvar \"OSMODE\" 0)");
            Run(
                session,
                "(command \"_.HATCH\" \"ANSI31\" \"1\" \"0\" \"\" \"_N\" \"0,0\" \"20,0\" \"20,20\" \"0,20\" \"_C\" \"\")"
            );
            Assert.False(session.IsRunning);
            DxfHatch directHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.Equal(400.0, directHatch.Area, 4);
            Assert.False(directHatch.Associative);
            Assert.Equal(rect.Handle, document.ModelSpace.Block.OfType<DxfPolyline>().Single().Handle);

            // Interactive HATCH (outside AutoLISP) still prompts Pick internal point...
            Run(session, "HATCH");
            Assert.Equal("Pick internal point or [Select objects/Undo/seTtings]:", session.PromptText);
            Run(session, Esc);
        }

        #endregion

        #region Row 21: GRADIENT command prompt

        [Fact]
        public void Row21_Gradient_PromptsSelectObjectsAndRemoveBoundaries_InteractiveAndFromAutoLisp()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "100,100");

            Run(session, "GRADIENT");
            Assert.Equal("Pick internal point or [Select objects/remove Boundaries]:", session.PromptText);
            Run(session, P(50, 50), Enter);

            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Assert.True(hatch.IsGradient);

            // AutoLISP (command "_.GRADIENT" "50,50" "") also uses Pick internal point, not classic HATCH
            Run(session, "(command \"_.GRADIENT\" \"50,50\" \"\")");
            Assert.False(session.IsRunning);
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfHatch>().Count());
            Assert.True(document.ModelSpace.Block.OfType<DxfHatch>().Last().IsGradient);
        }

        #endregion

        #region Row 23: EXPLODE messages on hatches

        [Fact]
        public void Row23_ExplodeOnSolidAndGradientHatches_WritesCannotExplodeHatch()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "30,20");
            Run(session, "-HATCH", "P", "S", "15,10", Enter);
            DxfHatch solid = document.ModelSpace.Block.OfType<DxfHatch>().Single();

            int mark = session.History.Count;
            Run(session, "EXPLODE", new[] { solid.Handle }, Enter);
            List<string> solidOut = session.History.Skip(mark).ToList();
            Assert.Contains("Cannot explode HATCH", solidOut);
            Assert.DoesNotContain(solidOut, l => l.Contains("not able to be exploded"));
            Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());

            Run(session, "RECTANG", "40,0", "70,20");
            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "0", "Y", "55,10", Enter);
            DxfHatch gradient = document.ModelSpace.Block.OfType<DxfHatch>().Last();

            mark = session.History.Count;
            Run(session, "EXPLODE", new[] { gradient.Handle }, Enter);
            List<string> gradOut = session.History.Skip(mark).ToList();
            Assert.Contains("Cannot explode HATCH", gradOut);
            Assert.DoesNotContain(gradOut, l => l.Contains("not able to be exploded"));
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfHatch>().Count());
        }

        [Fact]
        public void Row23_ExplodeOnAssociativeVsNonAssociativePatternHatch_ReportsAssociativityRemovedOnlyWhenAssociative()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "30,20");
            Run(session, "RECTANG", "40,0", "70,20");
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "15,10", Enter);
            DxfHatch assocHatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "55,10", Enter);
            DxfHatch nonAssocHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();
            Run(session, "-HATCHEDIT", new[] { nonAssocHatch.Handle }, "DI");

            int mark = session.History.Count;
            Run(session, "EXPLODE", new[] { assocHatch.Handle }, Enter);
            Assert.Contains("Hatch boundary associativity removed.", session.History.Skip(mark));
            Assert.NotEmpty(document.ModelSpace.Block.OfType<DxfLine>());

            mark = session.History.Count;
            Run(session, "EXPLODE", new[] { nonAssocHatch.Handle }, Enter);
            Assert.DoesNotContain("Hatch boundary associativity removed.", session.History.Skip(mark));
            Assert.Empty(document.ModelSpace.Block.OfType<DxfHatch>());
        }

        #endregion
    }
}
