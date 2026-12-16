using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the window does for every change of the drawing it shows (audit pse2): on a drawing of 309 000 entities each change
    /// counted the entities again for the line under the file's name, so 250 edits of one command took 4 s and a QDIM of 500
    /// dimensions 15 s. The line is now worked out when it is read (and, in a running application, told once for the edits that
    /// follow one another; the tests run with no application, where it is told at each edit).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class PerChangeListenerSpeedTests
    {
        private static MainViewModel Big(TestFolder folder, int lines)
        {
            DxfDatabase database = TestFiles.Room(out _, out _);

            for (int i = 0; i < lines; i++)
            {
                double x = (i % 250) * 10.0;
                double y = 5000 + (i / 250) * 10.0;
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 3.0, 0))
                );
            }

            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("big.dxf", database)));
            model.SetCanvasSize(1000, 600);
            return model;
        }

        private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

        private static void AddLines(CadDocument document, int count, double y)
        {
            document.BeginGroup("many");

            try
            {
                for (int i = 0; i < count; i++)
                {
                    double x = i * 100.0;
                    document.ApplyEdit("Add", null, s =>
                        s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x, y + 50, 0)))
                    );
                }
            }
            finally
            {
                document.EndGroup();
            }
        }

        [Fact]
        public void TwoHundredFiftyEditsOfOneCommand_OnADrawingOf50000Entities_TakeLessThan150Milliseconds()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Big(folder, 50000);
                Pump();
                double y = 20000;

                SpeedGuard.AssertWithin(0.15, () =>
                {
                    AddLines(model.Document, 250, y);
                    y += 100;
                });
            }
        }

        [Fact]
        public void TheLineUnderTheFilesName_ReadsTheDrawingAsItStandsAfterEveryEdit()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Big(folder, 2000);
                Pump();
                FileRowViewModel row = model.FileRows.Single(r => !r.IsHeader);
                int before = model.Document.EntityCount;
                Assert.Contains(MainViewModel.Count(before) + " entities", row.Detail);

                AddLines(model.Document, 30, 20000);

                // Read before the window has run any of what it left for later: the count is already the new one.
                Assert.Equal(before + 30, model.Document.EntityCount);
                Assert.Contains(MainViewModel.Count(before + 30) + " entities", row.Detail);
                Assert.True(row.HasDetail);

                Assert.True(model.Document.Undo());
                Assert.Contains(MainViewModel.Count(before) + " entities", row.Detail);
                Pump();
                Assert.Contains(MainViewModel.Count(before) + " entities", row.Detail);
            }
        }

        [Fact]
        public void TheLineUnderTheFilesName_WithNoApplicationRunning_IsToldAtEachEditAndNeverLeftWaiting()
        {
            // The tests run with no Application, so there is no message loop to tell it later: it is told at once.
            Assert.Null(System.Windows.Application.Current);

            using (var folder = new TestFolder())
            {
                MainViewModel model = Big(folder, 2000);
                Pump();
                FileRowViewModel row = model.FileRows.Single(r => !r.IsHeader);
                var told = new List<string>();
                row.PropertyChanged += (sender, e) => told.Add(e.PropertyName);

                AddLines(model.Document, 100, 20000);

                Assert.Equal(100, told.Count(n => n == nameof(FileRowViewModel.Detail)));
                Assert.Equal(100, told.Count(n => n == nameof(FileRowViewModel.HasDetail)));
                Assert.Contains(MainViewModel.Count(model.Document.EntityCount) + " entities", row.Detail);

                // An edit made after is told again, with nothing pumped in between.
                told.Clear();
                AddLines(model.Document, 1, 21000);
                Assert.Equal(1, told.Count(n => n == nameof(FileRowViewModel.Detail)));
            }
        }

        [Fact]
        public void TheDrawingsOfTwoRows_EachShowTheirOwnCountAfterEdits()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Big(folder, 500);
                CadDocument first = model.Document;
                model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "second.dxf"), "second.dxf");
                CadDocument second = model.Document;
                Assert.NotSame(first, second);

                AddLines(second, 7, 100);
                AddLines(first, 3, 20000);
                Pump();

                FileRowViewModel firstRow = model.FileRows.Single(r => !r.IsHeader && r.Label == "big.dxf");
                FileRowViewModel secondRow = model.FileRows.Single(r => !r.IsHeader && r.Label == "second.dxf");
                Assert.Contains(MainViewModel.Count(first.EntityCount) + " entities", firstRow.Detail);
                Assert.Contains(MainViewModel.Count(second.EntityCount) + " entities", secondRow.Detail);
                Assert.Equal(7, second.EntityCount);
            }
        }
    }
}
