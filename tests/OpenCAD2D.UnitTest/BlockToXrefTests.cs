using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BLOCKTOXREF, the Express Tools command: the references of a block made references of an xref.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void BlockToXref_ReplacesTheReferences_PurgesTheBlock_OneUndoStep()
        {
            string folder = Path.Combine(Path.GetTempPath(), "b2x-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "DOOR.dxf");
                var door = new DxfDatabase("AC1027");
                door.ModelSpace.AppendEntity(Line(0, 0, 5, 5));
                door.Save(file);

                CadDocument document = Metric();
                DxfBlockTableRecord block = Block(document, "DOOR", Line(0, 0, 10, 0));
                DxfBlockReference insert = Add(document, new DxfBlockReference(new GeoPoint3(100, 100, 0), block));
                CadCommandSession session = Session(document);

                Run(session, "BLOCKTOXREF", "DOOR", file, Enter);

                Assert.Contains("1 block inserts replaced with xref: " + file, session.History);
                var moved = (DxfBlockReference)document.FindEntity(insert.Handle);
                Assert.Equal("DOOR", moved.BlockTableRecord.Name);
                Assert.True(moved.BlockTableRecord.IsFromExternalReference);
                Assert.False(document.Database.BlockTable.Has("DOOR-OLD1"));
                Assert.Equal("BLOCKTOXREF", document.NextUndo.Name);
                Assert.True(document.Undo());
                moved = (DxfBlockReference)document.FindEntity(insert.Handle);
                Assert.False(moved.BlockTableRecord.IsFromExternalReference);
                Assert.Equal("DOOR", moved.BlockTableRecord.Name);
                Assert.True(document.Redo());
                AssertReopens(document);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void BlockToXref_WithNoFile_Fails_AndEsc()
        {
            CadDocument document = Metric();
            Block(document, "DOOR", Line(0, 0, 10, 0));
            CadCommandSession session = Session(document);

            Run(session, "BLOCKTOXREF", "DOOR", "nowhere.dwg");
            Assert.Contains("Xref operation failed.", session.History);
            Run(session, "BLOCKTOXREF", Esc);
            Assert.False(session.IsRunning);
        }
    }
}
