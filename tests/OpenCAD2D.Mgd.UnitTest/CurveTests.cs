using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The curves of a drawing: their parameters, distances and refusals, measured in AutoCAD 2021 (accoreconsole), and what
    /// a change of each takes back with U.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class CurveTests : Drawings
    {
        private static void Refused(ErrorStatus status, Func<object> call) =>
            Assert.Equal(status, Assert.Throws<Exception>(call).ErrorStatus);

        private static void Near(Point3d expected, Point3d actual) =>
            Assert.True(expected.DistanceTo(actual) < 1e-6, expected + " and " + actual);

        private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 6);

        private static Polyline Lw(bool closed, params double[] xyb)
        {
            var line = new Polyline();

            for (int i = 0; i < xyb.Length; i += 3)
            {
                line.AddVertexAt(line.NumberOfVertices, new Point2d(xyb[i], xyb[i + 1]), xyb[i + 2], 0, 0);
            }

            line.Closed = closed;
            return line;
        }

        // (0,0) to (10,0), a quarter past (10,10), a line, a half circle clockwise.
        private static Polyline Bent() => Lw(false, 0, 0, 0, 10, 0, 0.5, 10, 10, 0, 20, 10, -1, 30, 10, 0);

        [Fact]
        public void ALine_HasItsLengthForParameter_ReadsPastItsEndsByDistanceAndRefusesPointsThere()
        {
            var line = new Line(new Point3d(1, 2, 0), new Point3d(31, 42, 0));

            Near(0, line.StartParam);
            Near(50, line.EndParam);
            Near(new Point3d(16, 22, 0), line.GetPointAtParameter(25));
            Near(-25, line.GetDistanceAtParameter(-25));
            Assert.Equal(new Vector3d(30, 40, 0), line.GetFirstDerivative(70.0));
            Refused(ErrorStatus.InvalidInput, () => line.GetPointAtParameter(-1e-6));
            Refused(ErrorStatus.InvalidInput, () => line.GetPointAtDist(50.001));
            Refused(ErrorStatus.InvalidInput, () => line.GetDistAtPoint(new Point3d(10, 14.0000001, 0)));
            Near(15, line.GetDistAtPoint(new Point3d(10, 14, 0)));
            Near(Math.Atan2(4, 3), line.Angle);
            Assert.Equal(1.0, line.Spline.EndParam);
        }

        [Fact]
        public void ALine_IsExtendedToAnyParameterButNoneAndSplitAtParameters()
        {
            var line = new Line(new Point3d(1, 2, 0), new Point3d(31, 42, 0));
            line.Extend(25.0);
            Near(new Point3d(16, 22, 0), line.EndPoint);
            line.Extend(-25.0);
            Near(new Point3d(-14, -18, 0), line.StartPoint);

            var pieces = new Line(new Point3d(0, 0, 0), new Point3d(10, 0, 0)).GetSplitCurves(
                new DoubleCollection { 3, 7 }
            );
            Assert.Equal(3, pieces.Count);
            Near(new Point3d(7, 0, 0), ((Line)pieces[1]).EndPoint);
        }

        [Fact]
        public void TheOffsetsOfALine_AreToTheLeftOfItsWay_AndOfItsPlaneToTheRight()
        {
            var line = new Line(new Point3d(1, 2, 0), new Point3d(31, 42, 0));

            Near(new Point3d(-0.6, 3.2, 0), ((Line)line.GetOffsetCurves(2)[0]).StartPoint);
            var planar = (Line)line.GetOffsetCurvesGivenPlaneNormal(Vector3d.ZAxis, 2)[0];
            Near(new Point3d(2.6, 0.8, 0), planar.StartPoint);
            Refused(ErrorStatus.InvalidInput, () => line.GetOffsetCurvesGivenPlaneNormal(Vector3d.XAxis, 2));
            Refused(ErrorStatus.NotImplementedYet, () =>
                new Circle().GetOffsetCurvesGivenPlaneNormal(Vector3d.ZAxis, 2)
            );
        }

        [Fact]
        public void ACircleAndAnArc_CountAnglesAndRefuseWhatAnArcDoesNotReach()
        {
            var circle = new Circle(new Point3d(5, 5, 0), Vector3d.ZAxis, 10);
            Near(new Point3d(-5, 5, 0), circle.GetPointAtParameter(-Math.PI));
            Near(Math.PI, circle.GetParameterAtDistance(-10 * Math.PI));
            Near(0, circle.GetDistAtPoint(circle.StartPoint));
            circle.Diameter = 8;
            Near(4, circle.Radius);

            var arc = new Arc(new Point3d(5, 5, 0), 10, 0.5, 4.0);
            Near(0.5, arc.StartParam);
            Near(4.0, arc.EndParam);
            Near(35, arc.Length);
            Near(-35, arc.GetDistanceAtParameter(-3));
            Near(arc.StartPoint, arc.GetPointAtParameter(0.5 + (2 * Math.PI)));
            Refused(ErrorStatus.InvalidInput, () => arc.GetPointAtParameter(4.5));

            // Two angles the same: an arc of no length, as AutoCAD 2021 has it.
            var whole = new Arc(Point3d.Origin, 10, 0, 2 * Math.PI);
            Assert.Equal(0.0, whole.Length);
            Assert.Equal(0.0, whole.TotalAngle);
            Assert.Equal(0.0, new Arc(Point3d.Origin, -1, 0, 1).Radius);
        }

        [Fact]
        public void AnEllipse_ThatCannotBe_IsACircleOfRadiusOne_AndReadsItsEndAboveItsStart()
        {
            var none = new Ellipse(Point3d.Origin, Vector3d.ZAxis, new Vector3d(10, 0, 0), 1.2, 0, 1);
            Assert.Equal(1.0, none.RadiusRatio);
            Near(1, none.MajorRadius);

            var oval = new Ellipse(Point3d.Origin, Vector3d.ZAxis, new Vector3d(20, 0, 0), 0.5, 0, 2 * Math.PI);
            oval.StartAngle = 1.0;
            oval.EndAngle = 0.5;
            Near(0.5 + (2 * Math.PI), oval.EndAngle);
            Refused(ErrorStatus.DegenerateGeometry, () => oval.RadiusRatio = 0);
            Refused(ErrorStatus.InvalidInput, () => oval.RadiusRatio = 1.5);
            Assert.True(oval.IsPeriodic);
            Refused(ErrorStatus.NotImplementedYet, () =>
            {
                oval.ReverseCurve();
                return null;
            });
        }

        [Fact]
        public void APolyline_KeepsItsSegmentsAndTheirDerivativesByTheAngle()
        {
            Polyline line = Bent();

            Assert.Equal(SegmentType.Arc, line.GetSegmentType(1));
            Assert.Equal(SegmentType.Point, line.GetSegmentType(4));
            Assert.Equal(SegmentType.Empty, line.GetSegmentType(5));
            Near(4, line.EndParam);

            CircularArc3d arc = line.GetArcSegmentAt(1);
            Near(new Point3d(6.25, 5, 0), arc.Center);
            Near(6.25, arc.Radius);
            Near(0, arc.StartAngle);
            Assert.Equal(Vector3d.ZAxis, line.GetArcSegmentAt(1).Normal);
            Assert.Equal(-Vector3d.ZAxis, line.GetArcSegmentAt(3).Normal);

            // AutoCAD 2021 gives the derivative of an arc segment by its angle: its length is the radius.
            Near(6.25, line.GetFirstDerivative(1.5).Length);
            Near(5, line.GetFirstDerivative(3.5).Length);
            Refused(ErrorStatus.InvalidInput, () => line.GetPointAtParameter(4.001));
            Refused(ErrorStatus.InvalidIndex, () => line.GetPoint2dAt(5));
            Refused(ErrorStatus.InvalidInput, () => line.GetArcSegmentAt(0));
        }

        [Fact]
        public void APolyline_ChangesItsVerticesAndWidths_AndTurnsRoundFromItsLastVertex()
        {
            var line = new Polyline(5);
            Assert.Equal(0, line.NumberOfVertices);
            Refused(ErrorStatus.DegenerateGeometry, () => line.StartPoint);
            Refused(ErrorStatus.InvalidIndex, () =>
            {
                line.AddVertexAt(1, new Point2d(1, 1), 0, 0, 0);
                return null;
            });

            Polyline square = Lw(true, 0, 0, 0, 10, 0, 0, 10, 10, 0.3, 0, 10, 0);
            square.ReverseCurve();
            Assert.Equal(new Point2d(0, 10), square.GetPoint2dAt(0));
            Near(-0.3, square.GetBulgeAt(0));

            square.ConstantWidth = 2;
            Assert.Equal(2.0, square.ConstantWidth);
            square.SetStartWidthAt(0, 5);
            Refused(ErrorStatus.InvalidInput, () => square.ConstantWidth);
        }

        [Fact]
        public void TheOldPolylines_AreWalkedByTheIdsOfTheirVertices_AndTakeNewOnes()
        {
            ObjectId id = Append(
                Db,
                new Polyline3d(
                    Poly3dType.SimplePoly,
                    new Point3dCollection { new Point3d(0, 0, 3), new Point3d(10, 0, 4), new Point3d(10, 10, 5) },
                    false
                )
            );

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                var line = (Polyline3d)tr.GetObject(id, OpenMode.ForWrite);
                var added = new PolylineVertex3d(new Point3d(1, 20, 9));
                line.AppendVertex(added);
                tr.AddNewlyCreatedDBObject(added, true);
                List<ObjectId> ids = line.Cast<ObjectId>().ToList();
                Assert.Equal(4, ids.Count);
                var last = (PolylineVertex3d)tr.GetObject(ids[3], OpenMode.ForRead);
                Near(new Point3d(1, 20, 9), last.Position);
                Assert.Equal(id, last.OwnerId);
                tr.Commit();
            }

            using var other = Db.TransactionManager.StartTransaction();
            var detached = new Polyline2d();
            Refused(ErrorStatus.NoDatabase, () => detached.AppendVertex(new Vertex2d()));
        }

        [Fact]
        public void A2dPolyline_ConvertsToALightweightOneAndBack()
        {
            Polyline2d old = Lw(true, 0, 0, 0, 10, 0, 0.5, 10, 10, 0).ConvertTo(false);
            var line = new Polyline();
            line.ConvertFrom(old, false);

            Assert.Equal(3, line.NumberOfVertices);
            Near(0.5, line.GetBulgeAt(1));
            Assert.Equal("0", line.Layer);
            Refused(ErrorStatus.IllegalEntityType, () =>
            {
                line.ConvertFrom(new Circle(), false);
                return null;
            });
        }

        [Fact]
        public void ASpline_ThroughPoints_HasItsKnotsByTheChords_AndOfControlPointsNoFitData()
        {
            var through = new Point3dCollection
            {
                new Point3d(0, 0, 0),
                new Point3d(10, 10, 0),
                new Point3d(20, 0, 0),
                new Point3d(30, 10, 0),
            };
            var fit = new Spline(through, KnotParameterizationEnum.Chord, 3, 0);

            Near(42.426407, fit.EndParam);
            Assert.Equal(6, fit.NumControlPoints);
            Assert.Equal(4, fit.NumFitPoints);
            Assert.Equal(-1.0, fit.WeightAt(0));
            Assert.Equal(SplineType.FitPoints, fit.Type);
            Assert.Equal(6, fit.NurbsData.GetControlPoints().Count);
            Assert.Equal(4, fit.FitData.GetFitPoints().Count);

            var ellipse = new Spline(Point3d.Origin, Vector3d.ZAxis, new Vector3d(10, 0, 0), 0.5, 1, 2);
            Near(1, ellipse.StartParam);
            Near(2, ellipse.EndParam);
            Near(new Point3d(10 * Math.Cos(1), 5 * Math.Sin(1), 0), ellipse.StartPoint);
            Refused(ErrorStatus.NotApplicable, () => ellipse.FitTolerance);
            Refused(ErrorStatus.GeneralModelingFailure, () => ellipse.GetDistAtPoint(new Point3d(7, 3, 0)));
        }

        [Fact]
        public void TheCurvesOfGeometry_ComeOfADrawingsAndGoBack()
        {
            var composite = Assert.IsType<CompositeCurve3d>(Bent().GetGeCurve());
            Curve3d[] parts = composite.GetCurves();
            Assert.Equal(4, parts.Length);
            var arc = Assert.IsType<CircularArc3d>(parts[1]);
            Near(5.35589, arc.StartAngle);

            var line = Assert.IsType<LineSegment3d>(
                new Line(new Point3d(1, 2, 0), new Point3d(31, 42, 0)).GetGeCurve()
            );
            Near(50, line.GetInterval().UpperBound);

            var made = Assert.IsType<Arc>(Curve.CreateFromGeCurve(arc));
            Near(6.25, made.Radius);
            Assert.IsType<Circle>(Curve.CreateFromGeCurve(new CircularArc3d(Point3d.Origin, Vector3d.ZAxis, 5)));
            var back = Assert.IsType<Polyline>(Curve.CreateFromGeCurve(composite));
            Assert.Equal(5, back.NumberOfVertices);
            Refused(ErrorStatus.WrongObjectType, () =>
            {
                new Line().SetFromGeCurve(arc);
                return null;
            });
        }

        [Fact]
        public void TheFacesAndMeshes_HoldTheirCornersAndRecords()
        {
            var face = new Face(
                new Point3d(0, 0, 1),
                new Point3d(10, 0, 2),
                new Point3d(0, 10, 3),
                true,
                false,
                true,
                false
            );
            Near(new Point3d(0, 10, 3), face.GetVertexAt(3));
            Assert.False(face.IsEdgeVisibleAt(1));
            Refused(ErrorStatus.InvalidIndex, () => face.GetVertexAt(4));

            ObjectId id = Append(Db, new PolyFaceMesh());

            using var tr = Db.TransactionManager.StartTransaction();
            var mesh = (PolyFaceMesh)tr.GetObject(id, OpenMode.ForWrite);

            foreach (var point in new[] { (0, 0), (10, 0), (10, 10), (0, 10) })
            {
                var vertex = new PolyFaceMeshVertex(new Point3d(point.Item1, point.Item2, 0));
                mesh.AppendVertex(vertex);
                tr.AddNewlyCreatedDBObject(vertex, true);
            }

            var record = new FaceRecord(1, 2, -3, 4);
            mesh.AppendFaceRecord(record);
            tr.AddNewlyCreatedDBObject(record, true);
            Assert.Equal(-3, record.GetVertexAt(2));
            Assert.False(record.IsEdgeVisibleAt(2));
            Assert.Equal(4, mesh.NumVertices);
            Assert.Equal(1, mesh.NumFaces);
            Assert.Equal(5, mesh.Cast<ObjectId>().Count());
        }

        private static readonly Dictionary<string, (Func<Entity> Make, Action<Transaction, Entity> Change)> Changes =
            new Dictionary<string, (Func<Entity>, Action<Transaction, Entity>)>
            {
                ["line"] = (() => NewLine(0), (tr, e) => ((Line)e).Extend(25.0)),
                ["arc"] = (() => new Arc(Point3d.Origin, 10, 0.5, 4), (tr, e) => ((Arc)e).ReverseCurve()),
                ["circle"] = (() => new Circle(Point3d.Origin, Vector3d.ZAxis, 4), (tr, e) => ((Circle)e).Diameter = 3),
                ["ellipse"] = (
                    () => new Ellipse(Point3d.Origin, Vector3d.ZAxis, new Vector3d(9, 0, 0), 0.5, 0, 3),
                    (tr, e) => ((Ellipse)e).RadiusRatio = 0.3
                ),
                ["point"] = (
                    () => new DBPoint(Point3d.Origin),
                    (tr, e) => ((DBPoint)e).Position = new Point3d(1, 2, 3)
                ),
                ["polyline"] = (() => Bent(), (tr, e) => ((Polyline)e).RemoveVertexAt(1)),
                ["closed polyline turned"] = (
                    () => Lw(true, 0, 0, 0, 10, 0, 0.5, 10, 10, 0),
                    (tr, e) => ((Polyline)e).ReverseCurve()
                ),
                ["spline"] = (
                    () =>
                        new Spline(
                            new Point3dCollection { Point3d.Origin, new Point3d(5, 5, 0), new Point3d(9, 0, 0) },
                            KnotParameterizationEnum.Chord,
                            3,
                            0
                        ),
                    (tr, e) => ((Spline)e).SetFitPointAt(1, new Point3d(4, 7, 0))
                ),
                ["face"] = (() => new Face(), (tr, e) => ((Face)e).SetVertexAt(2, new Point3d(1, 2, 3))),
                ["vertex of a 3d polyline"] = (
                    () =>
                        new Polyline3d(
                            Poly3dType.SimplePoly,
                            new Point3dCollection { Point3d.Origin, new Point3d(10, 0, 4) },
                            false
                        ),
                    (tr, e) =>
                        (
                            (PolylineVertex3d)tr.GetObject(((Polyline3d)e).Cast<ObjectId>().First(), OpenMode.ForWrite)
                        ).Position = new Point3d(1, 1, 1)
                ),
                ["vertex appended"] = (
                    () =>
                        new Polyline2d(
                            Poly2dType.SimplePoly,
                            new Point3dCollection { Point3d.Origin, new Point3d(10, 0, 0) },
                            0,
                            false,
                            0,
                            0,
                            new DoubleCollection { 0, 0 }
                        ),
                    (tr, e) =>
                    {
                        var vertex = new Vertex2d(new Point3d(10, 10, 0), 0, 0, 0, 0);
                        ((Polyline2d)e).AppendVertex(vertex);
                        tr.AddNewlyCreatedDBObject(vertex, true);
                    }
                ),
            };

        public static IEnumerable<object[]> Kinds() =>
            Changes.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => new object[] { k });

        [Theory]
        [MemberData(nameof(Kinds))]
        public void AChangeOfACurve_IsTakenBackByUAndByAnAbort(string kind)
        {
            (Func<Entity> make, Action<Transaction, Entity> change) = Changes[kind];
            ObjectId id = Append(Db, make());
            string before = StateButTheSeed();

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                change(tr, (Entity)tr.GetObject(id, OpenMode.ForWrite));
            }

            Assert.Equal(before, StateButTheSeed());

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                change(tr, (Entity)tr.GetObject(id, OpenMode.ForWrite));
                tr.Commit();
            }

            string after = StateButTheSeed();
            Assert.NotEqual(before, after);
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }
    }
}
