using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The colour index a display item carries for a colour-dependent plot style table, where it comes from beyond an entity's
    /// own colour: a layer changed from colour 1 to 10 in an edit, a colour of a layer overridden in a viewport, an MTEXT's
    /// inline colour and background mask, and a ByBlock colour handed down through nested blocks.
    /// </summary>
    public class PlotStyleColorIndexFollowUpTests
    {
        private static readonly string Folder = TestRun.Folder("plotstyles-aci2");

        /// <summary>A table where colour 1 is 0.13 mm, colour 10 0.50 mm, colour 7 0.18 mm and colour 130 0.60 mm.</summary>
        private static CadPlotStyleResolver Resolver(CadDocument document)
        {
            string folder = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
            sheet.StyleForColorIndex(1).LineWeightIndex = sheet.LineWeightIndexOf(0.13);
            sheet.StyleForColorIndex(10).LineWeightIndex = sheet.LineWeightIndexOf(0.50);
            sheet.StyleForColorIndex(7).LineWeightIndex = sheet.LineWeightIndexOf(0.18);
            sheet.StyleForColorIndex(130).LineWeightIndex = sheet.LineWeightIndexOf(0.60);
            sheet.Save(Path.Combine(folder, "weights.ctb"));
            document.PlotStyleFolder = folder;
            return CadPlotStyleResolver.Create(document, "weights.ctb");
        }

        private static DxfLine Line(double y, string layer = "0", short colorIndex = 256) =>
            new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(40, y, 0)) { Layer = layer, ColorIndex = colorIndex };

        private static double WeightOf(CadPlotStyleResolver resolver, DisplayItem2 item) =>
            resolver.PenFor(item).LineWeight;

        private static double WeightOfLine(CadDocument document, CadPlotStyleResolver resolver, string handle) =>
            WeightOf(resolver, document.GetDisplay(document.ModelSpace).Items.First(i => i.Handle == handle));

        [Fact]
        public void ALayerChangedFromColour1To10_AfterTheDisplayWasBuilt_PlotsWithTheStyleOfColour10()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LA", ColorIndex = 1 });
            var line = Line(5, "LA");
            db.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(db, "layer.dxf");
            CadPlotStyleResolver resolver = Resolver(document);
            Assert.Equal(0.13, WeightOfLine(document, resolver, line.Handle), 6);

            // Colour 1 and colour 10 are one RGB: only the index tells the display the layer changed.
            Assert.True(CadLayerEditor.SetColor(document, "LA", 10).Succeeded);

            Assert.Equal(0.50, WeightOfLine(document, resolver, line.Handle), 6);
            Assert.True(document.Undo());
            Assert.Equal(0.13, WeightOfLine(document, resolver, line.Handle), 6);
        }

        [Fact]
        public void AMtextsInlineColour10_AndItsColour1_PlotWithTheirOwnStyles_AsDoesAMaskOfColour10()
        {
            CadDocument document = Blank();
            DxfMText Text(double y, string contents) =>
                new DxfMText
                {
                    Location = new GeoPoint3(0, y, 0),
                    TextHeight = 2.5,
                    Width = 60,
                    Contents = contents,
                };
            DxfMText ten = Text(0, "\\C10;AB");
            DxfMText one = Text(20, "\\C1;AB");
            DxfMText masked = Text(40, "AB");
            masked.BackgroundFill = true;
            masked.UseBackgroundColor = false;
            masked.BackgroundFillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 10);
            document.Database.ModelSpace.AppendEntity(ten);
            document.Database.ModelSpace.AppendEntity(one);
            document.Database.ModelSpace.AppendEntity(masked);
            CadPlotStyleResolver resolver = Resolver(document);
            // The MTEXT is one item that holds the parts it is drawn as, each of its own style.
            List<DisplayItem2> items = document
                .GetDisplay(document.ModelSpace)
                .Items.SelectMany(i => i is DisplayText2 t && t.Parts != null ? t.Parts : new[] { i })
                .ToList();

            Assert.Equal(
                new[] { 0.50 },
                items.Where(i => i.Handle == ten.Handle).Select(i => WeightOf(resolver, i)).Distinct()
            );
            Assert.Equal(
                new[] { 0.13 },
                items.Where(i => i.Handle == one.Handle).Select(i => WeightOf(resolver, i)).Distinct()
            );
            DisplayItem2 fill = Assert.Single(items, i => i.Handle == masked.Handle && i is DisplayFill2);
            Assert.Equal(0.50, WeightOf(resolver, fill), 6);
            Assert.Equal(
                0.18,
                WeightOf(resolver, items.First(i => i.Handle == masked.Handle && !(i is DisplayFill2))),
                6
            );
        }

        [Fact]
        public void AColourOfALayerOverriddenInAViewport_PlotsWithTheStyleOfItsIndex()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            var line = Line(5, "DIM");
            document.Database.ModelSpace.AppendEntity(line);
            document.Regen();
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string viewport = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;
            Assert.True(
                CadViewportLayerEditor
                    .SetColor(document, viewport, "DIM", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 10))
                    .Succeeded
            );
            CadPlotStyleResolver resolver = Resolver(document);

            DisplayViewport2 drawn = document
                .GetDisplay(document.Spaces[1])
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == viewport);
            DisplayItem2 inside = drawn.Model.Items.Single(i => i.Handle == line.Handle);

            Assert.Equal(0xFF0000, inside.Style.Rgb);
            Assert.Equal(0.50, WeightOf(resolver, inside), 6);
            Assert.Equal(0.18, WeightOfLine(document, resolver, line.Handle), 6);
        }

        [Fact]
        public void AByBlockColour_HandedDownThroughNestedBlocks_PlotsWithTheStyleOfTheIndexItEndsAt()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "nested.dxf");
            DxfDatabase db = document.Database;
            var inner = new DxfBlockTableRecord { Name = "INNER", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(inner);
            inner.AppendEntity(Line(0, "0", 0));

            // MIDBYBLOCK places INNER ByBlock; MIDTEN places it in colour 10.
            var byBlock = new DxfBlockTableRecord { Name = "MIDBYBLOCK", Origin = new GeoPoint3(0, 0, 0) };
            var ten = new DxfBlockTableRecord { Name = "MIDTEN", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(byBlock);
            db.BlockTable.Add(ten);
            byBlock.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner) { ColorIndex = 0 });
            ten.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner) { ColorIndex = 10 });
            var first = new DxfBlockReference(new GeoPoint3(0, 10, 0), byBlock) { ColorIndex = 130 };
            var second = new DxfBlockReference(new GeoPoint3(0, 20, 0), ten) { ColorIndex = 130 };
            var third = new DxfBlockReference(new GeoPoint3(0, 30, 0), byBlock) { ColorIndex = 1 };
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            db.ModelSpace.AppendEntity(third);
            CadPlotStyleResolver resolver = Resolver(document);

            Assert.Equal(0.60, WeightOfLine(document, resolver, first.Handle), 6);
            Assert.Equal(0.50, WeightOfLine(document, resolver, second.Handle), 6);
            Assert.Equal(0.13, WeightOfLine(document, resolver, third.Handle), 6);
        }
    }
}
