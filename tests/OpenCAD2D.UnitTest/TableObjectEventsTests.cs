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
    /// The object events for table records and for the entities inside block definitions (EV-2b): a layer made, a block defined,
    /// a style or a dimension style saved, then taken out, put back or taken back, told as AutoCAD 2021's <c>ObjectAppended</c> and
    /// <c>ObjectErased</c> tell them (the audit of 2026-12-12, row D9: the audit's <c>-LAYER New</c> raised one appended, <c>-BLOCK</c>
    /// appended the block record and what it holds), with the handle of the record, the table and the name.
    /// </summary>
    public sealed class TableObjectEventsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // Writes every object event to the list as Kind:Handle:Table:Name:Block:Cause, with Kind Appended, Erased or Unerased
        // (ObjectModified is Modified), and the command events of the session around them.
        private static List<string> Listen(
            CadDocument document,
            CadCommandSession session = null,
            List<string> log = null
        )
        {
            log = log ?? new List<string>();
            document.ObjectAppended += (s, e) => log.Add("Appended:" + Describe(e));
            document.ObjectModified += (s, e) => log.Add("Modified:" + Describe(e));
            document.ObjectErased += (s, e) => log.Add((e.Erased ? "Erased:" : "Unerased:") + Describe(e));

            if (session != null)
            {
                session.CommandWillStart += (s, e) => log.Add("Start:" + e.GlobalCommandName);
                session.CommandEnded += (s, e) => log.Add("End:" + e.GlobalCommandName);
            }

            return log;
        }

        private static string Describe(CadObjectEventArgs e) =>
            e.Handle + ":" + e.Table + ":" + e.Name + ":" + e.Block + ":" + e.Cause;

        private static string Tag(string handle, string table, string name, string block, string cause) =>
            handle + ":" + table + ":" + name + ":" + block + ":" + cause;

        // A session of a drawing with two lines.
        private static CadCommandSession Drawing(out CadDocument document)
        {
            document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(30, 0), P(30, 30), Enter);
            return session;
        }

        [Fact]
        public void LayerMake_RaisesObjectAppendedForTheLayerRecordWithItsHandleBetweenTheCommandsStartAndEnd()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            List<string> log = Listen(document, session);

            Run(session, "-LAYER", "M", "L2", Enter);

            string handle = document.Database.LayerTable["L2"].Handle;
            Assert.False(string.IsNullOrEmpty(handle));
            Assert.Equal(
                new[] { "Start:-LAYER", "Appended:" + Tag(handle, "LAYER", "L2", null, "Edit"), "End:-LAYER" },
                log
            );
        }

        [Fact]
        public void TheEntityOfALayerRecord_IsNullAndTheRecordIsToldByTableAndName()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            CadObjectEventArgs seen = null;
            document.ObjectAppended += (s, e) => seen = e;

            Assert.True(CadLayerEditor.Add(document, "Walls").Succeeded);

            Assert.NotNull(seen);
            Assert.Equal("LAYER", seen.Table);
            Assert.Equal("Walls", seen.Name);
            Assert.Null(seen.Block);
            Assert.Null(seen.Entity);
            Assert.Equal(document.Database.LayerTable["Walls"].Handle, seen.Handle);
        }

        [Fact]
        public void Block_RaisesTheEraseOfWhatItTookTheBlockRecordAndTheEntityItHoldsInTheNumericOrderOfTheHandles()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            string line = All<DxfEntity>(document.ModelSpace).First().Handle;
            List<string> log = Listen(document, session);

            Run(session, "-BLOCK", "B1", P(0, 0), new[] { line }, Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["B1"];
            string inner = ((IEnumerable<DxfEntity>)block).Single().Handle;
            Assert.Equal(
                new[]
                {
                    "Start:-BLOCK",
                    "Erased:" + Tag(line, null, null, null, "Edit"),
                    "Appended:" + Tag(block.Handle, "BLOCK_RECORD", "B1", null, "Edit"),
                    "Appended:" + Tag(inner, null, null, "B1", "Edit"),
                    "End:-BLOCK",
                },
                log
            );
        }

        [Fact]
        public void TheEntityInsideABlock_IsGivenToTheHandlerAndHasNoTable()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            string line = All<DxfEntity>(document.ModelSpace).First().Handle;
            var seen = new List<CadObjectEventArgs>();
            document.ObjectAppended += (s, e) => seen.Add(e);

            Run(session, "-BLOCK", "B1", P(0, 0), new[] { line }, Enter);

            CadObjectEventArgs entity = seen.Single(e => e.Block != null);
            Assert.Null(entity.Table);
            Assert.Null(entity.Name);
            Assert.Equal("B1", entity.Block);
            Assert.IsType<DxfLine>(entity.Entity);
            Assert.Equal(entity.Handle, entity.Entity.Handle);
        }

        [Fact]
        public void UndoOfBlockAndRedo_TakeTheBlockRecordAndItsEntityOutAndPutThemBack()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            string line = All<DxfEntity>(document.ModelSpace).First().Handle;
            Run(session, "-BLOCK", "B1", P(0, 0), new[] { line }, Enter);
            DxfBlockTableRecord block = document.Database.BlockTable["B1"];
            string record = block.Handle;
            string inner = ((IEnumerable<DxfEntity>)block).Single().Handle;
            List<string> log = Listen(document);

            Run(session, "U");
            Run(session, "REDO");

            Assert.Equal(
                new[]
                {
                    "Unerased:" + Tag(line, null, null, null, "Undo"),
                    "Erased:" + Tag(record, "BLOCK_RECORD", "B1", null, "Undo"),
                    "Erased:" + Tag(inner, null, null, "B1", "Undo"),
                    "Erased:" + Tag(line, null, null, null, "Redo"),
                    "Unerased:" + Tag(record, "BLOCK_RECORD", "B1", null, "Redo"),
                    "Unerased:" + Tag(inner, null, null, "B1", "Redo"),
                },
                log
            );
        }

        [Fact]
        public void ALayerTakenOutByDelete_IsToldErasedWithItsNameAndUndoBringsItBack()
        {
            Drawing(out CadDocument document);
            Assert.True(CadLayerEditor.Add(document, "Walls").Succeeded);
            string handle = document.Database.LayerTable["Walls"].Handle;
            List<string> log = Listen(document);

            Assert.True(CadLayerEditor.Delete(document, "Walls").Succeeded);
            document.Undo();

            Assert.Equal(
                new[]
                {
                    "Erased:" + Tag(handle, "LAYER", "Walls", null, "Edit"),
                    "Unerased:" + Tag(handle, "LAYER", "Walls", null, "Undo"),
                },
                log
            );
        }

        [Fact]
        public void ALineDrawnInTheBlockEditor_IsToldOnceWithItsBlock_AndNotAgainByTheNextTableStepOrBsave()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            string source = All<DxfEntity>(document.ModelSpace).First().Handle;
            Run(session, "-BLOCK", "B1", P(0, 0), new[] { source }, Enter);
            List<string> log = Listen(document, session);
            string known = string.Join(
                ",",
                ((IEnumerable<DxfEntity>)document.Database.BlockTable["B1"]).Select(e => e.Handle)
            );

            Run(session, "-BEDIT", "B1");
            Run(session, "LINE", P(0, 0), P(0, 50), Enter);
            string line = ((IEnumerable<DxfEntity>)document.Database.BlockTable["B1"])
                .Select(e => e.Handle)
                .Single(h => !known.Split(',').Contains(h));
            Run(session, "-LAYER", "M", "X1", Enter);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");

            string[] told = log.Where(l => l.Contains(":" + line + ":") || l.Contains(line + ":")).ToArray();
            Assert.Equal(new[] { "Appended:" + Tag(line, null, null, "B1", "Edit") }, told);
            Assert.Equal(
                1,
                log.Count(l => l.StartsWith("Appended:", StringComparison.Ordinal) && l.Contains(":LAYER:X1:"))
            );
        }

        [Fact]
        public void AnEntityErasedInTheBlockEditor_IsToldOnceWithItsBlock_AndNotAgainByBsave()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            string source = All<DxfEntity>(document.ModelSpace).First().Handle;
            Run(session, "-BLOCK", "B1", P(0, 0), new[] { source }, Enter);
            string inner = ((IEnumerable<DxfEntity>)document.Database.BlockTable["B1"]).Single().Handle;
            List<string> log = Listen(document, session);

            Run(session, "-BEDIT", "B1");
            Run(session, "ERASE", new[] { inner }, Enter);
            Run(session, "-LAYER", "M", "X1", Enter);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");

            Assert.Equal(
                new[] { "Erased:" + Tag(inner, null, null, "B1", "Edit") },
                log.Where(l => l.Contains(inner)).ToArray()
            );
        }

        [Fact]
        public void TheReactorsOfAutoLisp_HearALineOfTheBlockEditorOnce()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            string source = All<DxfEntity>(document.ModelSpace).First().Handle;
            Run(session, "-BLOCK", "B1", P(0, 0), new[] { source }, Enter);
            Run(
                session,
                "(setq n 0)",
                "(defun cb (r a) (setq n (1+ n)))",
                "(vlr-acdb-reactor nil '((:vlr-objectAppended . cb)))"
            );
            Run(session, "-BEDIT", "B1");
            Run(session, "LINE", P(0, 0), P(0, 50), Enter);
            Run(session, "-LAYER", "M", "X1", Enter);
            Run(session, "BSAVE");

            // The line once, and the layer X1.
            Assert.Equal("2", LispInterpreter.Print(session.Lisp.GetValue("N"), false));
        }

        // A block GB of a circle and two attribute definitions, inserted once, in a session that answers BATTMAN with what the test
        // does to the rows.
        private static CadCommandSession AttributeBlock(
            out CadDocument document,
            out string[] handles,
            Action<CadAttributeManagerRequest> rows
        )
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "GB" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5));
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "A", "GRID", "Grid", null) { Height = 2.5 }
            );
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, -4, 0), "L1", "LEVEL", "Level", null) { Height = 2.5 }
            );
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            document = CadDocument.From(db, "b.dxf");
            handles = ((IEnumerable<DxfEntity>)block).Select(e => e.Handle).ToArray();
            CadCommandSession session = Session(document);
            session.UiRequested += (o, e) =>
            {
                if (e.Name != "BATTMAN")
                {
                    return;
                }

                var request = (CadAttributeManagerRequest)e.Payload;
                rows(request);
                request.Apply();
                request.Action = CadDialogAction.Cancel;
                e.Handled = true;
            };
            return session;
        }

        [Fact]
        public void BattmanRemovingARow_TellsTheEraseOfItsDefinitionWithItsBlock_AndUBringsItBack()
        {
            CadCommandSession session = AttributeBlock(out CadDocument document, out string[] handles, r =>
                r.Rows.RemoveAt(1)
            );
            List<string> log = Listen(document, session);

            Run(session, "BATTMAN");
            Run(session, "-LAYER", "M", "X1", Enter);
            string layer = document.Database.LayerTable["X1"].Handle;
            Run(session, "U");
            Run(session, "U");

            Assert.Equal(
                new[]
                {
                    "Start:BATTMAN",
                    "Erased:" + Tag(handles[2], null, null, "GB", "Edit"),
                    "End:BATTMAN",
                    "Start:-LAYER",
                    "Appended:" + Tag(layer, "LAYER", "X1", null, "Edit"),
                    "End:-LAYER",
                    "Start:U",
                    "Erased:" + Tag(layer, "LAYER", "X1", null, "Undo"),
                    "End:U",
                    "Start:U",
                    "Unerased:" + Tag(handles[2], null, null, "GB", "Undo"),
                    "End:U",
                }.Select(l => l),
                log
            );
        }

        [Fact]
        public void BattmanReorderingTheRows_TellsTheEraseOfTheOldDefinitionsAndTheAppendOfTheNewOnes_AndUUndoesThem()
        {
            CadCommandSession session = AttributeBlock(out CadDocument document, out string[] handles, r =>
            {
                var first = r.Rows[0];
                r.Rows.RemoveAt(0);
                r.Rows.Add(first);
            });
            List<string> log = Listen(document, session);

            Run(session, "BATTMAN");
            string[] now = ((IEnumerable<DxfEntity>)document.Database.BlockTable["GB"])
                .Where(e => !e.IsErased)
                .Select(e => e.Handle)
                .ToArray();
            Run(session, "U");

            Assert.Equal(3, now.Length);
            Assert.Equal(
                new[]
                {
                    "Start:BATTMAN",
                    "Erased:" + Tag(handles[1], null, null, "GB", "Edit"),
                    "Erased:" + Tag(handles[2], null, null, "GB", "Edit"),
                    "Appended:" + Tag(now[1], null, null, "GB", "Edit"),
                    "Appended:" + Tag(now[2], null, null, "GB", "Edit"),
                    "End:BATTMAN",
                    "Start:U",
                    "Unerased:" + Tag(handles[1], null, null, "GB", "Undo"),
                    "Unerased:" + Tag(handles[2], null, null, "GB", "Undo"),
                    "Erased:" + Tag(now[1], null, null, "GB", "Undo"),
                    "Erased:" + Tag(now[2], null, null, "GB", "Undo"),
                    "End:U",
                },
                log
            );
        }

        [Fact]
        public void AnAuditThatErasesAnEntityOfABlock_TellsItsEraseWithItsBlock()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "AB" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(123.456, 3, 0)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            string bad = db.ToText().Replace("123.456", "NaN");
            CadDocument document = CadDocument.Open(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(bad)), "a.dxf");
            string line = ((IEnumerable<DxfEntity>)document.Database.BlockTable["AB"]).Single(e => e is DxfLine).Handle;
            CadCommandSession session = Session(document);
            List<string> log = Listen(document, session);

            Run(session, "AUDIT", "Y");

            Assert.Equal(new[] { "Start:AUDIT", "Erased:" + Tag(line, null, null, "AB", "Edit"), "End:AUDIT" }, log);
        }

        [Fact]
        public void ALayerMadeInAGroupThatIsCancelled_IsToldAppendedThenErasedAsARollback()
        {
            Drawing(out CadDocument document);
            List<string> log = Listen(document);

            document.BeginGroup("make");
            Assert.True(CadLayerEditor.Add(document, "Temp").Succeeded);
            string handle = document.Database.LayerTable["Temp"].Handle;
            document.CancelGroup();

            Assert.Equal(
                new[]
                {
                    "Appended:" + Tag(handle, "LAYER", "Temp", null, "Edit"),
                    "Erased:" + Tag(handle, "LAYER", "Temp", null, "Rollback"),
                },
                log
            );
        }

        [Theory]
        [InlineData("STYLE", "-STYLE", "MYS", "Arial", "0", "1", "0", "N", "N", "N")]
        [InlineData("DIMSTYLE", "-DIMSTYLE", "S", "D2", "")]
        [InlineData("VIEW", "-VIEW", "S", "V1", "")]
        public void TheOtherTablesAreToldToo(string table, params string[] inputs)
        {
            CadCommandSession session = Drawing(out CadDocument document);
            var appended = new List<CadObjectEventArgs>();
            document.ObjectAppended += (s, e) => appended.Add(e);

            Run(session, inputs.Select(i => i.Length == 0 ? Enter : (object)i).ToArray());

            CadObjectEventArgs told = Assert.Single(appended, e => e.Table == table);
            Assert.False(string.IsNullOrEmpty(told.Handle));
            Assert.False(string.IsNullOrEmpty(told.Name));
        }

        [Fact]
        public void APurge_TellsEachRecordItTookOut()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            Assert.True(CadLayerEditor.Add(document, "Unused").Succeeded);
            string handle = document.Database.LayerTable["Unused"].Handle;
            var erased = new List<string>();
            document.ObjectErased += (s, e) =>
                erased.Add((e.Erased ? "Erased:" : "Unerased:") + e.Table + ":" + e.Name);

            Run(session, "-PURGE", "A", "*", "N");

            Assert.Contains("Erased:LAYER:Unused", erased);
            Assert.DoesNotContain(document.Database.LayerTable.Cast<DxfSymbolTableRecord>(), r => r.Handle == handle);
        }

        [Fact]
        public void AFileInserted_TellsTheBlockRecordItMadeAndTheEntitiesOfItsDefinition()
        {
            string path = Path.Combine(Path.GetTempPath(), "ev2b-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                CadDocument source = Blank();
                Assert.True(
                    source
                        .ApplyEdit("LINE", null, s =>
                            s.Append(
                                source.ModelSpace,
                                new DxfLine(
                                    new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                                    new GeometryHelper.Geometry.GeoPoint3(5, 5, 0)
                                )
                            )
                        )
                        .Succeeded
                );
                source.SaveAs(path);
                CadCommandSession session = Drawing(out CadDocument document);
                List<string> log = Listen(document, session);

                Run(session, "-INSERT", path, P(10, 10), "1", "1", "0");

                string block = Path.GetFileNameWithoutExtension(path);
                CadDocument target = document;
                DxfBlockTableRecord record = target
                    .Database.BlockTable.Cast<DxfBlockTableRecord>()
                    .Single(b => string.Equals(b.Name, block, StringComparison.OrdinalIgnoreCase));
                Assert.Contains("Appended:" + Tag(record.Handle, "BLOCK_RECORD", record.Name, null, "Edit"), log);
                Assert.Contains(log, l =>
                    l.StartsWith("Appended:", StringComparison.Ordinal) && l.Contains("::" + record.Name + ":Edit")
                );
                Assert.Equal("Start:-INSERT", log[0]);
                Assert.Equal("End:-INSERT", log[log.Count - 1]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AHandlerAddedLateAndOneAddedAgain_AreToldOnlyWhatChangedAfterThem()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            Run(session, "-LAYER", "M", "L1", Enter);
            var first = new List<string>();
            EventHandler<CadObjectEventArgs> handler = (s, e) => first.Add(e.Name);
            document.ObjectAppended += handler;
            Run(session, "-LAYER", "M", "L2", Enter);
            document.ObjectAppended -= handler;
            Run(session, "-LAYER", "M", "L3", Enter);
            var second = new List<string>();
            document.ObjectAppended += (s, e) => second.Add(e.Name);

            Run(session, "-LAYER", "M", "L4", Enter);

            Assert.Equal(new[] { "L2" }, first);
            Assert.Equal(new[] { "L4" }, second);
        }

        [Fact]
        public void EntitiesOfSpacesAreStillToldAsBefore_AndModifiedOfARecordIsNotTold()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            List<string> log = Listen(document, session);

            Run(session, "LINE", P(1, 1), P(9, 1), Enter);
            Assert.True(CadLayerEditor.Add(document, "Walls").Succeeded);
            log.Clear();
            Assert.True(CadLayerEditor.SetColor(document, "Walls", 1).Succeeded);

            Assert.Empty(log);
        }

        [Fact]
        public void TheReactorsOfAutoLisp_HearTheLayerRecordWithItsNameAfterTheHandlersOfCSharp()
        {
            CadCommandSession session = Drawing(out CadDocument document);
            var csharp = new List<string>();
            document.ObjectAppended += (s, e) => csharp.Add("csharp " + e.Table);
            Run(
                session,
                "(vl-load-com)",
                "(setq log nil)",
                "(defun cb (r a) (setq log (cons (strcat (vl-princ-to-string (vlr-current-reaction-name)) \" \" (vla-get-name (car a))) log)))",
                "(vlr-acdb-reactor nil '((:vlr-objectAppended . cb)))"
            );

            Run(session, "-LAYER", "M", "Reactor", Enter);

            List<object> items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            Assert.Equal(new[] { "csharp LAYER" }, csharp);
            Assert.Equal(":VLR-objectAppended Reactor", LispInterpreter.Print(Assert.Single(items), false));
        }
    }
}
