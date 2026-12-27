using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The faults of the review of the main view model (R9): documents with no file keyed by their title replacing one
    /// another, Save As run on whichever drawing is shown after the status bar pumped the dispatcher, a settings write for each
    /// command, the extensions not told of documents dropped, autosave copies sharing a name, written for a drawing in a
    /// reference edit, rewritten when nothing changed and never removed, and the window closing without letting the drawings go.
    /// </summary>
    public sealed class MainViewModelReviewR9Tests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private sealed class Recorder : CadWorkspaceExtension
        {
            public List<string> Told { get; } = new List<string>();

            public Action<CadDocument> OnOpened { get; set; }

            public override void DocumentOpened(CadDocument document)
            {
                Told.Add("opened " + document.Title);
                OnOpened?.Invoke(document);
            }

            public Action<CadDocument> OnClosed { get; set; }

            public override void DocumentClosed(CadDocument document)
            {
                Told.Add("closed " + document.Title);
                OnClosed?.Invoke(document);
            }
        }

        private static void AddLine(CadDocument document)
        {
            Assert.True(
                document
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)))
                    )
                    .Succeeded
            );
        }

        /// <summary>A room of which a line is not a group code, so that it opens as what could be recovered.</summary>
        private string Damaged(string folder, string name)
        {
            string text = TestFiles.Room(out _, out _).ToText();
            int line = text.IndexOf("100\nAcDbLine\n", StringComparison.Ordinal);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, text.Insert(line, "not a code\n"));
            return path;
        }

        // ----- 1: documents with no file are not replaced by another of the same title -----

        [Fact]
        public void ARecoveredDrawingOpenedTwice_KeepsTheFirstAndItsUnsavedChanges()
        {
            var model = new MainViewModel();
            var recorder = new Recorder();
            model.AddExtension(recorder);
            string path = Damaged(_folder.FullPath, "room.dxf");
            Assert.True(model.Open(path));
            CadDocument first = model.Document;
            AddLine(first);

            Assert.True(model.Open(path));

            Assert.NotSame(first, model.Document);
            Assert.Contains(first, model.UnsavedDocuments);
            Assert.Equal(2, model.RemoteDocuments().Count);
            Assert.DoesNotContain(recorder.Told, t => t.StartsWith("closed", StringComparison.Ordinal));
        }

        [Fact]
        public void TwoRecoveredDrawingsOfOneNameInTwoFolders_AreBothOpenAndNeitherIsToldClosed()
        {
            var model = new MainViewModel();
            var recorder = new Recorder();
            model.AddExtension(recorder);

            Assert.True(model.Open(Damaged(Path.Combine(_folder.FullPath, "a"), "room.dxf")));
            Assert.True(model.Open(Damaged(Path.Combine(_folder.FullPath, "b"), "room.dxf")));

            Assert.Equal(2, model.RemoteDocuments().Count);
            Assert.Equal(new[] { "opened room.dxf (recovered)", "opened room.dxf (recovered 2)" }, recorder.Told);
            Assert.Equal("room.dxf (recovered 2)", model.Document.Title);
        }

        [Fact]
        public void ADocumentGivenUnderTheKeyOfAnotherWithChangesNotSaved_IsListedUnderAKeyOfItsOwn()
        {
            var model = new MainViewModel();
            CadDocument first = CadDocument.From(new DxfDatabase("AC1027"), "Drawing1.dwg");
            model.OpenDocument(first, "drawing:B1");
            AddLine(first);
            CadDocument second = CadDocument.From(new DxfDatabase("AC1027"), "Drawing2.dwg");

            model.OpenDocument(second, "drawing:B1");

            Assert.Same(second, model.Document);
            Assert.Contains(first, model.UnsavedDocuments);
            Assert.Equal(2, model.RemoteDocuments().Count);
        }

        [Fact]
        public void ADocumentMadeAgainUnderTheKeyOfOneWithNoChanges_LetsTheOldOneGo()
        {
            var model = new MainViewModel();
            var recorder = new Recorder();
            model.AddExtension(recorder);
            CadDocument first = CadDocument.From(new DxfDatabase("AC1027"), "first.dxf");
            model.OpenDocument(first, "drawing:B1");
            CadDocument second = CadDocument.From(new DxfDatabase("AC1027"), "second.dxf");

            model.OpenDocument(second, "drawing:B1");

            Assert.Equal(new[] { "closed first.dxf" }, recorder.Told);
            Assert.Equal(new[] { second }, model.RemoteDocuments());
        }

        [Fact]
        public void TestBlockRunTwice_KeepsTheFirstTestWindowDrawing()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var panel = new DxfBlockTableRecord { Name = "PANEL", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(panel);
            panel.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), panel));
            CadDocument document = CadDocument.From(database, "panel.dxf");
            var model = new MainViewModel();
            var recorder = new Recorder();
            model.AddExtension(recorder);
            model.OpenDocument(document);
            model.Execute("-BEDIT");
            model.Execute("PANEL");
            var ribbon = (BlockEditorRibbonViewModel)model.BlockEditorTab.TabContent;
            ribbon.TestBlockCommand.Execute(null);
            CadDocument firstTest = model.Document;
            AddLine(firstTest);
            Assert.True(model.ShowDocument(document));

            ribbon.TestBlockCommand.Execute(null);

            Assert.NotSame(firstTest, model.Document);
            Assert.Equal("Test Block Window - PANEL 2", model.Document.Title);
            Assert.Contains(firstTest, model.UnsavedDocuments);
            Assert.Equal(3, model.RemoteDocuments().Count);
            Assert.DoesNotContain(recorder.Told, t => t.StartsWith("closed", StringComparison.Ordinal));
        }

        [Fact]
        public void ADocumentWithAFileGivenAgainWhileTheFirstHasChanges_IsRefusedNotListedUnderANumberedPath()
        {
            var model = new MainViewModel();
            string path = Path.Combine(_folder.FullPath, "x.dxf");
            CadDocument first = CadDocument.From(new DxfDatabase("AC1027"), path);
            model.OpenDocument(first);
            AddLine(first);
            CadDocument second = CadDocument.From(new DxfDatabase("AC1027"), path);

            model.OpenDocument(second);

            Assert.Same(first, model.Document);
            Assert.Equal(new[] { first }, model.RemoteDocuments());
            Assert.Contains(first, model.UnsavedDocuments);
            Assert.Contains(model.History, l => l.Contains("x.dxf") && l.Contains("changes not saved"));
        }

        [Fact]
        public void ADocumentReplacedUnderItsKey_HasItsCommandEndedBeforeTheExtensionsAreToldItIsClosed()
        {
            var model = new MainViewModel();
            var recorder = new Recorder();
            bool? running = null;
            recorder.OnClosed = d => running = model.SessionOfDocument(d)?.IsRunning;
            model.AddExtension(recorder);
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "first.dxf"), "drawing:B1");
            model.Execute("LINE");
            Assert.True(model.Session.IsRunning);

            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "second.dxf"), "drawing:B1");

            Assert.Equal(false, running);
        }

        [Fact]
        public void AutosaveOfADrawingWhoseOnlyChangeIsItsUcs_WritesTheCopy()
        {
            var model = new MainViewModel();
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            string copy = Path.Combine(_folder.FullPath, "room.autosave.dxf");
            AddLine(model.Document);
            Assert.Equal(new[] { copy }, model.Autosave());
            Assert.Empty(model.Autosave());

            model.Document.Ucs.SetCurrent(CadUcs.InPlane(new GeoPoint2(100, 50), 0.0));

            Assert.True(model.Document.IsModified);
            Assert.Equal(new[] { copy }, model.Autosave());
        }

        // ----- 2: Save As saves the drawing it was asked to save -----

        [Fact]
        public void SaveAs_WhileTheStatusBarPumpsAndAnotherDrawingIsShown_SavesTheDrawingItWasAskedToSave()
        {
            OnWindowThread(() =>
            {
                string a = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
                string b = _folder.Write("b.dxf", TestFiles.Room(out _, out _));
                string saved = Path.Combine(_folder.FullPath, "a2.dwg");
                var model = new MainViewModel { RepaintsProgress = true };
                Assert.True(model.Open(a));
                CadDocument docA = model.Document;
                Assert.True(model.Open(b));
                CadDocument docB = model.Document;
                Assert.True(model.ShowDocument(docA));
                AddLine(docA);

                // Something queued at Normal priority, as the Remote channel's work is, runs in the nested frame of the meter.
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => model.ShowDocument(docB)));
                Assert.True(model.SaveAs(saved));

                Assert.EndsWith("a2.dwg", docA.FileName, StringComparison.OrdinalIgnoreCase);
                Assert.EndsWith("b.dxf", docB.FileName, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(4, CadDocument.Open(saved).EntityCount);
                Assert.NotNull(model.SessionOfDocument(docA));
                Assert.NotNull(model.SessionOfDocument(docB));
                Assert.Equal(2, model.RemoteDocuments().Count);
                Assert.False(docA.IsModified);
            });
        }

        [Fact]
        public void RemoteWorkSentWhileASaveRuns_WaitsForTheSaveToEnd()
        {
            OnWindowThread(() =>
            {
                string a = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
                var model = new MainViewModel { RepaintsProgress = true };
                Assert.True(model.Open(a));
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
                bool ran = false;
                Task sent = null;
                WpfTestSync.WaitForBackgroundPost(
                    () => sent = OwnThread.Run(() => host.Invoke(() => ran = true)),
                    "Remote host Invoke during SaveAs"
                );

                Assert.True(model.SaveAs(Path.Combine(_folder.FullPath, "a2.dxf")));

                Assert.False(ran);
                var frame = new DispatcherFrame();
                sent.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
                var timeout = new DispatcherTimer(
                    TimeSpan.FromSeconds(30),
                    DispatcherPriority.Normal,
                    (s, e) => frame.Continue = false,
                    Dispatcher.CurrentDispatcher
                );
                Dispatcher.PushFrame(frame);
                timeout.Stop();
                Assert.True(sent.IsCompleted);
                Assert.True(ran);
            });
        }

        [Fact]
        public void TheWindowClosedWhileASaveRuns_IsRefusedAndLetsNothingGo()
        {
            OnWindowThread(() =>
            {
                string a = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
                var model = new MainViewModel { RepaintsProgress = true };
                var recorder = new Recorder();
                model.AddExtension(recorder);
                Assert.True(model.Open(a));
                recorder.Told.Clear();
                bool? exit = null;
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => exit = model.ConfirmExit()));

                Assert.True(model.SaveAs(Path.Combine(_folder.FullPath, "a2.dxf")));

                Assert.Equal(false, exit);
                Assert.True(model.HasDocument);
                Assert.Empty(recorder.Told);
            });
        }

        [Fact]
        public void WorkTheWindowPostsWhileASaveRuns_WaitsForTheSaveToEnd()
        {
            OnWindowThread(() =>
            {
                string a = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
                var model = new MainViewModel { RepaintsProgress = true };
                Assert.True(model.Open(a));
                int ran = 0;
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => model.RunWhenNotSaving(() => ran++)));

                Assert.True(model.SaveAs(Path.Combine(_folder.FullPath, "a2.dxf")));

                Assert.Equal(0, ran);
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(() => frame.Continue = false)
                );
                Dispatcher.PushFrame(frame);
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.Equal(1, ran);
                model.RunWhenNotSaving(() => ran++);
                Assert.Equal(2, ran);
            });
        }

        // ----- 3: the settings file is not written for each command -----

        [Fact]
        public void Undo_DoesNotWriteTheSettingsEachTime_TheCommandUseIsKeptWhenTheWindowCloses()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model.Document);
            AddLine(model.Document);
            AddLine(model.Document);
            int written = 0;
            model.SettingsChanged += (s, e) => written++;

            model.Undo();
            model.Undo();
            model.Undo();

            Assert.Equal(0, written);

            model.AskSaveAll = _ => CadSaveChoice.DontSave;
            model.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(model.ConfirmExit());

            Assert.Equal(1, written);
        }

        // ----- 5: a background opening dropped tells the extensions it is closed -----

        [Fact]
        public void AnOpeningStoppedAfterTheFileWasRead_TellsTheExtensionsTheDocumentIsClosed()
        {
            OnWindowThread(() =>
            {
                string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
                var model = new MainViewModel();
                var recorder = new Recorder { OnOpened = d => model.CancelOpening() };
                model.AddExtension(recorder);

                Task<bool> opened = model.OpenAsync(room);
                var frame = new DispatcherFrame();
                opened.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
                Dispatcher.PushFrame(frame);

                Assert.False(opened.Result);
                Assert.Equal(new[] { "opened room.dxf", "closed room.dxf" }, recorder.Told);
            });
        }

        // ----- 6, 7, 8: autosave -----

        [Fact]
        public void AutosaveOfADxfAndATemplateOfOneName_WritesTwoCopies()
        {
            var model = new MainViewModel();
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(model.Open(_folder.Write("plan.dxf", TestFiles.Room(out _, out _))));
            AddLine(model.Document);
            Assert.True(model.Open(_folder.Write("plan.dwt", TestFiles.Room(out _, out _))));
            AddLine(model.Document);

            IReadOnlyList<string> written = model.Autosave();

            Assert.Equal(2, written.Count);
            Assert.Equal(2, written.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Contains(Path.Combine(_folder.FullPath, "plan.autosave.dxf"), written);
            Assert.Contains(Path.Combine(_folder.FullPath, "plan.dwt.autosave.dxf"), written);
        }

        [Fact]
        public void AutosaveLeavesADrawingInAReferenceEditAlone()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var instance = new DxfBlockReference(new GeoPoint3(1000, 0, 0), box);
            database.ModelSpace.AppendEntity(instance);
            var model = new MainViewModel();
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(model.Open(_folder.Write("boxes.dxf", database)));
            CadDocument document = model.Document;
            instance = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.True(document.OpenRefEdit(new[] { instance.Handle }, null).Succeeded);
            AddLine(document);

            Assert.Empty(model.Autosave());
            Assert.False(File.Exists(Path.Combine(_folder.FullPath, "boxes.autosave.dxf")));
        }

        [Fact]
        public void Autosave_WritesAChangedDrawingOnceAndTheCopyIsRemovedBySaveAndByClose()
        {
            var model = new MainViewModel();
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
            string copy = Path.Combine(_folder.FullPath, "room.autosave.dxf");
            Assert.True(model.Open(room));
            AddLine(model.Document);

            Assert.Equal(new[] { copy }, model.Autosave());
            Assert.Empty(model.Autosave());
            Assert.True(File.Exists(copy));

            AddLine(model.Document);
            Assert.Equal(new[] { copy }, model.Autosave());

            Assert.True(model.Save());
            Assert.False(File.Exists(copy));

            AddLine(model.Document);
            Assert.Equal(new[] { copy }, model.Autosave());
            model.AskSaveChanges = d => CadSaveChoice.DontSave;
            Assert.True(model.CloseDocument());
            Assert.False(File.Exists(copy));
        }

        // ----- 9: the window closing lets the drawings go as CLOSE does -----

        [Fact]
        public void TheWindowClosed_TellsTheExtensionsOfEveryDrawingClosed()
        {
            var model = new MainViewModel();
            var recorder = new Recorder();
            model.AddExtension(recorder);
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "b.dxf"));
            recorder.Told.Clear();

            Assert.True(model.ConfirmExit());

            Assert.Equal(
                new[] { "closed a.dxf", "closed b.dxf" },
                recorder.Told.OrderBy(t => t, StringComparer.Ordinal)
            );
            Assert.False(model.HasDocument);
        }

        [Fact]
        public void TheWindowKeptOpenByCancel_LetsNothingGo()
        {
            var model = new MainViewModel();
            var recorder = new Recorder();
            model.AddExtension(recorder);
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model.Document);
            recorder.Told.Clear();
            model.AskSaveAll = list => CadSaveChoice.Cancel;

            Assert.False(model.ConfirmExit());

            Assert.Empty(recorder.Told);
            Assert.True(model.HasDocument);
        }

        /// <summary>Runs a test on an STA thread, as the window's.</summary>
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
    }
}
