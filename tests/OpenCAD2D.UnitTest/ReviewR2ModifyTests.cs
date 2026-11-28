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
    /// Faults of the core modify commands found in the full review of 2026-11-28: a Shift pick of the second object in FILLET
    /// and CHAMFER, the handle kept by LENGTHEN, TRIM and BREAK, and REVERSE of a closed simple polyline.
    /// </summary>
    public class ReviewR2ModifyTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private static CadDocument Drawing(params string[] entities) =>
            CadDocument.From(TestDrawings.Drawing(string.Empty, string.Empty, entities), "reviewr2.dxf");

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument TwoCrossingLines() =>
            Drawing(TestDrawings.Line(-50, 0, 100, 0, handle: "B1"), TestDrawings.Line(0, -50, 0, 100, handle: "B2"));

        [Fact]
        public void FilletWithShiftOnTheSecondObject_MakesASharpCornerWhateverTheRadius()
        {
            CadDocument document = TwoCrossingLines();

            CadCommandSession session = Start(document, "F", "R", "10", P(60, 0));
            session.Feed(P(0, 60), true);

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfArc>(document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "B1").StartPoint);
            Near(new GeoPoint3(100, 0, 0), Entity<DxfLine>(document, "B1").EndPoint);
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "B2").StartPoint);
            Assert.Equal(10.0, document.Database.Filletrad);
        }

        [Fact]
        public void FilletWithoutShift_StillRoundsAtTheRadius()
        {
            CadDocument document = TwoCrossingLines();

            Start(document, "F", "R", "10", P(60, 0), P(0, 60));

            Assert.Equal(10.0, Assert.Single(All<DxfArc>(document.ModelSpace)).Radius, 9);
        }

        [Fact]
        public void ChamferWithShiftOnTheSecondObject_MakesASharpCornerWhateverTheDistances()
        {
            CadDocument document = TwoCrossingLines();

            CadCommandSession session = Start(document, "CHA", "D", "5", "5", P(60, 0));
            session.Feed(P(0, 60), true);

            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "B1").StartPoint);
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "B2").StartPoint);
            Assert.Equal(5.0, document.Database.Chamfera);
            Assert.Equal(5.0, document.Database.Chamferb);
        }

        [Fact]
        public void ChamferWithoutShift_StillCutsAtTheDistances()
        {
            CadDocument document = TwoCrossingLines();

            Start(document, "CHA", "D", "5", "5", P(60, 0), P(0, 60));

            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count);
        }

        private static CadDocument InModel(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "reviewr2.dxf");
        }

        private static DxfPolyline Elbow()
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(10, 0), 0, 0, 0);
            polyline.AddVertexAt(2, P(10, 10), 0, 0, 0);
            return polyline;
        }

        [Fact]
        public void LengthenTotalShorter_OnAPolyline_KeepsItsHandle()
        {
            DxfPolyline polyline = Elbow();
            CadDocument document = InModel(polyline);
            string handle = polyline.Handle;

            Start(document, "LEN", "T", "15", P(10, 9), Enter);

            DxfPolyline shorter = Entity<DxfPolyline>(document, handle);
            Assert.Equal(3, shorter.NumberOfVertices);
            Near(P(0, 0), shorter.GetPoint2dAt(0));
            Near(P(10, 0), shorter.GetPoint2dAt(1));
            Near(P(10, 5), shorter.GetPoint2dAt(2));
            Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(document.Undo());
            Assert.Equal(10.0, Entity<DxfPolyline>(document, handle).GetPoint2dAt(2).Y, 9);
        }

        [Fact]
        public void TrimOfAPolylineEnd_KeepsTheOriginalHandleForThePieceKept()
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 1.0, 1.0);
            polyline.AddVertexAt(1, P(100, 0), 0, 0, 0);
            DxfLine wall = new DxfLine(new GeoPoint3(50, -10, 0), new GeoPoint3(50, 10, 0));
            CadDocument document = InModel(polyline, wall);
            string handle = polyline.Handle;

            Start(document, "TR", P(80, 0), Enter);

            DxfPolyline kept = Entity<DxfPolyline>(document, handle);
            Assert.Equal(2, kept.NumberOfVertices);
            Near(P(0, 0), kept.GetPoint2dAt(0));
            Near(P(50, 0), kept.GetPoint2dAt(1));
            Assert.Equal(1.0, kept.GetStartWidthAt(0), 9);
            Assert.Single(All<DxfPolyline>(document.ModelSpace));
        }

        [Fact]
        public void BreakOfAPolylineInTwo_KeepsTheHandleForTheFirstPiece_AndTheSecondIsNew()
        {
            DxfPolyline polyline = Elbow();
            CadDocument document = InModel(polyline);
            string handle = polyline.Handle;

            Start(document, "BREAK", P(5, 0), P(10, 5));

            List<DxfPolyline> pieces = All<DxfPolyline>(document.ModelSpace);
            Assert.Equal(2, pieces.Count);
            DxfPolyline first = Entity<DxfPolyline>(document, handle);
            Assert.Equal(2, first.NumberOfVertices);
            Near(P(0, 0), first.GetPoint2dAt(0));
            Near(P(5, 0), first.GetPoint2dAt(1));
            DxfPolyline second = pieces.Single(p => p.Handle != handle);
            Near(P(10, 5), second.GetPoint2dAt(0));
            Near(P(10, 10), second.GetPoint2dAt(1));
        }

        [Fact]
        public void TrimOfAnEllipseAndASpline_KeepTheirHandles()
        {
            var ellipse = new DxfEllipse(new GeoPoint3(0, 0, 0), Up, new GeoVector3(20, 0, 0), 0.5, 0, 2 * Math.PI);
            CadDocument document = InModel(ellipse, new DxfLine(new GeoPoint3(-30, 0, 0), new GeoPoint3(30, 0, 0)));
            string handle = ellipse.Handle;

            Start(document, "TR", P(0, 10), Enter);

            DxfEllipse part = Entity<DxfEllipse>(document, handle);
            Assert.Equal(Math.PI, part.StartParam, 9);
            Assert.Equal(2 * Math.PI, part.EndParam, 9);

            var spline = new DxfSpline(
                2,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(50, 100, 0), new GeoPoint3(100, 0, 0) },
                new[] { 0.0, 0, 0, 1, 1, 1 },
                null,
                0,
                0
            );
            document = InModel(spline, new DxfLine(new GeoPoint3(-10, 25, 0), new GeoPoint3(110, 25, 0)));
            handle = spline.Handle;

            Start(document, "TR", P(50, 50), Enter);

            List<DxfSpline> pieces = All<DxfSpline>(document.ModelSpace);
            Assert.Equal(2, pieces.Count);
            DxfSpline first = Entity<DxfSpline>(document, handle);
            Near(new GeoPoint3(0, 0, 0), first.StartPoint, 1E-9);
            Assert.Equal(25.0, first.EndPoint.Y, 6);
        }

        [Fact]
        public void AClosedSimplePolyline_IsReversedWithItsFirstVertexLast_AsALightweightOneIs()
        {
            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0) },
                0.0,
                true,
                0,
                0,
                new[] { 0.5, 0.0, 0.0 }
            );
            CadDocument document = InModel(heavy);
            string handle = heavy.Handle;

            Run(Session(document), "REVERSE", new[] { handle }, Enter);

            DxfPolyline2d turned = Entity<DxfPolyline2d>(document, handle);
            List<DxfVertex2d> vertices = turned.ToList();
            Assert.Equal(3, vertices.Count);
            Near(new GeoPoint3(10, 10, 0), vertices[0].Position);
            Near(new GeoPoint3(10, 0, 0), vertices[1].Position);
            Near(new GeoPoint3(0, 0, 0), vertices[2].Position);
            Assert.Equal(-0.5, vertices[1].Bulge, 9);
            Assert.Equal(0.0, vertices[0].Bulge, 9);
            Assert.Equal(0.0, vertices[2].Bulge, 9);
        }

        [Fact]
        public void TrimOfAFitSplineMiddle_KeepsTheFitPointsOfBothPieces_AndTheHandleOfTheFirst()
        {
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(30, 40, 0),
                    new GeoPoint3(60, 0, 0),
                    new GeoPoint3(100, 30, 0),
                },
                3,
                0.0
            );
            CadDocument document = InModel(
                spline,
                new DxfLine(new GeoPoint3(30, -20, 0), new GeoPoint3(30, 60, 0)),
                new DxfLine(new GeoPoint3(70, -20, 0), new GeoPoint3(70, 60, 0))
            );
            string handle = spline.Handle;
            string start = document.Database.ToText();

            Start(document, "TR", P(60, 0), Enter);

            List<DxfSpline> pieces = All<DxfSpline>(document.ModelSpace);
            Assert.Equal(2, pieces.Count);
            DxfSpline first = Entity<DxfSpline>(document, handle);
            Assert.True(first.HasFitData);
            Assert.True(pieces.Single(p => p.Handle != handle).HasFitData);
            Near(new GeoPoint3(0, 0, 0), first.StartPoint, 1E-6);
            Assert.Equal(30.0, first.EndPoint.X, 6);
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }
    }
}
