using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The events of objects and drawings copied (EV-5): the deep clone, insert, wblock and external reference events of a document
    /// and the reactors of AutoLISP that go with them. The order they come in relative to the command's start and end is what
    /// AutoCAD 2021's accoreconsole did (probe ev5 of 2026-12-14); how many times is not pinned where AutoCAD's count is an
    /// implementation detail.
    /// </summary>
    public sealed class TransferEventsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gk", "ev5-" + Guid.NewGuid().ToString("N"));

        public TransferEventsTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            // Ends the routine a test left waiting, so no worker thread outlives its test.
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private const string LogCallback =
            "(defun cb (r a) (setq log (cons (cons (vlr-current-reaction-name) (mapcar '(lambda (x) (if (= (type x) 'VLA-OBJECT) 'VLA x)) a)) log)))";

        private const string EditorCommands =
            "(vlr-editor-reactor nil '((:vlr-commandWillStart . cb) (:vlr-commandEnded . cb) (:vlr-commandCancelled . cb) (:vlr-commandFailed . cb)))";

        private const string DeepCloneReactor =
            "(vlr-deepclone-reactor nil '((:vlr-beginDeepClone . cb) (:vlr-beginDeepCloneXlation . cb) (:vlr-endDeepClone . cb) (:vlr-abortDeepClone . cb)))";

        private const string XrefReactor =
            "(vlr-xref-reactor nil '((:vlr-xrefSubcommandAttachItem . cb) (:vlr-xrefSubcommandOverlayItem . cb) (:vlr-xrefSubcommandReloadItem . cb) (:vlr-xrefSubcommandUnloadItem . cb) (:vlr-xrefSubcommandDetachItem . cb) (:vlr-xrefSubcommandBindItem . cb) (:vlr-xrefSubcommandPathItem . cb)))";

        // A session whose handlers of C# add one entry to the list for each command event and each event of the family, in
        // the order they are raised.
        private static CadCommandSession Listening(CadDocument document, List<string> log)
        {
            CadCommandSession session = Session(document);
            session.CommandWillStart += (s, e) => log.Add("CommandWillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => log.Add("CommandEnded:" + e.GlobalCommandName);
            session.CommandCancelled += (s, e) => log.Add("CommandCancelled:" + e.GlobalCommandName);
            document.BeginDeepClone += (s, e) => log.Add("BeginDeepClone:" + string.Join(",", e.SourceHandles));
            document.BeginDeepCloneTranslation += (s, e) => log.Add("BeginDeepCloneTranslation");
            document.DeepCloneEnded += (s, e) => log.Add("DeepCloneEnded");
            document.DeepCloneAborted += (s, e) => log.Add("DeepCloneAborted");
            document.BeginInsert += (s, e) => log.Add("BeginInsert:" + e.BlockName);
            document.InsertEnded += (s, e) => log.Add("InsertEnded:" + e.BlockName);
            document.InsertAborted += (s, e) => log.Add("InsertAborted");
            document.BeginWblockBlock += (s, e) => log.Add("BeginWblockBlock:" + e.BlockName);
            document.BeginWblockSelectedObjects += (s, e) =>
                log.Add("BeginWblockSelectedObjects:" + string.Join(",", e.Handles));
            document.BeginWblockEntireDatabase += (s, e) => log.Add("BeginWblockEntireDatabase");
            document.WblockEnded += (s, e) => log.Add("WblockEnded");
            document.WblockAborted += (s, e) => log.Add("WblockAborted");
            document.XrefSubCommandStart += (s, e) =>
                log.Add("XrefSubCommandStart:" + e.Operation + ":" + string.Join(",", e.Names));
            document.XrefSubCommandEnd += (s, e) => log.Add("XrefSubCommandEnd:" + e.Operation);
            document.XrefSubCommandAborted += (s, e) => log.Add("XrefSubCommandAborted:" + e.Operation);
            document.XrefBeginAttached += (s, e) => log.Add("XrefBeginAttached:" + e.Name);
            document.XrefAttachEnded += (s, e) => log.Add("XrefAttachEnded:" + e.Name);
            document.XrefAttachAborted += (s, e) => log.Add("XrefAttachAborted:" + e.Name);
            document.XrefBeginRestore += (s, e) => log.Add("XrefBeginRestore:" + e.Name);
            document.XrefRestoreEnded += (s, e) => log.Add("XrefRestoreEnded:" + e.Name);
            document.XrefRestoreAborted += (s, e) => log.Add("XrefRestoreAborted:" + e.Name);
            return session;
        }

        // What the callbacks of the reactors logged, oldest first, as ((:VLR-name parameter...) ...).
        private static string Reactions(CadCommandSession session)
        {
            var items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            return LispInterpreter.Print(LispInterpreter.ListOf(items), true);
        }

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        // A session with the callback `cb` that logs what a reactor is given, and the reactors made from the forms given.
        private static CadCommandSession Reacting(CadDocument document, params string[] reactors)
        {
            CadCommandSession session = Session(document);
            Run(session, "(setq log nil)", LogCallback);

            foreach (string reactor in reactors)
            {
                Run(session, reactor);
            }

            return session;
        }

        private string Grid(string name = "grid")
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "0" }
            );
            string path = Path.Combine(_folder, name + ".dxf");
            database.Save(path);
            return path;
        }

        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 500, 0)));
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        #region Deep clone

        [Fact]
        public void ACopy_RaisesTheDeepCloneEventsBetweenTheCommandsStartAndEnd_WithTheObjectsAndTheirCopies()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadIdMappingEventArgs begun = null;
            CadIdMappingEventArgs translated = null;
            CadCommandSession session = Listening(document, log);
            document.ObjectAppended += (s, e) => log.Add("ObjectAppended");
            document.BeginDeepClone += (s, e) => begun = e;
            document.BeginDeepCloneTranslation += (s, e) => translated = e;

            Run(session, "COPY", new[] { "A1" }, Enter, "0,0", "0,5", Enter);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:COPY",
                    "BeginDeepClone:A1",
                    "ObjectAppended",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "CommandEnded:COPY",
                },
                log
            );
            Assert.Empty(begun.CloneHandles);
            Assert.Equal(new[] { "A1" }, translated.SourceHandles);
            string copy = Assert.Single(translated.CloneHandles);
            Assert.NotNull(document.FindEntity(copy));
        }

        [Fact]
        public void ACopyMadeTwice_RaisesAPairForEachCopy_AndAMoveNone()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "COPY", new[] { "A1" }, Enter, "0,0", "0,5", "0,10", Enter);

            Assert.Equal(2, log.Count(l => l == "DeepCloneEnded"));
            log.Clear();

            Run(session, "MOVE", new[] { "A1" }, Enter, "0,0", "1,1");

            Assert.Equal(new[] { "CommandWillStart:MOVE", "CommandEnded:MOVE" }, log);
        }

        [Fact]
        public void AMirrorThatKeepsTheSource_IsADeepCloneToo()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "MIRROR", new[] { "A1" }, Enter, "50,0", "50,10", "_N");

            Assert.Equal(1, log.Count(l => l == "DeepCloneEnded"));
            Assert.True(log.IndexOf("BeginDeepClone:A1") > log.IndexOf("CommandWillStart:MIRROR"));
            Assert.True(log.IndexOf("DeepCloneEnded") < log.IndexOf("CommandEnded:MIRROR"));
        }

        [Fact]
        public void TheReactorsOfAutoLisp_HearBeginDeepCloneBeginDeepCloneXlationAndEndDeepClone_AfterTheHandlersOfCSharp()
        {
            CadDocument document = Plan();
            CadCommandSession session = Reacting(document, EditorCommands, DeepCloneReactor);
            document.DeepCloneEnded += (s, e) => session.Write("from-csharp");
            Run(session, "(defun cbw (r a) (princ \"from-lisp\"))");
            Run(session, "(vlr-deepclone-reactor nil '((:vlr-endDeepClone . cbw)))");

            Run(session, "COPY", new[] { "A1" }, Enter, "0,0", "0,5", Enter);

            Assert.Equal(
                "((:VLR-commandWillStart \"COPY\") (:VLR-beginDeepClone VLA) (:VLR-beginDeepCloneXlation 0) (:VLR-endDeepClone) (:VLR-commandEnded \"COPY\"))",
                Reactions(session)
            );
            string[] lines = Lines(session);
            Assert.True(
                Array.IndexOf(lines, "from-csharp") < Array.IndexOf(lines, "from-lisp"),
                string.Join("|", lines)
            );
        }

        [Fact]
        public void ABlockMade_IsDeepCloned_AndABlockOfTheDrawingInserted_IsNot()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "-BLOCK", "B1", P(0, 0), new[] { "A1" }, Enter);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-BLOCK",
                    "BeginDeepClone:A1",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "CommandEnded:-BLOCK",
                },
                log
            );
            log.Clear();

            Run(session, "-INSERT", "B1", P(50, 50), "1", "1", "0");

            Assert.Equal(new[] { "CommandWillStart:-INSERT", "CommandEnded:-INSERT" }, log);
        }

        #endregion

        #region Insert and wblock

        [Fact]
        public void AnInsertOfAFile_RaisesBeginInsertTheDeepCloneAndInsertEnded_InsideTheCommand()
        {
            string file = Grid();
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            CadInsertEventArgs begun = null;
            document.BeginInsert += (s, e) => begun = e;

            Run(session, "-INSERT", file, P(0, 0), "1", "1", "0");

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-INSERT",
                    "BeginInsert:grid",
                    "BeginDeepClone:",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "InsertEnded:grid",
                    "CommandEnded:-INSERT",
                },
                log
            );
            Assert.Equal("grid", begun.BlockName);
            Assert.Equal(Path.GetFullPath(file), Path.GetFullPath(begun.FileName));
        }

        [Fact]
        public void AnInsertOfAFileThatIsNotThere_RaisesNoInsertEvent()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "-INSERT", Path.Combine(_folder, "nothing.dxf"), P(0, 0), "1", "1", "0");

            Assert.DoesNotContain(log, l => l.StartsWith("BeginInsert", StringComparison.Ordinal));
        }

        [Fact]
        public void AWblockOfABlock_RaisesBeginWblockBlockTheDeepCloneAndWblockEnded_TheFileInPlaceAtTheEnd()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            string file = Path.Combine(_folder, "box.dwg");
            bool existed = true;
            document.WblockEnded += (s, e) => existed = File.Exists(file);
            CadWblockEventArgs begun = null;
            document.BeginWblockBlock += (s, e) => begun = e;

            Run(session, "-WBLOCK", file, "BOX");

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-WBLOCK",
                    "BeginDeepClone:",
                    "BeginWblockBlock:BOX",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "WblockEnded",
                    "CommandEnded:-WBLOCK",
                },
                WithoutBlockHandles(log)
            );
            Assert.True(existed);
            Assert.Equal("BOX", begun.BlockName);
            Assert.Equal(file, begun.FileName);
        }

        // The deep clone of a block lists the handles of the block's own entities, which the test does not pin: the empty list stands for them.
        private static string[] WithoutBlockHandles(List<string> log) =>
            log.Select(l => l.StartsWith("BeginDeepClone:", StringComparison.Ordinal) ? "BeginDeepClone:" : l)
                .ToArray();

        [Fact]
        public void AWblockOfObjects_RaisesBeginWblockSelectedObjectsWithTheirHandles_AndOfTheWholeDrawingTheDeepCloneToo()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            CadWblockEventArgs begun = null;
            document.BeginWblockSelectedObjects += (s, e) => begun = e;

            Run(session, "-WBLOCK", Path.Combine(_folder, "objects.dwg"), Enter, P(0, 0), new[] { "A1" }, Enter);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-WBLOCK",
                    "BeginDeepClone:A1",
                    "BeginWblockSelectedObjects:A1",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "WblockEnded",
                    "CommandEnded:-WBLOCK",
                },
                log.Where(l => l != "ObjectAppended").ToArray()
            );
            Assert.Equal(new[] { "A1" }, begun.Handles);
            log.Clear();

            Run(session, "-WBLOCK", Path.Combine(_folder, "all.dwg"), "*");

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-WBLOCK",
                    "BeginDeepClone:",
                    "BeginWblockEntireDatabase",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "WblockEnded",
                    "CommandEnded:-WBLOCK",
                },
                log
            );
        }

        [Fact]
        public void AWblockThatCouldNotWriteItsFile_RaisesWblockAbortedInPlaceOfWblockEnded()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            string blocked = Path.Combine(_folder, "blocked");
            File.WriteAllText(blocked, "a file where the folder should be");

            Run(session, "-WBLOCK", Path.Combine(blocked, "all.dwg"), "*");

            Assert.Contains("BeginWblockEntireDatabase", log);
            Assert.Contains("WblockAborted", log);
            Assert.DoesNotContain("WblockEnded", log);

            // The deep clone begun is ended, aborted where the file did not get written: nothing is left begun.
            Assert.Equal(1, log.Count(l => l.StartsWith("BeginDeepClone:", StringComparison.Ordinal)));
            Assert.Equal(1, log.Count(l => l == "DeepCloneEnded" || l == "DeepCloneAborted"));
        }

        [Fact]
        public void CopyClipAndPasteClip_AreAWblockOfTheObjectsAndAnInsertOfTheClipboard_TheFileNull()
        {
            CadDocument document = Plan();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            session.Clipboard = new CadMemoryClipboard();
            CadWblockEventArgs wrote = null;
            CadInsertEventArgs inserted = null;
            document.WblockEnded += (s, e) => wrote = e;
            document.InsertEnded += (s, e) => inserted = e;

            Run(session, "COPYCLIP", new[] { "A1" }, Enter);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:COPYCLIP",
                    "BeginDeepClone:A1",
                    "BeginWblockSelectedObjects:A1",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "WblockEnded",
                    "CommandEnded:COPYCLIP",
                },
                log
            );
            Assert.Null(wrote.FileName);
            log.Clear();

            Run(session, "PASTECLIP", P(1000, 500));

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:PASTECLIP",
                    "BeginInsert:",
                    "BeginDeepClone:",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "InsertEnded:",
                    "CommandEnded:PASTECLIP",
                },
                log
            );
            Assert.Null(inserted.FileName);
        }

        [Fact]
        public void PasteBlock_NamesTheBlockItMadeInInsertEnded()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            session.Clipboard = new CadMemoryClipboard();
            string name = null;
            document.InsertEnded += (s, e) => name = e.BlockName;
            Run(session, "COPYCLIP", new[] { "A1" }, Enter);

            Run(session, "PASTEBLOCK", P(1000, 500));

            Assert.StartsWith("A$C", name, StringComparison.Ordinal);
            Assert.True(document.Database.BlockTable.Has(name));
        }

        #endregion

        #region External references

        [Fact]
        public void AnXrefAttached_RaisesTheOperationTheAttachTheDeepCloneAndTheirEnds_InsideTheCommand()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            CadXrefSubCommandEventArgs started = null;
            document.XrefSubCommandStart += (s, e) => started = e;

            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-XREF",
                    "XrefSubCommandStart:Attach:grid",
                    "XrefBeginAttached:grid",
                    "BeginDeepClone:",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "XrefAttachEnded:grid",
                    "XrefSubCommandEnd:Attach",
                    "CommandEnded:-XREF",
                },
                log
            );
            Assert.Equal(CadXrefOperation.Attach, started.Operation);
            Assert.Equal(Path.GetFullPath(grid), Path.GetFullPath(Assert.Single(started.Paths)));
        }

        [Fact]
        public void AnXrefOverlaid_IsTheSameWithTheOperationOverlay()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "-XREF", "O", grid, P(0, 0), Enter, Enter, Enter);

            Assert.Contains("XrefSubCommandStart:Overlay:grid", log);
            Assert.Contains("XrefSubCommandEnd:Overlay", log);
        }

        [Fact]
        public void AnXrefWhoseFileIsNotThere_RaisesTheStartAndTheAbort_ButNoAttach()
        {
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "-XREF", "A", Path.Combine(_folder, "missing.dxf"));

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-XREF",
                    "XrefSubCommandStart:Attach:missing",
                    "XrefSubCommandAborted:Attach",
                    "CommandEnded:-XREF",
                },
                log
            );
        }

        [Fact]
        public void AnXrefAttachCancelledAtThePlacing_RaisesTheAbort_NotTheEnd()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "-XREF", "A", grid, Esc);

            Assert.Contains("XrefSubCommandStart:Attach:grid", log);
            Assert.Contains("XrefAttachAborted:grid", log);
            Assert.DoesNotContain("XrefAttachEnded:grid", log);
            Assert.Contains("XrefSubCommandAborted:Attach", log);
            Assert.DoesNotContain("XrefSubCommandEnd:Attach", log);
            Assert.True(
                log.IndexOf("XrefSubCommandAborted:Attach") < log.IndexOf("CommandCancelled:-XREF"),
                string.Join("|", log)
            );
        }

        [Fact]
        public void AnXrefReloaded_RaisesTheAttachEventsAndTheDeepClone_AndUnloadedOrDetachedOnlyTheOperation()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            log.Clear();

            Run(session, "-XREF", "R", "grid");

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-XREF",
                    "XrefSubCommandStart:Reload:grid",
                    "XrefBeginAttached:grid",
                    "BeginDeepClone:",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "XrefAttachEnded:grid",
                    "XrefSubCommandEnd:Reload",
                    "CommandEnded:-XREF",
                },
                log
            );
            log.Clear();

            Run(session, "-XREF", "U", "grid");

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-XREF",
                    "XrefSubCommandStart:Unload:grid",
                    "XrefSubCommandEnd:Unload",
                    "CommandEnded:-XREF",
                },
                log
            );
            log.Clear();

            Run(session, "-XREF", "D", "grid");

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-XREF",
                    "XrefSubCommandStart:Detach:grid",
                    "XrefSubCommandEnd:Detach",
                    "CommandEnded:-XREF",
                },
                log
            );
        }

        [Fact]
        public void AnXrefBound_RaisesTheOperationWithTheDeepCloneInsideIt()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            log.Clear();

            Run(session, "-XREF", "B", "grid");

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-XREF",
                    "XrefSubCommandStart:Bind:grid",
                    "BeginDeepClone:",
                    "BeginDeepCloneTranslation",
                    "DeepCloneEnded",
                    "XrefSubCommandEnd:Bind",
                    "CommandEnded:-XREF",
                },
                log
            );
        }

        [Fact]
        public void ARefusedXrefOperation_RaisesNothing_WhereNoReferenceIsNamed()
        {
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);

            Run(session, "-XREF", "R", "nothing");

            Assert.Equal(new[] { "CommandWillStart:-XREF", "CommandEnded:-XREF" }, log);
        }

        [Fact]
        public void TheXrefReactorOfAutoLisp_GetsTheFourPhasesOfAnAttach_NilTheFileTheFileNil()
        {
            string grid = Grid();
            CadCommandSession session = Reacting(Host(), EditorCommands, XrefReactor);

            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);

            string full = LispInterpreter.Print(Path.GetFullPath(grid), true);
            Assert.Equal(
                "((:VLR-commandWillStart \"-XREF\") (:VLR-xrefSubcommandAttachItem 0 nil) (:VLR-xrefSubcommandAttachItem 2 "
                    + full
                    + ") (:VLR-xrefSubcommandAttachItem 3 "
                    + full
                    + ") (:VLR-xrefSubcommandAttachItem 4 nil) (:VLR-commandEnded \"-XREF\"))",
                Reactions(session)
            );
        }

        [Fact]
        public void TheXrefReactorOfAutoLisp_GetsZeroTheBlocksHandleTwiceAndZero_ForReloadUnloadDetachAndBind()
        {
            string grid = Grid();
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            int handle = Convert.ToInt32(document.Database.BlockTable["grid"].Handle, 16);
            Run(session, "(setq log nil)", LogCallback, XrefReactor);

            Run(session, "-XREF", "R", "grid");
            Assert.Equal(
                "((:VLR-xrefSubcommandReloadItem 0 0) (:VLR-xrefSubcommandReloadItem 2 "
                    + handle
                    + ") (:VLR-xrefSubcommandReloadItem 3 "
                    + handle
                    + ") (:VLR-xrefSubcommandReloadItem 4 0))",
                Reactions(session)
            );

            Run(session, "(setq log nil)", "-XREF", "U", "grid");
            Assert.Equal(
                "((:VLR-xrefSubcommandUnloadItem 0 0) (:VLR-xrefSubcommandUnloadItem 2 "
                    + handle
                    + ") (:VLR-xrefSubcommandUnloadItem 3 "
                    + handle
                    + ") (:VLR-xrefSubcommandUnloadItem 4 0))",
                Reactions(session)
            );

            Run(session, "(setq log nil)", "-XREF", "D", "grid");
            Assert.Equal(
                "((:VLR-xrefSubcommandDetachItem 0 0) (:VLR-xrefSubcommandDetachItem 2 "
                    + handle
                    + ") (:VLR-xrefSubcommandDetachItem 3 "
                    + handle
                    + ") (:VLR-xrefSubcommandDetachItem 4 0))",
                Reactions(session)
            );
        }

        [Fact]
        public void TheXrefReactorOfAutoLisp_GetsPhases0And5And6_WhereTheAttachFailed()
        {
            CadCommandSession session = Reacting(Host(), EditorCommands, XrefReactor);

            Run(session, "-XREF", "A", Path.Combine(_folder, "missing.dxf"));

            Assert.Equal(
                "((:VLR-commandWillStart \"-XREF\") (:VLR-xrefSubcommandAttachItem 0 nil) (:VLR-xrefSubcommandAttachItem 5 nil) (:VLR-xrefSubcommandAttachItem 6 nil) (:VLR-commandEnded \"-XREF\"))",
                Reactions(session)
            );
        }

        [Fact]
        public void XrefPath_RaisesTheOperationAndTheReactorWithThePathInThePhases2And3()
        {
            string grid = Grid();
            string other = Grid("other");
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Listening(document, log);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            int handle = Convert.ToInt32(document.Database.BlockTable["grid"].Handle, 16);
            Run(session, "(setq log nil)", LogCallback, XrefReactor);
            log.Clear();

            Run(session, "-XREF", "P", "grid", other);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:-XREF",
                    "XrefSubCommandStart:Path:grid",
                    "XrefSubCommandEnd:Path",
                    "CommandEnded:-XREF",
                },
                log
            );
            string path = LispInterpreter.Print(other, true);
            Assert.Equal(
                "((:VLR-xrefSubcommandPathItem 0 0 nil) (:VLR-xrefSubcommandPathItem 2 "
                    + handle
                    + " "
                    + path
                    + ") (:VLR-xrefSubcommandPathItem 3 "
                    + handle
                    + " "
                    + path
                    + ") (:VLR-xrefSubcommandPathItem 4 0 nil))",
                Reactions(session)
            );
        }

        #endregion

        #region Handlers

        [Fact]
        public void AHandlerThatThrows_IsWrittenToTheCommandLine_AndTheNextHandlerAndTheCommandGoOn()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            bool second = false;
            document.BeginDeepClone += (s, e) => throw new InvalidOperationException("boom");
            document.BeginDeepClone += (s, e) => second = true;

            Run(session, "COPY", new[] { "A1" }, Enter, "0,0", "0,5", Enter);

            Assert.True(second);
            Assert.Contains("; error in event handler: boom", Lines(session));
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count(l => l.Layer == "Steel"));
        }

        [Fact]
        public void AHandler_MayNotEditTheDrawingOrFeedTheCommandLine()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var refused = new List<Exception>();
            document.DeepCloneEnded += (s, e) =>
            {
                try
                {
                    session.Feed("LINE");
                }
                catch (InvalidOperationException exception)
                {
                    refused.Add(exception);
                }

                try
                {
                    document.Undo();
                }
                catch (InvalidOperationException exception)
                {
                    refused.Add(exception);
                }
            };

            Run(session, "COPY", new[] { "A1" }, Enter, "0,0", "0,5", Enter);

            Assert.Equal(2, refused.Count);
            Assert.Contains("event handler", refused[0].Message);
        }

        [Fact]
        public void WithNoHandlerAndNoReactor_NothingHearsTheTransferEvents()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            Assert.False(session.HearsDeepClone);

            document.DeepCloneEnded += (s, e) => { };

            Assert.True(session.HearsDeepClone);
        }

        #endregion
    }
}
