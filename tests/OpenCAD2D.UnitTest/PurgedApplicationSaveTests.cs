using System.IO;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A save registers an application that extended data names and the table of applications lacks, as AutoCAD's AUDIT does:
    /// one whose data were erased and whose record was purged is named by nothing, and does not come back.
    /// </summary>
    public class PurgedApplicationSaveTests
    {
        [Fact]
        public void AnApplicationErasedAndPurged_IsNotInTheDxfSaved_AndUndoBringsItBack()
        {
            var database = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            database.ModelSpace.AppendEntity(line);
            line.XData = new[] { new DxfTypedValue(1001, "FOO"), new DxfTypedValue(1000, "v") };
            CadDocument document = CadDocument.Open(
                new MemoryStream(Encoding.UTF8.GetBytes(database.ToText())),
                "foo.dxf"
            );
            Assert.True(Lists(document));

            Run(Session(document), "ERASE", "ALL", Enter, Enter);
            Run(Session(document), "-PURGE", "R", "*", "N");

            Assert.Empty(document.Database.ModelSpace);
            Assert.False(Lists(document));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(Lists(document));
            Assert.Single(document.Database.ModelSpace);
        }

        // Whether the DXF saved of the drawing has a record of FOO in its table of applications.
        private static bool Lists(CadDocument document)
        {
            var saved = new MemoryStream();
            document.Database.Save(saved);
            string text = Encoding.UTF8.GetString(saved.ToArray()).Replace("\r\n", "\n");
            return text.Contains("AcDbRegAppTableRecord\n  2\nFOO\n");
        }
    }
}
