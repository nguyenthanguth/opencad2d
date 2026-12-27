using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A work Esc stops leaves the drawing, its undo and its redo as they were before the command.</summary>
    public class StoppedCommandUndoTests
    {
        private static DxfDatabase Damaged()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 300; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            return database;
        }

        [Theory]
        [InlineData("AUDIT", "Y")]
        [InlineData("AUDIT", "N")]
        [InlineData("-PURGE", "A")]
        [InlineData("-OVERKILL", "ALL")]
        public void AStoppedCommand_MakesNoUndoStepAndKeepsTheRedo(string command, string answer)
        {
            CadDocument document = CadDocument.From(Damaged(), "stop.dxf");
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(-50, -50), P(-40, -50), Enter);
            Run(session, "LINE", P(-50, -60), P(-40, -60), Enter);
            Assert.True(document.Undo());
            string undo = document.NextUndo.Name;
            CadUndoStep step = document.NextUndo;
            string redo = document.NextRedo.Name;
            int now = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => true;

            if (command == "-OVERKILL")
            {
                Run(session, command, document.ModelSpace.Block.Select(e => e.Handle).ToArray(), Enter, "D");
            }
            else if (command == "-PURGE")
            {
                Run(session, command, answer, "*", "N");
            }
            else
            {
                Run(session, command, answer);
            }

            Assert.Contains("*Cancel*", session.History);
            Assert.Equal(CadCommandOutcome.Cancelled, session.LastOutcome);
            Assert.Same(step, document.NextUndo);
            Assert.Equal(undo, document.NextUndo.Name);
            Assert.Equal(redo, document.NextRedo?.Name);
            session.Progress.CancelPoll = null;
            int lines = document.ModelSpace.Block.Count(e => !e.IsErased);
            Assert.True(document.Redo());
            Assert.Equal(lines + 1, document.ModelSpace.Block.Count(e => !e.IsErased));
        }
    }
}
