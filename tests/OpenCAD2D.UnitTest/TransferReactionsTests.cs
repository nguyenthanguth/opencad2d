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
    /// The reactors of AutoLISP that go with a copy (EV-5 round 2), in the order AutoCAD 2021's window gave them (probe ev5, files
    /// <c>gui/ev_run_full.txt</c> and <c>gui/ev_bind_undo.txt</c>): <c>vlr-insert-reactor</c>, <c>vlr-wblock-reactor</c>,
    /// <c>vlr-beginDeepClone</c>, and the xref reactions with the phases of an attach, a reload, a bind, XBIND and a reload that found no file.
    /// A database AutoCAD gives is the symbol VLA in what the callbacks log, and the other drawing's is nil.
    /// </summary>
    public sealed class TransferReactionsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "ev5b-" + Guid.NewGuid().ToString("N")
        );

        public TransferReactionsTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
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

        private static readonly string[] Everything =
        {
            "(vlr-editor-reactor nil '((:vlr-commandWillStart . cb) (:vlr-commandEnded . cb) (:vlr-commandCancelled . cb) (:vlr-commandFailed . cb)))",
            "(vlr-insert-reactor nil '((:vlr-beginInsert . cb) (:vlr-otherInsert . cb) (:vlr-endInsert . cb) (:vlr-abortInsert . cb)))",
            "(vlr-wblock-reactor nil '((:vlr-wblockNotice . cb) (:vlr-beginWblock . cb) (:vlr-beginWblockId . cb) (:vlr-beginWblockPt . cb) (:vlr-otherWblock . cb) (:vlr-endWblock . cb) (:vlr-abortWblock . cb)))",
            "(vlr-deepclone-reactor nil '((:vlr-beginDeepClone . cb) (:vlr-beginDeepCloneXlation . cb) (:vlr-endDeepClone . cb) (:vlr-abortDeepClone . cb)))",
            "(vlr-xref-reactor nil '((:vlr-beginAttach . cb) (:vlr-otherAttach . cb) (:vlr-endAttach . cb) (:vlr-abortAttach . cb) (:vlr-beginRestore . cb) (:vlr-endRestore . cb) (:vlr-xrefSubcommandAttachItem . cb) (:vlr-xrefSubcommandOverlayItem . cb) (:vlr-xrefSubcommandReloadItem . cb) (:vlr-xrefSubcommandUnloadItem . cb) (:vlr-xrefSubcommandDetachItem . cb) (:vlr-xrefSubcommandBindItem . cb) (:vlr-xrefSubcommandPathItem . cb)))",
        };

        private static CadCommandSession Reacting(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(session, "(setq log nil)", LogCallback);

            foreach (string reactor in Everything)
            {
                Run(session, reactor);
            }

            return session;
        }

        // The names the callbacks logged, oldest first, each with its parameters as ((:VLR-name p...) ...).
        private static string Log(CadCommandSession session)
        {
            var items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            return LispInterpreter.Print(LispInterpreter.ListOf(items), true);
        }

        // The path a reference saves, which depends on the folder of the test, written SAVED.
        private static string Saved(string log) =>
            System.Text.RegularExpressions.Regex.Replace(
                log,
                "beginAttach VLA \"[^\"]*\"",
                "beginAttach VLA \"SAVED\""
            );

        // Only the names, in order.
        private static string[] Names(CadCommandSession session)
        {
            var items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            return items
                .Select(i => LispInterpreter.Print(((LispCons)i).Car, true).Replace(":VLR-", string.Empty))
                .ToArray();
        }

        private string Grid(string name = "grid", string layer = "GRID", bool withBlock = false)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            if (withBlock)
            {
                var block = new DxfBlockTableRecord { Name = "TAG" };
                database.BlockTable.Add(block);
                block.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0, 0, 1), 2.0));
                database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(5, 5, 0), block));
            }

            database.LayerTable.Add(new DxfLayerTableRecord { Name = layer });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = layer }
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

        [Fact]
        public void AnInsertOfAFile_RaisesBeginInsertBeginDeepCloneOtherInsertTheXlationEndDeepCloneAndEndInsert()
        {
            string file = Grid();
            CadCommandSession session = Reacting(Plan());

            Run(session, "-INSERT", file, P(0, 0), "1", "1", "0");

            Assert.Equal(
                "((:VLR-commandWillStart \"-INSERT\") (:VLR-beginInsert VLA \"grid\" nil) (:VLR-beginDeepClone VLA) (:VLR-otherInsert VLA nil) (:VLR-beginDeepCloneXlation 0) (:VLR-endDeepClone) (:VLR-endInsert VLA) (:VLR-commandEnded \"-INSERT\"))",
                Log(session)
            );
        }

        [Fact]
        public void AWblock_RaisesWblockNoticeBeginDeepCloneTheBeginOfItsKindOtherWblockTheXlationEndDeepCloneAndEndWblock()
        {
            CadDocument document = Plan();
            CadCommandSession session = Reacting(document);
            int box = Convert.ToInt32(document.Database.BlockTable["BOX"].Handle, 16);

            Run(session, "-WBLOCK", Path.Combine(_folder, "all.dwg"), "*");
            Assert.Contains("(:VLR-beginWblock nil VLA)", Log(session));
            Assert.Equal(
                new[]
                {
                    "commandWillStart",
                    "wblockNotice",
                    "beginDeepClone",
                    "beginWblock",
                    "otherWblock",
                    "beginDeepCloneXlation",
                    "endDeepClone",
                    "endWblock",
                    "commandEnded",
                },
                Names(session)
            );
            Run(session, "(setq log nil)");

            Run(session, "-WBLOCK", Path.Combine(_folder, "box.dwg"), "BOX");
            string log = Log(session);
            Assert.Contains("(:VLR-beginWblockId nil VLA " + box + ")", log);
            Assert.Contains("(:VLR-otherWblock nil VLA)", log);
            Assert.Contains("(:VLR-wblockNotice VLA)", log);
            Assert.Contains("(:VLR-beginDeepClone nil)", log);
            Assert.Contains("(:VLR-endWblock nil)", log);
            Run(session, "(setq log nil)");

            Run(session, "-WBLOCK", Path.Combine(_folder, "objects.dwg"), Enter, P(1, 2), new[] { "A1" }, Enter);
            Assert.Contains("(:VLR-beginWblockPt nil VLA (1.0 2.0 0.0))", Log(session));
            Assert.Equal("endWblock", Names(session)[Names(session).Length - 2]);
        }

        [Fact]
        public void AWblockThatCouldNotWriteItsFile_RaisesAbortWblockAndAbortDeepClone_NotTheEnds()
        {
            CadCommandSession session = Reacting(Plan());
            string blocked = Path.Combine(_folder, "blocked");
            File.WriteAllText(blocked, "a file where the folder should be");

            Run(session, "-WBLOCK", Path.Combine(blocked, "all.dwg"), "*");

            string[] names = Names(session);
            Assert.Contains("abortWblock", names);
            Assert.DoesNotContain("endWblock", names);
            Assert.Equal(1, names.Count(n => n == "endDeepClone" || n == "abortDeepClone"));
        }

        [Fact]
        public void AnAttach_RaisesThePhasesBeginAttachTheDeepCloneOtherAttachAndEndAttach_BeforeThePlacingIsAsked()
        {
            string grid = Grid();
            CadCommandSession session = Reacting(Host());
            string full = LispInterpreter.Print(Path.GetFullPath(grid), true);

            Run(session, "-XREF", "A", grid);

            // The placing is not given yet: everything up to the fourth phase but that one has been raised.
            Assert.Equal(
                "((:VLR-commandWillStart \"-XREF\") (:VLR-xrefSubcommandAttachItem 0 nil) (:VLR-xrefSubcommandAttachItem 2 "
                    + full
                    + ") (:VLR-beginAttach VLA \"SAVED\" nil) (:VLR-beginDeepClone VLA) (:VLR-beginDeepCloneXlation 0) (:VLR-endDeepClone) (:VLR-xrefSubcommandAttachItem 3 "
                    + full
                    + ") (:VLR-otherAttach VLA nil) (:VLR-endAttach VLA))",
                Saved(Log(session))
            );

            Run(session, P(0, 0), Enter, Enter, Enter);

            string[] names = Names(session);
            Assert.Equal("commandEnded", names[names.Length - 1]);
            Assert.Equal(
                "(:VLR-xrefSubcommandAttachItem 4 nil)",
                LispInterpreter.Print(LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"))[1], true)
            );
        }

        [Fact]
        public void AnAttachCancelledAtThePlacing_RaisesPhases5And6AfterTheThird_AsAutoCadDid()
        {
            string grid = Grid();
            CadCommandSession session = Reacting(Host());

            Run(session, "-XREF", "A", grid, Esc);

            string log = Log(session);
            Assert.True(
                log.IndexOf("endAttach", StringComparison.OrdinalIgnoreCase)
                    < log.IndexOf("AttachItem 5 nil", StringComparison.Ordinal),
                log
            );
            Assert.EndsWith(
                "(:VLR-xrefSubcommandAttachItem 5 nil) (:VLR-xrefSubcommandAttachItem 6 nil) (:VLR-commandCancelled \"-XREF\"))",
                log
            );
        }

        [Fact]
        public void AReload_RaisesTheOperationBeginAttachTheDeepCloneOtherAttachThePhase3AndEndAttach()
        {
            string grid = Grid();
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            int handle = Convert.ToInt32(document.Database.BlockTable["grid"].Handle, 16);
            Run(session, "(setq log nil)", LogCallback);
            foreach (string reactor in Everything)
            {
                Run(session, reactor);
            }

            Run(session, "-XREF", "R", "grid");

            Assert.Equal(
                "((:VLR-commandWillStart \"-XREF\") (:VLR-xrefSubcommandReloadItem 0 0) (:VLR-xrefSubcommandReloadItem 2 "
                    + handle
                    + ") (:VLR-beginAttach VLA \"SAVED\" nil) (:VLR-beginDeepClone VLA) (:VLR-beginDeepCloneXlation 0) (:VLR-endDeepClone) (:VLR-otherAttach VLA nil) (:VLR-xrefSubcommandReloadItem 3 "
                    + handle
                    + ") (:VLR-endAttach VLA) (:VLR-xrefSubcommandReloadItem 4 0) (:VLR-commandEnded \"-XREF\"))",
                Saved(Log(session))
            );
        }

        [Fact]
        public void AReloadOfAFileThatIsGone_RaisesPhase6AndThen4_AndNoAttach()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            int handle = Convert.ToInt32(document.Database.BlockTable["grid"].Handle, 16);
            File.Delete(grid);
            document.XrefSubCommandAborted += (s, e) => log.Add("Aborted:" + e.Operation);
            document.XrefBeginAttached += (s, e) => log.Add("BeginAttached");
            Run(session, "(setq log nil)", LogCallback);
            foreach (string reactor in Everything)
            {
                Run(session, reactor);
            }

            Run(session, "-XREF", "R", "grid");

            string text = Log(session);
            Assert.Contains(
                "(:VLR-xrefSubcommandReloadItem 0 0) (:VLR-xrefSubcommandReloadItem 2 " + handle + ")",
                text
            );
            Assert.Contains(
                "(:VLR-xrefSubcommandReloadItem 6 " + handle + ") (:VLR-xrefSubcommandReloadItem 4 0)",
                text
            );
            Assert.DoesNotContain("beginAttach", text);
            Assert.Equal(new[] { "Aborted:Reload" }, log);
        }

        [Fact]
        public void ABind_RaisesBeginDeepCloneBeforeThePhase2_AndTheXlationAndEndAfterThePhase3()
        {
            string grid = Grid();
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            int handle = Convert.ToInt32(document.Database.BlockTable["grid"].Handle, 16);
            Run(session, "(setq log nil)", LogCallback);
            foreach (string reactor in Everything)
            {
                Run(session, reactor);
            }

            Run(session, "-XREF", "B", "grid");

            Assert.Equal(
                "((:VLR-commandWillStart \"-XREF\") (:VLR-xrefSubcommandBindItem 0 0) (:VLR-beginDeepClone VLA) (:VLR-xrefSubcommandBindItem 2 "
                    + handle
                    + ") (:VLR-xrefSubcommandBindItem 3 "
                    + handle
                    + ") (:VLR-beginDeepCloneXlation 0) (:VLR-endDeepClone) (:VLR-xrefSubcommandBindItem 4 0) (:VLR-commandEnded \"-XREF\"))",
                Log(session)
            );
        }

        // The handle after a phase of XBIND is the record's here and an id of AutoCAD's own there (42 and 43 where its records were 166 and 1C hex):
        // only the phases are pinned, the number is written H.
        private static string PhasesOnly(string log) =>
            System.Text.RegularExpressions.Regex.Replace(log, "(BindItem [2378]) \\d+\\)", "$1 H)");

        [Fact]
        public void XbindOfALayer_RaisesThePhases8And3WithTheDeepCloneAroundThem()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            document.XrefSubCommandStart += (s, e) => log.Add("Start:" + e.Operation + ":" + string.Join(",", e.Names));
            document.XrefSubCommandEnd += (s, e) => log.Add("End:" + e.Operation);
            document.BeginDeepClone += (s, e) => log.Add("BeginDeepClone");
            document.DeepCloneEnded += (s, e) => log.Add("DeepCloneEnded");
            Run(session, "(setq log nil)", LogCallback);
            foreach (string reactor in Everything)
            {
                Run(session, reactor);
            }

            Run(session, "-XBIND", "LA", "grid|GRID");

            Assert.Equal(
                "((:VLR-commandWillStart \"-XBIND\") (:VLR-xrefSubcommandBindItem 0 0) (:VLR-beginDeepClone VLA) (:VLR-xrefSubcommandBindItem 8 H) (:VLR-xrefSubcommandBindItem 3 H) (:VLR-beginDeepCloneXlation 0) (:VLR-endDeepClone) (:VLR-xrefSubcommandBindItem 4 0) (:VLR-commandEnded \"-XBIND\"))",
                PhasesOnly(Log(session))
            );
            Assert.Equal(new[] { "Start:Bind:grid|GRID", "BeginDeepClone", "DeepCloneEnded", "End:Bind" }, log);
        }

        [Fact]
        public void XbindOfABlock_RaisesThePhases7And3WithTheDeepCloneAroundThem()
        {
            string grid = Grid(withBlock: true);
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            document.XrefSubCommandStart += (s, e) => log.Add("Start:" + e.Operation + ":" + string.Join(",", e.Names));
            document.XrefSubCommandEnd += (s, e) => log.Add("End:" + e.Operation);
            Run(session, "(setq log nil)", LogCallback);
            foreach (string reactor in Everything)
            {
                Run(session, reactor);
            }

            Run(session, "-XBIND", "B", "grid|TAG");

            Assert.Equal(
                "((:VLR-commandWillStart \"-XBIND\") (:VLR-xrefSubcommandBindItem 0 0) (:VLR-beginDeepClone VLA) (:VLR-xrefSubcommandBindItem 7 H) (:VLR-xrefSubcommandBindItem 3 H) (:VLR-beginDeepCloneXlation 0) (:VLR-endDeepClone) (:VLR-xrefSubcommandBindItem 4 0) (:VLR-commandEnded \"-XBIND\"))",
                PhasesOnly(Log(session))
            );
            Assert.Equal(new[] { "Start:Bind:grid|TAG", "End:Bind" }, log);
        }

        [Fact]
        public void AReloadWhoseReadThrows_StillEndsTheOperationAborted_WithTheSixthPhaseAndTheFourth()
        {
            string grid = Grid();
            CadDocument document = Host();
            var log = new List<string>();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            document.XrefSubCommandAborted += (s, e) => log.Add("Aborted");
            document.XrefSubCommandEnd += (s, e) => log.Add("End");
            Run(session, "(setq log nil)", LogCallback);
            foreach (string reactor in Everything)
            {
                Run(session, reactor);
            }

            // The file is a folder now: reading it throws where a missing file is only said.
            File.Delete(grid);
            Directory.CreateDirectory(grid);

            Run(session, "-XREF", "R", "grid");

            Assert.Equal(new[] { "Aborted" }, log);
            Assert.Contains("(:VLR-xrefSubcommandReloadItem 4 0)", Log(session));
        }

        [Fact]
        public void TheInsertAndWblockEventsOfCSharp_AreTheSameMomentsAsTheReactors_BeginDeepCloneFirst()
        {
            // For a wblock of objects: BeginDeepClone, then BeginWblockSelectedObjects, as wblockNotice, beginDeepClone, beginWblockPt are.
            CadDocument document = Plan();
            var log = new List<string>();
            document.BeginDeepClone += (s, e) => log.Add("deep");
            document.BeginWblockSelectedObjects += (s, e) => log.Add("wblock");
            CadCommandSession session = Session(document);

            Run(session, "-WBLOCK", Path.Combine(_folder, "o.dwg"), Enter, P(0, 0), new[] { "A1" }, Enter);

            Assert.Equal(new[] { "deep", "wblock" }, log);
        }
    }
}
