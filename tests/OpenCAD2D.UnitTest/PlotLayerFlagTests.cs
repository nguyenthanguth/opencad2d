using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a plot leaves out by a layer's Plot flag, as AutoCAD 2021 plots it (probed with accoreconsole and -PLOT to a PDF): a
    /// layer whose Plot is off draws nothing; an INSERT on one plots nothing of its block, whatever layers the block's entities are
    /// on, and an entity on a layer whose Plot is off in a block inserted on a plottable layer is left out; Defpoints never plots,
    /// whatever its flag (AutoCAD refuses a drawing that gives it one of on); the frame of a viewport on such a layer is left out
    /// and the viewport still shows its model space. The display list marks it, one flag on each item (<see cref="DisplayItem2.IsNotPlotted"/>),
    /// which every plot and the preview of the MCP tools read.
    /// </summary>
    public class PlotLayerFlagTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "plotflag-" + Guid.NewGuid().ToString("N")
        );

        public PlotLayerFlagTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private static DxfDatabase Database()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "PL", ColorIndex = 1 });
            database.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "NP",
                    ColorIndex = 3,
                    IsPlottable = false,
                }
            );
            return database;
        }

        private static DxfLine Line(double y, string layer) =>
            new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(50, y, 0)) { Layer = layer };

        /// <summary>A block of three lines at y 0, 5 and 10, on layer 0, PL and NP, inserted on a layer at (0, 100).</summary>
        private static CadDocument Inserted(string layer)
        {
            DxfDatabase database = Database();
            var block = new DxfBlockTableRecord { Name = "B1", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(Line(0, "0"));
            block.AppendEntity(Line(5, "PL"));
            block.AppendEntity(Line(10, "NP"));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 100, 0), block) { Layer = layer });
            return CadDocument.From(database, "plotflag.dxf");
        }

        /// <summary>The y of each line of the space's display that a plot draws, in order.</summary>
        private static double[] Plotted(CadDocument document) =>
            document
                .GetDisplay(document.ModelSpace)
                .Items.Where(i => !i.IsNotPlotted)
                .Select(i => i.Bounds.MinY)
                .OrderBy(y => y)
                .ToArray();

        private static double[] AllDrawn(CadDocument document) =>
            document.GetDisplay(document.ModelSpace).Items.Select(i => i.Bounds.MinY).OrderBy(y => y).ToArray();

        [Fact]
        public void A_line_on_a_layer_whose_plot_is_off_is_drawn_on_the_screen_and_left_out_of_a_plot()
        {
            DxfDatabase database = Database();
            database.ModelSpace.AppendEntity(Line(10, "PL"));
            database.ModelSpace.AppendEntity(Line(30, "NP"));
            CadDocument document = CadDocument.From(database, "plotflag.dxf");

            Assert.Equal(new[] { 10.0, 30.0 }, AllDrawn(document));
            Assert.Equal(new[] { 10.0 }, Plotted(document));
        }

        [Fact]
        public void An_insert_on_a_layer_whose_plot_is_off_plots_nothing_of_its_block_the_entities_on_layer_0_and_on_a_plottable_layer_too()
        {
            CadDocument document = Inserted("NP");

            Assert.Equal(new[] { 100.0, 105.0, 110.0 }, AllDrawn(document));
            Assert.Empty(Plotted(document));
        }

        [Fact]
        public void An_insert_on_a_plottable_layer_plots_its_layer_0_and_plottable_entities_and_leaves_out_the_one_on_a_layer_whose_plot_is_off()
        {
            CadDocument document = Inserted("PL");

            Assert.Equal(new[] { 100.0, 105.0 }, Plotted(document));
        }

        [Fact]
        public void Defpoints_never_plots_whatever_its_flag_says()
        {
            DxfDatabase database = Database();
            database.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "Defpoints",
                    ColorIndex = 5,
                    IsPlottable = true,
                }
            );
            database.ModelSpace.AppendEntity(Line(10, "PL"));
            database.ModelSpace.AppendEntity(Line(20, "Defpoints"));
            CadDocument document = CadDocument.From(database, "plotflag.dxf");

            Assert.Equal(new[] { 10.0, 20.0 }, AllDrawn(document));
            Assert.Equal(new[] { 10.0 }, Plotted(document));
        }

        [Fact]
        public void Turning_a_layers_plot_off_in_the_drawing_leaves_its_lines_out_of_the_next_plot()
        {
            DxfDatabase database = Database();
            database.ModelSpace.AppendEntity(Line(10, "PL"));
            CadDocument document = CadDocument.From(database, "plotflag.dxf");
            Assert.Equal(new[] { 10.0 }, Plotted(document));

            Assert.True(CadLayerEditor.SetPlottable(document, "PL", false).Succeeded);

            Assert.Empty(Plotted(document));
            Assert.Single(AllDrawn(document));
        }

        [Fact]
        public void A_viewport_on_a_layer_whose_plot_is_off_has_its_frame_left_out_and_still_shows_model_space()
        {
            DxfDatabase database = Database();
            database.ModelSpace.AppendEntity(Line(10, "PL"));
            CadDocument document = CadDocument.From(database, "plotflag.dxf");
            CadLayouts.Add(document, "S1", "ISO A3", true);
            string onNp = CadLayouts.AddViewport(
                document,
                "S1",
                new[] { 20.0, 20.0, 120.0, 100.0 },
                "1:10",
                null,
                null
            );
            string onPl = CadLayouts.AddViewport(
                document,
                "S1",
                new[] { 130.0, 20.0, 230.0, 100.0 },
                "1:10",
                null,
                null
            );
            ((DxfViewport)document.FindEntity(onNp)).Layer = "NP";
            ((DxfViewport)document.FindEntity(onPl)).Layer = "PL";
            document.Regen();

            CadSpace space = document.Spaces.Single(s => s.Name == "S1");
            DisplayViewport2[] viewports = document
                .GetDisplay(space)
                .Items.OfType<DisplayViewport2>()
                .OrderBy(v => v.CenterX)
                .ToArray();

            Assert.Equal(2, viewports.Length);
            Assert.True(viewports[0].IsFrameNotPlotted, "The frame on the layer whose plot is off is left out.");
            Assert.False(viewports[1].IsFrameNotPlotted);
            Assert.False(viewports[0].IsNotPlotted, "The viewport itself is plotted: it shows model space.");
            Assert.Contains(viewports[0].Model.Items, i => !i.IsNotPlotted);
        }

        [Fact]
        public void A_layer_of_a_reference_whose_plot_is_off_or_that_is_Defpoints_leaves_its_lines_out_though_the_drawing_has_no_record_of_it()
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            grid.LayerTable.Add(new DxfLayerTableRecord { Name = "KEEP", ColorIndex = 1 });
            grid.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "NP",
                    ColorIndex = 3,
                    IsPlottable = false,
                }
            );
            grid.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "Defpoints",
                    ColorIndex = 5,
                    IsPlottable = true,
                }
            );
            grid.ModelSpace.AppendEntity(Line(10, "KEEP"));
            grid.ModelSpace.AppendEntity(Line(20, "NP"));
            grid.ModelSpace.AppendEntity(Line(30, "Defpoints"));
            grid.Save(Path.Combine(_folder, "grid.dxf"));

            DxfDatabase host = CadTemplate.CreateMetric();
            host.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), host.AttachXref(".\\grid.dxf", "grid"))
            );
            string path = Path.Combine(_folder, "host.dxf");
            host.Save(path);
            CadDocument document = CadDocument.Open(path);

            Assert.Equal(new[] { 10.0, 20.0, 30.0 }, AllDrawn(document));
            Assert.Equal(new[] { 10.0 }, Plotted(document));
        }
    }
}
