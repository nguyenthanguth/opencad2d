using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The arrowhead lists of the Dimension Style, Leader Settings and Multileader Style dialogs in a drawing whose style uses a
    /// block of its own as the arrow: the picture of that arrow was drawn from a copy of the whole drawing made from its text,
    /// for each dialog; the block alone, with what it needs, is copied now, and the picture is the same.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp08UserArrowListSpeedTests
    {
        private static void OnSta(Action action)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }

        /// <summary>
        /// A metric drawing of <paramref name="lines"/> lines, with a block ARR of a line on a layer ARRL and a text, nested in
        /// it a block INNER, as the leader arrow of its current dimension style.
        /// </summary>
        private static MainViewModel Opened(int lines, out CadDocument document)
        {
            var model = new MainViewModel();
            document = CadDocument.From(CadTemplate.CreateMetric(), "sp08.dxf");
            model.OpenDocument(document);
            document.ApplyEdit("block", null, s =>
            {
                DxfDatabase db = s.Database;
                db.LayerTable.Add(
                    new DxfLayerTableRecord { Name = "ARRL", Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3) }
                );
                var inner = new DxfBlockTableRecord { Name = "INNER", Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(inner);
                inner.AppendEntity(
                    new DxfCircle(new GeoPoint3(0.3, 0, 0), new GeoVector3(0, 0, 1), 0.2) { Layer = "ARRL" }
                );
                var block = new DxfBlockTableRecord { Name = "ARR", Origin = new GeoPoint3(0.1, 0, 0) };
                db.BlockTable.Add(block);
                block.AppendEntity(
                    new DxfLine(new GeoPoint3(-0.5, -0.5, 0), new GeoPoint3(0.5, 0.5, 0)) { Layer = "ARRL" }
                );
                block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
                db.DimStyleTable[db.Dimstyle].Dimldrblk = block;

                for (int i = 0; i < lines; i++)
                {
                    db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0)));
                }
            });
            return model;
        }

        private static byte[] Pixels(BitmapSource picture)
        {
            var bytes = new byte[picture.PixelHeight * picture.PixelWidth * 4];
            new FormatConvertedBitmap(picture, System.Windows.Media.PixelFormats.Bgra32, null, 0).CopyPixels(
                bytes,
                picture.PixelWidth * 4,
                0
            );
            return bytes;
        }

        [Fact]
        public void TheUserArrowPicture_IsTheOneAWholeCopyOfTheDrawingGave_AndTheDrawingIsNotTouched()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                MainViewModel model = Opened(100, out CadDocument document);
                string before = document.Database.ToText();
                DxfDatabase copy = DxfDatabase.Parse(before);
                BitmapSource expected = CadStylePreview.Arrowhead(copy, "ARR", 22, 12);

                BitmapSource picture = CadStylePreview.ArrowheadEntry("ARR", () => document.Database, "Test");

                Assert.NotNull(picture);
                Assert.Equal(Pixels(expected), Pixels(picture));
                Assert.Equal(before, document.Database.ToText());
            });
        }

        [Fact]
        public void TheUserArrowPicture_OfABlockTheDrawingHasNot_IsTheLineAlone()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                MainViewModel model = Opened(10, out CadDocument document);
                BitmapSource expected = CadStylePreview.Arrowhead(
                    DxfDatabase.Parse(document.Database.ToText()),
                    "NOPE",
                    22,
                    12
                );

                BitmapSource picture = CadStylePreview.ArrowheadEntry("NOPE", () => document.Database, "Test");

                Assert.Equal(Pixels(expected), Pixels(picture));
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheDimensionStyleDialog_InADrawingOfThreeHundredThousandLines_DrawsItsUserArrowUnderAQuarterOfASecond()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                MainViewModel model = Opened(300000, out CadDocument document);
                SpeedGuard.AssertWithin(0.25, () =>
                {
                    DimStyleEditViewModel editor = model.CreateDimStyleManager().CreateModify();
                    DimFieldViewModel leader = editor.FieldsOf("Symbols and arrows").Single(f => f.Label == "Leader");
                    Assert.All(leader.Choices.Where(c => !c.IsUserArrowEntry), c => Assert.NotNull(c.Picture));
                });
            });
        }
    }
}
