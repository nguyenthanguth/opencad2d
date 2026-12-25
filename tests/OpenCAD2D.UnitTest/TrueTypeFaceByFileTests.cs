using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A text style that names a font file is drawn by that file: seguisb.ttf, Segoe UI Semibold, was drawn by Segoe UI
    /// Regular, its family's face of the style's weight, because the file is bolder than the style asks. A file is restyled
    /// only where bold or italic is asked and the file is not.
    /// </summary>
    public class TrueTypeFaceByFileTests
    {
        [InstalledFontTheory("Segoe UI", "Arial")]
        [InlineData("seguisb.ttf", false, false, 600, false)]
        [InlineData("arialbd.ttf", false, false, 700, false)]
        [InlineData("ariali.ttf", false, false, 400, true)]
        [InlineData("arial.ttf", true, false, 700, false)]
        [InlineData("arial.ttf", false, true, 400, true)]
        [InlineData("arial.ttf", false, false, 400, false)]
        public void AFileNamed_IsDrawnAsItIs_UnlessALookIsAskedItHasNot(
            string file,
            bool bold,
            bool italic,
            int weight,
            bool slanted
        )
        {
            SKTypeface face = SkiaCanvasRenderer.DrawnFace(file, "Arial", bold, italic);

            Assert.Equal(weight, face.FontWeight);
            Assert.Equal(slanted, face.IsItalic);
        }
    }
}
