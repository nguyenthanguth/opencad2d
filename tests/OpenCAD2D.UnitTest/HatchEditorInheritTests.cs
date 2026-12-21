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
    /// The Inherit Properties step of -HATCHEDIT, which the Match Properties buttons of the Hatch Editor tab start: "Select hatch
    /// object:", then the pattern, gradient, solid fill or lines of the hatch picked laid on each hatch being edited (its origin
    /// too where HPINHERIT is 1), one undo step, the hatches keeping their boundaries and their association.
    /// </summary>
    public sealed class HatchEditorInheritTests
    {
        private const string Inherit = "Inherit properties";

        private const string NotAHatch = "Selected object must be a hatch object or associative hatch block.";

        /// <summary>Squares 100 by 60, one every 200 along from the origin, each hatched with the settings of the same index, from the point 5,5 of it.</summary>
        private static CadDocument Squares(out List<DxfHatch> hatches, params CadHatchSettings[] made) =>
            SquaresAt(false, out hatches, made);

        /// <summary>As <see cref="Squares"/>, with the scales 1:1 and 1:50 in the drawing and 1:50 current before the hatches are made, where <paramref name="at150"/>.</summary>
        private static CadDocument SquaresAt(bool at150, out List<DxfHatch> hatches, params CadHatchSettings[] made)
        {
            var database = new DxfDatabase("AC1027");

            for (int n = 0; n < made.Length; n++)
            {
                double x = 200.0 * n;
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

            CadDocument document = CadDocument.From(database, "editor-inherit.dxf");

            if (at150)
            {
                At1To50(document);
            }

            var found = new List<DxfHatch>();

            for (int n = 0; n < made.Length; n++)
            {
                document.HatchSettings = made[n];
                CadCommandSession session = Session(document);
                session.Tolerance = Tolerance.Default;
                Run(session, "HATCH", P(200.0 * n + 5, 5), Enter);
                found.Add(
                    document.ModelSpace.Block.OfType<DxfHatch>().Single(h => found.All(o => !ReferenceEquals(o, h)))
                );
            }

            hatches = found;
            return document;
        }

        private static CadHatchSettings Ansi37() =>
            new CadHatchSettings
            {
                PatternName = "ANSI37",
                Scale = 2.0,
                Angle = 45.0,
                OriginX = 10.0,
                OriginY = 5.0,
            };

        private static CadHatchSettings Cylinder() =>
            new CadHatchSettings
            {
                Type = CadHatchType.Gradient,
                GradientName = "GR_CYLIN",
                GradientAngle = 30.0,
            };

        /// <summary>
        /// -HATCHEDIT on hatches as the Hatch Editor tab starts it (the hatches are selected, and handed to the command as a
        /// batch), with HPINHERIT <paramref name="hpinherit"/>, answered "Inherit properties" and waiting for the source.
        /// </summary>
        private static CadCommandSession Inheriting(CadDocument document, int hpinherit, params DxfHatch[] edited)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Registry.FindVariable("HPINHERIT").SetFromLisp(session, hpinherit);
            string[] handles = edited.Select(h => h.Handle).ToArray();
            document.Selection.Set(handles);
            session.BatchHatchHandles = handles;
            Run(session, "-HATCHEDIT", Inherit);
            return session;
        }

        private static double Degrees(double radians) => radians * 180.0 / Math.PI;

        [Fact]
        public void AGradientSource_LaidOnAPatternHatch_MakesItThatGradient()
        {
            CadDocument document = Squares(out List<DxfHatch> hatches, Ansi37(), Cylinder());
            CadCommandSession session = Inheriting(document, 0, hatches[0]);

            // The edited hatch is the one hatch selected before: it is not taken for the source, the source is asked.
            Assert.True(session.IsRunning);
            Assert.Equal("Select hatch object:", session.PromptText);
            Run(session, (object)new[] { hatches[1].Handle });

            Assert.False(session.IsRunning);
            Assert.True(hatches[0].IsGradient);
            Assert.Equal(CadHatchSettings.Of(hatches[1]).GradientName, CadHatchSettings.Of(hatches[0]).GradientName);
            Assert.Equal(30.0, Degrees(hatches[0].GradientAngle), 9);
            Assert.Contains("Inherited Properties: Angle <30>", session.History);
        }

        [Fact]
        public void APatternSource_LaidOnAGradientHatch_MakesItThatPattern()
        {
            CadDocument document = Squares(out List<DxfHatch> hatches, Ansi37(), Cylinder());
            CadCommandSession session = Inheriting(document, 0, hatches[1]);
            Run(session, (object)new[] { hatches[0].Handle });

            Assert.False(hatches[1].IsGradient);
            Assert.Equal("ANSI37", hatches[1].PatternName);
            Assert.Equal(2.0, hatches[1].PatternScale, 9);
            Assert.Equal(45.0, Degrees(hatches[1].PatternAngle), 9);
            Assert.Contains("Inherited Properties: Name <ANSI37>, Scale <2.0000>, Angle <45>", session.History);
        }

        [Fact]
        public void ASolidSource_LaidOnAPatternHatch_MakesItSolid()
        {
            CadDocument document = Squares(
                out List<DxfHatch> hatches,
                Ansi37(),
                new CadHatchSettings { Type = CadHatchType.Solid }
            );
            CadCommandSession session = Inheriting(document, 0, hatches[0]);
            Run(session, (object)new[] { hatches[1].Handle });

            Assert.True(hatches[0].IsSolidFill);
            Assert.Equal(CadHatchType.Solid, CadHatchSettings.Of(hatches[0]).Type);
        }

        [Fact]
        public void LinesTheUserMade_TakeTheirAngleSpacingAndCrossing_OntoAPatternHatch()
        {
            CadDocument document = Squares(
                out List<DxfHatch> hatches,
                Ansi37(),
                new CadHatchSettings
                {
                    Type = CadHatchType.UserDefined,
                    Angle = 15.0,
                    Spacing = 7.0,
                    Double = true,
                }
            );
            CadCommandSession session = Inheriting(document, 0, hatches[0]);
            Run(session, (object)new[] { hatches[1].Handle });

            Assert.Equal(DxfHatchPatternType.UserDefined, hatches[0].PatternType);
            Assert.Equal(7.0, hatches[0].PatternSpace, 9);
            Assert.True(hatches[0].PatternDouble);
            Assert.Equal(15.0, Degrees(hatches[0].PatternAngle), 9);
            Assert.Contains("Inherited Properties: Angle <15>", session.History);
        }

        [Fact]
        public void WithHpinheritZero_TheEditedHatchKeepsItsOwnOrigin()
        {
            CadHatchSettings own = new CadHatchSettings
            {
                PatternName = "ANSI31",
                OriginX = 3.0,
                OriginY = 4.0,
            };
            CadDocument document = Squares(out List<DxfHatch> hatches, own, Ansi37());
            CadCommandSession session = Inheriting(document, 0, hatches[0]);
            Run(session, (object)new[] { hatches[1].Handle });

            Assert.Equal("ANSI37", hatches[0].PatternName);
            Assert.Equal(3.0, hatches[0].GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(4.0, hatches[0].GetPatternDefinitionAt(0).BaseY, 9);
        }

        [Fact]
        public void WithHpinheritOne_TheEditedHatchIsLaidFromTheOriginOfTheSource()
        {
            CadHatchSettings own = new CadHatchSettings
            {
                PatternName = "ANSI31",
                OriginX = 3.0,
                OriginY = 4.0,
            };
            CadDocument document = Squares(out List<DxfHatch> hatches, own, Ansi37());
            CadCommandSession session = Inheriting(document, 1, hatches[0]);
            Run(session, (object)new[] { hatches[1].Handle });

            Assert.Equal(10.0, hatches[0].GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(5.0, hatches[0].GetPatternDefinitionAt(0).BaseY, 9);
            Assert.Equal(CadHatchOrigin.Of(hatches[1], document).X, CadHatchOrigin.Of(hatches[0], document).X, 9);
        }

        [Fact]
        public void TwoEditedHatches_BothTakeTheSource_InOneUndoStep()
        {
            CadDocument document = Squares(
                out List<DxfHatch> hatches,
                new CadHatchSettings { PatternName = "ANSI31", Scale = 1.0 },
                Ansi37(),
                Cylinder()
            );
            CadCommandSession session = Inheriting(document, 0, hatches[0], hatches[1]);
            Run(session, (object)new[] { hatches[2].Handle });

            Assert.True(hatches[0].IsGradient);
            Assert.True(hatches[1].IsGradient);
            Assert.Equal("-HATCHEDIT", document.NextUndo.Name);

            document.Undo();

            // One undo step took both back; the step before it is the last HATCH.
            Assert.Equal("HATCH", document.NextUndo.Name);
            var first = (DxfHatch)document.FindEntity(hatches[0].Handle);
            var second = (DxfHatch)document.FindEntity(hatches[1].Handle);
            Assert.False(first.IsGradient);
            Assert.False(second.IsGradient);
            Assert.Equal("ANSI31", first.PatternName);
            Assert.Equal("ANSI37", second.PatternName);
            Assert.True(document.FindEntity(hatches[2].Handle) is DxfHatch { IsGradient: true });
        }

        [Fact]
        public void TheEditedHatches_KeepTheirBoundariesAssociationAndIslandStyle()
        {
            CadDocument document = Squares(out List<DxfHatch> hatches, Ansi37(), Cylinder());
            hatches[0].HatchStyle = DxfHatchStyle.Ignore;
            int loops = hatches[0].NumberOfLoops;
            List<string> followed = hatches[0].GetAssociatedObjects().Select(e => e.Handle).ToList();
            Assert.True(hatches[0].Associative);
            Assert.NotEmpty(followed);

            CadCommandSession session = Inheriting(document, 0, hatches[0]);
            Run(session, (object)new[] { hatches[1].Handle });

            Assert.True(hatches[0].IsGradient);
            Assert.True(hatches[0].Associative);
            Assert.Equal(loops, hatches[0].NumberOfLoops);
            Assert.Equal(followed, hatches[0].GetAssociatedObjects().Select(e => e.Handle).ToList());
            Assert.Equal(DxfHatchStyle.Ignore, hatches[0].HatchStyle);
        }

        [Fact]
        public void AMissIsAskedAgain_AndSoIsAnObjectThatIsNoHatch_UntilAHatchIsPicked()
        {
            CadDocument document = Squares(out List<DxfHatch> hatches, Ansi37(), Cylinder());
            DxfEntity line = document.ModelSpace.Block.OfType<DxfLine>().First();
            CadCommandSession session = Inheriting(document, 0, hatches[0]);

            Run(session, P(900, 900));
            Assert.True(session.IsRunning);
            Assert.Equal("Select hatch object:", session.PromptText);

            Run(session, (object)new[] { line.Handle });
            Assert.Contains(NotAHatch, session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select hatch object:", session.PromptText);
            Assert.False(hatches[0].IsGradient);

            Run(session, (object)new[] { hatches[1].Handle });
            Assert.False(session.IsRunning);
            Assert.True(hatches[0].IsGradient);
        }

        [Fact]
        public void Escape_AtTheSourcePrompt_ChangesNothingInTheDrawing_AndTheStepItLeavesHoldsNoEdits()
        {
            CadDocument document = Squares(out List<DxfHatch> hatches, Ansi37(), Cylinder());
            string before = document.Database.ToText();
            CadCommandSession session = Inheriting(document, 1, hatches[0]);
            Assert.Equal("Select hatch object:", session.PromptText);

            Run(session, Esc);

            // As every command that ends does in AutoCAD 2021, -HATCHEDIT leaves a step of no edits.
            Assert.False(session.IsRunning);
            Assert.Equal(before, document.Database.ToText());
            Assert.Equal("-HATCHEDIT", document.NextUndo.Name);
            Assert.Empty(document.NextUndo.Records);
        }

        /// <summary>Runs <paramref name="body"/> with a pattern MYPAT of two lines that only a file outside the support folders holds, and the drawing's squares hatched with it last.</summary>
        private static void WithMyPat(
            Func<string, CadHatchSettings> own,
            Action<CadDocument, List<DxfHatch>> body,
            params CadHatchSettings[] before
        ) => WithMyPatAt(false, own, body, before);

        /// <summary>As <see cref="WithMyPat"/>, at 1:50 from the start where <paramref name="at150"/>: the hatches are made annotative at that scale where their settings say so.</summary>
        private static void WithMyPatAt(
            bool at150,
            Func<string, CadHatchSettings> own,
            Action<CadDocument, List<DxfHatch>> body,
            params CadHatchSettings[] before
        )
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-fp7b-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "MYPAT.pat");
                File.WriteAllText(file, "*MYPAT,Mine\n0, 0,0, 0,5\n45, 0,0, 0,7\n");
                CadHatchSettings[] all = before.Concat(new[] { own(file) }).ToArray();
                CadDocument document = SquaresAt(at150, out List<DxfHatch> hatches, all);
                body(document, hatches);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static CadHatchSettings MyPat(string file) =>
            new CadHatchSettings { PatternName = "MYPAT", PatternFile = file };

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void ACustomPatternOnlyTheSourceHolds_HasItsLinesCarriedOntoEachEditedHatch(int hpinherit)
        {
            WithMyPat(
                MyPat,
                (document, hatches) =>
                {
                    DxfHatch source = hatches[2];
                    Assert.Equal(DxfHatchPatternType.CustomDefined, source.PatternType);
                    Assert.Equal(2, source.NumberOfPatternDefinitions);
                    CadCommandSession session = Inheriting(document, hpinherit, hatches[0], hatches[1]);
                    Run(session, (object)new[] { source.Handle });

                    // The ANSI31 hatch laid from 3,4 keeps that origin for HPINHERIT 0, and the gradient's own is 0,0.
                    foreach (
                        (DxfHatch edited, double dx, double dy) in new[]
                        {
                            (hatches[0], hpinherit == 0 ? 3.0 : 0.0, hpinherit == 0 ? 4.0 : 0.0),
                            (hatches[1], 0.0, 0.0),
                        }
                    )
                    {
                        Assert.False(edited.IsGradient);
                        Assert.Equal("MYPAT", edited.PatternName);
                        Assert.Equal(DxfHatchPatternType.CustomDefined, edited.PatternType);
                        Assert.Equal(2, edited.NumberOfPatternDefinitions);

                        for (int i = 0; i < 2; i++)
                        {
                            DxfPatternDefinition got = edited.GetPatternDefinitionAt(i);
                            DxfPatternDefinition was = source.GetPatternDefinitionAt(i);
                            Assert.Equal(was.Angle, got.Angle, 9);
                            Assert.Equal(was.BaseX + dx, got.BaseX, 9);
                            Assert.Equal(was.BaseY + dy, got.BaseY, 9);
                            Assert.Equal(was.OffsetX, got.OffsetX, 9);
                            Assert.Equal(was.OffsetY, got.OffsetY, 9);
                        }
                    }

                    Assert.DoesNotContain(session.History, l => l.Contains("in no pattern file found"));
                    Assert.Contains("Inherited Properties: Name <MYPAT>, Scale <1.0000>, Angle <0>", session.History);
                },
                new CadHatchSettings
                {
                    PatternName = "ANSI31",
                    OriginX = 3.0,
                    OriginY = 4.0,
                },
                Cylinder()
            );
        }

        [Fact]
        public void ASourcePatternWithNoLinesAnywhere_IsRefused_AndEveryHatchIsLeftAsItWas()
        {
            WithMyPat(
                MyPat,
                (document, hatches) =>
                {
                    DxfHatch source = hatches[2];
                    source.SetHatchPattern(DxfHatchPatternType.CustomDefined, "GONE");
                    string before = document.Database.ToText();
                    CadCommandSession session = Inheriting(document, 0, hatches[0], hatches[1]);
                    Run(session, (object)new[] { source.Handle });

                    Assert.False(session.IsRunning);
                    Assert.Equal(before, document.Database.ToText());
                    Assert.Contains(session.History, l => l.Contains("GONE") && l.Contains("no lines"));
                    Assert.DoesNotContain(session.History, l =>
                        l.StartsWith("Inherited Properties", StringComparison.Ordinal)
                    );
                },
                new CadHatchSettings { PatternName = "ANSI31" },
                Cylinder()
            );
        }

        [Fact]
        public void TheSourceBeingOneOfTheEditedHatches_GivesItsPropertiesToTheOthers_AndIsLeftAsItIs()
        {
            CadDocument document = Squares(
                out List<DxfHatch> hatches,
                new CadHatchSettings { PatternName = "ANSI31" },
                Ansi37()
            );
            DxfPatternDefinition line = hatches[1].GetPatternDefinitionAt(0);
            CadCommandSession session = Inheriting(document, 1, hatches[0], hatches[1]);

            // Two hatches were selected, and the second is the source asked for.
            Assert.Equal("Select hatch object:", session.PromptText);
            Run(session, (object)new[] { hatches[1].Handle });

            Assert.False(session.IsRunning);
            Assert.Equal("ANSI37", hatches[0].PatternName);
            Assert.Equal(2.0, hatches[0].PatternScale, 9);
            Assert.Equal("ANSI37", hatches[1].PatternName);
            Assert.Equal(2.0, hatches[1].PatternScale, 9);
            Assert.Equal(45.0, Degrees(hatches[1].PatternAngle), 9);
            Assert.Equal(line.BaseX, hatches[1].GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(line.BaseY, hatches[1].GetPatternDefinitionAt(0).BaseY, 9);
            Assert.Equal(line.BaseX, hatches[0].GetPatternDefinitionAt(0).BaseX, 9);
        }

        [Fact]
        public void AnAnnotativeEditedHatch_TakesThePatternOfTheSource_AndStaysAnnotative()
        {
            CadDocument document = Squares(
                out List<DxfHatch> hatches,
                new CadHatchSettings { PatternName = "ANSI31" },
                Ansi37()
            );
            CadCommandSession annotate = Session(document);
            annotate.Tolerance = Tolerance.Default;
            Run(annotate, "-HATCHEDIT", new[] { hatches[0].Handle }, "AN", "Y");
            Assert.Equal(DxfAnnotativeStates.True, hatches[0].Annotative);

            CadCommandSession session = Inheriting(document, 0, hatches[0]);
            Run(session, (object)new[] { hatches[1].Handle });

            var after = (DxfHatch)document.FindEntity(hatches[0].Handle);
            Assert.Equal(DxfAnnotativeStates.True, after.Annotative);
            Assert.Equal("ANSI37", after.PatternName);
            Assert.True(CadHatchSettings.Of(after).Annotative);
        }

        [Fact]
        public void TheOptionIsHidden_ButTypedAtTheOptionPromptOfAHatchPickedFirst_ItTakesTheSourceAsWell()
        {
            CadDocument document = Squares(out List<DxfHatch> hatches, Ansi37(), Cylinder());
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-HATCHEDIT", new[] { hatches[1].Handle });

            Assert.DoesNotContain("Inherit", session.PromptText, StringComparison.Ordinal);
            Run(session, Inherit);
            Assert.Equal("Select hatch object:", session.PromptText);
            Run(session, (object)new[] { hatches[0].Handle });

            Assert.False(hatches[1].IsGradient);
            Assert.Equal("ANSI37", hatches[1].PatternName);
        }

        /// <summary>Gives the drawing the scales 1:1 and 1:50, and makes 1:50 the current annotation scale.</summary>
        internal static void At1To50(CadDocument document)
        {
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double drawing in new[] { 1.0, 50.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + drawing.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = drawing,
                    }
                );
            }

            document.Database.Cannoscale = "1:50";
        }

        [Fact]
        public void AnAnnotativeEditedHatch_GivenACarriedPattern_StaysAnnotativeWithItsContexts_AndTheLinesAreAtTheScale()
        {
            WithMyPatAt(
                true,
                MyPat,
                (document, hatches) =>
                {
                    DxfHatch source = hatches[1];
                    Assert.Equal(DxfAnnotativeStates.True, hatches[0].Annotative);
                    Assert.Equal(DxfAnnotativeStates.False, source.Annotative);
                    int contexts = hatches[0].GetContexts().Count;
                    Assert.True(contexts > 0);
                    CadCommandSession session = Inheriting(document, 1, hatches[0]);
                    Run(session, (object)new[] { source.Handle });

                    var after = (DxfHatch)document.FindEntity(hatches[0].Handle);
                    Assert.Equal(DxfAnnotativeStates.True, after.Annotative);
                    Assert.Equal(contexts, after.GetContexts().Count);
                    Assert.Equal("MYPAT", after.PatternName);

                    // The plain lines of the source, 5 and 7 apart, drawn at 1:50 are 50 times that.
                    Assert.Equal(
                        source.GetPatternDefinitionAt(0).OffsetY * 50.0,
                        after.GetPatternDefinitionAt(0).OffsetY,
                        6
                    );
                    Assert.Equal(
                        source.GetPatternDefinitionAt(1).OffsetX * 50.0,
                        after.GetPatternDefinitionAt(1).OffsetX,
                        6
                    );
                    Assert.DoesNotContain(session.History, l => l.Contains("in no pattern file found"));
                },
                new CadHatchSettings { PatternName = "ANSI31", Annotative = true }
            );
        }

        [Fact]
        public void AnAnnotativeSource_GivesItsPlainLines_ToAPlainEditedHatch()
        {
            WithMyPatAt(
                true,
                file => new CadHatchSettings
                {
                    PatternName = "MYPAT",
                    PatternFile = file,
                    Annotative = true,
                },
                (document, hatches) =>
                {
                    DxfHatch source = hatches[1];
                    Assert.Equal(DxfAnnotativeStates.True, source.Annotative);

                    // Made annotative at 1:50 its lines are 50 times the 5 and 7 of the file.
                    Assert.Equal(250.0, source.GetPatternDefinitionAt(0).OffsetY, 6);
                    CadCommandSession session = Inheriting(document, 0, hatches[0]);
                    Run(session, (object)new[] { source.Handle });

                    var after = (DxfHatch)document.FindEntity(hatches[0].Handle);
                    Assert.Equal(DxfAnnotativeStates.False, after.Annotative);
                    Assert.Equal(5.0, after.GetPatternDefinitionAt(0).OffsetY, 6);
                    Assert.Equal(
                        source.GetPatternDefinitionAt(1).OffsetX / 50.0,
                        after.GetPatternDefinitionAt(1).OffsetX,
                        6
                    );
                },
                new CadHatchSettings { PatternName = "ANSI31" }
            );
        }

        [Fact]
        public void AHatchFromAnotherProgram_HasNoOriginOfOurs_SoUseCurrentOriginLaysItsLinesFromTheDrawingOrigin()
        {
            WithMyPat(
                file => new CadHatchSettings
                {
                    PatternName = "MYPAT",
                    PatternFile = file,
                    OriginX = 10.0,
                    OriginY = 5.0,
                },
                (document, hatches) =>
                {
                    DxfHatch source = hatches[1];
                    // No origin of ours in it, as a hatch another program wrote.
                    source.XData = new[] { new DxfTypedValue(1001, "ACAD"), new DxfTypedValue(1000, "made elsewhere") };
                    Assert.False(CadHatchOrigin.TryReadOriginXData(source, out _));
                    DxfPatternDefinition line = source.GetPatternDefinitionAt(0);
                    Assert.Equal(10.0, line.BaseX, 9);
                    CadCommandSession session = Inheriting(document, 0, hatches[0]);
                    Run(session, (object)new[] { source.Handle });

                    // The origin cannot be told from the lines, so it is (0, 0): the lines move by the origin of the hatch edited, 3,4.
                    DxfPatternDefinition got = hatches[0].GetPatternDefinitionAt(0);
                    Assert.Equal(line.BaseX + 3.0, got.BaseX, 9);
                    Assert.Equal(line.BaseY + 4.0, got.BaseY, 9);
                },
                new CadHatchSettings
                {
                    PatternName = "ANSI31",
                    OriginX = 3.0,
                    OriginY = 4.0,
                }
            );
        }
    }
}
