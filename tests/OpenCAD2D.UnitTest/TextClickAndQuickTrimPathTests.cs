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
    /// A click on the drawing while TEXT waits for a line of words starts the next line at the clicked point (AutoCAD 2021),
    /// and a click or a drag in empty space at the prompt of TRIM and EXTEND in Quick mode starts a fence over the objects
    /// it crosses (measured in accoreconsole: "Select object to trim ...:" then a point on nothing gives "Specify next fence
    /// point or [Undo]:", Enter trims what the fence crossed and the prompt comes back).
    /// </summary>
    public sealed class TextClickAndQuickTrimPathTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        [Fact]
        public void Text_AClickWhileTypingLines_StartsTheNextLineAtTheClickedPoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "TEXT", P(0, 0), "2.5", "0", "First");
            Assert.Equal("Enter text:", session.PromptText);

            Assert.True(session.Feed(P(40, 30)));
            Assert.DoesNotContain("Point is not valid here.", session.History);
            Assert.Equal("Enter text:", session.PromptText);
            Run(session, "Second", Enter);

            Assert.False(session.IsRunning);
            List<DxfDBText> texts = All<DxfDBText>(document.ModelSpace);
            Assert.Equal(2, texts.Count);
            Near(new GeoPoint3(0, 0, 0), texts[0].Position);
            Assert.Equal("First", texts[0].TextString);
            Near(new GeoPoint3(40, 30, 0), texts[1].Position);
            Assert.Equal("Second", texts[1].TextString);
            Assert.Equal(2.5, texts[1].Height, 9);
            Assert.Equal(0.0, texts[1].Rotation, 9);
        }

        [Fact]
        public void Text_AClickBeforeAnyWords_MovesTheLineAndDropsNothingElse()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "TEXT", P(0, 0), "2.5", "0");

            Assert.True(session.Feed(P(10, 10)));
            Assert.True(session.Feed(P(70, 20)));
            Run(session, "Only", Enter);

            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Near(new GeoPoint3(70, 20, 0), text.Position);
            Assert.Equal("Only", text.TextString);
        }

        [Fact]
        public void Text_AClick_KeepsTheJustificationHeightAndRotation()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "TEXT", "J", "Center", P(0, 0), "4", "30", "One");
            session.Feed(P(100, 50));
            Run(session, "Two", Enter);

            List<DxfDBText> texts = All<DxfDBText>(document.ModelSpace);
            Assert.Equal(2, texts.Count);
            DxfDBText second = texts[1];
            Assert.Equal(DxfAttachmentPoint.BaseCenter, second.Justify);
            Assert.Equal(4.0, second.Height, 9);
            Assert.Equal(30.0 * System.Math.PI / 180.0, second.Rotation, 9);
            Near(new GeoPoint3(100, 50, 0), second.AlignmentPoint);
            Assert.Equal("Two", second.TextString);
        }

        [Fact]
        public void Text_ThePointAfterTheLastLineWasTypedAndEnterEnds_MakesNoEmptyText()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "TEXT", P(0, 0), "2.5", "0", "Line");
            session.Feed(P(30, 30));
            session.Enter();

            Assert.False(session.IsRunning);
            Assert.Single(All<DxfDBText>(document.ModelSpace));
        }

        [Fact]
        public void MinusText_AClickAtTheLine_IsStillNotValid()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", P(0, 0), "2.5", "0");

            Assert.False(session.Feed(P(30, 30)));
            Assert.Contains("Point is not valid here.", session.History);
            Assert.Equal("Enter text:", session.PromptText);
        }

        /// <summary>A pair of walls 10 apart, y = 0 and y = 10, crossed by two lines 40 apart.</summary>
        private static CadDocument WallPair(out DxfLine left, out DxfLine right, out DxfLine lower, out DxfLine upper)
        {
            lower = Line(-50, 0, 100, 0);
            upper = Line(-50, 10, 100, 10);
            left = Line(20, -20, 20, 30);
            right = Line(60, -20, 60, 30);
            var database = new DxfDatabase("AC1027");

            foreach (DxfLine line in new[] { lower, upper, left, right })
            {
                database.ModelSpace.AppendEntity(line);
            }

            return CadDocument.From(database, "walls.dxf");
        }

        private static void AssertWallGapCut(CadDocument document, DxfLine lower, DxfLine upper)
        {
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);

            // The two walls stay whole and each crossing line is two pieces: 2 + 2 * 2.
            Assert.Equal(6, lines.Count);
            Assert.Equal(-50.0, lower.StartPoint.X, 9);
            Assert.Equal(100.0, lower.EndPoint.X, 9);
            Assert.Equal(-50.0, upper.StartPoint.X, 9);
            Assert.Equal(100.0, upper.EndPoint.X, 9);

            foreach (double x in new[] { 20.0, 60.0 })
            {
                List<DxfLine> pieces = lines
                    .Where(l => System.Math.Abs(l.StartPoint.X - x) < 1E-9 && System.Math.Abs(l.EndPoint.X - x) < 1E-9)
                    .OrderBy(l => System.Math.Min(l.StartPoint.Y, l.EndPoint.Y))
                    .ToList();
                Assert.Equal(2, pieces.Count);
                Assert.Equal(-20.0, System.Math.Min(pieces[0].StartPoint.Y, pieces[0].EndPoint.Y), 9);
                Assert.Equal(0.0, System.Math.Max(pieces[0].StartPoint.Y, pieces[0].EndPoint.Y), 9);
                Assert.Equal(10.0, System.Math.Min(pieces[1].StartPoint.Y, pieces[1].EndPoint.Y), 9);
                Assert.Equal(30.0, System.Math.Max(pieces[1].StartPoint.Y, pieces[1].EndPoint.Y), 9);
            }
        }

        [Fact]
        public void TrimQuick_AClickOnNothing_StartsAFence_AndEnterTrimsEveryObjectItCrosses()
        {
            CadDocument document = WallPair(out _, out _, out DxfLine lower, out DxfLine upper);
            CadCommandSession session = Start(document, "TRIM");
            Assert.Contains("Mode=Quick", string.Join("\n", session.History));

            Assert.True(session.Feed(P(5, 5)));
            Assert.Equal("Specify next fence point or [Undo]:", session.PromptText);
            Run(session, P(80, 5), Enter);

            Assert.StartsWith("Select object to trim or shift-select to extend", session.PromptText);
            AssertWallGapCut(document, lower, upper);

            // Enter ends the command, and the cut is its one step.
            session.Enter();
            Assert.False(session.IsRunning);
            Assert.Equal("TRIM", document.NextUndo.Name);
        }

        [Fact]
        public void TrimQuick_AFreehandPath_TrimsEachObjectItCrosses_InOneUndoStep()
        {
            CadDocument document = WallPair(out _, out _, out DxfLine lower, out DxfLine upper);
            string before = document.Database.ToText();
            CadCommandSession session = Start(document, "TRIM");

            // A path that wanders between the walls, over both crossing lines.
            var path = new[] { P(5, 3), P(20, 6), P(30, 4), P(60, 7), P(80, 5) };
            Assert.True(session.FeedPath(path));

            Assert.StartsWith("Select object to trim or shift-select to extend", session.PromptText);
            AssertWallGapCut(document, lower, upper);
            session.Enter();
            Assert.Equal("TRIM", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ExtendQuick_AFreehandPath_ExtendsEachObjectItCrosses()
        {
            DxfLine boundary = Line(0, 50, 100, 50);
            DxfLine a = Line(20, 0, 20, 30);
            DxfLine b = Line(60, 0, 60, 30);
            var database = new DxfDatabase("AC1027");

            foreach (DxfLine line in new[] { boundary, a, b })
            {
                database.ModelSpace.AppendEntity(line);
            }

            var document = CadDocument.From(database, "extend.dxf");
            CadCommandSession session = Start(document, "EXTEND");

            // The path crosses each line near its top end, the end that runs on to the boundary.
            Assert.True(session.FeedPath(new[] { P(10, 25), P(40, 28), P(70, 25) }));

            Assert.Equal(50.0, Entity<DxfLine>(document, a.Handle).EndPoint.Y, 9);
            Assert.Equal(50.0, Entity<DxfLine>(document, b.Handle).EndPoint.Y, 9);
        }

        /// <summary>Two boundaries, y = 50 and y = 80, over a line from (20, 0) to (20, 30).</summary>
        private static CadDocument LineUnderTwoBoundaries(out DxfLine line)
        {
            line = Line(20, 0, 20, 30);
            var database = new DxfDatabase("AC1027");

            foreach (DxfLine each in new[] { Line(0, 50, 100, 50), Line(0, 80, 100, 80), line })
            {
                database.ModelSpace.AppendEntity(each);
            }

            return CadDocument.From(database, "two-boundaries.dxf");
        }

        [Fact]
        public void ExtendQuick_APathWithAVertexOnTheLine_ExtendsItOnceToTheNearerBoundary()
        {
            CadDocument document = LineUnderTwoBoundaries(out DxfLine line);
            CadCommandSession session = Start(document, "EXTEND");

            // The vertex (20, 28) lies on the line: it ends one segment and starts the next, and meets the line at both.
            Assert.True(session.FeedPath(new[] { P(10, 25), P(20, 28), P(40, 28) }));

            Assert.Equal(50.0, Entity<DxfLine>(document, line.Handle).EndPoint.Y, 9);
        }

        [Fact]
        public void ExtendQuick_ATypedFenceWithAVertexOnTheLine_ExtendsItOnceToTheNearerBoundary()
        {
            CadDocument document = LineUnderTwoBoundaries(out DxfLine line);
            CadCommandSession session = Start(document, "EXTEND", "F", P(10, 25), P(20, 28), P(40, 28), Enter);

            Assert.StartsWith("Select object to extend or shift-select to trim", session.PromptText);
            Assert.Equal(50.0, Entity<DxfLine>(document, line.Handle).EndPoint.Y, 9);
        }

        [Fact]
        public void TrimQuick_APathWithManyPointsOnOneStroke_CutsAsTheStraightFenceDoes()
        {
            // 400 points a pixel or so apart along y = 5, wobbling by a tenth of the pick aperture, over both crossing lines.
            CadDocument document = WallPair(out _, out _, out DxfLine lower, out DxfLine upper);
            CadCommandSession session = Start(document, "TRIM");
            var path = new GeoPoint2[400];

            for (int i = 0; i < path.Length; i++)
            {
                path[i] = P(5 + i * 0.2, 5 + (i % 2 == 0 ? 0.05 : -0.05));
            }

            Assert.True(session.FeedPath(path));
            AssertWallGapCut(document, lower, upper);
        }

        [Fact]
        public void TrimStandard_AClickOnNothing_IsStillNothingSelected()
        {
            CadDocument document = WallPair(out _, out _, out _, out _);
            CadCommandSession session = Start(document, "TRIMEXTENDMODE", "0", "TRIM", Enter);
            string prompt = session.PromptText;

            Assert.False(session.Feed(P(5, 5)));
            Assert.Equal(prompt, session.PromptText);
            Assert.False(session.FeedPath(new[] { P(5, 5), P(80, 5) }));
            Assert.Equal(prompt, session.PromptText);
        }

        [Fact]
        public void TrimQuick_AClickOnAnObject_StillTrimsIt()
        {
            CadDocument document = WallPair(out _, out _, out _, out _);
            CadCommandSession session = Start(document, "TRIM");

            Assert.True(session.Feed(P(20, 5)));
            Assert.Equal(5, All<DxfLine>(document.ModelSpace).Count);
            Assert.StartsWith("Select object to trim or shift-select to extend", session.PromptText);
        }
    }
}
