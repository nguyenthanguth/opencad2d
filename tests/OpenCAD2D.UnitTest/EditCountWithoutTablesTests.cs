using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The count of a drawing's changes, which its renders, previews and block pictures are kept by, grows with an edit of
    /// every drawing: also of a DXF with no TABLES section, whose model space has no record of its own.
    /// </summary>
    public class EditCountWithoutTablesTests
    {
        private const string Line = "0\nLINE\n8\n0\n10\n0.0\n20\n0.0\n11\n10.0\n21\n0.0\n";

        private const string Entities = "0\nSECTION\n2\nENTITIES\n" + Line + "0\nENDSEC\n0\nEOF\n";

        private const string R12 = "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n" + Entities;

        private const string R2018 = "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n0\nENDSEC\n" + Entities;

        private const string R12Tables =
            "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n70\n1\n"
            + "0\nLAYER\n2\n0\n70\n0\n62\n7\n6\nCONTINUOUS\n0\nENDTAB\n0\nENDSEC\n"
            + Entities;

        [Theory]
        [InlineData(Entities)]
        [InlineData(R2018)]
        [InlineData(R12)]
        [InlineData(R12Tables)]
        [InlineData("0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n")]
        public void TheCountGrows_WithAnEditOfADrawingReadFromText(string text)
        {
            DxfDatabase database;

            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(text)))
            {
                database = DxfDatabase.Open(stream);
            }

            int before = CadDocument.EditCountOf(database);
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));
            int added = CadDocument.EditCountOf(database);

            Assert.True(added > before, before + " then " + added);
        }

        [Theory]
        [InlineData(Entities)]
        [InlineData(R2018)]
        [InlineData(R12)]
        [InlineData(R12Tables)]
        public void TheCountGrows_WithAnEditOfADrawingTheAppOpens(string text)
        {
            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(text)))
            {
                CadDocument document = CadDocument.Open(stream, "plain.dxf");
                int before = document.DisplayEditCount;
                document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));

                Assert.True(document.DisplayEditCount > before, before + " then " + document.DisplayEditCount);
            }
        }
    }
}
