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
    /// What the review of the helix bundle asked AutoCAD 2021's console: JOIN started by a routine, BREAK at points typed
    /// with a height, the heights of snaps in blocks whose objects lie at two levels, and EXTRIM of a helix.
    /// </summary>
    public class HelixReviewTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private static CadCommandSession Ready(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.SnapAperture = 0.3;
            Run(session, "(progn (vl-load-com) (setvar \"OSMODE\" 0) (setvar \"PROJMODE\" 1) (princ))");
            return session;
        }

        private static T Added<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static string Kinds(CadDocument document) =>
            string.Join(
                ",",
                document
                    .Database.ModelSpace.Select(e => e.GetType().Name.Substring(3).ToUpperInvariant())
                    .OrderBy(t => t, StringComparer.Ordinal)
            );

        private static string Set(params DxfEntity[] entities) =>
            entities.Aggregate("(ssadd)", (set, e) => "(ssadd (handent \"" + e.Handle + "\") " + set + ")");

        private static string Name(DxfEntity entity) => "(handent \"" + entity.Handle + "\")";

        // AutoCAD 2021: "Select source object:" is all a routine is asked first, and a line source takes lines only.
        [Theory]
        [InlineData("{line} {arc} \"\"", "ARC,LINE,LINE")]
        [InlineData("{arc} {line} \"\"", "ARC,LINE,LINE")]
        [InlineData("{line} {other} \"\"", "ARC,LINE")]
        [InlineData("{set} \"\"", "ARC,LINE,LINE")]
        [InlineData("{line} {set} \"\"", "ARC,LINE")]
        public void ARoutinesJoinTakesItsFirstObjectAsTheSource(string given, string left)
        {
            CadDocument document = Blank();
            DxfLine line = Added(document, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            DxfLine other = Added(document, new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(20, 0, 0)));
            DxfArc arc = Added(document, new DxfArc(new GeoPoint3(25, 0, 0), 5, Math.PI, 2 * Math.PI));
            CadCommandSession session = Ready(document);

            Run(
                session,
                "(command \"_.JOIN\" "
                    + given
                        .Replace("{line}", Name(line))
                        .Replace("{other}", Name(other))
                        .Replace("{arc}", Name(arc))
                        .Replace("{set}", Set(line, other))
                    + ")"
            );

            Assert.False(session.IsRunning);
            Assert.Equal(left, Kinds(document));
        }

        // Typed at the command line, the objects picked at once are still joined as before.
        [Fact]
        public void TypedJoinStillTakesSeveralAtOnce()
        {
            CadDocument document = Blank();
            DxfLine line = Added(document, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            DxfLine other = Added(document, new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(20, 0, 0)));
            CadCommandSession session = Ready(document);

            Run(session, "JOIN", new[] { line.Handle, other.Handle }, Enter);

            Assert.Equal("LINE", Kinds(document));
        }

        // AutoCAD 2021: the line from (0, 0, 0) to (100, 0, 100) broken at "80,0", "80,0,0" or "80,0,20" is cut at (80, 0, 80).
        [Theory]
        [InlineData("LINE", "80,0")]
        [InlineData("LINE", "80,0,0")]
        [InlineData("LINE", "80,0,20")]
        [InlineData("3DPOLY", "80,0,0")]
        public void ASlopingCurveIsBrokenWhereTheTypedPointIsSeenFromAbove(string kind, string typed)
        {
            CadDocument document = Blank();
            var from = new GeoPoint3(0, 0, 0);
            var to = new GeoPoint3(100, 0, 100);
            DxfCurve curve =
                kind == "LINE"
                    ? (DxfCurve)Added(document, new DxfLine(from, to))
                    : Added(document, new DxfPolyline3d(DxfPoly3dType.SimplePoly, new[] { from, to }, false));
            CadCommandSession session = Ready(document);

            Run(session, "(command \"_.BREAKATPOINT\" " + Name(curve) + " \"" + typed + "\")");

            List<DxfCurve> pieces = document.Database.ModelSpace.OfType<DxfCurve>().ToList();
            Assert.Equal(2, pieces.Count);
            Assert.Equal(80.0, Math.Min(pieces[0].EndPoint.X, pieces[1].EndPoint.X), 6);
            Assert.Equal(80.0, Math.Min(pieces[0].EndPoint.Z, pieces[1].EndPoint.Z), 6);
            Run(session, "U");
            Assert.Equal(100.0, Assert.Single(document.Database.ModelSpace.OfType<DxfCurve>()).EndPoint.Z, 6);
        }

        // AutoCAD 2021: a spline whose points stand at four heights is cut at the point of it nearest as seen from above.
        [Fact]
        public void ASplineAtSeveralHeightsIsBrokenWhereItIsSeenFromAbove()
        {
            CadDocument document = Blank();
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(30, 10, 40),
                    new GeoPoint3(60, -10, -10),
                    new GeoPoint3(100, 0, 50),
                },
                new double[] { 0, 0, 0, 0, 1, 1, 1, 1 },
                new double[] { 1, 1, 1, 1 },
                1E-9,
                1E-9
            );
            Added(document, spline);
            GeoPoint3 on = spline.GetPointAtParameter(0.6);
            CadCommandSession session = Ready(document);

            Run(
                session,
                "(command \"_.BREAKATPOINT\" "
                    + Name(spline)
                    + " (list "
                    + on.X.ToString("R", CultureInfo.InvariantCulture)
                    + " "
                    + on.Y.ToString("R", CultureInfo.InvariantCulture)
                    + "))"
            );

            List<DxfSpline> pieces = document.Database.ModelSpace.OfType<DxfSpline>().ToList();
            Assert.Equal(2, pieces.Count);
            Assert.Contains(pieces, p => p.EndPoint.DistanceTo(on) < 1E-4);
        }

        private static DxfEntity Higher(string kind)
        {
            switch (kind)
            {
                case "ellipse":
                    return new DxfEllipse(new GeoPoint3(2, 1, 20), Up, new GeoVector3(10, 0, 0), 0.5, 0, 2 * Math.PI);
                case "arc":
                    // The circle of this arc runs through (0, 0), the arc itself is the lower half of it.
                    return new DxfArc(new GeoPoint3(0, -5, 20), 5, Math.PI, 2 * Math.PI);
                case "solid":
                    return new DxfSolid(
                        new GeoPoint3(-3, -4, 20),
                        new GeoPoint3(5, -4, 20),
                        new GeoPoint3(-3, 6, 20),
                        new GeoPoint3(5, 6, 20)
                    );
                case "leader":
                {
                    var leader = new DxfLeader();
                    leader.AppendVertex(new GeoPoint3(-6, -4, 20));
                    leader.AppendVertex(new GeoPoint3(6, -4, 20));
                    leader.AppendVertex(new GeoPoint3(6, 4, 20));
                    return leader;
                }

                case "xline":
                    return new DxfXline { BasePoint = new GeoPoint3(-9, -1, 20), UnitDir = GeoVector3.XAxis };
                default:
                    return new DxfCircle(new GeoPoint3(1, 0, 20), new GeoVector3(0.6, 0, 0.8), 8);
            }
        }

        private static double[] Snap(CadCommandSession session, GeoPoint3 at, string mode)
        {
            string x = at.X.ToString("R", CultureInfo.InvariantCulture);
            string y = at.Y.ToString("R", CultureInfo.InvariantCulture);
            Run(session, "ZOOM", "C", x + "," + y, "12");
            string said = Run(session, "(osnap (list " + x + " " + y + ") \"" + mode + "\")").History.Last().Trim();
            Assert.NotEqual("nil", said);
            return said.Trim('(', ')').Split(' ').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        }

        // AutoCAD 2021 gives the height of the object snapped to, whatever else of the block lies above the point.
        [Theory]
        [InlineData("ellipse", false)]
        [InlineData("arc", false)]
        [InlineData("solid", false)]
        [InlineData("leader", false)]
        [InlineData("xline", false)]
        [InlineData("circle", false)]
        [InlineData("ellipse", true)]
        [InlineData("solid", true)]
        public void TheEndOfALineInABlockKeepsItsHeight(string kind, bool tilted)
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "TWO" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(-8, 0, 5), new GeoPoint3(0, 0, 5)));
            block.AppendEntity(Higher(kind));
            var insert = Added(
                document,
                new DxfBlockReference(new GeoPoint3(100, 50, 2), block)
                {
                    Rotation = 0.3,
                    Normal = tilted ? new GeoVector3(0.2, 0.3, 0.9327379053088815) : Up,
                }
            );
            GeoPoint3 end = insert.BlockTransform.Transform(new GeoPoint3(0, 0, 5));

            double[] got = Snap(Ready(document), end, "_end");

            Near(end, new GeoPoint3(got[0], got[1], got[2]), 1E-3);
        }

        // AutoCAD 2021: CEN and NEA of a circle, an arc and an ellipse at 5, a solid at 20 over them, give 5.
        [Theory]
        [InlineData("circle", "_cen", 0.0)]
        [InlineData("circle", "_nea", 6.0)]
        [InlineData("arc", "_cen", 0.0)]
        [InlineData("arc", "_nea", 6.0)]
        [InlineData("ellipse", "_cen", 0.0)]
        [InlineData("ellipse", "_nea", 3.0)]
        public void ACentreAndANearestPointInABlockKeepTheirHeight(string kind, string mode, double up)
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "UNDER" };
            document.Database.BlockTable.Add(block);
            var at = new GeoPoint3(0, 0, 5);
            block.AppendEntity(
                kind == "circle" ? new DxfCircle(at, Up, 6)
                : kind == "arc" ? new DxfArc(at, 6, 0, Math.PI)
                : (DxfEntity)new DxfEllipse(at, Up, new GeoVector3(6, 0, 0), 0.5, 0, 2 * Math.PI)
            );
            block.AppendEntity(
                new DxfSolid(
                    new GeoPoint3(-9, -9, 20),
                    new GeoPoint3(9, -9, 20),
                    new GeoPoint3(-9, 9, 20),
                    new GeoPoint3(9, 9, 20)
                )
            );
            Added(document, new DxfBlockReference(new GeoPoint3(0, 100, 2), block));

            // The pick is on the curve; CEN gives the centre, up below the pick.
            double pick = kind == "ellipse" ? 103.0 : 106.0;
            CadCommandSession session = Ready(document);
            Run(session, "ZOOM", "C", "0,100", "40");
            string said = Run(
                session,
                "(osnap (list 0.0 " + pick.ToString("R", CultureInfo.InvariantCulture) + ") \"" + mode + "\")"
            )
                .History.Last()
                .Trim();

            double[] got = said.Trim('(', ')')
                .Split(' ')
                .Select(p => double.Parse(p, CultureInfo.InvariantCulture))
                .ToArray();
            Near(new GeoPoint3(0, 100 + up, 7), new GeoPoint3(got[0], got[1], got[2]), 1E-3);
        }

        // AutoCAD 2021: an arc, a circle and a polyline of a tilted block are snapped to on their own plane.
        [Theory]
        [InlineData("arc")]
        [InlineData("lw")]
        public void TheEndOfAFlatCurveInATiltedBlockStandsOnItsPlane(string kind)
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "FLAT" };
            document.Database.BlockTable.Add(block);

            if (kind == "arc")
            {
                block.AppendEntity(new DxfArc(new GeoPoint3(-6, 0, 5), 6, 1.5 * Math.PI, 2 * Math.PI));
            }
            else
            {
                var lw = new DxfPolyline { Elevation = 5 };
                lw.AddVertexAt(0, new GeoPoint2(-8, -3), 0, 0, 0);
                lw.AddVertexAt(1, new GeoPoint2(0, 0), 0, 0, 0);
                block.AppendEntity(lw);
            }

            // A second object at another level, so that the heights are read one by one.
            block.AppendEntity(new DxfLine(new GeoPoint3(20, 20, 9), new GeoPoint3(30, 20, 9)));
            var insert = Added(
                document,
                new DxfBlockReference(new GeoPoint3(100, 50, 2), block)
                {
                    Normal = new GeoVector3(0.2, 0.3, 0.9327379053088815),
                }
            );
            GeoPoint3 end = insert.BlockTransform.Transform(new GeoPoint3(0, 0, 5));

            double[] got = Snap(Ready(document), end, "_end");

            Near(end, new GeoPoint3(got[0], got[1], got[2]), 1E-3);
        }

        private static DxfHelix Coil(double height, bool ccw, double top) =>
            new DxfHelix(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0), Up, top, 3.0, height / 3.0)
            {
                CounterClockwise = ccw,
            };

        // Left-handed, flat, conical and cylindrical ones turned round, and back and forward again.
        [Theory]
        [InlineData(40.0, true, 10.0)]
        [InlineData(40.0, false, 10.0)]
        [InlineData(0.0, false, 10.0)]
        [InlineData(40.0, false, 30.0)]
        [InlineData(40.0, true, 0.0)]
        public void ReversedUndoneAndRedone(double height, bool ccw, double top)
        {
            CadDocument document = Blank();
            DxfHelix helix = Added(document, Coil(height, ccw, top));
            GeoPoint3 start = helix.StartPoint;
            GeoPoint3 end = helix.EndPoint;
            GeoPoint3 third = helix.GetPointAtParameter(
                helix.Spline.GetParameterAtDistance(helix.Spline.GetDistanceAtParameter(helix.Spline.EndParam) / 3.0)
            );
            CadCommandSession session = Ready(document);

            Run(session, "(command \"_.REVERSE\" " + Name(helix) + " \"\")");

            DxfHelix turned = document.Database.ModelSpace.OfType<DxfHelix>().Single();
            Near(end, turned.StartPoint, 1E-6);
            Near(start, turned.EndPoint, 1E-6);
            // The same curve: a point of it is still on it.
            Assert.True(turned.GetClosestPointTo(third, false).DistanceTo(third) < 1E-2);
            AssertReopens(document);
            Run(session, "U");
            Near(start, document.Database.ModelSpace.OfType<DxfHelix>().Single().StartPoint, 1E-9);
            Run(session, "REDO");
            Near(end, document.Database.ModelSpace.OfType<DxfHelix>().Single().StartPoint, 1E-6);
        }

        // EXTRIM by a line crossing a raised helix half a turn in (seen from above): the side picked goes.
        [Theory]
        [InlineData(40.0)]
        [InlineData(0.0)]
        public void ExtrimCutsAHelixWhereTheEdgeCrossesItSeenFromAbove(double height)
        {
            CadDocument document = Blank();
            Added(document, Coil(height, true, 10.0));
            DxfLine edge = Added(document, new DxfLine(new GeoPoint3(-35, 0, 0), new GeoPoint3(-25, 0, 0)));
            CadCommandSession session = Ready(document);

            Run(session, "EXTRIM", new[] { edge.Handle }, P(-30, 5));

            DxfHelix kept = document.Database.ModelSpace.OfType<DxfHelix>().Single();
            Assert.Equal(2.5, kept.Turns, 2);
            AssertReopens(document);
            Run(session, "U");
            Assert.Equal(3.0, document.Database.ModelSpace.OfType<DxfHelix>().Single().Turns, 9);
            Run(session, "REDO");
            Assert.Equal(2.5, document.Database.ModelSpace.OfType<DxfHelix>().Single().Turns, 2);
        }

        // AutoCAD 2021's own window: a helix drawn flat (radius 20 to 5, 3 turns) and one 30 high (radius 20, 3 turns),
        // each cut by the upright line through its centre, the right side picked: four helices are left of each, on the left.
        // Its lengths are of the spline it makes of the helix, which runs up to 0.08 inside the true half turn of 63.03.
        [Theory]
        [InlineData(100.0, 85.88409374130984, 85.83168356875551, 5.0, 0.0, "15.4337 49.0839 33.4171 14.1127")]
        [InlineData(300.0, 281.04716504177, 93.61329137613932, 20.0, 10.0, "24.9844 62.9602 62.9513 38.0154")]
        public void ExtrimLeavesTheFourPiecesAutoCadLeaves(
            double centre,
            double startX,
            double startY,
            double top,
            double turnHeight,
            string lengths
        )
        {
            CadDocument document = Blank();
            var start = new GeoPoint3(startX, startY, 0);
            Added(document, new DxfHelix(new GeoPoint3(centre, 100, 0), start, Up, top, 3.0, turnHeight));
            DxfLine edge = Added(document, new DxfLine(new GeoPoint3(centre, 60, 0), new GeoPoint3(centre, 140, 0)));
            CadCommandSession session = Ready(document);
            Run(session, "ZOOM", "W", "60,40", "340,160");

            Run(session, "EXTRIM", new[] { edge.Handle }, P(centre + 30, 100));

            List<DxfHelix> kept = document.Database.ModelSpace.OfType<DxfHelix>().ToList();
            double[] expected = lengths.Split(' ').Select(t => double.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            double[] got = kept.Select(h => h.Spline.GetDistanceAtParameter(h.Spline.EndParam)).ToArray();
            Assert.Equal(4, got.Length);
            Array.Sort(expected);
            Array.Sort(got);

            for (int i = 0; i < 4; i++)
            {
                Assert.InRange(got[i], expected[i] - 0.1, expected[i] + 0.1);
            }

            Assert.All(kept, h => Assert.True(h.GeometricExtents.Max.X <= centre + 0.01));
            AssertReopens(document);
            Run(session, "U");
            Assert.Equal(3.0, document.Database.ModelSpace.OfType<DxfHelix>().Single().Turns, 9);
            Run(session, "REDO");
            Assert.Equal(4, document.Database.ModelSpace.OfType<DxfHelix>().Count());
        }

        // A helix of a block in another, both tilted, and the block in an array: END is where the blocks put it.
        [Theory]
        [InlineData(1, 1)]
        [InlineData(3, 2)]
        public void TheEndOfAHelixInTwoTiltedBlocksAndInAnArray(int columns, int rows)
        {
            CadDocument document = Blank();
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            document.Database.BlockTable.Add(inner);
            DxfHelix helix = Coil(40.0, false, 10.0);
            inner.AppendEntity(helix);
            GeoPoint3 local = helix.EndPoint;
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            document.Database.BlockTable.Add(outer);
            var within = new DxfBlockReference(new GeoPoint3(3, 4, 5), inner)
            {
                Normal = new GeoVector3(0.6, 0, 0.8),
                Rotation = 0.7,
            };
            outer.AppendEntity(within);
            var insert = new DxfMInsertBlock(new GeoPoint3(200, 100, 1), outer, (short)columns, (short)rows, 150, 150)
            {
                Normal = new GeoVector3(0.2, 0.3, 0.9327379053088815),
            };
            Added(document, insert);
            CadCommandSession session = Ready(document);
            GeoPoint3 end = insert.BlockTransform.Transform(within.BlockTransform.Transform(local));

            double[] got = Snap(session, end, "_end");

            Near(end, new GeoPoint3(got[0], got[1], got[2]), 2E-2);
        }
    }
}
