using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using OpenCAD2D.Plugins;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The events of the drawings open (EV-3): <see cref="CadDocuments.DocumentCreated"/> and the others, the order the handlers and
    /// the reactors of AutoLISP (<c>vlr-docmanager-reactor</c>) hear them in, the list while they are raised, the veto of
    /// <see cref="CadDocuments.BeginQuit"/>, <see cref="CadDocuments.Idle"/> and what a plugin reaches. The window raises them (see
    /// the tests of the window); here a few documents and no window stand for it.
    /// </summary>
    public sealed class DocumentEventsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private sealed class Host : ICadDocumentHost
        {
            public List<CadDocument> Items { get; } = new List<CadDocument>();

            public IReadOnlyList<CadDocument> Documents => Items;

            public CadDocument ActiveDocument { get; set; }

            public CadDocument Open(string path) => null;

            public CadDocument New(string template) => null;

            public void Activate(CadDocument document) => ActiveDocument = document;

            public CadCommandSession SessionOf(CadDocument document) => null;

            public void Save(CadDocument document) { }

            public void Close(CadDocument document) => Items.Remove(document);
        }

        private static CadDocument Named(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);

        // The drawings over a window of two documents, A-101 shown, and a recorder of every event as Name:Title.
        private static CadDocuments Over(out Host host, out CadDocument a, out CadDocument b, List<string> log = null)
        {
            host = new Host();
            a = Named("A-101.dxf");
            b = Named("B-202.dxf");
            host.Items.Add(a);
            host.Items.Add(b);
            host.ActiveDocument = a;
            var documents = new CadDocuments(host, null);

            if (log != null)
            {
                documents.DocumentCreated += (s, e) => log.Add("Created:" + e.Document.Title);
                documents.DocumentToBeActivated += (s, e) => log.Add("ToBeActivated:" + e.Document.Title);
                documents.DocumentActivated += (s, e) => log.Add("Activated:" + e.Document.Title);
                documents.DocumentToBeDeactivated += (s, e) => log.Add("ToBeDeactivated:" + e.Document.Title);
                documents.DocumentToBeDestroyed += (s, e) => log.Add("ToBeDestroyed:" + e.Document.Title);
                documents.DocumentDestroyed += (s, e) => log.Add("Destroyed:" + e.FileName);
            }

            return documents;
        }

        [Fact]
        public void EachEvent_CarriesTheDrawingAndIsRaisedInTheOrderTheHandlersWereAdded()
        {
            var log = new List<string>();
            CadDocuments documents = Over(out _, out CadDocument a, out CadDocument b, log);
            documents.DocumentCreated += (s, e) => log.Add("second:" + e.Document.Title);

            documents.RaiseToBeDeactivated(a);
            documents.RaiseToBeActivated(b);
            documents.RaiseCreated(b);
            documents.RaiseActivated(b);
            documents.RaiseToBeDestroyed(a);

            Assert.Equal(
                new[]
                {
                    "ToBeDeactivated:A-101.dxf",
                    "ToBeActivated:B-202.dxf",
                    "Created:B-202.dxf",
                    "second:B-202.dxf",
                    "Activated:B-202.dxf",
                    "ToBeDestroyed:A-101.dxf",
                },
                log
            );
        }

        [Fact]
        public void DocumentDestroyed_TellsTheFileNameAndTheDrawingIsNoLongerListedOrActiveWhileItRuns()
        {
            CadDocuments documents = Over(out Host host, out CadDocument a, out CadDocument b);
            var seen = new List<string>();
            documents.DocumentToBeDestroyed += (s, e) =>
                seen.Add("ToBeDestroyed listed=" + documents.Count + " active=" + documents.Active.Title);
            documents.DocumentDestroyed += (s, e) =>
                seen.Add(
                    "Destroyed "
                        + e.FileName
                        + " listed="
                        + documents.Count
                        + " active="
                        + (documents.Active?.Title ?? "none")
                        + " has="
                        + documents.Contains(a)
                );

            documents.RaiseToBeDestroyed(a);
            documents.RaiseDestroyed(a);

            Assert.Equal(
                new[]
                {
                    "ToBeDestroyed listed=2 active=A-101.dxf",
                    "Destroyed A-101.dxf listed=1 active=none has=False",
                },
                seen
            );
            Assert.Equal(2, documents.Count);
            Assert.Same(a, documents.Active);
        }

        [Fact]
        public void ADrawingWithNoFile_IsToldDestroyedByItsTitle()
        {
            CadDocuments documents = Over(out _, out _, out _);
            var seen = new List<string>();
            documents.DocumentDestroyed += (s, e) => seen.Add(e.FileName);

            documents.RaiseDestroyed(CadDocument.From(new DxfDatabase("AC1027"), "Drawing1.dwg"));

            Assert.Equal(new[] { "Drawing1.dwg" }, seen);
        }

        [Fact]
        public void AHandlerThatThrows_IsLoggedAndTheNextHandlerIsCalled()
        {
            CadDocuments documents = Over(out _, out CadDocument a, out _);
            var seen = new List<string>();
            documents.DocumentCreated += (s, e) => throw new InvalidOperationException("boom");
            documents.DocumentCreated += (s, e) => seen.Add("next");

            documents.RaiseCreated(a);

            Assert.Equal(new[] { "next" }, seen);
        }

        [Fact]
        public void AHandlerThatTakesItselfOut_IsNotCalledAgainAndTheNextOneIs()
        {
            CadDocuments documents = Over(out _, out CadDocument a, out _);
            var seen = new List<string>();
            EventHandler<CadDocumentEventArgs> once = null;
            once = (s, e) =>
            {
                seen.Add("once");
                documents.DocumentCreated -= once;
            };
            documents.DocumentCreated += once;
            documents.DocumentCreated += (s, e) => seen.Add("always");

            documents.RaiseCreated(a);
            documents.RaiseCreated(a);

            Assert.Equal(new[] { "once", "always", "always" }, seen);
        }

        [Fact]
        public void AHandlerThatChangesWhatIsOpen_IsRefusedWhileTheWindowIsInTheMiddleOfAChange()
        {
            CadDocuments documents = Over(out _, out CadDocument a, out CadDocument b);
            var refused = new List<string>();
            documents.DocumentActivated += (s, e) =>
            {
                refused.Add(Message(() => documents.Open("x.dxf")));
                refused.Add(Message(() => documents.Add()));
                refused.Add(Message(() => documents.Active = b));
                refused.Add(Message(() => documents.Close(a)));
                refused.Add(Message(() => documents.CloseAndDiscard(a)));
                refused.Add(Message(() => documents.CloseAndSave(a)));
                refused.Add("reads " + documents.Count + " " + documents.Active.Title);
            };

            documents.RaiseActivated(a);

            Assert.All(refused.Take(6), m =>
                Assert.EndsWith("from an event handler of the drawings: keep the work for after the event.", m)
            );
            Assert.Equal("reads 2 A-101.dxf", refused[6]);
        }

        private static string Message(Action call)
        {
            try
            {
                call();
                return "no error";
            }
            catch (InvalidOperationException exception)
            {
                return exception.Message;
            }
        }

        [Fact]
        public void BeginQuit_IsVetoedByAnyHandlerAndEveryHandlerIsCalled()
        {
            CadDocuments documents = Over(out _, out _, out _);
            var seen = new List<string>();
            documents.BeginQuit += (s, e) => seen.Add("first vetoed=" + e.IsVetoed);
            documents.BeginQuit += (s, e) =>
            {
                e.Veto();
                seen.Add("second");
            };
            documents.BeginQuit += (s, e) => seen.Add("third vetoed=" + e.IsVetoed);

            Assert.True(documents.RaiseBeginQuit());
            Assert.Equal(new[] { "first vetoed=False", "second", "third vetoed=True" }, seen);
        }

        [Fact]
        public void BeginQuitWithNoHandler_IsNotVetoed()
        {
            Assert.False(Over(out _, out _, out _).RaiseBeginQuit());
        }

        [Fact]
        public void Idle_TellsTheWindowToWatchOnlyWhileAHandlerIsAdded()
        {
            CadDocuments documents = Over(out _, out _, out _);
            var watch = new List<bool>();
            documents.IdleWatcher = on => watch.Add(on);
            var seen = new List<string>();
            EventHandler one = (s, e) => seen.Add("one");
            EventHandler two = (s, e) => seen.Add("two");

            documents.Idle += one;
            documents.Idle += two;
            documents.RaiseIdle();
            documents.Idle -= one;
            documents.Idle -= one;
            documents.RaiseIdle();
            documents.Idle -= two;
            documents.RaiseIdle();

            Assert.Equal(new[] { true, false }, watch);
            Assert.Equal(new[] { "one", "two", "two" }, seen);
        }

        [Fact]
        public void AHandlerOfIdle_MayChangeWhatIsOpen()
        {
            CadDocuments documents = Over(out Host host, out _, out CadDocument b);
            documents.Idle += (s, e) => documents.Active = b;

            documents.RaiseIdle();

            Assert.Same(b, host.ActiveDocument);
        }

        [Fact]
        public void EventsRaisedInsideHandlers_StopAtAFiftyDeepCascadeAndGoOn()
        {
            CadDocuments documents = Over(out _, out CadDocument a, out _);
            int calls = 0;
            documents.DocumentCreated += (s, e) =>
            {
                calls++;
                documents.RaiseCreated(a);
            };

            documents.RaiseCreated(a);

            Assert.Equal(50, calls);
        }

        [Fact]
        public void ASessionWithNoWindow_ListsItsDrawingAndRaisesNothing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var seen = new List<string>();
            session.Documents.DocumentActivated += (s, e) => seen.Add("Activated");
            session.Documents.DocumentCreated += (s, e) => seen.Add("Created");

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Empty(seen);
            Assert.Same(document, session.Documents.Active);
        }

        // ----- AutoLISP -----

        private static CadCommandSession Listening(CadDocuments documents, CadDocument own)
        {
            CadCommandSession session = Session(own);
            session.Documents = documents;
            Run(
                session,
                "(setq log nil)",
                "(defun cb (r a) (setq log (cons (substr (vl-princ-to-string (vlr-current-reaction-name)) 6) log)))",
                "(vlr-docmanager-reactor nil '((:vlr-documentCreated . cb) (:vlr-documentToBeActivated . cb) (:vlr-documentBecameCurrent . cb) (:vlr-documentToBeDeactivated . cb) (:vlr-documentToBeDestroyed . cb)))"
            );
            return session;
        }

        private static string[] LispLog(CadCommandSession session)
        {
            List<object> items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            return items.Select(i => LispInterpreter.Print(i, false)).ToArray();
        }

        [Fact]
        public void TheReactorsOfAutoLisp_HearTheEventsAfterTheHandlersOfCSharpAndWithADrawingObject()
        {
            var log = new List<string>();
            CadDocuments documents = Over(out _, out CadDocument a, out CadDocument b, log);
            CadCommandSession session = Listening(documents, a);
            documents.DocumentToBeActivated += (s, e) => log.Add("csharp sees lisp " + LispLog(session).Length);
            Run(
                session,
                "(defun cb2 (r a) (setq kinds (cons (type (car a)) kinds)))",
                "(setq kinds nil)",
                "(vlr-docmanager-reactor nil '((:vlr-documentCreated . cb2)))"
            );

            documents.RaiseToBeDeactivated(a);
            documents.RaiseToBeActivated(b);
            documents.RaiseCreated(b);
            documents.RaiseActivated(b);
            documents.RaiseToBeDestroyed(a);

            Assert.Equal(
                new[]
                {
                    "documentToBeDeactivated",
                    "documentToBeActivated",
                    "documentCreated",
                    "documentBecameCurrent",
                    "documentToBeDestroyed",
                },
                LispLog(session)
            );
            Assert.Equal("csharp sees lisp 1", log.Single(l => l.StartsWith("csharp", StringComparison.Ordinal)));
            Assert.Equal("(VLA-OBJECT)", LispInterpreter.Print(session.Lisp.GetValue("KINDS"), false));
        }

        [Fact]
        public void TheLockModeReactions_AreNotRaised()
        {
            CadDocuments documents = Over(out _, out CadDocument a, out _);
            CadCommandSession session = Listening(documents, a);
            Run(
                session,
                "(vlr-docmanager-reactor nil '((:vlr-documentLockModeChanged . cb) (:vlr-documentLockModeWillChange . cb)))"
            );

            documents.RaiseActivated(a);

            Assert.Equal(new[] { "documentBecameCurrent" }, LispLog(session));
        }

        [Fact]
        public void AReactorThatIsRemoved_IsNotCalledAndTheSessionStopsListening()
        {
            CadDocuments documents = Over(out _, out CadDocument a, out _);
            CadCommandSession session = Listening(documents, a);

            Run(session, "(vlr-remove-all :vlr-docmanager-reactor)");
            documents.RaiseCreated(a);
            session.RaiseClosing();
            documents.RaiseCreated(a);

            Assert.Empty(LispLog(session));
        }

        // ----- A plugin -----

        /// <summary>A dynamic assembly whose one class implements the application interface and keeps the host it was initialised with in a static field.</summary>
        private static Assembly KeepingApplication(out Func<CadPluginHost> seen)
        {
            AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName("KeepsHost" + Guid.NewGuid().ToString("N")),
                AssemblyBuilderAccess.Run
            );
            ModuleBuilder module = assembly.DefineDynamicModule("main");
            TypeBuilder type = module.DefineType(
                "KeepsHost.Entry",
                TypeAttributes.Public | TypeAttributes.Class,
                typeof(object),
                new[] { typeof(ICadPluginApplication) }
            );
            FieldBuilder field = type.DefineField(
                "Seen",
                typeof(CadPluginHost),
                FieldAttributes.Public | FieldAttributes.Static
            );
            type.DefineDefaultConstructor(MethodAttributes.Public);
            const MethodAttributes body =
                MethodAttributes.Public
                | MethodAttributes.Virtual
                | MethodAttributes.Final
                | MethodAttributes.HideBySig
                | MethodAttributes.NewSlot;
            MethodBuilder initialize = type.DefineMethod(
                "Initialize",
                body,
                typeof(void),
                new[] { typeof(CadPluginHost) }
            );
            ILGenerator il = initialize.GetILGenerator();
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Stsfld, field);
            il.Emit(OpCodes.Ret);
            MethodBuilder terminate = type.DefineMethod("Terminate", body, typeof(void), Type.EmptyTypes);
            terminate.GetILGenerator().Emit(OpCodes.Ret);
            Type made = type.CreateType();
            seen = () => (CadPluginHost)made.GetField("Seen").GetValue(null);
            return assembly;
        }

        [Fact]
        public void APlugin_GetsTheDrawingsOfTheWindowAsItsHostsDocumentsInInitialize()
        {
            var documents = new CadDocuments(new Host(), null);
            Assembly application = KeepingApplication(out Func<CadPluginHost> seen);

            CadPlugin plugin = CadPlugin.MakeFrom("Keeps host", new[] { application }, null, null, documents);

            Assert.Same(documents, seen().Documents);
            Assert.Same(documents, plugin.Host.Documents);
        }

        [Fact]
        public void APluginMadeWithNoWindow_GetsAnEmptyListThatRaisesNothing()
        {
            Assembly application = KeepingApplication(out Func<CadPluginHost> seen);

            CadPlugin plugin = CadPlugin.FromAssemblies("Keeps host", new[] { application });

            Assert.Same(plugin.Host, seen());
            Assert.NotNull(plugin.Host.Documents);
            Assert.Empty(plugin.Host.Documents);
            Assert.False(plugin.Host.Documents.HasWindow);
        }
    }
}
