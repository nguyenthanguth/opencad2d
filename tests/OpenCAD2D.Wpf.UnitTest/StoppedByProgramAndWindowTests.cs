using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A RECOVER a program asks for and stops part way opens nothing, and a transmittal cancelled in its window makes no undo
    /// step. Each is driven with no window.
    /// </summary>
    public sealed class StoppedByProgramAndWindowTests
    {
        private static DxfDatabase Lines(int count)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            return database;
        }

        // A DXF cut off part way, which only RECOVER reads.
        private static string Damaged(TestFolder folder)
        {
            string path = folder.Write("cut.dxf", Lines(20000));
            string text = File.ReadAllText(path);
            File.WriteAllText(path, text.Substring(0, text.Length / 2) + "\nnot a code\nnot a value\n");
            return path;
        }

        [Fact]
        public void ARecoverAProgramStopsPartWay_LeavesTheDrawingThatWasOpen_AndNothingHalfOpen()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                CadDocument before = model.OpenForRemote(folder.Write("plan.dxf", Lines(3)));
                string damaged = Damaged(folder);
                int documents = model.FileRows.Count;
                int now = 0;
                model.Progress.Clock = () => now += 100;
                int asked = 0;
                CadProgress.StopAsked = () => ++asked > 2;

                try
                {
                    Assert.Throws<InvalidOperationException>(() => model.OpenRecoveringForRemote(damaged, out _));
                }
                finally
                {
                    CadProgress.StopAsked = null;
                }

                Assert.True(asked > 2, "the recovery asked " + asked + " times");
                Assert.Same(before, model.Document);
                Assert.Equal(documents, model.FileRows.Count);
                Assert.False(before.IsModified);
                Assert.False(model.Progress.IsBusy);

                // Nothing holds the damaged file.
                File.Delete(damaged);
                Assert.False(File.Exists(damaged));
            }
        }

        [Fact]
        public void ATransmittalCancelledInItsWindow_MakesNoUndoStep_AndKeepsTheRedo()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                model.OpenForRemote(folder.Write("plan.dxf", Lines(3)));
                int shown = 0;
                model.ShowEtransmit = dialog =>
                {
                    shown++;
                    return false;
                };
                model.ConfirmEtransmitSave = _ => true;
                model.Session.Feed("LINE");
                model.Session.Feed("50,50");
                model.Session.Feed("60,50");
                model.Session.Feed(string.Empty);
                model.Session.Feed("LINE");
                model.Session.Feed("50,60");
                model.Session.Feed("60,60");
                model.Session.Feed(string.Empty);
                model.Session.Feed("U");
                model.Save();
                string undo = model.Document.NextUndo?.Name;
                string redo = model.Document.NextRedo?.Name;
                Assert.NotNull(redo);

                model.StartCommand("ETRANSMIT");

                Assert.Equal(1, shown);
                Assert.Equal(undo, model.Document.NextUndo?.Name);
                Assert.Equal(redo, model.Document.NextRedo?.Name);
                Assert.False(model.Session.IsRunning);
                Assert.Equal(CadCommandOutcome.Cancelled, model.Session.LastOutcome);
            }
        }
    }
}
