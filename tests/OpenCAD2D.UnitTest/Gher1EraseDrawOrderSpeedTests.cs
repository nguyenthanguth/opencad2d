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

            CadDocument document = CadDocument.From(db, "gher1-speed.dxf");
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
        public void TheFrameAfterErase_OfOneLineTheTableLists_IsPatchedInPlace_AndDoesNotDrawThe300000Again()
        {
            SpeedGuard.AssertWithin(
                0.05,
                () =>
                {
                    (CadCommandSession Session, string[] Handles) state = Drawn();
                    Run(state.Session, "ERASE", new[] { state.Handles[Lines / 3] }, Enter);
                    return state.Session.Document;
                },
                Frame
            );
        }
    }
}
