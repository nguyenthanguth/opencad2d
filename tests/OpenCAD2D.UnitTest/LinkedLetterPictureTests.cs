using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Letters a face lacks, taken from another font: the same in the pictures, the outlines and the words' box.</summary>
    [Collection(ViewerSpeedCollection.Name)] // CadRender sets the canvas's measure, which other tests read as none.
    public class LinkedLetterPictureTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;
        private readonly Func<string, bool, bool, int, string> _fallback = CadTrueTypeFonts.FallbackFamily;
        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTrueTypeFonts.FallbackFamily = _fallback;
            CadTextInk.CanvasEm = _em;
        }

        private static CadDocument Text(string font, string words, double height, double x)
        {
            var database = new DxfDatabase("AC1032");
            database.TextStyleTable["Standard"].FileName = font;
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = words,
                    Height = height,
                    Position = new GeoPoint3(x, 0, 0),
                }
            );
            return CadDocument.From(database, "linked.dxf");
        }

        // AutoCAD 2021's textbox of "%%c%%c%%c40" 100 high in tahoma.ttf ends at 350.91 (probe l2/ac/f6). SVG, EPS and WMF are
        // written from this picture.
        [Fact]
        public void TheDiameterSignOfTahomaInAVectorPictureIsTheLinkedFonts()
        {
            CadDocument document = Text("tahoma.ttf", "%%c%%c%%c40", 10.0, 100.0);
            CadRender.Prepare(document);

            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);

            Assert.DoesNotContain(picture.Items, item => item is CadVectorText);
            double right = picture
                .Items.OfType<CadVectorFill>()
                .SelectMany(fill => fill.Rings)
                .Max(ring => ring.Where((value, i) => i % 2 == 0).Max());
            Assert.InRange(right, 135.0, 135.2);
        }

        // The words' box, by the canvas's measure, of "%%c", a Chinese letter and "A" 100 high in segoeui.ttf ends at
        // 304.74. AutoCAD 2021's ends at 311.86 (probe c14/ac/fb): the library does not take that letter from a linked font.
        [Fact]
        public void TheOutlinesOfAChineseLetterEndWhereTheCanvasDrawsThem()
        {
            CadDocument document = Text("segoeui.ttf", "%%c\u8BF4A", 100.0, 0.0);
            CadRender.Prepare(document);
            document.Regen();
            DisplayText2 words = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().First();

            double right = CadTextOutlines.Contours(words).Max(ring => ring.Where((value, i) => i % 2 == 0).Max());

            Assert.InRange(right, 304.2, 305.3);
        }
    }
}
