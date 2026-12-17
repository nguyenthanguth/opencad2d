using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The picture an OLE frame is drawn as is read out of its binary once for each frame: the binary of 910 sheets of Excel is
    /// 800 MB of text, and the first display took 4.9 s with the text decoded twice, once for the picture of a static object and
    /// again for the presentation of an embedded one (3.5 s with it decoded once). The picture drawn of each kind of object is
    /// the bytes the two readings of the frame give, and the time of drawing 300 frames of 120 kilobytes (0.22 to 0.27 s, where
    /// reading each twice took 0.35 to 0.37 s).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class OlePictureOnePassTests
    {
        /// <summary>What the frame is drawn as before the single pass: the picture of a static object, where it has none the presentation.</summary>
        private static byte[] Expected(DxfOle2Frame frame)
        {
            return frame.GetPictureData(out _) ?? frame.GetPresentationData(out _);
        }

        private static void IsDrawnAsTheTwoReadingsGive(CadDocument document, CadSpace space, DxfOle2Frame frame)
        {
            byte[] expected = Expected(frame);
            List<DisplayImage2> images = document
                .GetDisplay(space)
                .Items.OfType<DisplayImage2>()
                .Where(i => i.Handle == frame.Handle)
                .ToList();

            if (expected == null)
            {
                Assert.Empty(images);
                return;
            }

            DisplayImage2 image = Assert.Single(images);
            Assert.Equal(expected, image.Picture);
            Assert.NotEmpty(image.PictureKey);
        }

        [Fact]
        public void EveryKindOfObject_IsDrawnAsTheBytesThePictureAndThePresentationGive()
        {
            byte[] wmf = OleObjects.RectangleMetafile(255, 0, 0);
            byte[] emf = OleObjects.RectangleEnhancedMetafile(0, 0, 255);
            byte[][] compounds =
            {
                OleObjects.StaticMetafileObject(wmf),
                OleObjects.StaticEnhancedMetafileObject(emf),
                OleObjects.ExcelSheet(OleObjects.Presentation(wmf, 16193, 503)),
                OleObjects.ExcelSheet(OleObjects.Presentation(emf, 7937, 5291)),
                OleObjects.ExcelSheet(null),
            };

            foreach (byte[] compound in compounds)
            {
                CadDocument document = OleObjects.Drawing(compound, out DxfOle2Frame frame);
                IsDrawnAsTheTwoReadingsGive(document, document.ModelSpace, frame);
            }

            CadDocument bitmap = OleFrameDisplayTests.Drawing(out DxfOle2Frame dib);
            IsDrawnAsTheTwoReadingsGive(bitmap, bitmap.ModelSpace, dib);
            Assert.NotNull(Expected(dib));
        }

        [Fact]
        public void AFrameInALayout_IsDrawnAsTheBytesThePictureGives()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out _, null, true);
            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            DxfOle2Frame inLayout = All<DxfOle2Frame>(plan).Single();

            IsDrawnAsTheTwoReadingsGive(document, plan, inLayout);
            Assert.NotNull(Expected(inLayout));
        }
    }
}
