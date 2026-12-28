using System;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A linetype of the drawing's own with a | in its name (x|zl), which AutoCAD 2021's SETVAR CELTYPE takes, is made current
    /// by the Linetype Manager too.
    /// </summary>
    public class LinetypeOwnBarNameTests
    {
        [Fact]
        public void TheManagerMakesAnOwnOneCurrent()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                        model.Document.SupportFolders = Array.Empty<string>();
                        var record = new DxfLinetypeTableRecord { Name = "x_zl" };
                        model.Document.Database.LinetypeTable.Add(record);
                        record.Name = "x|zl";
                        LinetypeManagerViewModel manager = model.CreateLinetypeManager();

                        manager.SelectedRow = manager.Rows.Single(r => r.Name == "x|zl");
                        manager.MakeCurrent();
                        Assert.True(manager.Apply().Succeeded);

                        Assert.Equal("x|zl", model.Document.Database.Celtype);
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }
    }
}
