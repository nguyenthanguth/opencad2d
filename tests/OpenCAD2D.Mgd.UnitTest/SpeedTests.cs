using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// 10 000 lines made and changed in one transaction against the same written by <see cref="CadDocument.ApplyEdit"/>, run
    /// in turns. Measured: made 1.2 to 1.4 times as long, changed 1.5 times; the limits are wide, against a regression.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class SpeedTests
    {
        private const int Count = 10_000;

        [Fact]
        [Trait("Category", "Timing")]
        public void TenThousandLines_MadeAndChangedInOneTransaction_CostLittleMoreThanOneEdit()
        {
            var made = (Apply: new List<double>(), Transaction: new List<double>());
            var changed = (Apply: new List<double>(), Transaction: new List<double>());

            // The first pair is the compiler's.
            for (int run = 0; run < 6; run++)
            {
                CadDocument edited = CadDocument.From(new DxfDatabase("AC1032"));
                made.Apply.Add(Time(() => MakeByEdit(edited)));
                changed.Apply.Add(Time(() => ChangeByEdit(edited)));

                Database drawing = DatabaseServices.Database.Of(CadDocument.From(new DxfDatabase("AC1032")));
                var ids = new List<ObjectId>(Count);
                made.Transaction.Add(Time(() => MakeByTransaction(drawing, ids)));
                changed.Transaction.Add(Time(() => ChangeByTransaction(drawing, ids)));
            }

            Within(2.0, made.Apply, made.Transaction, "made");
            Within(2.3, changed.Apply, changed.Transaction, "changed");
        }

        private static void Within(double times, List<double> apply, List<double> transaction, string what)
        {
            double one = Median(apply);
            double other = Median(transaction);
            Assert.True(
                other <= one * times,
                what + ": " + SpeedGuard.Describe(transaction) + " against " + SpeedGuard.Describe(apply)
            );
        }

        private static double Median(List<double> runs) => runs.Skip(1).OrderBy(x => x).ElementAt(runs.Count / 2 - 1);

        private static double Time(Action work)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var watch = Stopwatch.StartNew();
            work();
            return watch.Elapsed.TotalMilliseconds;
        }

        private static void MakeByEdit(CadDocument document) => document.ApplyEdit("LINE", null, scope =>
            {
                for (int i = 0; i < Count; i++)
                {
                    var line = new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0));
                    CadCommands.CurrentIn(scope.Database, line);
                    scope.Append(document.ModelSpace, line);
                }
            });

        private static void ChangeByEdit(CadDocument document)
        {
            List<string> handles = document.Database.ModelSpace.Select(e => e.Handle).ToList();
            document.ApplyEdit(
                "CHANGE",
                handles.Select(h => new CadEditRecord(CadEditRecordKind.Reshaped, h)).ToList(),
                _ =>
                {
                    foreach (string handle in handles)
                    {
                        document.FindEntity(handle).ColorIndex = 1;
                    }
                }
            );
        }

        private static void MakeByTransaction(Database drawing, List<ObjectId> ids)
        {
            using Transaction tr = drawing.TransactionManager.StartTransaction();
            var bt = (BlockTable)tr.GetObject(drawing.BlockTableId, OpenMode.ForRead);
            var space = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

            for (int i = 0; i < Count; i++)
            {
                var line = new Line(new Point3d(0, i, 0), new Point3d(10, i, 0));
                ids.Add(space.AppendEntity(line));
                tr.AddNewlyCreatedDBObject(line, true);
            }

            tr.Commit();
        }

        private static void ChangeByTransaction(Database drawing, List<ObjectId> ids)
        {
            using Transaction tr = drawing.TransactionManager.StartTransaction();

            foreach (ObjectId id in ids)
            {
                ((Line)tr.GetObject(id, OpenMode.ForWrite)).ColorIndex = 1;
            }

            tr.Commit();
        }
    }
}
