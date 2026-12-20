using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What is drawn under the cursor while a command waits equals what the answer makes, for the prompts that drew none:
    /// LENGTHEN's DElta, Percent and Total at "Select an object to change", the new angle and new length of a grip edit's
    /// Reference, and the fence, crossing box and freehand path of TRIM and EXTEND.
    /// </summary>
    public class PreviewAuditPv2Tests
    {
        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument OneLine(out DxfLine line)
        {
            line = Line(0, 0, 100, 0);
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(line);
            return CadDocument.From(database, "pv2.dxf");
        }

        // The span in X of what a preview draws, from the least to the greatest.
        private static double[] SpanX(IReadOnlyList<DisplayItem2> items) =>
            new[] { items.Min(i => i.Bounds.MinX), items.Max(i => i.Bounds.MaxX) };

        [Theory]
        [InlineData("DE", "20", 80.0, 0.0, 120.0)]
        [InlineData("DE", "20", 20.0, -20.0, 100.0)]
        [InlineData("DE", "-30", 80.0, 0.0, 70.0)]
        [InlineData("P", "150", 80.0, 0.0, 150.0)]
        [InlineData("P", "50", 20.0, 50.0, 100.0)]
        [InlineData("T", "130", 80.0, 0.0, 130.0)]
        [InlineData("T", "30", 20.0, 70.0, 100.0)]
        public void Lengthen_DeltaPercentAndTotal_PreviewTheObjectAsTheHoverPickLeavesIt(
            string mode,
            string value,
            double hoverX,
            double expectedStart,
            double expectedEnd
        )
        {
            CadDocument document = OneLine(out DxfLine line);
            CadCommandSession session = Start(document, "LENGTHEN", mode, value);
            Assert.StartsWith("Select an object to change", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            Assert.False(preview.Fades);
            double[] span = SpanX(preview.Items(P(hoverX, 0)));
            Assert.Equal(expectedStart, span[0], 9);
            Assert.Equal(expectedEnd, span[1], 9);

            // The pick the cursor stood for makes what was drawn.
            Run(session, P(hoverX, 0));
            var changed = Entity<DxfLine>(document, line.Handle);
            Assert.Equal(expectedStart, Math.Min(changed.StartPoint.X, changed.EndPoint.X), 9);
            Assert.Equal(expectedEnd, Math.Max(changed.StartPoint.X, changed.EndPoint.X), 9);
        }

        [Fact]
        public void Lengthen_TheAngleOfAnArc_PreviewsTheArcTurnedThroughIt()
        {
            var database = new DxfDatabase("AC1027");
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0);
            database.ModelSpace.AppendEntity(arc);
            CadDocument document = CadDocument.From(database, "pv2arc.dxf");
            CadCommandSession session = Start(document, "LENGTHEN", "DE", "A", "30");
            Assert.StartsWith("Select an object to change", session.PromptText);

            // Near the arc's end: its end angle goes from 90 to 120 degrees.
            GeoPoint2 hover = P(0.0, 10.0);
            IReadOnlyList<DisplayItem2> items = session.Prompt.Preview.Items(hover);
            Assert.NotEmpty(items);
            double previewed = items.Min(i => i.Bounds.MinX);

            Run(session, hover);
            var changed = Entity<DxfArc>(document, arc.Handle);
            Assert.Equal(120.0, changed.EndAngle * 180.0 / Math.PI, 6);
            Assert.Equal(10.0 * Math.Cos(120.0 * Math.PI / 180.0), previewed, 6);
        }

        [Fact]
        public void Lengthen_ObjectsItCannotChange_PreviewNothing_AndCommandpreviewZeroDropsThePreview()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 50, 0), GeoVector3.ZAxis, 10.0));
            database.ModelSpace.AppendEntity(Line(0, 0, 100, 0));
            CadDocument document = CadDocument.From(database, "pv2none.dxf");
            CadCommandSession session = Start(document, "LENGTHEN", "DE", "20");

            // A closed curve is refused by the pick, so nothing is drawn for it, and nothing for empty space.
            Assert.Empty(session.Prompt.Preview.Items(P(10, 50)));
            Assert.Empty(session.Prompt.Preview.Items(P(500, 500)));
            Run(session, Esc);

            Run(session, "SETVAR", "COMMANDPREVIEW", "0", "LENGTHEN", "DE", "20");
            Assert.StartsWith("Select an object to change", session.PromptText);
            Assert.Null(session.Prompt.Preview);
            Run(session, Esc);

            // DYnamic asks its point next and previews there, as it did.
            Run(session, "SETVAR", "COMMANDPREVIEW", "1", "LENGTHEN", "DY");
            Assert.Null(session.Prompt.Preview);
            Run(session, P(80, 0));
            Assert.StartsWith("Specify new end point", session.PromptText);
            Assert.NotNull(session.Prompt.Preview);
        }

        private static CadDocument LineWithGripEdit(
            out DxfLine line,
            out CadCommandSession session,
            double angbase = 0.0
        )
        {
            CadDocument document = OneLine(out line);
            document.Database.Angbase = angbase * Math.PI / 180.0;
            session = Session(document);
            session.Tolerance = Tolerance.Default;

            // The grip of the start point is the base point: ROTATE and SCALE are the third and fourth modes after STRETCH.
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 0) }));
            return document;
        }

        private static GeoPoint2 Moved(Affine2 m, double x, double y) => new GeoPoint2(m.X(x, y), m.Y(x, y));

        [Theory]
        [InlineData(0.0, "0", 0.0, 10.0)]
        [InlineData(0.0, "30", 100.0, 100.0)]
        [InlineData(90.0, "0", 0.0, 10.0)]
        [InlineData(90.0, "45", -100.0, 0.0)]
        public void GripRotate_ReferenceNewAngle_PreviewsTheLineTurnedAsTheAnswerTurnsIt(
            double angbase,
            string reference,
            double x,
            double y
        )
        {
            CadDocument document = LineWithGripEdit(out DxfLine line, out CadCommandSession session, angbase);
            Run(session, Enter, Enter);
            Assert.StartsWith("Specify rotation angle", session.PromptText);
            Run(session, "R", reference);
            Assert.StartsWith("Specify new angle", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            Assert.Equal(new[] { line.Handle }, preview.Handles);
            GeoPoint2 cursor = P(x, y);
            Affine2 move = Assert.Single(preview.Moves(cursor));
            GeoPoint2 shownEnd = Moved(move, 100, 0);

            Run(session, cursor);
            var turned = Entity<DxfLine>(document, line.Handle);
            Near(new GeoPoint3(shownEnd.X, shownEnd.Y, 0), turned.EndPoint, 1E-9);
        }

        [Theory]
        [InlineData("10", 30.0, 0.0)]
        [InlineData("50", 10.0, 0.0)]
        [InlineData("20", 0.0, 80.0)]
        public void GripScale_ReferenceNewLength_PreviewsTheLineScaledAsTheAnswerScalesIt(
            string reference,
            double x,
            double y
        )
        {
            CadDocument document = LineWithGripEdit(out DxfLine line, out CadCommandSession session);
            Run(session, Enter, Enter, Enter);
            Assert.StartsWith("Specify scale factor", session.PromptText);
            Run(session, "R", reference);
            Assert.StartsWith("Specify new length", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            GeoPoint2 cursor = P(x, y);
            Affine2 move = Assert.Single(preview.Moves(cursor));
            GeoPoint2 shownEnd = Moved(move, 100, 0);

            Run(session, cursor);
            var scaled = Entity<DxfLine>(document, line.Handle);
            Near(new GeoPoint3(shownEnd.X, shownEnd.Y, 0), scaled.EndPoint, 1E-9);
            Assert.Equal(100.0 * Math.Sqrt(x * x + y * y) / double.Parse(reference), scaled.EndPoint.X, 6);
        }

        [Fact]
        public void GripScale_ReferenceNewLength_AtTheBasePoint_PreviewsNothing_AsTheEditRefusesIt()
        {
            LineWithGripEdit(out _, out CadCommandSession session);
            Run(session, Enter, Enter, Enter, "R", "10");
            Assert.Empty(session.Prompt.Preview.Moves(P(0, 0)));
        }

        /// <summary>Three lines at y = 0, 50 and 100 from x = -50 to 150, between two uprights at x = 0 and x = 100.</summary>
        private static CadDocument Ladder(out List<string> rungs)
        {
            var database = new DxfDatabase("AC1027");
            rungs = new List<string>();

            foreach (double y in new[] { 0.0, 50.0, 100.0 })
            {
                DxfLine rung = Line(-50, y, 150, y);
                database.ModelSpace.AppendEntity(rung);
                rungs.Add(rung.Handle);
            }

            database.ModelSpace.AppendEntity(Line(0, -50, 0, 150));
            database.ModelSpace.AppendEntity(Line(100, -50, 100, 150));
            return CadDocument.From(database, "ladder.dxf");
        }

        // The length of the rungs left once the command has cut.
        private static double RungsLeft(CadDocument document) =>
            All<DxfLine>(document.ModelSpace)
                .Where(l => Math.Abs(l.StartPoint.Y - l.EndPoint.Y) < 1E-9)
                .Sum(l => Math.Abs(l.EndPoint.X - l.StartPoint.X));

        private static double Length(IReadOnlyList<DisplayItem2> items) =>
            items.Sum(i => i.Bounds.MaxX - i.Bounds.MinX);

        [Fact]
        public void TrimFence_PreviewsTheThreePiecesItWillTake_FadedAndEqualToTheCut()
        {
            CadDocument document = Ladder(out _);
            CadCommandSession session = Start(document, "TRIM", P(50, -20));
            Assert.StartsWith("Specify next fence point", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            Assert.True(preview.Fades);
            IReadOnlyList<DisplayItem2> items = preview.Items(P(50, 120));
            Assert.Equal(3, items.Count);
            Assert.All(items, i => Assert.Equal(100.0, i.Bounds.MaxX - i.Bounds.MinX, 9));
            double before = RungsLeft(document);

            // A fence that stops short of the lowest rung takes two.
            Assert.Equal(2, preview.Items(P(50, 70)).Count);

            Run(session, P(50, 120), Enter);
            Assert.Equal(before - Length(items), RungsLeft(document), 9);
        }

        [Fact]
        public void TrimCrossing_PreviewsThePiecesTheBoxWillTake_AndTheCutEqualsThem()
        {
            CadDocument document = Ladder(out _);
            CadCommandSession session = Start(document, "TRIM", "C", P(40, -20));
            Assert.StartsWith("Specify opposite corner", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            IReadOnlyList<DisplayItem2> items = preview.Items(P(60, 120));
            Assert.Equal(3, items.Count);
            double before = RungsLeft(document);

            Assert.Single(preview.Items(P(60, 20)));

            Run(session, P(60, 120));
            Assert.Equal(before - Length(items), RungsLeft(document), 9);
        }

        [Fact]
        public void TrimQuick_TheFreehandPath_PreviewsThePiecesItCrosses_AndTheCutEqualsThem()
        {
            CadDocument document = Ladder(out _);
            CadCommandSession session = Start(document, "TRIM");
            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);

            var path = new[] { P(50, -20), P(52, 40), P(50, 120) };

            // Without a path the cursor on nothing previews nothing; with it, the pieces the fence of the path takes.
            Assert.Empty(preview.Items(P(50, 120)));
            preview.Dragged = path;
            IReadOnlyList<DisplayItem2> items = preview.Items(P(50, 120));
            Assert.Equal(3, items.Count);
            Assert.True(preview.Fades);
            double before = RungsLeft(document);

            preview.Dragged = null;
            Assert.True(session.FeedPath(path));
            Assert.Equal(before - Length(items), RungsLeft(document), 9);
        }

        [Fact]
        public void ExtendFence_PreviewsTheObjectsItRunsOn_NotFaded()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(Line(0, 50, 100, 50));
            DxfLine a = Line(20, 0, 20, 30);
            DxfLine b = Line(60, 0, 60, 30);
            database.ModelSpace.AppendEntity(a);
            database.ModelSpace.AppendEntity(b);
            CadDocument document = CadDocument.From(database, "extendfence.dxf");
            CadCommandSession session = Start(document, "EXTEND", P(10, 25));
            Assert.StartsWith("Specify next fence point", session.PromptText);

            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            Assert.False(preview.Fades);
            IReadOnlyList<DisplayItem2> items = preview.Items(P(70, 25));
            Assert.Equal(2, items.Count);
            Assert.All(items, i => Assert.Equal(50.0, i.Bounds.MaxY, 9));

            Run(session, P(70, 25), Enter);
            Assert.Equal(50.0, Entity<DxfLine>(document, a.Handle).EndPoint.Y, 9);
            Assert.Equal(50.0, Entity<DxfLine>(document, b.Handle).EndPoint.Y, 9);
        }

        [Fact]
        public void TheFenceAndCrossingPreviews_AreLeftOut_WithCommandpreviewZero_AndSkipLockedObjects()
        {
            CadDocument document = Ladder(out List<string> rungs);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "SHUT", IsLocked = true });
            document.FindEntity(rungs[0]).Layer = "SHUT";
            CadCommandSession session = Start(document, "TRIM", P(50, -20));

            // The rung on the locked layer is not taken by the commit, so it is not drawn.
            Assert.Equal(2, session.Prompt.Preview.Items(P(50, 120)).Count);
            Run(session, Esc);

            Run(session, "SETVAR", "COMMANDPREVIEW", "0", "TRIM", P(50, -20));
            Assert.StartsWith("Specify next fence point", session.PromptText);
            Assert.Null(session.Prompt.Preview);
            Run(session, Esc);
            Run(session, "TRIM", "C", P(40, -20));
            Assert.Null(session.Prompt.Preview);
        }

        [Fact]
        public void TheHoverPreviewOfTrim_FindsTheXlinesAnew_AfterAnEditInTheCommand()
        {
            var database = new DxfDatabase("AC1027");
            DxfLine line = Line(0, 0, 100, 0);
            database.ModelSpace.AppendEntity(line);
            var vertical = new DxfXline { BasePoint = new GeoPoint3(50, 0, 0), UnitDir = GeoVector3.YAxis };
            var horizontal = new DxfXline { BasePoint = new GeoPoint3(0, 20, 0), UnitDir = GeoVector3.XAxis };
            database.ModelSpace.AppendEntity(vertical);
            database.ModelSpace.AppendEntity(horizontal);
            CadDocument document = CadDocument.From(database, "xlinehover.dxf");
            CadCommandSession session = Start(document, "TRIM");

            // The vertical xline cuts the line at x = 50: the piece on the cursor's side is faded.
            double[] span = SpanX(session.Prompt.Preview.Items(P(80, 0)));
            Assert.Equal(50.0, span[0], 9);
            Assert.Equal(100.0, span[1], 9);

            // Trimmed above the horizontal one, the vertical xline becomes a ray: another object, with another handle.
            Run(session, P(50, 60));
            Assert.DoesNotContain(document.ModelSpace.Block, e => e is DxfXline x && x.Handle == vertical.Handle);
            Assert.Contains(document.ModelSpace.Block, e => e is DxfRay);

            // A list of the xlines kept from before the edit would miss the ray, and the line would be previewed whole.
            span = SpanX(session.Prompt.Preview.Items(P(80, 0)));
            Assert.Equal(50.0, span[0], 9);
            Assert.Equal(100.0, span[1], 9);

            Run(session, P(80, 0));
            var cut = Entity<DxfLine>(document, line.Handle);
            Assert.Equal(0.0, Math.Min(cut.StartPoint.X, cut.EndPoint.X), 9);
            Assert.Equal(50.0, Math.Max(cut.StartPoint.X, cut.EndPoint.X), 9);
        }

        [Fact]
        public void ExtendFence_PreviewsEachCrossingOnTheDrawingAsItStands_NotWithEarlierPicksRunOn()
        {
            var database = new DxfDatabase("AC1027");
            DxfLine a = Line(0, 0, 0, 10);
            DxfLine b = Line(-10, 50, 10, 50);
            DxfLine c = Line(20, 30, 10, 30);

            foreach (DxfLine line in new[] { a, b, c })
            {
                database.ModelSpace.AppendEntity(line);
            }

            CadDocument document = CadDocument.From(database, "extendchain.dxf");
            CadCommandSession session = Start(document, "EXTEND", P(-5, 5), P(5, 5), P(11, 25));
            Assert.StartsWith("Specify next fence point", session.PromptText);

            // The fence crosses A at (0, 5) and C at (11, 30). On the drawing as it stands A runs on to B, and C, with
            // nothing to run on to, is not drawn.
            IReadOnlyList<DisplayItem2> items = session.Prompt.Preview.Items(P(11, 35));
            DisplayItem2 only = Assert.Single(items);
            Assert.Equal(50.0, only.Bounds.MaxY, 9);

            // The cut takes the picks in turn: A, run on to B, is a boundary for C, which then runs on to it.
            Run(session, P(11, 35), Enter);
            Assert.Equal(
                50.0,
                Math.Max(
                    Entity<DxfLine>(document, a.Handle).StartPoint.Y,
                    Entity<DxfLine>(document, a.Handle).EndPoint.Y
                ),
                9
            );
            var extended = Entity<DxfLine>(document, c.Handle);
            Assert.Equal(0.0, Math.Min(extended.StartPoint.X, extended.EndPoint.X), 9);
        }
    }
}
