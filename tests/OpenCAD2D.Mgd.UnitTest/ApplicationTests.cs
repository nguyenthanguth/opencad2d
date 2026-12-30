using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The drawings, a drawing and their events.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ApplicationDocumentTests : Drawings
    {
        private readonly FakeHost _host;
        private readonly CadDocuments _documents;

        public ApplicationDocumentTests()
        {
            _host = new FakeHost(Session);
            _documents = new CadDocuments(_host, null) { ReadOnlyOpener = _host.Read };
            Session.Documents = _documents;
            CadCodeHost.ActiveSession = () => _host.SessionOf(_host.ActiveDocument);
            CadCodeHost.Documents = () => _documents;
            MgdHost.Register();
        }

        public override void Dispose()
        {
            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            base.Dispose();
        }

        private static Document Doc => Application.DocumentManager.MdiActiveDocument;

        // A command of plain code, as a tool's [CommandMethod] is.
        private void Run(Action code) =>
            Session.Start(new CadCommand("TOOL", context => CadCodeRun.Body(context, code)));

        [Fact]
        public void The_drawings_are_listed_walked_and_found_by_their_database()
        {
            Assert.Single(Application.DocumentManager.Cast<Document>());
            Assert.Same(Doc, Application.DocumentManager.Cast<Document>().Single());
            Assert.Same(Doc, Application.DocumentManager.GetDocument(Doc.Database));
            using var side = new Database(false, true);
            Assert.Null(Application.DocumentManager.GetDocument(side));
            Assert.Throws<ArgumentNullException>(() => Application.DocumentManager.GetDocument(null));
            var one = new Document[1];
            Application.DocumentManager.CopyTo(one, 0);
            Assert.Same(Doc, one[0]);
            Assert.Throws<ArgumentOutOfRangeException>(() => Application.DocumentManager.CopyTo(new Document[0], 0));
            Assert.Same(Doc, Application.DocumentManager.CurrentDocument);
        }

        [Fact]
        public void A_command_holds_the_drawing_for_writing_and_a_tool_locks_it_as_AutoCAD_says()
        {
            var said = new List<string>();
            Assert.Equal(DocumentLockMode.NotLocked, Doc.LockMode());
            Run(() =>
            {
                said.Add($"{(int)Doc.LockMode()} {(int)Doc.LockMode(true)} {(int)Doc.LockMode(false)}");

                using (Doc.LockDocument())
                {
                    said.Add($"{(int)Doc.LockMode()} {(int)Doc.LockMode(false)}");
                }

                using (Doc.LockDocument(DocumentLockMode.Read, "X", "X", false))
                {
                    said.Add($"{(int)Doc.LockMode()}");
                }

                using (Doc.LockDocument(DocumentLockMode.ExclusiveWrite, "X", "X", false))
                {
                    said.Add($"{(int)Doc.LockMode()}");
                }

                said.Add(Doc.CommandInProgress);
                said.Add(Application.DocumentManager.IsApplicationContext.ToString());
            });

            Assert.Equal(new[] { "4 4 2", "4 2", "32", "64", "TOOL", "False" }, said);
            Assert.True(Application.DocumentManager.IsApplicationContext);
            Assert.Equal(string.Empty, Doc.CommandInProgress);
        }

        [Fact]
        public void The_events_of_a_command_come_in_AutoCADs_order_and_one_that_throws_stops_nothing()
        {
            var told = new List<string>();
            Document doc = Doc;
            CommandEventHandler bad = (s, e) => throw new InvalidOperationException("boom");
            CommandEventHandler will = (s, e) =>
                told.Add($"will {e.GlobalCommandName} '{doc.CommandInProgress}' {ReferenceEquals(s, doc)}");
            CommandEventHandler ended = (s, e) => told.Add("ended " + e.GlobalCommandName);
            CommandEventHandler cancelled = (s, e) => told.Add("cancelled " + e.GlobalCommandName);
            doc.CommandWillStart += bad;
            doc.CommandWillStart += will;
            doc.CommandEnded += ended;
            doc.CommandCancelled += cancelled;
            doc.UnknownCommand += (s, e) => told.Add("unknown " + e.GlobalCommandName);
            doc.LispWillStart += (s, e) => told.Add("lisp " + e.FirstLine);
            doc.LispEnded += (s, e) => told.Add("lisped");

            Session.Start("LINE");
            Session.Feed("0,0");
            Session.Feed("5,5");
            Session.Feed(string.Empty);
            Session.Start("LINE");
            Session.Escape();
            Session.Start("FOOBAR");
            Session.Feed("(car 5)");

            Assert.Equal(
                new[]
                {
                    "will LINE '' True",
                    "ended LINE",
                    "will LINE '' True",
                    "cancelled LINE",
                    "unknown FOOBAR",
                    "lisp (car 5)",
                    "lisped",
                },
                told
            );
            Assert.Contains(Session.History, line => line.Contains("error in event handler: boom"));
        }

        [Theory]
        [InlineData("LINE|0,0|5,5|")]
        [InlineData("(command \"_.LINE\" \"0,0\" \"5,5\" \"\")")]
        public void A_handler_of_a_command_starts_no_command_and_the_command_goes_on(string typed)
        {
            var told = new List<string>();
            Document doc = Doc;
            CommandEventHandler starts = (s, e) =>
            {
                var refused = Assert.Throws<Runtime.Exception>(() =>
                    Application.DocumentManager.ExecuteInCommandContextAsync(_ => Task.CompletedTask, null)
                );
                told.Add(e.GlobalCommandName + " " + refused.ErrorStatus);
                Application.SetSystemVariable("USERI1", (short)1);
            };
            doc.CommandWillStart += starts;
            doc.CommandEnded += starts;

            foreach (string word in typed.Split('|'))
            {
                Session.Feed(word);
            }

            Assert.Equal(new[] { "LINE InvalidContext", "LINE InvalidContext" }, told);
            Assert.Single(Entities());
        }

        [Fact]
        public void A_handler_of_a_drawings_command_line_does_not_close_that_drawing()
        {
            DocumentCollection manager = Application.DocumentManager;
            Document first = Doc;
            Document other = manager.Add(string.Empty);
            manager.MdiActiveDocument = first;
            var told = new List<string>();
            first.LispWillStart += (s, e) =>
            {
                var refused = Assert.Throws<Runtime.Exception>(first.CloseAndDiscard);
                told.Add(refused.ErrorStatus.ToString());
                other.CloseAndDiscard();
                told.Add("other closed");
            };

            Session.Feed("(car '(1))");

            Assert.Equal(new[] { "InvalidContext", "other closed" }, told);
            Assert.Single(manager.Cast<Document>());
        }

        [Fact]
        public void A_handler_that_takes_others_away_as_it_runs_lets_them_run_once_more()
        {
            var told = new List<string>();
            Document doc = Doc;
            CommandEventHandler second = (s, e) => told.Add("second");
            CommandEventHandler added = (s, e) => told.Add("added");
            CommandEventHandler first = null;
            first = (s, e) =>
            {
                told.Add("first");
                doc.CommandEnded -= first;
                doc.CommandEnded -= second;
                doc.CommandEnded += added;
            };
            doc.CommandEnded += first;
            doc.CommandEnded += second;

            Session.Start("REGEN");
            Session.Start("REGEN");

            Assert.Equal(new[] { "first", "second", "added" }, told);
        }

        [Fact]
        public void Handlers_of_a_plugin_that_ends_are_let_go()
        {
            int heard = 0;
            Doc.CommandEnded += (s, e) => heard++;
            CadCodeHost.PluginEnded(new[] { typeof(ApplicationDocumentTests).Assembly });

            Session.Start("REGEN");

            Assert.Equal(0, heard);
        }

        [Fact]
        public void A_variable_typed_by_its_name_is_SETVAR()
        {
            var told = new List<string>();
            Doc.CommandWillStart += (s, e) => told.Add(e.GlobalCommandName);

            Session.Start("USERI4");
            Session.Feed("2");

            Assert.Equal(new[] { "SETVAR" }, told);
        }

        [Fact]
        public void The_selection_changing_is_told()
        {
            int told = 0;
            Append(Db, NewLine(0));
            Doc.ImpliedSelectionChanged += (s, e) => told++;

            Session.Feed("(sssetfirst nil (ssget \"_X\"))");

            Assert.True(told > 0);
        }

        [Fact]
        public void The_drawings_events_are_heard_and_their_documents_given()
        {
            var told = new List<string>();
            DocumentCollectionEventHandler created = (s, e) => told.Add("created " + (e.Document == Doc));
            DocumentCollectionEventHandler activated = (s, e) => told.Add("activated");
            DocumentCollectionEventHandler going = (s, e) => told.Add("going " + (e.Document == Doc));
            DocumentDestroyedEventHandler gone = (s, e) => told.Add("gone " + e.FileName);
            DocumentCollection manager = Application.DocumentManager;
            manager.DocumentCreated += created;
            manager.DocumentActivated += activated;
            manager.DocumentToBeDestroyed += going;
            manager.DocumentDestroyed += gone;

            try
            {
                _documents.RaiseCreated(Document);
                _documents.RaiseActivated(Document);
                _documents.RaiseToBeDestroyed(Document);
                _documents.RaiseDestroyed(Document);
            }
            finally
            {
                manager.DocumentCreated -= created;
                manager.DocumentActivated -= activated;
                manager.DocumentToBeDestroyed -= going;
                manager.DocumentDestroyed -= gone;
            }

            Assert.Equal("created True", told[0]);
            Assert.Equal("activated", told[1]);
            Assert.Equal("going True", told[2]);
            Assert.StartsWith("gone ", told[3]);
        }

        [Fact]
        public void A_close_is_refused_by_a_handler_and_the_next_one_passes()
        {
            var told = new List<string>();
            Document doc = Doc;
            DocumentBeginCloseEventHandler veto = (s, e) => e.Veto();
            doc.BeginDocumentClose += veto;
            doc.CloseAborted += (s, e) => told.Add("aborted");
            doc.CloseWillStart += (s, e) => told.Add("starting");

            Assert.False(CadCodeHost.DocumentClosing(Document));
            doc.BeginDocumentClose -= veto;
            Assert.True(CadCodeHost.DocumentClosing(Document));

            Assert.Equal(new[] { "aborted", "starting" }, told);
        }

        [Fact]
        public void Code_of_the_application_runs_at_once_and_a_command_from_outside_is_one_step()
        {
            var said = new List<string>();
            Application.DocumentManager.ExecuteInApplicationContext(
                data => said.Add($"{data} {Application.DocumentManager.IsApplicationContext}"),
                "D"
            );
            string before = StateButTheSeed();
            DocumentCollection.ExecutionResult result = Application.DocumentManager.ExecuteInCommandContextAsync(
                data =>
                {
                    Append(Db, NewLine(1));
                    Append(Db, NewLine(2));
                    said.Add($"{data} {Application.DocumentManager.IsApplicationContext}");

                    // Its points from a base point show the length and the angle in dynamic input.
                    Assert.True(Session.Current.AsksForCode);
                    return Task.CompletedTask;
                },
                "E"
            );

            Assert.Equal(new[] { "D True", "E False" }, said);
            Assert.True(result.IsCompleted);
            result.GetResult();
            Session.Start("U");
            Assert.Equal(before, StateButTheSeed());

            Run(() =>
            {
                var refused = Assert.Throws<Runtime.Exception>(() =>
                    Application.DocumentManager.ExecuteInCommandContextAsync(_ => Task.CompletedTask, null)
                );
                said.Add(refused.ErrorStatus.ToString());
            });
            Assert.Equal("InvalidContext", said.Last());
        }

        [Fact]
        public void Drawings_are_opened_made_and_closed_through_the_window()
        {
            DocumentCollection manager = Application.DocumentManager;
            string file = Path.Combine(Path.GetTempPath(), "m18-" + Guid.NewGuid().ToString("N") + ".dxf");
            File.WriteAllText(file, "x");

            try
            {
                Document opened = manager.Open(file, true);
                Assert.Equal(2, manager.Count);
                Assert.Equal(new[] { "read " + file }, _host.Said);
                Document made = manager.Add(string.Empty);
                Assert.Equal(3, manager.Count);
                manager.MdiActiveDocument = opened;
                Assert.Same(opened, manager.MdiActiveDocument);
                made.CloseAndDiscard();
                Assert.Equal(2, manager.Count);
                Assert.Throws<ArgumentNullException>(() => manager.MdiActiveDocument = null);
                Assert.Throws<FileNotFoundException>(() => manager.Open(file + ".none"));
                var refused = Assert.Throws<Runtime.Exception>(() => manager.Open(file, false, "secret"));
                Assert.Equal(ErrorStatus.NotImplementedYet, refused.ErrorStatus);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void What_code_run_from_outside_throws_is_said_and_it_waits_for_no_line_of_AutoLISP()
        {
            DocumentCollection.ExecutionResult result = Application.DocumentManager.ExecuteInCommandContextAsync(
                _ => throw new InvalidOperationException("outside boom"),
                null
            );

            Assert.Throws<InvalidOperationException>(result.GetResult);
            Assert.Contains(Session.History, line => line.Contains("; error: outside boom"));

            Session.Feed("(getpoint)");
            var refused = Assert.Throws<Runtime.Exception>(() =>
                Application.DocumentManager.ExecuteInCommandContextAsync(_ => Task.CompletedTask, null)
            );
            Assert.Equal(ErrorStatus.InvalidContext, refused.ErrorStatus);
            Session.Escape();
        }

        [Fact]
        public void CloseAll_closes_none_where_one_has_changes()
        {
            Application.DocumentManager.Add(string.Empty);
            Append(Db, NewLine(0));

            var refused = Assert.Throws<Runtime.Exception>(() => Application.DocumentManager.CloseAll());

            Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
            Assert.Equal(2, Application.DocumentManager.Count);
        }

        [Fact]
        public void A_tool_that_holds_the_drawing_shown_keeps_another_from_being_shown()
        {
            DocumentCollection manager = Application.DocumentManager;
            Document other = manager.Add(string.Empty);
            manager.MdiActiveDocument = manager.Cast<Document>().First(d => d != other);
            var told = new List<bool>();
            DocumentActivationChangedEventHandler changed = (s, e) => told.Add(e.NewValue);
            manager.DocumentActivationChanged += changed;

            try
            {
                manager.DocumentActivationEnabled = false;
                Assert.Throws<Runtime.Exception>(() => manager.MdiActiveDocument = other);
            }
            finally
            {
                manager.DocumentActivationEnabled = true;
                manager.DocumentActivationChanged -= changed;
            }

            manager.MdiActiveDocument = other;
            Assert.Equal(new[] { false, true }, told);
        }

        [Fact]
        public void The_window_and_what_the_app_says_of_itself()
        {
            Assert.Equal(new Version(24, 0, 0, 0), Application.Version);
            Assert.True(Application.IsQuiescent);
            Assert.True(Application.IsInBackgroundMode);
            Assert.False(Application.IsInPlaceServer);
            Assert.Equal("3", Application.EvaluateDiesel("$(+,1,2)"));
            Assert.False(Application.IsFileLocked(Path.Combine(Path.GetTempPath(), "none.m18")));
            Assert.Equal("Drawing", Doc.Window.Text);
            Assert.Equal(IntPtr.Zero, Application.MainWindow.Handle);
            Assert.Throws<Runtime.Exception>(Application.Quit);
            Assert.Equal("OpenCAD2D", HostApplicationServices.Current.Product);
            Assert.Equal("simplex.shx", HostApplicationServices.Current.AlternateFontName);
            Assert.True(HostApplicationServices.Current.IsUrl("http://example.invalid/a.dwg"));
            Assert.False(HostApplicationServices.Current.IsUrl("D:\\a.dwg"));
        }

        // The drawings of a window that shows none.
        internal sealed class FakeHost : ICadDocumentHost
        {
            private readonly List<(CadDocument Document, CadCommandSession Session)> _open = new();
            private CadDocument _active;

            public FakeHost(CadCommandSession first)
            {
                _open.Add((first.Document, first));
                _active = first.Document;
            }

            public List<string> Said { get; } = new();

            public IReadOnlyList<CadDocument> Documents => _open.Select(o => o.Document).ToList();

            public CadDocument ActiveDocument => _active;

            public CadDocument Open(string path)
            {
                Said.Add("open " + path);
                return Add();
            }

            public CadDocument Read(string path)
            {
                Said.Add("read " + path);
                return Add();
            }

            public CadDocument New(string template) => Add();

            private CadDocument Add()
            {
                CadDocument document = CadDocument.From(new DxfDatabase("AC1032"));
                var session = new CadCommandSession(document) { Documents = _open[0].Session.Documents };
                _open.Add((document, session));
                _active = document;
                return document;
            }

            public void Activate(CadDocument document) => _active = document;

            public CadCommandSession SessionOf(CadDocument document) =>
                _open.FirstOrDefault(o => ReferenceEquals(o.Document, document)).Session;

            public void Save(CadDocument document) { }

            public void Close(CadDocument document)
            {
                _open.RemoveAll(o => ReferenceEquals(o.Document, document));
                _active = _open[0].Document;
            }
        }
    }
}
