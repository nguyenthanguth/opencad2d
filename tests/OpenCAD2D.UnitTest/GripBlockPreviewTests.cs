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
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The preview of a grip dragged on a block reference: the insertion grip, which only moves the reference, previews as MOVE
    /// does, the objects of the block drawn under the move and none made anew at each cursor point; the grip of an attribute
    /// keeps the copy the first cursor point made. What each draws is what the drag commits.
    /// </summary>
    public sealed class GripBlockPreviewTests
    {
        /// <summary>
        /// A block BIG of <paramref name="lines"/> short lines in rows of a hundred and a circle, inserted at (1000, 500), with
        /// the attribute V1 at (1010, 510) when <paramref name="attribute"/> is set.
        /// </summary>
        internal static CadDocument Block(int lines, bool attribute, out string handle, out CadCommandSession session)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "BIG" };
            database.BlockTable.Add(block);

            for (int i = 0; i < lines; i++)
            {
                double x = i % 100;
                double y = i / 100;
                block.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 0.5, y + 0.25, 0)));
            }

            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 20.0));
            var insert = new DxfBlockReference(new GeoPoint3(1000, 500, 0), block);
            database.ModelSpace.AppendEntity(insert);

            if (attribute)
            {
                insert.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference(new GeoPoint3(1010, 510, 0), "V1", "TAG1", null)
                );
            }

            handle = insert.Handle;
            CadDocument document = CadDocument.From(database, "pfn1.dxf");
            session = Session(document);
            session.Tolerance = Tolerance.Default;

            return document;
        }

        /// <summary>The grip of the reference that <paramref name="wanted"/> picks.</summary>
        private static CadGrip GripOf(CadDocument document, string handle, Func<CadGrip, bool> wanted) =>
            CadGrips.Shown(document, Entity<DxfBlockReference>(document, handle)).First(wanted);

        private static bool IsInsertion(CadGrip g) => g.Kind == CadGripKind.Insertion && g.Role == CadGripRole.None;

        private static bool IsAttribute(CadGrip g) => g.Role == CadGripRole.BlockAttribute;

        private static CadPreview Started(CadDocument document, CadCommandSession session, string handle, CadGrip grip)
        {
            document.Selection.Set(new[] { handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, grip.Index) }));
            return session.Prompt.Preview;
        }

        [Fact]
        public void TheInsertionGrip_PreviewsTheObjectsMovedByTheCursor_AsMoveDoes()
        {
            CadDocument document = Block(200, false, out string handle, out CadCommandSession session);
            CadGrip grip = GripOf(document, handle, IsInsertion);
            CadPreview preview = Started(document, session, handle, grip);

            Assert.Equal(new[] { handle }, preview.Handles);
            Assert.True(preview.ShowsBand);
            Assert.False(preview.FadesOriginals);

            GeoPoint2 cursor = P(1123.5, 421.25);
            Affine2 move = Assert.Single(preview.Moves(cursor));
            Assert.Equal(123.5, move.E, 9);
            Assert.Equal(-78.75, move.F, 9);
            Assert.Equal(1.0, move.A, 9);
            Assert.Equal(0.0, move.B, 9);
            Assert.Equal(0.0, move.C, 9);
            Assert.Equal(1.0, move.D, 9);
            Assert.Empty(preview.Items(cursor));
        }

        [Fact]
        public void TheInsertionGrip_AtItsOwnPoint_PreviewsNothing()
        {
            CadDocument document = Block(200, false, out string handle, out CadCommandSession session);
            CadGrip grip = GripOf(document, handle, IsInsertion);
            CadPreview preview = Started(document, session, handle, grip);

            Assert.Empty(preview.Moves(grip.Point));
            Assert.Empty(preview.Items(grip.Point));
        }

        [Fact]
        public void TheObjectsOfTheInsertionGripsPreview_MovedByTheCursor_AreWhatTheDragDraws()
        {
            CadDocument document = Block(200, true, out string handle, out CadCommandSession session);
            CadGrip grip = GripOf(document, handle, IsInsertion);
            CadPreview preview = Started(document, session, handle, grip);

            foreach (GeoPoint2 cursor in new[] { P(1123.5, 421.25), P(900, 800), P(1000.5, 500.0) })
            {
                Affine2 move = Assert.Single(preview.Moves(cursor));
                List<string> previewed = PreviewTests.Shapes(
                    document.GetDisplay(document.ModelSpace).Items.Select(i => i.Moved(move.E, move.F))
                );
                CadDocument other = Block(200, true, out string h, out CadCommandSession s);
                Started(other, s, h, GripOf(other, h, IsInsertion));
                Run(s, cursor);
                List<string> committed = PreviewTests.Shapes(other.GetDisplay(other.ModelSpace).Items);

                Assert.True(committed.Count > 200);
                Assert.Equal(committed, previewed);
            }
        }

        [Fact]
        public void AGripOfAnObjectInTheBlock_WithGripBlock1_PreviewsTheReferenceMovedWhole()
        {
            CadDocument document = Block(20, false, out string handle, out CadCommandSession session);
            document.GripBlock = true;
            CadGrip grip = GripOf(document, handle, g => g.Role == CadGripRole.BlockSubEntity);
            CadPreview preview = Started(document, session, handle, grip);

            GeoPoint2 cursor = grip.Point + new GeoVector2(30, -20);
            Affine2 move = Assert.Single(preview.Moves(cursor));
            Assert.Equal(30.0, move.E, 9);
            Assert.Equal(-20.0, move.F, 9);
            Assert.Empty(preview.Items(cursor));
        }

        [Fact]
        public void TwoReferences_WithTheirInsertionGripsHot_BothFollowTheCursor()
        {
            CadDocument document = Block(20, false, out string first, out CadCommandSession session);
            var second = new DxfBlockReference(new GeoPoint3(3000, 500, 0), document.Database.BlockTable["BIG"]);
            document.Database.ModelSpace.AppendEntity(second);
            document.InvalidateHandles();
            document.Selection.Set(new[] { first, second.Handle });
            CadGrip a = GripOf(document, first, IsInsertion);
            CadGrip b = GripOf(document, second.Handle, IsInsertion);

            Assert.True(
                session.StartGripEdit(
                    new[]
                    {
                        new KeyValuePair<string, int>(first, a.Index),
                        new KeyValuePair<string, int>(second.Handle, b.Index),
                    }
                )
            );
            CadPreview preview = session.Prompt.Preview;

            Assert.Equal(
                new[] { first, second.Handle }.OrderBy(h => h, StringComparer.OrdinalIgnoreCase),
                preview.Handles
            );
            Affine2 move = Assert.Single(preview.Moves(a.Point + new GeoVector2(5, 6)));
            Assert.Equal(5.0, move.E, 9);
            Assert.Equal(6.0, move.F, 9);
        }

        [Fact]
        public void AnInsertionGrip_HotWithAnObjectsGripOfAnotherKind_StillStretchesCopies()
        {
            CadDocument document = Block(20, false, out string handle, out CadCommandSession session);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.InvalidateHandles();
            document.Selection.Set(new[] { handle, line.Handle });
            CadGrip a = GripOf(document, handle, IsInsertion);

            Assert.True(
                session.StartGripEdit(
                    new[]
                    {
                        new KeyValuePair<string, int>(handle, a.Index),
                        new KeyValuePair<string, int>(line.Handle, 1),
                    }
                )
            );
            CadPreview preview = session.Prompt.Preview;

            Assert.Empty(preview.Handles);
            Assert.NotEmpty(preview.Items(P(1500, 700)));
        }

        // The first cursor point makes the copy of the reference and later points put it back, on any cursor in turn, one met
        // again included.
        [Fact]
        public void TheGripOfAnAttribute_PreviewsWhatTheDragCommits_AtEveryCursorPointInTurn()
        {
            Func<CadGrip, bool> wanted = IsAttribute;
            CadDocument document = Block(300, true, out string handle, out CadCommandSession session);
            CadGrip grip = GripOf(document, handle, wanted);
            CadPreview preview = Started(document, session, handle, grip);

            Assert.Empty(preview.Handles);

            foreach (
                GeoPoint2 cursor in new[]
                {
                    grip.Point + new GeoVector2(12, 7),
                    grip.Point + new GeoVector2(-25, 18),
                    grip.Point + new GeoVector2(12, 7),
                    grip.Point + new GeoVector2(3.5, -9.25),
                }
            )
            {
                List<string> previewed = PreviewTests.Shapes(preview.Items(cursor));
                Assert.NotEmpty(previewed);

                CadDocument other = Block(300, true, out string h, out CadCommandSession s);
                Started(other, s, h, GripOf(other, h, wanted));
                Run(s, cursor);
                List<string> committed = PreviewTests.Shapes(other.GetDisplay(other.ModelSpace).Items);

                Assert.Equal(committed, previewed);
            }
        }

        [Fact]
        public void AnAttributeGripsPreview_AfterAnotherBasePoint_IsMadeAnewFromTheDrawing()
        {
            CadDocument document = Block(100, true, out string handle, out CadCommandSession session);
            CadGrip grip = GripOf(document, handle, IsAttribute);
            CadPreview preview = Started(document, session, handle, grip);
            GeoPoint2 cursor = grip.Point + new GeoVector2(12, 7);
            List<string> before = PreviewTests.Shapes(preview.Items(cursor));

            // A base point picked through the grip edit, the cursor standing still: the preview asked again stretches from the new base.
            Run(session, "Base point", P(1005, 505));
            List<string> after = PreviewTests.Shapes(preview.Items(cursor));

            Assert.NotEqual(before, after);
        }
    }

    /// <summary>The speed of the drag of a grip on a block reference of 20 000 objects, isolated in <see cref="ViewerSpeedCollection"/>.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class GripBlockPreviewSpeedTests
    {
        private const int Lines = 20000;
        private readonly ITestOutputHelper _output;

        public GripBlockPreviewSpeedTests(ITestOutputHelper output) => _output = output;

        private static double BestStepMs(CadPreview preview, GeoPoint2 from, int steps, out int items, out int moves)
        {
            double best = double.MaxValue;
            items = 0;
            moves = 0;

            for (int step = 0; step < steps; step++)
            {
                GeoPoint2 cursor = from + new GeoVector2(10.0 + 7.0 * step, 5.0 + 3.0 * step);
                var sw = Stopwatch.StartNew();
                items = preview.Items(cursor).Count;
                moves = preview.Moves(cursor).Count;
                sw.Stop();
                best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
            }

            return best;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheInsertionGripOfAReferenceOf20000Lines_StepsUnder20MsPerCursorPoint()
        {
            CadDocument document = GripBlockPreviewTests.Block(Lines, false, out string handle, out var session);
            CadGrip grip = CadGrips
                .Shown(document, Entity<DxfBlockReference>(document, handle))
                .First(g => g.Kind == CadGripKind.Insertion && g.Role == CadGripRole.None);
            document.Selection.Set(new[] { handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, grip.Index) }));
            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);

            double best = BestStepMs(preview, grip.Point, 3, out int items, out int moves);
            _output.WriteLine(
                "Insertion grip, "
                    + Lines.ToString(CultureInfo.InvariantCulture)
                    + " lines: best step "
                    + best.ToString("F2", CultureInfo.InvariantCulture)
                    + " ms, "
                    + items.ToString(CultureInfo.InvariantCulture)
                    + " items, "
                    + moves.ToString(CultureInfo.InvariantCulture)
                    + " moves"
            );

            Assert.Equal(1, moves);
            Assert.True(best <= 20.0, "Expected <= 20 ms a cursor point, measured " + best.ToString("F2") + " ms.");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheAttributeGripOfAReferenceOf20000Lines_StepsUnderAThirdOfAFirstCopy()
        {
            CadDocument document = GripBlockPreviewTests.Block(Lines, true, out string handle, out var session);
            CadGrip grip = CadGrips
                .Shown(document, Entity<DxfBlockReference>(document, handle))
                .First(g => g.Role == CadGripRole.BlockAttribute);
            document.Selection.Set(new[] { handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, grip.Index) }));
            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);

            // The first cursor point makes the copy of the reference; the points after it put it back and stretch it again.
            var first = Stopwatch.StartNew();
            preview.Items(grip.Point + new GeoVector2(4, 4));
            first.Stop();
            double best = BestStepMs(preview, grip.Point, 5, out int items, out _);
            _output.WriteLine(
                "Attribute grip, "
                    + Lines.ToString(CultureInfo.InvariantCulture)
                    + " lines: first point "
                    + first.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                    + " ms, best of the next "
                    + best.ToString("F2", CultureInfo.InvariantCulture)
                    + " ms, "
                    + items.ToString(CultureInfo.InvariantCulture)
                    + " items"
            );

            Assert.True(items > Lines);
            Assert.True(
                best <= first.Elapsed.TotalMilliseconds / 3.0,
                "Expected a step of a third of the first point's "
                    + first.Elapsed.TotalMilliseconds.ToString("F2")
                    + " ms, measured "
                    + best.ToString("F2")
                    + " ms."
            );
        }
    }
}
