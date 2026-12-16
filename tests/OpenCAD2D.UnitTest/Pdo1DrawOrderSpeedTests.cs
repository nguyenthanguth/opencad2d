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
    /// The frame drawn after DRAWORDER, MOVE or -BLOCK, on a plan of 300 000 lines with a draw order table (the frame is the
    /// display list and the pick index of model space, as the canvas asks them). DRAWORDER of one line puts the list in its new
    /// order by one walk of its runs, 0.27 s here, where it drew the 300 000 lines again, 0.47 s here and 3.4 s on a plan of
    /// 309 134 objects (990 091 display items); AutoCAD's DRAWORDER takes 0.11 to 0.16 s there. MOVE of one line is patched in
    /// place, 0.01 s, and was 0.16 s. A block made of three lines draws nothing again, so its frame is the lists kept, 0 ms, and was 0.38 s.
    /// The command itself is made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Pdo1DrawOrderSpeedTests : IDisposable
    {
        private const int Lines = 300000;

        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadCommandSession Session, string[] Handles) Drawn()
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < Lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 3.0, 0)
                    )
                );
            }

            CadDocument document = CadDocument.From(db, "pdo1-speed.dxf");
            string[] handles = document.ModelSpace.Block.OfType<DxfLine>().Take(Lines).Select(l => l.Handle).ToArray();
            document
                .Database.ModelSpace.CreateDrawOrderTable()
                .MoveToBottom(new[] { document.FindEntity(handles[10]), document.FindEntity(handles[Lines / 2]) });
            document.Regen();
            Frame(document);
            return (Session(document), handles);
        }

        private static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        [Fact]
        public void TheFrameAfterDraworderFront_OfOneLine_PutsTheListInItsNewOrder_AndDoesNotDrawThe300000Again()
        {
            SpeedGuard.AssertWithin(
                0.35,
                () =>
                {
                    (CadCommandSession Session, string[] Handles) state = Drawn();
                    Run(state.Session, "DRAWORDER", new[] { state.Handles[Lines / 3] }, Enter, "Front");
                    return state.Session.Document;
                },
                Frame
            );
        }

        [Fact]
        public void TheFrameAfterMove_OfOneLine_InADrawingWithADrawOrderTable_IsPatchedInPlace()
        {
            SpeedGuard.AssertWithin(
                0.05,
                () =>
                {
                    (CadCommandSession Session, string[] Handles) state = Drawn();
                    Run(state.Session, "MOVE", new[] { state.Handles[Lines / 3] }, Enter, P(0, 0), P(5, 5));
                    return state.Session.Document;
                },
                Frame
            );
        }

        [Fact]
        public void TheFrameAfterBlockRetain_OfThreeLines_TakesTheListsKept()
        {
            SpeedGuard.AssertWithin(
                0.05,
                () =>
                {
                    (CadCommandSession Session, string[] Handles) state = Drawn();
                    Pdo1DrawOrderDisplayTests.MakeBlock(
                        state.Session,
                        "MADE",
                        CadBlockObjectAction.Retain,
                        false,
                        state.Handles[100],
                        state.Handles[101],
                        state.Handles[102]
                    );
                    return state.Session.Document;
                },
                Frame
            );
        }
    }
}
