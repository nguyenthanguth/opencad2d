using System;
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
    /// The dimensional constraints on an arc segment of a polyline, with the numbers AutoCAD 2021 came to (accoreconsole,
    /// 2026-12-28). The polyline runs from (100, 0) by an arc of bulge 0.5 to (140, 30), of centre (108.75, 30) and radius
    /// 31.25, and straight on to (170, 0).
    /// </summary>
    public sealed class ConstraintArcDimensionAcadTests : IDisposable
    {
        private static readonly GeoPoint2 OnArc = P(127.5, 5);

        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession, DxfPolyline) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(100, 0), 0.5, 0, 0);
            polyline.AddVertexAt(1, P(140, 30), 0, 0, 0);
            polyline.AddVertexAt(2, P(170, 0), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(polyline);
            return (document, session, polyline);
        }

        private static void Arc(DxfPolyline polyline, double x0, double y0, double x1, double y1, double bulge)
        {
            Near(P(x0, y0), polyline.GetPoint2dAt(0), 2E-3);
            Near(P(x1, y1), polyline.GetPoint2dAt(1), 2E-3);
            Assert.Equal(bulge, polyline.GetBulgeAt(0), 3);
            Near(P(170, 0), polyline.GetPoint2dAt(2), 2E-3);
        }

        private static CadDimConstraint Only(CadDocument document) =>
            Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Dimensional);

        private static double Value(CadDocument document, string name) =>
            CadConstraints.Open(document, document.ModelSpace).Set.Parameter(name).Value;

        [Theory]
        [InlineData("DCRADIUS", "rad1", 31.25, "40", 1.0)]
        [InlineData("DCDIAMETER", "dia1", 62.5, "80", 2.0)]
        public void ARadiusOrDiameter_IsMeasured_AndGrowsTheArcAboutItsCentre(
            string command,
            string name,
            double measured,
            string typed,
            double factor
        )
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();

            Run(session, command, OnArc, P(130, -5), Enter);

            Only(document);
            Assert.Equal(measured, Value(document, name), 9);
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Assert.StartsWith(
                name + "=" + measured.ToString(System.Globalization.CultureInfo.InvariantCulture),
                dimension.DimensionText
            );

            Run(session, "-PARAMETERS", "E", name, typed);

            Assert.Equal(40.0 * factor, Value(document, name), 9);
            Arc(polyline, 97.55, -8.4, 148.75, 30, 0.5);
        }

        [Fact]
        public void ARadius_FollowsAnExpression()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();
            Run(session, "DCRADIUS", OnArc, P(130, -5), Enter);
            Run(session, "-PARAMETERS", "N", "u1", "16");

            Run(session, "-PARAMETERS", "E", "rad1", "u1*2");

            Assert.Equal(32.0, Value(document, "rad1"), 9);
            Arc(polyline, 99.79, -0.72, 140.75, 30, 0.5);
        }

        [Fact]
        public void ARadius_HoldsWhileAVertexIsStretched_AndGoesWithAMove()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();
            Run(session, "DCRADIUS", OnArc, P(130, -5), Enter);

            Run(session, "STRETCH", "C", P(139, 29), P(141, 31), Enter, P(0, 0), P(4, 7));

            Arc(polyline, 100, 0, 144, 37, 0.6606);

            Run(session, "MOVE", new[] { polyline.Handle }, Enter, P(0, 0), P(5, -6));

            Near(P(105, -6), polyline.GetPoint2dAt(0), 2E-3);
            Assert.Equal(31.25, Value(document, "rad1"), 9);
        }

        [Fact]
        public void AnAngle_IsTheArcsSweep_AndTurnsItsEndAboutTheCentre()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();

            Run(session, "DCANGULAR", OnArc, P(130, -5), Enter);

            Only(document);
            Assert.Equal(106.260204708, Value(document, "ang1"), 6);

            Run(session, "-PARAMETERS", "E", "ang1", "90");

            Arc(polyline, 100, 0, 138.75, 21.25, 0.4142);
        }

        [Fact]
        public void AnAngle_OfAClockwiseArc_TurnsItsEndToo()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();
            polyline.SetBulgeAt(0, -0.5);

            Run(session, "DCANGULAR", P(112.5, 25), P(110, 40), Enter);

            Assert.Equal(106.260204708, Value(document, "ang1"), 6);

            Run(session, "-PARAMETERS", "E", "ang1", "90");

            Arc(polyline, 100, 0, 131.25, 31.25, -0.4142);
        }

        [Theory]
        [InlineData("DCLINEAR", 40.0, 160, 30, 1.0)]
        [InlineData("DCALIGNED", 50.0, 148, 36, 0.75)]
        public void ADistanceOfTheArcsEnds_KeepsTheRadiusWhereItCan(
            string command,
            double measured,
            double x,
            double y,
            double bulge
        )
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();

            Run(session, command, "Object", OnArc, P(120, -25), Enter);

            Assert.Equal(measured, Value(document, "d1"), 9);

            Run(session, "-PARAMETERS", "E", "d1", "60");

            Arc(polyline, 100, 0, x, y, bulge);
        }

        [Fact]
        public void AnAlignedOfTwoPickedEnds_IsTheChord()
        {
            (CadDocument document, CadCommandSession session, _) = Start();

            Run(session, "DCALIGNED", P(100.5, 0.3), P(139.6, 29.8), P(110, 30), Enter);

            Assert.Equal(50.0, Value(document, "d1"), 9);
        }

        [Fact]
        public void ARadiusOfAClosedPolylinesEnd_GrowsItAboutItsCentre()
        {
            (CadDocument document, CadCommandSession session, _) = Start();
            var capsule = new DxfPolyline { Closed = true };
            capsule.AddVertexAt(0, P(0, 100), 0, 0, 0);
            capsule.AddVertexAt(1, P(60, 100), 1, 0, 0);
            capsule.AddVertexAt(2, P(60, 130), 0, 0, 0);
            capsule.AddVertexAt(3, P(0, 130), 1, 0, 0);
            document.Database.ModelSpace.AppendEntity(capsule);
            Run(session, "DCRADIUS", P(75, 115), P(85, 115), Enter);

            Run(session, "-PARAMETERS", "E", "rad1", "25");

            Near(P(60, 90), capsule.GetPoint2dAt(1), 2E-3);
            Near(P(60, 140), capsule.GetPoint2dAt(2), 2E-3);
            Near(P(0, 100), capsule.GetPoint2dAt(0), 2E-3);
            Near(P(0, 130), capsule.GetPoint2dAt(3), 2E-3);
        }

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1032", ".dwg")]
        public void ARadius_IsSavedAndReadAgain_AndUndone(string version, string extension)
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();
            Run(session, "DCRADIUS", OnArc, P(130, -5), Enter);
            Run(session, "-PARAMETERS", "E", "rad1", "40");
            Assert.True(document.Undo());
            Arc(document.ModelSpace.Block.OfType<DxfPolyline>().Single(), 100, 0, 140, 30, 0.5);
            Assert.True(document.Redo());
            Arc(document.ModelSpace.Block.OfType<DxfPolyline>().Single(), 97.55, -8.4, 148.75, 30, 0.5);

            string folder = Path.Combine(Path.GetTempPath(), "opencad2d-arcdim-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "arc" + extension);
                document.SaveAs(path, version, null);
                CadDocument read = CadDocument.From(CadDrawingFile.Open(path), path);
                CadCommandSession again = Session(read);
                Assert.Equal(40.0, Value(read, "rad1"), 9);
                Run(again, "-PARAMETERS", "E", "rad1", "31.25");
                Arc(read.ModelSpace.Block.OfType<DxfPolyline>().Single(), 100, 0, 140, 30, 0.5);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ARadius_IsHeldWhileAGripIsDragged_AndGoesWithThePolyline()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Start();
            Run(session, "DCRADIUS", OnArc, P(130, -5), Enter);

            Assert.True(CadGrips.Drag(document, polyline.Handle, 1, P(144, 37)).Succeeded);

            Arc(polyline, 100, 0, 144, 37, 0.6606);

            Run(session, "ERASE", new[] { polyline.Handle }, Enter);

            Assert.Empty(CadConstraints.Open(document, document.ModelSpace).Set.Dimensional);
            Assert.DoesNotContain(document.ModelSpace.Block, e => !e.IsErased && e is DxfDimension);
        }

        // AutoCAD 2021 writes a line from the centre to each end of the arc whose sweep an angle holds, and drops the
        // constraint of a file that has one only.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnAngleOfASweep_IsWrittenWithALineToEachEnd(bool ofArc)
        {
            (CadDocument document, CadCommandSession session, _) = Start();
            GeoPoint2 pick = OnArc;

            if (ofArc)
            {
                document.Database.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(40, 80, 0), 15, 0, 2 * Math.PI / 3));
                pick = P(47.5, 92.9904);
            }

            Run(session, "DCANGULAR", pick, P(55, 100), Enter);

            string path = Path.Combine(Path.GetTempPath(), "opencad2d-sweep-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                document.SaveAs(path, "AC1032", null);
                string[] lines = File.ReadAllLines(path);
                Assert.Equal(6, lines.Count(l => l == "AcPointCurveConstraint"));
                Assert.Equal(2, lines.Count(l => l == "AcConstrained2PointsConstructionLine"));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
