using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The window's timed autosave says on the command line what it wrote, as AutoCAD's does.</summary>
    public sealed class AutosaveMessageTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void AutosaveWhenDue_NamesEachCopyOnTheCommandLine_AndSaysNothingWhenNothingIsWritten()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("plan.dxf", TestFiles.Room(out _, out _))));
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("10,10");
            model.Execute(string.Empty);
            Assert.True(model.Document.IsModified);
            DateTime start = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
            DateTime last = start;
            int before = model.History.Count;

            string copy = Assert.Single(model.AutosaveIfDue(start.AddMinutes(11), ref last));

            Assert.Equal("Automatic save to " + copy + " ...", model.History.Skip(before).Single());

            Assert.Empty(model.AutosaveIfDue(start.AddMinutes(30), ref last));
            Assert.Equal(before + 1, model.History.Count);
        }
    }
}
