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
    /// The frame drawn after REFEDIT and after REFCLOSE Discard (the display list and the pick index of model space, as the canvas
    /// asks them), on a plan of 300 000 lines with a block of two objects placed once: it draws the reference and its copies, and
    /// not the 300 000 lines again, 0.01 s here where it was 0.21 to 0.27 s after REFEDIT and 0.16 to 0.20 s after REFCLOSE, and
    /// 2.8 to 3.2 s and 2.5 to 2.8 s on a plan of 309 134 objects with a block placed three times (990 091 display items). The command itself
    /// is made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Prf1RefEditSpeedTests : IDisposable
    {
        private const int Lines = 300000;

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Drawn()
        {
            var db = new DxfDatabase("AC1027");
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            box.AppendEntity(new DxfCircle(new GeoPoint3(50, 30, 0), new GeoVector3(0, 0, 1), 10.0));

            for (int i = 0; i < Lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0 + 1000.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 1003.0, 0)
                    )
                );
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), box));
            CadDocument document = CadDocument.From(db, "prf1-speed.dxf");
            Frame(document);
            return Session(document);
        }

        private static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        [Fact]
        public void TheFrameAfterRefedit_OfABlockPlacedOnce_DoesNotDrawThe300000LinesAgain()
        {
            SpeedGuard.AssertWithin(
                0.07,
                () =>
                {
                    CadCommandSession session = Drawn();
                    Run(session, "REFEDIT", P(50, 0), Enter);
                    return session.Document;
                },
                Frame
            );
        }

        [Fact]
        public void TheFrameAfterRefcloseDiscard_OfABlockPlacedOnce_DoesNotDrawThe300000LinesAgain()
        {
            SpeedGuard.AssertWithin(
                0.07,
                () =>
                {
                    CadCommandSession session = Drawn();
                    Run(session, "REFEDIT", P(50, 0), Enter);
                    Frame(session.Document);
                    Run(session, "REFCLOSE", "D");
                    return session.Document;
                },
                Frame
            );
        }
    }
}
