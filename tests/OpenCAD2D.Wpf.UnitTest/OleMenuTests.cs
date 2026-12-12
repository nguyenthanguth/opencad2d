using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The OLE menu of the Edit menu of an OLE frame selected, as AutoCAD 2021 shows it after Group: Open, Reset, Text Size... and
    /// Convert..., the last two grey as they are not built; Open and Reset run OLEOPEN and OLERESET on the objects selected.
    /// </summary>
    public class OleMenuTests
    {
        /// <summary>A bitmap of one pixel, 24 bits.</summary>
        private static byte[] Pixel() =>
            new byte[]
            {
                0x42,
                0x4D,
                58,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                54,
                0,
                0,
                0,
                40,
                0,
                0,
                0,
                1,
                0,
                0,
                0,
                1,
                0,
                0,
                0,
                1,
                0,
                24,
                0,
                0,
                0,
                0,
                0,
                4,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                255,
                0,
                0,
                0,
            };

        private static MainViewModel Opened(TestFolder folder, out string frame, out string column)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out column))));
            var picture = new DxfOle2Frame(Pixel());
            model.Document.Database.ModelSpace.AppendEntity(picture);
            frame = picture.Handle;
            return model;
        }

        private static List<string> Shown(IEnumerable<CadMenuItemViewModel> items) =>
            items.Select(i => i.IsSeparator ? "-" : i.Header).ToList();

        [Fact]
        public void TheEditMenuOfAnOleFrame_HasAnOleMenuAfterGroup()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder, out string frame, out string column);

                model.Document.Selection.Set(new[] { column });
                Assert.DoesNotContain(model.CanvasMenu(), i => i.Header == "OLE");

                model.Document.Selection.Set(new[] { frame });
                List<CadMenuItemViewModel> items = model.CanvasMenu().ToList();
                int at = items.FindIndex(i => i.Header == "OLE");
                Assert.True(at > 0);
                Assert.Equal("Group", items[at - 1].Header);
                Assert.True(items[at + 1].IsSeparator);
                Assert.Equal("Add Selected", items[at + 2].Header);

                CadMenuItemViewModel menu = items[at];
                Assert.Equal(new[] { "Open", "-", "Reset", "Text Size...", "-", "Convert..." }, Shown(menu.Items));
                Assert.True(menu.IsEnabled);
                Assert.True(menu.Items[0].IsEnabled);
                Assert.True(menu.Items[2].IsEnabled);
                Assert.False(menu.Items[3].IsEnabled);
                Assert.False(menu.Items[5].IsEnabled);
            }
        }

        [Fact]
        public void TheWindowOpensADocumentOfOleopenAsItOpensAHyperlink_AndSaysWhenTheSystemCannot()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder, out _, out _);
                var opened = new List<string>();

                CadUiRequestEventArgs none = model.Session.Ask("OPENDOCUMENT", model.Document, "C:\\a\\b.xlsx");
                Assert.False(none.Handled);

                model.OpenLink = address =>
                {
                    opened.Add(address);
                    return address.EndsWith("b.xlsx", StringComparison.Ordinal);
                };
                CadUiRequestEventArgs opens = model.Session.Ask("OPENDOCUMENT", model.Document, "C:\\a\\b.xlsx");
                CadUiRequestEventArgs fails = model.Session.Ask("OPENDOCUMENT", model.Document, "C:\\a\\c.xlsx");

                Assert.True(opens.Handled);
                Assert.Null(opens.Answer);
                Assert.True(fails.Handled);
                Assert.Equal("failed", fails.Answer);
                Assert.Equal(new[] { "C:\\a\\b.xlsx", "C:\\a\\c.xlsx" }, opened);
            }
        }

        [Fact]
        public void OpenAndReset_RunTheirCommandsOnTheFrameSelected()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder, out string frame, out _);
                var picture = (DxfOle2Frame)model.Document.FindEntity(frame);
                picture.WcsWidth = 30.0;

                model.Document.Selection.Set(new[] { frame });
                CadMenuItemViewModel menu = model.CanvasMenu().First(i => i.Header == "OLE");
                menu.Items[0].Command.Execute(null);
                Assert.Contains("A static picture has no application to open it.", model.History);

                model.Document.Selection.Set(new[] { frame });
                menu = model.CanvasMenu().First(i => i.Header == "OLE");
                menu.Items[2].Command.Execute(null);
                Assert.Contains("1 OLE object reset.", model.History);
                Assert.Equal(1000.0 / 3780.0, picture.WcsWidth, 6);
                Assert.Equal("OLERESET", model.Document.NextUndo.Name);
            }
        }
    }
}
