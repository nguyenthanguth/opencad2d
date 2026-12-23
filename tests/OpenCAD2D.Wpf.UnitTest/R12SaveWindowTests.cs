using System;
using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Save in a window of a DXF of R12, brought to AutoCAD 2018 on opening: a name is asked, as AutoCAD asks it.</summary>
    public sealed class R12SaveWindowTests
    {
        private const string R12 =
            "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
            + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n100\n21\n0\n0\nENDSEC\n0\nEOF\n";

        [Fact]
        public void Save_AsksForAName_OfferingADwg_AndLeavesTheFileOfR12()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                string path = folder.WriteText("old.dxf", R12);
                Assert.True(model.Open(path));
                CadExportJob offered = null;
                model.SaveAsRequested += (s, e) => offered = model.CreateSaveAsJob();

                Assert.False(model.HasUnsavedChanges);
                model.Save();

                Assert.NotNull(offered);
                Assert.Equal(Path.Combine(folder.FullPath, "old.dwg"), offered.FileName);
                Assert.Equal(R12, File.ReadAllText(path));
            }
        }
    }
}
