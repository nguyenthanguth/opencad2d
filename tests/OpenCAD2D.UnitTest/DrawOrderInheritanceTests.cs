using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DRAWORDERCTL's 2 as AutoCAD 2021 has it (accoreconsole, SORTENTSTABLE after each command, 2026-12-27): a new object made
    /// of another takes its place in the draw order, just above it; with 0 or 1 it stays on top.
    /// </summary>
    public sealed class DrawOrderInheritanceTests
    {
        private static GeoPoint3 P3(double x, double y) => new GeoPoint3(x, y, 0);

        private static DxfLine Line(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(P3(x1, y1), P3(x2, y2));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static DxfCircle Over(CadDocument document)
        {
            var circle = new DxfCircle(P3(50, 0), GeoVector3.ZAxis, 30);
            document.Database.ModelSpace.AppendEntity(circle);
            return circle;
        }

        private static CadCommandSession At(CadDocument document, int control)
        {
            CadCommandSession session = Session(document);
            Run(session, "DRAWORDERCTL", control.ToString(), "ZOOM", "C", P(50, 0), "200");
            return session;
        }

        /// <summary>The model space as drawn, the back first: the type of each entity, and <c>*</c> before the circle over them.</summary>
        private static string Drawn(CadDocument document, DxfEntity circle)
        {
            DxfBlockTableRecord block = document.ModelSpace.Block;
            IEnumerable<DxfEntity> order = block.DrawOrderTable?.GetFullDrawOrder() ?? (IEnumerable<DxfEntity>)block;
            return string.Join(" ", order.Select(e => e.Handle == circle.Handle ? "Y" : e.GetType().Name.Substring(3)));
        }

        /// <summary>Runs an edit, then UNDO and REDO, and the draw order read back from the saved drawing.</summary>
        private static void Check(CadDocument document, DxfEntity circle, string before, string after, Action edit)
        {
            Assert.Equal(before, Drawn(document, circle));
            edit();
            Assert.Equal(after, Drawn(document, circle));
            Assert.True(document.Undo());
            Assert.Equal(before, Drawn(document, circle));
            Assert.True(document.Redo());
            Assert.Equal(after, Drawn(document, circle));

            DxfDatabase again = DxfDatabase.Parse(document.Database.ToText());
            IEnumerable<DxfEntity> read = again.ModelSpace.DrawOrderTable?.GetFullDrawOrder()
                ?? (IEnumerable<DxfEntity>)again.ModelSpace;
            Assert.Equal(
                after,
                string.Join(" ", read.Select(e => e.Handle == circle.Handle ? "Y" : e.GetType().Name.Substring(3)))
            );

            // The display follows the table.
            IReadOnlyList<string> drawn = document
                .GetDisplay(document.ModelSpace)
                .Items.Select(i => i.Handle)
                .Distinct()
                .ToList();
            IEnumerable<DxfEntity> order = document.ModelSpace.Block.DrawOrderTable?.GetFullDrawOrder()
                ?? (IEnumerable<DxfEntity>)document.ModelSpace.Block;
            Assert.Equal(order.Select(e => e.Handle).Where(drawn.Contains), drawn);
        }

        [Theory]
        [InlineData(0, "Line Y Line")]
        [InlineData(1, "Line Y Line")]
        [InlineData(2, "Line Line Y")]
        [InlineData(3, "Line Line Y")]
        public void BreakPutsTheNewPieceJustAboveTheOld(int control, string after)
        {
            CadDocument document = Blank();
            DxfLine line = Line(document, 0, 0, 100, 0);
            DxfCircle circle = Over(document);
            CadCommandSession session = At(document, control);

            Check(document, circle, "Line Y", after, () =>
                Run(session, "BREAK", new[] { line.Handle }, "F", P(40, 0), P(60, 0))
            );
        }

        [Theory]
        [InlineData(1, "Line Line Line Y Line")]
        [InlineData(3, "Line Line Line Line Y")]
        public void TrimPutsTheNewPieceJustAboveTheOld(int control, string after)
        {
            CadDocument document = Blank();
            DxfLine line = Line(document, 0, 0, 100, 0);
            Line(document, 40, -10, 40, 10);
            Line(document, 60, -10, 60, 10);
            DxfCircle circle = Over(document);
            CadCommandSession session = At(document, control);

            Check(document, circle, "Line Line Line Y", after, () =>
            {
                Run(session, "TRIM");
                session.Feed(P(50, 0));
                Run(session, Enter);
            });
        }

        [Theory]
        // A polyline is handed over to its first piece whole, and the second still goes just above it.
        [InlineData(1, "Polyline Y Polyline")]
        [InlineData(3, "Polyline Polyline Y")]
        public void BreakOfAPolylinePutsTheSecondPieceJustAboveTheFirst(int control, string after)
        {
            CadDocument document = Blank();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(100, 0), 0, 0, 0);
            polyline.AddVertexAt(2, P(100, 50), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(polyline);
            DxfCircle circle = Over(document);
            CadCommandSession session = At(document, control);

            Check(document, circle, "Polyline Y", after, () =>
                Run(session, "BREAK", new[] { polyline.Handle }, "F", P(40, 0), P(60, 0))
            );
        }

        [Theory]
        // Two rungs trimmed by one fence, each piece cut off just above its rung; one UNDO takes both back.
        [InlineData(1, "Line Line Line Line Y Line Line")]
        [InlineData(3, "Line Line Line Line Line Line Y")]
        public void AFenceOfTrimPutsEveryNewPieceAboveItsOwnOriginal(int control, string after)
        {
            CadDocument document = Blank();
            Line(document, 0, 0, 100, 0);
            Line(document, 0, 20, 100, 20);
            Line(document, 40, -10, 40, 30);
            Line(document, 60, -10, 60, 30);
            DxfCircle circle = Over(document);
            CadCommandSession session = At(document, control);

            Check(document, circle, "Line Line Line Line Y", after, () =>
                Run(session, "TRIM", "C", P(48, -5), P(52, 25), Enter)
            );
        }

        [Theory]
        [InlineData(1, "Line Y Line")]
        [InlineData(3, "Line Line Y")]
        public void OffsetPutsTheCopyJustAboveItsOriginal(int control, string after)
        {
            CadDocument document = Blank();
            DxfLine line = Line(document, 0, 0, 100, 0);
            DxfCircle circle = Over(document);
            CadCommandSession session = At(document, control);

            Check(document, circle, "Line Y", after, () =>
                Run(session, "OFFSET", "5", new[] { line.Handle }, P(10, 20), Enter)
            );
        }

        [Theory]
        [InlineData(1, "Y Line Line")]
        [InlineData(3, "Line Line Y")]
        public void ExplodePutsThePiecesInTheirOriginalsPlace(int control, string after)
        {
            CadDocument document = Blank();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(50, 0), 0, 0, 0);
            polyline.AddVertexAt(2, P(50, 50), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(polyline);
            DxfCircle circle = Over(document);
            CadCommandSession session = At(document, control);

            Check(document, circle, "Polyline Y", after, () =>
                Run(session, "EXPLODE", new[] { polyline.Handle }, Enter)
            );
        }

        [Theory]
        // The one picked second is followed, here the first drawn, under the circle.
        [InlineData(3, false, "Line Arc Y Line")]
        [InlineData(3, true, "Line Y Line Arc")]
        [InlineData(1, false, "Line Y Line Arc")]
        public void FilletPutsTheArcJustAboveTheLinePickedSecond(int control, bool upperSecond, string after)
        {
            CadDocument document = Blank();
            DxfLine lower = Line(document, 0, 0, 50, 0);
            DxfCircle circle = Over(document);
            DxfLine upper = Line(document, 60, 10, 60, 50);
            CadCommandSession session = At(document, control);
            Run(session, "FILLET", "R", "5");
            Run(session, Esc);
            var picks = new (DxfLine Line, GeoPoint2 At)[] { (lower, P(10, 0)), (upper, P(60, 30)) };

            if (!upperSecond)
            {
                Array.Reverse(picks);
            }

            Check(document, circle, "Line Y Line", after, () =>
            {
                Run(session, "FILLET");
                session.Feed(picks[0].At);
                session.Feed(picks[1].At);
            });
        }

        [Theory]
        [InlineData(1, "Line Y Line Line")]
        [InlineData(3, "Line Line Y Line")]
        public void ChamferPutsTheLineJustAboveTheOnePickedSecond(int control, string after)
        {
            // The first drawn picked second, so its place is under the circle.
            CadDocument document = Blank();
            Line(document, 0, 0, 50, 0);
            DxfCircle circle = Over(document);
            Line(document, 60, 10, 60, 50);
            CadCommandSession session = At(document, control);
            Run(session, "CHAMFER", "D", "5", "5");
            Run(session, Esc);

            Check(document, circle, "Line Y Line", after, () =>
            {
                Run(session, "CHAMFER");
                session.Feed(P(60, 30));
                session.Feed(P(10, 0));
            });
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        public void PeditTurnsALineIntoAPolylineInItsPlaceAtEveryValue(int control)
        {
            CadDocument document = Blank();
            DxfLine line = Line(document, 0, 0, 100, 0);
            DxfCircle circle = Over(document);
            CadCommandSession session = At(document, control);

            Check(document, circle, "Line Y", "Polyline Y", () =>
                Run(session, "PEDIT", new[] { line.Handle }, "Y", "")
            );
        }

        [Theory]
        [InlineData(1, "Circle Y Hatch")]
        [InlineData(3, "Hatch Circle Y")]
        public void HatchFollowsHpdraworderOnlyWithInheritance(int control, string after)
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(P3(50, 0), GeoVector3.ZAxis, 20);
            document.Database.ModelSpace.AppendEntity(circle);
            DxfCircle over = Over(document);
            CadCommandSession session = At(document, control);

            Run(session, "-HATCH", "P", "S", P(65, 0), Enter);

            Assert.Equal(after, Drawn(document, over));
        }
    }
}
