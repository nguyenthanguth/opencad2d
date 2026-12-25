using System;
using System.IO;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <content>Forms one inside another and clips that cross themselves, as AutoCAD 2021's -PDFIMPORT takes them.</content>
    public sealed partial class PdfImportTests
    {
        [Fact]
        public void ThirtyFormsOneInAnother_AreAllDrawn()
        {
            var file = new PdfTestFile();
            string inner = null;

            for (int i = 29; i >= 0; i--)
            {
                string content = FormattableString.Invariant($"10 {10 + i * 5} m 100 {10 + i * 5} l S");
                string entries = "/Type /XObject /Subtype /Form /BBox [0 0 288 216]";

                if (inner != null)
                {
                    content += " /A Do";
                    entries += " /Resources << /XObject << /A " + inner + " 0 R >> >>";
                }

                inner = file.AddStream(entries, Encoding.ASCII.GetBytes(content), true).ToString();
            }

            file.Page("/A Do", "/XObject << /A " + inner + " 0 R >>", out int root, "[0 0 288 216]");
            string path = Path.Combine(_folder, "nest.pdf");
            File.WriteAllBytes(path, file.Build(root));
            CadDocument document = Host();
            Import(document, path);
            Assert.Equal(30, Made<DxfPolyline>(document).Count);
        }

        // AutoCAD 2021 (accoreconsole): a pentagram and a bow tie as clips cut nothing, the line comes whole.
        [Theory]
        [InlineData("144 208 m 100 70 l 218 155 l 70 155 l 188 70 l h")]
        [InlineData("20 20 m 200 180 l 200 20 l 20 180 l h")]
        public void AClipThatCrossesItself_CutsNothing(string clip)
        {
            CadDocument document = Host();
            Import(document, Pdf("q " + clip + " W n 0 120 m 250 120 l S Q"));
            DxfPolyline line = Assert.Single(Made<DxfPolyline>(document));
            At(0, 120, Vertices(line)[0]);
            At(250, 120, Vertices(line)[1]);
        }

        [Fact]
        public void ATriangleClip_StillCuts()
        {
            CadDocument document = Host();
            Import(document, Pdf("q 100 100 m 200 100 l 150 200 l h W n 0 150 m 250 150 l S Q"));
            DxfPolyline line = Assert.Single(Made<DxfPolyline>(document));
            Assert.Equal(2, line.NumberOfVertices);
            At(125, 150, line.GetPoint2dAt(Vertices(line)[0].X < Vertices(line)[1].X ? 0 : 1));
        }
    }
}
