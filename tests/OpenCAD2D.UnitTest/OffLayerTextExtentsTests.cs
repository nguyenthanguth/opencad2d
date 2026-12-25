using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A text on a layer turned off in the drawing's extents, as AutoCAD 2021 has EXTMAX: by its letters, as with the layer
    /// on. Measured in accoreconsole: "H " of txt.shx 10 high at (100, 100) on a layer turned off reaches (106.67, 110).
    /// </summary>
    public sealed class OffLayerTextExtentsTests
    {
        private static DisplayBox Extents(string font, DxfEntity entity, bool off, bool inBlock)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = font });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Hidden" });

            if (inBlock)
            {
                var block = new DxfBlockTableRecord { Name = "Words" };
                database.BlockTable.Add(block);
                block.AppendEntity(entity);
                database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            }
            else
            {
                database.ModelSpace.AppendEntity(entity);
            }

            entity.Layer = "Hidden";

            if (entity is DxfMText mtext)
            {
                mtext.TextStyleName = "Under test";
            }
            else
            {
                ((DxfDBText)entity).TextStyleName = "Under test";
            }

            database.LayerTable["Hidden"].IsOff = off;
            CadDocument document = CadDocument.From(database, "text.dxf");
            CadRender.Prepare(document);
            document.Regen();
            return CadZoom.ObjectsExtents(document, document.ModelSpace);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ATextOnALayerTurnedOff_EntersTheExtentsByItsLetters(bool multiline, bool inBlock)
        {
            DxfEntity Words() =>
                multiline
                    ? (DxfEntity)
                        new DxfMText
                        {
                            Location = new GeoPoint3(100, 100, 0),
                            TextHeight = 10.0,
                            Contents = "HHH",
                        }
                    : new DxfDBText
                    {
                        Position = new GeoPoint3(100, 100, 0),
                        Height = 10.0,
                        TextString = "HHH",
                    };

            DisplayBox on = Extents("opencad2d.shx", Words(), off: false, inBlock);
            DisplayBox off = Extents("opencad2d.shx", Words(), off: true, inBlock);
            string found =
                $"on {on.MinX} {on.MinY} {on.MaxX} {on.MaxY}, off {off.MinX} {off.MinY} {off.MaxX} {off.MaxY}";

            Assert.True(on.Width > 15.0, found);
            Assert.True(
                Math.Abs(on.MinX - off.MinX) < 0.02
                    && Math.Abs(on.MinY - off.MinY) < 0.02
                    && Math.Abs(on.MaxX - off.MaxX) < 0.02
                    && Math.Abs(on.MaxY - off.MaxY) < 0.02,
                found
            );
        }
    }
}
