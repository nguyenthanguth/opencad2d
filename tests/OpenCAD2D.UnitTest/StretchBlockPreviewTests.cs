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
    /// The preview of STRETCH: the objects it moves whole (a block reference whose insertion point lies in the window, or any
    /// object picked before the command) are drawn under the move as MOVE draws them, none made anew at each cursor point;
    /// only the objects it stretches in part are made anew. What the two draw together is what the drag commits.
    /// </summary>
    public sealed class StretchBlockPreviewTests
    {
        /// <summary>
        /// The drawing of <see cref="GripBlockPreviewTests.Block"/>, the reference BIG at (1000, 500), with a polyline from
        /// (1000, 500) to (800, 450) and a line from (900, 500) to (1100, 500) that crosses the window of 950, 450 to
        /// 1050, 550 holding none of its points.
        /// </summary>
        private static CadDocument Drawing(
            int lines,
            out string insert,
            out string polyline,
            out string crossing,
            out CadCommandSession session
        )
        {
            CadDocument document = GripBlockPreviewTests.Block(lines, false, out insert, out session);
            var pline = new DxfPolyline();
            pline.AddVertexAt(0, new GeoPoint2(1000, 500), 0.0, 0.0, 0.0);
            pline.AddVertexAt(1, new GeoPoint2(800, 450), 0.0, 0.0, 0.0);
            var line = new DxfLine(new GeoPoint3(900, 500, 0), new GeoPoint3(1100, 500, 0));
            document.Database.ModelSpace.AppendEntity(pline);
            document.Database.ModelSpace.AppendEntity(line);
            document.InvalidateHandles();
            polyline = pline.Handle;
            crossing = line.Handle;

            return document;
        }

        private static CadPreview ByWindow(CadCommandSession session)
        {
            Run(session, "STRETCH", "C", P(950, 450), P(1050, 550), Enter, P(1000, 500));
            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);

            return preview;
        }

        /// <summary>The shapes of what the drawing shows of some objects, moved by a transformation, and of other items.</summary>
        private static List<string> Together(
            CadDocument document,
            IEnumerable<string> handles,
            Affine2 move,
            IEnumerable<DisplayItem2> items
        )
        {
            var wanted = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            List<DisplayItem2> moved = document
                .GetDisplay(document.ModelSpace)
                .Items.Where(i => wanted.Contains(i.Handle))
                .Select(i => i.Moved(move.E, move.F))
                .ToList();
            Assert.DoesNotContain(null, moved);

            return PreviewTests.Shapes(moved.Concat(items)).OrderBy(s => s, StringComparer.Ordinal).ToList();
        }

        [Fact]
        public void AnObjectSelectedBefore_IsDrawnMovedWhole_AndNothingIsMadeAnew()
        {
            CadDocument document = GripBlockPreviewTests.Block(200, false, out string handle, out var session);
            document.Selection.Set(new[] { handle });
            Run(session, "STRETCH", P(1000, 500));
            CadPreview preview = session.Prompt.Preview;

            Assert.NotNull(preview);
            Assert.Equal(new[] { handle }, preview.Handles);
            Assert.True(preview.ShowsBand);
            Assert.False(preview.FadesOriginals);

            GeoPoint2 cursor = P(1120, 530);
            Affine2 move = Assert.Single(preview.Moves(cursor));
            Assert.Equal(120.0, move.E, 9);
            Assert.Equal(30.0, move.F, 9);
            Assert.Equal(1.0, move.A, 9);
            Assert.Equal(0.0, move.B, 9);
            Assert.Equal(0.0, move.C, 9);
            Assert.Equal(1.0, move.D, 9);
            Assert.Empty(preview.Items(cursor));
        }

        [Fact]
        public void TheCursorOnTheBasePoint_DrawsNothingOfTheObjectsMovedWhole_AndTheCutObjectWhereItIs()
        {
            CadDocument document = GripBlockPreviewTests.Block(200, false, out string handle, out var session);
            document.Selection.Set(new[] { handle });
            Run(session, "STRETCH", P(1000, 500));
            CadPreview preview = session.Prompt.Preview;

            Assert.Empty(preview.Moves(P(1000, 500)));
            Assert.Empty(preview.Items(P(1000, 500)));

            // With an object the window cuts, made anew at the base point as stretched by nought, it stands on its original.
            CadDocument other = Drawing(200, out _, out string polyline, out _, out var s);
            CadPreview cut = ByWindow(s);

            Assert.Empty(cut.Moves(P(1000, 500)));
            Assert.Single(cut.Items(P(1000, 500)));
            Assert.Equal(PreviewTests.Shapes(Shown(other, polyline)), PreviewTests.Shapes(cut.Items(P(1000, 500))));
        }

        [Fact]
        public void AWindowOverAReferencesInsertionPointAndAPolylinesEnd_MovesTheReference_AndStretchesThePolyline()
        {
            CadDocument document = Drawing(300, out string insert, out _, out string crossing, out var session);
            CadPreview preview = ByWindow(session);

            Assert.Equal(new[] { insert }, preview.Handles);

            foreach (GeoPoint2 cursor in new[] { P(1130, 520), P(990, 400), P(1130, 520) })
            {
                Affine2 move = Assert.Single(preview.Moves(cursor));
                DisplayItem2 stretched = Assert.Single(preview.Items(cursor));
                Assert.Contains("800.000000 450.000000", Assert.Single(PreviewTests.Shapes(new[] { stretched })));
                Assert.Equal(cursor.X - 1000.0, move.E, 9);
                Assert.Equal(cursor.Y - 500.0, move.F, 9);

                List<string> previewed = Together(document, preview.Handles, move, preview.Items(cursor));

                CadDocument other = Drawing(300, out _, out _, out _, out CadCommandSession s);
                ByWindow(s);
                Run(s, cursor);
                List<string> committed = PreviewTests
                    .Shapes(other.GetDisplay(other.ModelSpace).Items)
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .ToList();

                Assert.True(committed.Count > 300);
                // The line that holds no point stays where it is: the preview draws it nowhere, the drawing shows it as it was.
                previewed.AddRange(PreviewTests.Shapes(Shown(other, crossing)));
                previewed.Sort(StringComparer.Ordinal);
                Assert.Equal(committed, previewed);
            }
        }

        private static IEnumerable<DisplayItem2> Shown(CadDocument document, string handle) =>
            document
                .GetDisplay(document.ModelSpace)
                .Items.Where(i => string.Equals(i.Handle, handle, StringComparison.OrdinalIgnoreCase));

        [Fact]
        public void AnObjectThatHoldsNoPointOfTheWindow_IsLeftOutOfThePreview()
        {
            Drawing(50, out _, out _, out string crossing, out var session);
            CadPreview preview = ByWindow(session);

            Assert.DoesNotContain(crossing, preview.Handles);
            // The one item made anew is the polyline, its end at the cursor and its other end where it was.
            DisplayItem2 made = Assert.Single(preview.Items(P(1130, 520)));
            string shape = Assert.Single(PreviewTests.Shapes(new[] { made }));
            Assert.Contains("1130.000000 520.000000", shape);
            Assert.Contains("800.000000 450.000000", shape);
        }

        [Fact]
        public void ObjectsAllMovedWhole_NeedNoEntityMadeAnew()
        {
            GripBlockPreviewTests.Block(50, false, out string handle, out var session);
            Run(session, "STRETCH", "C", P(950, 450), P(1050, 550), Enter, P(1000, 500));
            CadPreview preview = session.Prompt.Preview;

            Assert.Equal(new[] { handle }, preview.Handles);
            Assert.Empty(preview.Items(P(1030, 530)));
            Assert.Single(preview.Moves(P(1030, 530)));
        }
    }

    /// <summary>
    /// A viewport clipped by a boundary, moved whole by STRETCH. What the click does with it is what the preview draws: the
    /// viewport takes its frame from its boundary, so moved without it, it is fitted back to the boundary where it stands and
    /// does not move; moved with it, the two go together.
    /// </summary>
    public sealed class StretchViewportPreviewTests
    {
        private static CadDocument Clipped(out CadCommandSession session, out string viewport, out string boundary)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "REC", P(0, 0), P(1000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 110));
            viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Run(session, "VPCLIP", new[] { viewport }, Enter);
            Run(session, P(20, 20), P(100, 20), P(100, 80), P(20, 80), Enter);
            boundary = Entity<DxfViewport>(document, viewport).NonRectClipEntity.Handle;

            return document;
        }

        [Fact]
        public void AClippedViewportSelectedBeforeWithoutItsBoundary_StaysWhereItIsAtTheClick()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);
            document.Selection.Set(new[] { viewport });
            Run(session, "STRETCH", P(0, 0));
            CadPreview preview = session.Prompt.Preview;

            Assert.True(preview == null || preview.Items(P(25, 15)).Count == 0);

            Run(session, P(25, 15));

            DxfViewport after = Entity<DxfViewport>(document, viewport);
            Assert.Equal(60.0, after.CenterPoint.X, 6);
            Assert.Equal(50.0, after.CenterPoint.Y, 6);
            DxfPolyline border = Entity<DxfPolyline>(document, boundary);
            Near(new GeoPoint3(20, 20, 0), border.GetPoint3dAt(0));
            Near(new GeoPoint3(100, 80, 0), border.GetPoint3dAt(2));
        }

        [Fact]
        public void AClippedViewportSelectedBeforeWithItsBoundary_GoesWithItAtTheClick()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);
            document.Selection.Set(new[] { viewport, boundary });
            Run(session, "STRETCH", P(0, 0));
            CadPreview preview = session.Prompt.Preview;

            Assert.Equal(
                new[] { viewport, boundary }.OrderBy(h => h, StringComparer.OrdinalIgnoreCase),
                preview.Handles
            );
            Assert.Empty(preview.Items(P(25, 15)));

            Run(session, P(25, 15));

            DxfViewport after = Entity<DxfViewport>(document, viewport);
            Assert.Equal(85.0, after.CenterPoint.X, 6);
            Assert.Equal(65.0, after.CenterPoint.Y, 6);
            Near(new GeoPoint3(45, 35, 0), Entity<DxfPolyline>(document, boundary).GetPoint3dAt(0));
        }
    }

    /// <summary>The speed of the STRETCH preview over a block reference of 20 000 objects, isolated in <see cref="ViewerSpeedCollection"/>.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class StretchBlockPreviewSpeedTests
    {
        private const int Lines = 20000;
        private readonly ITestOutputHelper _output;

        public StretchBlockPreviewSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void AWindowOverAReferenceOf20000LinesAndAFewCutLines_StepsUnder20MsPerCursorPoint()
        {
            CadDocument document = GripBlockPreviewTests.Block(Lines, false, out string handle, out var session);

            for (int i = 0; i < 5; i++)
            {
                document.Database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(1000, 500 + i, 0), new GeoPoint3(800, 450 + i, 0))
                );
            }

            document.InvalidateHandles();
            Run(session, "STRETCH", "C", P(950, 450), P(1050, 550), Enter, P(1000, 500));
            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);

            double best = double.MaxValue;
            int items = 0;
            int moves = 0;

            for (int step = 0; step < 3; step++)
            {
                GeoPoint2 cursor = P(1010.0 + 7.0 * step, 505.0 + 3.0 * step);
                var sw = Stopwatch.StartNew();
                items = preview.Items(cursor).Count;
                moves = preview.Moves(cursor).Count;
                sw.Stop();
                best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
            }

            _output.WriteLine(
                "STRETCH over a reference of "
                    + Lines.ToString(CultureInfo.InvariantCulture)
                    + " lines and 5 cut lines: best step "
                    + best.ToString("F2", CultureInfo.InvariantCulture)
                    + " ms, "
                    + items.ToString(CultureInfo.InvariantCulture)
                    + " items, "
                    + moves.ToString(CultureInfo.InvariantCulture)
                    + " moves"
            );

            Assert.Equal(new[] { handle }, preview.Handles);
            Assert.Equal(1, moves);
            Assert.Equal(5, items);
            Assert.True(best <= 20.0, "Expected <= 20 ms a cursor point, measured " + best.ToString("F2") + " ms.");
        }
    }
}
