using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The window acts on the command that just ended, by its name, whether it was typed with the _ and . prefixes or not:
    /// the session keeps <c>.ZOOM</c> as the last command for <c>_.ZOOM</c> (AutoCAD repeats it as typed), and ZOOM and
    /// PAN still mark the view as moved by the user, UCS still marks the drawing as changed.
    /// </summary>
    public sealed class Audit70LastCommandPrefixWpfTests
    {
        private static MainViewModel Opened(TestFolder folder)
        {
            var model = new MainViewModel { IsFileListShown = true };
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.SetCanvasSize(1000, 600);
            return model;
        }

        [Theory]
        [InlineData("ZOOM")]
        [InlineData("_ZOOM")]
        [InlineData("_.ZOOM")]
        [InlineData(".ZOOM")]
        public void AZoomEndedByName_MarksTheViewAsMovedByTheUser_WhateverPrefixesItWasTypedWith(string typed)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder);

                model.Execute(typed);
                model.Execute("E");

                Assert.False(model.Session.IsRunning);
                double zoom = model.View.PixelsPerUnit;

                // A view the user moved is not refitted to a new canvas size.
                model.SetCanvasSize(2000, 1200);

                Assert.Equal(zoom, model.View.PixelsPerUnit, 12);
            }
        }

        [Theory]
        [InlineData("ZOOM")]
        [InlineData("_ZOOM")]
        [InlineData("_.ZOOM")]
        [InlineData(".ZOOM")]
        public void TheCanvasMenuRepeatLabel_ShowsTheNameWithoutPrefixes_AndRepeatsTheCommandAsTyped(string typed)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder);

                model.Execute(typed);
                model.Execute("E");
                Assert.False(model.Session.IsRunning);

                CadMenuItemViewModel repeat = model.CanvasMenu()[0];

                Assert.Equal("Repeat ZOOM", repeat.Header);

                repeat.Command.Execute(null);

                Assert.True(model.IsCommandRunning);
            }
        }

        [Theory]
        [InlineData("UCS")]
        [InlineData("_UCS")]
        [InlineData("_.UCS")]
        [InlineData(".UCS")]
        public void AUcsEndedByName_MarksTheDrawingAsChanged_WhateverPrefixesItWasTypedWith(string typed)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder);
                FileRowViewModel row = model.FileRows.Single(r => !r.IsHeader && r.Label == "room.dxf");

                model.Execute(typed);
                model.Execute("Z");
                model.Execute("30");

                Assert.False(model.Session.IsRunning);
                Assert.True(model.Document.IsModified);

                // The list of drawings shows it: the dot of the file is the window's to refresh when the command ends.
                Assert.True(row.HasUnsavedChanges);
            }
        }
    }
}
