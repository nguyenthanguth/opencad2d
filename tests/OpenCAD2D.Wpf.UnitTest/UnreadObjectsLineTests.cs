using System;
using System.IO;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The line that says objects of a file could not be read, and that saving over it loses them.</summary>
    public sealed class UnreadObjectsLineTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model() =>
            new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

        [Fact]
        public void OpeningADwgWithAnObjectThatCannotBeRead_SaysSo_AndThatSavingLosesIt()
        {
            string path = Path.Combine(_folder.FullPath, "damaged.dwg");
            DamagedDwg.Write(path);
            MainViewModel model = Model();

            Assert.True(model.Open(path));

            Assert.Contains(
                "1 object of this drawing could not be read (damaged 1). Saving the drawing over the file loses it.",
                model.History
            );
        }

        [Fact]
        public void ReloadingSuchADrawing_SaysItAgain()
        {
            string path = Path.Combine(_folder.FullPath, "damaged.dwg");
            DamagedDwg.Write(path);
            MainViewModel model = Model();
            Assert.True(model.Open(path));

            Assert.True(model.Reload(path));

            // A drawing reloaded starts its history afresh: the line stands in it once, the new one.
            Assert.Single(model.History, l => l.Contains("could not be read (damaged 1)"));
        }

        [Fact]
        public void RecoveringSuchADrawingWithNoDrawingOpen_SaysItToo()
        {
            string path = Path.Combine(_folder.FullPath, "damaged.dwg");
            DamagedDwg.Write(path);
            MainViewModel model = Model();
            model.AskGetFile = _ => path;

            model.Execute("RECOVER");

            Assert.Contains(model.History, l => l.Contains("could not be read (damaged 1)"));
        }

        [Fact]
        public void OpeningADrawingReadWhole_SaysNothingOfIt()
        {
            MainViewModel model = Model();

            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));

            Assert.DoesNotContain(model.History, l => l.Contains("could not be read"));
        }
    }
}
