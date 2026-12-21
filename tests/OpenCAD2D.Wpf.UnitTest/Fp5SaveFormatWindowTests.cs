using System.IO;
using System.Text;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Options' File Save "Save as" for a drawing that has a DWG: Ctrl+S writes the DWG type it names and Save As offers it, as
    /// AutoCAD 2021 does (accoreconsole: QSAVE of a drawing of 2018 with "Save as" at AutoCAD 2010 writes AC1024).
    /// </summary>
    public class Fp5SaveFormatWindowTests
    {
        private static string Magic(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 6);

        private static string LineDwg(TestFolder folder, string name)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            string path = Path.Combine(folder.FullPath, name);
            DwgWriter.Write(database, path);
            return path;
        }

        private static MainViewModel Model(TestFolder folder, string saveAs)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings { DefaultSaveFormat = saveAs });
            return model;
        }

        [Fact]
        public void CtrlSOfANamedDwg_WritesTheDwgTypeOfSaveAs()
        {
            using (var folder = new TestFolder())
            {
                string plan = LineDwg(folder, "plan.dwg");
                MainViewModel model = Model(folder, "AutoCAD 2013/LT2013 Drawing (*.dwg)");
                Assert.True(model.Open(plan));
                Assert.Equal("AC1032", Magic(plan));

                Assert.True(model.Save());

                Assert.Equal("AC1027", Magic(plan));
            }
        }

        [Fact]
        public void SaveAsOfANamedDwg_OffersTheDwgTypeOfSaveAs()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Model(folder, "AutoCAD 2010/LT2010 Drawing (*.dwg)");
                Assert.True(model.Open(LineDwg(folder, "plan.dwg")));

                CadExportJob job = model.CreateSaveAsJob();

                Assert.Equal("AutoCAD 2010/LT2010 Drawing (*.dwg)", job.FileType);
                Assert.EndsWith(".dwg", job.FileName);
            }
        }

        [Fact]
        public void CtrlSOfANamedDwg_WithTheDefaultSaveAs_StaysAutoCad2018()
        {
            using (var folder = new TestFolder())
            {
                string plan = LineDwg(folder, "plan.dwg");
                MainViewModel model = Model(folder, new GlobalSettings().DefaultSaveFormat);
                Assert.True(model.Open(plan));

                Assert.True(model.Save());

                Assert.Equal("AC1032", Magic(plan));
            }
        }
    }
}
