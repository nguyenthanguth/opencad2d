using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Edge-case parity tests for the audit33 AutoLISP speed fixes (#8, #9, #10, #11, #27, #28, #29):
    /// verifies that every cached / indexed fast path produces the exact same AutoLISP results as AutoCAD 2021.
    /// </summary>
    public sealed class LispSpeedParityTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void Row08_SelectionSetAcrossMultipleChunks_PreservesInsertionOrderOnFrontMiddleAndBackRemoval()
        {
            var db = new DxfDatabase("AC1027");
            const int total = 600; // > 2 chunks of 256

            for (int i = 0; i < total; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0)));
            }

            CadCommandSession session = Session(CadDocument.From(db, "chunks.dxf"));
            Value(
                session,
                "(progn"
                    + " (setq all (ssget \"X\") ss (ssadd) i 0)"
                    + " (while (< i (sslength all)) (ssadd (ssname all i) ss) (setq i (1+ i)))"
                    + " (sslength ss))"
            );

            // Delete from front (index 0), middle (index 300), and back (last index), then verify order via ssname.
            Assert.Equal("600", Value(session, "(sslength ss)"));
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(progn"
                        + " (setq first (ssname ss 0) second (ssname ss 1) mid (ssname ss 300) afterMid (ssname ss 301) lastE (ssname ss 599))"
                        + " (ssdel first ss)"
                        + " (ssdel mid ss)"
                        + " (ssdel lastE ss)"
                        + " (and (= (sslength ss) 597)"
                        + "      (eq (ssname ss 0) second)"
                        + "      (eq (ssname ss 299) afterMid)"
                        + "      (not (ssmemb first ss))"
                        + "      (not (ssmemb mid ss))"
                        + "      (not (ssmemb lastE ss))"
                        + "      (null (ssdel first ss))))"
                )
            );

            // Classic AutoLISP drain-from-index-0 idiom across chunks.
            Assert.Equal(
                "0",
                Value(session, "(progn (while (> (sslength ss) 0) (ssdel (ssname ss 0) ss)) (sslength ss))")
            );
        }

        [Fact]
        public void Row08_ChainedEntdelRestores_ResolveThroughReverseRenameMap()
        {
            CadCommandSession session = Q5();

            // Put e1 into ss, erase+restore e1 twice (chained rename h0 -> h1 -> h2), then query ss using the new handle.
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(progn"
                        + " (setq e1 (entnext) ss (ssadd e1))"
                        + " (entdel e1) (entdel e1)"
                        + " (entdel e1) (entdel e1)"
                        // Brought back, it stands first where it stood: AutoCAD 2021's entlast is still the last drawn.
                        + " (setq eNow (entnext))"
                        + " (ssadd eNow ss)"
                        + " (and (= (sslength ss) 1)"
                        + "      (not (null (ssmemb eNow ss)))"
                        + "      (not (null (ssdel eNow ss)))"
                        + "      (= (sslength ss) 0)))"
                )
            );
        }

        [Fact]
        public void Row09_FindItem_FindsXrecordsTableRecordsBlockEntitiesFollowersAndMissesCleanly()
        {
            var db = new DxfDatabase("AC1027");
            var def = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(def);
            var inBlock = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
            def.AppendEntity(inBlock);

            CadCommandSession session = Session(CadDocument.From(db, "finditem.dxf"));
            Value(session, "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"hello\"))))");
            Value(session, "(setq lay (tblobjname \"LAYER\" \"0\"))");
            Value(session, "(setq blk (tblobjname \"BLOCK\" \"B1\"))");

            Assert.Equal("\"XRECORD\"", Value(session, "(cdr (assoc 0 (entget xr)))"));
            Assert.Equal("\"LAYER\"", Value(session, "(cdr (assoc 0 (entget lay)))"));
            Assert.Equal("\"BLOCK\"", Value(session, "(cdr (assoc 0 (entget blk)))"));
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget (entnext blk))))"));
            Assert.Equal("nil", Value(session, "(handent \"DEADBEEF\")"));

            // Heavyweight polyline with VERTEX + SEQEND followers.
            Value(
                session,
                "(progn"
                    + " (entmake '((0 . \"POLYLINE\") (66 . 1)))"
                    + " (entmake '((0 . \"VERTEX\") (10 0.0 0.0 0.0)))"
                    + " (entmake '((0 . \"VERTEX\") (10 5.0 0.0 0.0)))"
                    + " (entmake '((0 . \"SEQEND\"))))"
            );
            Assert.Equal("\"VERTEX\"", Value(session, "(cdr (assoc 0 (entget (entnext (entlast)))))"));
        }

        [Fact]
        public void Row10_EntMakeXWithXdataAndTableRecord_AndEntLastAfterErase_MatchAutoCad()
        {
            CadCommandSession session = Q5();
            Value(session, "(regapp \"APP10\")");

            // Entmakex with XDATA -3 writes XDATA onto the created entity and returns its name == entlast.
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(progn"
                        + " (setq e (entmakex '((0 . \"LINE\") (8 . \"0\") (10 0.0 0.0 0.0) (11 3.0 4.0 0.0) (-3 (\"APP10\" (1000 . \"ok\"))))))"
                        + " (and (eq e (entlast))"
                        + "      (equal (cdr (assoc 1000 (cdadr (assoc -3 (entget e '(\"APP10\")))))) \"ok\")))"
                )
            );

            // Erasing the last entity falls back to the previous live entity for entlast.
            Assert.Equal("T", Value(session, "(progn (entdel e) (not (eq e (entlast))))"));

            // Entmakex of a table record returns its entity name.
            Assert.Equal(
                "\"LAY10\"",
                Value(
                    session,
                    "(cdr (assoc 2 (entget (entmakex '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"LAY10\") (70 . 0) (62 . 3) (6 . \"Continuous\"))))))"
                )
            );
        }

        [Fact]
        public void Row11_EntUpd_MarksDisplayStaleWithoutDroppingHandleIndex()
        {
            CadCommandSession session = Q5();
            CadDocument doc = session.Document;
            doc.GetDisplay(doc.ModelSpace);

            string handle = Value(session, "(progn (setq e1 (entnext)) (cdr (assoc 5 (entget e1))))").Trim('"');
            Assert.True(doc.TryPeekKept(handle, out _));

            // Modify via entmod + entupd: handle index remains populated (no full Regen wipe) and display reflects the change.
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(progn"
                        + " (setq d (entget e1))"
                        + " (entmod (subst '(11 25.0 0.0 0.0) (assoc 11 d) d))"
                        + " (eq e1 (entupd e1)))"
                )
            );
            Assert.True(doc.TryPeekKept(handle, out _));

            DisplayList2 updated = doc.GetDisplay(doc.ModelSpace);
            Assert.True(updated.Bounds.MaxX >= 25.0 - 1e-6);
        }

        [Fact]
        public void Row27_MultiColumnMText_EntNextSkipsLinkedColumnAndRefreshesIfXdataChanges()
        {
            var db = new DxfDatabase("AC1027");
            var parent = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Width = 40.0,
                Contents = "Col 1",
            };
            var child = new DxfMText
            {
                Location = new GeoPoint3(50, 0, 0),
                TextHeight = 2.5,
                Width = 40.0,
                Contents = "Col 2",
            };
            var line = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(parent);
            db.ModelSpace.AppendEntity(child);
            db.ModelSpace.AppendEntity(line);
            parent.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD"),
                new DxfTypedValue(1000, "ACAD_MTEXT_COLUMNS_BEGIN"),
                new DxfTypedValue(1005, child.Handle),
                new DxfTypedValue(1000, "ACAD_MTEXT_COLUMNS_END"),
            };

            CadDocument doc = CadDocument.From(db, "col.dxf");
            CadCommandSession session = Session(doc);
            // Child is hidden as a linked column -> only 2 entities walked (parent, line).
            Assert.Equal(
                "2",
                Value(session, "(progn (setq e (entnext) c 0) (while e (setq c (1+ c) e (entnext e))) c)")
            );

            // Clearing the ACAD XDATA application (1001 alone removes the app) invalidates BlockIndex via File.EditCount.
            parent.XData = new[] { new DxfTypedValue(1001, "ACAD") };
            doc.Regen();
            Assert.Equal(
                "3",
                Value(session, "(progn (setq e (entnext) c 0) (while e (setq c (1+ c) e (entnext e))) c)")
            );
        }

        [Fact]
        public void Row28_TblNextSeesLayerAddedMidWalk_AndTblSearchSetNextMatchesAutoCad()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"LA1\") (70 . 0) (62 . 1) (6 . \"Continuous\")))"
            );
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"LA2\") (70 . 0) (62 . 2) (6 . \"Continuous\")))"
            );

            // AutoCAD 2021 (accoreconsole probe): (tblsearch "LAYER" "LA1" T) -> (tblnext "LAYER") is LA2;
            // adding LA3 mid-walk -> next (tblnext "LAYER") is LA3.
            Value(session, "(tblsearch \"LAYER\" \"LA1\" T)");
            Assert.Equal("\"LA2\"", Value(session, "(cdr (assoc 2 (tblnext \"LAYER\")))"));
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"LA3\") (70 . 0) (62 . 3) (6 . \"Continuous\")))"
            );
            Assert.Equal("\"LA3\"", Value(session, "(cdr (assoc 2 (tblnext \"LAYER\")))"));
            Assert.Equal("nil", Value(session, "(tblnext \"LAYER\")"));
        }

        [Fact]
        public void Row29_SsgetCompoundFilters_MatchAutoCadForOrNotXorXdataAndMTextExtents()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS", ColorIndex = 1 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "NOTES", ColorIndex = 2 });
            db.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "ARIAL29",
                    FileName = "arial.ttf",
                    Font = new DxfFontDescriptor("Arial", false, false, 0, 0),
                }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "WALLS" }
            );
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "0" });
            db.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(0, 10, 0),
                    TextHeight = 2.5,
                    Width = 50.0,
                    Contents = "Hello MText World",
                    Layer = "NOTES",
                    TextStyleName = "ARIAL29",
                }
            );
            CadCommandSession session = Session(CadDocument.From(db, "filter.dxf"));
            Value(session, "(regapp \"TAG29\")");
            Value(
                session,
                "(entmakex '((0 . \"CIRCLE\") (8 . \"WALLS\") (10 20.0 0.0 0.0) (40 . 5.0) (-3 (\"TAG29\" (1000 . \"v\")))))"
            );

            // Pure fast-field filters (0 + 8)
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"LINE\") (8 . \"WALLS\"))))"));
            Assert.Equal(
                "3",
                Value(
                    session,
                    "(sslength (ssget \"X\" '((-4 . \"<OR\") (0 . \"LINE\") (8 . \"WALLS\") (-4 . \"OR>\"))))"
                )
            );
            Assert.Equal(
                "2",
                Value(
                    session,
                    "(sslength (ssget \"X\" '((-4 . \"<XOR\") (0 . \"LINE\") (8 . \"WALLS\") (-4 . \"XOR>\"))))"
                )
            );
            Assert.Equal(
                "2",
                Value(session, "(sslength (ssget \"X\" '((-4 . \"<NOT\") (0 . \"LINE\") (-4 . \"NOT>\"))))")
            );

            // Mixed fast + slow clauses: OR(0=="LINE", 40==5.0) -> 2 lines + 1 circle = 3
            Assert.Equal(
                "3",
                Value(session, "(sslength (ssget \"X\" '((-4 . \"<OR\") (0 . \"LINE\") (40 . 5.0) (-4 . \"OR>\"))))")
            );

            // XDATA (-3) clause
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((-3 (\"TAG29\")))))"));

            // MTEXT measured extent (42 / 43) still measured when filter inspects 42 or 43
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"MTEXT\") (-4 . \">\") (42 . 1.0))))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"MTEXT\") (-4 . \">\") (43 . 1.0))))"));
        }
    }
}
