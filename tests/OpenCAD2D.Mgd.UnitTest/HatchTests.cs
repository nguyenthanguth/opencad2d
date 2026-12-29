using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Hatches as AutoCAD 2021 answers: the numbers were measured in accoreconsole by a probe of the same calls.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class HatchTests : Drawings
    {
        private static Point2dCollection Square(double at, double side)
        {
            var points = new Point2dCollection();

            foreach ((double x, double y) in new[] { (0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0), (0.0, 0.0) })
            {
                points.Add(new Point2d(at + side * x, at + side * y));
            }

            return points;
        }

        private static void Loop(Hatch hatch, HatchLoopTypes type, double at, double side) =>
            hatch.AppendLoop(type, Square(at, side), new DoubleCollection());

        private static Polyline Box(double side)
        {
            var box = new Polyline();

            for (int i = 0; i < 4; i++)
            {
                Point2d p = Square(0, side)[i];
                box.AddVertexAt(i, p, i == 1 ? 0.5 : 0.0, 0, 0);
            }

            box.Closed = true;
            return box;
        }

        private static ObjectIdCollection Ids(params ObjectId[] ids) => new ObjectIdCollection(ids);

        // The way tools make a hatch.
        // AutoCAD was measured on a drawing of inches, whose ANSI31 is 0.125 apart.
        private ObjectId Hatched(out ObjectId outer, out ObjectId inner, bool associative = true)
        {
            Db.Measurement = MeasurementValue.English;
            outer = Append(Db, Box(100));
            inner = Append(Db, new Circle(new Point3d(50, 50, 0), Vector3d.ZAxis, 10));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var hatch = new Hatch();
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(hatch);
            tr.AddNewlyCreatedDBObject(hatch, true);
            hatch.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31");
            hatch.Associative = associative;
            hatch.AppendLoop(HatchLoopTypes.External, Ids(outer));
            hatch.AppendLoop(HatchLoopTypes.Default, Ids(inner));
            hatch.EvaluateHatch(true);
            tr.Commit();
            return hatch.ObjectId;
        }

        private T Of<T>(ObjectId id, Func<Hatch, T> read)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return read((Hatch)tr.GetObject(id, OpenMode.ForRead));
        }

        [Fact]
        public void ANewHatch_HasNoPatternNoLoopsAndNoArea()
        {
            var hatch = new Hatch();

            Assert.Equal(string.Empty, hatch.PatternName);
            Assert.Equal(HatchPatternType.UserDefined, hatch.PatternType);
            Assert.Equal(1.0, hatch.PatternScale);
            Assert.Equal(HatchStyle.Normal, hatch.HatchStyle);
            Assert.False(hatch.IsSolidFill);
            Assert.False(hatch.Associative);
            Assert.Equal(0, hatch.NumberOfLoops);
            Assert.Equal(new Point2d(0, 0), hatch.Origin);
            Assert.Equal(ErrorStatus.NotApplicable, Assert.Throws<Exception>(() => hatch.Area).ErrorStatus);
            Assert.Equal(ErrorStatus.InvalidInput, Assert.Throws<Exception>(() => hatch.GeometricExtents).ErrorStatus);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => hatch.EvaluateHatch(true)).ErrorStatus
            );
        }

        [Theory]
        [InlineData("NOSUCH")]
        [InlineData("")]
        public void APatternThatIsNowhere_IsInvalidInput(string name)
        {
            var hatch = new Hatch();
            hatch.SetHatchPattern(HatchPatternType.PreDefined, "ansi31");

            var refused = Assert.Throws<Exception>(() => hatch.SetHatchPattern(HatchPatternType.PreDefined, name));

            Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
            Assert.Equal("ANSI31", hatch.PatternName);
        }

        [Fact]
        public void TheScaleAndAngleSetBeforeThePattern_AreItsOwn()
        {
            var hatch = new Hatch();
            hatch.PatternScale = 2;
            hatch.PatternAngle = Math.PI / 4;
            hatch.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31");
            Loop(hatch, HatchLoopTypes.External, 0, 10);

            Assert.Equal(2.0, hatch.PatternScale, 9);
            Assert.Equal(2.0, hatch.PatternSpace, 9);
            Assert.Equal(Math.PI / 4, hatch.PatternAngle, 9);
            Assert.Equal(1, hatch.NumberOfPatternDefinitions);
            Assert.Equal(Math.PI / 2, hatch.GetPatternDefinitionAt(0).Angle, 6);
            Assert.Equal(ErrorStatus.InvalidInput, Assert.Throws<Exception>(() => hatch.PatternScale = 0).ErrorStatus);
        }

        [Fact]
        public void ASolidPatternKeepsTheScale_AndANullNameIsTheUsersLines()
        {
            var hatch = new Hatch();
            hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
            hatch.PatternScale = 5;
            hatch.PatternDouble = true;
            hatch.SetHatchPattern(HatchPatternType.PreDefined, null);

            Assert.Equal("_U", hatch.PatternName);
            Assert.Equal(HatchPatternType.UserDefined, hatch.PatternType);
            Assert.Equal(5.0, hatch.PatternSpace, 9);
            Assert.Equal(5.0, hatch.PatternScale, 9);
            Assert.Equal(2, hatch.NumberOfPatternDefinitions);
        }

        [Theory]
        [InlineData(HatchStyle.Normal, 7600)]
        [InlineData(HatchStyle.Outer, 7500)]
        [InlineData(HatchStyle.Ignore, 10000)]
        public void TheAreaTakesTheHolesAsTheStyleSays(HatchStyle style, double area)
        {
            var hatch = new Hatch { HatchStyle = style };
            Loop(hatch, HatchLoopTypes.External, 0, 100);
            Loop(hatch, HatchLoopTypes.Default, 10, 50);
            Loop(hatch, HatchLoopTypes.Default, 20, 10);

            Assert.Equal(area, hatch.Area, 6);
        }

        [Fact]
        public void AHatchWithNoExternalLoop_HasNoArea()
        {
            var hatch = new Hatch();
            Loop(hatch, HatchLoopTypes.Default, 0, 10);

            Assert.Equal(ErrorStatus.NotApplicable, Assert.Throws<Exception>(() => hatch.Area).ErrorStatus);
        }

        [Fact]
        public void AHatchOfEntities_TakesTheirEdgesAndFollowsThem()
        {
            ObjectId id = Hatched(out ObjectId outer, out ObjectId inner);

            Assert.Equal(2, Of(id, h => h.NumberOfLoops));
            Assert.True(Of(id, h => h.Associative));
            Assert.Equal(2, Of(id, h => h.GetAssociatedObjectIds().Count));
            Assert.Equal(outer, Of(id, h => h.GetAssociatedObjectIdsAt(0)[0]));
            Assert.Equal(1295, Of(id, h => h.NumberOfHatchLines));
            Assert.Equal(1295, Of(id, h => h.GetHatchLinesData().Count));
            HatchLoop first = Of(id, h => h.GetLoopAt(0));
            Assert.False(first.IsPolyline);
            Assert.Null(first.Polyline);
            Assert.Equal(4, first.Curves.Count);
            var arc = Assert.IsType<CircularArc2d>(first.Curves[1]);
            Assert.Equal(62.5, arc.Center.X, 6);
            Assert.Equal(62.5, arc.Radius, 6);
            Assert.False(arc.IsClockWise);
            Assert.Equal(5.35589, arc.StartAngle, 5);
            Assert.Equal(7.210481, arc.EndAngle, 5);
            var round = Assert.IsType<CircularArc2d>(Of(id, h => h.GetLoopAt(1)).Curves[0]);
            Assert.Equal(2 * Math.PI, round.EndAngle - round.StartAngle, 9);
        }

        [Fact]
        public void ALineAlone_ClosesNoLoop()
        {
            ObjectId line = Append(Db, NewLine(0));
            var hatch = new Hatch();

            var refused = Assert.Throws<Exception>(() => hatch.AppendLoop(HatchLoopTypes.Default, Ids(line)));
            var none = Assert.Throws<Exception>(() => hatch.AppendLoop(HatchLoopTypes.Default, Ids()));

            Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
            Assert.Equal(ErrorStatus.InvalidInput, none.ErrorStatus);
        }

        [Fact]
        public void CurvesMeetingEndToEnd_AreOneLoop_InTheirOrder()
        {
            ObjectId arc = Append(Db, new Arc(new Point3d(0, 0, 0), 20, 0, Math.PI));
            ObjectId chord = Append(Db, new Line(new Point3d(20, 0, 0), new Point3d(-20, 0, 0)));
            var hatch = new Hatch();

            hatch.AppendLoop(HatchLoopTypes.External, Ids(arc, chord));

            Assert.Equal(2, hatch.GetLoopAt(0).Curves.Count);
            Assert.Equal(Math.PI * 200, hatch.Area, 6);
        }

        [Fact]
        public void LoopsAreInsertedAndRemovedByTheirPlace()
        {
            var hatch = new Hatch();
            var polyline = new HatchLoop(HatchLoopTypes.Polyline);
            polyline.Polyline.Add(new BulgeVertex(new Point2d(0, 0), 0));
            polyline.Polyline.Add(new BulgeVertex(new Point2d(5, 0), 0));
            polyline.Polyline.Add(new BulgeVertex(new Point2d(5, 5), 0));
            hatch.AppendLoop(polyline);
            hatch.AppendLoop(new HatchLoop(HatchLoopTypes.Default));
            Assert.Equal(1, hatch.NumberOfLoops);

            var edges = new Curve2dCollection();
            edges.Add(new LineSegment2d(new Point2d(0, 0), new Point2d(10, 0)));
            edges.Add(new CircularArc2d(new Point2d(5, 0), 5, 0, Math.PI, new Vector2d(1, 0), false));
            hatch.AppendLoop(HatchLoopTypes.External, edges, new IntegerCollection());
            hatch.InsertLoopAt(9, polyline);

            Assert.Equal(3, hatch.NumberOfLoops);
            Assert.Equal(HatchLoopTypes.External, hatch.LoopTypeAt(1));
            Assert.Equal(HatchLoopTypes.Default, hatch.LoopTypeAt(9));
            Assert.Equal(ErrorStatus.InvalidIndex, Assert.Throws<Exception>(() => hatch.GetLoopAt(9)).ErrorStatus);
            Assert.Equal(ErrorStatus.InvalidIndex, Assert.Throws<Exception>(() => hatch.RemoveLoopAt(-1)).ErrorStatus);
            hatch.RemoveLoopAt(0);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.False(hatch.GetLoopAt(0).IsPolyline);
        }

        [Fact]
        public void EdgesThatDoNotComeBack_AreALoopThatIsNotClosed()
        {
            var hatch = new Hatch();
            var edges = new Curve2dCollection();
            edges.Add(new LineSegment2d(new Point2d(0, 0), new Point2d(10, 0)));

            hatch.AppendLoop(HatchLoopTypes.Default, edges, new IntegerCollection());

            Assert.Equal(HatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
        }

        [Fact]
        public void AGradientGoesFromRedToBlue_AndAPatternKeepsNothingOfOne()
        {
            var hatch = new Hatch();
            hatch.SetGradient(GradientPatternType.PreDefinedGradient, "LINEAR");
            Assert.False(hatch.IsGradient);

            hatch.HatchObjectType = HatchObjectType.GradientObject;
            GradientColor[] colors = hatch.GetGradientColors();

            Assert.True(hatch.IsGradient);
            Assert.False(hatch.IsHatch);
            Assert.Equal("LINEAR", hatch.GradientName);
            Assert.Equal(HatchPatternType.UserDefined, hatch.PatternType);
            Assert.Equal(
                (255, 0, 0),
                (colors[0].get_Color().Red, colors[0].get_Color().Green, colors[0].get_Color().Blue)
            );
            Assert.Equal(255, colors[1].get_Color().Blue);
            Assert.Equal(
                ErrorStatus.NullHandle,
                Assert
                    .Throws<Exception>(() => hatch.SetGradient(GradientPatternType.PreDefinedGradient, "NOSUCH"))
                    .ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => hatch.ShadeTintValue = 2).ErrorStatus
            );
            Assert.Equal(ErrorStatus.InvalidInput, Assert.Throws<Exception>(() => hatch.GradientShift = 2).ErrorStatus);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => hatch.SetGradientColors(colors.Take(1).ToArray())).ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.NotApplicable,
                Assert.Throws<Exception>(() => hatch.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31")).ErrorStatus
            );

            hatch.GradientOneColorMode = true;
            Assert.Equal(2, hatch.GetGradientColors().Length);
        }

        [Fact]
        public void UTakesTheHatchBack_AndRedoMakesItAgain()
        {
            ObjectId outer = Append(Db, Box(100));
            string before = StateButTheSeed();
            ObjectId hatch;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var made = new Hatch();
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(made);
                tr.AddNewlyCreatedDBObject(made, true);
                made.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31");
                made.Associative = true;
                made.AppendLoop(HatchLoopTypes.External, Ids(outer));
                made.EvaluateHatch(true);
                tr.Commit();
                hatch = made.ObjectId;
            }

            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
            Assert.Equal(1, Of(hatch, h => h.NumberOfLoops));
        }

        [Fact]
        public void AnAbortLeavesTheBoundaryAsItWas()
        {
            ObjectId outer = Append(Db, Box(100));
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var made = new Hatch();
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(made);
                tr.AddNewlyCreatedDBObject(made, true);
                made.Associative = true;
                made.AppendLoop(HatchLoopTypes.External, Ids(outer));
                tr.Abort();
            }

            Assert.Equal(before, StateButTheSeed());
        }

        [Fact]
        public void AHatchIsMovedCopiedAndSaved()
        {
            ObjectId id = Hatched(out _, out _);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var hatch = (Hatch)tr.GetObject(id, OpenMode.ForWrite);
                hatch.BackgroundColor = Color.FromRgb(10, 20, 30);
                hatch.Origin = new Point2d(1, 2);
                hatch.TransformBy(Matrix3d.Scaling(2, Point3d.Origin));
                Assert.Equal(2.0, hatch.PatternScale, 9);
                var copy = (Hatch)hatch.GetTransformedCopy(Matrix3d.Displacement(new Vector3d(500, 0, 0)));
                Assert.Equal(2, copy.NumberOfLoops);
                tr.Commit();
            }

            foreach (string version in new[] { "AC1015", "AC1024", "AC1032" })
            {
                var stream = new MemoryStream();
                Document.Database.Save(stream, version);
                stream.Position = 0;
                DxfHatch read = DxfDatabase.Open(stream).ModelSpace.OfType<DxfHatch>().Single();

                Assert.Equal("ANSI31", read.PatternName);
                Assert.Equal(2, read.NumberOfLoops);
                Assert.Equal(2.0, read.PatternScale, 9);
            }
        }
    }
}
