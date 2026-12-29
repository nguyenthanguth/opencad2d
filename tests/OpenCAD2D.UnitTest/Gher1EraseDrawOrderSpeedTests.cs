using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after ERASE of one line, on a plan of 300 000 lines whose draw order table lists 150 000 of them (the
    /// frame is the display list and the pick index of model space, as the canvas asks them). The list is patched in place,
    /// 0.007 to 0.027 s here, where the cleaning that wrote the table again made it draw the 300 000 lines again, 0.14 to 0.31 s here. The
    /// command itself is made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Gher1EraseDrawOrderSpeedTests : IDisposable
    {
        private const int Lines = 300000;

        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadCommandSession Session, string[] Handles) Drawn(int lines = Lines)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 3.0, 0)
                    )
                );
            }

            CadDocument document = CadDocument.From(db, "gher1-speed.dxf");
            string[] handles = document.ModelSpace.Block.OfType<DxfLine>().Take(lines).Select(l => l.Handle).ToArray();
            document
                .Database.ModelSpace.CreateDrawOrderTable()
                .MoveToBottom(new[] { document.FindEntity(handles[10]), document.FindEntity(handles[lines / 2]) });
            document.Regen();
            Frame(document);
            return (Session(document), handles);
        }

        private static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        // The bytes of the undo step the edit made are packed behind it, and the step before is read ahead: 50 MB or so
        // allocated, whose collection takes 30 to 50 ms where it falls in the frame, which alone takes 6 to 11. The clock
        // starts once both have ended.
        private static CadDocument Settled(CadDocument document)
        {
            PackedDrawing.InTurn(() => null).Wait();
            document.ReadingAhead.Wait();
            return document;
        }

        // The first frame after an edit of a process takes 30 to 50 ms here, a later one 4 to 6, and the difference is the
        // compiler's: after the same edit of a plan of 2 000 lines the first frame of the 300 000 takes 7 to 11. So the edit
        // and its frame are run once on such a plan before the clock is looked at.
        private static void WarmUp(Action<CadCommandSession, string[]> edit)
        {
            (CadCommandSession Session, string[] Handles) state = Drawn(2000);
            edit(state.Session, state.Handles);
            Frame(state.Session.Document);
        }

        [Fact]
        public void TheFrameAfterErase_OfOneLineTheTableLists_IsPatchedInPlace_AndDoesNotDrawThe300000Again()
        {
            WarmUp((session, handles) => Run(session, "ERASE", new[] { handles[handles.Length / 3] }, Enter));
            SpeedGuard.AssertWithin(
                0.05,
                () =>
                {
                    (CadCommandSession Session, string[] Handles) state = Drawn();
                    Run(state.Session, "ERASE", new[] { state.Handles[Lines / 3] }, Enter);
                    return Settled(state.Session.Document);
                },
                Frame
            );
        }
    }
}
