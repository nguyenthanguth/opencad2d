using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The walk of a table with <c>tblnext</c> and <c>tblsearch</c> goes on from where it was, and lists the same records, when
    /// the drawing is written during the walk: a line of model space or an entity of a block changed, a layer given a colour,
    /// a record added, erased or renamed, a step undone. The list of a table's records is kept through the writes that leave its
    /// names as they were (see <see cref="CadEditRecord.KeepsNames"/>) and made again after any other.
    /// </summary>
    public sealed class Sp03TblnextWalkTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Drawn()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L1", ColorIndex = 1 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L2", ColorIndex = 2 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L3", ColorIndex = 3 });

            for (int b = 0; b < 6; b++)
            {
                var block = new DxfBlockTableRecord { Name = "B" + b, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5 + b, 0, 0)));
                block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 2 + b));
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            CadCommandSession session = Session(CadDocument.From(db, "sp03.dxf"));
            Value(session, "(setq m (entlast))");
            return session;
        }

        /// <summary>The names tblnext gives from the start to the end, a change run between the steps as given.</summary>
        private static string Walk(CadCommandSession session, string table, string each) =>
            Value(
                session,
                "(progn (setq names nil n 0 r (tblnext \""
                    + table
                    + "\" T))"
                    + " (while r (setq names (cons (cdr (assoc 2 r)) names)) "
                    + each
                    + " (setq n (1+ n) r (tblnext \""
                    + table
                    + "\")))"
                    + " (reverse names))"
            );

        [Fact]
        public void AWalkOfTheBlocks_ThatChangesTheLineOfModelSpaceAtEachStep_ListsTheBlocksOfAWalkThatChangesNothing()
        {
            string plain = Walk(Drawn(), "BLOCK", "");
            Assert.StartsWith("(\"B0\" \"B1\" \"B2\" \"B3\" \"B4\" \"B5\"", plain);

            Assert.Equal(plain, Walk(Drawn(), "BLOCK", "(entmod (list (cons -1 m) (cons 62 (rem n 7))))"));
        }

        [Fact]
        public void AWalkOfTheBlocks_ThatChangesTheEntitiesOfEachBlock_ListsTheBlocksOfAWalkThatChangesNothing_AndTheEntitiesAreChanged()
        {
            string plain = Walk(Drawn(), "BLOCK", "");
            CadCommandSession session = Drawn();

            Assert.Equal(
                plain,
                Walk(
                    session,
                    "BLOCK",
                    "(progn (setq f (cdr (assoc -2 r))) (entmod (list (cons -1 f) '(62 . 3))) (entmod (list (cons -1 (entnext f)) '(62 . 4) '(8 . \"L2\"))))"
                )
            );

            Assert.Equal(
                "((3 \"0\") (4 \"L2\"))",
                Value(
                    session,
                    "(progn (setq f (entnext (tblobjname \"BLOCK\" \"B4\"))) (list (list (cdr (assoc 62 (entget f))) (cdr (assoc 8 (entget f)))) (list (cdr (assoc 62 (entget (entnext f)))) (cdr (assoc 8 (entget (entnext f)))))))"
                )
            );
        }

        [Fact]
        public void AWalkOfTheLayers_ThatGivesEachLayerAColour_ListsTheLayersOfAWalkThatChangesNothing_AndTheColoursAreChanged()
        {
            string plain = Walk(Drawn(), "LAYER", "");
            Assert.Equal("(\"0\" \"L1\" \"L2\" \"L3\")", plain);
            CadCommandSession session = Drawn();

            Assert.Equal(
                plain,
                Walk(
                    session,
                    "LAYER",
                    "(entmod (subst (cons 62 (+ 4 n)) (assoc 62 r) (entget (tblobjname \"LAYER\" (cdr (assoc 2 r))))))"
                )
            );

            Assert.Equal(
                "(4 5 6 7)",
                Value(
                    session,
                    "(mapcar '(lambda (s) (cdr (assoc 62 (tblsearch \"LAYER\" s)))) '(\"0\" \"L1\" \"L2\" \"L3\"))"
                )
            );
        }

        [Fact]
        public void ABlockMadeDuringTheWalk_IsListedAfterTheOthers()
        {
            CadCommandSession session = Drawn();

            Assert.Equal(
                "(\"B0\" \"B1\" \"B2\" \"B3\" \"B4\" \"B5\" \"NEWB\")",
                Walk(
                    session,
                    "BLOCK",
                    "(if (= n 2) (progn (entmake (quote ((0 . \"BLOCK\") (2 . \"NEWB\") (70 . 0) (10 0.0 0.0 0.0)))) (progn (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))) (entmake '((0 . \"ENDBLK\"))))))"
                )
            );
        }

        [Fact]
        public void ALayerMadeOrRenamedDuringTheWalk_IsSeenByTheWalkAndBySearch()
        {
            CadCommandSession session = Drawn();
            Value(session, "(tblsearch \"LAYER\" \"L1\" T)");
            Assert.Equal("\"L2\"", Value(session, "(cdr (assoc 2 (tblnext \"LAYER\")))"));

            // A record renamed is listed under its new name where it was, and the old name is not there.
            Value(session, "(setq d (entget (tblobjname \"LAYER\" \"L3\")))");
            Value(session, "(entmod (subst (cons 2 \"L3X\") (assoc 2 d) d))");
            Assert.Equal("\"L3X\"", Value(session, "(cdr (assoc 2 (tblnext \"LAYER\")))"));
            Assert.Equal("nil", Value(session, "(tblsearch \"LAYER\" \"L3\")"));
            Assert.Equal("\"L3X\"", Value(session, "(cdr (assoc 2 (tblsearch \"LAYER\" \"L3X\")))"));

            // A record made is listed at the end.
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"L4\") (70 . 0) (62 . 1) (6 . \"Continuous\")))"
            );
            Assert.Equal("\"L4\"", Value(session, "(cdr (assoc 2 (tblnext \"LAYER\")))"));
            Assert.Equal("nil", Value(session, "(tblnext \"LAYER\")"));
        }

        [Fact]
        public void ABlockRenamedOrErasedDuringTheWalk_IsSeenByTheWalkAndBySearch()
        {
            CadCommandSession session = Drawn();
            Value(session, "(tblsearch \"BLOCK\" \"B1\" T)");
            Assert.Equal("\"B2\"", Value(session, "(cdr (assoc 2 (tblnext \"BLOCK\")))"));

            Run(session, "-RENAME", "Block", "B4", "B4X");
            Assert.Equal("nil", Value(session, "(tblsearch \"BLOCK\" \"B4\")"));
            Assert.Equal("\"B4X\"", Value(session, "(cdr (assoc 2 (tblsearch \"BLOCK\" \"B4X\")))"));

            Run(session, "-PURGE", "Blocks", "B3", "N");
            Assert.Equal("nil", Value(session, "(tblsearch \"BLOCK\" \"B3\")"));
            Assert.Equal("\"B4X\"", Value(session, "(cdr (assoc 2 (tblnext \"BLOCK\")))"));
            Assert.Equal("\"B5\"", Value(session, "(cdr (assoc 2 (tblnext \"BLOCK\")))"));
            Assert.Equal("nil", Value(session, "(tblnext \"BLOCK\")"));
        }

        [Fact]
        public void AStepUndoneDuringTheWalk_TakesItsRecordOutOfTheWalk()
        {
            CadCommandSession session = Drawn();
            Assert.Equal("\"B0\"", Value(session, "(cdr (assoc 2 (tblnext \"BLOCK\" T)))"));
            Value(
                session,
                "(progn (entmake '((0 . \"BLOCK\") (2 . \"NEWB\") (70 . 0) (10 0.0 0.0 0.0))) (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))) (entmake '((0 . \"ENDBLK\"))) t)"
            );
            Assert.NotEqual("nil", Value(session, "(tblsearch \"BLOCK\" \"NEWB\")"));

            Run(session, "U");
            Assert.Equal("nil", Value(session, "(tblsearch \"BLOCK\" \"NEWB\")"));
            Assert.Equal("\"B1\"", Value(session, "(cdr (assoc 2 (tblnext \"BLOCK\")))"));
        }

        [Fact]
        public void TblsearchWithSetNext_ThenWrites_ContinuesAfterTheRecordSearched()
        {
            CadCommandSession session = Drawn();
            Value(session, "(tblsearch \"BLOCK\" \"B2\" T)");
            Value(session, "(entmod (list (cons -1 m) '(62 . 1)))");
            Value(session, "(entmod (list (cons -1 (entnext (tblobjname \"BLOCK\" \"B0\"))) '(62 . 2)))");
            Assert.Equal("\"B3\"", Value(session, "(cdr (assoc 2 (tblnext \"BLOCK\")))"));
        }
    }
}
