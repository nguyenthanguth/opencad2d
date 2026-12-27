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
    public sealed class C37AnnotativeLeaderTests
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
    }
}
