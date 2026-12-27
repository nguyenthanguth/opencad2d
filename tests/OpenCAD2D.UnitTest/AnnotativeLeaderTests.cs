using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Annotative LEADERs against AutoCAD 2021's (measured with accoreconsole at CANNOSCALE 1:50 and 1:100): an arrow of 2.5
    /// is 125 long at 1:50 and 250 at 1:100, the hook as long, and a leader taken out of annotation keeps what it shows with
    /// the DIMSCALE of the scale. Every number is in millimetres.
    /// </summary>
    public sealed class AnnotativeLeaderTests
    {
        private static DxfLeader Plain(CadDocument document, bool hook = false)
        {
            DxfDimStyleTableRecord standard = document.Database.DimStyleTable["Standard"];
            standard.Dimasz = 2.5;
            document.Database.SetDimstyleData(standard);
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0, 0, 0));
            leader.AppendVertex(new GeoPoint3(800, 800, 0));
            document.Database.ModelSpace.AppendEntity(leader);
            leader.Dimasz = 2.5;
            return leader;
        }

        private static void Annotate(CadDocument document, DxfLeader leader, string value = "Yes")
        {
            CadCommandSession session = Session(document);
            Run(session, "CHPROP", new[] { leader.Handle }, Enter, "Annotative", value, Enter);
        }

        private static void AddScale(CadDocument document, DxfLeader leader, string name) =>
            Run(Session(document), "-OBJECTSCALE", new[] { leader.Handle }, Enter, "Add", name, Enter);

        /// <summary>The length of the arrow drawn at (0, 0): the farthest point of the leader's fill from it.</summary>
        private static double Arrow(CadDocument document, DxfLeader leader)
        {
            DisplayList2 list = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );
            double[] ring = Assert.Single(
                list.Items.OfType<DisplayFill2>().Where(f => f.Handle == leader.Handle).SelectMany(f => f.Rings)
            );
            return Enumerable
                .Range(0, ring.Length / 2)
                .Max(i => Math.Sqrt(ring[2 * i] * ring[2 * i] + ring[2 * i + 1] * ring[2 * i + 1]));
        }

        // The arrow is a third as wide as long: a corner stands this far from the tip.
        private static double Corner(double length) => length * Math.Sqrt(37.0) / 6.0;

        private static DxfLeader Found(CadDocument document) => Assert.Single(All<DxfLeader>(document.ModelSpace));

        [Fact]
        public void ALeaderMadeAnnotative_IsDrawnWithItsArrowOfTheScale()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(false);
            DxfLeader leader = Plain(document);

            Annotate(document, leader);

            Assert.Equal(DxfAnnotativeStates.True, Found(document).Annotative);
            Assert.Equal(Corner(2.5), Arrow(document, Found(document)), 3);
        }

        [Fact]
        public void GivenASecondScale_ItIsDrawnAtCannoscale_AndExplodedSo()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(false);
            DxfLeader leader = Plain(document);
            leader.Dimscale = 50.0;
            Annotate(document, leader);
            Assert.Equal(Corner(125.0), Arrow(document, Found(document)), 3);

            AddScale(document, Found(document), "1:100");
            document.Database.Cannoscale = "1:100";

            Assert.Equal(Corner(250.0), Arrow(document, Found(document)), 3);

            Run(Session(document), "EXPLODE", new[] { leader.Handle }, Enter);

            DxfSolid head = Assert.Single(All<DxfSolid>(document.ModelSpace));
            double length = Enumerable
                .Range(0, 4)
                .Max(i => head.GetPointAt((short)i).DistanceTo(new GeoPoint3(0, 0, 0)));
            Assert.Equal(Corner(250.0), length, 3);
        }

        [Fact]
        public void TakenOutOfAnnotationAtTheSecondScale_ItKeepsWhatItShows()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(false);
            DxfLeader leader = Plain(document);
            leader.Dimscale = 50.0;
            Annotate(document, leader);
            AddScale(document, Found(document), "1:100");
            document.Database.Cannoscale = "1:100";

            Annotate(document, Found(document), "No");

            Assert.Equal(DxfAnnotativeStates.False, Found(document).Annotative);
            Assert.Equal(100.0, Found(document).Dimscale, 9);
            Assert.Equal(Corner(250.0), Arrow(document, Found(document)), 3);
        }

        [Fact]
        public void AGripDraggedAtTheSecondScale_MovesThatScaleAlone_AndUndoRedoBringItBackAndAgain()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(false);
            DxfLeader leader = Plain(document);
            leader.Dimscale = 50.0;
            Annotate(document, leader);
            AddScale(document, Found(document), "1:100");
            document.Database.Cannoscale = "1:100";
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(leader.Handle));

            CadEditResult moved = CadGrips.Drag(document, leader.Handle, grips.Last().Index, P(900, 800));

            Assert.True(moved.Succeeded);
            GeoPoint2 End() => CadGrips.Of(document.FindEntity(leader.Handle)).Last().Point;
            Near(P(900, 800), End(), 1E-6);
            document.Database.Cannoscale = "1:50";
            Near(P(800, 800), End(), 1E-6);
            document.Database.Cannoscale = "1:100";
            Near(P(900, 800), End(), 1E-6);
            document.Undo();
            Near(P(800, 800), End(), 1E-6);
            document.Redo();
            Near(P(900, 800), End(), 1E-6);
        }

        [Fact]
        public void TheLeaderCommandOfAnAnnotativeStyle_MakesAnAnnotativeLeader()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();

            Run(Session(document), "LEADER", P(0, 0), P(800, 800), Enter, "words", Enter);

            DxfLeader leader = Found(document);
            Assert.Equal(DxfAnnotativeStates.True, leader.Annotative);
            Assert.Equal(DxfAnnotativeStates.True, Assert.Single(All<DxfMText>(document.ModelSpace)).Annotative);
            Assert.Equal(Corner(leader.Dimasz * 50.0), Arrow(document, leader), 3);
        }

        [Fact]
        public void TheHookOfTheCommandsLeader_IsAsLongAsTheArrowOfTheScaleShown_AndUAndRedoHoldIt()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            Run(Session(document), "LEADER", P(0, 0), P(200, 800), Enter, "words", Enter);
            DxfLeader leader = Found(document);
            double unit = leader.Dimasz;
            Assert.Equal(3, leader.NumVertices);

            double Hook()
            {
                IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(leader.Handle));
                return grips[2].Point.X - grips[1].Point.X;
            }

            Assert.Equal(unit * 50.0, Hook(), 6);
            AddScale(document, leader, "1:100");
            document.Database.Cannoscale = "1:100";
            Assert.Equal(unit * 100.0, Hook(), 6);
            Assert.Equal(200.0, CadGrips.Of(document.FindEntity(leader.Handle))[2].Point.X, 6);
            document.Undo();
            document.Database.Cannoscale = "1:50";
            Assert.Equal(unit * 50.0, Hook(), 6);
            document.Redo();
            AssertReopens(document);
        }

        [Fact]
        public void LispMakesItAnnotativeAndUnmakesIt_AndItIsSavedAsDxfAndDwg()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(false);
            DxfLeader leader = Plain(document);
            CadCommandSession session = Session(document);
            session.Feed("(vl-load-com)");
            string name = "(handent \"" + leader.Handle + "\")";

            session.Feed("(setpropertyvalue " + name + " \"Annotative\" 1)");
            Assert.Equal(DxfAnnotativeStates.True, Found(document).Annotative);
            AssertReopens(document);
            session.Feed("(setpropertyvalue " + name + " \"Annotative\" 0)");
            Assert.Equal(DxfAnnotativeStates.False, Found(document).Annotative);

            // Properties, one undo step each.
            Assert.True(CadPropertyEditor.Set(document, new[] { leader.Handle }, "Annotative", "Yes").Succeeded);
            Assert.True(CadPropertyEditor.Set(document, new[] { leader.Handle }, "Annotative", "No").Succeeded);
            document.Undo();
            Assert.Equal(DxfAnnotativeStates.True, Found(document).Annotative);
            document.Redo();
            Assert.Equal(DxfAnnotativeStates.False, Found(document).Annotative);
        }

        private static CadDocument TwoScales(out string handle) => TwoScales(out handle, out _);

        // With a plain leader beside it, from (0, -3000).
        private static CadDocument TwoScales(out string handle, out string other)
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(false);
            var plain = new DxfLeader();
            plain.AppendVertex(new GeoPoint3(0, -3000, 0));
            plain.AppendVertex(new GeoPoint3(800, -2200, 0));
            document.Database.ModelSpace.AppendEntity(plain);
            other = plain.Handle;
            DxfLeader leader = Plain(document);
            leader.Dimscale = 50.0;
            Annotate(document, leader);
            AddScale(document, (DxfLeader)document.FindEntity(leader.Handle), "1:100");
            document.Database.Cannoscale = "1:100";
            handle = leader.Handle;
            return document;
        }

        private static GeoPoint2 Tip(CadDocument document, string handle, string scale)
        {
            document.Database.Cannoscale = scale;
            return CadGrips.Of(document.FindEntity(handle))[0].Point;
        }

        // AutoCAD 2021: a window about the arrow stretched at 1:100 moves it there alone, 1:50 keeps its points.
        [Fact]
        public void StretchedAtTheSecondScale_ItsArrowMovesThereAlone()
        {
            CadDocument document = TwoScales(out string handle);

            Run(Session(document), "STRETCH", "C", P(20, 20), P(-20, -20), Enter, P(0, 0), P(-100, 0));

            Near(P(-100, 0), Tip(document, handle, "1:100"), 1E-6);
            Near(P(0, 0), Tip(document, handle, "1:50"), 1E-6);
            document.Database.Cannoscale = "1:100";
            document.Undo();
            Near(P(0, 0), Tip(document, handle, "1:100"), 1E-6);
            document.Redo();
            Near(P(-100, 0), Tip(document, handle, "1:100"), 1E-6);

            // Moved after, each scale goes by the same way from where it stands.
            Run(Session(document), "MOVE", new[] { handle }, Enter, P(0, 0), P(10, 0));

            Near(P(-90, 0), Tip(document, handle, "1:100"), 1E-6);
            Near(P(10, 0), Tip(document, handle, "1:50"), 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void APlainLeader_IsStretchedByTheVertexInTheWindow()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(false);
            DxfLeader leader = Plain(document);

            Run(Session(document), "STRETCH", "C", P(820, 820), P(780, 780), Enter, P(0, 0), P(100, 0));

            var stretched = (DxfLeader)document.FindEntity(leader.Handle);
            Near(new GeoPoint3(0, 0, 0), stretched.VertexAt(0), 1E-6);
            Near(new GeoPoint3(900, 800, 0), stretched.VertexAt(1), 1E-6);
        }

        // AutoCAD 2021: the line a leader is tied to moved by (-50, 30) takes the arrow with it at 1:50 and at 1:100.
        [Fact]
        public void TheObjectItIsTiedToMoved_TakesTheArrowOfEveryScale()
        {
            CadDocument document = TwoScales(out string handle);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, -500, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Regen();
            typeof(DxfDimension)
                .GetMethod("Tie", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                .Invoke(
                    null,
                    new object[]
                    {
                        (DxfLeader)document.FindEntity(handle),
                        new List<DxfOsnapPointRef>
                        {
                            new DxfOsnapPointRef(
                                0,
                                DxfOsnapType.StartPoint,
                                line.Handle,
                                0,
                                0.0,
                                line.StartPoint,
                                null
                            ),
                        },
                    }
                );

            Run(Session(document), "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(-50, 30));

            Near(P(-50, 30), Tip(document, handle, "1:100"), 1E-6);
            Near(P(-50, 30), Tip(document, handle, "1:50"), 1E-6);
        }

        // AutoCAD 2021 (setpropertyvalue DimensionStyle): a style that is not annotative takes the leader out of annotation with
        // the DIMSCALE of the current scale, and an annotative one makes it annotative again.
        [Theory]
        [InlineData("Properties")]
        [InlineData("-DIMSTYLE")]
        public void ADimensionStyleGiven_MakesTheLeaderAnnotativeOrNotAsTheStyleIs(string way)
        {
            CadDocument document = TwoScales(out string handle);
            document.Database.DimStyleTable["Annotative"].Annotative = DxfAnnotativeStates.True;
            document.Database.DimStyleTable["Annotative"].Dimasz = 2.5;
            // Properties keeps what the leader shows; -DIMSTYLE Apply writes the style's own DIMSCALE, 1.
            double scale = way == "Properties" ? 100.0 : 1.0;

            DxfLeader Given() => (DxfLeader)document.FindEntity(handle);

            void Give(string style)
            {
                if (way == "Properties")
                {
                    Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Dim style", style).Succeeded);
                }
                else
                {
                    Run(Session(document), "-DIMSTYLE", "R", style, "-DIMSTYLE", "A", new[] { handle }, Enter);
                }
            }

            Give("Standard");

            Assert.Equal(DxfAnnotativeStates.False, Given().Annotative);
            Assert.Equal(scale, Given().Dimscale, 9);
            Assert.Equal(Corner(2.5 * scale), Arrow(document, Given()), 3);

            Give("Annotative");

            Assert.Equal(DxfAnnotativeStates.True, Given().Annotative);
            Assert.Equal(Corner(250.0), Arrow(document, Given()), 3);
            document.Undo();
            Assert.Equal(DxfAnnotativeStates.False, Given().Annotative);
        }

        // As AutoCAD 2021 measured: MOVE, SCALE, ROTATE and MIRROR take the points of every scale, the sizes kept.
        [Fact]
        public void MovedScaledAndMirrored_EveryScaleGoesWithIt_AndCopiedToo()
        {
            CadDocument document = TwoScales(out string handle);
            CadCommandSession session = Session(document);

            Run(session, "MOVE", new[] { handle }, Enter, P(0, 0), P(100, 0));
            Run(session, "SCALE", new[] { handle }, Enter, P(0, 0), "2");
            Run(session, "MIRROR", new[] { handle }, Enter, P(0, 0), P(0, 100), "Y");
            Run(session, "COPY", new[] { handle }, Enter, P(0, 0), P(0, 3000), Enter);

            Near(P(-200, 0), Tip(document, handle, "1:100"), 1E-6);
            Near(P(-200, 0), Tip(document, handle, "1:50"), 1E-6);
            DxfLeader copy = All<DxfLeader>(document.ModelSpace).Last();
            Near(P(-200, 3000), Tip(document, copy.Handle, "1:100"), 1E-6);
            Near(P(-200, 3000), Tip(document, copy.Handle, "1:50"), 1E-6);
            Assert.Equal(DxfAnnotativeStates.True, copy.Annotative);
            AssertReopens(document);
        }

        [Fact]
        public void MatchPropertiesPassesAnnotativeOnAndOff()
        {
            CadDocument document = TwoScales(out string handle, out string other);
            CadCommandSession session = Session(document);

            Run(session, "MATCHPROP", new[] { handle }, new[] { other }, Enter);

            Assert.Equal(DxfAnnotativeStates.True, ((DxfLeader)document.FindEntity(other)).Annotative);
            document.Undo();
            Assert.Equal(DxfAnnotativeStates.False, ((DxfLeader)document.FindEntity(other)).Annotative);

            // From the plain one, the annotative leader is taken out of annotation, as AutoCAD 2021 takes it.
            Run(session, "MATCHPROP", new[] { other }, new[] { handle }, Enter);

            Assert.Equal(DxfAnnotativeStates.False, ((DxfLeader)document.FindEntity(handle)).Annotative);
        }

        // Each viewport shows the leader by the points and sizes of its own scale.
        [Fact]
        public void ViewportsOfTwoScales_ShowEachItsArrow()
        {
            CadDocument document = TwoScales(out string handle);
            document.Database.Cannoscale = "1:1";
            DxfDatabase db = document.Database;
            var layout = new DxfLayout { LayoutName = "Plan" };
            layout.AddToLayoutDictionary(db, null);
            layout.Initialize();

            foreach ((double x, double height) in new[] { (100.0, 5000.0), (300.0, 10000.0) })
            {
                var viewport = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(x, 100, 0),
                    Width = 100,
                    Height = 100,
                };
                layout.BlockTableRecord.AppendEntity(viewport);
                viewport.ViewCenter = new GeoPoint2(400, 400);
                viewport.ViewHeight = height;
                viewport.On = true;
            }

            var builder = new DisplayBuilder(db);
            builder.Build(db.ModelSpace, true);
            DisplayList2 sheet = builder.Build(layout.BlockTableRecord, false);

            double[] arrows = sheet
                .Items.OfType<DisplayViewport2>()
                .OrderBy(v => v.Scale)
                .Select(v =>
                {
                    double[] ring = v
                        .Model.Items.OfType<DisplayFill2>()
                        .Where(f => f.Handle == handle)
                        .SelectMany(f => f.Rings)
                        .Single();
                    // The longest side of the arrow is from its tip to a corner.
                    GeoPoint2[] corners = Enumerable
                        .Range(0, ring.Length / 2)
                        .Select(i => new GeoPoint2(ring[2 * i], ring[2 * i + 1]))
                        .ToArray();
                    return corners.Max(a => corners.Max(b => a.DistanceTo(b)));
                })
                .ToArray();
            Assert.Equal(Corner(250.0), arrows[0], 3);
            Assert.Equal(Corner(125.0), arrows[1], 3);
        }

        // AutoCAD 2021: Arrow size is the sheet's, so both scales take it, their points kept.
        [Fact]
        public void TheArrowSizeAndTheSplineOfProperties_TellEveryScale()
        {
            CadDocument document = TwoScales(out string handle);

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Arrow size", "5").Succeeded);
            DxfLeader leader = (DxfLeader)document.FindEntity(handle);
            Assert.Equal(Corner(500.0), Arrow(document, leader), 3);
            document.Database.Cannoscale = "1:50";
            Assert.Equal(Corner(250.0), Arrow(document, leader), 3);
            document.Database.Cannoscale = "1:100";

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Type", "Spline").Succeeded);
            leader = (DxfLeader)document.FindEntity(handle);
            Assert.Equal(DxfAnnotativeStates.True, leader.Annotative);
            Near(P(800, 800), CadGrips.Of(leader).Last().Point, 1E-6);
            AssertReopens(document);
        }
    }
}
