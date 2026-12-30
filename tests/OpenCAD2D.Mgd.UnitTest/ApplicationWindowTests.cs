using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Wpf;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The drawings of the app's own view model, on a thread with a real dispatcher and no window.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ApplicationWindowTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m18w-" + Guid.NewGuid().ToString("N"));

        public ApplicationWindowTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            Directory.Delete(_folder, true);
        }

        private MainViewModel Model()
        {
            Hosting.MgdHost.Register();
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
            CadCodeHost.ActiveSession = () => model.Session;
            CadCodeHost.Documents = () => model.PluginDocuments;
            return model;
        }

        private string Drawing(string name)
        {
            string file = Path.Combine(_folder, name);
            new DxfDatabase("AC1032").Save(file);
            return file;
        }

        [Fact]
        public void A_handler_keeps_a_drawing_open_and_the_events_tell_what_comes_and_goes()
        {
            var told = new List<string>();
            MainViewModel model = null;
            Document second = null;
            DocumentCollectionEventHandler created = (s, e) => told.Add("created " + Name(e.Document));
            DocumentCollectionEventHandler activated = (s, e) => told.Add("activated " + Name(e.Document));
            DocumentCollectionEventHandler going = (s, e) => told.Add("going " + Name(e.Document));
            DocumentBeginCloseEventHandler veto = (s, e) => e.Veto();

            static string Name(Document d) => Path.GetFileName(d.Name);

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing("a.dxf"));
                    Application.DocumentManager.DocumentCreated += created;
                    Application.DocumentManager.DocumentActivated += activated;
                    Application.DocumentManager.DocumentToBeDestroyed += going;
                },
                () =>
                {
                    model.Open(Drawing("b.dxf"));
                    second = Application.DocumentManager.MdiActiveDocument;
                    Assert.Equal(2, Application.DocumentManager.Count);
                    second.BeginDocumentClose += veto;
                    Assert.False(model.CloseDocument());
                    Assert.False(model.ConfirmExit());
                    Assert.Equal(2, Application.DocumentManager.Count);
                    second.BeginDocumentClose -= veto;
                    Assert.True(model.CloseDocument());
                },
                () =>
                {
                    Application.DocumentManager.DocumentCreated -= created;
                    Application.DocumentManager.DocumentActivated -= activated;
                    Application.DocumentManager.DocumentToBeDestroyed -= going;
                }
            );

            Assert.Equal(new[] { "created b.dxf", "activated b.dxf", "going b.dxf", "activated a.dxf" }, told);
        }

        [Fact]
        public void A_working_database_set_in_one_drawing_of_the_window_does_not_follow_to_another()
        {
            MainViewModel model = null;
            using var side = new DatabaseServices.Database(true, true);

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.ShowMissingShx = null;
                    model.Open(Drawing("a.dxf"));
                },
                () =>
                {
                    Document first = Application.DocumentManager.MdiActiveDocument;
                    DatabaseServices.HostApplicationServices.WorkingDatabase = side;
                    Assert.Same(side, DatabaseServices.HostApplicationServices.WorkingDatabase);

                    model.Open(Drawing("b.dxf"));
                    Assert.Same(
                        Application.DocumentManager.MdiActiveDocument.Database,
                        DatabaseServices.HostApplicationServices.WorkingDatabase
                    );

                    Application.DocumentManager.MdiActiveDocument = first;
                    Assert.Same(first.Database, DatabaseServices.HostApplicationServices.WorkingDatabase);
                }
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_handler_that_closes_the_drawing_itself_as_it_is_asked_about(bool app)
        {
            MainViewModel model = null;
            DocumentBeginCloseEventHandler closes = (s, e) => ((Document)s).CloseAndDiscard();

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing("d.dxf"));
                },
                () =>
                {
                    model.Open(Drawing("e.dxf"));
                    Application.DocumentManager.MdiActiveDocument.BeginDocumentClose += closes;
                    Assert.True(app ? model.ConfirmExit() : model.CloseDocument());
                    Assert.Equal(app ? 0 : 1, model.PluginDocuments.Count(d => d.FileName != null));
                }
            );
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(3)]
        public void The_app_ends_with_changed_drawings_unless_a_handler_refuses_and_one_that_throws_refuses_nothing(
            int changed
        )
        {
            MainViewModel model = null;
            int asked = 0;
            var told = new List<string>();
            DocumentBeginCloseEventHandler throws = (s, e) => throw new InvalidOperationException("close boom");
            DocumentBeginCloseEventHandler veto = (s, e) => e.Veto();

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.AskSaveChanges = _ => CadSaveChoice.DontSave;
                    model.AskSaveAll = _ =>
                    {
                        asked++;
                        return CadSaveChoice.DontSave;
                    };

                    for (int i = 0; i < 3; i++)
                    {
                        model.Open(Drawing("g" + i + ".dxf"));
                    }
                },
                () =>
                {
                    List<Document> drawings = Application
                        .DocumentManager.Cast<Document>()
                        .Where(d => d.Name.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase) && File.Exists(d.Name))
                        .ToList();
                    Assert.Equal(3, drawings.Count);

                    foreach (Document drawing in drawings.Take(changed))
                    {
                        model
                            .PluginDocuments.SessionFor(model.PluginDocuments.First(d => d.FileName == drawing.Name))
                            .Feed("(setvar \"LTSCALE\" 2.0)");
                    }

                    drawings[1].BeginDocumentClose += throws;
                    drawings[2].BeginDocumentClose += veto;
                    EventHandler quits = (s, e) => told.Add("quits");
                    EventHandler stays = (s, e) => told.Add("stays");
                    Application.QuitWillStart += quits;
                    Application.QuitAborted += stays;
                    Assert.False(model.ConfirmExit());
                    Assert.Equal(0, asked);
                    drawings[2].BeginDocumentClose -= veto;
                    Assert.True(model.ConfirmExit());
                    Application.QuitWillStart -= quits;
                    Application.QuitAborted -= stays;
                }
            );

            Assert.Equal(changed == 0 ? 0 : 1, asked);
            Assert.Equal(new[] { "stays", "quits" }, told);
        }

        [Fact]
        public void Quit_waits_until_no_command_runs()
        {
            MainViewModel model = null;
            int closed = 0;

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing("f.dxf"));
                    model.Session.Start("LINE");
                    CadAppHost.QuitLater(
                        System.Windows.Threading.Dispatcher.CurrentDispatcher,
                        () => model.Session.IsRunning,
                        () => closed++
                    );
                },
                () => System.Threading.Thread.Sleep(150),
                () => { },
                () =>
                {
                    Assert.Equal(0, closed);
                    model.Session.Escape();
                },
                () => System.Threading.Thread.Sleep(150),
                () => System.Threading.Thread.Sleep(150),
                () => Assert.Equal(1, closed)
            );
        }

        [Fact]
        public void A_command_from_outside_waits_for_what_the_code_awaits()
        {
            var said = new List<string>();
            MainViewModel model = null;
            var later = new TaskCompletionSource<bool>();
            DocumentCollection.ExecutionResult result = null;

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing("c.dxf"));
                },
                () =>
                    result = Application.DocumentManager.ExecuteInCommandContextAsync(
                        async _ =>
                        {
                            said.Add("in " + model.Session.IsRunning);
                            await later.Task;
                            said.Add("after " + model.Session.IsRunning);
                        },
                        null
                    ),
                () =>
                {
                    Assert.False(result.IsCompleted);
                    later.SetResult(true);
                },
                () => System.Threading.Thread.Sleep(200),
                () => System.Threading.Thread.Sleep(200),
                () =>
                {
                    Assert.True(result.IsCompleted);
                    Assert.False(model.Session.IsRunning);
                }
            );

            Assert.Equal(new[] { "in True", "after True" }, said);
        }
    }
}
