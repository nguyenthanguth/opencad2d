using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OLEOPEN, the Open of the OLE menu: the document of an embedded object written to a folder of the system's temporary one
    /// and opened by the window (the request OPENINVIEWER), a link opened by its file, a static picture and a file packed
    /// refused with their words; and OLERESET, the Reset: a frame put back to its size at 100 percent in one undo step. The tests
    /// write to a folder of their own.
    /// </summary>
    public class OleOpenAndResetTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "oleopen-" + Guid.NewGuid().ToString("N")
        );

        public OleOpenAndResetTests()
        {
            Directory.CreateDirectory(_folder);
            CadOleFrames.OpenFolder = Path.Combine(_folder, "ole");
        }

        public void Dispose()
        {
            CadOleFrames.OpenFolder = null;

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private static CadCommandSession Opening(CadDocument document, List<string> opened)
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "OPENINVIEWER")
                {
                    opened.Add((string)e.Payload);
                    e.Handled = true;
                }
            };
            return session;
        }

        private static byte[] Xlsx() =>
            Encoding.ASCII.GetBytes("PK\u0003\u0004 the bytes of the sheet, as the drawing holds them");

        [Fact]
        public void AnEmbeddedExcelSheet_HasItsPackageWrittenToTheFolder_AndTheWindowIsAskedToOpenIt()
        {
            byte[] package = Xlsx();
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, package), out DxfOle2Frame frame);
            var opened = new List<string>();
            CadCommandSession session = Opening(document, opened);

            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            string file = Path.Combine(_folder, "ole", frame.Handle + ".xlsx");
            Assert.Equal(new[] { file }, opened);
            Assert.Equal(package, File.ReadAllBytes(file));
            Assert.Contains(
                "Opening " + file + ". Changes made there are not brought back into the drawing.",
                session.History
            );
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void WithNoWindowToOpenIt_TheCommandSaysWhereTheDocumentIs()
        {
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, Xlsx()), out DxfOle2Frame frame);
            CadCommandSession session = Session(document);

            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            string file = Path.Combine(_folder, "ole", frame.Handle + ".xlsx");
            Assert.Contains(
                "The document of the OLE object " + frame.Handle + " is written to " + file + ".",
                session.History
            );
            Assert.True(File.Exists(file));
        }

        [Fact]
        public void AFrameOfALink_OpensTheFileItNames_AndSaysWhenItIsNotThere()
        {
            string target = Path.Combine(_folder, "cost.xlsx");
            File.WriteAllBytes(target, Xlsx());
            CadDocument document = OleObjects.Drawing(OleObjects.LinkedSheet(target), out DxfOle2Frame frame);
            var opened = new List<string>();
            CadCommandSession session = Opening(document, opened);

            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            Assert.Equal(new[] { target }, opened);
            Assert.Contains("Opening " + target + ".", session.History);
            Assert.False(Directory.Exists(Path.Combine(_folder, "ole")));

            File.Delete(target);
            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            Assert.Single(opened);
            Assert.Contains("The linked file " + target + " was not found.", session.History);
        }

        [Fact]
        public void AStaticPicture_AndAFilePacked_HaveNoDocumentToOpen()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame picture);
            var opened = new List<string>();
            CadCommandSession session = Opening(document, opened);

            Run(session, "OLEOPEN", new[] { picture.Handle }, Enter);

            Assert.Contains("A static picture has no application to open it.", session.History);

            byte[] packed = OleObjects.Compound(
                new Guid("0003000C-0000-0000-C000-000000000046"),
                OleObjects.Stream("\u0001Ole", OleObjects.OleStream()),
                OleObjects.Stream("\u0001CompObj", OleObjects.CompObj("OLE Package")),
                OleObjects.Stream("\u0001Ole10Native", new byte[40])
            );
            CadDocument other = OleObjects.Drawing(packed, out DxfOle2Frame package);
            CadCommandSession second = Opening(other, opened);
            Run(second, "OLEOPEN", new[] { package.Handle }, Enter);

            Assert.Contains(
                "The document of the OLE Package object cannot be taken out: it is not a document of Excel, Word or PowerPoint.",
                second.History
            );
            Assert.Empty(opened);
        }

        [Fact]
        public void WithNoOleFrameSelected_BothCommandsSaySo()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out _);
            CadCommandSession session = Session(document);

            Run(session, "OLEOPEN", Enter);
            Assert.Contains("No OLE object was selected.", session.History);

            Run(session, "OLERESET", Enter);
            Assert.Equal(2, session.History.Count(l => l == "No OLE object was selected."));
        }

        [Fact]
        public void OleReset_PutsAFrameBackToItsSizeAt100Percent_InOneUndoStep()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            CadCommandSession session = Session(document);
            Assert.Equal(40.0, frame.WcsWidth, 6);

            Run(session, "OLERESET", new[] { frame.Handle }, Enter);

            // The picture of 4 by 2 pixels at 96 dots an inch, 1.0582 by 0.5291 millimetres, its upper left corner kept.
            Assert.Equal(4 * 1000.0 / 3780.0, frame.WcsWidth, 6);
            Assert.Equal(2 * 1000.0 / 3780.0, frame.WcsHeight, 6);
            Assert.Equal(10.0, frame.Position3d.UpperLeft.X, 6);
            Assert.Equal(40.0, frame.Position3d.UpperLeft.Y, 6);
            Assert.Equal(100.0, frame.ScaleWidth, 6);
            Assert.Equal(100.0, frame.ScaleHeight, 6);
            Assert.Contains("1 OLE object reset.", session.History);
            Assert.Equal("OLERESET", document.NextUndo.Name);

            // Undo reads the drawing again: the frame is a new object.
            Assert.True(document.Undo());
            var back = (DxfOle2Frame)document.FindEntity(frame.Handle);
            Assert.Equal(40.0, back.WcsWidth, 6);
            Assert.Equal(20.0, back.WcsHeight, 6);
        }

        [Fact]
        public void OleReset_TakesTheOleFramesAmongTheObjectsSelectedFirst_AndCountsThem()
        {
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, Xlsx()), out DxfOle2Frame frame);
            var picture = new DxfOle2Frame(OleFrameDisplayTests.RedAndBlueBitmap());
            document.Database.ModelSpace.AppendEntity(picture);
            picture.WcsWidth = 12.0;
            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { frame.Handle, picture.Handle });

            Run(session, "OLERESET");

            Assert.Equal(4 * 1000.0 / 3780.0, picture.WcsWidth, 6);
            Assert.Contains("2 OLE objects reset.", session.History);
        }
    }
}
