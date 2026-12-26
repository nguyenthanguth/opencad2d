using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The working set of REFEDIT is tied as the block it was taken from is: an associative array follows its path, and a
    /// dimension and a hatch their objects, while the reference is edited, and the block is tied so again after REFCLOSE.
    /// </summary>
    public class RefEditTiesTests
    {
        private static readonly ObjectSnap Snaps = new ObjectSnap(Tight) { Modes = CadSnapModes.Endpoint };

        // A block "HOLDER" placed at (0, 0): a line 10 long arrayed 30 apart along a line (0, 100) to (200, 100), a line
        // (0, 200) to (50, 200) with an associative dimension, and a circle of radius 10 at (100, 200) with an associative hatch.
        private static CadDocument Held()
        {
            var db = new DxfDatabase("AC1027");
            var item = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(10, 100, 0));
            var path = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(200, 100, 0));
            var measured = new DxfLine(new GeoPoint3(0, 200, 0), new GeoPoint3(50, 200, 0));
            var circle = new DxfCircle(new GeoPoint3(100, 200, 0), GeoVector3.ZAxis, 10);
            db.ModelSpace.AppendEntity(item);
            db.ModelSpace.AppendEntity(path);
            db.ModelSpace.AppendEntity(measured);
            db.ModelSpace.AppendEntity(circle);
            CadDocument document = CadDocument.From(db, "held.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(
                session,
                "ARRAYPATH",
                new[] { item.Handle },
                Enter,
                P(20, 100),
                "B",
                P(0, 100),
                "I",
                "30",
                Enter,
                Enter
            );
            Run(session, "DIMLINEAR");
            Snap(session, P(0, 200));
            Snap(session, P(50, 200));
            Run(session, P(25, 220));
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(100, 200), Enter);
            Assert.NotNull(Assert.Single(db.ModelSpace.OfType<DxfDimension>()).DimAssoc);
            Assert.True(Assert.Single(db.ModelSpace.OfType<DxfHatch>()).Associative);
            string[] all = db.ModelSpace.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "HOLDER", P(0, 0), all, Enter);
            Run(session, "-INSERT", "HOLDER", P(0, 0), Enter, Enter, Enter);
            AssertTied(document, db.BlockTable["HOLDER"], 100, 50);
            return document;
        }

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = Snaps.Snap(session.Document.GetPickIndex(session.Document.ModelSpace), cursor, 2.0);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        // The array of a block is tied to the line that is its path at a height, its dimension to the line it measures, and its
        // hatch to its circle.
        private static void AssertTied(
            CadDocument document,
            DxfBlockTableRecord block,
            double pathHeight,
            double measure
        )
        {
            // In a space the reference stands there too.
            DxfBlockReference array = Assert.Single(block.OfType<DxfBlockReference>(), e =>
                !e.IsErased && e.BlockTableRecord.Name != "HOLDER"
            );
            CadArrays.Record record = CadArrays.Find(document.Database, array);
            Assert.True(record != null, "the array has no record");
            DxfLine path = Assert.Single(block.OfType<DxfLine>(), l =>
                !l.IsErased && Math.Abs(l.EndPoint.DistanceTo(l.StartPoint) - 200) < 1E-6
            );
            Assert.Equal(path.Handle, record.PathHandle);
            Assert.All(array.BlockTableRecord.OfType<DxfBlockReference>().Where(i => !i.IsErased), i =>
            {
                DxfLine drawn = Assert.Single(i.BlockTableRecord.OfType<DxfLine>(), l => !l.IsErased);
                Assert.Equal(pathHeight, (array.BlockTransform * i.BlockTransform).Transform(drawn.StartPoint).Y, 6);
            });
            DxfDimension dimension = Assert.Single(block.OfType<DxfDimension>(), e => !e.IsErased);
            Assert.True(dimension.DimAssoc != null, "the dimension is not tied");
            Assert.All(dimension.DimAssoc.PointReferences, r =>
                Assert.Contains(block, e => !e.IsErased && e.Handle == r.ObjectHandle)
            );
            Assert.Equal(measure, dimension.Measurement, 6);
            DxfHatch hatch = Assert.Single(block.OfType<DxfHatch>(), e => !e.IsErased);
            Assert.True(hatch.Associative);
            DxfEntity boundary = Assert.Single(hatch.GetAssociatedObjectsAt(0));
            Assert.Contains(block, e => !e.IsErased && e.Handle == boundary.Handle);
        }

        private static CadDocument Open()
        {
            CadDocument document = Held();
            Run(Session(document), "-REFEDIT", P(100, 100), "O", "A");
            Assert.NotNull(document.RefEdit);
            return document;
        }

        private static DxfLine Line(CadDocument document, double length, double height) =>
            Assert.Single(document.ModelSpace.Block.OfType<DxfLine>(), l =>
                !l.IsErased
                && Math.Abs(l.EndPoint.DistanceTo(l.StartPoint) - length) < 1E-6
                && Math.Abs(l.StartPoint.Y - height) < 1E-6
            );

        [Fact]
        public void TheWorkingSetOfARefEdit_IsTiedAsItsBlockIs()
        {
            CadDocument document = Open();

            AssertTied(document, document.ModelSpace.Block, 100, 50);

            Run(Session(document), "MOVE", new[] { Line(document, 200, 100).Handle }, Enter, P(0, 0), P(0, 40));
            DxfLine measured = Line(document, 50, 200);
            Run(Session(document), "SCALE", new[] { measured.Handle }, Enter, P(0, 200), "1.2");

            AssertTied(document, document.ModelSpace.Block, 140, 60);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ARefEditClosed_LeavesTheBlockTied(bool moved)
        {
            CadDocument document = Open();

            if (moved)
            {
                Run(Session(document), "MOVE", new[] { Line(document, 200, 100).Handle }, Enter, P(0, 0), P(0, 40));
                DxfLine measured = Line(document, 50, 200);
                Run(Session(document), "SCALE", new[] { measured.Handle }, Enter, P(0, 200), "1.2");
            }

            Run(Session(document), "REFCLOSE", "S");

            DxfBlockTableRecord holder = document.Database.BlockTable["HOLDER"];
            AssertTied(document, holder, moved ? 140 : 100, moved ? 60 : 50);
            Assert.All(document.ModelSpace.Block.Where(e => !e.IsErased), e => Assert.IsType<DxfBlockReference>(e));
        }

        [Fact]
        public void AnArrayOfTheWorkingSetEdited_IsSavedAsItWasLeft()
        {
            CadDocument document = Open();
            DxfBlockReference array = Assert.Single(document.ModelSpace.Block.OfType<DxfBlockReference>(), e =>
                !e.IsErased && CadArrays.Find(document.Database, e) != null
            );

            Run(Session(document), "ARRAYEDIT", new[] { array.Handle }, "I", "40", "4", "X");
            Run(Session(document), "REFCLOSE", "S");

            DxfBlockTableRecord holder = document.Database.BlockTable["HOLDER"];
            AssertTied(document, holder, 100, 50);
            DxfBlockReference saved = Assert.Single(holder.OfType<DxfBlockReference>(), e => !e.IsErased);
            Assert.Equal(4, saved.BlockTableRecord.OfType<DxfBlockReference>().Count(e => !e.IsErased));
        }

        [Fact]
        public void ARefEditOfAScaledReference_SavesTheArrayOnItsPathStill()
        {
            CadDocument document = Held();
            string placed = Assert.Single(document.ModelSpace.Block.OfType<DxfBlockReference>()).Handle;
            Run(Session(document), "SCALE", new[] { placed }, Enter, P(0, 0), "2");

            Run(Session(document), "-REFEDIT", P(200, 200), "O", "A");
            Assert.NotNull(document.RefEdit);
            Run(Session(document), "REFCLOSE", "S");

            AssertTied(document, document.Database.BlockTable["HOLDER"], 100, 50);
        }

        [Fact]
        public void ARefEditDiscarded_LeavesTheBlockAsItWas_AndUndoAndRedoTakeItThrough()
        {
            CadDocument document = Held();
            string before = document.Database.ToText();
            Run(Session(document), "-REFEDIT", P(100, 100), "O", "A");
            Run(Session(document), "MOVE", new[] { Line(document, 200, 100).Handle }, Enter, P(0, 0), P(0, 40));

            Run(Session(document), "REFCLOSE", "D");

            AssertTied(document, document.Database.BlockTable["HOLDER"], 100, 50);
            Assert.All(document.ModelSpace.Block.Where(e => !e.IsErased), e => Assert.IsType<DxfBlockReference>(e));

            while (document.CanUndo && document.Database.ToText() != before)
            {
                Assert.True(document.Undo());
            }

            Assert.Equal(before, document.Database.ToText());

            while (document.CanRedo)
            {
                Assert.True(document.Redo());
            }

            AssertTied(document, document.Database.BlockTable["HOLDER"], 100, 50);
        }

        // The *U blocks of a drawing, which the items of arrays are.
        private static int Unnamed(CadDocument document) =>
            document.Database.BlockTable.Count(b =>
                !b.IsErased && b.Name.StartsWith("*U", StringComparison.OrdinalIgnoreCase)
            );

        [Theory]
        [InlineData("S", false)]
        [InlineData("D", false)]
        [InlineData("S", true)]
        [InlineData("D", true)]
        public void ARefEditClosed_LeavesNoBlockNothingNames_AndUndoAndRedoTakeItThrough(string close, bool edited)
        {
            CadDocument document = Held();
            int blocks = Unnamed(document);
            string before = document.Database.ToText();

            for (int session = 0; session < 3; session++)
            {
                Run(Session(document), "-REFEDIT", P(100, 100), "O", "A");
                Assert.NotNull(document.RefEdit);

                if (edited)
                {
                    DxfBlockReference array = Array(document, document.ModelSpace.Block);
                    Run(Session(document), "ARRAYEDIT", new[] { array.Handle }, "I", "40", "4", "X");
                }

                Run(Session(document), "REFCLOSE", close);
                Assert.Null(document.RefEdit);
                Assert.Equal(blocks, Unnamed(document));
                AssertTied(document, document.Database.BlockTable["HOLDER"], 100, 50);
            }

            string after = document.Database.ToText();

            while (document.CanUndo && document.Database.ToText() != before)
            {
                Assert.True(document.Undo());
            }

            Assert.Equal(before, document.Database.ToText());

            while (document.CanRedo)
            {
                Assert.True(document.Redo());
            }

            Assert.Equal(after, document.Database.ToText());
        }

        [Fact]
        public void ATableInAScaledReference_HasWordsAsScaledAsItIsInTheSession()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "TABLED" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 8, 30));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
            {
                ScaleFactors = new GeoVector3(2, 2, 2),
            };
            db.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(db, "tabled.dxf");
            var style = block.OfType<DxfTable>().Single().TableStyle as DxfTableStyle;
            double own = style?.TextHeight(DxfRowType.DataRow) ?? 4.5;

            Assert.True(document.OpenRefEdit(new[] { insert.Handle }, null).Succeeded);

            DxfTable open = Assert.Single(document.ModelSpace.Block.OfType<DxfTable>(), e => !e.IsErased);
            Assert.Equal(2 * own, open.TextHeight(2, 0).Value, 9);

            Run(Session(document), "REFCLOSE", "S");

            DxfTable saved = Assert.Single(block.OfType<DxfTable>(), e => !e.IsErased);
            Assert.Equal(own, saved.TextHeight(2, 0) ?? own, 9);
        }

        [Theory]
        [InlineData("S")]
        [InlineData("D")]
        public void ABlockNothingNamesYet_MadeByOtherThanTheSession_IsLeft(string close)
        {
            CadDocument document = Open();
            CadCommandSession session = Session(document);

            // As a routine makes one to insert it later.
            session.Feed("(entmake '((0 . \"BLOCK\") (2 . \"*U\") (70 . 1) (10 0.0 0.0 0.0)))");
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 7.0 0.0 0.0)))");
            session.Feed("(entmake '((0 . \"ENDBLK\")))");
            DxfBlockTableRecord made = Assert.Single(document.Database.BlockTable, ofSeven);

            Run(Session(document), "REFCLOSE", close);

            Assert.False(made.IsErased);
            Assert.True(document.Database.BlockTable.Has(made.Name));

            bool ofSeven(DxfBlockTableRecord b) =>
                !b.IsErased && b.OfType<DxfLine>().Any(l => Math.Abs(l.EndPoint.X - 7.0) < 1E-9);
        }

        [Theory]
        [InlineData("ERASE")]
        [InlineData("EXPLODE")]
        public void AnArrayOfTheWorkingSetTakenAway_LeavesNoBlockNothingNames(string command)
        {
            CadDocument document = Open();
            // Held's own two, the items and the source of the array -BLOCK copied, are unused before the edit; the block
            // HOLDER holds two more, which its array draws with.
            int unused = Unnamed(Held()) - 2;
            string array = Array(document, document.ModelSpace.Block).Handle;

            Run(Session(document), command, new[] { array }, Enter);
            Run(Session(document), "REFCLOSE", "S");

            Assert.Equal(unused, Unnamed(document));
        }

        // A block "TABLED" with a table of three rows, one cell with a height of its own, placed at a scale and a turn.
        private static CadDocument Tabled(double x, double y, out DxfBlockTableRecord block, out string insert)
        {
            var db = new DxfDatabase("AC1027");
            block = new DxfBlockTableRecord { Name = "TABLED" };
            db.BlockTable.Add(block);
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 8, 30);
            block.AppendEntity(table);
            table.SetTextHeight(1, 1, 3.5);
            var placed = new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
            {
                ScaleFactors = new GeoVector3(x, y, Math.Abs(x)),
                Rotation = 0.5,
            };
            db.ModelSpace.AppendEntity(placed);
            insert = placed.Handle;
            return CadDocument.From(db, "tabled.dxf");
        }

        // The groups of a table from its rows and columns on: its sizes and its cells.
        private static string Cells(CadDocument document, DxfTable table)
        {
            List<string> lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n').ToList();
            int at = Enumerable
                .Range(0, lines.Count - 1)
                .First(i => lines[i].Trim() == "5" && lines[i + 1].Trim() == table.Handle);
            int from = lines.FindIndex(at, l => l.Trim() == "90");
            int end = from;

            while (lines[end].Trim() != "0")
            {
                end += 2;
            }

            return string.Join("\n", lines.Skip(from).Take(end - from));
        }

        [Theory]
        [InlineData(2, 2)]
        [InlineData(-2, 2)]
        [InlineData(0.5, 0.5)]
        public void ATableNothingEdited_ComesBackWithTheCellsItHad(double x, double y)
        {
            CadDocument document = Tabled(x, y, out DxfBlockTableRecord block, out string insert);
            string before = Cells(document, block.OfType<DxfTable>().Single());

            Assert.True(document.OpenRefEdit(new[] { insert }, null).Succeeded);
            Run(Session(document), "REFCLOSE", "S");

            DxfTable saved = Assert.Single(block.OfType<DxfTable>(), e => !e.IsErased);
            Assert.Equal(before, Cells(document, saved));
        }

        [Theory]
        [InlineData(2, false)]
        [InlineData(0.5, false)]
        [InlineData(2, true)]
        public void ATableOfAScaledExternalReference_IsSavedWithTheCellsItHad(double scale, bool moved)
        {
            string folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "refedit-table-" + System.Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(folder);

            try
            {
                var site = new DxfDatabase("AC1027");
                var table = new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 8, 30);
                site.ModelSpace.AppendEntity(table);
                table.SetTextHeight(1, 1, 3.5);
                string file = System.IO.Path.Combine(folder, "site.dxf");
                site.Save(file);
                string before = Cells(
                    CadDocument.Open(file),
                    CadDocument.Open(file).ModelSpace.Block.OfType<DxfTable>().Single()
                );

                DxfDatabase host = CadTemplate.CreateMetric();
                DxfBlockTableRecord xref = host.AttachXref(".\\site.dxf", "SITE");
                host.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(1000, 0, 0), xref)
                    {
                        ScaleFactors = new GeoVector3(scale, scale, scale),
                    }
                );
                host.Save(System.IO.Path.Combine(folder, "host.dxf"));
                CadDocument document = CadDocument.Open(System.IO.Path.Combine(folder, "host.dxf"));
                string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

                Assert.True(document.OpenRefEdit(new[] { insert }, null).Succeeded);

                if (moved)
                {
                    DxfTable open = document.ModelSpace.Block.OfType<DxfTable>().Single(e => !e.IsErased);
                    Run(Session(document), "MOVE", new[] { open.Handle }, Enter, P(0, 0), P(0, 5 * scale));
                }

                Run(Session(document), "REFCLOSE", "S");

                CadDocument written = CadDocument.Open(file);
                DxfTable saved = written.ModelSpace.Block.OfType<DxfTable>().Single(e => !e.IsErased);
                Assert.Equal(before, Cells(written, saved));
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(2, false)]
        [InlineData(0.5, false)]
        [InlineData(2, true)]
        public void ATableNothingEdited_HoldsNoMoreOfItsOwnThanItDid(double scale, bool ownMargin)
        {
            CadDocument document = Tabled(scale, scale, out DxfBlockTableRecord block, out string insert);

            if (ownMargin)
            {
                // A table scaled where it stands holds its margins and the heights of its rows' words as its own.
                block.OfType<DxfTable>().Single().TransformBy(GeoTransform3.Scaling(0.7, 0.7, 0.7));
            }

            DxfTableStyleOverride[] before = block.OfType<DxfTable>().Single().TableStyleOverrides();
            double margin = block.OfType<DxfTable>().Single().VerticalCellMargin;

            Assert.True(document.OpenRefEdit(new[] { insert }, null).Succeeded);
            Run(Session(document), "REFCLOSE", "S");

            DxfTable saved = Assert.Single(block.OfType<DxfTable>(), e => !e.IsErased);
            Assert.Equal(before, saved.TableStyleOverrides());
            Assert.Equal(margin, saved.VerticalCellMargin, 9);
        }

        // AutoCAD 2021's SCALE scales the margins a table has from its style, and so does opening a scaled block.
        [Theory]
        [InlineData(2)]
        [InlineData(0.5)]
        public void ATableOfAScaledBlock_HasItsMarginsScaledInTheDrawing(double scale)
        {
            CadDocument document = Tabled(scale, scale, out DxfBlockTableRecord block, out string insert);
            DxfTable kept = block.OfType<DxfTable>().Single();
            double margin = kept.VerticalCellMargin;

            Assert.True(document.OpenRefEdit(new[] { insert }, null).Succeeded);

            DxfTable opened = Assert.Single(document.ModelSpace.Block.OfType<DxfTable>(), e => !e.IsErased);
            Assert.Equal(margin * scale, opened.VerticalCellMargin, 9);
            Assert.Equal(kept.RowHeight(1) * scale, opened.RowHeight(1), 9);
        }

        [Fact]
        public void ATableMadeInTheSession_HasInTheBlockTheHeightsThatLookAsItDid()
        {
            CadDocument document = Tabled(2, 2, out DxfBlockTableRecord block, out string insert);
            Assert.True(document.OpenRefEdit(new[] { insert }, null).Succeeded);
            Assert.True(
                document
                    .ApplyEdit("TABLE", new[] { new CadEditRecord(CadEditRecordKind.Added, null, "TABLE") }, s =>
                        s.Append(document.ModelSpace, new DxfTable(new GeoPoint3(100, 0, 0), 3, 2, 8, 30))
                    )
                    .Succeeded
            );

            Run(Session(document), "REFCLOSE", "S");

            DxfTable made = block.OfType<DxfTable>().Where(e => !e.IsErased).Last();
            // 4.5 as it was shown, in a block drawn twice as large.
            Assert.Equal(2.25, made.TextHeight(2, 0).Value, 9);
        }

        // The array of the working set, or of the block.
        private static DxfBlockReference Array(CadDocument document, DxfBlockTableRecord block) =>
            Assert.Single(block.OfType<DxfBlockReference>(), e =>
                !e.IsErased && CadArrays.Find(document.Database, e) != null
            );

        private static int Items(DxfBlockReference array) =>
            array.BlockTableRecord.OfType<DxfBlockReference>().Count(e => !e.IsErased);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnArrayEditedWhereTheWorkingSetCouldNotTieIt_IsSavedAsItWasLeft(bool scaled)
        {
            CadDocument document = Held();
            DxfBlockTableRecord holder = document.Database.BlockTable["HOLDER"];
            string placed = Assert.Single(document.ModelSpace.Block.OfType<DxfBlockReference>()).Handle;
            IReadOnlyList<string> chain = new[] { placed };
            List<string> taken = null;

            if (scaled)
            {
                Run(Session(document), "SCALE", new[] { placed }, Enter, P(0, 0), "2");
            }
            else
            {
                // All but the path, the line 200 long.
                taken = holder
                    .Where(e => !(e is DxfLine l && Math.Abs(l.EndPoint.DistanceTo(l.StartPoint) - 200) < 1E-6))
                    .Select(e => e.Handle)
                    .ToList();
            }

            Assert.True(document.OpenRefEdit(chain, taken).Succeeded);
            DxfBlockReference array = Array(document, document.ModelSpace.Block);
            Run(Session(document), "ARRAYEDIT", new[] { array.Handle }, "I", "40", "4", "X");
            Assert.Equal(4, Items(Array(document, document.ModelSpace.Block)));

            Run(Session(document), "REFCLOSE", "S");

            Assert.Equal(4, Items(Array(document, holder)));
            AssertTied(document, holder, 100, 50);
        }

        [Fact]
        public void AnArrayMadeInTheSession_IsSavedAsOneArray()
        {
            CadDocument document = Held();
            int before = Actions(document);
            Run(Session(document), "-REFEDIT", P(100, 100), "O", "A");
            DxfLine measured = Line(document, 50, 200);
            Run(Session(document), "ARRAYRECT", new[] { measured.Handle }, Enter, Enter);

            Run(Session(document), "REFCLOSE", "S");

            // The working set's actions are gone; the block has the one made beside its own.
            Assert.Equal(before + 1, Actions(document));
        }

        private static int Actions(CadDocument document) =>
            document
                .Database.ToText()
                .Replace("\r", string.Empty)
                .Split(new[] { "\nACDBASSOCACTION\n" }, StringSplitOptions.None)
                .Length - 1;

        [Fact]
        public void AnArrayMovedOffItsPathInAScaledReference_StaysOffIt()
        {
            CadDocument document = Held();
            string placed = Assert.Single(document.ModelSpace.Block.OfType<DxfBlockReference>()).Handle;
            Run(Session(document), "SCALE", new[] { placed }, Enter, P(0, 0), "2");
            Assert.True(document.OpenRefEdit(new[] { placed }, null).Succeeded);
            DxfBlockReference array = Array(document, document.ModelSpace.Block);
            Run(Session(document), "MOVE", new[] { array.Handle }, Enter, P(0, 0), P(0, 14));

            Run(Session(document), "REFCLOSE", "S");

            DxfBlockReference saved = Array(document, document.Database.BlockTable["HOLDER"]);
            Assert.Null(CadArrays.Find(document.Database, saved).PathHandle);
            Assert.Equal(7.0, saved.Position.Y, 6);
        }
    }
}
