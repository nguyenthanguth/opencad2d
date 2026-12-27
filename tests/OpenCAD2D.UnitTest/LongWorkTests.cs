using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A long work of a command is counted on the meter, and Esc stops it with the drawing left as before it.</summary>
    public class LongWorkTests
    {
        private static CadDocument Blank() => CadDocument.From(new DxfDatabase("AC1027"), "longwork.dxf");

        private static CadDocument Lines(int count, bool same = false)
        {
            CadDocument doc = Blank();

            for (int i = 0; i < count; i++)
            {
                double y = same ? i % 10 : i * 2.0;
                doc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)));
            }

            return doc;
        }

        private static string[] Handles(CadDocument doc) =>
            doc.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        // A session whose clock moves 100 ms at each look, so that every question asks the keyboard, which says Esc once `when` does.
        private static CadCommandSession Heard(CadDocument doc, Func<bool> when)
        {
            CadCommandSession session = Session(doc);
            int now = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = when;
            return session;
        }

        [Fact]
        public void AMeterWithAUnitCountsWithoutALimitAndOneWithoutDoesNot()
        {
            var progress = new CadProgress();

            using CadProgressMeter counted = progress.Start("Auditing", "objects", true);
            counted.MeterProgress();
            counted.MeterProgress();
            Assert.Equal(2, counted.Position);
            Assert.Equal("objects", counted.Unit);
            Assert.True(counted.IsIndeterminate);

            using CadProgressMeter plain = progress.Start("Saving");
            plain.MeterProgress();
            Assert.Equal(0, plain.Position);
            Assert.False(plain.CanCancel);
        }

        [Fact]
        public void OnlyAMeterThatCanBeStoppedIsStopped()
        {
            var progress = new CadProgress();

            using CadProgressMeter saving = progress.Start("Saving");
            saving.Cancel();
            saving.ThrowIfCancelled();
            Assert.False(saving.IsCancelRequested);

            using CadProgressMeter work = progress.Start("Purging", "objects", true);
            int changes = 0;
            progress.Changed += (s, e) => changes++;
            work.Cancel();
            work.Cancel();
            Assert.True(work.IsCancelRequested);
            Assert.Equal(1, changes);
            Assert.Throws<OperationCanceledException>(() => work.ThrowIfCancelled());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OverkillStoppedByEscLeavesTheDrawingAndNoUndoStep(bool whileErasing)
        {
            CadDocument doc = Lines(400, same: true);
            string[] before = Handles(doc);
            CadCommandSession session = null;

            // At once, or only once the edit has erased its first object.
            session = Heard(doc, () => !whileErasing || Handles(doc).Length < before.Length);
            Run(session, "-OVERKILL", before, Enter, "D");

            Assert.False(session.IsRunning);
            Assert.Contains("*Cancel*", session.History);
            Assert.DoesNotContain(session.History, line => line.Contains("duplicate(s) deleted"));
            Assert.Equal(before, Handles(doc));
            Assert.True(doc.NextUndo == null || doc.NextUndo.Records.Count == 0);
            Assert.False(session.Progress.IsBusy);
        }

        [Fact]
        public void OverkillNotStoppedCountsItsObjectsAndIsOneUndoStep()
        {
            CadDocument doc = Lines(400, same: true);
            CadCommandSession session = Heard(doc, () => false);
            var seen = new List<string>();
            session.Progress.Polled += (s, e) =>
            {
                CadProgressMeter meter = session.Progress.Shown;
                seen.Add(meter.Label + "|" + meter.Limit + "|" + meter.Unit);
            };

            Run(session, "-OVERKILL", Handles(doc), Enter, "D");

            Assert.Contains("Deleting duplicate objects|400|objects", seen);
            Assert.Equal(10, Handles(doc).Length);
            Assert.True(doc.Undo());
            Assert.Equal(400, Handles(doc).Length);
            Assert.True(doc.Redo());
            Assert.Equal(10, Handles(doc).Length);
        }

        [Fact]
        public void PurgeStoppedByEscPurgesNothing()
        {
            CadDocument doc = Blank();

            for (int i = 0; i < 20; i++)
            {
                doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "UNUSED" + i });
            }

            CadCommandSession session = Heard(doc, () => true);
            Run(session, "-PURGE", "LA", "*", "N");

            Assert.False(session.IsRunning);
            Assert.Contains("*Cancel*", session.History);
            Assert.DoesNotContain(session.History, line => line.Contains("deleted"));
            Assert.True(doc.Database.LayerTable.Has("UNUSED0"));
            Assert.True(doc.NextUndo == null || doc.NextUndo.Records.Count == 0);
        }

        [Fact]
        public void AuditStoppedByEscSaysNothingOfTheDrawing()
        {
            CadDocument doc = Lines(5);
            CadCommandSession session = Heard(doc, () => true);
            Run(session, "AUDIT", "Y");

            Assert.False(session.IsRunning);
            Assert.Contains("*Cancel*", session.History);
            Assert.DoesNotContain(session.History, line => line.StartsWith("Total errors", StringComparison.Ordinal));
            Assert.True(doc.NextUndo == null || doc.NextUndo.Records.Count == 0);
        }

        [Fact]
        public void HatchStoppedByEscWhileItTracesMakesNoHatch()
        {
            CadDocument doc = Blank();
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            square.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            square.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            square.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            doc.Database.ModelSpace.AppendEntity(square);
            CadCommandSession session = Heard(doc, () => true);

            Run(session, "HATCH", P(50, 50));

            Assert.False(session.IsRunning);
            Assert.Contains("*Cancel*", session.History);
            Assert.DoesNotContain(doc.ModelSpace.Block, e => e is DxfHatch);
            Assert.True(doc.NextUndo == null || doc.NextUndo.Records.Count == 0);
        }

        [Fact]
        public void RegenStoppedByEscKeepsTheListsItHad()
        {
            CadDocument doc = Lines(9000);
            bool esc = false;
            CadCommandSession session = Heard(doc, () => esc);
            var list = doc.GetDisplay(doc.ModelSpace);

            esc = true;
            Run(session, "REGEN");
            Assert.Contains("*Cancel*", session.History);
            Assert.Same(list, doc.GetDisplay(doc.ModelSpace));

            esc = false;
            Run(session, "REGEN");
            Assert.NotSame(list, doc.GetDisplay(doc.ModelSpace));
            Assert.Equal(list.Count, doc.GetDisplay(doc.ModelSpace).Count);
        }

        [Fact]
        public void ExtractionAsksWhetherItWasStopped()
        {
            CadDocument doc = Lines(20);
            var progress = new CadProgress();
            using CadProgressMeter meter = progress.Start("Extracting data", "objects", true).MakeCurrent();
            var settings = new CadExtractionSettings { SelectedTypes = new List<string> { "Line" } };

            Assert.NotNull(CadExtraction.Run(doc, settings));
            Assert.Equal(20, meter.Position);

            meter.Cancel();
            Assert.Throws<OperationCanceledException>(() => CadExtraction.Run(doc, settings));
        }
    }
}
