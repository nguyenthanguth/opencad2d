using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;
using OleObjects = OpenCAD2D.UnitTest.OleObjects;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The picture of OleObjects' frames, which the Core suite's helper takes from its display tests: here a bitmap of one pixel.</summary>
    internal static class OleFrameDisplayTests
    {
        internal static byte[] RedAndBlueBitmap() =>
            new byte[]
            {
                0x42,
                0x4D,
                58,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                54,
                0,
                0,
                0,
                40,
                0,
                0,
                0,
                1,
                0,
                0,
                0,
                1,
                0,
                0,
                0,
                1,
                0,
                24,
                0,
                0,
                0,
                0,
                0,
                4,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                255,
                0,
                0,
                0,
            };
    }
}

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the window does with the workbook an application saved of an embedded object OLEOPEN opened: the change is put into the
    /// drawing on the window's thread (<see cref="MainViewModel.ApplyOleChanges"/>), said on the command line, one undo step; a
    /// command running holds it, and closing the drawing deletes the file. The files are written to a folder of the test's own.
    /// </summary>
    public class OleWriteBackWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public OleWriteBackWindowTests()
        {
            CadOleFrames.OpenFolder = Path.Combine(_folder.FullPath, "ole");
            CadOleWatch.PollMilliseconds = 20;
        }

        public void Dispose()
        {
            CadOleFrames.OpenFolder = null;
            CadOleWatch.PollMilliseconds = 500;
            _folder.Dispose();
        }

        private static byte[] Package(int length, byte seed)
        {
            var bytes = new byte[length];
            bytes[0] = (byte)'P';
            bytes[1] = (byte)'K';

            for (int i = 2; i < length; i++)
            {
                bytes[i] = (byte)(seed + i * 7);
            }

            return bytes;
        }

        private static bool WaitFor(Func<bool> condition)
        {
            // The watcher's timer runs on the thread pool, which a loaded run holds busy: a minute, not ten seconds.
            DateTime end = DateTime.UtcNow.AddSeconds(60);

            while (!condition())
            {
                if (DateTime.UtcNow > end)
                {
                    return false;
                }

                Thread.Sleep(10);
            }

            return true;
        }

        /// <summary>A window with a drawing of one Excel sheet opened, OLEOPEN run on it, the file the system was asked to open given back.</summary>
        private MainViewModel Opened(byte[] package, out string handle, out string file)
        {
            CadDocument made = OleObjects.Drawing(OleObjects.ExcelSheet(null, package), out DxfOle2Frame frame);
            handle = frame.Handle;
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("sheet.dxf", made.Database)));
            string opened = null;
            model.OpenLink = address =>
            {
                opened = address;
                return true;
            };
            model.Document.Selection.Set(new[] { handle });
            model.Execute("OLEOPEN");
            Assert.NotNull(opened);
            file = opened;
            return model;
        }

        [Fact]
        public void AWorkbookSavedByTheApplication_IsPutInOnTheWindowsThread_AndSaidOnTheCommandLine()
        {
            byte[] edited = Package(7000, 3);
            MainViewModel model = Opened(Package(5000, 1), out string handle, out string file);
            CadDocument document = model.Document;
            Assert.Equal(1, document.OleWatch.Count);

            File.WriteAllBytes(file + ".tmp", edited);
            File.Delete(file);
            File.Move(file + ".tmp", file);

            Assert.True(WaitFor(() => document.OleWatch.HasPending));
            model.ApplyOleChanges(document);

            Assert.Equal(edited, ((DxfOle2Frame)document.FindEntity(handle)).GetEmbeddedDocument(out _));
            Assert.Contains(
                "The OLE object " + handle + " was updated from " + Path.GetFileName(file) + ".",
                model.History
            );
            Assert.Equal("OLEOPEN", document.NextUndo.Name);
        }

        [Fact]
        public void AChangeWhileACommandRuns_WaitsAndIsPutInAfterIt()
        {
            byte[] edited = Package(7000, 3);
            MainViewModel model = Opened(Package(5000, 1), out string handle, out string file);
            CadDocument document = model.Document;
            model.Execute("MOVE");
            Assert.True(model.Session.IsRunning);
            File.WriteAllBytes(file, edited);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(5));
            Assert.True(WaitFor(() => document.OleWatch.HasPending));

            model.ApplyOleChanges(document);
            Assert.True(document.OleWatch.Blocked);
            Assert.NotEqual(edited, ((DxfOle2Frame)document.FindEntity(handle)).GetEmbeddedDocument(out _));

            model.Session.Escape();
            model.ApplyOleChanges(document);
            Assert.Equal(edited, ((DxfOle2Frame)document.FindEntity(handle)).GetEmbeddedDocument(out _));
        }

        [Fact]
        public void ClosingTheDrawing_EndsTheFollowing_AndDeletesTheFile()
        {
            MainViewModel model = Opened(Package(5000, 1), out _, out string file);
            CadOleWatch watch = model.Document.OleWatch;
            Assert.True(File.Exists(file));

            Assert.True(model.CloseDocument());

            Assert.Equal(0, watch.Count);
            Assert.False(File.Exists(file));
        }
    }
}
