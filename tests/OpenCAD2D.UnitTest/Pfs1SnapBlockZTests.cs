using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Intersection snap asks, for each pair of curves it crosses, whether the two lie at one height; for a block
    /// reference that is read from a summary of the block kept on the display list (<c>BlockZCache</c>). An edit makes a new
    /// display list, and the summaries must go on with it for the references the edit did not touch, and only for those.
    /// </summary>
    public sealed class Pfs1SnapBlockZTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        /// <summary>
        /// A drawing with a horizontal line at height 0 and a block "B" placed at the origin whose vertical line crosses it at
        /// (0, 0); the block also holds one line at height 7 far away so that its heights are not all one (a block of one height
        /// is read in one step).
        /// </summary>
        private static CadDocument CrossingDrawing(out DxfBlockReference insert, out DxfLine inside)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            inside = new DxfLine(new GeoPoint3(0, -50, 0), new GeoPoint3(0, 50, 0));
            block.AppendEntity(inside);
            block.AppendEntity(new DxfLine(new GeoPoint3(1000, 1000, 7), new GeoPoint3(1010, 1000, 7)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-50, 0, 0), new GeoPoint3(50, 0, 0)));
            insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            return CadDocument.From(db, "pfs1.dxf");
        }

        private static ObjectSnap IntersectionSnap(CadDocument doc) =>
            new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = CadSnapModes.Intersection,
                EntityOf = doc.FindEntity,
                Document = doc,
            };

        private static CadSnapResult SnapAtCrossing(CadDocument doc, ObjectSnap snap) =>
            snap.Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(0.3, 0.2), 5.0);

        private static void AddFarLine(CadDocument doc)
        {
            CadEditResult added = doc.ApplyEdit("ADDLINE", null, s =>
                s.Append(doc.ModelSpace, new DxfLine(new GeoPoint3(500, 500, 0), new GeoPoint3(600, 500, 0)))
            );
            Assert.True(added.Succeeded);
        }

        private static object SummaryOf(CadDocument doc, DxfBlockReference insert) =>
            doc.GetDisplay(doc.ModelSpace).BlockZCache != null
            && doc.GetDisplay(doc.ModelSpace).BlockZCache.TryGetValue(insert.Handle, out object summary)
                ? summary
                : null;

        [Fact]
        public void TheSnapMeetsTheBlockLineAtItsCrossingBeforeAnyEdit()
        {
            CadDocument doc = CrossingDrawing(out _, out _);
            CadSnapResult result = SnapAtCrossing(doc, IntersectionSnap(doc));
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(0, 0), Tol));
        }

        [Fact]
        public void AnEditElsewhereKeepsTheSummaryOfABlockReferenceItDidNotTouch()
        {
            CadDocument doc = CrossingDrawing(out DxfBlockReference insert, out _);
            Assert.Equal(CadSnapKind.Intersection, SnapAtCrossing(doc, IntersectionSnap(doc)).Kind);
            object before = SummaryOf(doc, insert);
            Assert.NotNull(before);
            DisplayList2 listBefore = doc.GetDisplay(doc.ModelSpace);

            AddFarLine(doc);

            Assert.NotSame(listBefore, doc.GetDisplay(doc.ModelSpace));
            Assert.Same(before, SummaryOf(doc, insert));
            CadSnapResult after = SnapAtCrossing(doc, IntersectionSnap(doc));
            Assert.Equal(CadSnapKind.Intersection, after.Kind);
            Assert.True(after.Point.IsEqualTo(new GeoPoint2(0, 0), Tol));
        }

        [Fact]
        public void ASummaryGoesOnThroughSeveralEditsInARow()
        {
            CadDocument doc = CrossingDrawing(out DxfBlockReference insert, out _);
            SnapAtCrossing(doc, IntersectionSnap(doc));
            object before = SummaryOf(doc, insert);

            for (int i = 0; i < 3; i++)
            {
                AddFarLine(doc);
                Assert.Same(before, SummaryOf(doc, insert));
            }
        }

        [Fact]
        public void MovingTheReferenceInHeightDropsItsSummaryAndTheSnapNoLongerMeetsTheLine()
        {
            CadDocument doc = CrossingDrawing(out DxfBlockReference insert, out _);
            ObjectSnap snap = IntersectionSnap(doc);
            Assert.Equal(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);
            object before = SummaryOf(doc, insert);
            Assert.NotNull(before);

            CadEditResult moved = doc.ApplyEdit(
                "MOVE",
                new[] { new CadEditRecord(CadEditRecordKind.Transformed, insert.Handle) },
                s => insert.Position = new GeoPoint3(0, 0, 10)
            );
            Assert.True(moved.Succeeded);

            Assert.NotSame(before, SummaryOf(doc, insert));

            // The block's vertical line now stands at height 10, the horizontal line at 0: they do not meet.
            Assert.NotEqual(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);
        }

        [Fact]
        public void RedefiningTheBlockDropsTheSummaryAndTheSnapFollowsTheNewDefinition()
        {
            CadDocument doc = CrossingDrawing(out DxfBlockReference insert, out DxfLine inside);
            ObjectSnap snap = IntersectionSnap(doc);
            Assert.Equal(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);
            Assert.NotNull(SummaryOf(doc, insert));

            // As REFEDIT closing or a block saved does: a table change that names the block.
            CadEditResult redefined = doc.ApplyEdit(
                "REFCLOSE",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, "B") },
                s =>
                {
                    inside.StartPoint = new GeoPoint3(0, -50, 10);
                    inside.EndPoint = new GeoPoint3(0, 50, 10);
                }
            );
            Assert.True(redefined.Succeeded);

            // The block's line now stands at height 10: its crossing with the height-0 line is not at one height.
            Assert.Null(SummaryOf(doc, insert));
            Assert.NotEqual(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);
        }

        [Fact]
        public void SavingTheBlockInTheBlockEditorMakesTheSnapFollowTheSavedBlock()
        {
            CadDocument doc = CrossingDrawing(out DxfBlockReference insert, out _);
            ObjectSnap snap = IntersectionSnap(doc);
            Assert.Equal(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);
            Assert.NotNull(SummaryOf(doc, insert));

            Assert.True(doc.OpenBlockEditor("B").Succeeded);
            DxfLine edited = doc
                .BlockEditor.Space.Block.OfType<DxfLine>()
                .First(l => Math.Abs(l.StartPoint.X) < 1.0 && Math.Abs(l.EndPoint.X) < 1.0);
            CadEditResult raised = doc.ApplyEdit(
                "PROPERTIES",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, edited.Handle, "Start Z") },
                s =>
                {
                    edited.StartPoint = new GeoPoint3(0, -50, 10);
                    edited.EndPoint = new GeoPoint3(0, 50, 10);
                }
            );
            Assert.True(raised.Succeeded);
            Assert.True(doc.CloseBlockEditor(true).Succeeded);

            Assert.NotEqual(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);

            // An undo of the save brings the first definition back, and the snap meets the line again.
            Assert.True(doc.Undo());
            Assert.Equal(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);
        }

        [Fact]
        public void UndoAndRedoOfAMoveInHeightKeepTheSnapRight()
        {
            CadDocument doc = CrossingDrawing(out DxfBlockReference insert, out _);
            ObjectSnap snap = IntersectionSnap(doc);
            Assert.Equal(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);

            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, insert.Handle) }, s =>
                    insert.Position = new GeoPoint3(0, 0, 10)
                ).Succeeded
            );
            Assert.NotEqual(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);

            Assert.True(doc.Undo());
            Assert.Equal(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);

            Assert.True(doc.Redo());
            Assert.NotEqual(CadSnapKind.Intersection, SnapAtCrossing(doc, snap).Kind);
        }

        [Fact]
        public void AnEditThatErasesTheReferenceLeavesNoSummaryOfIt()
        {
            CadDocument doc = CrossingDrawing(out DxfBlockReference insert, out _);
            ObjectSnap snap = IntersectionSnap(doc);
            SnapAtCrossing(doc, snap);
            string handle = insert.Handle;
            Assert.NotNull(SummaryOf(doc, insert));

            Assert.True(
                doc.ApplyEdit("ERASE", new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) }, s =>
                    insert.Erase()
                ).Succeeded
            );

            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
            Assert.True(list.BlockZCache == null || !list.BlockZCache.ContainsKey(handle));
        }

        [Fact]
        public void EditingOneReferenceOfAnAnonymousBlockDropsTheSummaryOfTheOtherReferenceToIt()
        {
            var db = new DxfDatabase("AC1027");
            var anonymous = new DxfBlockTableRecord { Name = "*U" };
            db.BlockTable.Add(anonymous);
            anonymous.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            anonymous.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 5), new GeoPoint3(0, 10, 5)));
            var plain = new DxfBlockTableRecord { Name = "PLAIN" };
            db.BlockTable.Add(plain);
            plain.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            plain.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 5), new GeoPoint3(0, 10, 5)));
            var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), anonymous);
            var second = new DxfBlockReference(new GeoPoint3(100, 0, 0), anonymous);
            var other = new DxfBlockReference(new GeoPoint3(200, 0, 0), plain);
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            db.ModelSpace.AppendEntity(other);
            CadDocument doc = CadDocument.From(db, "pfs1-anonymous.dxf");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);

            // The summaries of all three, as the snap makes them.
            foreach (DxfBlockReference reference in new[] { first, second, other })
            {
                CadCommands.TryEntityZsAt(list, reference, new GeoPoint2(5, 0), 1E-6, new List<double>());
                Assert.NotNull(SummaryOf(doc, reference));
            }

            object keptBefore = SummaryOf(doc, other);

            CadEditResult moved = doc.ApplyEdit(
                "MOVE",
                new[] { new CadEditRecord(CadEditRecordKind.Transformed, first.Handle) },
                s => first.Position = new GeoPoint3(0, 50, 0)
            );
            Assert.True(moved.Succeeded);

            // The edited reference and the one that draws the same anonymous picture are read again; the one of a named block is not.
            Assert.Null(SummaryOf(doc, first));
            Assert.Null(SummaryOf(doc, second));
            Assert.Same(keptBefore, SummaryOf(doc, other));
        }
    }

    /// <summary>
    /// The first Intersection snap after an edit of a drawing with big blocks, and the apparent crossings of a crowd of lines,
    /// timed. They sit in <see cref="ViewerSpeedCollection"/>, which runs alone.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Pfs1SnapSpeedTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);
        private readonly ITestOutputHelper _output;

        public Pfs1SnapSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// A block of 20000 lines at two heights (a block of one height is read in one step), placed once at the origin where a
        /// horizontal line of the drawing crosses its vertical line.
        /// </summary>
        private static CadDocument BigBlockDrawing(out DxfBlockReference insert)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "BIG" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, -50, 0), new GeoPoint3(0, 50, 0)));

            for (int i = 0; i < 20000; i++)
            {
                double x = 1000 + (i % 200) * 20.0;
                double y = 1000 + (i / 200) * 20.0;
                double z = (i & 1) == 0 ? 0.0 : 5.0;
                block.AppendEntity(new DxfLine(new GeoPoint3(x, y, z), new GeoPoint3(x + 15, y + 5, z)));
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-50, 0, 0), new GeoPoint3(50, 0, 0)));
            insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            return CadDocument.From(db, "pfs1-big.dxf");
        }

        private static double SnapMs(CadDocument doc, ObjectSnap snap, out CadSnapResult result)
        {
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);
            var watch = Stopwatch.StartNew();
            result = snap.Snap(pick, new GeoPoint2(0.3, 0.2), 5.0);
            return watch.Elapsed.TotalMilliseconds;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFirstIntersectionSnapAfterAnEditDoesNotReadTheBigBlockAgain()
        {
            CadDocument doc = BigBlockDrawing(out _);
            var snap = new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = CadSnapModes.Intersection,
                EntityOf = doc.FindEntity,
                Document = doc,
            };

            double cold = SnapMs(doc, snap, out CadSnapResult first);
            Assert.Equal(CadSnapKind.Intersection, first.Kind);
            double warm = SnapMs(doc, snap, out _);

            var afterEdit = new List<double>();

            for (int i = 0; i < 3; i++)
            {
                CadEditResult added = doc.ApplyEdit("ADDLINE", null, s =>
                    s.Append(
                        doc.ModelSpace,
                        new DxfLine(new GeoPoint3(500 + i, 500, 0), new GeoPoint3(600 + i, 500, 0))
                    )
                );
                Assert.True(added.Succeeded);
                afterEdit.Add(SnapMs(doc, snap, out CadSnapResult again));
                Assert.Equal(CadSnapKind.Intersection, again.Kind);
                Assert.True(again.Point.IsEqualTo(new GeoPoint2(0, 0), Tol));
            }

            afterEdit.Sort();
            double median = afterEdit[1];
            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "cold {0:F1} ms, warm {1:F2} ms, first after an edit: {2}",
                    cold,
                    warm,
                    string.Join(", ", afterEdit.Select(t => t.ToString("F1", CultureInfo.InvariantCulture)))
                )
            );
            Assert.True(cold > 20.0, "the cold snap should have read the block: " + cold);
            Assert.True(median * 4.0 < cold, $"after an edit {median:F1} ms, cold {cold:F1} ms");
            Assert.True(median < 150.0, $"after an edit {median:F1} ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheApparentIntersectionOfAThousandsOfLinesIsFoundInTenthsOfASecond()
        {
            const int count = 8000;
            var db = new DxfDatabase("AC1027");
            var random = new Random(41);

            for (int i = 0; i < count; i++)
            {
                double angle = random.NextDouble() * Math.PI;
                double ox = (random.NextDouble() - 0.5) * 20.0;
                double oy = (random.NextDouble() - 0.5) * 20.0;
                double cos = Math.Cos(angle) * 300.0;
                double sin = Math.Sin(angle) * 300.0;
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(ox - cos, oy - sin, 0), new GeoPoint3(ox + cos, oy + sin, 0))
                );
            }

            CadDocument doc = CadDocument.From(db, "pfs1-crowd.dxf");
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);
            var snap = new ObjectSnap(Tol) { IsOn = true, Modes = CadSnapModes.ApparentIntersection };
            var times = new List<double>();
            CadSnapResult result = null;

            for (int i = 0; i < 4; i++)
            {
                var watch = Stopwatch.StartNew();
                result = snap.Snap(pick, new GeoPoint2(0.5, -0.5), 25.0);
                times.Add(watch.Elapsed.TotalMilliseconds);
            }

            times.RemoveAt(0);
            times.Sort();
            _output.WriteLine(
                "apparent snap of "
                    + count
                    + " lines: "
                    + string.Join(", ", times.Select(t => t.ToString("F1", CultureInfo.InvariantCulture)))
            );
            Assert.Equal(CadSnapKind.ApparentIntersection, result.Kind);
            Assert.True(times[1] < 100.0, $"median {times[1]:F1} ms");
        }
    }
}
