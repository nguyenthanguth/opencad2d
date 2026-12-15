using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A drawing a program opens in the app (Remote, the MCP server attached) is never held up by the Missing SHX files dialog,
    /// which waits for a person (F02): its fonts not found are drawn in the FONTALT replacement. A drawing a person opens still
    /// gets the dialog, before and after a program's open. Each is driven with no window.
    /// </summary>
    public sealed class Rem8RemoteOpenFontsTests
    {
        private static DxfDatabase WithMissingShx()
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].FileName = CadFonts.BuiltInName + ".shx";
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Dims", FileName = "romand.shx" });
            return database;
        }

        [Fact]
        public void AProgramsOpenOfADrawingWithAMissingShxFile_ShowsNoDialog_AndAPersonsOpenStillDoes()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                int shown = 0;
                model.ShowMissingShx = dialog =>
                {
                    shown++;
                    return true;
                };
                string byProgram = folder.Write("byprogram.dxf", WithMissingShx());
                string byPerson = folder.Write("byperson.dxf", WithMissingShx());

                CadDocument opened = model.OpenForRemote(byProgram);

                Assert.Equal(0, shown);
                Assert.Equal("byprogram.dxf", opened.Title);

                Assert.True(model.Open(byPerson));

                Assert.Equal(1, shown);
            }
        }

        [Fact]
        public void AProgramsOpenThatFails_LeavesTheDialogOnForTheNextOpenOfAPerson()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                int shown = 0;
                model.ShowMissingShx = dialog =>
                {
                    shown++;
                    return true;
                };

                Assert.Throws<System.InvalidOperationException>(() =>
                    model.OpenForRemote(Path.Combine(folder.FullPath, "nothing.dxf"))
                );
                Assert.True(model.Open(folder.Write("plan.dxf", WithMissingShx())));

                Assert.Equal(1, shown);
            }
        }
    }
}
