using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A text on a layer turned off in the drawing's extents, as AutoCAD 2021 has EXTMAX: by its letters, as with the layer
    /// on. Measured in accoreconsole: "H " of txt.shx 10 high at (100, 100) on a layer turned off reaches (106.67, 110).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // CadRender sets the canvas's measure, which other tests read as none.
    public sealed class OffLayerTextExtentsTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        /// <summary>Puts the text measure back.</summary>
        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTextInk.CanvasEm = _em;
        }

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

        // A text, a text in a block and an attribute on a layer that is off, a line on one that is on.
        private static CadDocument Hidden(out string text, out string inBlock, out string insert)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord { Name = "Under test", FileName = "opencad2d.shx" }
            );
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Hidden", IsOff = true });
            DxfDBText Words(double y) =>
                new DxfDBText
                {
                    Position = new GeoPoint3(0, y, 0),
                    Height = 10.0,
                    TextString = "HHH",
                    TextStyleName = "Under test",
                    Layer = "Hidden",
                };
            var block = new DxfBlockTableRecord { Name = "Words" };
            database.BlockTable.Add(block);
            DxfDBText held = Words(0);
            block.AppendEntity(held);
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Position = new GeoPoint3(0, 20, 0),
                    Height = 10.0,
                    Tag = "T",
                    Layer = "Hidden",
                }
            );
            DxfDBText own = Words(100);
            database.ModelSpace.AppendEntity(own);
            var placed = new DxfBlockReference(new GeoPoint3(0, 200, 0), block);
            placed.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Position = new GeoPoint3(0, 220, 0),
                    Height = 10.0,
                    Tag = "T",
                    TextString = "HH",
                    TextStyleName = "Under test",
                    Layer = "Hidden",
                }
            );
            database.ModelSpace.AppendEntity(placed);
            CadDocument document = CadDocument.From(database, "text.dxf");
            CadRender.Prepare(document);
            text = own.Handle;
            inBlock = held.Handle;
            insert = placed.Handle;
            return document;
        }

        // (entmod) of the words of a text, an attribute or a text in a block.
        private static void Retype(CadDocument document, string handle, string words) =>
            EditingDrawings.Run(
                EditingDrawings.Session(document),
                $"(progn (setq e (entget (handent \"{handle}\"))) (entmod (subst (cons 1 \"{words}\") (assoc 1 e) e)))"
            );

        // The extents as they stand, which are those of the drawing drawn again from nothing, and wider than before.
        private static double Grown(CadDocument document, double before)
        {
            DisplayBox kept = CadZoom.ObjectsExtents(document, document.ModelSpace);
            document.Regen();
            DisplayBox fresh = CadZoom.ObjectsExtents(document, document.ModelSpace);
            Assert.Equal(fresh.MaxX, kept.MaxX, 6);
            Assert.Equal(fresh.MaxY, kept.MaxY, 6);
            Assert.True(kept.MaxX > before + 5.0, $"{kept.MaxX} after {before}");
            return kept.MaxX;
        }

        [Fact]
        public void TheBoxKeptOfAHiddenTextFollowsEveryChangeOfWhatDrawsIt_AndOutlivesAnyOther()
        {
            CadDocument document = Hidden(out string text, out string inBlock, out string insert);
            double right = CadZoom.ObjectsExtents(document, document.ModelSpace).MaxX;

            document.ApplyEdit("T", null, s =>
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, -5, 0), new GeoPoint3(1, -5, 0)))
            );
            Assert.True(document.TryGetOffTextExtents(text, out _), "an edit elsewhere lets the box go");

            Retype(document, text, "HHHHHH");
            right = Grown(document, right);

            CadZoom.ObjectsExtents(document, document.ModelSpace);
            string attribute = ((DxfBlockReference)document.FindEntity(insert)).AttributeCollection[0].Handle;
            Retype(document, attribute, "HHHHHHHHHH");
            Assert.Equal(
                "HHHHHHHHHH",
                ((DxfBlockReference)document.FindEntity(insert)).AttributeCollection[0].TextString
            );
            right = Grown(document, right);

            // The text in the block definition, then an undo of it.
            CadZoom.ObjectsExtents(document, document.ModelSpace);
            Retype(document, inBlock, "HHHHHHHHHHHHHH");
            Assert.Equal(
                "HHHHHHHHHHHHHH",
                document
                    .Database.BlockTable["Words"]
                    .OfType<DxfDBText>()
                    .First(t => !(t is DxfAttributeDefinition))
                    .TextString
            );
            double wider = Grown(document, right);
            CadZoom.ObjectsExtents(document, document.ModelSpace);
            EditingDrawings.Run(EditingDrawings.Session(document), "U");
            Assert.Equal(right, CadZoom.ObjectsExtents(document, document.ModelSpace).MaxX, 6);
            Assert.True(wider > right);

            CadZoom.ObjectsExtents(document, document.ModelSpace);
            CadCommandSession session = EditingDrawings.Session(document);
            EditingDrawings.Run(session, "-STYLE", "Under test", "", "0", "3", "0", "N", "N", "N");
            Assert.False(session.IsRunning);
            Assert.False(document.TryGetOffTextExtents(text, out _), "a style changed lets every box go");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnAttributeOrAConstantDefinitionOnALayerTurnedOff_EntersTheExtentsByItsWords(bool constant)
        {
            DisplayBox Box(bool off)
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S", FileName = "opencad2d.shx" });
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "Hidden", IsOff = off });
                var block = new DxfBlockTableRecord { Name = "B" };
                database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
                var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);

                if (constant)
                {
                    block.AppendEntity(
                        new DxfAttributeDefinition
                        {
                            Position = new GeoPoint3(0, 30, 0),
                            Height = 10.0,
                            Tag = "WWWWWWWWWWWW",
                            TextString = "HHH",
                            Constant = true,
                            TextStyleName = "S",
                            Layer = "Hidden",
                        }
                    );
                }
                else
                {
                    insert.AttributeCollection.AppendAttribute(
                        new DxfAttributeReference
                        {
                            Position = new GeoPoint3(0, 30, 0),
                            Height = 10.0,
                            Tag = "T",
                            TextString = "HHH",
                            TextStyleName = "S",
                            Layer = "Hidden",
                        }
                    );
                }

                database.ModelSpace.AppendEntity(insert);
                CadDocument document = CadDocument.From(database, "a.dxf");
                CadRender.Prepare(document);
                return CadZoom.ObjectsExtents(document, document.ModelSpace);
            }

            DisplayBox on = Box(off: false);
            DisplayBox hidden = Box(off: true);

            Assert.True(on.MaxY > 39.0, "on reaches " + on.MaxY);
            Assert.Equal(on.MaxX, hidden.MaxX, 2);
            Assert.Equal(on.MaxY, hidden.MaxY, 2);
        }

        [Fact]
        public void AMultileaderOnALayerTurnedOff_EntersTheExtentsByItsWords()
        {
            DisplayBox Box(bool off)
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "Hidden", IsOff = off });
                CadDocument document = CadDocument.From(database, "m.dxf");
                CadCommandSession session = EditingDrawings.Session(document);
                EditingDrawings.Run(session, "MLEADER", "0,0", "30,30", "A NOTE OF WORDS", EditingDrawings.Enter);
                string handle = document.ModelSpace.Block.OfType<DxfMLeader>().Single().Handle;
                EditingDrawings.Run(
                    session,
                    $"(entmod (subst (cons 8 \"Hidden\") '(8 . \"0\") (entget (handent \"{handle}\"))))"
                );
                document.Regen();
                return CadZoom.ObjectsExtents(document, document.ModelSpace);
            }

            DisplayBox on = Box(off: false);
            DisplayBox hidden = Box(off: true);

            Assert.Equal(on.MaxX, hidden.MaxX, 1);
            Assert.Equal(on.MaxY, hidden.MaxY, 1);
        }
    }
}
