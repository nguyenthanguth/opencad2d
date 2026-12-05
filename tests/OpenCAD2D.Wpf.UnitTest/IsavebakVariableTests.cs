using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// ISAVEBAK, the variable of the window's Global settings that says whether QSAVE, SAVEAS and SAVE keep the file they replace
    /// as the .bak beside it, as AutoCAD keeps it in its registry for every drawing and session.
    /// </summary>
    public sealed class IsavebakVariableTests
    {
        [Fact]
        public void Isavebak_IsOneAtTheStart_ZeroOrOne_KeptInGlobalSettings_AndUndoneByU()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));

            model.Execute("ISAVEBAK");
            Assert.Equal("Enter new value for ISAVEBAK <1>:", model.Prompt);
            model.Execute("2");
            Assert.Equal("Requires 0 or 1 only.", model.History.Last());
            model.Execute("0");

            Assert.False(model.Settings.SaveBackup);
            Assert.True(model.Document.CanUndo);
            Assert.True(model.Document.Undo());
            Assert.True(model.Settings.SaveBackup);
        }

        [Fact]
        public void Qsave_KeepsTheBak_WhileIsavebakIsOne_AndEveryDrawingFollowsTheSetting()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                string path = Path.Combine(folder.FullPath, "plan.dxf");
                model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));
                model.Document.SaveAs(path);
                model.Document.ModelSpace.Block.AppendEntity(
                    new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 80.0)
                );

                model.Execute("ISAVEBAK");
                model.Execute("0");
                model.Execute("QSAVE");
                Assert.False(File.Exists(Path.Combine(folder.FullPath, "plan.bak")));

                model.Document.ModelSpace.Block.AppendEntity(
                    new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 90.0)
                );
                model.Execute("ISAVEBAK");
                model.Execute("1");
                byte[] before = File.ReadAllBytes(path);
                model.Execute("QSAVE");

                Assert.Equal(before, File.ReadAllBytes(Path.Combine(folder.FullPath, "plan.bak")));
            }
        }
    }
}
