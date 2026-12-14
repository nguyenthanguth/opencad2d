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
    /// and opened by the window (the request OPENDOCUMENT), a link opened by its file, a static picture and a file packed
    /// refused with their words; and OLERESET, the Reset: a frame put back to its size at 100 percent in one undo step. The tests
    /// write to a folder of their own.
    /// </summary>
    [Collection(OleOpenFolderCollection.Name)]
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

        private static CadCommandSession Opening(CadDocument document, List<string> opened, string failure = null)
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "OPENDOCUMENT")
                {
                    opened.Add((string)e.Payload);
                    e.Handled = true;
                    e.Answer = failure;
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

            string file = Assert.Single(opened);
            Assert.Equal(Path.Combine(_folder, "ole"), Path.GetDirectoryName(file));
            Assert.Matches("^" + frame.Handle + "-[0-9a-f]{8}-[0-9a-f]{8}\\.xlsx$", Path.GetFileName(file));
            Assert.Equal(package, File.ReadAllBytes(file));
            Assert.Contains(
                "Opening " + file + ". What is saved there is put back into the drawing, its picture as it was.",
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

            string file = Directory.GetFiles(Path.Combine(_folder, "ole")).Single();
            Assert.EndsWith(".xlsx", file, StringComparison.Ordinal);
            Assert.Contains(
                "The document of the OLE object " + frame.Handle + " is written to " + file + ".",
                session.History
            );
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

        [Theory]
        [InlineData("..\\..\\pwned")]
        [InlineData("C:\\Windows\\Temp\\x")]
        [InlineData("..\\x")]
        [InlineData("a/b")]
        public void AHandleOfPathParts_NeverTakesTheFileOutOfTheFolder(string handle)
        {
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Xlsx()),
                out DxfOle2Frame frame,
                handle
            );
            var opened = new List<string>();
            CadCommandSession session = Opening(document, opened);

            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            string folder = Path.GetFullPath(Path.Combine(_folder, "ole"));
            string file = Assert.Single(opened);
            Assert.Equal(folder, Path.GetDirectoryName(Path.GetFullPath(file)));
            Assert.Matches("^[0-9a-f]+-[0-9a-f]{8}-[0-9a-f]{8}\\.xlsx$", Path.GetFileName(file));
            Assert.True(File.Exists(file));
            Assert.Empty(Directory.GetFiles(_folder));
            Assert.False(File.Exists(Path.Combine(_folder, "..", "pwned.xlsx")));
        }

        [Fact]
        public void OpeningTheSameDocumentAgain_LeavesTheFileAlone_EvenWhileTheApplicationHoldsIt()
        {
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, Xlsx()), out DxfOle2Frame frame);
            var opened = new List<string>();
            CadCommandSession session = Opening(document, opened);
            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);
            string file = Assert.Single(opened);
            File.SetLastWriteTimeUtc(file, new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));

            // The file is held open allowing only reads, as an application holding it may: a write would be refused.
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);
            }

            Assert.Equal(new[] { file, file }, opened);
            Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), File.GetLastWriteTimeUtc(file));
            Assert.DoesNotContain(session.History, l => l.Contains("cannot be written"));
        }

        [Fact]
        public void AFrameOfALinkToAProgram_IsNotRun_ItsPathIsSaid()
        {
            string program = Path.Combine(_folder, "setup.exe");
            File.WriteAllBytes(program, new byte[] { 0x4D, 0x5A });
            CadDocument document = OleObjects.Drawing(OleObjects.LinkedSheet(program), out DxfOle2Frame frame);
            var opened = new List<string>();
            CadCommandSession session = Opening(document, opened);

            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            Assert.Empty(opened);
            Assert.Contains(session.History, l => l.Contains(program) && l.Contains("is not opened"));
        }

        [Fact]
        public void AFrameOfALinkToATextFile_IsOpened()
        {
            string notes = Path.Combine(_folder, "notes.TXT");
            File.WriteAllText(notes, "x");
            CadDocument document = OleObjects.Drawing(OleObjects.LinkedSheet(notes), out DxfOle2Frame frame);
            var opened = new List<string>();

            Run(Opening(document, opened), "OLEOPEN", new[] { frame.Handle }, Enter);

            Assert.Equal(new[] { notes }, opened);
        }

        [Fact]
        public void WhenTheSystemCannotOpenTheFile_TheCommandSaysSo_NotOpening()
        {
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, Xlsx()), out DxfOle2Frame frame);
            var opened = new List<string>();
            CadCommandSession session = Opening(document, opened, "failed");

            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            string file = Assert.Single(opened);
            Assert.Contains("The file " + file + " could not be opened.", session.History);
            Assert.DoesNotContain(session.History, l => l.StartsWith("Opening ", StringComparison.Ordinal));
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
