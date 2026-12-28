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
    /// A work Esc stops while a typed form's undo group is open leaves U, UNDO and REDO as they are without it.
    /// </summary>
    public sealed class StoppedWorkInAnOpenUndoGroupTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Feed(CadCommandSession session, params string[] lines)
        {
            int before = session.History.Count;

            foreach (string line in lines)
            {
                session.Feed(line);
            }

            return string.Join("\n", session.History.Skip(before).Select(l => l.TrimEnd()).Where(l => l.Length > 0));
        }

        private static int Lines(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased);

        // 300 lines in the file, two drawn, one taken back, then a form whose REGEN leaves a group open.
        private static CadCommandSession Start()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 300; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            CadCommandSession session = Session(CadDocument.From(database, "stop.dxf"));
            Feed(session, "LINE", "-50,-50", "-40,-50", string.Empty);
            Feed(session, "LINE", "-50,-60", "-40,-60", string.Empty);
            Feed(session, "(progn (command \"_.REGEN\") (princ))");
            return session;
        }

        [Fact]
        public void UAndUndoAndRedoAfterAStoppedAudit_AreAsWithoutIt()
        {
            CadCommandSession without = Start();
            CadCommandSession with = Start();
            int now = 0;
            with.Progress.Clock = () => now += 100;
            with.Progress.CancelPoll = () => true;
            Assert.Contains("*Cancel*", Feed(with, "AUDIT", "Y"));
            Assert.Equal(CadCommandOutcome.Cancelled, with.LastOutcome);
            with.Progress.CancelPoll = null;

            var steps = new List<string[]>
            {
                new[] { "U" },
                new[] { "UNDO", "2" },
                new[] { "UNDO", "B", "Y" },
                new[] { "REDO" },
                new[] { "U" },
            };

            foreach (string[] step in steps)
            {
                Assert.Equal(Feed(without, step), Feed(with, step));
                Assert.Equal(Lines(without), Lines(with));
                Assert.Equal(without.Document.NextUndo?.Name, with.Document.NextUndo?.Name);
                Assert.Equal(without.Document.NextRedo?.Name, with.Document.NextRedo?.Name);
            }
        }
    }
}
