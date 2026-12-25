using System;
using System.Globalization;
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
    /// The Inherit Properties step of HATCH, which the Match Properties buttons of the Hatch Creation tab start: "Select hatch
    /// object:", the pattern, scale and angle of the hatch picked taken for the hatch about to be made, its origin too where
    /// HPINHERIT is 1, and the point prompt asked again, all in the one HATCH.
    /// </summary>
    public sealed class HatchInheritTests
    {
        private const string Inherit = "Inherit properties";

        /// <summary>Two squares 100 by 60, one at the origin and one at 200 along; the first hatched ANSI37 at scale 2 and 45 degrees from the point 10,5.</summary>
        private static CadDocument Squares(out DxfHatch source) =>
            Squares(
                new CadHatchSettings
                {
                    PatternName = "ANSI37",
                    Scale = 2.0,
                    Angle = 45.0,
                    OriginX = 10.0,
                    OriginY = 5.0,
                },
                new CadHatchSettings(),
                out source
            );

        /// <summary>Two squares 100 by 60, one at the origin and one at 200 along; the first hatched with <paramref name="made"/>, and the settings HATCH goes on with then <paramref name="current"/>.</summary>
        private static CadDocument Squares(CadHatchSettings made, CadHatchSettings current, out DxfHatch source)
        {
            var database = new DxfDatabase("AC1027");

            foreach (double x in new[] { 0.0, 200.0 })
            {
                GeoPoint3[] corners =
                {
                    new GeoPoint3(x, 0, 0),
                    new GeoPoint3(x + 100, 0, 0),
                    new GeoPoint3(x + 100, 60, 0),
                    new GeoPoint3(x, 60, 0),
                };

                for (int i = 0; i < 4; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
                }
            }

            CadDocument document = CadDocument.From(database, "inherit.dxf");
            document.HatchSettings = made;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", P(5, 5), Enter);
            source = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            document.HatchSettings = current;
            return document;
        }

        private static CadCommandSession HatchInheriting(CadDocument document, DxfHatch source, int hpinherit)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Registry.FindVariable("HPINHERIT").SetFromLisp(session, hpinherit);
            Run(session, "HATCH", Inherit);
            Assert.Equal("Select hatch object:", session.PromptText);
            Run(session, (object)new[] { source.Handle });
            return session;
        }

        private static DxfHatch Second(CadDocument document, DxfHatch source) =>
            document.ModelSpace.Block.OfType<DxfHatch>().Single(h => h != source);

        [Fact]
        public void InheritProperties_TakesThePatternScaleAndAngleOfTheHatchPicked_ForTheAreaPickedNext()
        {
            CadDocument document = Squares(out DxfHatch source);
            CadCommandSession session = HatchInheriting(document, source, 0);

            Assert.StartsWith("Pick internal point", session.PromptText, StringComparison.Ordinal);
            Assert.Contains("Inherited Properties: Name <ANSI37>, Scale <2.0000>, Angle <45>", session.History);
            Run(session, P(250, 30), Enter);

            Assert.False(session.IsRunning);
            DxfHatch made = Second(document, source);
            Assert.Equal("ANSI37", made.PatternName);
            Assert.Equal(2.0, made.PatternScale, 9);
            Assert.Equal(45.0, made.PatternAngle * 180.0 / Math.PI, 9);
            Assert.Equal(0.0, made.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(0.0, made.GetPatternDefinitionAt(0).BaseY, 9);
        }

        [Fact]
        public void WithHpinheritOne_TheHatchMadeIsLaidFromTheOriginOfTheSource()
        {
            CadDocument document = Squares(out DxfHatch source);
            CadCommandSession session = HatchInheriting(document, source, 1);
            Run(session, P(250, 30), Enter);

            DxfHatch made = Second(document, source);
            Assert.Equal(10.0, made.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(5.0, made.GetPatternDefinitionAt(0).BaseY, 9);
            Assert.Equal(0.0, document.HatchSettings.OriginX, 9);
        }

        [Fact]
        public void AnObjectThatIsNoHatch_IsRefused_AndHatchAsksForAPointAgain()
        {
            CadDocument document = Squares(out DxfHatch source);
            DxfEntity line = document.ModelSpace.Block.OfType<DxfLine>().First();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", Inherit, new[] { line.Handle });

            Assert.Contains("Selected object must be a hatch object or associative hatch block.", session.History);
            Assert.StartsWith("Pick internal point", session.PromptText, StringComparison.Ordinal);

            Run(session, P(250, 30), Enter);
            DxfHatch made = Second(document, source);
            Assert.Equal("ANSI31", made.PatternName);
        }

        [Fact]
        public void TheScaleIsToldAsLuprecWritesIt_AndTheAngleAsAuprecDoes()
        {
            CadDocument document = Squares(
                new CadHatchSettings
                {
                    PatternName = "ANSI37",
                    Scale = 2.5,
                    Angle = 37.5,
                },
                new CadHatchSettings(),
                out DxfHatch source
            );
            CadCommandSession session = HatchInheriting(document, source, 0);

            // As the prompts of -HATCH offer them in AutoCAD 2021: <2.5000> and <38> (AUPREC 0).
            Assert.Contains("Inherited Properties: Name <ANSI37>, Scale <2.5000>, Angle <38>", session.History);
        }

        [Fact]
        public void FromAGradient_ItsOwnAngleIsToldAndTaken_AndThePatternNameScaleAndAngleAreLeftAlone()
        {
            CadDocument document = Squares(
                new CadHatchSettings
                {
                    Type = CadHatchType.Gradient,
                    GradientName = "GR_CYLIN",
                    GradientAngle = 30.0,
                },
                new CadHatchSettings
                {
                    PatternName = "ANSI37",
                    Scale = 2.0,
                    Angle = 45.0,
                },
                out DxfHatch source
            );
            CadCommandSession session = HatchInheriting(document, source, 0);

            Assert.Contains("Inherited Properties: Angle <30>", session.History);
            CadHatchSettings settings = document.HatchSettings;
            Assert.Equal(CadHatchType.Gradient, settings.Type);
            Assert.Equal("GR_CYLIN", settings.GradientName);
            Assert.Equal(30.0, settings.GradientAngle, 9);
            Assert.Equal("ANSI37", settings.PatternName);
            Assert.Equal(2.0, settings.Scale, 9);
            Assert.Equal(45.0, settings.Angle, 9);
        }

        [Fact]
        public void FromASolidFill_OnlyTheFillIsTaken_AndThePatternSettingsAreLeftAlone()
        {
            CadDocument document = Squares(
                new CadHatchSettings { Type = CadHatchType.Solid },
                new CadHatchSettings
                {
                    PatternName = "ANSI37",
                    Scale = 2.0,
                    Angle = 45.0,
                },
                out DxfHatch source
            );
            HatchInheriting(document, source, 0);

            CadHatchSettings settings = document.HatchSettings;
            Assert.Equal(CadHatchType.Solid, settings.Type);
            Assert.Equal("ANSI37", settings.PatternName);
            Assert.Equal(2.0, settings.Scale, 9);
            Assert.Equal(45.0, settings.Angle, 9);
        }

        [Fact]
        public void FromLinesTheUserMade_TheirAngleSpacingAndCrossingAreTaken()
        {
            CadDocument document = Squares(
                new CadHatchSettings
                {
                    Type = CadHatchType.UserDefined,
                    Angle = 15.0,
                    Spacing = 7.0,
                    Double = true,
                },
                new CadHatchSettings { PatternName = "ANSI37", Angle = 45.0 },
                out DxfHatch source
            );
            CadCommandSession session = HatchInheriting(document, source, 0);

            Assert.Contains("Inherited Properties: Angle <15>", session.History);
            Run(session, P(250, 30), Enter);
            DxfHatch made = Second(document, source);
            Assert.Equal(DxfHatchPatternType.UserDefined, made.PatternType);
            Assert.Equal(7.0, made.PatternSpace, 9);
            Assert.True(made.PatternDouble);
            Assert.Equal(15.0, made.PatternAngle * 180.0 / Math.PI, 9);
            Assert.Equal("ANSI37", document.HatchSettings.PatternName);
        }

        [Fact]
        public void ThePatternFileAnEarlierChoiceNamed_IsNotKept_SoThePatternIsTheOneOfTheSource()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-fp7-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "mine.pat");
                File.WriteAllText(file, "*ANSI37,Not the built-in one\n0, 0,0, 0,5\n");
                CadDocument document = Squares(
                    new CadHatchSettings { PatternName = "ANSI37", Scale = 2.0 },
                    new CadHatchSettings { PatternName = "ANSI31", PatternFile = file },
                    out DxfHatch source
                );
                CadCommandSession session = HatchInheriting(document, source, 0);
                Run(session, P(250, 30), Enter);

                DxfHatch made = Second(document, source);
                Assert.Null(document.HatchSettings.PatternFile);
                Assert.Equal(DxfHatchPatternType.PreDefined, made.PatternType);
                Assert.Equal(source.NumberOfPatternDefinitions, made.NumberOfPatternDefinitions);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void HpinheritZeroAfterOne_DropsTheOriginTheSourceGave_ForTheCurrentOne()
        {
            CadDocument document = Squares(out DxfHatch source);
            CadCommandSession session = HatchInheriting(document, source, 1);
            session.Registry.FindVariable("HPINHERIT").SetFromLisp(session, 0);
            Run(session, Inherit);
            Run(session, (object)new[] { source.Handle });
            Run(session, P(250, 30), Enter);

            DxfHatch made = Second(document, source);
            Assert.Equal(0.0, made.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(0.0, made.GetPatternDefinitionAt(0).BaseY, 9);
        }

        [Fact]
        public void APickThatMissesEveryObject_IsAskedAgain()
        {
            CadDocument document = Squares(out DxfHatch source);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", Inherit, P(900, 900));

            Assert.True(session.IsRunning);
            Assert.Equal("Select hatch object:", session.PromptText);
        }

        [Fact]
        public void TheScaleIsToldAsAFactor_WhateverLunitsSays()
        {
            CadDocument document = Squares(out DxfHatch source);
            document.Database.Lunits = 4;
            CadCommandSession session = HatchInheriting(document, source, 0);

            // As -HATCH's own prompt offers it, <2.0000>: a factor, not a length in feet and inches.
            Assert.Contains("Inherited Properties: Name <ANSI37>, Scale <2.0000>, Angle <45>", session.History);
        }

        [Fact]
        public void HpinheritZero_KeepsTheOriginTheOriginOptionSetInTheSameRun()
        {
            CadDocument document = Squares(out DxfHatch source);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Registry.FindVariable("HPINHERIT").SetFromLisp(session, 0);
            Run(session, "HATCH", "O", "S", P(30, 20), "N", Inherit, (object)new[] { source.Handle });
            Run(session, P(250, 30), Enter);

            DxfHatch made = Second(document, source);
            Assert.Equal(30.0, made.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(20.0, made.GetPatternDefinitionAt(0).BaseY, 9);
        }

        [Fact]
        public void ACustomPatternOnlyTheSourceHolds_HasItsLinesCarriedToTheNewHatch()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-fp7-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "MYPAT.pat");
                File.WriteAllText(file, "*MYPAT,Mine\n0, 0,0, 0,5\n45, 0,0, 0,7\n");
                CadDocument document = Squares(
                    new CadHatchSettings { PatternName = "MYPAT", PatternFile = file },
                    new CadHatchSettings(),
                    out DxfHatch source
                );
                Assert.Equal(DxfHatchPatternType.CustomDefined, source.PatternType);
                Assert.Equal(2, source.NumberOfPatternDefinitions);
                CadCommandSession session = HatchInheriting(document, source, 0);
                Run(session, P(250, 30), Enter);

                // The lines of such a pattern are in no file the presenter reads: the hatch picked holds them, and they go to the
                // new hatch with its name, no fault said.
                DxfHatch made = Second(document, source);
                Assert.Equal("MYPAT", made.PatternName);
                Assert.Equal(DxfHatchPatternType.CustomDefined, made.PatternType);
                Assert.Equal(2, made.NumberOfPatternDefinitions);

                for (int i = 0; i < 2; i++)
                {
                    Assert.Equal(source.GetPatternDefinitionAt(i).Angle, made.GetPatternDefinitionAt(i).Angle, 9);
                    Assert.Equal(source.GetPatternDefinitionAt(i).OffsetY, made.GetPatternDefinitionAt(i).OffsetY, 9);
                }

                Assert.DoesNotContain(session.History, line => line.Contains("in no pattern file found"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ASourcePatternWithNoLinesAnywhere_IsRefused_AndHatchKeepsItsSettings()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-fp7-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "MYPAT.pat");
                File.WriteAllText(file, "*MYPAT,Mine\n0, 0,0, 0,5\n");
                CadDocument document = Squares(
                    new CadHatchSettings { PatternName = "MYPAT", PatternFile = file },
                    new CadHatchSettings { PatternName = "ANSI37" },
                    out DxfHatch source
                );
                source.SetHatchPattern(DxfHatchPatternType.CustomDefined, "GONE");
                CadCommandSession session = HatchInheriting(document, source, 0);

                Assert.Contains(session.History, line => line.Contains("GONE") && line.Contains("no lines"));
                Assert.DoesNotContain(session.History, line =>
                    line.StartsWith("Inherited Properties", StringComparison.Ordinal)
                );
                Assert.Equal("ANSI37", document.HatchSettings.PatternName);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AnAnnotativeSourceWhosePatternIsInNoFile_GivesPlainLines_SoTheNewAnnotativeHatchIsNotScaledTwice()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-fp7-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "MYPAT.pat");
                File.WriteAllText(file, "*MYPAT,Mine\n0, 0,0, 0,5\n45, 0,0, 0,7\n");
                var database = new DxfDatabase("AC1027");

                foreach (double x in new[] { 0.0, 200.0 })
                {
                    GeoPoint3[] corners =
                    {
                        new GeoPoint3(x, 0, 0),
                        new GeoPoint3(x + 100, 0, 0),
                        new GeoPoint3(x + 100, 60, 0),
                        new GeoPoint3(x, 60, 0),
                    };

                    for (int i = 0; i < 4; i++)
                    {
                        database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
                    }
                }

                CadDocument document = CadDocument.From(database, "inherit.dxf");
                HatchEditorInheritTests.At1To50(document);
                document.HatchSettings = new CadHatchSettings
                {
                    PatternName = "MYPAT",
                    PatternFile = file,
                    Annotative = true,
                };
                CadCommandSession first = Session(document);
                first.Tolerance = Tolerance.Default;
                Run(first, "HATCH", P(5, 5), Enter);
                DxfHatch source = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());

                // Annotative at 1:50 the lines are 50 times the 5 of the file.
                Assert.Equal(DxfAnnotativeStates.True, source.Annotative);
                Assert.Equal(250.0, source.GetPatternDefinitionAt(0).OffsetY, 6);

                document.HatchSettings = new CadHatchSettings { Annotative = true };
                CadCommandSession session = HatchInheriting(document, source, 0);
                Run(session, P(250, 30), Enter);

                DxfHatch made = Second(document, source);
                Assert.Equal(DxfAnnotativeStates.True, made.Annotative);
                Assert.Equal(250.0, made.GetPatternDefinitionAt(0).OffsetY, 6);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ASourceThatHoldsTheLinesOfAnotherScale_GivesThemAtThatScale()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-fp7-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "MYPAT.pat");
                File.WriteAllText(file, "*MYPAT,Mine\n0, 0,0, 0,5\n");
                CadDocument drawn = Squares(new CadHatchSettings(), new CadHatchSettings(), out DxfHatch plain);
                plain.Erase();
                HatchEditorInheritTests.At1To50(drawn);
                drawn.HatchSettings = new CadHatchSettings
                {
                    PatternName = "MYPAT",
                    PatternFile = file,
                    Annotative = true,
                };
                CadCommandSession first = Session(drawn);
                first.Tolerance = Tolerance.Default;
                Run(first, "HATCH", P(5, 5), Enter);
                DxfObjectContextCollection scales = drawn.Database.ObjectContextManager.GetContextCollection(
                    "ACDB_ANNOTATIONSCALES"
                );
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:7",
                        PaperUnits = 1,
                        DrawingUnits = 7,
                    }
                );
                DxfHatch hatch = Assert.Single(drawn.ModelSpace.Block.OfType<DxfHatch>());
                hatch.AddContext(scales.GetContext("1:7"));

                // AutoCAD saved at CANNOSCALE 1:7 writes the lines of 1:7 into the HATCH, 35 apart, its default still 1:50.
                string[] text = drawn.Database.ToText().Replace("\r\n", "\n").Split('\n');
                int start = Array.FindIndex(text, l => l == "AcDbHatch");

                foreach (string code in new[] { " 45", " 46" })
                {
                    int at = Array.FindIndex(text, start, l => l == code) + 1;
                    double value = double.Parse(text[at], CultureInfo.InvariantCulture) * 7 / 50;
                    text[at] = value.ToString("R", CultureInfo.InvariantCulture);
                }

                CadDocument document = CadDocument.From(DxfDatabase.Parse(string.Join("\n", text)), "scales.dxf");
                DxfHatch source = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
                Assert.Equal(35.0, source.GetPatternDefinitionAt(0).OffsetY, 6);
                document.HatchSettings = new CadHatchSettings { Annotative = true };
                CadCommandSession session = HatchInheriting(document, source, 0);
                Run(session, P(250, 30), Enter);

                Assert.Equal(250.0, Second(document, source).GetPatternDefinitionAt(0).OffsetY, 6);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
