using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The work of the Create Layout wizard (LAYOUTWIZARD): the sheet and plotter, Scaled to Fit, an array of viewports, the
    /// four engineering views, a title block as a block or an external reference, one undo step, and what a saved drawing
    /// holds of it.
    /// </summary>
    public sealed class CadLayoutWizardTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "drawing",
            "uia-tests",
            Guid.NewGuid().ToString("N")
        );

        public CadLayoutWizardTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        // A line from (0, 0, 0) to (100, 50, 20): 100 by 50 in plan, and 20 high.
        private CadDocument Drawing()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 20)));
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

        private static CadLayoutSetup Setup(CadWizardViewports viewports) =>
            new CadLayoutSetup { Name = "Sheet", Viewports = viewports };

        private static DxfViewport[] Viewports(CadDocument document, string layout = "Sheet") =>
            document
                .Spaces.Single(s => s.Name == layout)
                .Block.OfType<DxfViewport>()
                .Where(v => !v.IsErased && v.Number != 1)
                .ToArray();

        private static string Frame(DxfViewport v) =>
            string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0:0.###},{1:0.###} {2:0.###}x{3:0.###}",
                v.CenterPoint.X - v.Width / 2.0,
                v.CenterPoint.Y - v.Height / 2.0,
                v.Width,
                v.Height
            );

        [Fact]
        public void TheSheetAndItsOneViewportScaledToFitAreMadeAndShownInOneUndoStep()
        {
            CadDocument document = Drawing();
            string[] before = document.Spaces.Select(s => s.Name).ToArray();
            CadSpace shown = document.CurrentSpace;

            CadLayoutSetup setup = Setup(CadWizardViewports.Single);
            setup.Paper = CadPaper.Standard[1];
            CadLayoutInfo made = CadLayoutWizard.Create(document, setup);

            Assert.Equal("Sheet", made.Name);
            Assert.Equal("Sheet", document.CurrentSpace.Name);
            CadPlotSettings settings = CadPlotSettings.Read(document, document.CurrentSpace);
            Assert.True(settings.Paper.IsSameAs(CadPaper.Standard[1]));
            Assert.Equal(CadPlotArea.Layout, settings.Area);
            Assert.True(settings.Landscape);
            DxfViewport viewport = Assert.Single(Viewports(document));
            // ISO A1 on its side with margins of 5 and 17: the printable area is 831 by 560.
            Assert.Equal("0,0 831x560", Frame(viewport));
            Assert.Equal(50.0, viewport.ViewCenter.X, 6);
            Assert.Equal(25.0, viewport.ViewCenter.Y, 6);
            // The line 100 by 50 is as wide as the frame holds: 100 * 560 / 831 high.
            Assert.Equal(100.0 * 560.0 / 831.0, viewport.ViewHeight, 6);

            Assert.True(document.Undo());
            Assert.Equal(before, document.Spaces.Select(s => s.Name));
            Assert.Equal(shown.Name, document.CurrentSpace.Name);
            Assert.True(document.Redo());
            Assert.Single(Viewports(document));
        }

        [Fact]
        public void AScaleAnAreaAndAPortraitSheetAreTaken()
        {
            CadDocument document = Drawing();
            CadLayoutSetup setup = Setup(CadWizardViewports.Single);
            setup.Landscape = false;
            setup.Scale = "1:2";
            setup.Area = new DisplayBox(10, 20, 110, 80);
            CadLayoutWizard.Create(document, setup);

            DxfViewport viewport = Assert.Single(Viewports(document));
            Assert.Equal("10,20 100x60", Frame(viewport));
            Assert.Equal(120.0, viewport.ViewHeight, 6);
            Assert.False(CadPlotSettings.Read(document, document.CurrentSpace).Landscape);
        }

        [Fact]
        public void AnArrayIsRowsAndColumnsWithItsSpacesBetweenFromTheTopLeft()
        {
            CadDocument document = Drawing();
            CadLayoutSetup setup = Setup(CadWizardViewports.Array);
            setup.Rows = 2;
            setup.Columns = 3;
            setup.RowSpacing = 10.0;
            setup.ColumnSpacing = 5.0;
            setup.Scale = "1:1";
            CadLayoutWizard.Create(document, setup);

            // 410 by 263: three columns of 133.333 with 5 between, two rows of 126.5 with 10 between.
            Assert.Equal(
                new[]
                {
                    "0,136.5 133.333x126.5",
                    "138.333,136.5 133.333x126.5",
                    "276.667,136.5 133.333x126.5",
                    "0,0 133.333x126.5",
                    "138.333,0 133.333x126.5",
                    "276.667,0 133.333x126.5",
                },
                Viewports(document).Select(Frame)
            );
            Assert.All(Viewports(document), v => Assert.Equal(126.5, v.ViewHeight, 6));
        }

        [Fact]
        public void TheEngineeringViewsLookFromTheTopTheCornerTheFrontAndTheRight()
        {
            CadDocument document = Drawing();
            CadLayoutSetup setup = Setup(CadWizardViewports.EngineeringViews);
            setup.ColumnSpacing = 0.0;
            setup.RowSpacing = 0.0;
            setup.Scale = "1:1";
            CadLayoutWizard.Create(document, setup);

            DxfViewport[] views = Viewports(document);
            Assert.Equal(
                new[] { "0,131.5 205x131.5", "205,131.5 205x131.5", "0,0 205x131.5", "205,0 205x131.5" },
                views.Select(Frame)
            );
            Assert.Equal(
                new[] { "0,0,1", "1,-1,1", "0,-1,0", "1,0,0" },
                views.Select(v => v.ViewDirection.X + "," + v.ViewDirection.Y + "," + v.ViewDirection.Z)
            );
            // Front: the middle of the box 100 by 20 high; right: of the box 50 by 20 high.
            Assert.Equal(50.0, views[2].ViewCenter.X, 6);
            Assert.Equal(10.0, views[2].ViewCenter.Y, 6);
            Assert.Equal(25.0, views[3].ViewCenter.X, 6);
            Assert.Equal(10.0, views[3].ViewCenter.Y, 6);
            // Every view shows the whole line.
            foreach (DxfViewport view in views)
            {
                foreach (var end in new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 20) })
                {
                    var at = CadViewports.ToView(view, end);
                    Assert.InRange(Math.Abs(at.Y - view.ViewCenter.Y), 0.0, view.ViewHeight / 2.0 + 1e-6);
                }
            }
        }

        [Fact]
        public void NoViewportsGivesTheSheetAlone()
        {
            CadDocument document = Drawing();
            CadLayoutWizard.Create(document, Setup(CadWizardViewports.None));
            Assert.Empty(Viewports(document));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ATitleBlockStandsAtTheCornerOfThePrintableAreaAndGoesWithTheUndo(bool asXref)
        {
            CadDocument document = Drawing();
            CadLayoutSetup setup = Setup(CadWizardViewports.Single);
            setup.TitleBlock = TitleBlock();
            setup.TitleBlockAsXref = asXref;
            CadLayoutWizard.Create(document, setup);

            DxfBlockReference insert = Assert.Single(document.CurrentSpace.Block.OfType<DxfBlockReference>(), r =>
                !r.IsErased
            );
            Assert.Equal("border", document.Database.BlockTable["border"].Name);
            Assert.Equal(asXref, document.Database.BlockTable["border"].IsFromExternalReference);
            Assert.Equal(0.0, insert.Position.X, 9);
            Assert.Equal(0.0, insert.Position.Y, 9);
            Assert.Equal(1.0, insert.ScaleFactors.X, 9);

            Assert.True(document.Undo());
            Assert.False(document.Database.BlockTable.Has("border"));
            Assert.DoesNotContain(document.Spaces, s => s.Name == "Sheet");
        }

        [Fact]
        public void WhatIsRefusedLeavesNothing()
        {
            CadDocument document = Drawing();
            int layers = document.Database.BlockTable.Count();
            string[] names = document.Spaces.Select(s => s.Name).ToArray();

            void Refused(Action<CadLayoutSetup> change)
            {
                CadLayoutSetup setup = Setup(CadWizardViewports.Array);
                change(setup);
                Assert.Throws<ArgumentException>(() => CadLayoutWizard.Create(document, setup));
                Assert.Equal(names, document.Spaces.Select(s => s.Name));
                Assert.Equal(layers, document.Database.BlockTable.Count());
            }

            Refused(s => s.Name = "Layout1");
            Refused(s => s.Name = "a/b");
            Refused(s => s.Rows = 0);
            Refused(s => s.ColumnSpacing = 500.0);
            Refused(s => s.Scale = "big");
            Refused(s => s.TitleBlock = Path.Combine(_folder, "missing.dxf"));
            Refused(s =>
            {
                s.TitleBlock = Path.Combine(_folder, "missing.dxf");
                s.TitleBlockAsXref = true;
            });
            Assert.False(document.CanUndo);
        }

        [Theory]
        [InlineData("out.dxf", "AC1024")]
        [InlineData("out.dwg", "AC1024")]
        [InlineData("out.dxf", "AC1032")]
        [InlineData("out.dwg", "AC1032")]
        public void TheSavedDrawingKeepsTheViewportsAndTheTitleBlock(string file, string version)
        {
            CadDocument document = Drawing();
            CadLayoutSetup setup = Setup(CadWizardViewports.EngineeringViews);
            setup.TitleBlock = TitleBlock();
            CadLayoutWizard.Create(document, setup);
            string path = Path.Combine(_folder, version + file);
            document.SaveAs(path, version, null);

            CadDocument read = CadDocument.Open(path);

            Assert.Equal(4, Viewports(read).Length);
            Assert.Equal(Viewports(document).Select(Frame), Viewports(read).Select(Frame));
            Assert.Equal(-1.0, Viewports(read)[2].ViewDirection.Y, 9);
            Assert.Single(read.Spaces.Single(s => s.Name == "Sheet").Block.OfType<DxfBlockReference>());
        }

        [Fact]
        public void TheNameOfferedIsTheNextFreeLayout()
        {
            Assert.Equal("Layout2", CadLayoutWizard.OfferedName(Drawing()));
        }

        [Theory]
        [InlineData("A3 title block.dwg", 3)]
        [InlineData("A1 title block.dwg", 1)]
        public void TheShippedTitleBlocksAreThoseTheCodeMakes(string file, int paper)
        {
            DxfDatabase made = CadTitleBlocks.Create(CadPaper.Standard[paper]);
            string path = Path.Combine(CadTitleBlocks.Folder, file);
            // Where the drawings are to be written again (after a change of the code), the folder of the sources is named.
            string sources = Environment.GetEnvironmentVariable("GH_WRITE_TITLEBLOCKS");

            if (!string.IsNullOrEmpty(sources))
            {
                // Through the drawing, which writes a DWG for .dwg: DxfDatabase.Save writes DXF whatever the name.
                string source = Path.Combine(sources, file);
                CadDocument.From(made, source).SaveAs(source);
                return;
            }

            byte[] head = File.ReadAllBytes(path).Take(4).ToArray();
            Assert.Equal("AC10", System.Text.Encoding.ASCII.GetString(head));
            DxfDatabase shipped = CadDrawingFile.Open(path);
            Assert.Equal(Told(made), Told(shipped));
            Assert.Equal(DxfUnits.Millimeters, shipped.Insunits);
        }

        private static string[] Told(DxfDatabase database) =>
            database
                .ModelSpace.OfType<DxfEntity>()
                .Select(e =>
                {
                    var box = e.GeometricExtents;
                    string words = e is DxfDBText text ? text.TextString : string.Empty;
                    return e.GetType().Name
                        + " "
                        + e.Layer
                        + " "
                        + words
                        + " "
                        + Math.Round(box.Min.X, 2)
                        + ","
                        + Math.Round(box.Min.Y, 2)
                        + " "
                        + (e is DxfLine ? Math.Round(box.Max.X, 2) + "," + Math.Round(box.Max.Y, 2) : string.Empty);
                })
                .ToArray();
    }
}
