using System.Collections.Generic;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BLOCKSPALETTE and BLOCKSPALETTECLOSE, which ask the window for its Blocks palette and to close it.</summary>
    public class BlocksPaletteCommandTests
    {
        private static CadDocument Empty() => CadDocument.From(CadTemplate.CreateMetric(), "palette.dxf");

        [Fact]
        public void EachCommandAsksTheWindowByItsName()
        {
            CadCommandSession session = Session(Empty());
            var asked = new List<string>();
            session.UiRequested += (sender, e) =>
            {
                asked.Add(e.Name);
                e.Handled = true;
            };

            Run(session, "BLOCKSPALETTE", "BLOCKSPALETTECLOSE");

            Assert.Equal(new[] { "BLOCKSPALETTE", "BLOCKSPALETTECLOSE" }, asked);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void WithNoWindowTheySaySo()
        {
            CadCommandSession session = Session(Empty());

            Run(session, "BLOCKSPALETTE");
            Assert.Contains("The Blocks palette is a palette of the window; there is none to show.", session.History);

            Run(session, "BLOCKSPALETTECLOSE");
            Assert.Contains("The Blocks palette is a palette of the window; there is none to close.", session.History);
        }

        [Fact]
        public void ThePlacementsOfThePalettes_AreKeptInTheSettingsFile()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gh-pl1-" + System.Guid.NewGuid());
            string path = System.IO.Path.Combine(folder, "settings.json");

            try
            {
                System.IO.Directory.CreateDirectory(folder);
                new GlobalSettings
                {
                    DesignCenterWindow = new CadWindowPlacement(1, 2, 700, 500, false, 1.0),
                    ExternalReferencesWindow = new CadWindowPlacement(3, 4, 410, 510, false, 1.0),
                    QuickCalcWindow = new CadWindowPlacement(5, 6, 310, 520, false, 1.0),
                    SheetSetWindow = new CadWindowPlacement(7, 8, 320, 530, false, 1.0),
                    BlocksPaletteWindow = new CadWindowPlacement(9, 10, 450, 540, false, 1.0),
                }.Save(path);

                GlobalSettings read = GlobalSettings.Load(path);

                Assert.Equal(700, read.DesignCenterWindow.Width);
                Assert.Equal(3, read.ExternalReferencesWindow.Left);
                Assert.Equal(520, read.QuickCalcWindow.Height);
                Assert.Equal(8, read.SheetSetWindow.Top);
                Assert.Equal(450, read.BlocksPaletteWindow.Width);
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }
    }
}
