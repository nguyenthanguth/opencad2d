using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A solid that the drawing's version cannot be given is left out of what is copied into it, the rest copied; the commands
    /// that copy say so on the command line.
    /// </summary>
    public class LeftOutOfCopyTests : IDisposable
    {
        private const string Said = "3DSOLID 1.";
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "leftout-" + Guid.NewGuid().ToString("N"));

        public LeftOutOfCopyTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private const string Solid =
            "0\n3DSOLID\n5\nA2\n100\nAcDbEntity\n8\n0\n100\nAcDbModelerGeometry\n70\n1\n100\nAcDb3dSolid\n350\n0\n";

        // A drawing of R2000 of a line and a solid with no data of its shape, which is in no other version's form, by itself
        // or in a block placed.
        private string Part(bool inBlock = false)
        {
            string path = Path.Combine(_folder, "part.dxf");
            File.WriteAllText(
                path,
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1015\n0\nENDSEC\n"
                    + (
                        inBlock
                            ? "0\nSECTION\n2\nBLOCKS\n0\nBLOCK\n5\nB1\n100\nAcDbEntity\n8\n0\n100\nAcDbBlockBegin\n2\nB\n70\n0\n"
                                + "10\n0\n20\n0\n30\n0\n3\nB\n1\n\n"
                                + Solid
                                + "0\nENDBLK\n5\nB2\n100\nAcDbEntity\n8\n0\n100\nAcDbBlockEnd\n0\nENDSEC\n"
                            : string.Empty
                    )
                    + "0\nSECTION\n2\nENTITIES\n"
                    + "0\nLINE\n5\nA1\n100\nAcDbEntity\n8\n0\n100\nAcDbLine\n10\n0\n20\n0\n30\n0\n11\n5\n21\n5\n31\n0\n"
                    + (
                        inBlock
                            ? "0\nINSERT\n5\nA3\n100\nAcDbEntity\n8\n0\n100\nAcDbBlockReference\n2\nB\n10\n0\n20\n0\n30\n0\n"
                            : Solid
                    )
                    + "0\nENDSEC\n0\nEOF\n"
            );
            return path;
        }

        private static CadCommandSession Session(DxfDatabase database) =>
            new CadCommandSession(CadDocument.From(database)) { Clipboard = new CadMemoryClipboard() };

        private static List<string> LeftOut(CadCommandSession session) =>
            session.History.Where(line => line.Contains("Left out of the copy")).ToList();

        [Fact]
        public void AFileInserted_SaysTheSolidItLeavesOut_AndPlacesTheRest()
        {
            CadCommandSession session = Session(new DxfDatabase("AC1032"));

            Run(session, "-INSERT", Part(), P(0, 0), Enter, Enter, Enter);

            Assert.EndsWith(Said, Assert.Single(LeftOut(session)));
            Assert.IsType<DxfLine>(Assert.Single(session.Document.Database.BlockTable["part"]));
        }

        [Fact]
        public void AReferenceBound_SaysTheSolidItLeavesOut_AndBindsTheRest()
        {
            var database = new DxfDatabase("AC1032");
            string host = Path.Combine(_folder, "host.dxf");
            database.Save(host);
            var session = new CadCommandSession(CadDocument.Open(host));
            Run(session, "-XREF", "A", Part(), P(0, 0), Enter, Enter, Enter);
            Assert.Empty(LeftOut(session));

            Run(session, "-XREF", "B", "part");

            Assert.EndsWith(Said, Assert.Single(LeftOut(session)));
            DxfBlockTableRecord block = session.Document.Database.BlockTable["part"];
            Assert.False(block.IsFromExternalReference);
            Assert.IsType<DxfLine>(Assert.Single(block));
        }

        [Fact]
        public void ObjectsPastedAsABlock_SayTheSolidLeftOut()
        {
            CadCommandSession from = Session(DxfDatabase.Open(Part()));
            CadCommandSession into = Session(new DxfDatabase("AC1032"));
            into.Clipboard = from.Clipboard;
            Run(from, "COPYBASE", P(0, 0), "ALL", Enter);

            Run(into, "PASTEBLOCK", P(10, 10));

            Assert.EndsWith(Said, Assert.Single(LeftOut(into)));
            Assert.Single(into.Document.Database.ModelSpace.OfType<DxfBlockReference>());
        }

        [Fact]
        public void ASelectionPasted_SaysTheSolidItLeavesOut_AndPastesTheRest()
        {
            CadCommandSession from = Session(DxfDatabase.Open(Part()));
            CadCommandSession into = Session(new DxfDatabase("AC1032"));
            into.Clipboard = from.Clipboard;
            Run(from, "COPYBASE", P(0, 0), "ALL", Enter);

            Run(into, "PASTECLIP", P(10, 10));

            Assert.EndsWith(Said, Assert.Single(LeftOut(into)));
            Assert.IsType<DxfLine>(Assert.Single(into.Document.Database.ModelSpace));
        }

        // A file of objects takes copies of them in a drawing of its own, whose version the solid may not have a form for.
        // Delete erases what the file holds: the solid stays, and so does a reference of a block with such a solid in it.
        [Theory]
        [InlineData(false, "3DSOLID")]
        [InlineData(true, "INSERT")]
        public void ObjectsWrittenToAFile_SayTheSolidLeftOut_AndDeleteKeepsIt(bool inBlock, string kept)
        {
            CadCommandSession session = Session(DxfDatabase.Open(Part(inBlock)));
            DxfDatabase database = session.Document.Database;
            string path = Path.Combine(_folder, "written.dxf");

            session.UiRequested += (sender, e) =>
            {
                var request = (CadWriteBlockRequest)e.Payload;
                request.Objects = database.ModelSpace.Select(o => o.Handle).ToList();
                request.ObjectAction = CadBlockObjectAction.Delete;
                request.FileName = path;
                request.Action = CadDialogAction.Ok;
                e.Handled = true;
            };

            Run(session, "WBLOCK");

            Assert.EndsWith(Said, Assert.Single(LeftOut(session)));
            Assert.Single(DxfDatabase.Open(path).ModelSpace.OfType<DxfLine>());
            DxfEntity left = Assert.Single(database.ModelSpace);
            Assert.Equal(kept, (left as DxfUnknownEntity)?.DxfName ?? "INSERT");
            Assert.Contains(session.History, line => line.Contains("1 object is kept in the drawing"));
        }
    }
}
