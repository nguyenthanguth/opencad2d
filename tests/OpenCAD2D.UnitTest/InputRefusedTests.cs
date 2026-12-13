using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The event the window beeps on (Options' Beep on error in user input): a refusal the user is shown, and never the same words
    /// a preview writes into the quiet while it tries an answer at each move of the cursor.
    /// </summary>
    public sealed class InputRefusedTests
    {
        private static void AddLine(CadDocument document, string layer, double x1, double y1, double x2, double y2) =>
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(x1, y1, 0.0), new GeoPoint3(x2, y2, 0.0)) { Layer = layer }
            );

        [Fact]
        public void APreviewThatCannotBeMade_RaisesNothing_AtAnyCursor()
        {
            CadDocument document = Blank();
            AddLine(document, "0", 0.0, 0.0, 10.0, 0.0);
            AddLine(document, "0", 0.0, 0.0, 0.0, 10.0);
            CadCommandSession session = Session(document);
            int refused = 0;
            session.InputRefused += (s, e) => refused++;

            // CHAMFER with distances of 500 on lines of 10: no chamfer can be made, and the code of the command says so.
            Run(session, "CHAMFER", "D", "500", "500", P(8.0, 0.0));
            Assert.NotNull(session.Prompt.Preview);

            for (int i = 0; i < 6; i++)
            {
                session.Prompt.Preview.Items(P(0.0, 2.0 + i));
            }

            Assert.Equal(0, refused);
            Assert.DoesNotContain("Distance is too large.", session.History);
        }

        [Fact]
        public void ARefusalTheUserIsShown_RaisesTheEventOnce_ForTheTypedAnswerAndTheClick()
        {
            CadDocument document = Blank();
            AddLine(document, "0", 0.0, 0.0, 10.0, 0.0);
            AddLine(document, "0", 0.0, 0.0, 0.0, 10.0);
            CadCommandSession session = Session(document);
            var lines = new List<string>();
            session.InputRefused += (s, e) => lines.Add(session.History[session.History.Count - 1]);

            // The second line picked really is too far for the distances: the command says so and the event is raised once.
            Run(session, "CHAMFER", "D", "500", "500", P(8.0, 0.0), P(0.0, 8.0));

            Assert.Single(lines);
            Assert.Contains("too large", string.Join("|", session.History));
        }

        [Fact]
        public void TheSameWordsWrittenWhileTheSessionIsQuiet_RaiseNothing()
        {
            CadCommandSession session = Session(Blank());
            int refused = 0;
            session.InputRefused += (s, e) => refused++;

            session.Write("Invalid point.");
            Assert.Equal(1, refused);

            session.Quiet = true;
            session.Write("Invalid point.");
            Assert.Equal(1, refused);
        }
    }
}
