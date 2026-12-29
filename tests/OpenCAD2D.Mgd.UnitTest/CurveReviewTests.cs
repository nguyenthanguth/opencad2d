using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the review of the curves found, each as AutoCAD 2021 answers it (accoreconsole), and the edits of vertices with
    /// U, REDO, an abort and the dimensions and hatches tied to their polylines.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class CurveReviewTests : Drawings
    {
        private static void Refused(ErrorStatus status, Func<object> call) =>
            Assert.Equal(status, Assert.Throws<Exception>(call).ErrorStatus);

        private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 6);

        private static void Near(Point3d expected, Point3d actual) =>
            Assert.True(expected.DistanceTo(actual) < 1e-6, expected + " and " + actual);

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

        private static Point3dCollection Points(params double[] xy)
        {
            var points = new Point3dCollection();

            for (int i = 0; i < xy.Length; i += 2)
            {
                points.Add(new Point3d(xy[i], xy[i + 1], 0));
            }

            return points;
        }

        // (0, 0), (30, 0), (30, 40): 70 long.
        private static Polyline3d Space3d() =>
            new Polyline3d(
                Poly3dType.SimplePoly,
                new Point3dCollection { Point3d.Origin, new Point3d(30, 0, 0), new Point3d(30, 40, 0) },
                false
            );

        private static Polyline2d Old2d() =>
            new Polyline2d(Poly2dType.SimplePoly, Points(0, 0, 30, 0, 30, 40), 0, false, 0, 0, null);

        [Fact]
        public void PastItsEnds_APolylineTakesDistancesAsAutoCadDoes()
        {
            Polyline light = Lw(false, 0, 0, 0, 30, 0, 0, 30, 40, 0);
            Near(new Point3d(30, 40, 0), light.GetPointAtDist(70 + 1e-7));
            Near(2, light.GetParameterAtDistance(70 + 1e-7));
            Refused(ErrorStatus.InvalidInput, () => light.GetPointAtDist(70 + 3e-6));
            Refused(ErrorStatus.InvalidInput, () => light.GetPointAtDist(-1e-11));
            Refused(ErrorStatus.InvalidInput, () => light.GetParameterAtDistance(-1e-11));
            Near(Point3d.Origin, light.GetPointAtParameter(-1e-7));
            Refused(ErrorStatus.InvalidInput, () => light.GetPointAtParameter(-1e-6));

            Polyline2d old = Old2d();
            Refused(ErrorStatus.InvalidInput, () => old.GetPointAtDist(70 + 1e-11));
            Refused(ErrorStatus.InvalidInput, () => old.GetParameterAtDistance(-1e-11));

            Polyline3d space = Space3d();
            Near(-14.0 / 30, space.GetParameterAtDistance(-14));
            Refused(ErrorStatus.InvalidInput, () => space.GetPointAtDist(70 + 1e-11));
            Refused(ErrorStatus.InvalidInput, () => space.GetParameterAtDistance(70 + 1e-11));
            Refused(ErrorStatus.InvalidInput, () => space.GetPointAtParameter(-1e-12));
        }

        [Fact]
        public void PastItsEnds_AnArcTakesTheAngleRound_AnEllipseWraps_AndASplineTakesAHair()
        {
            var arc = new Arc(new Point3d(5, 5, 0), 10, 0.5, 4.0);
            Near(arc.GetPointAtParameter(9.95 - (2 * Math.PI)), arc.GetPointAtDist(94.5));
            Refused(ErrorStatus.InvalidInput, () => arc.GetPointAtDist(42));

            var oval = new Ellipse(Point3d.Origin, Vector3d.ZAxis, new Vector3d(20, 0, 0), 0.5, 0, 2 * Math.PI);
            double round = oval.GetDistanceAtParameter(oval.EndParam);
            Near(1.3267784, oval.GetParameterAtDistance(1.2 * round));
            Near(-1.3267784, oval.GetParameterAtDistance(-0.2 * round));
            Near(2 * Math.PI, oval.GetParameterAtDistance(round));

            var spline = new Spline(Points(0, 0, 10, 10, 20, 0, 30, 10), 4, 0.0);
            double length = spline.GetDistanceAtParameter(spline.EndParam);
            Near(spline.EndPoint, spline.GetPointAtDist(length + 1e-11));
            Near(spline.EndParam, spline.GetParameterAtDistance(length + 1e-11));
            Near(spline.StartPoint, spline.GetPointAtDist(length + 1e-9));
        }

        [Fact]
        public void ACircleCutAtOnePlace_IsAnArcFromItRound_AndCutAtOnePointNothing()
        {
            var circle = new Circle(new Point3d(5, 5, 0), Vector3d.ZAxis, 10);

            var one = Assert.IsType<Arc>(
                Assert.Single(circle.GetSplitCurves(new DoubleCollection { 7.0 }).Cast<DBObject>())
            );
            Near(7 - (2 * Math.PI), one.StartAngle);
            Near(7 - (2 * Math.PI), one.EndAngle);
            Assert.Equal(2, circle.GetSplitCurves(new DoubleCollection { 0.0, 2 * Math.PI }).Count);
            var two = circle.GetSplitCurves(new DoubleCollection { 2.0, 8.0 });
            Near(60, ((Arc)two[0]).Length);
            Near((2 * Math.PI * 10) - 60, ((Arc)two[1]).Length);
            Refused(ErrorStatus.InvalidInput, () =>
                circle.GetSplitCurves(new Point3dCollection { new Point3d(15, 5, 0) })
            );

            var oval = new Ellipse(Point3d.Origin, Vector3d.ZAxis, new Vector3d(20, 0, 0), 0.5, 0, 2 * Math.PI);
            Refused(ErrorStatus.GeneralModelingFailure, () => oval.GetSplitCurves(new DoubleCollection { 1.0, 1.0 }));
            Refused(ErrorStatus.GeneralModelingFailure, () =>
                oval.GetSplitCurves(new DoubleCollection { 0.0, 2 * Math.PI })
            );
            Assert.Equal(2, oval.GetSplitCurves(new DoubleCollection { 2.0, 8.0 }).Count);
        }

        [Fact]
        public void WhatAutoCadRefusesOfACurve_IsRefused()
        {
            Refused(ErrorStatus.NotApplicable, () => Space3d().GetOffsetCurves(2));
            Refused(ErrorStatus.NotApplicable, () =>
            {
                Space3d().Extend(3.0);
                return null;
            });
            Refused(ErrorStatus.NotApplicable, () =>
            {
                Old2d().Extend(3.0);
                return null;
            });
            Refused(ErrorStatus.InvalidInput, () => new Circle().Spline);
            Refused(ErrorStatus.DegenerateGeometry, () => new Spline().StartPoint);
            Refused(ErrorStatus.NotApplicable, () => new Polyline2d().StartPoint);
        }

        [Fact]
        public void ASplinesOwnSplineKeepsItsFitPoints_AndARaisedDegreeForgetsThem()
        {
            var spline = new Spline(Points(0, 0, 10, 10, 20, 0), 4, 0.0);
            Assert.Equal(3, spline.Spline.NumFitPoints);
            Assert.True(spline.FitData.TangentsExist);
            Assert.Equal(0.0, spline.StartFitTangent.Length);
            spline.ElevateDegree(3);
            Assert.False(spline.HasFitData);

            var uniform = new Spline(Points(0, 0, 10, 10, 20, 0), KnotParameterizationEnum.Uniform, 3, 0.0);
            Near(1.0, uniform.FitData.StartTangent.Length);
            var given = new Spline(Points(0, 0, 10, 10, 20, 0), Vector3d.XAxis, new Vector3d(0, 2, 0), 4, 0.0);
            Assert.Equal(Vector3d.YAxis, given.EndFitTangent);
            var custom = new Spline(
                Points(0, 0, 10, 10, 20, 0),
                KnotParameterizationEnum.CustomParameterization,
                3,
                0.0
            );
            Near(28.2842712, custom.EndParam);
        }

        [Fact]
        public void ASplineMadeAPolyline_IsALightweightOneOfLines()
        {
            var spline = new Spline(Points(0, 200, 30, 230, 60, 200, 90, 230), 4, 0.0);

            Assert.False(Assert.IsType<Polyline>(spline.ToPolyline()).HasBulges);
            Assert.IsType<Polyline>(spline.ToPolyline(10u));
            Assert.IsType<Polyline>(spline.ToPolylineWithPrecision(2));
            Assert.IsType<Polyline2d>(spline.ToPolyline(true, false));
        }

        [Fact]
        public void APolyline_KeepsItsLastVertex_AndResetTakesEveryOneOut()
        {
            Polyline line = Lw(true, 0, 0, 0.3, 10, 0, 0, 10, 10, 0);
            line.ConstantWidth = 0.5;
            line.Elevation = 4;
            line.Plinegen = true;
            line.ColorIndex = 3;
            ObjectId id = Append(Db, line);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var open = (Polyline)tr.GetObject(id, OpenMode.ForWrite);
                open.RemoveVertexAt(0);
                open.RemoveVertexAt(1);
                Assert.Equal(1, open.NumberOfVertices);
                Assert.Equal(new Point2d(10, 0), open.GetPoint2dAt(0));
                Near(0.5, open.GetStartWidthAt(0));
                Refused(ErrorStatus.DegenerateGeometry, () =>
                {
                    open.RemoveVertexAt(0);
                    return null;
                });

                open.Reset(true, 9);
                Assert.Equal(0, open.NumberOfVertices);
                Assert.True(open.Closed);
                Near(4, open.Elevation);
                Assert.True(open.Plinegen);
                Assert.Equal(3, open.ColorIndex);
                open.AddVertexAt(0, new Point2d(1, 1), 0, -1, -1);
                Near(0, open.GetStartWidthAt(0));

                open.Reset(false, 0);
                Assert.Equal(0, open.NumberOfVertices);
                Assert.False(open.Closed);
                Near(0, open.Elevation);
                Assert.Equal(3, open.ColorIndex);
                tr.Commit();
            }

            Refused(ErrorStatus.InvalidIndex, () => Lw(false, 0, 0, 0).GetPoint2dAt(1));
            Refused(ErrorStatus.InvalidIndex, () => Lw(false, 0, 0, 0).GetPoint3dAt(-1));
            Refused(ErrorStatus.InvalidIndex, () => Lw(false, 0, 0, 0).GetBulgeAt(1));
        }

        [Fact]
        public void ABulgeVertexCollection_KnowsItsVerticesByThemselves()
        {
            var list = new BulgeVertexCollection();
            var first = new BulgeVertex(new Point2d(1, 2), 0.5);

            Assert.Equal(0, list.Add(first));
            Assert.Equal(1, list.Add(new BulgeVertex(new Point2d(3, 4), 0)));
            Assert.True(list.Contains(first));
            Assert.False(list.Contains(new BulgeVertex(new Point2d(1, 2), 0.5)));
            list[0].Bulge = 9;
            Assert.Equal(9.0, first.Bulge);
            list.Insert(1, new BulgeVertex(new Point2d(5, 6), 1));
            Assert.Equal(new Point2d(5, 6), list[1].Vertex);
            Assert.Equal(3, list.Add(null));
            list.Remove(new BulgeVertex(new Point2d(99, 6), 1));
            Assert.Equal(4, list.Count);
            list.Remove(first);
            Assert.Equal(3, list.Count);
        }

        // ConvertFrom that takes the place stops AutoCAD 2021 with an access violation, so it has no answer of AutoCAD's.
        [Fact]
        public void APolylineConvertedInPlaceOfAnother_KeepsItsId_AndUTakesItBack()
        {
            ObjectId id = Append(Db, Old2d());
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartOpenCloseTransaction())
            {
                var old = (Polyline2d)id.Open(OpenMode.ForWrite);
                var made = new Polyline();
                made.ConvertFrom(old, true);
                Assert.Equal(id, made.ObjectId);
                Assert.Equal(3, made.NumberOfVertices);
                made.Close();
                tr.Commit();
            }

            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());

            var back = (Polyline)id.Open(OpenMode.ForWrite);
            Polyline2d heavy = back.ConvertTo(true);
            Assert.Equal(id, heavy.ObjectId);
            heavy.Close();

            using Transaction read = Db.TransactionManager.StartTransaction();
            Assert.IsType<Polyline2d>(read.GetObject(id, OpenMode.ForRead));
        }

        private static List<ObjectId> Vertices(object polyline) =>
            ((System.Collections.IEnumerable)polyline).Cast<ObjectId>().ToList();

        private static Vertex2d NewVertex(double x, double y) => new Vertex2d(new Point3d(x, y, 0), 0, 0, 0, 0);

        private static readonly Dictionary<string, (Func<Entity> Make, Action<Transaction, Entity> Change)> Edits =
            new Dictionary<string, (Func<Entity>, Action<Transaction, Entity>)>
            {
                ["2d vertex inserted"] = (Old2d, (tr, e) =>
                {
                    Vertex2d made = NewVertex(5, 5);
                    ((Polyline2d)e).InsertVertexAt(Vertices(e)[0], made);
                    tr.AddNewlyCreatedDBObject(made, true);
                }),
                ["2d vertex erased"] = (Old2d, (tr, e) => tr.GetObject(Vertices(e)[1], OpenMode.ForWrite).Erase()),
                ["2d vertex moved"] = (Old2d, (tr, e) =>
                    ((Vertex2d)tr.GetObject(Vertices(e)[1], OpenMode.ForWrite)).Position = new Point3d(9, 9, 0)
                ),
                ["2d spline fit"] = (Old2d, (tr, e) => ((Polyline2d)e).SplineFit()),
                ["2d curve fit"] = (Old2d, (tr, e) => ((Polyline2d)e).CurveFit()),
                ["3d spline fit"] = (Space3d, (tr, e) => ((Polyline3d)e).SplineFit()),
                ["3d vertex erased"] = (Space3d, (tr, e) => tr.GetObject(Vertices(e)[1], OpenMode.ForWrite).Erase()),
                ["mesh appended"] = (
                    () => new PolyFaceMesh(),
                    (tr, e) =>
                    {
                        var mesh = (PolyFaceMesh)e;

                        for (int i = 0; i < 3; i++)
                        {
                            var vertex = new PolyFaceMeshVertex(new Point3d(i, i * i, 0));
                            mesh.AppendVertex(vertex);
                            tr.AddNewlyCreatedDBObject(vertex, true);
                        }

                        var face = new FaceRecord(1, 2, 3, 0);
                        mesh.AppendFaceRecord(face);
                        tr.AddNewlyCreatedDBObject(face, true);
                    }
                ),
                ["polyline reset"] = (
                    () => Lw(true, 0, 0, 0, 10, 0, 0.5, 10, 10, 0),
                    (tr, e) => ((Polyline)e).Reset(false, 0)
                ),
                ["polyline to one vertex"] = (
                    () => Lw(false, 0, 0, 0, 10, 0, 0),
                    (tr, e) => ((Polyline)e).RemoveVertexAt(0)
                ),
            };

        public static IEnumerable<object[]> Kinds() =>
            Edits.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => new object[] { k });

        [Theory]
        [MemberData(nameof(Kinds))]
        public void AnEditOfVertices_IsTakenBackByAnAbortAndByU_AndMadeAgainByRedo(string kind)
        {
            (Func<Entity> make, Action<Transaction, Entity> change) = Edits[kind];
            ObjectId id = Append(Db, make());
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                change(tr, (Entity)tr.GetObject(id, OpenMode.ForWrite));
            }

            Assert.Equal(before, StateButTheSeed());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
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

        private void Snap(double x, double y)
        {
            var snaps = new ObjectSnap(new GeometryHelper.Tolerance(1e-6, 1e-6)) { Modes = CadSnapModes.Endpoint };
            CadSnapResult found = snaps.Snap(Document.GetPickIndex(Document.ModelSpace), new GeoPoint2(x, y), 2.0);
            Assert.NotEqual(CadSnapKind.None, found.Kind);
            Assert.True(Session.Feed(found, false));
        }

        // The vertex at (30, 0) moved to (45, 0), of either kind of polyline.
        private void MoveTheSecondVertex(ObjectId id)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = (Curve)tr.GetObject(id, OpenMode.ForWrite);

            if (line is Polyline2d heavy)
            {
                var vertex = (Vertex2d)tr.GetObject(Vertices(heavy)[1], OpenMode.ForWrite);
                vertex.Position = new Point3d(45, 0, 0);
            }
            else
            {
                ((Polyline)line).SetPointAt(1, new Point2d(45, 0));
            }

            tr.Commit();
        }

        [Fact]
        public void ADimensionTiedToAPolyline_FollowsAVertexChanged_AndUTakesBothBack()
        {
            ObjectId id = Append(Db, Lw(false, 0, 0, 0, 30, 0, 0, 30, 40, 0));
            Session.PickAperture = 1.0;
            Session.Feed("DIMLINEAR");
            Snap(0.2, 0.2);
            Snap(29.8, -0.2);
            Session.Feed(new GeoPoint2(15, -20));
            Assert.NotNull(Assert.Single(Document.Database.ModelSpace.OfType<DxfRotatedDimension>()).DimAssoc);
            string before = StateButTheSeed();

            MoveTheSecondVertex(id);

            DxfRotatedDimension dimension = Assert.Single(
                Document.Database.ModelSpace.OfType<DxfRotatedDimension>(),
                d => !d.IsErased
            );
            Assert.Equal(45.0, dimension.XLine2Point.X, 6);
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
        }

        [Theory]
        [InlineData("2")]
        [InlineData("0")]
        public void AHatchTiedToAPolyline_FollowsAVertexChanged_AndUTakesBothBack(string plineType)
        {
            Session.PickAperture = 1.0;

            foreach (string word in new[] { "PLINETYPE", plineType, "PLINE" })
            {
                Session.Feed(word);
            }

            Session.Feed(new GeoPoint2(0, 0));
            Session.Feed(new GeoPoint2(30, 0));
            Session.Feed(new GeoPoint2(30, 40));
            Session.Feed("C");
            Session.Feed("HATCH");
            Session.Feed(new GeoPoint2(20, 10));
            Session.Feed("");
            ObjectId id;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                id = Space(tr, Db, OpenMode.ForRead)
                    .Cast<ObjectId>()
                    .First(i => tr.GetObject(i, OpenMode.ForRead) is Polyline or Polyline2d);
            }

            DxfHatch hatch = Assert.Single(Document.Database.ModelSpace.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(600.0, hatch.Area, 6);
            string before = StateButTheSeed();

            MoveTheSecondVertex(id);

            hatch = Assert.Single(Document.Database.ModelSpace.OfType<DxfHatch>(), h => !h.IsErased);
            Assert.Equal(900.0, hatch.Area, 6);
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
        }
    }
}
