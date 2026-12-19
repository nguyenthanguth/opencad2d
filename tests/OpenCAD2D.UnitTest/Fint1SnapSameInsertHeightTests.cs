using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Intersection snap offers the crossing of two curves only where they meet at one height, as AutoCAD 2021's
    /// (osnap pt "_int") does (probe on a drawing built in code: a block of a line at height 0 and a line at height 10 crossing
    /// in the plan gives nil for _int and the point for _app; the same two lines as plain entities, and as two INSERTs, give
    /// the same; a block of lines at one height gives the point; a difference of 1E-9 is one height, of 1E-7 is not). Two curves
    /// of one INSERT were taken as at one height whatever the block holds.
    /// </summary>
    public sealed class Fint1SnapSameInsertHeightTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private static DxfBlockReference Insert(DxfDatabase db, string name, GeoPoint3 at, params DxfLine[] lines)
        {
            var block = new DxfBlockTableRecord { Name = name };
            db.BlockTable.Add(block);

            foreach (DxfLine line in lines)
            {
                block.AppendEntity(line);
            }

            var reference = new DxfBlockReference(at, block);
            db.ModelSpace.AppendEntity(reference);
            return reference;
        }

        private static DxfLine Horizontal(double z) => new DxfLine(new GeoPoint3(-50, 0, z), new GeoPoint3(50, 0, z));

        private static DxfLine Vertical(double z) => new DxfLine(new GeoPoint3(0, -50, z), new GeoPoint3(0, 50, z));

        private static CadSnapResult SnapAt(CadDocument doc, CadSnapModes modes)
        {
            var snap = new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = modes,
                EntityOf = doc.FindEntity,
                Document = doc,
            };
            return snap.Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(0.3, 0.2), 5.0);
        }

        private static CadDocument BlockOf(double zHorizontal, double zVertical, bool withFarLine)
        {
            var db = new DxfDatabase("AC1027");
            DxfLine[] lines = withFarLine
                ? new[]
                {
                    Horizontal(zHorizontal),
                    Vertical(zVertical),
                    new DxfLine(new GeoPoint3(1000, 1000, 7), new GeoPoint3(1010, 1000, 7)),
                }
                : new[] { Horizontal(zHorizontal), Vertical(zVertical) };
            Insert(db, "B", new GeoPoint3(0, 0, 0), lines);
            return CadDocument.From(db, "fint1.dxf");
        }

        private static void AssertCrossing(CadSnapResult result)
        {
            Assert.NotNull(result);
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(0, 0), Tol));
        }

        private static void AssertNoIntersection(CadSnapResult result) =>
            Assert.True(result == null || result.Kind != CadSnapKind.Intersection);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoLinesOfOneInsertAtHeights0And10GiveNoIntersection(bool withFarLine)
        {
            CadDocument doc = BlockOf(0, 10, withFarLine);
            AssertNoIntersection(SnapAt(doc, CadSnapModes.Intersection));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoLinesOfOneInsertAtHeights0And10GiveTheApparentIntersection(bool withFarLine)
        {
            CadDocument doc = BlockOf(0, 10, withFarLine);
            CadSnapResult result = SnapAt(doc, CadSnapModes.ApparentIntersection);
            Assert.NotNull(result);
            Assert.Equal(CadSnapKind.ApparentIntersection, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(0, 0), Tol));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoLinesOfOneInsertAtOneHeightGiveTheIntersection(bool withFarLine) =>
            AssertCrossing(SnapAt(BlockOf(5, 5, withFarLine), CadSnapModes.Intersection));

        [Fact]
        public void TwoLinesOfOneInsertAHairApartInHeightGiveTheIntersection() =>
            AssertCrossing(SnapAt(BlockOf(5, 5 + 1E-9, false), CadSnapModes.Intersection));

        [Fact]
        public void TwoLinesOfOneInsertFurtherApartInHeightThanTheToleranceGiveNone() =>
            AssertNoIntersection(SnapAt(BlockOf(5, 5 + 1E-4, false), CadSnapModes.Intersection));

        [Fact]
        public void ABlockInsertedAtHeightKeepsTheHeightsOfItsLinesApart()
        {
            var db = new DxfDatabase("AC1027");
            Insert(db, "B", new GeoPoint3(0, 0, 100), Horizontal(0), Vertical(10));
            AssertNoIntersection(SnapAt(CadDocument.From(db, "fint1.dxf"), CadSnapModes.Intersection));
        }

        [Fact]
        public void ThreeLinesOfOneInsertTwoAtOneHeightAndOneAtAnotherGiveTheIntersectionOfTheTwo()
        {
            var db = new DxfDatabase("AC1027");
            Insert(
                db,
                "B",
                new GeoPoint3(0, 0, 0),
                Horizontal(0),
                Vertical(10),
                new DxfLine(new GeoPoint3(-50, -50, 0), new GeoPoint3(50, 50, 0))
            );
            AssertCrossing(SnapAt(CadDocument.From(db, "fint1.dxf"), CadSnapModes.Intersection));
        }

        [Fact]
        public void TwoPlainLinesAtHeights0And10GiveNoIntersection()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(Horizontal(0));
            db.ModelSpace.AppendEntity(Vertical(10));
            AssertNoIntersection(SnapAt(CadDocument.From(db, "fint1.dxf"), CadSnapModes.Intersection));
        }

        [Fact]
        public void TwoInsertsAtHeights0And10GiveNoIntersectionAndAtOneHeightGiveIt()
        {
            var db = new DxfDatabase("AC1027");
            Insert(
                db,
                "H",
                new GeoPoint3(0, 0, 0),
                Horizontal(0),
                new DxfLine(new GeoPoint3(1000, 1000, 7), new GeoPoint3(1010, 1000, 7))
            );
            Insert(
                db,
                "V",
                new GeoPoint3(0, 0, 0),
                Vertical(10),
                new DxfLine(new GeoPoint3(1000, 1100, 3), new GeoPoint3(1010, 1100, 3))
            );
            AssertNoIntersection(SnapAt(CadDocument.From(db, "fint1.dxf"), CadSnapModes.Intersection));

            var flat = new DxfDatabase("AC1027");
            Insert(
                flat,
                "H",
                new GeoPoint3(0, 0, 0),
                Horizontal(4),
                new DxfLine(new GeoPoint3(1000, 1000, 7), new GeoPoint3(1010, 1000, 7))
            );
            Insert(
                flat,
                "V",
                new GeoPoint3(0, 0, 0),
                Vertical(4),
                new DxfLine(new GeoPoint3(1000, 1100, 3), new GeoPoint3(1010, 1100, 3))
            );
            AssertCrossing(SnapAt(CadDocument.From(flat, "fint1.dxf"), CadSnapModes.Intersection));
        }

        [Fact]
        public void ANestedInsertKeepsTheHeightsOfItsLinesApart()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            db.BlockTable.Add(inner);
            inner.AppendEntity(Vertical(10));
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(outer);
            outer.AppendEntity(Horizontal(0));
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            outer.AppendEntity(new DxfLine(new GeoPoint3(1000, 1000, 7), new GeoPoint3(1010, 1000, 7)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), outer));
            AssertNoIntersection(SnapAt(CadDocument.From(db, "fint1.dxf"), CadSnapModes.Intersection));
        }

        [Fact]
        public void TheSameSnapFollowsAnEditOfAHeightInTheBlockAndItsUndo()
        {
            var db = new DxfDatabase("AC1027");
            DxfLine vertical = Vertical(10);
            Insert(db, "B", new GeoPoint3(0, 0, 0), Horizontal(0), vertical);
            CadDocument doc = CadDocument.From(db, "fint1.dxf");
            var snap = new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = CadSnapModes.Intersection,
                EntityOf = doc.FindEntity,
                Document = doc,
            };
            CadSnapResult Ask() => snap.Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(0.3, 0.2), 5.0);

            // Asked twice, so that the second answer is the one kept.
            AssertNoIntersection(Ask());
            AssertNoIntersection(Ask());

            CadEditResult lowered = doc.ApplyEdit(
                "REFCLOSE",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, "B") },
                s =>
                {
                    vertical.StartPoint = new GeoPoint3(0, -50, 0);
                    vertical.EndPoint = new GeoPoint3(0, 50, 0);
                }
            );
            Assert.True(lowered.Succeeded);
            AssertCrossing(Ask());
            AssertCrossing(Ask());

            Assert.True(doc.Undo());
            AssertNoIntersection(Ask());
        }
    }
}
