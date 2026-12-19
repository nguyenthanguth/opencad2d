using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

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
        public void ThreeLinesOfOneInsertTwoAtOneHeightAndOneAtAnotherGiveTheIntersectionOfTheTwoOnly()
        {
            var db = new DxfDatabase("AC1027");

            // The diagonal at height 0 meets the horizontal at height 0 at (10, 0), and the vertical at height 10 at (0, -10)
            // and nowhere else; the horizontal and the vertical cross at the origin, at heights 0 and 10.
            Insert(
                db,
                "B",
                new GeoPoint3(0, 0, 0),
                Horizontal(0),
                Vertical(10),
                new DxfLine(new GeoPoint3(-50, -60, 0), new GeoPoint3(50, 40, 0))
            );
            CadDocument doc = CadDocument.From(db, "fint1.dxf");
            var snap = new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = CadSnapModes.Intersection,
                EntityOf = doc.FindEntity,
                Document = doc,
            };
            CadSnapResult result = snap.Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(0.3, 0.2), 15.0);
            Assert.NotNull(result);
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(10, 0), Tol), "the point was " + result.Point);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void EveryCellOfAnArrayKeepsTheHeightsOfItsLinesApart(int cell)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            block.AppendEntity(Horizontal(0));
            block.AppendEntity(Vertical(10));
            db.ModelSpace.AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 3, 1, 200, 200));
            CadDocument doc = CadDocument.From(db, "fint1.dxf");
            var snap = new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = CadSnapModes.Intersection,
                EntityOf = doc.FindEntity,
                Document = doc,
            };
            CadSnapResult result = snap.Snap(
                doc.GetPickIndex(doc.ModelSpace),
                new GeoPoint2(cell * 200 + 0.3, 0.2),
                5.0
            );
            AssertNoIntersection(result);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public void EveryCellOfAnArrayNestedInABlockKeepsTheHeightsOfItsLinesApartAndMeetsAtOneHeight(int cell)
        {
            foreach (double vertical in new[] { 10.0, 0.0 })
            {
                var db = new DxfDatabase("AC1027");
                var inner = new DxfBlockTableRecord { Name = "INNER" };
                db.BlockTable.Add(inner);
                inner.AppendEntity(Horizontal(0));
                inner.AppendEntity(Vertical(vertical));
                var outer = new DxfBlockTableRecord { Name = "OUTER" };
                db.BlockTable.Add(outer);
                outer.AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), inner, 3, 1, 200, 200));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), outer));
                CadDocument doc = CadDocument.From(db, "fint1.dxf");
                var snap = new ObjectSnap(Tol)
                {
                    IsOn = true,
                    Modes = CadSnapModes.Intersection,
                    EntityOf = doc.FindEntity,
                    Document = doc,
                };
                CadSnapResult result = snap.Snap(
                    doc.GetPickIndex(doc.ModelSpace),
                    new GeoPoint2(cell * 200 + 0.3, 0.2),
                    5.0
                );

                if (vertical == 10.0)
                {
                    AssertNoIntersection(result);
                }
                else
                {
                    Assert.NotNull(result);
                    Assert.Equal(CadSnapKind.Intersection, result.Kind);
                    Assert.True(result.Point.IsEqualTo(new GeoPoint2(cell * 200, 0), Tol));
                }
            }
        }

        [Fact]
        public void TwoCurvesOfAnExternalReferenceMeetAsBeforeForTheirBlockRecordHoldsNone()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "fint1", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var source = new DxfDatabase("AC1027");
                source.ModelSpace.AppendEntity(Horizontal(0));
                source.ModelSpace.AppendEntity(Vertical(10));
                source.Save(Path.Combine(folder, "site.dxf"));
                var host = new DxfDatabase("AC1027");
                DxfBlockTableRecord xref = host.AttachXref(".\\site.dxf", "site");
                host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xref));
                string path = Path.Combine(folder, "host.dxf");
                host.Save(path);
                CadDocument document = CadDocument.Open(path);
                DxfBlockTableRecord record = document.Database.BlockTable["site"];

                // The block of an external reference is the host's own record with no curves in it (its drawing is read by the
                // display), so the lists of curves, kept by the edit count of the host's file, hold nothing of it.
                Assert.True(record.IsFromExternalReference);
                CadSnapResult result = SnapAt(document, CadSnapModes.Intersection);
                Assert.NotNull(result);
                Assert.Equal(CadSnapKind.Intersection, result.Kind);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ACurveOnAFrozenLayerIsNotCountedAndOneOnALayerThatIsOnIs()
        {
            foreach (bool frozen in new[] { true, false })
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "SIDE", IsFrozen = frozen });

                // A third line through the crossing at height 0: with its layer thawed the horizontal meets it there.
                var third = new DxfLine(new GeoPoint3(-50, -50, 0), new GeoPoint3(50, 50, 0)) { Layer = "SIDE" };
                Insert(db, "B", new GeoPoint3(0, 0, 0), Vertical(10), Horizontal(0), third);
                CadSnapResult result = SnapAt(CadDocument.From(db, "fint1.dxf"), CadSnapModes.Intersection);

                if (frozen)
                {
                    AssertNoIntersection(result);
                }
                else
                {
                    AssertCrossing(result);
                }
            }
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

    /// <summary>
    /// The Intersection snap over references whose lines cross at two heights, timed: tens of thousands of nested references
    /// and a dense grid of crossings in one block. They sit in <see cref="ViewerSpeedCollection"/>, which runs alone.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Fint1SnapSameInsertHeightSpeedTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-3, 1e-3);
        private readonly ITestOutputHelper _output;

        public Fint1SnapSameInsertHeightSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static DxfLine Line(double x0, double y0, double z0, double x1, double y1, double z1) =>
            new DxfLine(new GeoPoint3(x0, y0, z0), new GeoPoint3(x1, y1, z1));

        private static ObjectSnap SnapOf(CadDocument doc) =>
            new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = CadSnapModes.Intersection,
                EntityOf = doc.FindEntity,
                Document = doc,
            };

        private static double Ms(
            ObjectSnap snap,
            CadDocument doc,
            GeoPoint2 at,
            double aperture,
            out CadSnapResult result
        )
        {
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);
            var watch = Stopwatch.StartNew();
            result = snap.Snap(pick, at, aperture);
            return watch.Elapsed.TotalMilliseconds;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFirstIntersectionAtACrossingOfTwoHeightsAmongThirtyFourThousandNestedReferencesTakesUnder250Milliseconds()
        {
            var db = new DxfDatabase("AC1027");
            var leaf = new DxfBlockTableRecord { Name = "LEAF" };
            db.BlockTable.Add(leaf);

            for (int i = 0; i < 20; i++)
            {
                double z = (i & 1) == 0 ? 0.0 : 5.0;
                leaf.AppendEntity(Line(0, i, z, 15, i + 5, z));
            }

            var block = new DxfBlockTableRecord { Name = "HEAVY" };
            db.BlockTable.Add(block);
            block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
            block.AppendEntity(Line(0, -50, 10, 0, 50, 10));

            for (int i = 0; i < 34000; i++)
            {
                block.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(100 + (i % 200) * 20.0, 100 + (i / 200) * 30.0, 0), leaf)
                );
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadDocument doc = CadDocument.From(db, "fint1-heavy.dxf");
            ObjectSnap snap = SnapOf(doc);
            Ms(snap, doc, new GeoPoint2(5000, 5000), 1.0, out _);
            double cold = Ms(snap, doc, new GeoPoint2(0.3, 0.2), 5.0, out CadSnapResult result);
            double warm = Ms(snap, doc, new GeoPoint2(0.4, 0.2), 5.0, out _);
            _output.WriteLine(
                "34 000 nested references: first "
                    + cold.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, next "
                    + warm.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms"
            );

            Assert.True(result == null || result.Kind != CadSnapKind.Intersection);
            Assert.True(
                cold < 250.0,
                "the first snap took " + cold.ToString("F1", CultureInfo.InvariantCulture) + " ms"
            );
            Assert.True(warm < 50.0, "the next snap took " + warm.ToString("F1", CultureInfo.InvariantCulture) + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AMoveAmongSixHundredCrossingsOfTwoHeightsInOneBlockTakesUnder50Milliseconds()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "GRID" };
            db.BlockTable.Add(block);

            for (int i = 0; i < 25; i++)
            {
                block.AppendEntity(Line(-5, i * 0.2, 0, 5, i * 0.2, 0));
                block.AppendEntity(Line(i * 0.2, -5, 10, i * 0.2, 5, 10));
            }

            for (int i = 0; i < 20000; i++)
            {
                block.AppendEntity(Line(1000, i, 0, 1010, i, 0));
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadDocument doc = CadDocument.From(db, "fint1-grid.dxf");
            ObjectSnap snap = SnapOf(doc);
            Ms(snap, doc, new GeoPoint2(300, 300), 1.0, out _);
            double first = Ms(snap, doc, new GeoPoint2(2.5, 2.5), 1.0, out CadSnapResult result);
            double worst = 0.0;

            for (int k = 1; k <= 5; k++)
            {
                worst = Math.Max(worst, Ms(snap, doc, new GeoPoint2(2.5 + k * 0.1, 2.5), 1.0, out _));
            }

            _output.WriteLine(
                "grid: first "
                    + first.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, moves up to "
                    + worst.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms"
            );
            Assert.True(result == null || result.Kind != CadSnapKind.Intersection);
            Assert.True(
                first < 150.0,
                "the first snap took " + first.ToString("F1", CultureInfo.InvariantCulture) + " ms"
            );
            Assert.True(worst < 50.0, "a move took " + worst.ToString("F1", CultureInfo.InvariantCulture) + " ms");
        }
    }
}
