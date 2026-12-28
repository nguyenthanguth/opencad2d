using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A block redrawn in a DXF with no TABLES section shows in its picture, as in any other drawing.</summary>
    public sealed class BlockPicturesWithoutTablesTests
    {
        private const string Text =
            "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n0\nENDSEC\n0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n8\n0\n2\nB\n70\n0\n10\n0.0\n20\n0.0\n3\nB\n"
            + "0\nLINE\n8\n0\n10\n0.0\n20\n0.0\n11\n10.0\n21\n0.0\n0\nENDBLK\n8\n0\n0\nENDSEC\n"
            + "0\nSECTION\n2\nENTITIES\n0\nINSERT\n8\n0\n2\nB\n10\n0.0\n20\n0.0\n0\nENDSEC\n0\nEOF\n";

        [Fact]
        public void ABlockEdited_HasANewPicture_InADrawingWithNoTables()
        {
            using var stream = new MemoryStream(Encoding.ASCII.GetBytes(Text));
            CadDocument document = CadDocument.Open(stream, "plain.dxf");
            byte[] before = BlockPictureTests.Pixels(Picture(document));

            var block = (DxfBlockTableRecord)document.Database.BlockTable["B"];
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));

            Assert.False(before.SequenceEqual(BlockPictureTests.Pixels(Picture(document))));
        }

        private static System.Windows.Media.ImageSource Picture(CadDocument document) =>
            new BlockPictures(document.Database, document.Fonts, 72, 48).Draw("B");
    }
}
