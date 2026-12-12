using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    /// The object events of a document (EV-2): <see cref="CadDocument.ObjectAppended"/>, <see cref="CadDocument.ObjectModified"/>
    /// and <see cref="CadDocument.ObjectErased"/>, raised once for each entity a step touched, as the reactors of AutoLISP hear it:
    /// what a command, an undo, a redo, a rollback and a program's edit raise, in which order, and what a handler may do.
    /// </summary>
    public sealed class ObjectEventsTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private const string LogCallback = "(defun cb (r a) (setq log (cons (vlr-current-reaction-name) log)))";

        private const string AcdbReactor =
            "(vlr-acdb-reactor nil '((:vlr-objectAppended . cb) (:vlr-objectModified . cb) (:vlr-objectErased . cb) (:vlr-objectUnErased . cb)))";

        // Writes every object event of the document to the list, in order, as Kind:Handle:Cause (Erased and Unerased for the
        // two sides of ObjectErased).
        private static List<string> Listen(CadDocument document, List<string> log = null)
        {
            log = log ?? new List<string>();
            document.ObjectAppended += (s, e) => log.Add("Appended:" + e.Handle + ":" + e.Cause);
            document.ObjectModified += (s, e) => log.Add("Modified:" + e.Handle + ":" + e.Cause);
            document.ObjectErased += (s, e) => log.Add((e.Erased ? "Erased:" : "Unerased:") + e.Handle + ":" + e.Cause);
            return log;
        }

        private static CadDocument LineDrawing(params string[] handles) =>
            CadDocument.From(
                TestDrawings.Drawing(
                    string.Empty,
                    string.Empty,
                    handles.Select((h, i) => TestDrawings.Line(0, i * 10, 100, i * 10, handle: h)).ToArray()
                ),
                "lines.dxf"
            );

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        private static string LispLog(CadCommandSession session)
        {
            var items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            return string.Join(" ", items.Select(i => LispInterpreter.Print(i, false)));
        }

        private static string NewHandle(CadDocument document, params string[] except) =>
            All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).Single(h => !except.Contains(h));

        private static IEnumerable<CadPrompt> AppendThenFail(CadCommandContext c)
        {
            c.Apply(null, s => s.Append(c.Space, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0))));

            if (c != null)
            {
                throw new InvalidOperationException("boom");
            }

            yield break;
        }

        #region What a command raises

        [Fact]
        public void ALineDrawn_RaisesAppendedBetweenTheCommandsWillStartAndEnded()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var log = new List<string>();
            session.CommandWillStart += (s, e) => log.Add("WillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => log.Add("Ended:" + e.GlobalCommandName);
            Listen(document, log);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            string handle = NewHandle(document);
            Assert.Equal(new[] { "WillStart:LINE", "Appended:" + handle + ":Edit", "Ended:LINE" }, log);
        }

        [Fact]
        public void TheEntityOfAnAppendedObject_IsTheEntityNowInTheDrawing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfEntity seen = null;
            document.ObjectAppended += (s, e) => seen = e.Entity;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Same(line, seen);
        }

        [Fact]
        public void AMove_RaisesModifiedForTheEntityMoved()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var log = Listen(document);

            Run(session, "MOVE", new[] { "A1" }, Enter, P(0, 0), P(10, 0));

            Assert.Equal(new[] { "Modified:A1:Edit" }, log);
        }

        [Fact]
        public void ACopy_RaisesAppendedForTheCopyAndNothingForTheSource()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var before = new HashSet<string>(All<DxfEntity>(document.ModelSpace).Select(e => e.Handle));
            var log = Listen(document);

            Run(session, "COPY", new[] { "A1" }, Enter, P(0, 0), P(10, 0), Enter);

            string copy = All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).Single(h => !before.Contains(h));
            Assert.Equal(new[] { "Appended:" + copy + ":Edit" }, log);
        }

        [Fact]
        public void AnErase_RaisesErasedAndTheHandlerReadsTheErasedEntity()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var log = Listen(document);
            bool erasedFlag = false;
            document.ObjectErased += (s, e) => erasedFlag = e.Entity != null && e.Entity.IsErased;

            Run(session, "ERASE", new[] { "A1" }, Enter);

            Assert.Equal(new[] { "Erased:A1:Edit" }, log);
            Assert.True(erasedFlag);
        }

        [Fact]
        public void UAfterAnErase_BringsTheEntityBackAndRedoErasesItAgain()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "ERASE", new[] { "A1" }, Enter);
            var log = Listen(document);
            DxfEntity back = null;
            document.ObjectErased += (s, e) => back = e.Erased ? null : e.Entity;

            Run(session, "U");
            Assert.NotNull(back);
            Assert.False(back.IsErased);
            Run(session, "REDO");

            Assert.Equal(new[] { "Unerased:A1:Undo", "Erased:A1:Redo" }, log);
        }

        [Fact]
        public void AnEntmod_RaisesModified()
        {
            CadCommandSession session = Session(Plan());
            var log = Listen(session.Document);

            Run(
                session,
                "(setq e (handent \"A1\"))",
                "(entmod (subst (cons 11 '(20.0 0.0 0.0)) (assoc 11 (entget e)) (entget e)))"
            );

            Assert.Equal(new[] { "Modified:A1:Edit" }, log);
        }

        #endregion

        #region A second entdel and OOPS

        [Fact]
        public void AnEntdelTwice_ErasesThenAppendsACopyUnderANewHandle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(setq e (entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0))))");
            string first = NewHandle(document);
            var log = Listen(document);

            Run(session, "(entdel e)", "(entdel e)");

            string second = NewHandle(document, first);
            Assert.NotEqual(first, second);
            Assert.Equal(new[] { "Erased:" + first + ":Edit", "Appended:" + second + ":Edit" }, log);
        }

        [Fact]
        public void Oops_AppendsACopyUnderANewHandle()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var before = new HashSet<string>(All<DxfEntity>(document.ModelSpace).Select(e => e.Handle));
            var log = Listen(document);

            Run(session, "ERASE", new[] { "A3" }, Enter, "OOPS");

            string copy = All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).Single(h => !before.Contains(h));
            Assert.Equal(new[] { "Erased:A3:Edit", "Appended:" + copy + ":Edit" }, log);
        }

        #endregion

        #region The existence rule and rollbacks

        [Fact]
        public void AStepThatAddsAndErasesAnEntity_RaisesNothingForIt()
        {
            CadDocument document = Blank();
            var log = Listen(document);

            CadEditResult result = document.ApplyEdit("TEST", null, s =>
            {
                var line = s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0)));
                line.Erase();
                s.Record(new CadEditRecord(CadEditRecordKind.Erased, line.Handle));
            });

            Assert.True(result.Succeeded);
            Assert.Empty(log);
        }

        [Fact]
        public void ALineOfTwoSegments_ItsUndoOptionThenUAndRedo_RaiseTheMatchingEventsForC_AndForLisp()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(setq log nil)", LogCallback, AcdbReactor);
            var log = Listen(document);

            Run(session, "LINE", P(0, 0), P(10, 0), P(10, 20), "U", Enter, "U", "REDO");

            DxfLine kept = Assert.Single(All<DxfLine>(document.ModelSpace));
            var all = new HashSet<string>(log.Select(l => l.Split(':')[1]));
            Assert.Equal(2, all.Count);
            string first = kept.Handle;
            string second = all.Single(h => h != first);
            Assert.Equal(
                new[]
                {
                    "Appended:" + first + ":Edit",
                    "Appended:" + second + ":Edit",
                    "Erased:" + second + ":Edit",
                    "Erased:" + first + ":Undo",
                    "Unerased:" + first + ":Redo",
                },
                log
            );
            Assert.Equal(
                ":VLR-objectAppended :VLR-objectAppended :VLR-objectErased :VLR-objectErased :VLR-objectUnErased",
                LispLog(session)
            );
        }

        [Fact]
        public void AnOffsetThenItsUndoOption_RaisesTheOffsetAppendedAndThenErasedAsARollback()
        {
            CadDocument document = LineDrawing("B1");
            CadCommandSession session = Session(document);
            var log = Listen(document);

            Run(session, "OFFSET", "10", P(50, 0), "M", P(50, 5), "U");

            string made = log[0].Split(':')[1];
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(new[] { "Appended:" + made + ":Edit", "Erased:" + made + ":Rollback" }, log);
            Run(session, Esc);
        }

        [Fact]
        public void ACommandThatThrowsAfterAnAppend_RaisesTheAppendAndThenItsEraseAsARollback()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var log = Listen(document);
            string seen = null;
            document.ObjectAppended += (s, e) => seen = e.Handle;

            session.Start(new CadCommand("BOOM", AppendThenFail));

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.NotNull(seen);
            Assert.Equal(new[] { "Appended:" + seen + ":Edit", "Erased:" + seen + ":Rollback" }, log);
        }

        [Fact]
        public void BcloseDiscardingALine_RaisesTheAppendAndThenItsEraseAsARollback()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "Door" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument document = CadDocument.From(database, "be.dxf");
            CadCommandSession session = Session(document);
            Assert.True(document.OpenBlockEditor("Door").Succeeded);
            var log = Listen(document);

            Run(session, "LINE", P(0, 0), P(5, 5), Enter);
            string seen = log.Single().Split(':')[1];
            Assert.True(document.CloseBlockEditor(false).Succeeded);

            Assert.Equal(new[] { "Appended:" + seen + ":Edit", "Erased:" + seen + ":Rollback" }, log);
        }

        [Fact]
        public void ASaveAndARegen_RaiseNone()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            string path = Path.Combine(Path.GetTempPath(), "ev2-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                document.SaveAs(path);
                var log = Listen(document);

                Run(session, "QSAVE", "REGEN");
                document.Save();

                Assert.Empty(log);
            }
            finally
            {
                File.Delete(path);
            }
        }

        #endregion

        #region Edits outside a command, order and Records

        [Fact]
        public void AnEditOutsideACommand_RaisesWithNoCommandEventsAround()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var log = new List<string>();
            session.CommandWillStart += (s, e) => log.Add("WillStart");
            session.CommandEnded += (s, e) => log.Add("Ended");
            Listen(document, log);

            document.ApplyEdit(
                "Properties",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, "A1", "Layer", "Steel", "0") },
                s => s.Document.FindEntity("A1").Layer = "0"
            );

            Assert.Equal(new[] { "Modified:A1:Edit" }, log);
        }

        [Fact]
        public void ManyEntitiesErased_AreRaisedInTheNumericOrderOfTheirHandles()
        {
            CadDocument document = LineDrawing("10", "9", "1F", "A");
            CadCommandSession session = Session(document);
            var log = Listen(document);

            Run(session, "ERASE", new[] { "1F", "10", "A", "9" }, Enter);

            Assert.Equal(new[] { "Erased:9:Edit", "Erased:A:Edit", "Erased:10:Edit", "Erased:1F:Edit" }, log);
        }

        [Fact]
        public void TheRecordsOfChanged_AreReadOnlyAndSayWhatTheEventsSay()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            ReadOnlyCollection<CadEditRecord> seen = null;
            document.Changed += (s, e) =>
            {
                if (e.Kind == CadChangeKind.Edit)
                {
                    seen = e.Records;
                }
            };
            var log = Listen(document);

            Run(session, "ERASE", new[] { "A1" }, Enter);

            Assert.NotNull(seen);
            Assert.True(((IList<CadEditRecord>)seen).IsReadOnly);
            CadEditRecord record = Assert.Single(seen, r => r.Handle != null);
            Assert.Equal(CadEditRecordKind.Erased, record.Kind);
            Assert.Equal(new[] { "Erased:" + record.Handle + ":Edit" }, log);
        }

        #endregion

        #region An object put in the place of one of its own handle

        private static CadDocument HeavyPolylineDrawing(out string handle)
        {
            var database = new DxfDatabase("AC1027");
            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 100, 0), new GeoPoint3(100, 100, 0), new GeoPoint3(100, 200, 0) },
                0.0,
                false,
                0.0,
                0.0,
                new[] { 0.0, 0.0, 0.0 }
            );
            database.ModelSpace.AppendEntity(heavy);
            handle = heavy.Handle;
            return CadDocument.From(database, "heavy.dxf");
        }

        [Fact]
        public void APeditThatMakesAHeavyPolylineLightweight_RaisesModifiedForItAndNeverAppendedOrErased_AlsoForUAndRedo()
        {
            CadDocument document = HeavyPolylineDrawing(out string handle);
            CadCommandSession session = Session(document);
            var log = Listen(document);

            Run(session, "PLINETYPE", "1", "PEDIT", P(50, 100), "W", "1", Enter);

            Assert.Single(All<DxfPolyline>(document.ModelSpace), p => p.Handle == handle);
            Assert.NotEmpty(log);
            Assert.All(log, line => Assert.Equal("Modified:" + handle + ":Edit", line));
            log.Clear();

            Run(session, "U");
            Assert.Equal(new[] { "Modified:" + handle + ":Undo" }, log);
            log.Clear();

            Run(session, "REDO");
            Assert.Equal(new[] { "Modified:" + handle + ":Redo" }, log);
        }

        [Fact]
        public void APlineAtPlinetypeNought_RaisesAppendedOnceForThePolylineAndModifiedForEachVertexAfter()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINETYPE", "0");
            var log = Listen(document);

            Run(session, "PLINE", P(0, 100), P(100, 100), P(100, 200), Enter);

            string handle = All<DxfPolyline2d>(document.ModelSpace).Single().Handle;
            Assert.Equal("Appended:" + handle + ":Edit", log[0]);
            Assert.True(log.Count >= 2);
            Assert.All(log.Skip(1), line => Assert.Equal("Modified:" + handle + ":Edit", line));
        }

        [Fact]
        public void AJoinAtPlinetypeOne_OfALineIntoAHeavyPolyline_RaisesModifiedForThePolylineAndErasedForTheLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINETYPE", "0", "PLINE", P(0, 0), P(100, 0), P(100, 50), Enter);
            Run(session, "LINE", P(100, 50), P(0, 80), Enter);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            string polyline = All<DxfPolyline2d>(document.ModelSpace).Single().Handle;
            var log = Listen(document);

            Run(session, "PLINETYPE", "1", "JOIN", P(50, 0), Enter, new[] { line }, Enter);

            Assert.Single(All<DxfPolyline>(document.ModelSpace), p => p.Handle == polyline);
            Assert.Equal(
                new[] { "Erased:" + line + ":Edit", "Modified:" + polyline + ":Edit" }.OrderBy(
                    l => l,
                    StringComparer.Ordinal
                ),
                log.OrderBy(l => l, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void AChspace_RaisesModifiedForTheObjectItMovesToTheOtherSpace()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(document.SetViewportView(viewport, P(1000, 500), 1000.0, "ZOOM").Succeeded);
            Assert.True(document.EnterViewport(viewport));
            Run(session, "LINE", P(100, 100), P(600, 300), Enter);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            var log = Listen(document);

            Run(session, "CHSPACE", "ALL", Enter);

            Assert.Equal(line, Assert.Single(All<DxfLine>(document.CurrentSpace)).Handle);
            Assert.Equal(new[] { "Modified:" + line + ":Edit" }, log);
        }

        [Fact]
        public void APlineAtPlinetypeNought_ThenUAndRedo_RaiseErasedAndUnerasedForThePolyline()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINETYPE", "0", "PLINE", P(0, 100), P(100, 100), P(100, 200), Enter);
            string handle = All<DxfPolyline2d>(document.ModelSpace).Single().Handle;
            var log = Listen(document);

            Run(session, "U");
            Assert.Equal(new[] { "Erased:" + handle + ":Undo" }, log);
            log.Clear();

            Run(session, "REDO");
            Assert.Equal(new[] { "Unerased:" + handle + ":Redo" }, log);
        }

        [Fact]
        public void AResetOverAPeditConversionAndAnErase_RaisesUnerasedForThePolyline()
        {
            CadDocument document = HeavyPolylineDrawing(out string handle);
            CadCommandSession session = Session(document);
            CadSnapshot snapshot = document.TakeSnapshot();
            Run(session, "PLINETYPE", "1", "PEDIT", P(50, 100), "W", "1", Enter);
            Run(session, "ERASE", new[] { handle }, Enter);
            var log = Listen(document);

            document.Reset(snapshot);

            Assert.Equal(new[] { "Unerased:" + handle + ":Undo" }, log);
        }

        [Fact]
        public void AChspaceThenAnEraseOfTheObjectMoved_UndoneTogether_RaiseUnerased()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(document.SetViewportView(viewport, P(1000, 500), 1000.0, "ZOOM").Succeeded);
            Assert.True(document.EnterViewport(viewport));
            Run(session, "LINE", P(100, 100), P(600, 300), Enter);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            CadSnapshot snapshot = document.TakeSnapshot();
            Run(session, "CHSPACE", "ALL", Enter);
            Run(session, "ERASE", new[] { line }, Enter);
            var log = Listen(document);

            document.Reset(snapshot);

            Assert.Equal(new[] { "Unerased:" + line + ":Undo" }, log);
        }

        [Fact]
        public void AStepThatAddsReplacesAndErasesOneHandle_RaisesNothingForIt()
        {
            CadDocument document = Blank();
            var log = Listen(document);

            CadEditResult result = document.ApplyEdit("TEST", null, s =>
            {
                DxfLine line = s.Append(
                    document.ModelSpace,
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0))
                );
                s.Record(new CadEditRecord(CadEditRecordKind.Added, line.Handle) { ReplacesObject = true });
                line.Erase();
                s.Record(new CadEditRecord(CadEditRecordKind.Erased, line.Handle));
            });

            Assert.True(result.Succeeded);
            Assert.Empty(log);
        }

        #endregion

        #region The members of the group and of the editors

        [Fact]
        public void AHandlerThatEndsOrCancelsTheGroupOrOpensAnEditor_IsRefusedAndTheCommandGoesOn()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "Door" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument document = CadDocument.From(database, "g.dxf");
            CadCommandSession session = Session(document);
            var refused = new List<string>();
            document.ObjectAppended += (s, e) =>
            {
                var calls = new Action[]
                {
                    () => document.EndGroup(),
                    () => document.CancelGroup(),
                    () => document.SavingInGroup(() => { }),
                    () => document.OpenBlockEditor("Door"),
                    () => document.SetBlockEditorVisibilityState("A"),
                    () => document.SaveBlock(),
                    () => document.SaveBlockAs("Other"),
                    () => document.OpenRefEdit(new[] { "1" }, null),
                    () => document.AddToRefEdit(new[] { "1" }),
                    () => document.RemoveFromRefEdit(new[] { "1" }),
                    () => document.CloseRefEdit(false),
                    () => document.BeginLayerSet(),
                    () => document.EndLayerSet(),
                    () => document.ShowSpace(document.Spaces[1]),
                    () => session.Documents.Close(document),
                    () => session.Documents.CloseAndDiscard(document),
                };

                foreach (Action call in calls)
                {
                    try
                    {
                        call();
                        refused.Add("allowed");
                    }
                    catch (InvalidOperationException exception)
                    {
                        refused.Add(
                            exception.Message.Contains("cannot be called from an event handler")
                                ? "refused"
                                : exception.Message
                        );
                    }
                }
            };

            Run(session, "LINE", P(0, 0), P(10, 0), P(10, 5), Enter);

            Assert.Equal(Enumerable.Repeat("refused", 16 * 2), refused);
            Assert.False(session.IsRunning);
            Assert.False(document.IsInGroup);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Null(document.BlockEditor);
        }

        #endregion

        #region Records taken back

        [Fact]
        public void AFailedEditAfterAnEarlierOneOfTheCommand_RaisesTheEarlierAppendThenItsEraseAsARollback()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var log = Listen(document);

            session.Start(new CadCommand("TWICE", AppendThenFailingEdit));

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            string handle = log[0].Split(':')[1];
            Assert.Equal(new[] { "Appended:" + handle + ":Edit", "Erased:" + handle + ":Rollback" }, log);
        }

        private static IEnumerable<CadPrompt> AppendThenFailingEdit(CadCommandContext c)
        {
            c.Apply(null, s => s.Append(c.Space, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0))));
            c.Apply(null, s => throw new InvalidOperationException("the second edit fails"));
            yield break;
        }

        [Fact]
        public void ARefEditThenARefclose_RaisesAppendedForTheWorkingSetCopiesAndNothingWhenItIsClosed()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            database.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(database, "ref.dxf");
            CadCommandSession session = Session(document);
            var log = Listen(document);

            Assert.True(document.OpenRefEdit(new[] { insert.Handle }, null).Succeeded);
            Assert.Single(log);
            Assert.StartsWith("Appended:", log[0], StringComparison.Ordinal);
            Run(session, "LINE", P(0, 50), P(5, 50), Enter);
            Assert.Equal(2, log.Count);
            log.Clear();

            Assert.True(document.CloseRefEdit(false).Succeeded);

            Assert.Empty(log);
        }

        #endregion

        #region Handlers

        [Fact]
        public void AHandlerThatEditsTheDocument_IsRefusedAtTheDocumentAndTheEditStays()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var refused = new List<string>();
            var layer = new CadMakeArgs().Set("name", "Steel").Set("new_name", "Steel2");
            document.ObjectModified += (s, e) =>
            {
                var calls = new Action[]
                {
                    () => document.ApplyEdit("X", null, scope => { }),
                    () => document.Undo(),
                    () => document.Redo(),
                    () => document.BeginGroup("X"),
                    () => document.TakeSnapshot(),
                    () => document.SaveAs(Path.Combine(Path.GetTempPath(), "never.dxf")),
                    () => document.CloseBlockEditor(false),
                    () => document.ApplySetting("X", "P", () => "a", () => { }, (d, forward) => { }, false),
                    () => CadMake.Run(document, "rename_layer", layer),
                    () => CadInquiry.List(document, new[] { "A1" }),
                    () => session.Feed("LINE"),
                    () => session.Lisp.Run("(+ 1 2)"),
                };

                foreach (Action call in calls)
                {
                    try
                    {
                        call();
                        refused.Add("allowed");
                    }
                    catch (InvalidOperationException exception)
                    {
                        refused.Add(
                            exception.Message.Contains("cannot be called from an event handler")
                                ? "refused"
                                : exception.Message
                        );
                    }
                }

                // A check writes nothing and is allowed.
                Assert.Null(document.CheckEdit(null));
            };

            Run(session, "MOVE", new[] { "A1" }, Enter, P(0, 0), P(10, 0));

            Assert.Equal(Enumerable.Repeat("refused", 12), refused);
            Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "never.dxf")));
            Assert.NotNull(document.FindEntity("A1"));
            Assert.Equal("Steel", document.FindEntity("A1").Layer);
            Assert.Equal("MOVE", document.NextUndo.Name);
        }

        [Fact]
        public void TheEventsOfC_AreCalledBeforeTheReactorsOfLisp()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(setq log nil)", LogCallback, AcdbReactor);
            string lispHadHeard = null;
            document.ObjectAppended += (s, e) => lispHadHeard = LispLog(session);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Equal(string.Empty, lispHadHeard);
            Assert.Equal(":VLR-objectAppended", LispLog(session));
        }

        [Fact]
        public void AHandlerThatThrows_IsWrittenToTheCommandLineAndTheNextHandlerStillRuns()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.ObjectAppended += (s, e) => throw new InvalidOperationException("boom-appended");
            var second = new List<string>();
            document.ObjectAppended += (s, e) => second.Add(e.Handle);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Contains("; error in event handler: boom-appended", Lines(session));
            Assert.Single(second);
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        #endregion
    }
}
