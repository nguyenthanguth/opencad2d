using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
                    + "trap { Set-Content -LiteralPath $flag -Value $_; exit 1 }\n"
                    + "$lock = [Reflection.Assembly]::LoadFrom($dll).GetType('OpenCAD2D.CadDrawingLock')\n"
                    + "$take = $lock.GetMethod('Take', [Reflection.BindingFlags]'Static, NonPublic')\n"
                    + "$held = $take.Invoke($null, @($drawing, $true))\n"
                    + "Set-Content -LiteralPath $flag -Value held\n"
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
                    var waited = Stopwatch.StartNew();

                    while (!File.Exists(flag) && !holder.HasExited && waited.Elapsed.TotalSeconds < 30)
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

        // What a form gives at the command line.
        private static string Value(CadCommandSession session, string form)
        {
            Run(session, form);
            return session.History.Last();
        }
    }
}
