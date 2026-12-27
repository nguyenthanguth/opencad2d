using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What a review of the Create Layout wizard's work tried: imperial drawings, odd names and title blocks, empty drawings.</summary>
    public sealed class CadLayoutWizardReviewTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "drawing",
            "uia-review",
            Guid.NewGuid().ToString("N")
        );

        public CadLayoutWizardReviewTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private CadDocument Drawing(DxfDatabase database = null)
        {
            database = database ?? CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            string path = Path.Combine(_folder, "part.dwg");
            CadDocument document = CadDocument.From(database, path);
            document.SaveAs(path);
            return document;
        }

        private string TitleBlock(string name = "border.dxf")
        {
            string path = Path.Combine(_folder, name);
            CadTitleBlocks.Create(CadPaper.Default).Save(path);
            return path;
        }

        private static DxfBlockReference Inserted(CadDocument document) =>
            document.CurrentSpace.Block.OfType<DxfBlockReference>().Single(r => !r.IsErased);

        [Fact]
        public void AnImperialDrawingIsOfferedAnInchSheetAndOurTitleBlockFitsIt()
        {
            CadDocument document = Drawing(CadTemplate.CreateImperial());
            var request = new CadLayoutWizardRequest(document);

            // AutoCAD 2021's -LAYOUT New in an imperial drawing gives a sheet in inches (group 72 = 0).
            Assert.True(request.Setup.Inches);
            request.Setup.TitleBlock = TitleBlock();
            CadLayoutWizard.Create(document, request.Setup);

            // The block of millimetres is scaled by 1/25.4 as INSERT scales it: 410 mm are 16.14 in, on a sheet of 16.54.
            Assert.Equal(1.0 / 25.4, Inserted(document).ScaleFactors.X, 9);
            Assert.Equal(25.4, CadPlotSettings.Read(document, document.CurrentSpace).PaperUnits, 9);
        }

        [Fact]
        public void ATitleBlockOfInchesInAMetricDrawingIsScaledOnce()
        {
            CadDocument document = Drawing();
            DxfDatabase inches = CadTemplate.CreateImperial();
            inches.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            string title = Path.Combine(_folder, "inches.dxf");
            inches.Save(title);
            CadLayoutWizard.Create(document, new CadLayoutSetup { Name = "Sheet", TitleBlock = title });

            Assert.Equal(25.4, Inserted(document).ScaleFactors.X, 9);
        }

        [Fact]
        public void TheMakeOperationFollowsTheDrawingsMeasurementWhereInchesIsNotSaid()
        {
            CadDocument document = Drawing(CadTemplate.CreateImperial());
            CadMake.Run(document, "layout_wizard", new CadMakeArgs().Set("name", "Sheet"));
            Assert.Equal(25.4, CadPlotSettings.Read(document, document.CurrentSpace).PaperUnits, 9);

            CadMake.Run(document, "layout_wizard", new CadMakeArgs().Set("name", "Mm").Set("inches", false));
            Assert.Equal(1.0, CadPlotSettings.Read(document, document.CurrentSpace).PaperUnits, 9);
        }

        [Fact]
        public void ANameOf255LettersIsKeptByDxfAndDwgOneMoreIsRefused()
        {
            CadDocument document = Drawing();
            var setup = new CadLayoutSetup { Name = new string('a', 256) };
            Assert.Throws<ArgumentException>(() => CadLayoutWizard.Create(document, setup));
            setup.Name = "  " + new string('a', 255) + "  ";
            Assert.Equal(new string('a', 255), CadLayoutWizard.Create(document, setup).Name);

            foreach (string file in new[] { "long.dxf", "long.dwg" })
            {
                string path = Path.Combine(_folder, file);
                document.SaveAs(path, "AC1032", null);
                Assert.Contains(CadDocument.Open(path).Spaces, s => s.Name == new string('a', 255));
            }
        }

        [Theory]
        [InlineData("None")]
        [InlineData("Single")]
        [InlineData("EngineeringViews")]
        [InlineData("Array")]
        public void AnEmptyDrawingTakesEveryViewportSetup(string viewports)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), string.Empty);
            var setup = new CadLayoutSetup
            {
                Name = "Sheet",
                Viewports = (CadWizardViewports)Enum.Parse(typeof(CadWizardViewports), viewports),
                Rows = 10,
                Columns = 10,
                RowSpacing = 1.0,
                ColumnSpacing = 1.0,
            };
            CadLayoutWizard.Create(document, setup);

            Assert.All(document.CurrentSpace.Block.OfType<DxfViewport>(), v =>
                Assert.True(v.ViewHeight > 0.0 && v.Width > 0.0 && v.Height > 0.0)
            );
        }

        [Fact]
        public void TheEngineeringViewsPassOverWhatHasNoBox()
        {
            CadDocument document = Drawing();
            document.ApplyEdit("points", null, s =>
            {
                s.Append(document.ModelSpace, new DxfDBPoint(new GeoPoint3(5, 5, 5)));
                s.Append(
                    document.ModelSpace,
                    new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) }
                );
                s.Append(
                    document.ModelSpace,
                    new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(0, 1, 0) }
                );
                s.Append(document.ModelSpace, new DxfMText { Contents = "words", Location = new GeoPoint3(1, 1, 0) });
            });
            var setup = new CadLayoutSetup { Name = "Sheet", Viewports = CadWizardViewports.EngineeringViews };
            CadLayoutWizard.Create(document, setup);
            Assert.Equal(5, document.CurrentSpace.Block.OfType<DxfViewport>().Count());
        }

        [Theory]
        [InlineData("A3,v2.dxf")]
        [InlineData("A3=v2.dxf")]
        [InlineData("A3;v2.dxf")]
        public void ATitleBlockWhoseFileNameIsNoBlockNameIsRefusedOrNamedSo(string file)
        {
            CadDocument document = Drawing();
            string[] before = document.Spaces.Select(s => s.Name).ToArray();
            var setup = new CadLayoutSetup { Name = "Sheet", TitleBlock = TitleBlock(file) };

            try
            {
                CadLayoutWizard.Create(document, setup);
            }
            catch (ArgumentException)
            {
                Assert.Equal(before, document.Spaces.Select(s => s.Name));
                return;
            }

            Assert.DoesNotContain(document.Database.BlockTable, b =>
                !b.IsLayout && b.Name.IndexOfAny(new[] { ',', '=', ';' }) >= 0
            );
        }

        [Fact]
        public void ATitleBlockThatIsNoDrawingIsRefusedAndLeavesNothing()
        {
            CadDocument document = Drawing();
            string[] before = document.Spaces.Select(s => s.Name).ToArray();

            foreach (string head in new[] { "AC1032", "AC1027", "junk" })
            {
                string path = Path.Combine(_folder, head + ".dwg");
                File.WriteAllBytes(
                    path,
                    System.Text.Encoding.ASCII.GetBytes(head).Concat(Enumerable.Repeat((byte)0x5A, 4000)).ToArray()
                );

                foreach (bool asXref in new[] { false, true })
                {
                    var setup = new CadLayoutSetup
                    {
                        Name = "Sheet",
                        TitleBlock = path,
                        TitleBlockAsXref = asXref,
                    };
                    Assert.Throws<ArgumentException>(() => CadLayoutWizard.Create(document, setup));
                    Assert.Equal(before, document.Spaces.Select(s => s.Name));
                }
            }
        }

        [Fact]
        public void AnXrefTitleBlockIsAttachedByItsFullPathToADrawingNeverSaved()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), string.Empty);
            string title = TitleBlock();
            var setup = new CadLayoutSetup
            {
                Name = "Sheet",
                TitleBlock = title,
                TitleBlockAsXref = true,
            };
            CadLayoutWizard.Create(document, setup);

            Assert.Equal(title, document.Database.BlockTable["border"].PathName, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void TheDrawingItselfIsNoXrefTitleBlockOfItself()
        {
            CadDocument document = Drawing();
            var setup = new CadLayoutSetup
            {
                Name = "Sheet",
                TitleBlock = document.FileName,
                TitleBlockAsXref = true,
            };
            Assert.Throws<ArgumentException>(() => CadLayoutWizard.Create(document, setup));
            Assert.DoesNotContain(document.Spaces, s => s.Name == "Sheet");
        }
    }
}
