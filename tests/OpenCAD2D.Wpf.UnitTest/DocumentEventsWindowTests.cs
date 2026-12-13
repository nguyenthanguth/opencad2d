using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The events of the drawings open (EV-3) as the window raises them: a drawing opened, shown, closed, read again from its file,
    /// the order of the events, the list while they are raised, a veto of the app's quit, the idle of the window's thread, and the
    /// order against the command events of CLOSE.
    /// </summary>
    public sealed class DocumentEventsWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // Writes every event of the window's drawings to the list, in order, as Name:Title, with the list and the active drawing
        // the handler saw where that tells something (the destruction).
        private static List<string> Listen(MainViewModel model)
        {
            var log = new List<string>();
            CadDocuments documents = model.PluginDocuments;
            documents.DocumentCreated += (s, e) => log.Add("Created:" + e.Document.Title);
            documents.DocumentToBeActivated += (s, e) => log.Add("ToBeActivated:" + e.Document.Title);
            documents.DocumentActivated += (s, e) =>
                log.Add("Activated:" + e.Document.Title + " active=" + documents.Active?.Title);
            documents.DocumentToBeDeactivated += (s, e) => log.Add("ToBeDeactivated:" + e.Document.Title);
            documents.DocumentToBeDestroyed += (s, e) =>
                log.Add("ToBeDestroyed:" + e.Document.Title + " listed=" + documents.Count);
            documents.DocumentDestroyed += (s, e) =>
                log.Add(
                    "Destroyed:"
                        + Path.GetFileName(e.FileName)
                        + " listed="
                        + documents.Count
                        + " active="
                        + (documents.Active?.Title ?? "none")
                );
            return log;
        }

        private static CadDocument Named(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);

        [Fact]
        public void ADrawingShown_RaisesToBeActivatedThenCreatedThenActivated_AndTheDrawingShownBeforeToBeDeactivatedFirst()
        {
            var model = new MainViewModel();
            List<string> log = Listen(model);
            CadDocument first = Named("first.dxf");
            CadDocument second = Named("second.dxf");

            model.OpenDocument(first);
            model.OpenDocument(second);

            Assert.Equal(
                new[]
                {
                    "ToBeActivated:first.dxf",
                    "Created:first.dxf",
                    "Activated:first.dxf active=first.dxf",
                    "ToBeDeactivated:first.dxf",
                    "ToBeActivated:second.dxf",
                    "Created:second.dxf",
                    "Activated:second.dxf active=second.dxf",
                },
                log
            );
        }

        [Fact]
        public void ADrawingOpenedFromAFile_RaisesTheSameEventsWithItsFileName()
        {
            var model = new MainViewModel();
            List<string> log = Listen(model);
            string path = Path.Combine(_folder.FullPath, "room.dxf");
            File.WriteAllText(path, TestFiles.Room(out _, out _).ToText());

            Assert.True(model.Open(path));

            Assert.Equal(
                new[] { "ToBeActivated:room.dxf", "Created:room.dxf", "Activated:room.dxf active=room.dxf" },
                log
            );
        }

        [Fact]
        public void ShowingAnotherDrawing_RaisesTheActivationEventsAndNoCreated_AndShowingTheShownOneRaisesNone()
        {
            var model = new MainViewModel();
            CadDocument first = Named("first.dxf");
            CadDocument second = Named("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);
            List<string> log = Listen(model);

            model.PluginDocuments.Active = first;
            model.PluginDocuments.Active = first;

            Assert.Equal(
                new[]
                {
                    "ToBeDeactivated:second.dxf",
                    "ToBeActivated:first.dxf",
                    "Activated:first.dxf active=first.dxf",
                },
                log
            );
        }

        [Fact]
        public void ClosingADrawingThatIsNotShown_RaisesOnlyToBeDestroyedAndDestroyed()
        {
            var model = new MainViewModel();
            CadDocument first = Named("first.dxf");
            CadDocument second = Named("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);
            List<string> log = Listen(model);

            Assert.True(model.CloseDocument(first));

            Assert.Equal(
                new[] { "ToBeDestroyed:first.dxf listed=2", "Destroyed:first.dxf listed=1 active=second.dxf" },
                log
            );
        }

        [Fact]
        public void ClosingTheShownDrawing_ActivatesTheNextBeforeDestroyedIsRaised()
        {
            var model = new MainViewModel();
            CadDocument first = Named("first.dxf");
            CadDocument second = Named("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);
            List<string> log = Listen(model);

            Assert.True(model.CloseDocument(second));

            Assert.Equal(
                new[]
                {
                    "ToBeDestroyed:second.dxf listed=2",
                    "ToBeActivated:first.dxf",
                    "Activated:first.dxf active=first.dxf",
                    "Destroyed:second.dxf listed=1 active=first.dxf",
                },
                log
            );
        }

        [Fact]
        public void ClosingTheLastDrawing_RaisesDestroyedWithNothingListedOrActive()
        {
            var model = new MainViewModel();
            model.OpenDocument(Named("only.dxf"));
            List<string> log = Listen(model);

            Assert.True(model.CloseDocument());

            Assert.Equal(new[] { "ToBeDestroyed:only.dxf listed=1", "Destroyed:only.dxf listed=0 active=none" }, log);
        }

        [Fact]
        public void TheCloseCommand_RaisesTheDestroyEventsOnceTheCommandHasEnded()
        {
            var model = new MainViewModel();
            model.OpenDocument(Named("one.dxf"));
            model.OpenDocument(Named("two.dxf"));
            List<string> log = Listen(model);
            model.Session.CommandWillStart += (s, e) => log.Add("CommandWillStart:" + e.GlobalCommandName);
            model.Session.CommandEnded += (s, e) => log.Add("CommandEnded:" + e.GlobalCommandName);
            bool requested = false;
            model.CloseRequested += (s, e) => requested = true;

            model.Execute("CLOSE");
            Assert.True(requested);
            log.Add("window closes the drawing");
            Assert.True(model.CloseDocument());

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:CLOSE",
                    "CommandEnded:CLOSE",
                    "window closes the drawing",
                    "ToBeDestroyed:two.dxf listed=2",
                    "ToBeActivated:one.dxf",
                    "Activated:one.dxf active=one.dxf",
                    "Destroyed:two.dxf listed=1 active=one.dxf",
                },
                log
            );
        }

        [Fact]
        public void ADrawingReadAgainFromItsFile_IsDestroyedAndCreatedAgain()
        {
            var model = new MainViewModel();
            string path = Path.Combine(_folder.FullPath, "room.dxf");
            File.WriteAllText(path, TestFiles.Room(out _, out _).ToText());
            Assert.True(model.Open(path));
            List<string> log = Listen(model);

            Assert.True(model.Reload(path));

            Assert.Equal(
                new[]
                {
                    "ToBeDestroyed:room.dxf listed=1",
                    "Destroyed:room.dxf listed=0 active=none",
                    "ToBeActivated:room.dxf",
                    "Created:room.dxf",
                    "Activated:room.dxf active=room.dxf",
                },
                log
            );
        }

        [Fact]
        public void ADrawingGivenUnderTheKeyOfOneWithNoChanges_ReplacesItAndTheOldOneIsDestroyedAfterTheNewIsShown()
        {
            var model = new MainViewModel();
            model.OpenDocument(Named("first.dxf"), "drawing:B1");
            List<string> log = Listen(model);

            model.OpenDocument(Named("second.dxf"), "drawing:B1");

            Assert.Equal(
                new[]
                {
                    "ToBeDestroyed:first.dxf listed=1",
                    "ToBeActivated:second.dxf",
                    "Created:second.dxf",
                    "Activated:second.dxf active=second.dxf",
                    "Destroyed:first.dxf listed=1 active=second.dxf",
                },
                log
            );
        }

        [Fact]
        public void ABeginQuitHandlerThatVetoes_KeepsTheWindowOpenAndTheDrawingsUntouched()
        {
            var model = new MainViewModel();
            CadDocument first = Named("first.dxf");
            model.OpenDocument(first);
            List<string> log = Listen(model);
            int raised = 0;
            model.PluginDocuments.BeginQuit += (s, e) =>
            {
                raised++;
                e.Veto();
            };

            Assert.False(model.ConfirmExit());
            Assert.False(model.AskSaveBeforeExit());

            Assert.Equal(2, raised);
            Assert.Empty(log);
            Assert.Same(first, model.Document);
            Assert.Single(model.RemoteDocuments());
        }

        [Fact]
        public void BeginQuitWithNoVeto_IsRaisedOnceAndTheDrawingsAreLetGoOf()
        {
            var model = new MainViewModel();
            model.OpenDocument(Named("one.dxf"));
            model.OpenDocument(Named("two.dxf"));
            var seen = new List<string>();
            model.PluginDocuments.BeginQuit += (s, e) => seen.Add("BeginQuit listed=" + model.PluginDocuments.Count);
            model.PluginDocuments.DocumentDestroyed += (s, e) => seen.Add("Destroyed:" + e.FileName);

            Assert.True(model.ConfirmExit());

            Assert.Equal(new[] { "BeginQuit listed=2", "Destroyed:one.dxf", "Destroyed:two.dxf" }, seen);
        }

        [Fact]
        public void IdleIsRaisedWhenTheThreadGoesIdleOnlyWhileAHandlerIsAdded()
        {
            var model = new MainViewModel();
            int idles = 0;
            EventHandler handler = (s, e) => idles++;

            ComponentDispatcher.RaiseIdle();
            model.PluginDocuments.Idle += handler;
            ComponentDispatcher.RaiseIdle();
            ComponentDispatcher.RaiseIdle();
            model.PluginDocuments.Idle -= handler;
            ComponentDispatcher.RaiseIdle();

            Assert.Equal(2, idles);
        }

        private static void AddLine(CadDocument document) =>
            Assert.True(
                document
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(
                            document.ModelSpace,
                            new DxfLine(
                                new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                                new GeometryHelper.Geometry.GeoPoint3(10, 10, 0)
                            )
                        )
                    )
                    .Succeeded
            );

        [Fact]
        public void IdleIsHeldBackWhileTheQuestionAboutClosingADrawingIsOpen()
        {
            var model = new MainViewModel();
            CadDocument document = Named("one.dxf");
            model.OpenDocument(document);
            AddLine(document);
            var idles = new List<string>();
            model.PluginDocuments.Idle += (s, e) =>
            {
                idles.Add("idle");

                // What a handler could do, were it called in the message loop of the question.
                model.PluginDocuments.Close(document);
            };
            model.AskSaveChanges = d =>
            {
                ComponentDispatcher.RaiseIdle();
                return CadSaveChoice.DontSave;
            };

            Assert.True(model.CloseDocument(document));

            Assert.Empty(idles);
            Assert.Empty(model.RemoteDocuments());
        }

        [Fact]
        public void IdleIsHeldBackWhileTheQuestionAboutQuittingIsOpen()
        {
            var model = new MainViewModel();
            CadDocument one = Named("one.dxf");
            CadDocument two = Named("two.dxf");
            model.OpenDocument(one);
            model.OpenDocument(two);
            AddLine(one);
            AddLine(two);
            int idles = 0;
            model.PluginDocuments.Idle += (s, e) => idles++;
            model.AskSaveAll = documents =>
            {
                ComponentDispatcher.RaiseIdle();
                return CadSaveChoice.DontSave;
            };

            Assert.True(model.ConfirmExit());
            Assert.Equal(0, idles);

            ComponentDispatcher.RaiseIdle();
            Assert.Equal(1, idles);
        }

        [Fact]
        public void IdleIsHeldBackWhileTheSaveAsDialogOfAClosingDrawingIsOpen()
        {
            var model = new MainViewModel();
            CadDocument document = Named("Drawing1.dwg");
            model.OpenDocument(document);
            AddLine(document);
            var idles = new List<string>();
            model.PluginDocuments.Idle += (s, e) =>
            {
                idles.Add("idle");
                model.PluginDocuments.Close(document);
            };
            model.AskSaveChanges = d => CadSaveChoice.Save;
            model.SaveAsRequested += (s, e) =>
            {
                // The message loop of the Save As dialog.
                ComponentDispatcher.RaiseIdle();
            };

            // The dialog is cancelled, so the drawing is not saved and stays open.
            Assert.False(model.CloseDocument(document));

            Assert.Empty(idles);
            Assert.Single(model.RemoteDocuments());
        }

        [Fact]
        public void AnIdleHandlerThatThrows_IsWrittenToTheLogOncePerHandlerAndTheNextHandlerIsStillCalled()
        {
            var model = new MainViewModel();
            int calls = 0;
            int after = 0;
            model.PluginDocuments.Idle += (s, e) =>
            {
                calls++;
                throw new InvalidOperationException("boom");
            };
            model.PluginDocuments.Idle += (s, e) => after++;

            ComponentDispatcher.RaiseIdle();
            ComponentDispatcher.RaiseIdle();
            ComponentDispatcher.RaiseIdle();

            Assert.Equal(3, calls);
            Assert.Equal(3, after);
            Assert.Equal(1, model.PluginDocuments.IdleHandlersFailed);
        }

        [Fact]
        public void TheDrawingsOfTheWindow_AreTheDocumentsOfEverySessionAndOfThePluginManager()
        {
            using (var folder = new TestFolder())
            using (
                var plugins = new CadPluginManager(
                    new CadPluginAssemblyLoader(),
                    Path.Combine(folder.FullPath, "plugins"),
                    Path.Combine(folder.FullPath, "plugins.json"),
                    Path.Combine(folder.FullPath, "copies")
                )
            )
            {
                var model = new MainViewModel();
                model.OpenDocument(Named("one.dxf"));

                model.UsePlugins(plugins, loadAtStart: false);

                Assert.Same(model.PluginDocuments, plugins.Documents);
                Assert.Same(model.PluginDocuments, model.Session.Documents);
            }
        }

        [Fact]
        public void TheReactorsOfAutoLispOfADrawing_HearTheEventsOfAnotherDrawingOpened()
        {
            var model = new MainViewModel();
            model.OpenDocument(Named("one.dxf"));
            CadCommandSession session = model.Session;
            model.Execute("(setq log nil)");
            model.Execute(
                "(defun cb (r a) (setq log (cons (substr (vl-princ-to-string (vlr-current-reaction-name)) 6) log)))"
            );
            model.Execute(
                "(vlr-docmanager-reactor nil '((:vlr-documentCreated . cb) (:vlr-documentToBeActivated . cb) (:vlr-documentBecameCurrent . cb) (:vlr-documentToBeDeactivated . cb) (:vlr-documentToBeDestroyed . cb)))"
            );
            var csharp = new List<string>();
            model.PluginDocuments.DocumentCreated += (s, e) => csharp.Add("Created");

            model.OpenDocument(Named("two.dxf"));

            var items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            Assert.Equal(
                new[]
                {
                    "documentToBeDeactivated",
                    "documentToBeActivated",
                    "documentCreated",
                    "documentBecameCurrent",
                },
                items.Select(i => LispInterpreter.Print(i, false)).ToArray()
            );
            Assert.Equal(new[] { "Created" }, csharp);
        }
    }
}
