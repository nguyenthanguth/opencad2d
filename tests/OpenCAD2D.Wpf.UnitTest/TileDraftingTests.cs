using System;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Tests;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// GRID and SNAP of the status bar with several viewports on the Model tab: each shows and switches its own, as
    /// AutoCAD 2021's do, and Ctrl+Z after a click elsewhere takes the switch back from the viewport that got it.
    /// </summary>
    public sealed class TileDraftingTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c80tile-" + Guid.NewGuid().ToString("N"));

        public TileDraftingTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private static void OnWindowThread(Action body)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        [Fact]
        public void EachViewport_ShowsAndSwitchesItsOwnGrid() =>
            OnWindowThread(() =>
            {
                string room = Path.Combine(_folder, "room.dxf");
                TestFiles.Room(out _, out _).Save(room);
                var model = new MainViewModel
                {
                    SettingsPath = Path.Combine(_folder, "settings.json"),
                    ShowMissingShx = null,
                };
                Assert.True(model.Open(room));
                model.Execute("-VPORTS");
                model.Execute("2");
                model.Execute("Vertical");
                StatusToggleViewModel grid = model.Toggles.Single(t => t.Name == "GRID");
                bool first = grid.IsOn;

                grid.IsOn = !first;
                Assert.True(model.Document.TiledViewports.MakeCurrent(3));

                Assert.Equal(first, grid.IsOn);
                Assert.True(model.Undo());
                Assert.Equal(2, model.Document.TiledViewports.Current.Id);
                Assert.Equal(first, grid.IsOn);
                Assert.True(model.Redo());
                Assert.Equal(!first, grid.IsOn);
                Assert.True(model.Document.TiledViewports.MakeCurrent(3));
                Assert.Equal(first, grid.IsOn);
            });
    }
}
