using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// PUBLISH of sheets of another open drawing with changes not saved: AutoCAD 2021 reads that drawing from its file and asks
    /// to save it first ("You must save changes before continuing with publish.").
    /// </summary>
    public sealed class CadPublishListOpenDrawingsTests
    {
        private static DxfDatabase Plan()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            return database;
        }

        private static int Lines(DxfDatabase database) => database.ModelSpace.OfType<DxfLine>().Count();

        /// <summary>Two drawings open, annex.dxf given a second line and left for site.dxf; PUBLISH adds annex.dxf to the list.</summary>
        private static (MainViewModel Model, CadDocument Annex, CadPublishList[] List) Changed(
            TestFolder folder,
            string path = null,
            bool locks = false
        )
        {
            // The app holds the files of its drawings, and opens one with the read-only attribute read-only.
            var model = new MainViewModel
            {
                SettingsPath = Path.Combine(folder.FullPath, "settings.json"),
                LocksFiles = locks,
            };
            model.AskOpenReadOnly = _ => true;
            Assert.True(model.Open(path ?? folder.Write("annex.dxf", Plan())));
            CadDocument annex = model.Document;
            model.Execute("LINE");
            model.Execute("0,7");
            model.Execute("10,7");
            model.Enter();
            Assert.True(model.Open(folder.Write("site.dxf", Plan())));

            // The annex sheets come from Add Sheets alone, which reads the file.
            model.Execute("PUBLISHALLSHEETS");
            model.Execute("0");
            var seen = new CadPublishList[1];
            model.ShowPublish = dialog =>
            {
                seen[0] = dialog.List;
                dialog.List.Options.PublishTo = CadPublishTo.Pdf;
                dialog.List.Options.OutputFolder = Path.Combine(folder.FullPath, "out");
                dialog.List.AddDrawing(annex.FileName, out string problem);
                Assert.Null(problem);
                return true;
            };
            return (model, annex, seen);
        }

        private static bool Written(TestFolder folder) =>
            Directory.Exists(Path.Combine(folder.FullPath, "out"))
            && Directory.EnumerateFiles(Path.Combine(folder.FullPath, "out"), "*.pdf").Any();

        private static int AnnexLines(CadPublishList list, CadDocument annex) =>
            Lines(list.Sheets.First(s => Path.GetFileName(s.DrawingFile) == "annex.dxf").Document.Database);

        [Fact]
        public void TheDrawingIsAskedToBeSaved_AndItsSheetsAreOfTheSavedFile()
        {
            using (var folder = new TestFolder())
            {
                (MainViewModel model, CadDocument annex, CadPublishList[] list) = Changed(folder);
                CadDocument shown = model.Document;
                var asked = new List<CadDocument>();
                model.AskSaveChanges = document =>
                {
                    asked.Add(document);
                    return CadSaveChoice.Save;
                };

                model.Execute("PUBLISH");

                Assert.Same(annex, Assert.Single(asked));
                Assert.False(annex.IsModified);
                Assert.Equal(2, Lines(CadDrawingFile.Open(annex.FileName)));
                Assert.Equal(2, AnnexLines(list[0], annex));
                Assert.Same(shown, model.Document);
                Assert.True(Written(folder));
            }
        }

        [Theory]
        [InlineData(CadSaveChoice.Cancel)]
        [InlineData(CadSaveChoice.DontSave)]
        public void NotSaved_NothingIsPublished(CadSaveChoice answer)
        {
            using (var folder = new TestFolder())
            {
                (MainViewModel model, CadDocument annex, _) = Changed(folder);
                model.AskSaveChanges = _ => answer;

                model.Execute("PUBLISH");

                Assert.True(annex.IsModified);
                Assert.Contains("You must save changes before continuing with publish.", model.History);
                Assert.False(Written(folder));
            }
        }

        [Fact]
        public void AReadOnlyDrawing_IsNotAskedAbout_ItIsNamedAndPublishedAsLastSaved()
        {
            using (var folder = new TestFolder())
            {
                string path = folder.Write("annex.dxf", Plan());
                File.SetAttributes(path, FileAttributes.ReadOnly);

                try
                {
                    (MainViewModel model, CadDocument annex, CadPublishList[] list) = Changed(
                        folder,
                        path,
                        locks: true
                    );
                    var asked = new List<CadDocument>();
                    model.AskSaveChanges = document =>
                    {
                        asked.Add(document);
                        return CadSaveChoice.Cancel;
                    };

                    model.Execute("PUBLISH");

                    Assert.True(annex.IsReadOnly);
                    Assert.Empty(asked);
                    Assert.Contains(
                        "annex.dxf is read-only and cannot be saved: its sheets are published as last saved.",
                        model.History
                    );
                    Assert.Equal(1, AnnexLines(list[0], annex));
                    Assert.True(Written(folder));
                }
                finally
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                }
            }
        }

        [Fact]
        public void ADrawingOfR12_IsNotAskedAbout_ItIsNamedAndPublishedAsLastSaved()
        {
            using (var folder = new TestFolder())
            {
                string path = Path.Combine(folder.FullPath, "annex.dxf");
                File.WriteAllText(
                    path,
                    "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
                        + "0\nLINE\n8\n0\n10\n0\n20\n0\n11\n100\n21\n50\n0\nENDSEC\n0\nEOF\n"
                );
                (MainViewModel model, CadDocument annex, CadPublishList[] list) = Changed(folder, path);
                var asked = new List<CadDocument>();
                model.AskSaveChanges = document =>
                {
                    asked.Add(document);
                    return CadSaveChoice.Cancel;
                };

                model.Execute("PUBLISH");

                Assert.Empty(asked);
                Assert.Contains(
                    "annex.dxf was opened from a DXF of R12, which a save does not write over: its sheets are published as last saved.",
                    model.History
                );
                Assert.Equal(1, AnnexLines(list[0], annex));
                Assert.True(Written(folder));
            }
        }

        [Fact]
        public void WithNobodyToAsk_TheCommandLineSaysTheFileIsPublishedAsLastSaved()
        {
            using (var folder = new TestFolder())
            {
                (MainViewModel model, CadDocument annex, CadPublishList[] list) = Changed(folder);

                model.Execute("PUBLISH");

                Assert.Contains(
                    "annex.dxf has changes that are not saved: its sheets are published as last saved.",
                    model.History
                );
                Assert.Equal(1, AnnexLines(list[0], annex));
                Assert.True(Written(folder));
            }
        }

        [Fact]
        public void SheetsOfTheOpenDrawingItself_ArePlottedAsItStands_WithNobodyToAsk()
        {
            using (var folder = new TestFolder())
            {
                (MainViewModel model, CadDocument annex, CadPublishList[] list) = Changed(folder);
                model.Execute("PUBLISHALLSHEETS");
                model.Execute("1");

                model.Execute("PUBLISH");

                Assert.DoesNotContain(model.History, line => line.Contains("published as last saved"));
                Assert.Equal(2, AnnexLines(list[0], annex));
                // Add Sheets of the same file adds nothing a second time: the list holds the open drawing for it.
                Assert.Single(list[0].Sheets, s => Path.GetFileName(s.DrawingFile) == "annex.dxf" && s.IsModel);
            }
        }

        [Fact]
        public void ADrawingWithNoChanges_IsNotAskedAbout()
        {
            using (var folder = new TestFolder())
            {
                (MainViewModel model, CadDocument annex, _) = Changed(folder);
                model.SaveForRemote(annex);
                var asked = new List<CadDocument>();
                model.AskSaveChanges = document =>
                {
                    asked.Add(document);
                    return CadSaveChoice.Cancel;
                };

                model.Execute("PUBLISH");

                Assert.Empty(asked);
            }
        }
    }
}
