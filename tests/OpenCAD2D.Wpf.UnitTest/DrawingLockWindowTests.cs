using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A drawing somebody has open, and drawings opened read-only, in the window. Two view models stand for two apps; the
    /// question the dialog asks is answered by the test.
    /// </summary>
    public class DrawingLockWindowTests
    {
        private static MainViewModel Window(TestFolder folder, bool? answer = null, List<string> asked = null)
        {
            var model = new MainViewModel
            {
                IsFileListShown = true,
                SettingsPath = Path.Combine(folder.FullPath, "settings.json"),
                LocksFiles = true,
            };
            model.AskSaveChanges = d => CadSaveChoice.Save;
            model.AskOpenReadOnly = line =>
            {
                asked?.Add(line);
                return answer ?? throw new InvalidOperationException("Asked " + line);
            };
            return model;
        }

        private static string Drawing(TestFolder folder, string name = "plan.dwg")
        {
            string path = Path.Combine(folder.FullPath, name);
            CadDocument.From(CadTemplate.CreateMetric()).SaveAs(path);
            return path;
        }

        private static void Draw(CadDocument document) =>
            document.ApplyEdit("draw", null, s =>
                s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(500, 0, 0)))
            );

        private static string Taken(string path) =>
            path + " is currently in use by " + Environment.UserName + ", " + Environment.MachineName + ".";

        private static FileRowViewModel Row(MainViewModel model, string name) =>
            model.FileRows.Single(r => !r.IsHeader && r.Label == name);

        [Fact]
        public void ADrawingAnotherAppHasOpen_IsAskedAbout_AndNoOpensNothing()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel first = Window(folder);
                Assert.True(first.Open(path));
                Assert.True(File.Exists(Path.ChangeExtension(path, ".dwl")));
                var asked = new List<string>();
                MainViewModel second = Window(folder, false, asked);

                Assert.False(second.Open(path));

                Assert.Equal(Taken(path), Assert.Single(asked));
                Assert.Null(second.Document);
                Assert.True(first.CloseDocument());
                Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
            }
        }

        [Fact]
        public void Yes_OpensItReadOnly_MarkedInTheTitleAndTheList_AndSaveIsRefused()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel first = Window(folder);
                first.Open(path);
                MainViewModel second = Window(folder, true);

                Assert.True(second.Open(path));

                Assert.True(second.Document.IsReadOnly);
                Assert.Equal("plan.dwg - Read Only", second.Title);
                Assert.True(Row(second, "plan.dwg").IsReadOnly);
                Assert.Equal(path + " (read-only)", Row(second, "plan.dwg").Tip);
                Assert.False(first.Document.IsReadOnly);
                Assert.Equal("plan.dwg", first.Title);
                Assert.Equal(path, Row(first, "plan.dwg").Tip);

                Draw(second.Document);
                Assert.False(second.Save());
                Assert.Equal("Drawing file is write protected.", second.History.Last());
                second.Execute("QSAVE");
                Assert.Equal("Drawing file is write protected.", second.History.Last());

                // Closed with changes and Save answered: refused, and it stays open, as in AutoCAD.
                Assert.False(second.CloseDocument());
                Assert.NotNull(second.Document);

                // Saved elsewhere it is a drawing like any other, and held.
                string copy = Path.Combine(folder.FullPath, "copy.dwg");
                Assert.True(second.SaveAs(copy));
                Assert.False(second.Document.IsReadOnly);
                Assert.Equal("copy.dwg", second.Title);
                Assert.False(Row(second, "copy.dwg").IsReadOnly);
                Assert.True(File.Exists(Path.ChangeExtension(copy, ".dwl")));
                Assert.True(second.CloseDocument());
                Assert.False(File.Exists(Path.ChangeExtension(copy, ".dwl")));

                // Its closing left the other's lock alone.
                Assert.True(File.Exists(Path.ChangeExtension(path, ".dwl")));
                first.CloseDocument();
            }
        }

        [Fact]
        public void AFileWithTheReadOnlyAttribute_IsAskedAbout()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                File.SetAttributes(path, FileAttributes.ReadOnly);

                try
                {
                    var asked = new List<string>();
                    MainViewModel model = Window(folder, true, asked);

                    Assert.True(model.Open(path));

                    Assert.Equal(path + " is currently in use or is read-only.", Assert.Single(asked));
                    Assert.True(model.Document.IsReadOnly);
                    Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
                }
                finally
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                }
            }
        }

        [Fact]
        public void OpenReadOnly_AsksNothing_AndHoldsNothing_AndAReloadStaysReadOnly()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel model = Window(folder);

                Assert.True(model.Open(path, readOnly: true));

                Assert.True(model.Document.IsReadOnly);
                Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
                Assert.True(model.Reload(path));
                Assert.True(model.Document.IsReadOnly);
                Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
            }
        }

        [Fact]
        public void APluginsOpen_NeverAsks_AndCanOpenReadOnly()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                string other = Drawing(folder, "other.dwg");
                MainViewModel first = Window(folder);
                first.Open(path);
                MainViewModel second = Window(folder);
                CadDocuments documents = second.PluginContext().Documents;

                Assert.True(documents.Open(path).IsReadOnly);
                Assert.Contains(Taken(path) + " Opened read-only.", second.History);
                Assert.True(documents.Open(other, readOnly: true).IsReadOnly);
                Assert.False(File.Exists(Path.ChangeExtension(other, ".dwl")));
                first.CloseDocument();
            }
        }

        [Fact]
        public void AWindowThatIsNotToLock_HoldsNothing()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };

                Assert.True(model.Open(path));

                Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OpenedInTheBackground_TheQuestionIsAskedBeforeTheDrawingIsShown(bool answer)
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    string path = Drawing(folder);
                    MainViewModel first = Window(folder);
                    first.Open(path);
                    var asked = new List<string>();
                    MainViewModel second = Window(folder, answer, asked);

                    Task<bool> opened = second.OpenAsync(path);

                    Assert.Equal(answer, Wait(opened));
                    Assert.Equal(Taken(path), Assert.Single(asked));
                    Assert.False(second.IsOpening);
                    Assert.Equal(answer, second.Document?.IsReadOnly ?? false);
                    first.CloseDocument();
                }
            });
        }

        [Fact]
        public void TheQuestion_HasNoThenYes_AndTheDialogCarriesOpenReadOnly()
        {
            OnWindowThread(() =>
            {
                CadQuestionWindow question = CadQuestionWindow.ForOpenReadOnly("D:\\plan.dwg is in use.");
                Button[] buttons = question.Buttons.Children.OfType<Button>().ToArray();

                Assert.Equal(new[] { "No", "Yes" }, buttons.Take(2).Select(b => (string)b.Content));
                Assert.True(buttons[1].IsDefault);
                Assert.True(buttons[0].IsCancel);

                // The Windows dialog is made with its split button, and not shown.
                object dialog = CadOpenDialog.Create(CadWorkspace.BuildOpenDialog(null));
                System.Runtime.InteropServices.Marshal.ReleaseComObject(dialog);
            });
        }

        // What an extension does between the reading of a drawing and its showing: another program takes or writes the file.
        private sealed class Meanwhile : CadWorkspaceExtension
        {
            public Action<CadDocument> Opened { get; set; }

            public override void DocumentOpened(CadDocument document) => Opened?.Invoke(document);
        }

        // AutoCAD holds a drawing it edits to write it, others let read only.
        private static FileStream AsAutoCadHolds(string path) =>
            new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheHoldIsTakenBeforeTheRead_SoThatNobodyTakesOrWritesTheFileMeanwhile(bool background)
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    string path = Drawing(folder);
                    MainViewModel model = Window(folder);
                    Exception refused = null;
                    model.AddExtension(
                        new Meanwhile
                        {
                            Opened = d =>
                            {
                                Assert.True(File.Exists(Path.ChangeExtension(path, ".dwl")));
                                refused = Record.Exception(() => AsAutoCadHolds(path).Dispose());

                                // A sync client sets the time: no reason to say the file was changed.
                                SetTimeOfHeld(path, DateTime.UtcNow.AddHours(1));
                            },
                        }
                    );

                    Assert.True(background ? Wait(model.OpenAsync(path)) : model.Open(path));

                    Assert.IsType<IOException>(refused);
                    Assert.False(model.Document.IsReadOnly);
                    Assert.True(model.CloseDocument());
                    Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
                }
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnOpenThatFails_LetsGo(bool background)
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    string path = folder.WriteText("broken.dwg", "not a drawing");
                    MainViewModel model = Window(folder);

                    Assert.False(background ? Wait(model.OpenAsync(path)) : model.Open(path));

                    Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
                    AsAutoCadHolds(path).Dispose();
                }
            });
        }

        [Fact]
        public void AnExtensionThatThrows_WhileADrawingOpensInTheBackground_LetsItGo()
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    string path = Drawing(folder);
                    MainViewModel model = Window(folder);
                    model.AddExtension(
                        new Meanwhile { Opened = d => throw new InvalidOperationException("The extension's fault.") }
                    );
                    var frame = new DispatcherFrame();
                    Exception thrown = null;
                    Dispatcher.CurrentDispatcher.UnhandledException += (s, e) =>
                    {
                        thrown = e.Exception;
                        e.Handled = true;
                        frame.Continue = false;
                    };
                    var timeout = new DispatcherTimer(
                        TimeSpan.FromSeconds(30),
                        DispatcherPriority.Normal,
                        (s, e) => frame.Continue = false,
                        Dispatcher.CurrentDispatcher
                    );
                    Task<bool> opened = model.OpenAsync(path);
                    Dispatcher.PushFrame(frame);
                    timeout.Stop();

                    Assert.IsType<InvalidOperationException>(thrown);
                    Assert.False(model.IsOpening);
                    Assert.True(opened.IsCompleted);
                    Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
                    AsAutoCadHolds(path).Dispose();
                }
            });
        }

        [Fact]
        public void AStoppedOpening_LetsGo()
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    string path = Drawing(folder);
                    MainViewModel model = Window(folder);
                    Task<bool> opened = model.OpenAsync(path);

                    Assert.True(model.CancelOpening());

                    Assert.False(Wait(opened));
                    Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
                    AsAutoCadHolds(path).Dispose();
                }
            });
        }

        [Fact]
        public void AFileOpenedAtOnceWhileItOpensInTheBackground_IsNotInUseByThisWindow()
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    string path = Drawing(folder);
                    MainViewModel model = Window(folder);
                    CadDocument behind = null;
                    Func<string, IProgress<double>, CancellationToken, CadDocument> read = model.ReadOpening;
                    model.ReadOpening = (p, progress, stop) => behind = read(p, progress, stop);
                    Task<bool> opened = model.OpenAsync(path);

                    Assert.True(model.Open(path));

                    Assert.True(Wait(opened));

                    // The document read in the background and dropped watches no folder.
                    Assert.True(behind == null || behind.Xrefs.IsDisposed);
                    Assert.False(model.Document.IsReadOnly);
                    Assert.True(model.CloseDocument());
                    Assert.False(File.Exists(Path.ChangeExtension(path, ".dwl")));
                }
            });
        }

        [Fact]
        public void AHoldLost_AndTheFileSavedByAnother_SendsThePersonToSaveAs()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel model = Window(folder);
                var shown = new List<string>();
                model.ShowAlert = shown.Add;
                model.Open(path);
                Draw(model.Document);
                model.Document.FileLock.Handle.Close();
                CadDocument other = CadDocument.Open(path);
                Draw(other);
                Draw(other);
                other.Save();
                byte[] theirs = File.ReadAllBytes(path);
                string why = path + " was changed by another program after the hold on it was lost.";

                Assert.False(model.Save());

                Assert.Equal(theirs, File.ReadAllBytes(path));
                Assert.Contains(why, model.History);
                Assert.Equal("Drawing file is write protected.", model.History.Last());
                Assert.Contains("Use Save As", Assert.Single(shown), StringComparison.Ordinal);
                Assert.Equal("plan.dwg - Read Only*", model.Title);
                Assert.True(Row(model, "plan.dwg").IsReadOnly);

                // Read again, it is their drawing, held anew and written like any other.
                Assert.True(model.Reload(path, discardChanges: true));
                Assert.False(model.Document.IsReadOnly);
                Assert.Equal("plan.dwg", model.Title);
                Draw(model.Document);
                Assert.True(model.Save());
                Assert.True(model.CloseDocument());
            }
        }

        [Fact]
        public void AReloadKeepsTheHold_AndOneThatWasLostIsTakenAnew()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel model = Window(folder);
                model.Open(path);

                Assert.True(model.Reload(path));

                Assert.Throws<IOException>(() => AsAutoCadHolds(path).Dispose());
                model.Document.FileLock.Handle.Close();
                CadDocument other = CadDocument.Open(path);
                Draw(other);
                other.Save();

                Assert.True(model.Reload(path));

                Assert.False(model.Document.IsReadOnly);
                Assert.Throws<IOException>(() => AsAutoCadHolds(path).Dispose());
                Draw(model.Document);
                Assert.True(model.Save());
                Assert.True(model.CloseDocument());
                AsAutoCadHolds(path).Dispose();
            }
        }

        [Fact]
        public void SaveAsOverTheReadOnlyDrawingsOwnFile_SaysAutoCadsSentence()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel model = Window(folder);
                var shown = new List<string>();
                model.ShowAlert = shown.Add;
                model.Open(path, readOnly: true);
                Draw(model.Document);

                Assert.False(model.SaveAs(path));

                Assert.Equal("Drawing file is write protected.", model.History.Last());
                Assert.Contains("Use Save As", Assert.Single(shown), StringComparison.Ordinal);
            }
        }

        private static CadDocument Untitled(MainViewModel model, string name)
        {
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric()), name);
            Draw(model.Document);
            return model.Document;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CancelOfASaveAs_WhileClosingAll_StopsTheClosing(bool exit)
        {
            using (var folder = new TestFolder())
            {
                string named = Drawing(folder, "z.dwg");
                MainViewModel model = Window(folder);
                model.AskSaveAll = d => CadSaveChoice.Save;
                // Listed before the drawing with a file, and so saved first.
                Untitled(model, "1");
                Untitled(model, "2");
                model.Open(named);
                Draw(model.Document);
                CadDocument last = model.Document;
                int asked = 0;
                model.SaveAsRequested += (s, e) => asked++;

                Assert.False(exit ? model.AskSaveBeforeExit() : model.CloseAllDocuments());

                Assert.Equal(1, asked);
                Assert.True(last.IsModified);
                Assert.Equal(3, model.OpenDocuments.Count);
                model.AskSaveAll = d => CadSaveChoice.DontSave;
                model.AskSaveChanges = d => CadSaveChoice.DontSave;
                Assert.True(model.CloseAllDocuments());
            }
        }

        [Fact]
        public void ADrawingThatCouldNotBeSaved_IsNamedThoughItIsClosedByTheEnd()
        {
            using (var folder = new TestFolder())
            {
                string held = Drawing(folder, "a.dwg");
                MainViewModel model = Window(folder);
                model.AskSaveAll = d => CadSaveChoice.Save;
                var shown = new List<string>();
                model.ShowAlert = shown.Add;
                model.Open(held, readOnly: true);
                Draw(model.Document);
                CadDocument first = model.Document;
                Untitled(model, "Drawing1");

                // While the second asks for its name, work of the window's thread closes the first.
                model.SaveAsRequested += (s, e) =>
                {
                    model.AskSaveChanges = d => CadSaveChoice.DontSave;
                    model.CloseDocument(first);
                    model.SaveAs(Path.Combine(folder.FullPath, "b.dwg"));
                };

                Assert.False(model.AskSaveBeforeExit());

                Assert.Contains("Not saved: a.dwg.", model.History);
                Assert.StartsWith("Not saved: a.dwg.", Assert.Single(shown), StringComparison.Ordinal);
            }
        }

        [Fact]
        public void ADrawingAnExtensionGivesFromATakenFile_IsReadOnly()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel first = Window(folder);
                first.Open(path);
                MainViewModel second = Window(folder);

                second.OpenDocument(CadDocument.Open(path));

                Assert.True(second.Document.IsReadOnly);
                Assert.Contains(Taken(path) + " Opened read-only.", second.History);
                first.CloseDocument();
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExitAndCloseAll_SaveAllTheyCan_AndNameTheReadOnlyOne(bool exit)
        {
            using (var folder = new TestFolder())
            {
                string held = Drawing(folder, "a.dwg");
                string free = Drawing(folder, "b.dwg");
                MainViewModel model = Window(folder);
                model.AskSaveAll = d => CadSaveChoice.Save;
                var shown = new List<string>();
                model.ShowAlert = shown.Add;
                model.Open(held, readOnly: true);
                Draw(model.Document);
                model.Open(free);
                Draw(model.Document);
                CadDocument writable = model.Document;

                Assert.False(exit ? model.AskSaveBeforeExit() : model.CloseAllDocuments());

                Assert.False(writable.IsModified);
                Assert.Equal(1, CadDocument.Open(free).EntityCount);
                Assert.Contains("Not saved: a.dwg.", model.History);
                Assert.StartsWith("Not saved: a.dwg.", Assert.Single(shown), StringComparison.Ordinal);
                Assert.Contains("Drawing file is write protected.", shown[0], StringComparison.Ordinal);
                model.AskSaveAll = d => CadSaveChoice.DontSave;
                model.AskSaveChanges = d => CadSaveChoice.DontSave;
                Assert.True(model.CloseAllDocuments());
            }
        }

        [Fact]
        public void ASaveOfAReadOnlyDrawing_ShowsTheBoxToAPerson_AndNotToAProgram()
        {
            using (var folder = new TestFolder())
            {
                string path = Drawing(folder);
                MainViewModel model = Window(folder);
                var shown = new List<string>();
                model.ShowAlert = shown.Add;
                model.Open(path, readOnly: true);
                string box =
                    "Drawing file is write protected."
                    + Environment.NewLine
                    + Environment.NewLine
                    + "Use Save As to keep your changes in another file.";

                Assert.False(model.Save());
                Assert.Equal(box, Assert.Single(shown));
                model.Execute("QSAVE");
                Assert.Equal(new[] { box, box }, shown);

                CadDocuments documents = model.PluginContext().Documents;
                Draw(model.Document);
                Assert.Throws<InvalidOperationException>(() => documents.CloseAndSave(model.Document));
                Assert.Equal(2, shown.Count);
                model.AskSaveChanges = d => CadSaveChoice.DontSave;
                model.CloseDocument(model.Document);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheSheetSetManagersOpenReadOnly_OpensReadOnly(bool readOnly)
        {
            using (var folder = new TestFolder())
            {
                string models = Path.Combine(folder.FullPath, "Models");
                Directory.CreateDirectory(models);
                Drawing(folder, Path.Combine("Models", "site.dwg"));
                string set = Path.Combine(folder.FullPath, "Set.dst");
                OpenCAD2D
                    .SheetSets.CadSheetSetFile.Create(set, "Set", null)
                    .Change(s =>
                        s.AddResourceLocation(OpenCAD2D.SheetSets.CadFileReference.FromPath(models, folder.FullPath))
                    );
                MainViewModel model = Window(folder);
                SheetSetManagerViewModel palette = model.SheetSetManager;
                Assert.True(palette.OpenSet(set));
                palette.Tab = "Model Views";

                Assert.True(palette.OpenModelDrawing(palette.ModelRows.First(r => r.Text == "site.dwg"), readOnly));

                Assert.Equal(readOnly, model.Document.IsReadOnly);
                model.CloseDocument();
            }
        }

        [Fact]
        public void TheOpenDialog_IsModalWhileItIsUp()
        {
            OnWindowThread(() =>
            {
                bool modal = false;

                bool chosen = CadOpenDialog.Show(
                    CadWorkspace.BuildOpenDialog(null),
                    null,
                    out string[] files,
                    out bool readOnly,
                    (dialog, owner) =>
                    {
                        modal = System.Windows.Interop.ComponentDispatcher.IsThreadModal;
                        return 1;
                    }
                );

                Assert.False(chosen);
                Assert.True(modal);
                Assert.False(System.Windows.Interop.ComponentDispatcher.IsThreadModal);
            });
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

        private static void OnWindowThread(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        private static bool Wait(Task<bool> opened)
        {
            var frame = new DispatcherFrame();
            opened.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
            var timeout = new DispatcherTimer(
                TimeSpan.FromMinutes(1),
                DispatcherPriority.Normal,
                (s, e) => frame.Continue = false,
                Dispatcher.CurrentDispatcher
            );
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            Assert.True(opened.IsCompleted, "The opening did not end within a minute.");
            return opened.Result;
        }
    }
}
