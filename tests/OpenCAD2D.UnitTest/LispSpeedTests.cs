using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Timing tests for audit33 AutoLISP speed rows (#8, #9, #10, #11, #27, #28, #29):
    /// each test runs 3 measured iterations at two drawing sizes, prints individual run times and medians,
    /// verifies the exact LISP results, and guards against O(N^2) / O(M*N) regressions.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LispSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        public LispSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadDocument DrawingWithLines(int count, string layer = "0")
        {
            var db = new DxfDatabase("AC1027");

            if (!string.Equals(layer, "0", StringComparison.OrdinalIgnoreCase))
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = layer, ColorIndex = 1 });
            }

            for (int i = 0; i < count; i++)
            {
                double x = (i % 200) * 10.0;
                double y = (i / 200) * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0.0), new GeoPoint3(x + 5.0, y, 0.0)) { Layer = layer };
                db.ModelSpace.AppendEntity(line);
            }

            return CadDocument.From(db, "lisp-speed.dxf");
        }

        private double MeasureMedianMs(string label, Func<Action> prepare, Action<int> run, int runs = 3)
        {
            // Warm up once on the first prepared case? No: run 3 timed runs directly so setup is clean each run.
            double[] samples = new double[runs];

            for (int i = 0; i < runs; i++)
            {
                Action teardown = prepare();
                var sw = Stopwatch.StartNew();
                run(i);
                sw.Stop();
                samples[i] = sw.Elapsed.TotalMilliseconds;
                teardown?.Invoke();
            }

            double[] sorted = samples.OrderBy(v => v).ToArray();
            double median = sorted[sorted.Length / 2];
            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}: runs=[{1:F1}, {2:F1}, {3:F1}] ms, median={4:F1} ms",
                    label,
                    samples[0],
                    samples[1],
                    samples[2],
                    median
                )
            );
            return median;
        }

        // Row #8: LispSelectionSet (ssadd / ssmemb / ssdel) and FindInSet with HasRenames.
        [Fact]
        [Trait("Category", "Timing")]
        public void Row08_SelectionSetAddMembDel_AndHasRenames_ScaleLinearly()
        {
            const int smallSize = 5_000;
            const int largeSize = 20_000;

            double RunAddDel(int size)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row08 ssadd+ssmemb+ssdel N=" + size,
                    () =>
                    {
                        CadDocument doc = DrawingWithLines(size);
                        session = Session(doc);
                        Assert.Equal(
                            size.ToString(CultureInfo.InvariantCulture),
                            Value(session, "(setq all (ssget \"X\")) (sslength all)")
                        );
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq ss (ssadd) i 0 n (sslength all) hits 0)"
                                + " (while (< i n) (ssadd (ssname all i) ss) (setq i (1+ i)))"
                                + " (setq i 0)"
                                + " (while (< i n) (if (ssmemb (ssname all i) ss) (setq hits (1+ hits))) (setq i (1+ i)))"
                                + " (setq i 0)"
                                + " (while (< i n) (ssdel (ssname all i) ss) (setq i (1+ i)))"
                                + " (list hits (sslength ss)))"
                        );
                        Assert.Equal("(" + size.ToString(CultureInfo.InvariantCulture) + " 0)", result);
                    }
                );
            }

            double RunHasRenamesMiss(int size)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row08 HasRenames ssmemb-miss N=" + size,
                    () =>
                    {
                        CadDocument doc = DrawingWithLines(size + 2);
                        session = Session(doc);
                        // Trigger HasRenames by erasing and restoring 1 entity, then build a set of size entities
                        // and test ssmemb on an entity NOT in the set.
                        Value(
                            session,
                            "(progn"
                                + " (setq all (ssget \"X\"))"
                                + " (setq e0 (ssname all 0))"
                                + " (setq outside (ssname all 1))"
                                + " (entdel e0) (entdel e0)"
                                + " (setq ss (ssadd) i 2 n (sslength all))"
                                + " (while (< i n) (ssadd (ssname all i) ss) (setq i (1+ i)))"
                                + " (sslength ss))"
                        );
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq i 0 misses 0)"
                                + " (while (< i 500) (if (not (ssmemb outside ss)) (setq misses (1+ misses))) (setq i (1+ i)))"
                                + " misses)"
                        );
                        Assert.Equal("500", result);
                    }
                );
            }

            double addDelSmall = RunAddDel(smallSize);
            double addDelLarge = RunAddDel(largeSize);
            double renamesSmall = RunHasRenamesMiss(smallSize);
            double renamesLarge = RunHasRenamesMiss(largeSize);

            Assert.True(
                addDelLarge < 800.0,
                $"Row08 ssadd+ssmemb+ssdel at N={largeSize} took {addDelLarge:F1} ms (small={addDelSmall:F1} ms)"
            );
            Assert.True(
                renamesLarge < 300.0,
                $"Row08 HasRenames miss at N={largeSize} took {renamesLarge:F1} ms (small={renamesSmall:F1} ms)"
            );
        }

        // Row #9: FindItem on OBJECTS (XRECORD / dictnext / entget) and nonexistent / erased handles (handent).
        [Fact]
        [Trait("Category", "Timing")]
        public void Row09_FindItemOnXrecordsAndMissingHandles_DoesNotScanAllEntities()
        {
            const int smallSize = 5_000;
            const int largeSize = 20_000;
            const int lookups = 1_000;

            double RunXrecordLookup(int entityCount)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row09 XRECORD entget N=" + entityCount + " M=" + lookups,
                    () =>
                    {
                        CadDocument doc = DrawingWithLines(entityCount);
                        session = Session(doc);
                        string created = Value(
                            session,
                            "(progn"
                                + " (setq xlist nil i 0)"
                                + " (while (< i "
                                + lookups.ToString(CultureInfo.InvariantCulture)
                                + ")"
                                + "   (setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"v\"))))"
                                + "   (setq xlist (cons xr xlist))"
                                + "   (setq i (1+ i)))"
                                + " (length xlist))"
                        );
                        Assert.Equal(lookups.ToString(CultureInfo.InvariantCulture), created);
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq cur xlist ok 0)"
                                + " (while cur"
                                + "   (if (equal (cdr (assoc 0 (entget (car cur)))) \"XRECORD\") (setq ok (1+ ok)))"
                                + "   (setq cur (cdr cur)))"
                                + " ok)"
                        );
                        Assert.Equal(lookups.ToString(CultureInfo.InvariantCulture), result);
                    }
                );
            }

            double RunMissingHandent(int entityCount)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row09 missing handent N=" + entityCount + " M=" + lookups,
                    () =>
                    {
                        CadDocument doc = DrawingWithLines(entityCount);
                        session = Session(doc);
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq i 0 nils 0)"
                                + " (while (< i "
                                + lookups.ToString(CultureInfo.InvariantCulture)
                                + ")"
                                + "   (if (null (handent \"FFFFFFFE\")) (setq nils (1+ nils)))"
                                + "   (setq i (1+ i)))"
                                + " nils)"
                        );
                        Assert.Equal(lookups.ToString(CultureInfo.InvariantCulture), result);
                    }
                );
            }

            double xrecSmall = RunXrecordLookup(smallSize);
            double xrecLarge = RunXrecordLookup(largeSize);
            double missSmall = RunMissingHandent(smallSize);
            double missLarge = RunMissingHandent(largeSize);

            Assert.True(
                xrecLarge < 500.0,
                $"Row09 XRECORD entget at N={largeSize} took {xrecLarge:F1} ms (small={xrecSmall:F1} ms)"
            );
            Assert.True(
                missLarge < 300.0,
                $"Row09 missing handent at N={largeSize} took {missLarge:F1} ms (small={missSmall:F1} ms)"
            );
        }

        // Row #10: EntMakeX, WriteMadeXdata (-3), and EntMake + EntLast in a loop on a large drawing.
        [Fact]
        [Trait("Category", "Timing")]
        public void Row10_EntMakeXAndEntLastLoop_DoesNotRebuildBlockIndexEachStep()
        {
            const int smallExisting = 5_000;
            const int smallMake = 500;
            const int largeExisting = 20_000;
            const int largeMake = 1_000;

            double RunEntMakeX(int existing, int toMake)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row10 entmakex+xdata N=" + existing + " M=" + toMake,
                    () =>
                    {
                        CadDocument doc = DrawingWithLines(existing);
                        session = Session(doc);
                        Value(session, "(regapp \"P33APP\")");
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq i 0 ok 0)"
                                + " (while (< i "
                                + toMake.ToString(CultureInfo.InvariantCulture)
                                + ")"
                                + "   (setq e (entmakex (list '(0 . \"LINE\") '(8 . \"0\") (list 10 (float i) 0.0 0.0) (list 11 (float i) 5.0 0.0) '(-3 (\"P33APP\" (1000 . \"tag\"))))))"
                                + "   (if (and e (eq e (entlast))) (setq ok (1+ ok)))"
                                + "   (setq i (1+ i)))"
                                + " ok)"
                        );
                        Assert.Equal(toMake.ToString(CultureInfo.InvariantCulture), result);
                    }
                );
            }

            double smallMs = RunEntMakeX(smallExisting, smallMake);
            double largeMs = RunEntMakeX(largeExisting, largeMake);

            Assert.True(
                largeMs < 1_500.0,
                $"Row10 entmakex+entlast at N={largeExisting}, M={largeMake} took {largeMs:F1} ms (small={smallMs:F1} ms)"
            );
        }

        // Row #11: EntUpd inside (entmod d) (entupd e) loop must not wipe _byHandle via full Regen().
        [Fact]
        [Trait("Category", "Timing")]
        public void Row11_EntModAndEntUpdLoop_DoesNotRebuildHandleIndexEachCall()
        {
            const int smallExisting = 5_000;
            const int smallEdits = 250;
            const int largeExisting = 20_000;
            const int largeEdits = 500;

            double RunEntUpdLoop(int existing, int edits)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row11 entmod+entupd N=" + existing + " M=" + edits,
                    () =>
                    {
                        CadDocument doc = DrawingWithLines(existing);
                        session = Session(doc);
                        // Ensure display list is built so invalidation path is exercised.
                        doc.GetDisplay(doc.ModelSpace);
                        Value(session, "(setq ss (ssget \"X\"))");
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq i 0 ok 0)"
                                + " (while (< i "
                                + edits.ToString(CultureInfo.InvariantCulture)
                                + ")"
                                + "   (setq e (ssname ss i))"
                                + "   (setq d (entget e))"
                                + "   (entmod (subst (list 11 9.0 (float i) 0.0) (assoc 11 d) d))"
                                + "   (if (eq e (entupd e)) (setq ok (1+ ok)))"
                                + "   (setq i (1+ i)))"
                                + " ok)"
                        );
                        Assert.Equal(edits.ToString(CultureInfo.InvariantCulture), result);
                    }
                );
            }

            double smallMs = RunEntUpdLoop(smallExisting, smallEdits);
            double largeMs = RunEntUpdLoop(largeExisting, largeEdits);

            Assert.True(
                largeMs < 1_500.0,
                $"Row11 entmod+entupd at N={largeExisting}, M={largeEdits} took {largeMs:F1} ms (small={smallMs:F1} ms)"
            );
        }

        // Row #27: entnext walk on a space containing a multi-column MTEXT must keep BlockIndex cached.
        [Fact]
        [Trait("Category", "Timing")]
        public void Row27_EntNextWalkWithMultiColumnMText_ScalesLinearly()
        {
            const int smallSize = 2_000;
            const int largeSize = 6_000;

            double RunWalk(int lineCount)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row27 entnext with multi-column MTEXT N=" + lineCount,
                    () =>
                    {
                        var db = new DxfDatabase("AC1027");
                        var parent = new DxfMText
                        {
                            Location = new GeoPoint3(0, 0, 0),
                            TextHeight = 2.5,
                            Width = 40.0,
                            Contents = "Column 1",
                        };
                        var child = new DxfMText
                        {
                            Location = new GeoPoint3(50, 0, 0),
                            TextHeight = 2.5,
                            Width = 40.0,
                            Contents = "Column 2",
                        };
                        db.ModelSpace.AppendEntity(parent);
                        db.ModelSpace.AppendEntity(child);
                        parent.XData = new[]
                        {
                            new DxfTypedValue(1001, "ACAD"),
                            new DxfTypedValue(1000, "ACAD_MTEXT_COLUMNS_BEGIN"),
                            new DxfTypedValue(1005, child.Handle),
                            new DxfTypedValue(1000, "ACAD_MTEXT_COLUMNS_END"),
                        };

                        for (int i = 0; i < lineCount; i++)
                        {
                            db.ModelSpace.AppendEntity(
                                new DxfLine(new GeoPoint3(i, 10.0, 0.0), new GeoPoint3(i + 1.0, 10.0, 0.0))
                            );
                        }

                        session = Session(CadDocument.From(db, "multicolumn.dxf"));
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq e (entnext) cnt 0)"
                                + " (while e (setq cnt (1+ cnt) e (entnext e)))"
                                + " cnt)"
                        );
                        Assert.Equal((lineCount + 1).ToString(CultureInfo.InvariantCulture), result);
                    }
                );
            }

            double smallMs = RunWalk(smallSize);
            double largeMs = RunWalk(largeSize);

            Assert.True(
                largeMs < 400.0,
                $"Row27 entnext with multi-column MTEXT at N={largeSize} took {largeMs:F1} ms (small={smallMs:F1} ms)"
            );
        }

        // Row #28: tblnext and tblsearch over many table records.
        [Fact]
        [Trait("Category", "Timing")]
        public void Row28_TblNextAndTblSearchOverManyLayers_ScaleLinearly()
        {
            const int smallLayers = 500;
            const int largeLayers = 2_000;

            double RunTblNext(int layerCount)
            {
                CadCommandSession session = null;
                return MeasureMedianMs(
                    "Row28 tblnext LAYER T=" + layerCount,
                    () =>
                    {
                        var db = new DxfDatabase("AC1027");

                        for (int i = 0; i < layerCount; i++)
                        {
                            db.LayerTable.Add(
                                new DxfLayerTableRecord
                                {
                                    Name = "L_" + i.ToString("D5", CultureInfo.InvariantCulture),
                                    ColorIndex = 7,
                                }
                            );
                        }

                        session = Session(CadDocument.From(db, "layers.dxf"));
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(
                            session,
                            "(progn"
                                + " (setq r (tblnext \"LAYER\" T) cnt 0)"
                                + " (while r (setq cnt (1+ cnt) r (tblnext \"LAYER\")))"
                                + " cnt)"
                        );
                        // Layer "0" + layerCount added layers
                        Assert.Equal((layerCount + 1).ToString(CultureInfo.InvariantCulture), result);
                    }
                );
            }

            double smallMs = RunTblNext(smallLayers);
            double largeMs = RunTblNext(largeLayers);

            Assert.True(
                largeMs < 250.0,
                $"Row28 tblnext at T={largeLayers} took {largeMs:F1} ms (small={smallMs:F1} ms)"
            );
        }

        // Row #29: ssget "X" with compound filter '((0 . "LINE") (8 . "WALLS")) over drawing with many MTEXTs.
        [Fact]
        [Trait("Category", "Timing")]
        public void Row29_SsgetCompoundFilterWithManyMTexts_SkipsUnneededParsingAndFontLayout()
        {
            const int smallTotal = 5_000;
            const int largeTotal = 20_000;

            double RunSsget(int total)
            {
                CadCommandSession session = null;
                int expectedLinesOnWalls = 0;
                return MeasureMedianMs(
                    "Row29 ssget compound filter N=" + total,
                    () =>
                    {
                        var db = new DxfDatabase("AC1027");
                        db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS", ColorIndex = 1 });
                        db.LayerTable.Add(new DxfLayerTableRecord { Name = "NOTES", ColorIndex = 2 });
                        db.TextStyleTable.Add(
                            new DxfTextStyleTableRecord
                            {
                                Name = "ARIAL_NOTES",
                                Font = new DxfFontDescriptor("Arial", false, false, 0, 0),
                            }
                        );
                        expectedLinesOnWalls = 0;
                        int mtextEvery = 7; // ~14% MTEXT (~2857 at 20 000)

                        for (int i = 0; i < total; i++)
                        {
                            double x = (i % 200) * 10.0;
                            double y = (i / 200) * 10.0;

                            if (i % mtextEvery == 0)
                            {
                                db.ModelSpace.AppendEntity(
                                    new DxfMText
                                    {
                                        Location = new GeoPoint3(x, y, 0.0),
                                        TextHeight = 2.5,
                                        Width = 50.0,
                                        Contents = "Room label " + i.ToString(CultureInfo.InvariantCulture),
                                        Layer = "NOTES",
                                        TextStyleName = "ARIAL_NOTES",
                                    }
                                );
                            }
                            else if (i % 5 == 0)
                            {
                                db.ModelSpace.AppendEntity(
                                    new DxfLine(new GeoPoint3(x, y, 0.0), new GeoPoint3(x + 5.0, y, 0.0))
                                    {
                                        Layer = "WALLS",
                                    }
                                );
                                expectedLinesOnWalls++;
                            }
                            else
                            {
                                db.ModelSpace.AppendEntity(
                                    new DxfLine(new GeoPoint3(x, y, 0.0), new GeoPoint3(x + 5.0, y, 0.0))
                                    {
                                        Layer = "0",
                                    }
                                );
                            }
                        }

                        session = Session(CadDocument.From(db, "ssget-filter.dxf"));
                        return null;
                    },
                    _ =>
                    {
                        string result = Value(session, "(sslength (ssget \"X\" '((0 . \"LINE\") (8 . \"WALLS\"))))");
                        Assert.Equal(expectedLinesOnWalls.ToString(CultureInfo.InvariantCulture), result);
                    }
                );
            }

            double smallMs = RunSsget(smallTotal);
            double largeMs = RunSsget(largeTotal);

            Assert.True(
                largeMs < 200.0,
                $"Row29 ssget compound filter at N={largeTotal} took {largeMs:F1} ms (small={smallMs:F1} ms)"
            );
        }
    }
}
