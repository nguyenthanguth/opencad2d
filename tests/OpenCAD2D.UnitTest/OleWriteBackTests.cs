using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the application saves of an embedded object OLEOPEN opened, put back into the drawing: the file written for the
    /// application followed by <see cref="CadOleWatch"/> (polled every 20 milliseconds here), its bytes taken into the frame's
    /// Package in one undo step on the window's thread, the picture left as it was. The tests write to a folder of their own
    /// and make the "application" write the file themselves, the way Excel saves: through a temporary file and a rename.
    /// </summary>
    [Collection(OleOpenFolderCollection.Name)]
    public class OleWriteBackTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "olewriteback-" + Guid.NewGuid().ToString("N")
        );

        public OleWriteBackTests()
        {
            Directory.CreateDirectory(_folder);
            CadOleFrames.OpenFolder = Path.Combine(_folder, "ole");
            CadOleWatch.PollMilliseconds = 20;
        }

        public void Dispose()
        {
            CadOleFrames.OpenFolder = null;
            CadOleWatch.PollMilliseconds = 500;

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private static int _saves;

        private static byte[] Package(int length, byte seed)
        {
            var bytes = new byte[length];
            bytes[0] = (byte)'P';
            bytes[1] = (byte)'K';
            bytes[2] = 3;
            bytes[3] = 4;

            for (int i = 4; i < length; i++)
            {
                bytes[i] = (byte)(seed + i * 7);
            }

            return bytes;
        }

        /// <summary>A session whose window opens the document asked for, noting the file; the answer is the failure given, or none.</summary>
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

        /// <summary>OLEOPEN of the frame in a drawing of one, the file the window was given.</summary>
        private static string Opened(
            CadDocument document,
            DxfOle2Frame frame,
            out CadCommandSession session,
            string failure = null
        )
        {
            var opened = new List<string>();
            session = Opening(document, opened, failure);
            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);
            return opened.Single();
        }

        /// <summary>Saves a file as Excel does: the new bytes in a temporary file beside it, which is then renamed over it.</summary>
        private static void SaveAsExcelDoes(string file, byte[] bytes)
        {
            string temp = file + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Delete(file);
            File.Move(temp, file);

            // A file system stamps a write to the tick of its clock: two saves of the same length within it look like none.
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(Interlocked.Increment(ref _saves)));
        }

        private static bool WaitFor(Func<bool> condition, int milliseconds = 10000)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(milliseconds);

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

        // The watcher's polls turned on this thread until a save is waiting: its timer runs on the thread pool, which a loaded
        // run holds busy past any limit.
        private static bool Taken(CadDocument document) =>
            WaitFor(() =>
            {
                document.OleWatch.PollNow();
                return document.OleWatch.HasPending;
            });

        private static byte[] PackageOf(CadDocument document, string handle) =>
            ((DxfOle2Frame)document.FindEntity(handle)).GetEmbeddedDocument(out _);

        [Fact]
        public void AWorkbookSavedByTheApplication_IsPutIntoTheFrame_InOneUndoStep()
        {
            byte[] was = Package(5000, 1);
            byte[] edited = Package(8000, 9);
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(
                    OleObjects.Presentation(OleObjects.RectangleMetafile(255, 0, 0), 16193, 503),
                    was
                ),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out _);
            byte[] picture = frame.GetPresentationData(out _);
            CadUndoStep steps = document.NextUndo;
            Assert.Equal(1, document.OleWatch.Count);
            Assert.False(document.IsModified);

            SaveAsExcelDoes(file, edited);

            Assert.True(Taken(document), "the saved file was not taken");
            IReadOnlyList<string> told = document.OleWatch.Apply();

            Assert.Equal(
                new[] { "The OLE object " + frame.Handle + " was updated from " + Path.GetFileName(file) + "." },
                told
            );
            Assert.Equal(edited, PackageOf(document, frame.Handle));
            Assert.Equal(picture, ((DxfOle2Frame)document.FindEntity(frame.Handle)).GetPresentationData(out _));
            Assert.NotSame(steps, document.NextUndo);
            Assert.Equal("OLEOPEN", document.NextUndo.Name);
            Assert.True(document.IsModified);
            Assert.False(document.OleWatch.HasPending);

            // One undo takes it back, and Redo puts it in again.
            Assert.True(document.Undo());
            Assert.Equal(was, PackageOf(document, frame.Handle));
            Assert.Same(steps, document.NextUndo);
            Assert.True(document.Redo());
            Assert.Equal(edited, PackageOf(document, frame.Handle));
        }

        [Fact]
        public void TheChangedEvent_IsRaisedOffTheWindowsThread_AndNothingIsPutInUntilApplyIsCalled()
        {
            byte[] edited = Package(6000, 2);
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out _);
            int caller = Thread.CurrentThread.ManagedThreadId;
            int raisedOn = -1;
            document.OleWatch.Changed += (sender, e) => raisedOn = Thread.CurrentThread.ManagedThreadId;

            SaveAsExcelDoes(file, edited);

            Assert.True(WaitFor(() => raisedOn >= 0, 60000), "no change was announced");
            Assert.NotEqual(caller, raisedOn);
            Assert.Equal(Package(5000, 1), PackageOf(document, frame.Handle));
        }

        [Fact]
        public void AFileTheApplicationStillHoldsLocked_WaitsUntilItCanBeRead()
        {
            byte[] edited = Package(7000, 3);
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out _);

            using (var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                held.Write(edited, 0, edited.Length);
                held.SetLength(edited.Length);
                held.Flush(true);
                Thread.Sleep(400);

                Assert.False(document.OleWatch.HasPending);
                Assert.Empty(document.OleWatch.Apply());
                Assert.Equal(Package(5000, 1), PackageOf(document, frame.Handle));
            }

            Assert.True(Taken(document), "the file was not read once it was free");
            document.OleWatch.Apply();
            Assert.Equal(edited, PackageOf(document, frame.Handle));
        }

        [Fact]
        public void AFileSavedWithTheSameBytes_IsNoStep()
        {
            byte[] was = Package(5000, 1);
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, was), out DxfOle2Frame frame);
            string file = Opened(document, frame, out _);
            CadUndoStep steps = document.NextUndo;

            SaveAsExcelDoes(file, was);

            Assert.True(Taken(document));
            Assert.Empty(document.OleWatch.Apply());
            Assert.False(document.OleWatch.HasPending);
            Assert.Same(steps, document.NextUndo);
        }

        [Fact]
        public void ASecondSave_IsPutInAsWell_AndTheSameBytesAgainAreNoStep()
        {
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out _);
            byte[] first = Package(6000, 4);
            byte[] second = Package(4000, 5);

            SaveAsExcelDoes(file, first);
            Assert.True(Taken(document));
            document.OleWatch.Apply();
            CadUndoStep step = document.NextUndo;
            SaveAsExcelDoes(file, first);
            Assert.True(Taken(document));
            Assert.Empty(document.OleWatch.Apply());
            Assert.Same(step, document.NextUndo);
            SaveAsExcelDoes(file, second);
            Assert.True(Taken(document));
            document.OleWatch.Apply();

            Assert.Equal(second, PackageOf(document, frame.Handle));
        }

        [Fact]
        public void AfterTheStepIsUndone_ASaveOfTheSameBytesIsPutInAgain()
        {
            byte[] was = Package(5000, 1);
            byte[] edited = Package(6000, 4);
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, was), out DxfOle2Frame frame);
            string file = Opened(document, frame, out _);
            SaveAsExcelDoes(file, edited);
            Assert.True(Taken(document));
            document.OleWatch.Apply();
            Assert.True(document.Undo());
            Assert.Equal(was, PackageOf(document, frame.Handle));

            SaveAsExcelDoes(file, edited);

            Assert.True(Taken(document));
            Assert.Single(document.OleWatch.Apply());
            Assert.Equal(edited, PackageOf(document, frame.Handle));
        }

        [Fact]
        public void WhileAGroupOfEditsIsOpen_TheChangeWaits_AndIsPutInOnceItHasEnded()
        {
            byte[] edited = Package(6500, 6);
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out _);
            SaveAsExcelDoes(file, edited);
            Assert.True(Taken(document));

            document.BeginGroup("MOVE");
            Assert.Empty(document.OleWatch.Apply());
            Assert.True(document.OleWatch.HasPending);
            Assert.NotEqual(edited, PackageOf(document, frame.Handle));
            document.EndGroup();

            Assert.Single(document.OleWatch.Apply());
            Assert.Equal(edited, PackageOf(document, frame.Handle));
            Assert.Equal("OLEOPEN", document.NextUndo.Name);
        }

        [Fact]
        public void WhileACommandWaitsAtAPrompt_TheChangeWaits_UntilTheCommandEnds()
        {
            byte[] edited = Package(6500, 6);
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out CadCommandSession session);
            CadUndoStep steps = document.NextUndo;

            // MOVE asks "Select objects:" and has opened no group yet.
            session.Feed("MOVE");
            Assert.True(session.IsRunning);
            Assert.False(document.IsInGroup);
            SaveAsExcelDoes(file, edited);
            Assert.True(Taken(document));

            Assert.Empty(document.OleWatch.Apply());
            Assert.True(document.OleWatch.Blocked);
            Assert.NotEqual(edited, PackageOf(document, frame.Handle));
            Assert.Same(steps, document.NextUndo);

            Run(session, Esc);
            Assert.False(session.IsRunning);
            Assert.Single(document.OleWatch.Apply());
            Assert.False(document.OleWatch.Blocked);
            Assert.Equal(edited, PackageOf(document, frame.Handle));
            Assert.Equal("OLEOPEN", document.NextUndo.Name);
        }

        [Fact]
        public void TwoDrawingsHoldingTheSameObject_EachHaveTheirOwnFile()
        {
            byte[] sheet = Package(5000, 1);
            byte[] edited = Package(7000, 5);
            CadDocument a = OleObjects.Drawing(OleObjects.ExcelSheet(null, sheet), out DxfOle2Frame frameA);
            CadDocument b = OleObjects.Drawing(OleObjects.ExcelSheet(null, sheet), out DxfOle2Frame frameB);
            Assert.Equal(frameA.Handle, frameB.Handle);
            // The polls are turned here, not waited for: the pool's timer was late under load.
            a.OleWatch.PolledByHand = true;
            b.OleWatch.PolledByHand = true;
            string fileA = Opened(a, frameA, out _);
            string fileB = Opened(b, frameB, out _);

            Assert.NotEqual(fileA, fileB);
            Assert.Matches("^" + frameA.Handle + "-[0-9a-f]{8}-[0-9a-f]{8}\\.xlsx$", Path.GetFileName(fileA));

            SaveAsExcelDoes(fileA, edited);
            // One poll sees the file has moved, the next that it stands still and reads it.
            for (int poll = 0; poll < 2; poll++)
            {
                a.OleWatch.PollNow();
                b.OleWatch.PollNow();
            }

            Assert.True(a.OleWatch.HasPending);
            a.OleWatch.Apply();

            Assert.Equal(edited, PackageOf(a, frameA.Handle));
            Assert.False(b.OleWatch.HasPending);
            Assert.Equal(sheet, PackageOf(b, frameB.Handle));

            a.DisposeOleWatch();
            Assert.False(File.Exists(fileA));
            Assert.True(File.Exists(fileB));
        }

        [Fact]
        public void AFileThatIsNoWorkbook_IsRefusedWithItsReason_AndTheFrameIsLeftAlone()
        {
            byte[] was = Package(5000, 1);
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null, was), out DxfOle2Frame frame);
            string file = Opened(document, frame, out _);
            CadUndoStep steps = document.NextUndo;

            SaveAsExcelDoes(file, Encoding.ASCII.GetBytes("not a zip at all"));
            Assert.True(Taken(document));
            IReadOnlyList<string> told = document.OleWatch.Apply();

            string line = Assert.Single(told);
            Assert.StartsWith(
                "The OLE object " + frame.Handle + " was not updated from ",
                line,
                StringComparison.Ordinal
            );
            Assert.Contains("not a zip", line);
            Assert.Equal(was, PackageOf(document, frame.Handle));
            Assert.Same(steps, document.NextUndo);

            // The refused file is not asked again.
            Thread.Sleep(200);
            Assert.False(document.OleWatch.HasPending);
        }

        [Fact]
        public void AFrameErased_KeepsTheFollowing_ASaveWaitsForTheUndo_AndTheFileGoesWhenTheDocumentCloses()
        {
            byte[] edited = Package(6000, 7);
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out CadCommandSession session);
            Run(session, "ERASE", new[] { frame.Handle }, Enter);
            Assert.Null(document.FindEntity(frame.Handle));
            Assert.Equal(1, document.OleWatch.Count);
            Assert.True(File.Exists(file));

            // A save while the frame is erased is held, nothing put in; the undo of the erase brings the frame back, and the change is announced.
            SaveAsExcelDoes(file, edited);
            Assert.True(Taken(document));
            Assert.Empty(document.OleWatch.Apply());
            Assert.True(document.OleWatch.HasPending);
            int announced = 0;
            document.OleWatch.Changed += (sender, e) => announced++;
            Assert.True(document.Undo());
            Assert.True(announced > 0);
            Assert.Single(document.OleWatch.Apply());
            Assert.Equal(edited, PackageOf(document, frame.Handle));
            Assert.True(File.Exists(file));

            document.DisposeOleWatch();
            Assert.False(File.Exists(file));
        }

        [Fact]
        public void AClosedDocument_StopsFollowing_RaisesNothingMore_AndDeletesTheFiles()
        {
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out _);
            CadOleWatch watch = document.OleWatch;
            bool raised = false;
            watch.Changed += (sender, e) => raised = true;

            document.DisposeOleWatch();

            Assert.False(File.Exists(file));
            Assert.Equal(0, watch.Count);
            File.WriteAllBytes(file, Package(6000, 8));
            Thread.Sleep(300);
            Assert.False(raised);
            Assert.False(watch.HasPending);

            // A second disposal, and a watch asked for after it, harm nothing.
            watch.Dispose();
            watch.Watch(frame.Handle, file, null);
            Assert.Equal(0, watch.Count);
        }

        [Fact]
        public void TheFileIsFollowedOnlyWhereTheWindowOpenedIt()
        {
            CadDocument none = OleObjects.Drawing(OleObjects.ExcelSheet(null, Package(5000, 1)), out DxfOle2Frame a);
            Run(Session(none), "OLEOPEN", new[] { a.Handle }, Enter);
            Assert.Equal(0, none.OleWatch.Count);

            CadDocument failed = OleObjects.Drawing(OleObjects.ExcelSheet(null, Package(5000, 1)), out DxfOle2Frame b);
            Opened(failed, b, out _, "failed");
            Assert.Equal(0, failed.OleWatch.Count);
        }

        [Fact]
        public void AnObjectUpdatedAndOpenedAgain_IsFollowedThroughItsNewFile_AndTheOldFileIsDeleted()
        {
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(null, Package(5000, 1)),
                out DxfOle2Frame frame
            );
            string file = Opened(document, frame, out CadCommandSession session);
            SaveAsExcelDoes(file, Package(6000, 3));
            Assert.True(Taken(document));
            document.OleWatch.Apply();

            var opened = new List<string>();
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "OPENDOCUMENT")
                {
                    opened.Add((string)e.Payload);
                }
            };
            Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);

            string again = Assert.Single(opened);
            Assert.NotEqual(file, again);
            Assert.False(File.Exists(file));
            Assert.Equal(Package(6000, 3), File.ReadAllBytes(again));
            Assert.Equal(1, document.OleWatch.Count);
        }
    }

    /// <summary>The tests that write the folder OLEOPEN uses, which is one for the process: they run one after another.</summary>
    [CollectionDefinition(Name)]
    public sealed class OleOpenFolderCollection
    {
        /// <summary>The name of the collection.</summary>
        public const string Name = "OLE open folder";
    }
}
