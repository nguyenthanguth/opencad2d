using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Taking objects out of the selection at "Select objects:", with a box drawn with Shift or by Undo, on a drawing of 50 000
    /// lines all gathered by one window. Each object taken out was looked for, by its handle, in every list the selection
    /// keeps of how it was made (the order it was taken in, the clicks, the windows, the crossing polygons), so that 20 000 out
    /// of 50 000 made 20 000 passes over lists of 50 000 each. Each list is now passed over once for all the handles taken out,
    /// and what stays keeps its order.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp09SelectRemoveSpeedTests : IDisposable
    {
        private const int Lines = 50000;
        private const int Removed = 20000;

        public void Dispose() => WaitingRoutines.EndAll();

        private static List<string> Drawn(out CadCommandSession session, int lines)
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>(lines);

            for (int i = 0; i < lines; i++)
            {
                var line = new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0));
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            session = Session(CadDocument.From(db, "sp09.dxf"));
            return handles;
        }

        private static DisplayBox Box(int first, int last) => new DisplayBox(first - 0.5, -1, last + 0.5, 2);

        /// <summary>MOVE at "Select objects:" with every line taken by one window.</summary>
        private static List<string> Gathered(out CadCommandSession session, int lines)
        {
            List<string> handles = Drawn(out session, lines);
            session.Feed("MOVE");
            Assert.True(session.FeedSelection(handles, Box(0, lines - 1), false));
            return handles;
        }

        /// <summary>The handles of the selection a command ended with, as Previous gives them: the order they were gathered in.</summary>
        private static string[] Previous(CadCommandSession session)
        {
            session.Enter();
            session.Feed(P(0, 0));
            session.Feed(P(0, 0));
            string text = Value(
                session,
                "(progn (setq s (ssget \"_P\") i 0 l \"\") (while (< i (sslength s))"
                    + " (setq l (strcat l (cdr (assoc 5 (entget (ssname s i)))) \" \") i (1+ i))) l)"
            );
            return text.Trim('"', ' ').Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        [Fact]
        public void RemoveByWindow_KeepsTheRestInTheOrderTheyWereGathered()
        {
            List<string> handles = Gathered(out CadCommandSession session, 12);
            List<string> out1 = handles.Where((h, i) => i % 3 == 0).ToList();
            Assert.True(session.FeedSelection(out1, Box(0, 11), false, remove: true));

            string[] previous = Previous(session);

            Assert.Equal(handles.Where((h, i) => i % 3 != 0).ToArray(), previous);
        }

        [Fact]
        public void Undo_TakesBackTheRemoveAndPutsTheObjectsLast()
        {
            List<string> handles = Gathered(out CadCommandSession session, 12);
            List<string> removed = handles.Where((h, i) => i % 4 == 1).ToList();
            Assert.True(session.FeedSelection(removed, Box(0, 11), false, remove: true));
            session.Feed("U");

            string[] previous = Previous(session);

            // The objects put back are gathered again, after the ones that stayed.
            Assert.Equal(handles.Where((h, i) => i % 4 != 1).Concat(removed).ToArray(), previous);
        }

        [Fact]
        public void Undo_OfTheWindow_TakesTheObjectsItGatheredOut()
        {
            List<string> handles = Gathered(out CadCommandSession session, 12);
            Assert.True(session.FeedSelection(handles.Skip(8).ToList(), Box(8, 11), false, remove: true));
            session.Feed("U");
            session.Feed("U");
            Assert.True(session.FeedSelection(handles.Take(5).ToList(), Box(0, 4), false));

            string[] previous = Previous(session);

            Assert.Equal(handles.Take(5).ToArray(), previous);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void RemoveOfTwentyThousandOutOfFiftyThousand_TakesUnderASecond()
        {
            SpeedGuard.AssertWithin(
                1.0,
                () =>
                {
                    List<string> handles = Gathered(out CadCommandSession session, Lines);
                    return (session, handles);
                },
                state =>
                    Assert.True(
                        state.session.FeedSelection(
                            state.handles.Take(Removed).ToList(),
                            Box(0, Removed - 1),
                            false,
                            remove: true
                        )
                    )
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void UndoOfTheWindowOfFiftyThousand_TakesUnderASecond()
        {
            SpeedGuard.AssertWithin(
                1.0,
                () =>
                {
                    Gathered(out CadCommandSession session, Lines);
                    return session;
                },
                session => session.Feed("U")
            );
        }
    }
}
