using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// FILLET of a line and a closed polyline (fix3-fb2, CMD-08), measured in AutoCAD 2021's accoreconsole: a closed LWPOLYLINE
    /// (0, 0), (100, 0), (100, 100), (0, 100) and a LINE (50, -50) to (50, 50) crossing its bottom side at (50, 0), radius 5.
    /// The polyline and the line become one open polyline (the vertex lists below are AutoCAD's own); with the trim off the
    /// polyline stays closed with its four sides, the line stays whole, and the fillet is an ARC beside them.
    /// </summary>
    public sealed class FilletClosedPolylineTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static CadDocument Plate(out DxfPolyline polyline, out DxfLine line)
        {
            CadDocument document = Blank();
            polyline = new DxfPolyline(4) { Closed = true };
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            document.Database.ModelSpace.AppendEntity(polyline);
            line = new DxfLine(new GeoPoint3(50, -50, 0), new GeoPoint3(50, 50, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return document;
        }

        /// <summary>The polyline as "closed; x,y,bulge; ..." to four decimals.</summary>
        private static string Shape(DxfPolyline polyline) =>
            (polyline.Closed ? "closed" : "open")
            + "; "
            + string.Join(
                "; ",
                Enumerable
                    .Range(0, polyline.NumberOfVertices)
                    .Select(i =>
                    {
                        GeoPoint2 p = polyline.GetPoint2dAt(i);
                        return string.Format(
                            CultureInfo.InvariantCulture,
                            "{0:0.####},{1:0.####},{2:0.####}",
                            p.X + 0.0,
                            p.Y + 0.0,
                            polyline.GetBulgeAt(i) + 0.0
                        );
                    })
            );

        private static void Fillet(
            CadDocument document,
            bool lineFirst,
            GeoPoint2 onPolyline,
            GeoPoint2 onLine,
            bool trim
        )
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            Run(session, "FILLET", "R", "5");
            Run(session, "FILLET");

            if (!trim)
            {
                Run(session, "T", "N");
            }

            Run(session, lineFirst ? onLine : onPolyline, lineFirst ? onPolyline : onLine);
        }

        [Theory]
        // AutoCAD 2021, accoreconsole: the picks on the polyline, then on the line, and the polyline it leaves.
        [InlineData(20, 0, 50, -30, false, "open; 0,0,0; 45,0,-0.4142; 50,-5,0; 50,-50,0")]
        [InlineData(80, 0, 50, -30, false, "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0")]
        [InlineData(20, 0, 50, 30, false, "open; 0,0,0; 45,0,0.4142; 50,5,0; 50,50,0")]
        [InlineData(80, 0, 50, 30, false, "open; 50,50,0; 50,5,0.4142; 55,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0")]
        [InlineData(20, 0, 50, -30, true, "open; 0,0,0; 45,0,-0.4142; 50,-5,0; 50,-50,0")]
        [InlineData(80, 0, 50, 30, true, "open; 50,50,0; 50,5,0.4142; 55,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0")]
        public void ALineAndAClosedPolylineFilleted_BecomeOneOpenPolylineAsInAutoCad(
            double px,
            double py,
            double lx,
            double ly,
            bool lineFirst,
            string expected
        )
        {
            CadDocument document = Plate(out _, out _);

            Fillet(document, lineFirst, P(px, py), P(lx, ly), true);

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Empty(All<DxfArc>(document.ModelSpace));
            DxfPolyline result = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(expected, Shape(result));
        }

        [Theory]
        // The same plate left open (the last side, (0, 100) to (0, 0), not there) or with only three vertices.
        [InlineData(3, 20, 0, 50, -30, false, "open; 0,0,0; 45,0,-0.4142; 50,-5,0; 50,-50,0")]
        [InlineData(3, 80, 0, 50, -30, false, "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0")]
        [InlineData(3, 80, 0, 50, 30, true, "open; 50,50,0; 50,5,0.4142; 55,0,0; 100,0,0; 100,100,0")]
        [InlineData(4, 80, 0, 50, -30, false, "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0; 0,100,0")]
        public void ALineAndAnOpenPolylineFilleted_BecomeOneOpenPolylineInThePolylinesOwnDirection_AsInAutoCad(
            int vertices,
            double px,
            double py,
            double lx,
            double ly,
            bool lineFirst,
            string expected
        )
        {
            CadDocument document = Plate(out DxfPolyline polyline, out _);

            while (polyline.NumberOfVertices > vertices)
            {
                polyline.RemoveVertexAt(polyline.NumberOfVertices - 1);
            }

            polyline.Closed = false;

            Fillet(document, lineFirst, P(px, py), P(lx, ly), true);

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            DxfPolyline result = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(expected, Shape(result));
        }

        [Theory]
        // CHAMFER D 5 7 on the same plate: the first object picked takes 5, the second 7.
        [InlineData(20, 0, 50, -30, false, "open; 0,0,0; 45,0,0; 50,-7,0; 50,-50,0")]
        [InlineData(80, 0, 50, -30, false, "open; 50,-50,0; 50,-7,0; 55,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0")]
        [InlineData(80, 0, 50, 30, true, "open; 50,50,0; 50,5,0; 57,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0")]
        public void AChamferOfALineAndAClosedPolyline_LeavesWhatAFilletLeaves_AsInAutoCad(
            double px,
            double py,
            double lx,
            double ly,
            bool lineFirst,
            string expected
        )
        {
            CadDocument document = Plate(out _, out _);
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;

            Run(session, "CHAMFER", "D", "5", "7");
            Run(session, "CHAMFER");
            Run(session, lineFirst ? P(lx, ly) : P(px, py), lineFirst ? P(px, py) : P(lx, ly));

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            DxfPolyline result = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(expected, Shape(result));
        }

        private static DxfPolyline AddPolyline(CadDocument document, bool closed, params (double X, double Y)[] points)
        {
            var polyline = new DxfPolyline(points.Length) { Closed = closed };

            for (int i = 0; i < points.Length; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2(points[i].X, points[i].Y), 0.0, 0.0, 0.0);
            }

            document.Database.ModelSpace.AppendEntity(polyline);
            return polyline;
        }

        private static readonly (double X, double Y)[] Square = { (0, 0), (100, 0), (100, 100), (0, 100) };
        private static readonly (double X, double Y)[] OpenL = { (0, 0), (100, 0), (100, 100) };
        private static readonly (double X, double Y)[] Up = { (50, -50), (50, -20) };
        private static readonly (double X, double Y)[] Down = { (50, -20), (50, -50) };

        [Theory]
        // AutoCAD 2021, accoreconsole, two different polylines, R5, picks typed in a zoomed view: the first object picked
        // (kept in the direction it runs), its pick, the second object, its pick, and the polyline left.
        [InlineData("square", 20, 0, "up", 50, -40, "open; 0,0,0; 45,0,-0.4142; 50,-5,0; 50,-50,0")]
        [InlineData(
            "square",
            80,
            0,
            "up",
            50,
            -40,
            "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0"
        )]
        [InlineData(
            "up",
            50,
            -40,
            "square",
            80,
            0,
            "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0"
        )]
        [InlineData("up", 50, -40, "square", 20, 0, "open; 50,-50,0; 50,-5,0.4142; 45,0,0; 0,0,0")]
        [InlineData("openl", 80, 0, "up", 50, -40, "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0")]
        [InlineData("openl", 80, 0, "down", 50, -40, "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0")]
        [InlineData("down", 50, -40, "openl", 80, 0, "open; 100,100,0; 100,0,0; 55,0,0.4142; 50,-5,0; 50,-50,0")]
        [InlineData("square", 20, 0, "down", 50, -40, "open; 0,0,0; 45,0,-0.4142; 50,-5,0; 50,-50,0")]
        [InlineData(
            "square",
            80,
            0,
            "down",
            50,
            -40,
            "open; 50,-50,0; 50,-5,-0.4142; 55,0,0; 100,0,0; 100,100,0; 0,100,0; 0,0,0"
        )]
        public void TwoPolylinesFilleted_BecomeOnePolylineAsInAutoCad_WhenOneIsClosedToo(
            string first,
            double fx,
            double fy,
            string second,
            double sx,
            double sy,
            string expected
        )
        {
            CadDocument document = Blank();
            DxfPolyline Make(string name) =>
                name == "square" ? AddPolyline(document, true, Square)
                : name == "openl" ? AddPolyline(document, false, OpenL)
                : name == "up" ? AddPolyline(document, false, Up)
                : AddPolyline(document, false, Down);
            DxfPolyline a = Make(first);
            Make(second);
            string handle = a.Handle;
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;

            Run(session, "FILLET", "R", "5");
            Run(session, "FILLET");
            Run(session, P(fx, fy), P(sx, sy));

            DxfPolyline result = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(expected, Shape(result));
            Assert.Equal(handle, result.Handle);
        }

        [Fact]
        public void TheFilletOfALineAndAClosedPolyline_KeepsThePolylinesHandleLayerAndXData_AndIsOneUndoStep()
        {
            CadDocument document = Plate(out DxfPolyline polyline, out DxfLine line);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            polyline.Layer = "A";
            polyline.XData = new[] { new DxfTypedValue(1001, "FB2APP"), new DxfTypedValue(1000, "kept") };
            string handle = polyline.Handle;
            string lineHandle = line.Handle;
            string before = Shape(polyline);

            Fillet(document, false, P(80, 0), P(50, -30), true);

            DxfPolyline result = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(handle, result.Handle);
            Assert.Equal("A", result.Layer);
            Assert.Contains(result.GetXDataForApplication("FB2APP"), v => v.TypeCode == 1000 && v.Value == "kept");
            Assert.Empty(All<DxfLine>(document.ModelSpace));

            Assert.True(document.Undo());

            DxfPolyline back = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(handle, back.Handle);
            Assert.Equal(before, Shape(back));
            Assert.Equal(lineHandle, Assert.Single(All<DxfLine>(document.ModelSpace)).Handle);
            Assert.Empty(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void WithTheTrimOff_ThePolylineStaysClosedWithItsFourSides_TheLineStaysWhole_AndTheFilletIsAnArc()
        {
            CadDocument document = Plate(out _, out _);

            Fillet(document, false, P(20, 0), P(50, -30), false);

            DxfPolyline result = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal("closed; 0,0,0; 100,0,0; 100,100,0; 0,100,0", Shape(result));
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(50, -50, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(50, 50, 0), line.EndPoint, 1E-6);
            DxfArc arc = Assert.Single(All<DxfArc>(document.ModelSpace));
            Assert.Equal(5.0, arc.Radius, 6);
            Near(new GeoPoint3(45, -5, 0), arc.Center, 1E-6);
        }
    }
}
