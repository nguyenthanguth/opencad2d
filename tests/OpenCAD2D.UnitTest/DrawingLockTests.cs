using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing somebody has open (.dwl and .dwl2) and drawings opened read-only, as AutoCAD 2021 does it: the sentences
    /// and the bytes of the notes are those measured in AutoCAD.
    /// </summary>
    public sealed class DrawingLockTests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private string Drawing(string name = "plan.dwg", string folder = null)
        {
            string path = Path.Combine(folder ?? _scratch.Make("gh-lock-"), name);
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(500, 0, 0)));
            CadDocument.From(database).SaveAs(path);
            return path;
        }

        private static string Note(string drawing, string extension) => Path.ChangeExtension(drawing, extension);

        private static string ReadShared(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static bool CanWrite(string path)
        {
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }

        // AutoCAD holds a drawing it edits to write it, others let read only.
        private static FileStream AsAutoCadHolds(string path) =>
            new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        private static void Draw(CadDocument document) =>
            document.ApplyEdit("draw", null, s =>
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 300, 0)))
            );

        [Fact]
        public void ALockedDrawing_IsHeld_WithItsNotesInAutoCadsForm_AndClosingRemovesThem()
        {
            string path = Drawing();
            CadDocument document = CadDocument.Open(path);

            document.LockFile();

            Assert.False(CanWrite(path));
            string[] lines = ReadShared(Note(path, ".dwl")).Split('\n');
            Assert.Equal(3, lines.Length);
            Assert.Equal(Environment.UserName, lines[0]);
            Assert.Equal(Environment.MachineName + " ", lines[1]);
            Assert.StartsWith(DateTime.Now.ToString("D") + "  ", lines[2], StringComparison.Ordinal);
            string xml = ReadShared(Note(path, ".dwl2"));
            Assert.StartsWith(
                "<?xml version=\"1.0\" encoding=\"UTF-8\">\n<whprops>\n<username>" + Environment.UserName,
                xml,
                StringComparison.Ordinal
            );
            Assert.EndsWith("</datetime>\n</whprops>", xml, StringComparison.Ordinal);
            Assert.True((File.GetAttributes(Note(path, ".dwl")) & FileAttributes.Hidden) != 0);
            Assert.False(CanWrite(Note(path, ".dwl2")));
            Assert.Equal(
                path + " is currently in use by " + Environment.UserName + ", " + Environment.MachineName + ".",
                CadDrawingLock.TakenBy(path)
            );

            // Others still read it: the drawing an xref of another loads.
            Assert.NotNull(CadDrawingFile.Open(path));

            document.UnlockFile();

            Assert.True(CanWrite(path));
            Assert.False(File.Exists(Note(path, ".dwl")));
            Assert.False(File.Exists(Note(path, ".dwl2")));
            Assert.Null(CadDrawingLock.TakenBy(path));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ASheetWhoseDrawingAnotherHolds_IsNotRenamed_NorIsAnyDrawingResaved(bool rename)
        {
            string template = Drawing("t.dwt");
            string folder = Path.GetDirectoryName(template);
            string layout = CadDocument.Open(template).Spaces.First(s => !s.IsModel).Name;
            CadSheetSetFile file = CadSheetSetFile.Create(Path.Combine(folder, "Set.dst"), "Set", null);
            file.Change(s =>
                s.Template = new CadDrawingReference(CadFileReference.FromPath(template, folder), layout, null, null)
            );
            CadSheetSetSheet first = null;
            CadSheetSetSheet second = null;
            file.Change(s => first = s.NewSheet("A-1", "One", fileName: "one.dwg"));
            file.Change(s => second = s.NewSheet("A-2", "Two", fileName: "two.dwg"));
            string one = Path.Combine(folder, "one.dwg");
            string two = Path.Combine(folder, "two.dwg");
            byte[] before = File.ReadAllBytes(one);

            using (AsAutoCadHolds(rename ? one : two))
            {
                Action change = () =>
                    file.Change(s =>
                    {
                        if (rename)
                        {
                            ((CadSheetSetSheet)s.Find(first.Id)).RenameAndRenumber("A-9", "One", fileName: "new.dwg");
                        }
                        else
                        {
                            s.ResaveAllSheets();
                        }
                    });
                IOException refused = Assert.Throws<IOException>(change);

                Assert.Contains("is currently in use or is read-only.", refused.Message, StringComparison.Ordinal);
            }

            Assert.False(File.Exists(Path.Combine(folder, "new.dwg")));
            Assert.Equal(before, File.ReadAllBytes(one));
        }

        [Fact]
        public void AProgramThatOnlyOpensADrawing_WritesNothingBesideIt()
        {
            string path = Drawing();

            CadDocument document = CadDocument.Open(path);
            document.Save();

            Assert.Equal(
                new[] { "plan.dwg" },
                Directory.GetFiles(Path.GetDirectoryName(path)).Select(Path.GetFileName)
            );
            Assert.True(CanWrite(path));
        }

        [Fact]
        public void ADxfOpened_IsHeldWithNoNotes_UntilItIsSaved()
        {
            string path = Drawing("plan.dxf");
            CadDocument document = CadDocument.Open(path);

            document.LockFile();

            Assert.False(CanWrite(path));
            Assert.False(File.Exists(Note(path, ".dwl")));

            Draw(document);
            document.Save();

            Assert.True(File.Exists(Note(path, ".dwl")));
            Assert.False(CanWrite(path));
            document.UnlockFile();
            Assert.False(File.Exists(Note(path, ".dwl")));
        }

        [Fact]
        public void SaveAs_MovesTheLock_AndASaveOfALockedDrawingWritesIt()
        {
            string path = Drawing();
            string other = Path.Combine(Path.GetDirectoryName(path), "other.dwg");
            CadDocument document = CadDocument.Open(path);
            document.LockFile();

            Draw(document);
            document.Save();

            Assert.False(CanWrite(path));
            Assert.Equal(2, CadDocument.Open(path).EntityCount);

            document.SaveAs(other);

            Assert.True(CanWrite(path));
            Assert.False(File.Exists(Note(path, ".dwl")));
            Assert.False(CanWrite(other));
            Assert.True(File.Exists(Note(other, ".dwl")));
            document.UnlockFile();
        }

        [Fact]
        public void ADrawingWithNoFile_IsLockedFromItsFirstSave()
        {
            string path = Path.Combine(_scratch.Make("gh-lock-"), "new.dwg");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric());
            document.LockFile();

            document.SaveAs(path);

            Assert.False(CanWrite(path));
            Assert.True(File.Exists(Note(path, ".dwl")));
            document.UnlockFile();
        }

        [Fact]
        public void AFileHeldWithNoNotes_OrReadOnly_IsInUseOrReadOnly_AndTheDwl2NamesTheHolder()
        {
            string path = Drawing();
            string unnamed = path + " is currently in use or is read-only.";

            using (AsAutoCadHolds(path))
            {
                Assert.Equal(unnamed, CadDrawingLock.TakenBy(path));
                File.WriteAllText(Note(path, ".dwl"), "binh");
                Assert.Equal(unnamed, CadDrawingLock.TakenBy(path));
                File.WriteAllText(
                    Note(path, ".dwl2"),
                    "<whprops>\n<username>an.tran</username>\n<machinename>OTHER-PC </machinename>\n</whprops>"
                );
                Assert.Equal(path + " is currently in use by an.tran, OTHER-PC.", CadDrawingLock.TakenBy(path));
                File.Delete(Note(path, ".dwl2"));
                File.WriteAllText(Note(path, ".dwl"), "an.tran\nOTHER-PC \nWednesday");
                Assert.Equal(path + " is currently in use by an.tran, OTHER-PC.", CadDrawingLock.TakenBy(path));
            }

            // The note alone bars nobody: AutoCAD takes it over.
            Assert.Null(CadDrawingLock.TakenBy(path));

            File.SetAttributes(path, FileAttributes.ReadOnly);

            try
            {
                Assert.Equal(unnamed, CadDrawingLock.TakenBy(path));
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }

        [Theory]
        [InlineData("plan.dwg")]
        [InlineData("plan.dxf")]
        public void ADrawingAutoCadHasOpen_IsReadAllTheSame(string name)
        {
            string path = Drawing(name);

            using (AsAutoCadHolds(path))
            {
                CadDocument document = CadDocument.Open(path);

                Assert.Equal(1, document.EntityCount);
                Assert.Equal(path, document.FileName);
            }
        }

        [Fact]
        public void AReadOnlyDrawing_IsNotSavedOverItsFile_AndSavedElsewhereItIsADrawingLikeAnyOther()
        {
            string path = Drawing();
            byte[] before = File.ReadAllBytes(path);
            CadDocument document = CadDocument.Open(path);
            document.OpenedReadOnly();
            document.LockFile();
            CadCommandSession session = Session(document);
            Run(session, "(vl-load-com)");

            Assert.True(document.IsReadOnly);
            Assert.Equal("0", Value(session, "(getvar \"WRITESTAT\")"));
            Assert.Equal(
                ":vlax-true",
                Value(session, "(vla-get-ReadOnly (vla-get-ActiveDocument (vlax-get-acad-object)))")
            );
            Assert.True(CanWrite(path));
            Assert.False(File.Exists(Note(path, ".dwl")));

            Draw(document);
            Run(session, "QSAVE");

            Assert.Equal("Drawing file is write protected.", session.History.Last());

            // SAVEAS over its own file, typed with no window: AutoCAD's sentence, not a failure.
            Run(session, "(setvar \"FILEDIA\" 0)");
            Run(session, "SAVEAS", "", path);
            Assert.Contains("Drawing file is write protected.", session.History);
            Assert.DoesNotContain(session.History, line => line.StartsWith("Cannot save", StringComparison.Ordinal));
            UnauthorizedAccessException refused = Assert.Throws<UnauthorizedAccessException>(() => document.Save());
            Assert.Equal("Drawing file is write protected.", refused.Message);
            Assert.Throws<UnauthorizedAccessException>(() => document.SaveAs(path));
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.True(document.IsModified);

            string other = Path.Combine(Path.GetDirectoryName(path), "copy.dwg");
            document.SaveAs(other);

            Assert.False(document.IsReadOnly);
            Assert.Equal("1", Value(session, "(getvar \"WRITESTAT\")"));
            Assert.False(CanWrite(other));
            document.UnlockFile();
        }

        [Fact]
        public void TheLockOfAProcessThatWasKilled_BarsNobody_AndIsTakenOver()
        {
            string path = Drawing();
            string flag = Path.Combine(Path.GetDirectoryName(path), "held.flag");
            string program = Path.Combine(Path.GetDirectoryName(path), "hold.ps1");

            // A program of the test's own that takes the lock as the app does, with the engine's own code, and waits.
            File.WriteAllText(
                program,
                "param($dll, $drawing, $flag)\n"
                    + "$ErrorActionPreference = 'Stop'\n"
                    + "function Tell($what) { Set-Content -LiteralPath \"$flag.new\" -Value $what; "
                    + "Move-Item -LiteralPath \"$flag.new\" -Destination $flag }\n"
                    + "trap { Tell $_; exit 1 }\n"
                    + "$lock = [Reflection.Assembly]::LoadFrom($dll).GetType('OpenCAD2D.CadDrawingLock')\n"
                    + "$take = $lock.GetMethod('Take', [Reflection.BindingFlags]'Static, NonPublic')\n"
                    + "$held = $take.Invoke($null, @($drawing, $true))\n"
                    + "Tell held\n"
                    + "Start-Sleep -Seconds 60\n"
            );
            var start = new ProcessStartInfo(
                "powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""
                    + program
                    + "\" \""
                    + Path.Combine(AppContext.BaseDirectory, "OpenCAD2D.Core.dll")
                    + "\" \""
                    + path
                    + "\" \""
                    + flag
                    + "\""
            )
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using (Process holder = Process.Start(start))
            {
                try
                {
                    for (int i = 0; i < 600 && !File.Exists(flag) && !holder.HasExited; i++)
                    {
                        System.Threading.Thread.Sleep(50);
                    }

                    Assert.True(File.Exists(flag), "The program did not take the lock.");
                    Assert.Equal("held", ReadShared(flag).Trim());
                    Assert.StartsWith(path + " is currently in use by ", CadDrawingLock.TakenBy(path));
                }
                finally
                {
                    if (!holder.HasExited)
                    {
                        holder.Kill();
                    }

                    holder.WaitForExit();
                }
            }

            Assert.True(File.Exists(Note(path, ".dwl")));
            Assert.Null(CadDrawingLock.TakenBy(path));

            CadDocument document = CadDocument.Open(path);
            document.LockFile();

            Assert.False(CanWrite(Note(path, ".dwl")));
            document.UnlockFile();
            Assert.False(File.Exists(Note(path, ".dwl")));
        }

        // The connection lost: the handle that held the file is closed behind the lock's back, so that others may write it.
        private static void LoseTheHold(CadDocument document) => document.FileLock.Handle.Close();

        // A share with its connection gone: the file is free for others, and Windows still answers for the handle.
        private static void LoseTheHoldUnnoticed(CadDocument document)
        {
            LoseTheHold(document);
            document.FileLock.Answering = () => true;
        }

        private static void SavedByAnother(string path)
        {
            CadDocument other = CadDocument.Open(path);
            Draw(other);
            Draw(other);
            other.Save();
        }

        [Theory]
        [InlineData("plan.dwg")]
        [InlineData("plan.dxf")]
        public void AHoldLost_AndTheFileSavedByAnother_IsNotSavedOver_AndSaveAsKeepsTheChanges(string name)
        {
            string path = Drawing(name);
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            Draw(document);
            LoseTheHold(document);
            SavedByAnother(path);
            byte[] theirs = File.ReadAllBytes(path);

            UnauthorizedAccessException refused = Assert.Throws<UnauthorizedAccessException>(() => document.Save());

            Assert.Equal("Drawing file is write protected.", refused.Message);
            Assert.Equal(theirs, File.ReadAllBytes(path));
            Assert.True(document.IsReadOnly);
            Assert.Equal(
                path + " was changed by another program after the hold on it was lost.",
                document.ReadOnlyReason
            );
            Assert.True(document.IsModified);
            Assert.False(File.Exists(Note(path, ".dwl")));
            Assert.Throws<UnauthorizedAccessException>(() => document.SaveCopy(path, null));
            Assert.Equal(theirs, File.ReadAllBytes(path));

            string other = Path.Combine(Path.GetDirectoryName(path), "mine" + Path.GetExtension(path));
            document.SaveAs(other);

            Assert.False(document.IsReadOnly);
            Assert.False(CanWrite(other));
            document.UnlockFile();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AFileReplacedThoughTheHandleStillAnswers_IsNotSavedOver(bool sameSize)
        {
            string path = Drawing();
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            Draw(document);
            LoseTheHoldUnnoticed(document);

            if (sameSize)
            {
                string theirCopy = path + ".theirs";
                File.Copy(path, theirCopy);
                File.SetLastWriteTimeUtc(theirCopy, DateTime.UtcNow.AddHours(1));
                File.Replace(theirCopy, path, null);
            }
            else
            {
                SavedByAnother(path);
            }

            byte[] theirs = File.ReadAllBytes(path);

            Assert.Throws<UnauthorizedAccessException>(() => document.Save());

            Assert.Equal(theirs, File.ReadAllBytes(path));
            Assert.True(document.IsReadOnly);
            document.UnlockFile();
        }

        [Theory]
        // Held, size, time and index as they were.
        [InlineData(10, 1, 5, 10, 1, 5, false, false)]
        // Another size, or another time and another index: overwritten whatever the handle says.
        [InlineData(10, 1, 5, 11, 1, 5, true, true)]
        [InlineData(10, 1, 5, 10, 2, 6, true, true)]
        // The time alone, as a sync client changes it: the handle is asked.
        [InlineData(10, 1, 5, 10, 2, 5, true, false)]
        [InlineData(10, 1, 5, 10, 2, 5, false, true)]
        // The index alone, as a share that numbers its files anew after a restart gives it.
        [InlineData(10, 1, 5, 10, 1, 6, false, false)]
        // A file system with no index to trust: by size and time, and never refused while the handle answers.
        [InlineData(10, 1, 0, 10, 2, 6, true, false)]
        [InlineData(10, 1, 5, 10, 2, 0, true, false)]
        [InlineData(10, 1, 0, 10, 2, 0, false, true)]
        public void WhatTellsAFileOverwritten(
            long size,
            long written,
            ulong index,
            long sizeNow,
            long writtenNow,
            ulong indexNow,
            bool answers,
            bool overwritten
        ) =>
            Assert.Equal(
                overwritten,
                CadDrawingLock.Changed((written, size, index), (writtenNow, sizeNow, indexNow), () => answers)
            );

        [Fact]
        public void AnIndexThatIsNotTheSameAskedTwice_IsNotTrusted()
        {
            Assert.Equal((1L, 10L, 0UL), CadDrawingLock.Steady((1, 10, 5), (1, 10, 6)));
            Assert.Equal((1L, 10L, 5UL), CadDrawingLock.Steady((1, 10, 5), (1, 10, 5)));
        }

        [Fact]
        public void ALockThatCouldNotHold_StillNoticesAnothersSave()
        {
            string path = Drawing();
            CadDocument document = CadDocument.Open(path);

            using (AsAutoCadHolds(path))
            {
                document.LockFile();
            }

            Draw(document);
            SavedByAnother(path);
            byte[] theirs = File.ReadAllBytes(path);

            Assert.Throws<UnauthorizedAccessException>(() => document.Save());

            Assert.Equal(theirs, File.ReadAllBytes(path));
            document.UnlockFile();
        }

        private sealed class While : IProgress<double>
        {
            private readonly Action<double> _told;

            public While(Action told)
                : this(value => told()) { }

            public While(Action<double> told) => _told = told;

            public void Report(double value) => _told(value);
        }

        [Theory]
        [InlineData("plan.dwg")]
        [InlineData("plan.dxf")]
        public void TheFileIsHeldWhileASaveWritesIt(string name)
        {
            string path = Drawing(name);
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            Draw(document);
            bool free = false;

            document.SaveAs(path, new While(() => free |= CanWrite(path)));

            Assert.False(free);
            Assert.False(CanWrite(path));
            Assert.Equal(2, CadDocument.Open(path).EntityCount);
            document.UnlockFile();
        }

        [Theory]
        [InlineData("plan.dwg")]
        [InlineData("plan.dxf")]
        public void AnotherDrawingSavedDuringASave_IsSaved_AndSoIsTheFirst(string name)
        {
            string path = Drawing(name);
            string other = Drawing(name);
            CadDocument document = CadDocument.Open(path);
            CadDocument second = CadDocument.Open(other);
            document.LockFile();
            second.LockFile();
            Draw(document);
            Draw(second);

            document.SaveAs(
                path,
                new While(() =>
                {
                    if (second.IsModified)
                    {
                        second.Save();
                    }
                })
            );

            Assert.False(CanWrite(path));
            Assert.False(CanWrite(other));
            Assert.Equal(2, CadDocument.Open(path).EntityCount);
            Assert.Equal(2, CadDocument.Open(other).EntityCount);
            document.UnlockFile();
            second.UnlockFile();
        }

        [Fact]
        public void ASaveThatFailsWithItsFileInPlace_DoesNotBarTheNext()
        {
            string path = Drawing("plan.dxf");
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            Draw(document);
            Assert.Throws<InvalidOperationException>(() =>
                document.SaveAs(
                    path,
                    new While(value =>
                    {
                        if (value >= 1.0)
                        {
                            throw new InvalidOperationException("The caller's fault.");
                        }
                    })
                )
            );
            Assert.Equal(2, CadDocument.Open(path).EntityCount);
            Draw(document);

            document.Save();

            Assert.Equal(3, CadDocument.Open(path).EntityCount);
            document.UnlockFile();
        }

        [Fact]
        public void AFileAnotherTookAndWroteDuringASave_IsNotTakenForTheDrawingsOwn()
        {
            string path = Drawing();
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            Draw(document);
            FileStream another = null;

            Assert.ThrowsAny<IOException>(() =>
                document.SaveAs(
                    path,
                    new While(() =>
                    {
                        if (another == null)
                        {
                            LoseTheHold(document);
                            // On a thread of its own, as another program's save knows nothing of this one.
                            var saving = new System.Threading.Thread(() => SavedByAnother(path));
                            saving.Start();
                            saving.Join();
                            another = AsAutoCadHolds(path);
                        }
                    })
                )
            );
            byte[] theirs;

            using (another)
            {
                theirs = new byte[another.Length];
                Assert.Equal(theirs.Length, another.Read(theirs, 0, theirs.Length));
            }

            Assert.Throws<UnauthorizedAccessException>(() => document.Save());
            Assert.Equal(theirs, File.ReadAllBytes(path));
            document.UnlockFile();
        }

        [Fact]
        public void ADrawingClosedDuringItsOwnSave_IsLetGo()
        {
            string path = Drawing();
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            Draw(document);

            document.SaveAs(path, new While(() => document.UnlockFile()));

            Assert.True(CanWrite(path));
            Assert.False(File.Exists(Note(path, ".dwl")));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AHoldLost_OrATimeChanged_Alone_SavesAsEver(bool lost)
        {
            string path = Drawing();
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            document.Save();
            Draw(document);

            if (lost)
            {
                // Lost, but nobody wrote the file.
                LoseTheHold(document);
            }
            else
            {
                // Held, and its time changed all the same, as a sync client does.
                SetTimeOfHeld(path, DateTime.UtcNow.AddHours(1));
            }

            document.Save();

            Assert.False(document.IsReadOnly);
            Assert.False(CanWrite(path));
            Assert.Equal(2, CadDocument.Open(path).EntityCount);
            document.UnlockFile();
        }

        [Fact]
        public void ADrawingsOwnSavesAndCopies_RenewWhatTheHoldRemembers()
        {
            string path = Drawing();
            CadDocument document = CadDocument.Open(path);
            document.LockFile();
            Draw(document);
            document.SaveCopy(path, null);
            LoseTheHoldUnnoticed(document);
            Draw(document);

            document.Save();

            Assert.False(document.IsReadOnly);
            document.UnlockFile();
        }

        private static FileStream Opened(string file) =>
            new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        [Theory]
        [InlineData(1, false)]
        [InlineData(2, true)]
        public void AFileHeldForAMoment_IsNotInUse(int times, bool taken)
        {
            string path = Drawing();
            int asked = 0;

            // A virus scanner or an indexer: the file cannot be had at the first ask.
            string why = CadDrawingLock.TakenBy(path, file =>
                asked++ < times ? throw new IOException("held", unchecked((int)0x80070020)) : Opened(file)
            );

            Assert.Equal(taken ? path + " is currently in use or is read-only." : null, why);
            Assert.Equal(2, asked);
        }

        [Fact]
        public void ADrawingOnAWriteProtectedMedium_IsInUseOrReadOnly()
        {
            string path = Drawing();

            // ERROR_WRITE_PROTECT, as a card with its switch set or a disc mounted read-only answers.
            string why = CadDrawingLock.TakenBy(path, file =>
                throw new IOException("write protected", unchecked((int)0x80070013))
            );

            Assert.Equal(path + " is currently in use or is read-only.", why);
        }

        [Fact]
        public void ProgramsAskingAtOnce_OneHoldsTheDrawing_AndTheOthersAreToldWhyNot()
        {
            string path = Drawing();

            for (int round = 0; round < 60; round++)
            {
                var held = new CadDrawingLock[4];
                var why = new string[4];
                using var start = new System.Threading.Barrier(4);
                System.Threading.Thread[] programs = Enumerable
                    .Range(0, 4)
                    .Select(i => new System.Threading.Thread(() =>
                    {
                        start.SignalAndWait();
                        held[i] = CadDrawingLock.TryTake(path, out why[i]);
                    }))
                    .ToArray();

                foreach (System.Threading.Thread program in programs)
                {
                    program.Start();
                }

                foreach (System.Threading.Thread program in programs)
                {
                    program.Join();
                }

                Assert.True(held.Count(h => h != null) == 1, held.Count(h => h != null) + " hold it, round " + round);
                Assert.All(Enumerable.Range(0, 4).Where(i => held[i] == null), i => Assert.NotNull(why[i]));

                foreach (CadDrawingLock one in held)
                {
                    one?.Dispose();
                }
            }

            Assert.True(CanWrite(path));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CreateSymbolicLink(string link, string target, int flags);

        [Fact]
        public void TheStampOfALink_IsThatOfItsTarget()
        {
            string path = Drawing();
            string link = Path.Combine(Path.GetDirectoryName(path), "link.dwg");

            // 2: without elevation, which a machine in developer mode allows; elsewhere there is no link to ask about.
            if (!CreateSymbolicLink(link, path, 2))
            {
                return;
            }

            Assert.Equal(CadDrawingLock.Stamp(path), CadDrawingLock.Stamp(link));
            Assert.Equal(new FileInfo(path).Length, CadDrawingLock.Stamp(link).Value.Size);
        }

        // The time of a file set through a handle that asks to write its attributes only, which no share mode refuses: a held
        // file's time can change so, as a sync client changes it. File.SetLastWriteTimeUtc asks to write the file.
        private static void SetTimeOfHeld(string path, DateTime utc)
        {
            const uint writeAttributes = 0x100;
            using Microsoft.Win32.SafeHandles.SafeFileHandle handle = CreateFile(
                path,
                writeAttributes,
                7,
                IntPtr.Zero,
                3,
                0,
                IntPtr.Zero
            );
            long time = utc.ToFileTimeUtc();
            Assert.True(SetFileTime(handle, IntPtr.Zero, IntPtr.Zero, ref time));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(
            string path,
            uint access,
            uint share,
            IntPtr security,
            uint disposition,
            uint flags,
            IntPtr template
        );

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileTime(
            Microsoft.Win32.SafeHandles.SafeFileHandle handle,
            IntPtr created,
            IntPtr accessed,
            ref long written
        );

        // What a form gives at the command line.
        private static string Value(CadCommandSession session, string form)
        {
            Run(session, form);
            return session.History.Last();
        }
    }
}
