using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A walk of the BLOCK table with <c>tblnext</c> that changes something at each step, on a drawing of 10 000 block
    /// definitions of one line each: the list of the table's records was made again after every write to the drawing, so
    /// that the walk read 10 000 records 10 000 times. It is kept now while the table has the same names, and made again after a
    /// record is added, erased or renamed: a walk that changes a line of model space at each step took 101 to 109 s and takes
    /// 1.2 to 1.4 s, one that changes the line of each block 217 to 256 s and 0.8 s. The drawing is built before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Sp03TblnextWalkSpeedTests : IDisposable
    {
        private const int Blocks = 10000;

        public void Dispose() => WaitingRoutines.EndAll();

        internal static CadCommandSession Drawn()
        {
            var db = new DxfDatabase("AC1027");

            for (int b = 0; b < Blocks; b++)
            {
                var block = new DxfBlockTableRecord { Name = "B" + b, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            return Session(CadDocument.From(db, "sp03.dxf"));
        }

        internal static void WalkChangingALineOfModelSpace(CadCommandSession session)
        {
            Value(session, "(setq m (entlast))");
            Assert.Equal(
                Blocks.ToString(),
                Value(
                    session,
                    "(progn (setq n 0 b (tblnext \"BLOCK\" T))"
                        + " (while b (entmod (list (cons -1 m) (cons 62 (rem n 7)))) (setq n (1+ n) b (tblnext \"BLOCK\"))) n)"
                )
            );
        }

        internal static void WalkChangingTheLineOfEachBlock(CadCommandSession session) =>
            Assert.Equal(
                Blocks.ToString(),
                Value(
                    session,
                    "(progn (setq n 0 b (tblnext \"BLOCK\" T))"
                        + " (while b (entmod (list (cons -1 (cdr (assoc -2 b))) (cons 62 (rem n 7)))) (setq n (1+ n) b (tblnext \"BLOCK\"))) n)"
                )
            );

        [Fact]
        public void AWalkOfTenThousandBlocks_ThatChangesALineOfModelSpaceAtEachStep_DoesNotListTheBlocksAtEachStep() =>
            SpeedGuard.AssertWithin(4.0, Drawn, WalkChangingALineOfModelSpace);

        [Fact]
        public void AWalkOfTenThousandBlocks_ThatChangesTheLineOfEachBlock_DoesNotListTheBlocksAtEachStep() =>
            SpeedGuard.AssertWithin(3.0, Drawn, WalkChangingTheLineOfEachBlock);
    }
}
