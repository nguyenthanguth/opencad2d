using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The grips of a linear parameter measured from its middle, as AutoCAD 2021 drags them: from both ends at once, so that
    /// a drag of 20 takes a distance of 100 to 140. The block is 100 wide with a line from (30, 20) to (60, 20).
    /// </summary>
    public sealed class DynamicMiddleGripTests
    {
        private static CadDocument Placed(string action, string followed, params object[] options) =>
            PlacedAs(null, action, followed, options);

        // The same with the INSERT turned or scaled before the drawing is opened.
        private static CadDocument PlacedAs(
            Action<DxfBlockReference> placing,
            string action,
            string followed,
            params object[] options
        )
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "PART", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var across = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(100, 10, 0));
            var short_ = new DxfLine(new GeoPoint3(30, 20, 0), new GeoPoint3(60, 20, 0));
            block.AppendEntity(across);
            block.AppendEntity(short_);
            var reference = new DxfBlockReference(new GeoPoint3(1000, 500, 0), block);
            db.ModelSpace.AppendEntity(reference);
            placing?.Invoke(reference);
            CadDocument document = CadDocument.From(db, "part.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "PART");
            Run(
                session,
                new object[] { "BPARAMETER", "Linear", "Label", "Width", "Base", "Midpoint" }
                    .Concat(options)
                    .Concat(new object[] { P(0, 0), P(100, 0), P(50, -20), Enter })
                    .ToArray()
            );

            if (action == "Move")
            {
                Run(session, "BACTION", "Move", P(50, 0), Enter, new[] { short_.Handle }, Enter);
            }
            else
            {
                object point = followed == null ? Enter : (object)followed;
                GeoPoint2 corner = followed == null ? P(90, 0) : P(-10, 0);
                GeoPoint2 other = followed == null ? P(110, 15) : P(10, 15);
                Run(session, "BACTION", "sTretch", P(50, 0), point, corner, other, new[] { across.Handle }, Enter);
            }

            if (session.IsRunning)
            {
                Run(session, Enter);
            }

            Run(session, "BSAVE", "BCLOSE");
            Assert.Null(document.BlockEditor);
            return document;
        }

        private static DxfBlockReference Insert(CadDocument document) =>
            All<DxfBlockReference>(document.ModelSpace).Single();

        private static double Width(CadDocument document) =>
            (double)
                Insert(document).DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == "Width").Value;

        // The lines of the block the INSERT draws, their ends along x, in the block's coordinates.
        private static string Lines(CadDocument document) =>
            string.Join(
                " ",
                Insert(document)
                    .BlockTableRecord.OfType<DxfLine>()
                    .Where(l => !l.IsErased)
                    .OrderBy(l => l.StartPoint.Y)
                    .Select(l => Math.Round(l.StartPoint.X, 6) + ".." + Math.Round(l.EndPoint.X, 6))
            );

        private static CadGrip GripAt(CadDocument document, double x) =>
            CadGrips
                .Of(Insert(document))
                .Single(g => g.Kind == CadGripKind.CustomLinear && Math.Abs(g.Point.X - x) < 1e-6);

        private static CadEditResult Drag(CadDocument document, CadGrip grip, double x, double y) =>
            CadGrips.Drag(document, Insert(document).Handle, grip.Index, new GeoPoint2(x, y));

        [Fact]
        public void TheEndGripMovesBothEnds()
        {
            CadDocument document = Placed("Move", null);
            CadGrip end = GripAt(document, 1100);

            CadEditResult result = Drag(document, end, 1120, 500);

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(140.0, Width(document), 9);
            Assert.Equal("0..100 50..80", Lines(document));
            GripAt(document, 1120);

            Assert.True(document.Undo());
            Assert.Equal(100.0, Width(document), 9);
            Assert.Equal("0..100 30..60", Lines(document));
            Assert.True(document.Redo());
            Assert.Equal(140.0, Width(document), 9);
            Assert.Equal("0..100 50..80", Lines(document));
        }

        [Fact]
        public void TheEndGripOfAStretchStretchesAndOffItsLineOnlyItsShareCounts()
        {
            CadDocument document = Placed("sTretch", null);

            Assert.True(Drag(document, GripAt(document, 1100), 1120, 537).Succeeded);

            Assert.Equal(140.0, Width(document), 9);
            Assert.Equal("0..120 30..60", Lines(document));
        }

        [Fact]
        public void TheBaseGripMovesBothEndsTheOtherWay()
        {
            CadDocument document = Placed("sTretch", "sTart point");

            Assert.True(Drag(document, GripAt(document, 1000), 980, 500).Succeeded);

            Assert.Equal(140.0, Width(document), 9);
            Assert.Equal("-20..100 30..60", Lines(document));
            GripAt(document, 980);
            GripAt(document, 1120);
        }

        [Fact]
        public void TheDistanceIsTakenToTheValueSet()
        {
            CadDocument document = Placed("Move", null, "Value set", "Increment", "30", "40", "400");

            Assert.True(Drag(document, GripAt(document, 1100), 1120, 500).Succeeded);

            Assert.Equal(130.0, Width(document), 9);
            Assert.Equal("0..100 45..75", Lines(document));
        }

        [Fact]
        public void AGripTakenPastTheMiddleIsRefused()
        {
            CadDocument document = Placed("Move", null);

            CadEditResult result = Drag(document, GripAt(document, 1100), 1040, 500);

            Assert.False(result.Succeeded);
            Assert.Equal("The distance must be above nought.", result.Message);
            Assert.Equal(100.0, Width(document), 9);
        }

        // A point of the block where the INSERT draws it.
        private static GeoPoint2 World(CadDocument document, double x, double y)
        {
            GeoPoint3 at = Insert(document).BlockTransform.Transform(new GeoPoint3(x, y, 0));
            return new GeoPoint2(at.X, at.Y);
        }

        private static CadGrip GripAt(CadDocument document, GeoPoint2 at) =>
            CadGrips
                .Of(Insert(document))
                .Single(g => g.Kind == CadGripKind.CustomLinear && g.Point.IsEqualTo(at, Tolerance.Default));

        [Theory]
        [InlineData(30.0, 1.0, 1.0)]
        [InlineData(0.0, 2.0, 2.0)]
        [InlineData(0.0, -1.0, 1.0)]
        [InlineData(90.0, -0.5, -0.5)]
        [InlineData(200.0, -2.5, 2.5)]
        [InlineData(45.0, 3.0, -3.0)]
        public void BothGripsOfATurnedScaledOrMirroredReferenceAreMeasuredInTheBlock(double turn, double sx, double sy)
        {
            CadDocument document = PlacedAs(
                i =>
                {
                    i.Rotation = turn * Math.PI / 180.0;
                    i.ScaleFactors = new GeoVector3(sx, sy, Math.Abs(sx));
                },
                "sTretch",
                "sTart point"
            );
            DxfBlockReference insert = Insert(document);
            // The property reads the block's distance times the scale, as AutoCAD 2021 reads a length.
            double scale = Math.Abs(sx);

            // The end grip 20 of the block on, and 7 off the line, which does not count.
            CadEditResult result = CadGrips.Drag(
                document,
                insert.Handle,
                GripAt(document, World(document, 100, 0)).Index,
                World(document, 120, 7)
            );

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(140.0 * scale, Width(document), 6);
            GripAt(document, World(document, 120, 0));

            // Then the start grip, which stands 20 before the block's origin now, 10 further out.
            result = CadGrips.Drag(
                document,
                Insert(document).Handle,
                GripAt(document, World(document, -20, 0)).Index,
                World(document, -30, -4)
            );

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(160.0 * scale, Width(document), 6);
            GripAt(document, World(document, -30, 0));
            GripAt(document, World(document, 130, 0));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(100.0 * scale, Width(document), 6);
            Assert.True(document.Redo());
            Assert.True(document.Redo());
            Assert.Equal(160.0 * scale, Width(document), 6);
        }

        [Fact]
        public void AnUnequallyScaledReferenceHasNoGripsOfItsOwn()
        {
            CadDocument document = PlacedAs(i => i.ScaleFactors = new GeoVector3(2.0, 1.0, 1.0), "Move", null);

            Assert.DoesNotContain(CadGrips.Of(Insert(document)), g => g.Kind == CadGripKind.CustomLinear);
        }

        [Theory]
        [InlineData("AC1024", "dxf")]
        [InlineData("AC1024", "dwg")]
        [InlineData("AC1032", "dxf")]
        [InlineData("AC1032", "dwg")]
        public void TheDraggedReferenceReadsBackFromTheFile(string version, string kind)
        {
            CadDocument document = Placed("Move", null);
            Assert.True(Drag(document, GripAt(document, 1100), 1120, 500).Succeeded);
            string folder = Environment.GetEnvironmentVariable("C35_OUT");
            string path = System.IO.Path.Combine(
                folder ?? System.IO.Path.GetTempPath(),
                "c35_middle_" + version + "_" + Guid.NewGuid().ToString("N") + "." + kind
            );
            try
            {
                document.SaveAs(path, version, null);
                CadDocument read = CadDocument.Open(path);
                Assert.Equal(140.0, Width(read), 6);
                Assert.Equal("0..100 50..80", Lines(read));
            }
            finally
            {
                if (folder == null)
                {
                    System.IO.File.Delete(path);
                }
            }
        }
    }
}
