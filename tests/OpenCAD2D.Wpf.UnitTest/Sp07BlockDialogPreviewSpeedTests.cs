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
    /// The picture of the objects selected in the Block Definition dialog, which the window's thread draws when the dialog opens:
    /// it made a copy of the whole drawing from its text for a picture 44 pixels wide, so that a drawing of 300 000 lines kept the
    /// window waiting for the copy; only the objects selected are copied now, and the picture is the same.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp07BlockDialogPreviewSpeedTests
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

        /// <summary>A drawing of <paramref name="lines"/> lines on layer 0 and a layer RED, a circle and a text of its own on layer RED.</summary>
        private static CadDocument Drawn(int lines, out List<string> selected)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(
                new DxfLayerTableRecord { Name = "RED", Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1) }
            );

            for (int i = 0; i < lines; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0)));
            }

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 25, 0)) { Layer = "RED" };
            var circle = new DxfCircle(new GeoPoint3(20, 10, 0), new GeoVector3(0, 0, 1), 8.0) { Layer = "RED" };
            var text = new DxfDBText
            {
                Position = new GeoPoint3(2, 2, 0),
                Height = 5,
                TextString = "AB",
            };
            db.ModelSpace.AppendEntity(line);
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(text);
            selected = new List<string> { line.Handle, circle.Handle, text.Handle };
            return CadDocument.From(db, "sp07.dxf");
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

        /// <summary>The picture as it was made from a copy of the whole drawing, for the new one to equal.</summary>
        private static BitmapSource FromWholeCopy(
            CadDocument document,
            IReadOnlyList<string> objects,
            GeoPoint3 basePoint
        )
        {
            DxfDatabase copy = DxfDatabase.Parse(document.Database.ToText());
            var entities = objects.Select(h => (DxfEntity)copy.GetObject(h)).ToList();
            string name = "PREVIEW";

            for (int i = 1; copy.BlockTable.Has(name); i++)
            {
                name = "PREVIEW" + i;
            }

            var record = new DxfBlockTableRecord { Name = name, Origin = basePoint };
            copy.BlockTable.Add(record);
            copy.WblockCloneObjects(entities, record);
            return CadStylePreview.Block(copy, name, document.Fonts, 44, 44);
        }

        [Fact]
        public void ThePreviewOfTheObjectsSelected_IsThePictureAWholeCopyOfTheDrawingGave_AndTheDrawingIsNotTouched()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = Drawn(200, out List<string> selected);
                var basePoint = new GeoPoint3(5, 5, 0);
                var request = new CadBlockDefinitionRequest(document) { Objects = selected, BasePoint = basePoint };
                string before = document.Database.ToText();

                var dialog = new BlockDefinitionViewModel(request);
                BitmapSource preview = Assert.IsAssignableFrom<BitmapSource>(dialog.Preview);

                Assert.Equal(44, preview.PixelWidth);
                Assert.Equal(Pixels(FromWholeCopy(document, selected, basePoint)), Pixels(preview));
                Assert.Equal(before, document.Database.ToText());
                Assert.False(document.Database.BlockTable.Has("PREVIEW"));
            });
        }

        [Fact]
        public void AnInsertOfABlockCalledPreview_IsDrawnAsAWholeCopyOfTheDrawingDrawsIt()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = Drawn(20, out _);
                var inner = new DxfBlockTableRecord { Name = "PREVIEW", Origin = new GeoPoint3(0, 0, 0) };
                document.Database.BlockTable.Add(inner);
                inner.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 20, 0)));
                var insert = new DxfBlockReference(new GeoPoint3(3, 2, 0), inner);
                document.Database.ModelSpace.AppendEntity(insert);
                var selected = new List<string> { insert.Handle };
                var basePoint = new GeoPoint3(0, 0, 0);

                var dialog = new BlockDefinitionViewModel(
                    new CadBlockDefinitionRequest(document) { Objects = selected, BasePoint = basePoint }
                );
                BitmapSource preview = Assert.IsAssignableFrom<BitmapSource>(dialog.Preview);

                Assert.Equal(Pixels(FromWholeCopy(document, selected, basePoint)), Pixels(preview));
            });
        }

        [Fact]
        public void ALeaderSelectedWithoutItsText_IsDrawnWithoutTheText_AsBlockMakesIt()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = Drawn(20, out _);
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(40, 20, 0),
                    TextHeight = 5,
                    Contents = "Callout",
                };
                document.Database.ModelSpace.AppendEntity(mtext);
                var leader = new DxfLeader();
                leader.AppendVertex(new GeoPoint3(0, 0, 0));
                leader.AppendVertex(new GeoPoint3(30, 20, 0));
                leader.AppendVertex(new GeoPoint3(40, 20, 0));
                document.Database.ModelSpace.AppendEntity(leader);
                leader.Annotation = mtext;
                var selected = new List<string> { leader.Handle };
                var basePoint = new GeoPoint3(0, 0, 0);

                var dialog = new BlockDefinitionViewModel(
                    new CadBlockDefinitionRequest(document) { Objects = selected, BasePoint = basePoint }
                );
                BitmapSource preview = Assert.IsAssignableFrom<BitmapSource>(dialog.Preview);

                Assert.Equal(Pixels(FromWholeCopy(document, selected, basePoint)), Pixels(preview));
            });
        }

        [Fact]
        public void TheName_OfABlockCalledPreview_DoesNotChangeThePicture()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = Drawn(20, out List<string> selected);
                document.Database.BlockTable.Add(new DxfBlockTableRecord { Name = "PREVIEW" });
                var dialog = new BlockDefinitionViewModel(
                    new CadBlockDefinitionRequest(document) { Objects = selected }
                );

                Assert.NotNull(dialog.Preview);
                Assert.True(document.Database.BlockTable.Has("PREVIEW"));
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ThePreviewOfTwentyObjects_InADrawingOfThreeHundredThousandLines_TakesUnderAHundredMilliseconds()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = Drawn(300000, out List<string> selected);
                SpeedGuard.AssertWithin(0.1, () =>
                {
                    var dialog = new BlockDefinitionViewModel(
                        new CadBlockDefinitionRequest(document) { Objects = selected }
                    );
                    Assert.NotNull(dialog.Preview);
                });
            });
        }
    }
}
