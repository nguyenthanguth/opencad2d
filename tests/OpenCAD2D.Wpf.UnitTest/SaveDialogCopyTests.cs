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
    /// SAVE with FILEDIA 1: the window's Save Drawing As dialog, after which a drawing that has a file keeps it and the file
    /// chosen is a copy, as SAVE typed does (AutoCAD 2021, measured for the typed form); SAVEAS renames as before. A DXF
    /// drawing's Save As offers the type of Options' "Save as". No window is shown: the test answers the request.
    /// </summary>
    public class SaveDialogCopyTests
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

        private static MainViewModel Model(TestFolder folder, string saveAs = null)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            var settings = new GlobalSettings();
            settings.DefaultSaveFormat = saveAs ?? settings.DefaultSaveFormat;
            model.ApplySettings(settings);
            return model;
        }

        [Theory]
        [InlineData("SAVE", "plan.dwg")]
        [InlineData("SAVEAS", "issue.dwg")]
        public void TheDialogOfSave_WritesACopy_AndThatOfSaveAsRenames(string command, string knownAs)
        {
            using (var folder = new TestFolder())
            {
                string plan = LineDwg(folder, "plan.dwg");
                string issue = Path.Combine(folder.FullPath, "issue.dwg");
                MainViewModel model = Model(folder);
                Assert.True(model.Open(plan));
                int asked = 0;
                model.SaveAsRequested += (s, e) =>
                {
                    asked++;
                    CadExportJob job = model.CreateSaveAsDialogJob();
                    model.SaveAs(issue, job.FileType);
                };

                model.StartCommand(command);

                Assert.Equal(1, asked);
                Assert.True(File.Exists(issue));
                Assert.Equal(Path.Combine(folder.FullPath, knownAs), model.Document.FileName);

                // The dialog is closed: a later Save As of the window renames.
                string later = Path.Combine(folder.FullPath, "later.dwg");
                Assert.True(model.SaveAs(later));
                Assert.Equal(later, model.Document.FileName);
            }
        }

        [Fact]
        public void TheDialogOfSave_WritesTheCopyInTheTypeChosen()
        {
            using (var folder = new TestFolder())
            {
                string issue = Path.Combine(folder.FullPath, "issue.dwg");
                MainViewModel model = Model(folder);
                Assert.True(model.Open(LineDwg(folder, "plan.dwg")));
                model.SaveAsRequested += (s, e) => model.SaveAs(issue, "AutoCAD 2010/LT2010 Drawing (*.dwg)");

                model.StartCommand("SAVE");

                Assert.Equal("AC1024", Magic(issue));
                Assert.Null(model.Document.SaveVersion);
            }
        }

        [Fact]
        public void SaveAsOfADxfDrawing_OffersTheTypeOfSaveAs()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                string path = Path.Combine(folder.FullPath, "plan.dxf");
                database.Save(path);
                MainViewModel model = Model(folder, "AutoCAD 2010/LT2010 Drawing (*.dwg)");
                Assert.True(model.Open(path));

                CadExportJob job = model.CreateSaveAsJob();

                Assert.Equal("AutoCAD 2010/LT2010 Drawing (*.dwg)", job.FileType);
                Assert.EndsWith("plan.dwg", job.FileName);
            }
        }
    }
}
