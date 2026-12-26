using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A save by name of a drawing whose container is not the one of Options' "Save as", as AutoCAD 2021 does it
    /// (accoreconsole, FILEDIA 0): QSAVE of a DXF under a DWG type, and of a DWG under a DXF type, asks the format; typed SAVE
    /// offers the name with that container's extension; a type chosen for a save ends the question.
    /// </summary>
    public class SaveOtherContainerWindowTests
    {
        private const string Dwg2010 = "AutoCAD 2010/LT2010 Drawing (*.dwg)";
        private const string Dxf2004 = "AutoCAD 2004/LT2004 DXF (*.dxf)";

        private static string Magic(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 6);

        private static DxfDatabase Lines()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            return database;
        }

        private static string File2(TestFolder folder, string name)
        {
            string path = Path.Combine(folder.FullPath, name);

            if (name.EndsWith(".dwg"))
            {
                DwgWriter.Write(Lines(), path);
            }
            else
            {
                Lines().Save(path, "AC1015");
            }

            return path;
        }

        private static MainViewModel Opened(TestFolder folder, string saveAs, string path)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings { DefaultSaveFormat = saveAs });
            Assert.True(model.Open(path));
            model.Execute("FILEDIA");
            model.Execute("0");
            return model;
        }

        private static void Change(MainViewModel model)
        {
            model.Execute("LINE");
            model.Execute("0,10");
            model.Execute("10,10");
            model.Execute("");
        }

        [Fact]
        public void TypedQsaveOfADxfUnderADwgType_AsksTheFormatAndWritesTheDwg()
        {
            using (var folder = new TestFolder())
            {
                string dxf = File2(folder, "plan.dxf");
                MainViewModel model = Opened(folder, Dwg2010, dxf);
                Change(model);
                byte[] before = File.ReadAllBytes(dxf);

                model.Execute("QSAVE");
                Assert.Contains("Current file format: AutoCAD 2010(LT2010) Drawing", model.History);
                model.Execute("");
                model.Execute("");

                string dwg = Path.Combine(folder.FullPath, "plan.dwg");
                Assert.Equal("AC1024", Magic(dwg));
                Assert.Equal(dwg, model.Document.FileName);
                Assert.Equal(before, File.ReadAllBytes(dxf));
            }
        }

        [Fact]
        public void TypedQsaveOfADxfAnsweredDxf_KeepsTheDxfAndAsksNoMore()
        {
            using (var folder = new TestFolder())
            {
                string dxf = File2(folder, "plan.dxf");
                MainViewModel model = Opened(folder, Dwg2010, dxf);
                Change(model);

                model.Execute("QSAVE");
                model.Execute("DXF");
                model.Execute("16");
                model.Execute("");
                model.Execute("Y");
                Assert.Equal("AC1032", DxfDatabase.Open(dxf).Version);

                Change(model);
                model.Execute("QSAVE");

                Assert.Equal(3, DxfDatabase.Open(dxf).ModelSpace.OfType<DxfLine>().Count());
                Assert.False(model.Document.IsModified);
                Assert.False(File.Exists(Path.Combine(folder.FullPath, "plan.dwg")));
            }
        }

        [Fact]
        public void TypedQsaveOfADwgUnderADxfType_OffersTheDxf()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder, Dxf2004, File2(folder, "plan.dwg"));
                Change(model);

                model.Execute("QSAVE");
                Assert.Contains("Current file format: AutoCAD 2004 DXF Format", model.History);
                model.Execute("");
                model.Execute("");
                model.Execute("");

                string dxf = Path.Combine(folder.FullPath, "plan.dxf");
                Assert.Equal("AC1018", DxfDatabase.Open(dxf).Version);
                Assert.Equal(dxf, model.Document.FileName);
            }
        }

        [Fact]
        public void QsaveAfterSaveAs2018DwgUnderADxfType_AsksNothing()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder, Dxf2004, File2(folder, "plan.dwg"));
                string mine = Path.Combine(folder.FullPath, "mine.dwg");

                model.Execute("SAVEAS");
                model.Execute("2018");
                model.Execute(mine);
                Change(model);
                model.Execute("QSAVE");

                Assert.Equal("AC1032", Magic(mine));
                Assert.Equal(mine, model.Document.FileName);
                Assert.False(model.Document.IsModified);
                Assert.EndsWith(".dwg", model.CreateSaveAsJob().FileName);
            }
        }

        [Fact]
        public void SaveAsDialogOfADwgUnderADxfType_OffersThatType()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Opened(folder, Dxf2004, File2(folder, "plan.dwg"));

                CadExportJob job = model.CreateSaveAsJob();

                Assert.Equal(Dxf2004, job.FileType);
                Assert.EndsWith("plan.dxf", job.FileName);
            }
        }

        [Fact]
        public void TypedSaveOfADxfUnderADwgType_OffersTheDwgAndGivesABareNameDwg()
        {
            using (var folder = new TestFolder())
            {
                string dxf = File2(folder, "plan.dxf");
                MainViewModel model = Opened(folder, Dwg2010, dxf);

                model.Execute("SAVE");
                Assert.Contains("plan.dwg", model.Prompt);
                model.Execute(Path.Combine(folder.FullPath, "copy"));

                Assert.Equal("AC1024", Magic(Path.Combine(folder.FullPath, "copy.dwg")));
                Assert.Equal(dxf, model.Document.FileName);
            }
        }

        [Fact]
        public void TypedSaveOfADwgUnderADxfType_WritesADxfOfThatVersion()
        {
            using (var folder = new TestFolder())
            {
                string dwg = File2(folder, "plan.dwg");
                MainViewModel model = Opened(folder, Dxf2004, dwg);

                model.Execute("SAVE");
                model.Execute(Path.Combine(folder.FullPath, "copy"));
                Assert.False(File.Exists(Path.Combine(folder.FullPath, "copy.dxf")));

                // As AutoCAD 2021, a DXF asks its decimal places first; Enter keeps 16.
                model.Execute(string.Empty);

                Assert.Equal("AC1018", DxfDatabase.Open(Path.Combine(folder.FullPath, "copy.dxf")).Version);
                Assert.Equal(dwg, model.Document.FileName);
            }
        }
    }
}
