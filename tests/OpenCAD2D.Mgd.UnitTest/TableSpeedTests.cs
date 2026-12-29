using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest;
using OpenCAD2D.DatabaseServices;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// 5 000 layers walked and one property changed on each, and a layer found by name 300 000 times, against the same
    /// through the library's own types in one edit, run in turns.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class TableSpeedTests
    {
        private const int Layers = 5_000;
        private const int Finds = 300_000;

        [Fact]
        [Trait("Category", "Timing")]
        public void FiveThousandLayers_WalkedChangedAndFound_CostLittleMoreThanThroughTheLibrary()
        {
            var walked = (Library: new List<double>(), Tool: new List<double>());
            var found = (Library: new List<double>(), Tool: new List<double>());

            // The first pairs are the compiler's: it takes some runs to make the reads as fast as they get.
            for (int run = 0; run < 16; run++)
            {
                CadDocument edited = Made();
                walked.Library.Add(Time(() => ChangeByEdit(edited)));
                found.Library.Add(Time(() => FindInLibrary(edited.Database)));

                Database drawing = DatabaseServices.Database.Of(Made());
                walked.Tool.Add(Time(() => ChangeByTransaction(drawing)));
                found.Tool.Add(Time(() => FindByName(drawing)));
            }

            string report =
                "walk and change: "
                + SpeedGuard.Describe(walked.Tool)
                + " against "
                + SpeedGuard.Describe(walked.Library)
                + "; found: "
                + SpeedGuard.Describe(found.Tool)
                + " against "
                + SpeedGuard.Describe(found.Library);
            Console.WriteLine(report);
            // Measured: walked and changed 1.4 to 1.8 times the library's time, found 1.4 to 2.9 times (1.4 alone and warm).
            Assert.True(Least(walked.Tool) <= Least(walked.Library) * 2.0, report);
            Assert.True(Least(found.Tool) <= Least(found.Library) * 3.0, report);
        }

        // The least of the runs after the warming ones, both taken in turns: what other work on the machine adds to a run is
        // only added, and the median of runs of some tens of milliseconds reached the limits under load.
        private static double Least(List<double> runs) => runs.Skip(6).Min();

        private static double Time(Action work)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var watch = Stopwatch.StartNew();
            work();
            return watch.Elapsed.TotalMilliseconds;
        }

        private static CadDocument Made()
        {
            var database = new DxfDatabase("AC1032");

            for (int i = 0; i < Layers; i++)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "L" + i });
            }

            return CadDocument.From(database);
        }

        private static void ChangeByEdit(CadDocument document) =>
            document.ApplyEdit("CHANGE", new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null) }, scope =>
            {
                foreach (DxfLayerTableRecord layer in scope.Database.LayerTable)
                {
                    layer.IsLocked = true;
                }
            });

        private static void ChangeByTransaction(Database drawing)
        {
            using var tr = drawing.TransactionManager.StartTransaction();

            foreach (ObjectId id in (LayerTable)tr.GetObject(drawing.LayerTableId, OpenMode.ForRead))
            {
                ((LayerTableRecord)tr.GetObject(id, OpenMode.ForWrite)).IsLocked = true;
            }

            tr.Commit();
        }

        private static void FindInLibrary(DxfDatabase database)
        {
            for (int i = 0; i < Finds; i++)
            {
                string name = "L" + (i % Layers);

                if (!database.LayerTable.Has(name) || database.LayerTable[name].Handle == null)
                {
                    throw new InvalidOperationException(name);
                }
            }
        }

        private static void FindByName(Database drawing)
        {
            using var tr = drawing.TransactionManager.StartTransaction();
            var table = (LayerTable)tr.GetObject(drawing.LayerTableId, OpenMode.ForRead);

            for (int i = 0; i < Finds; i++)
            {
                string name = "L" + (i % Layers);

                if (!table.Has(name) || table[name].IsNull)
                {
                    throw new InvalidOperationException(name);
                }
            }

            tr.Commit();
        }
    }
}
