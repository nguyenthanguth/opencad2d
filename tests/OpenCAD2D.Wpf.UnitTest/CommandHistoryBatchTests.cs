using System;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The lines a command writes past the history's cap of 400: the windows that show the history are given the last 400 of
    /// them, not all of them to be taken off the top again, and what the history holds, and the box over the command line shows,
    /// is the same lines as without the cap's trim. A DBLIST of 600 lines (4 800 lines written) took 195 ms in a workspace and
    /// takes 63.
    /// </summary>
    public sealed class CommandHistoryBatchTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        /// <inheritdoc/>
        public void Dispose() => _folder.Dispose();

        private MainViewModel Model(int kept)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();
            settings.CommandHistoryLinesKept = kept;
            model.ApplySettings(settings);
            return model;
        }

        /// <summary>A drawing of <paramref name="count"/> lines, each on its own place, opened in the model.</summary>
        private static void OpenLines(MainViewModel model, int count)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 10.0, 0, 0), new GeoPoint3((i * 10.0) + 5.0, 3.0, 0))
                );
            }

            model.OpenDocument(CadDocument.From(database, "lines.dxf"), "lines.dxf");
        }

        private static bool AtEnd(TextBox box) => box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 1.0;

        [Fact]
        public void DbList_GivesTheWindowsOnlyTheLinesTheCapKeeps_TheSameLinesAsWithoutACap()
        {
            MainViewModel capped = Model(400);
            OpenLines(capped, 600);
            MainViewModel whole = Model(100000);
            OpenLines(whole, 600);
            int handedOver = 0;
            capped.History.CollectionChanged += (s, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Add)
                {
                    handedOver += e.NewItems.Count;
                }
            };

            TextWindowTextBoxTests.OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = capped };

                using (
                    new HwndSource(
                        new HwndSourceParameters("HistoryBatch")
                        {
                            ParentWindow = new IntPtr(-3),
                            Width = 1600,
                            Height = 960,
                            WindowStyle = 0,
                        }
                    )
                    {
                        RootVisual = workspace,
                    }
                )
                {
                    Action settle = () =>
                    {
                        workspace.UpdateLayout();
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        workspace.UpdateLayout();
                    };
                    settle();
                    capped.Execute("DBLIST");
                    whole.Execute("DBLIST");
                    settle();

                    int written = whole.History.Count;
                    Assert.True(written > 4000, written + " lines");
                    Assert.Equal(400, capped.History.Count);
                    Assert.Equal(whole.History.Skip(written - 400).ToList(), capped.History.ToList());
                    Assert.Equal(whole.HistoryAdded, capped.HistoryAdded);
                    Assert.Equal(400, handedOver);
                    Assert.Equal(string.Join(Environment.NewLine, capped.History), workspace.HistoryText.Text);
                    Assert.True(AtEnd(workspace.HistoryText));
                }
            });
        }

        [Fact]
        public void List_OfTwoHundredObjects_IsTheSameLinesWithAndWithoutACap_AndOneUnderTheCapIsAllGiven()
        {
            MainViewModel capped = Model(400);
            OpenLines(capped, 200);
            MainViewModel whole = Model(100000);
            OpenLines(whole, 200);
            int handedOver = 0;
            capped.History.CollectionChanged += (s, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Add)
                {
                    handedOver += e.NewItems.Count;
                }
            };

            foreach (MainViewModel model in new[] { capped, whole })
            {
                model.Execute("LIST");
                model.Execute("ALL");
                model.Execute(string.Empty);
            }

            Assert.True(whole.History.Count > 400, whole.History.Count + " lines");
            Assert.Equal(whole.History.Skip(whole.History.Count - 400).ToList(), capped.History.ToList());
            Assert.Equal(whole.HistoryAdded, capped.HistoryAdded);

            // The lines of the commands before the listing are under the cap, and all given; the listing's, past it, are 400 at most.
            Assert.True(handedOver < whole.History.Count, handedOver + " of " + whole.History.Count);

            MainViewModel small = Model(400);
            int smallHanded = 0;
            small.History.CollectionChanged += (s, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Add)
                {
                    smallHanded += e.NewItems.Count;
                }
            };

            for (int i = 0; i < 30; i++)
            {
                small.Say("Line " + i);
            }

            Assert.Equal(30, smallHanded);
            Assert.Equal(30, small.History.Count);
        }
    }
}
