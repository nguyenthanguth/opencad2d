using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Verifies <see cref="PickIndex"/> binning by <see cref="DisplayItem2.VisibleBounds"/> and in-place updates after
    /// small edits against fresh builds.
    /// </summary>
    public class PickIndexIncrementalTests
    {
        [Fact]
        public void ClippedItemIsBinnedByVisibleBounds_WindowFindsVisiblePartAndHiddenPartIsNotIndexed()
        {
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var list = new DisplayList2();

            // 100 background lines over [0, 0]..[1000, 1000] so the grid has 10x10 cells (100x100 each).
            for (int i = 0; i < 100; i++)
            {
                double x = (i % 10) * 100.0 + 10.0;
                double y = (i / 10) * 100.0 + 10.0;
                int s = list.Count;
                list.Add(new DisplayPolyline2(new[] { x, y, x + 20.0, y }, false, style, "BG" + i, "0"));
                list.AddRun("BG" + i, s, 0, null);
            }

            // A huge clipped item whose Bounds span [0, 0]..[1000, 1000] (the entire drawing, which would land in _large
            // if binned by Bounds) while its VisibleBounds lie only in [440, 440]..[460, 460].
            var clip = new DisplayClipRegion(
                new DisplayClip2(new[] { 440.0, 440.0, 460.0, 440.0, 460.0, 460.0, 440.0, 460.0 }, new double[4]),
                null
            );
            var clippedLine = new DisplayPolyline2(new[] { 0.0, 0.0, 1000.0, 1000.0 }, false, style, "CLIP1", "0")
            {
                BlockClip = clip,
            };
            int clippedStart = list.Count;
            list.Add(clippedLine);
            list.AddRun("CLIP1", clippedStart, 0, null);

            var index = new PickIndex(list);

            // A window around the visible part [440..460] finds it.
            Assert.Contains("CLIP1", index.Window(new DisplayBox(435, 435, 465, 465)));
            Assert.Contains("CLIP1", index.Crossing(new DisplayBox(445, 442, 455, 458)));
            Assert.Contains("CLIP1", index.Pick(450, 450, 1.0));

            // The hidden part around [50, 50] (inside Bounds but outside VisibleBounds) is neither picked, crossed, nor
            // returned by IndicesIn or ItemsNear.
            Assert.DoesNotContain("CLIP1", index.Pick(50, 50, 1.0));
            Assert.DoesNotContain("CLIP1", index.Crossing(new DisplayBox(45, 45, 55, 55)));
            Assert.DoesNotContain(clippedStart, index.IndicesIn(new DisplayBox(40, 40, 60, 60)));
            Assert.DoesNotContain(clippedLine, index.ItemsNear(new DisplayBox(40, 40, 60, 60)));
            Assert.Contains(clippedStart, index.IndicesIn(new DisplayBox(435, 435, 465, 465)));
        }

        [Fact]
        public void WidePolylineAndTextWindowAndCrossingMatchAutoCad2021()
        {
            var db = new DxfDatabase("AC1027");
            var pline = new DxfPolyline();
            pline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 20, 20);
            pline.AddVertexAt(1, new GeoPoint2(100, 0), 0, 20, 20);
            db.ModelSpace.AppendEntity(pline);

            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 50, 0),
                Height = 10.0,
                TextString = "HELLO",
            };
            db.ModelSpace.AppendEntity(text);

            CadDocument doc = CadDocument.From(db, "wide-and-text.dxf");
            PickIndex index = doc.GetPickIndex(doc.ModelSpace);

            // Wide polyline (width 20 along y=0): window around centerline only misses it; window around full width finds it;
            // crossing touching the wide top edge at y=10 finds it (matching AutoCAD 2021 accoreconsole probe).
            Assert.DoesNotContain(pline.Handle, index.Window(new DisplayBox(-1, -2, 101, 2)));
            Assert.Contains(pline.Handle, index.Window(new DisplayBox(-1, -12, 101, 12)));
            Assert.Contains(pline.Handle, index.Crossing(new DisplayBox(45, 8, 55, 12)));

            // TEXT "HELLO" height 10 at (0, 50): narrow window misses it; full window and right-half crossing find it.
            Assert.DoesNotContain(text.Handle, index.Window(new DisplayBox(-1, 49, 5, 62)));
            Assert.Contains(text.Handle, index.Window(new DisplayBox(-5, 45, 80, 70)));
            Assert.Contains(text.Handle, index.Crossing(new DisplayBox(20, 52, 35, 58)));
        }

        [Fact]
        public void SmallEditsUpdatePickIndexInPlace_LargeEditsAndRegenRebuildIt()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Half" });
            var handles = new List<string>();

            for (int i = 0; i < 500; i++)
            {
                double x = (i % 25) * 20.0;
                double y = (i / 25) * 20.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 10, y, 0))
                {
                    Layer = i < 250 ? "Half" : "0",
                };
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            CadDocument doc = CadDocument.From(db, "inplace-threshold.dxf");
            PickIndex initial = doc.GetPickIndex(doc.ModelSpace);

            // Move 1 line: updates in place (same PickIndex instance).
            string movedHandle = handles[10];
            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, movedHandle) }, s =>
                    s.Document.FindEntity(movedHandle).TransformBy(GeoTransform3.Translation(new GeoVector3(5, 5, 0)))
                ).Succeeded
            );
            PickIndex afterMove = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(initial, afterMove);

            // Erase 3 lines: updates in place.
            string[] erased = { handles[20], handles[21], handles[22] };
            Assert.True(
                doc.ApplyEdit(
                    "ERASE",
                    erased.Select(h => new CadEditRecord(CadEditRecordKind.Erased, h)).ToArray(),
                    s =>
                    {
                        foreach (string h in erased)
                        {
                            s.Document.FindEntity(h).Erase();
                        }
                    }
                ).Succeeded
            );
            PickIndex afterErase = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(initial, afterErase);

            // Add 3 lines: updates in place.
            var addedHandles = new List<string>();
            Assert.True(doc.ApplyEdit("LINE", Array.Empty<CadEditRecord>(), s =>
                {
                    for (int k = 0; k < 3; k++)
                    {
                        var fresh = new DxfLine(new GeoPoint3(600 + k * 20, 0, 0), new GeoPoint3(610 + k * 20, 0, 0));
                        s.Append(s.Document.ModelSpace, fresh);
                        addedHandles.Add(fresh.Handle);
                    }
                }).Succeeded);
            PickIndex afterAdd = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(initial, afterAdd);
            foreach (string h in addedHandles)
            {
                Assert.Single(afterAdd.IndicesOf(h));
            }

            // Switching off a layer holding half the entities (50% > rebuild threshold) rebuilds the index.
            Assert.True(CadLayerEditor.SetOn(doc, "Half", false).Succeeded);
            PickIndex afterBigEdit = doc.GetPickIndex(doc.ModelSpace);
            Assert.NotSame(initial, afterBigEdit);

            // REGEN always rebuilds.
            doc.Regen();
            PickIndex afterRegen = doc.GetPickIndex(doc.ModelSpace);
            Assert.NotSame(afterBigEdit, afterRegen);
        }

        [Fact]
        public void TwoHundredRandomEditsOnFiveThousandItems_MatchFreshBuildOnEveryQuery()
        {
            const int InitialEntities = 5000;
            const int EditCount = 200;
            var random = new Random(43);

            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "PAIR" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(8, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 4, 0), new GeoPoint3(8, 4, 0)));

            var liveHandles = new List<string>(InitialEntities + EditCount);
            var erasedHandles = new List<string>();

            for (int i = 0; i < InitialEntities; i++)
            {
                double x = (i % 100) * 20.0;
                double y = (i / 100) * 20.0;
                DxfEntity entity;

                if (i % 500 == 0)
                {
                    entity = new DxfXline
                    {
                        BasePoint = new GeoPoint3(x, y, 0),
                        UnitDir = new GeoVector3(1, (i % 3) * 0.5, 0),
                    };
                }
                else if (i % 500 == 250)
                {
                    entity = new DxfRay { BasePoint = new GeoPoint3(x, y, 0), UnitDir = new GeoVector3(0.5, 1, 0) };
                }
                else if (i % 20 == 0)
                {
                    entity = new DxfBlockReference(new GeoPoint3(x, y, 0), block);
                }
                else if (i % 5 == 0)
                {
                    entity = new DxfCircle(new GeoPoint3(x + 5, y + 5, 0), GeoVector3.ZAxis, 4.0);
                }
                else if (i % 7 == 0)
                {
                    var pl = new DxfPolyline();
                    pl.AddVertexAt(0, new GeoPoint2(x, y), 0, 0, 0);
                    pl.AddVertexAt(1, new GeoPoint2(x + 10, y), 0, 0, 0);
                    pl.AddVertexAt(2, new GeoPoint2(x + 10, y + 6), 0, 0, 0);
                    entity = pl;
                }
                else
                {
                    entity = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 12, y + 3, 0));
                }

                db.ModelSpace.AppendEntity(entity);
                liveHandles.Add(entity.Handle);
            }

            CadDocument doc = CadDocument.From(db, "random-200-edits.dxf");
            PickIndex current = doc.GetPickIndex(doc.ModelSpace);
            int inPlaceCount = 0;

            for (int step = 0; step < EditCount; step++)
            {
                PickIndex before = current;
                int kind = random.Next(4);
                string focusHandle = null;
                double focusX = random.NextDouble() * 2000.0;
                double focusY = random.NextDouble() * 1000.0;

                if (kind == 0 && liveHandles.Count > 0)
                {
                    // Move 1..3 entities.
                    int count = 1 + random.Next(3);
                    var chosen = new List<string>();

                    for (int k = 0; k < count && liveHandles.Count > 0; k++)
                    {
                        string h = liveHandles[random.Next(liveHandles.Count)];

                        if (!chosen.Contains(h))
                        {
                            chosen.Add(h);
                        }
                    }

                    double dx = (random.NextDouble() - 0.5) * 200.0;
                    double dy = (random.NextDouble() - 0.5) * 200.0;
                    focusHandle = chosen[0];
                    Assert.True(
                        doc.ApplyEdit(
                            "MOVE",
                            chosen.Select(h => new CadEditRecord(CadEditRecordKind.Transformed, h)).ToArray(),
                            s =>
                            {
                                foreach (string h in chosen)
                                {
                                    s.Document.FindEntity(h)
                                        .TransformBy(GeoTransform3.Translation(new GeoVector3(dx, dy, 0)));
                                }
                            }
                        ).Succeeded
                    );
                }
                else if (kind == 1 && liveHandles.Count > 50)
                {
                    // Erase 1..3 entities.
                    int count = 1 + random.Next(3);
                    var chosen = new List<string>();

                    for (int k = 0; k < count; k++)
                    {
                        int at = random.Next(liveHandles.Count);
                        string h = liveHandles[at];
                        liveHandles.RemoveAt(at);
                        chosen.Add(h);
                        erasedHandles.Add(h);
                    }

                    focusHandle = chosen[0];
                    Assert.True(
                        doc.ApplyEdit(
                            "ERASE",
                            chosen.Select(h => new CadEditRecord(CadEditRecordKind.Erased, h)).ToArray(),
                            s =>
                            {
                                foreach (string h in chosen)
                                {
                                    s.Document.FindEntity(h).Erase();
                                }
                            }
                        ).Succeeded
                    );
                }
                else if (kind == 2)
                {
                    // Add 1..3 new entities (line, circle, block reference, or ray).
                    int count = 1 + random.Next(3);
                    var added = new List<string>();

                    Assert.True(doc.ApplyEdit("ADD", Array.Empty<CadEditRecord>(), s =>
                        {
                            for (int k = 0; k < count; k++)
                            {
                                double ax = random.NextDouble() * 2200.0 - 100.0;
                                double ay = random.NextDouble() * 1200.0 - 100.0;
                                int shape = random.Next(4);
                                DxfEntity entity =
                                    shape == 0
                                        ? (DxfEntity)
                                            new DxfLine(new GeoPoint3(ax, ay, 0), new GeoPoint3(ax + 15, ay + 5, 0))
                                    : shape == 1
                                        ? (DxfEntity)new DxfCircle(new GeoPoint3(ax, ay, 0), GeoVector3.ZAxis, 5.0)
                                    : shape == 2 ? (DxfEntity)new DxfBlockReference(new GeoPoint3(ax, ay, 0), block)
                                    : new DxfRay
                                    {
                                        BasePoint = new GeoPoint3(ax, ay, 0),
                                        UnitDir = new GeoVector3(1, 0.25, 0),
                                    };
                                s.Append(s.Document.ModelSpace, entity);
                                added.Add(entity.Handle);
                            }
                        }).Succeeded);
                    liveHandles.AddRange(added);
                    focusHandle = added[0];
                }
                else
                {
                    // Modify a polyline's width or move a single entity far outside the initial grid bounds.
                    string h = liveHandles[random.Next(liveHandles.Count)];
                    focusHandle = h;
                    DxfEntity target = doc.FindEntity(h);
                    double dx = (random.NextDouble() - 0.5) * 600.0;
                    double dy = (random.NextDouble() - 0.5) * 600.0;
                    Assert.True(doc.ApplyEdit("EDIT", new[] { new CadEditRecord(CadEditRecordKind.Reshaped, h) }, s =>
                        {
                            DxfEntity e = s.Document.FindEntity(h);

                            if (e is DxfPolyline pl && pl.NumberOfVertices >= 2)
                            {
                                double w = pl.GetStartWidthAt(0) > 0 ? 0.0 : 4.0;
                                pl.SetStartWidthAt(0, w);
                                pl.SetEndWidthAt(0, w);
                            }
                            else
                            {
                                e.TransformBy(GeoTransform3.Translation(new GeoVector3(dx, dy, 0)));
                            }
                        }).Succeeded);
                }

                // Alternate calling GetDisplay first vs calling GetPickIndex directly.
                DisplayList2 list = step % 2 == 0 ? doc.GetDisplay(doc.ModelSpace) : null;
                current = doc.GetPickIndex(doc.ModelSpace);
                list = list ?? doc.GetDisplay(doc.ModelSpace);

                if (ReferenceEquals(before, current))
                {
                    inPlaceCount++;
                }

                var fresh = new PickIndex(list);
                Assert.Same(list, current.List);

                // Pick a focus point on a live entity when possible so queries hit non-empty sets.
                if (focusHandle != null)
                {
                    IReadOnlyList<int> places = fresh.IndicesOf(focusHandle);

                    if (places.Count > 0)
                    {
                        DisplayBox b = list.Items[places[0]].VisibleBounds;

                        if (!b.IsEmpty && !double.IsInfinity(b.MinX) && !double.IsInfinity(b.MaxX))
                        {
                            focusX = (b.MinX + b.MaxX) * 0.5;
                            focusY = (b.MinY + b.MaxY) * 0.5;
                        }
                    }
                }

                // Compare Pick with SORTENTS on and off.
                foreach (bool byDrawOrder in new[] { true, false })
                {
                    current.ByDrawOrder = byDrawOrder;
                    fresh.ByDrawOrder = byDrawOrder;
                    Assert.Equal(fresh.Pick(focusX, focusY, 12.0), current.Pick(focusX, focusY, 12.0));
                }

                // Compare Window, Crossing, ItemsNear, IndicesIn, CountIn.
                var queryBox = new DisplayBox(focusX - 45.0, focusY - 45.0, focusX + 45.0, focusY + 45.0);
                Assert.Equal(fresh.Window(queryBox), current.Window(queryBox));
                Assert.Equal(fresh.Crossing(queryBox), current.Crossing(queryBox));
                Assert.Equal(fresh.ItemsNear(queryBox), current.ItemsNear(queryBox));
                IReadOnlyList<int> expectedInBox = fresh.IndicesIn(queryBox);
                Assert.Equal(expectedInBox, current.IndicesIn(queryBox));
                Assert.Equal(expectedInBox.Count, fresh.CountIn(queryBox, int.MaxValue));
                Assert.Equal(expectedInBox.Count, current.CountIn(queryBox, int.MaxValue));
                Assert.Equal(Math.Min(expectedInBox.Count, 5), current.CountIn(queryBox, 5));

                // Compare polygon and fence queries every 5th step to keep runtime crisp while checking all paths.
                if (step % 5 == 0)
                {
                    GeoPoint2[] ring =
                    {
                        new GeoPoint2(focusX - 40.0, focusY - 30.0),
                        new GeoPoint2(focusX + 45.0, focusY - 25.0),
                        new GeoPoint2(focusX + 35.0, focusY + 40.0),
                        new GeoPoint2(focusX - 30.0, focusY + 35.0),
                    };
                    Assert.Equal(fresh.WindowPolygon(ring), current.WindowPolygon(ring));
                    Assert.Equal(fresh.CrossingPolygon(ring), current.CrossingPolygon(ring));

                    GeoPoint2[] fence =
                    {
                        new GeoPoint2(focusX - 50.0, focusY - 10.0),
                        new GeoPoint2(focusX + 50.0, focusY + 15.0),
                    };
                    Assert.Equal(fresh.Fence(fence), current.Fence(fence));
                    Assert.Equal(fresh.FenceAlong(fence), current.FenceAlong(fence));
                }

                // Compare IndicesOf / IndicesOfHandles for focused, live, and erased handles.
                if (focusHandle != null)
                {
                    Assert.Equal(fresh.IndicesOf(focusHandle), current.IndicesOf(focusHandle));
                }

                var sampleHandles = new List<string>();

                for (int k = 0; k < 4 && liveHandles.Count > 0; k++)
                {
                    sampleHandles.Add(liveHandles[random.Next(liveHandles.Count)]);
                }

                if (erasedHandles.Count > 0)
                {
                    sampleHandles.Add(erasedHandles[erasedHandles.Count - 1]);
                }

                Assert.Equal(fresh.IndicesOfHandles(sampleHandles), current.IndicesOfHandles(sampleHandles));
            }

            // Confirm the edits genuinely updated in place rather than rebuilding on every step.
            Assert.True(
                inPlaceCount >= 180,
                "Expected most small edits to update in place, got " + inPlaceCount + "/200."
            );
        }

        [Fact]
        public void FileBackedMovesWithWarmRunsAndChainedPatches_UpdateInPlaceAndMatchFreshBuild()
        {
            string path = System.IO.Path.Combine(TestRun.Folder("pick-inplace"), "file-backed-500.dxf");
            var lines = new List<string>(500);

            for (int i = 0; i < 500; i++)
            {
                double x = (i % 25) * 20.0;
                double y = (i / 25) * 20.0;
                lines.Add(TestDrawings.Line(x, y, x + 10, y, handle: (0x100 + i).ToString("X")));
            }

            TestDrawings.Drawing(null, null, lines.ToArray()).Save(path);
            CadDocument doc = CadDocument.Open(path);
            PickIndex index = doc.GetPickIndex(doc.ModelSpace);

            // Warm RunsByHandle before the first move so TryUpdateByHandles exercises RunsByHandle.SwapRuns.
            string h1 = (0x100 + 42).ToString("X");
            string h2 = (0x100 + 84).ToString("X");
            Assert.Single(index.IndicesOf(h1));
            Assert.True(index.HasHandlePlaces);

            // Move 1 (file-backed -> PatchedInPlace == true -> Tier B via _runs).
            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, h1) }, s =>
                    s.Document.FindEntity(h1).TransformBy(GeoTransform3.Translation(new GeoVector3(7, 3, 0)))
                ).Succeeded
            );
            DisplayList2 list1 = doc.GetDisplay(doc.ModelSpace);
            Assert.True(list1.PatchedInPlace);
            PickIndex after1 = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(index, after1);
            Assert.True(after1.HasHandlePlaces);

            var fresh1 = new PickIndex(list1);
            Assert.Equal(fresh1.Pick(347, 23, 1.0), after1.Pick(347, 23, 1.0));
            Assert.Equal(
                fresh1.Window(new DisplayBox(340, 20, 365, 30)),
                after1.Window(new DisplayBox(340, 20, 365, 30))
            );
            Assert.Equal(fresh1.IndicesOf(h1), after1.IndicesOf(h1));

            // Two chained patches (Edit -> GetDisplay -> Edit -> GetDisplay) before GetPickIndex.
            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, h1) }, s =>
                    s.Document.FindEntity(h1).TransformBy(GeoTransform3.Translation(new GeoVector3(5, 0, 0)))
                ).Succeeded
            );
            doc.GetDisplay(doc.ModelSpace);
            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, h2) }, s =>
                    s.Document.FindEntity(h2).TransformBy(GeoTransform3.Translation(new GeoVector3(0, 5, 0)))
                ).Succeeded
            );
            DisplayList2 list2 = doc.GetDisplay(doc.ModelSpace);
            PickIndex after2 = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(index, after2);

            var fresh2 = new PickIndex(list2);
            Assert.Equal(fresh2.Pick(352, 23, 1.0), after2.Pick(352, 23, 1.0));
            Assert.Equal(
                fresh2.Crossing(new DisplayBox(0, 0, 500, 500)),
                after2.Crossing(new DisplayBox(0, 0, 500, 500))
            );
            Assert.Equal(
                fresh2.IndicesIn(new DisplayBox(0, 0, 500, 500)),
                after2.IndicesIn(new DisplayBox(0, 0, 500, 500))
            );
        }

        [Fact]
        public void DrawOrderReorderAndEmptyVisibleBoundsItem_MatchFreshBuild()
        {
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var initial = new DisplayList2();
            var items = new List<DisplayItem2>();

            for (int i = 0; i < 60; i++)
            {
                double x = (i % 10) * 20.0;
                double y = (i / 10) * 20.0;
                var line = new DisplayPolyline2(new[] { x, y, x + 10.0, y }, false, style, "H" + i, "0");
                items.Add(line);
                int s = initial.Count;
                initial.Add(line);
                initial.AddRun("H" + i, s, 0, null);
            }

            var index = new PickIndex(initial);

            // Reorder item 5 to the end (DRAWORDER-like shift without recreating items -> hits reference map fallback).
            var reordered = new DisplayList2();

            for (int i = 0; i < items.Count; i++)
            {
                if (i == 5)
                {
                    continue;
                }

                int s = reordered.Count;
                reordered.Add(items[i]);
                reordered.AddRun(items[i].Handle, s, 0, null);
            }

            int lastStart = reordered.Count;
            reordered.Add(items[5]);
            reordered.AddRun(items[5].Handle, lastStart, 0, null);

            Assert.True(index.TryUpdate(reordered, null, false, false));
            var fresh = new PickIndex(reordered);
            var box = new DisplayBox(-10, -10, 220, 140);
            Assert.Equal(fresh.Window(box), index.Window(box));
            Assert.Equal(fresh.Crossing(box), index.Crossing(box));
            Assert.Equal(fresh.IndicesIn(box), index.IndicesIn(box));
            Assert.Equal(fresh.IndicesOf("H5"), index.IndicesOf("H5"));
            Assert.Equal(fresh.Pick(105, 0, 1.0), index.Pick(105, 0, 1.0));
        }

        [Fact]
        public void LargeUnmatchedReferenceMapRegion_RefusesInPlaceUpdateWithoutMutatingIndex()
        {
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var initial = new DisplayList2();
            var items = new List<DisplayItem2>();

            for (int i = 0; i < 2000; i++)
            {
                double x = (i % 50) * 20.0;
                double y = (i / 50) * 20.0;
                var line = new DisplayPolyline2(new[] { x, y, x + 10.0, y }, false, style, "H" + i, "0");
                items.Add(line);
                int s = initial.Count;
                initial.Add(line);
                initial.AddRun("H" + i, s, 0, null);
            }

            var index = new PickIndex(initial);

            // Replace 35 items near the start with 45 new items (unequal-length gap wider than lookahead) AND 1 item
            // near the end: total ops = 82 <= maxStepOps (400), while the unmatched middle spans ~1981 items (> map cap).
            var next = new DisplayList2();

            for (int i = 0; i < items.Count; i++)
            {
                if (i >= 10 && i < 45)
                {
                    if (i == 10)
                    {
                        for (int a = 0; a < 45; a++)
                        {
                            double x = a * 10.0;
                            var added = new DisplayPolyline2(
                                new[] { x, 500.0, x + 5.0, 500.0 },
                                false,
                                style,
                                "ADD" + a,
                                "0"
                            );
                            int sa = next.Count;
                            next.Add(added);
                            next.AddRun(added.Handle, sa, 0, null);
                        }
                    }

                    continue;
                }

                DisplayItem2 item = items[i];

                if (i == 1990)
                {
                    double x = (i % 50) * 20.0 + 1.0;
                    double y = (i / 50) * 20.0;
                    item = new DisplayPolyline2(new[] { x, y, x + 10.0, y }, false, style, "H" + i, "0");
                }

                int s = next.Count;
                next.Add(item);
                next.AddRun(item.Handle, s, 0, null);
            }

            // Must refuse (return false) rather than building whole-middle reference dictionaries, and keep initial state intact.
            Assert.False(index.TryUpdate(next, null, false, false));
            Assert.Same(initial, index.List);
            var freshInitial = new PickIndex(initial);
            Assert.Equal(freshInitial.Pick(205, 0, 1.0), index.Pick(205, 0, 1.0));
            Assert.Equal(
                freshInitial.Window(new DisplayBox(0, 0, 300, 100)),
                index.Window(new DisplayBox(0, 0, 300, 100))
            );
        }

        [Fact]
        public void MovingAdjacentItemsAndMultiItemBlockPlusFarItem_UpdatesInPlaceAndMatchesFreshBuild()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "PAIR" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(8, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 4, 0), new GeoPoint3(8, 4, 0)));
            block.AppendEntity(new DxfCircle(new GeoPoint3(4, 2, 0), GeoVector3.ZAxis, 1.5));

            var handles = new List<string>(1000);

            for (int i = 0; i < 1000; i++)
            {
                double x = (i % 50) * 20.0;
                double y = (i / 50) * 20.0;
                DxfEntity entity =
                    i == 20
                        ? (DxfEntity)new DxfBlockReference(new GeoPoint3(x, y, 0), block)
                        : new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 10.0, y, 0));
                db.ModelSpace.AppendEntity(entity);
                handles.Add(entity.Handle);
            }

            CadDocument doc = CadDocument.From(db, "far-adjacent.dxf");
            PickIndex initial = doc.GetPickIndex(doc.ModelSpace);

            // Move two adjacent lines (10, 11), a 3-item block reference (20), and a far line (990) in one edit.
            string[] moved = { handles[10], handles[11], handles[20], handles[990] };
            Assert.True(
                doc.ApplyEdit(
                    "MOVE",
                    moved.Select(h => new CadEditRecord(CadEditRecordKind.Transformed, h)).ToArray(),
                    s =>
                    {
                        foreach (string h in moved)
                        {
                            s.Document.FindEntity(h)
                                .TransformBy(GeoTransform3.Translation(new GeoVector3(3.0, 2.0, 0)));
                        }
                    }
                ).Succeeded
            );

            PickIndex after = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(initial, after);

            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
            var fresh = new PickIndex(list);
            var nearBox = new DisplayBox(190, -10, 440, 30);
            var farBox = new DisplayBox(780, 370, 990, 400);
            Assert.Equal(fresh.Window(nearBox), after.Window(nearBox));
            Assert.Equal(fresh.Crossing(nearBox), after.Crossing(nearBox));
            Assert.Equal(fresh.IndicesIn(nearBox), after.IndicesIn(nearBox));
            Assert.Equal(fresh.Window(farBox), after.Window(farBox));
            Assert.Equal(fresh.Crossing(farBox), after.Crossing(farBox));
            Assert.Equal(fresh.IndicesIn(farBox), after.IndicesIn(farBox));
            Assert.Equal(fresh.Pick(208, 2, 1.0), after.Pick(208, 2, 1.0));
            Assert.Equal(fresh.Pick(808, 382, 1.0), after.Pick(808, 382, 1.0));
        }

        [Fact]
        public void HatchPreviewDropsCachedRegionWhenBoundaryIsErasedInPlaceDuringCommand()
        {
            var db = new DxfDatabase("AC1027");

            // Background lines far off so erasing the rectangle is a small edit that updates PickIndex in place.
            for (int i = 0; i < 30; i++)
            {
                double x = 1000.0 + i * 20.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, 0, 0), new GeoPoint3(x + 10.0, 0, 0)));
            }

            CadDocument doc = CadDocument.From(db, "hatch-preview-stale.dxf");
            CadCommandSession session = EditingDrawings.Session(doc);

            EditingDrawings.Run(session, "RECTANG", EditingDrawings.P(0, 0), EditingDrawings.P(100, 100), "HATCH");

            DxfEntity rect = doc.ModelSpace.Block.OfType<DxfPolyline>().Single();
            string rectHandle = rect.Handle;

            Assert.StartsWith("Pick internal point", session.PromptText);
            CadPreview preview = session.Prompt.Preview;

            Assert.NotEmpty(preview.Items(EditingDrawings.P(50, 50)));
            PickIndex indexBeforeErase = doc.GetPickIndex(doc.ModelSpace);

            // Erase the boundary while HATCH is still at its pick-internal-point prompt (transparent/external edit).
            Assert.True(
                doc.ApplyEdit("ERASE", new[] { new CadEditRecord(CadEditRecordKind.Erased, rectHandle) }, s =>
                    s.Document.FindEntity(rectHandle).Erase()
                ).Succeeded
            );

            // PickIndex updated in place (same instance), yet HATCH preview must notice the new display list and return nothing.
            Assert.Same(indexBeforeErase, doc.GetPickIndex(doc.ModelSpace));
            Assert.Empty(preview.Items(EditingDrawings.P(60, 40)));
        }

        [Fact]
        public void FileBackedRandomEditsWithUndoRedoLayersAndClippedInserts_ExercisePerHandlePathAndMatchFreshBuild()
        {
            const int InitialCount = 2000;
            const int Steps = 240;
            var random = new Random(4321);

            var db = new DxfDatabase("AC1027");
            db.XclipFrame = 0;
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "SmallLayer", ColorIndex = 3 });

            var block = new DxfBlockTableRecord { Name = "WIDGET" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(18, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 6, 0), new GeoPoint3(18, 6, 0)));
            block.AppendEntity(new DxfCircle(new GeoPoint3(9, 3, 0), GeoVector3.ZAxis, 2.0));

            var allKnownHandles = new List<string>(InitialCount + Steps);
            var clippedHandles = new List<string>();

            for (int i = 0; i < InitialCount; i++)
            {
                double x = (i % 50) * 25.0;
                double y = (i / 50) * 25.0;
                string layer = i < 20 ? "SmallLayer" : "0";
                DxfEntity entity;

                if (i >= 100 && i < 107)
                {
                    var insert = new DxfBlockReference(new GeoPoint3(x, y, 0), block) { Layer = layer };
                    db.ModelSpace.AppendEntity(insert);
                    insert.ClipTo(
                        new[] { new GeoPoint2(x + 4.0, y - 1.0), new GeoPoint2(x + 14.0, y + 7.0) },
                        GeoTransform3.Identity
                    );
                    allKnownHandles.Add(insert.Handle);
                    clippedHandles.Add(insert.Handle);
                    continue;
                }

                if (i % 40 == 0)
                {
                    entity = new DxfBlockReference(new GeoPoint3(x, y, 0), block) { Layer = layer };
                }
                else if (i % 15 == 0)
                {
                    entity = new DxfDBText
                    {
                        Position = new GeoPoint3(x, y, 0),
                        Height = 4.0,
                        TextString = "T" + i,
                        Layer = layer,
                    };
                }
                else if (i % 5 == 0)
                {
                    entity = new DxfCircle(new GeoPoint3(x + 6, y + 6, 0), GeoVector3.ZAxis, 4.0) { Layer = layer };
                }
                else
                {
                    entity = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 14, y + 3, 0)) { Layer = layer };
                }

                db.ModelSpace.AppendEntity(entity);
                allKnownHandles.Add(entity.Handle);
            }

            string path = System.IO.Path.Combine(TestRun.Folder("pick-inplace"), "file-backed-undo-layer-2k.dxf");
            CadDocument.From(db, path).SaveAs(path);
            CadDocument doc = CadDocument.Open(path);

            PickIndex current = doc.GetPickIndex(doc.ModelSpace);
            // Warm RunsByHandle so single-entity file-backed moves exercise TryUpdateByHandles and keep HasHandlePlaces.
            Assert.NotEmpty(current.IndicesOf(allKnownHandles[25]));
            Assert.True(current.HasHandlePlaces);

            bool smallLayerOn = true;
            bool smallLayerFrozen = false;
            int smallLayerColor = 3;
            int inPlaceCount = 0;
            int perHandleFastPathCount = 0;
            int undoCount = 0;
            int redoCount = 0;
            int layerOnCount = 0;
            int layerFreezeCount = 0;
            int layerColorCount = 0;

            for (int step = 0; step < Steps; step++)
            {
                PickIndex before = current;
                bool hadWarmRunsBefore = before.HasHandlePlaces;
                int op = random.Next(100);
                string focusHandle = null;

                if (op < 38)
                {
                    // Move 1..3 live entities (single-entity moves with warm runs exercise TryUpdateByHandles).
                    int count = op < 24 ? 1 : 1 + random.Next(3);
                    var chosen = PickLiveHandles(doc, allKnownHandles, random, count);

                    if (chosen.Count > 0)
                    {
                        if (chosen.Count == 1 && !before.HasHandlePlaces)
                        {
                            before.IndicesOf(chosen[0]);
                            hadWarmRunsBefore = before.HasHandlePlaces;
                        }

                        double dx = (random.NextDouble() - 0.5) * 80.0;
                        double dy = (random.NextDouble() - 0.5) * 80.0;
                        focusHandle = chosen[0];
                        Assert.True(
                            doc.ApplyEdit(
                                "MOVE",
                                chosen.Select(h => new CadEditRecord(CadEditRecordKind.Transformed, h)).ToArray(),
                                s =>
                                {
                                    foreach (string h in chosen)
                                    {
                                        s.Document.FindEntity(h)
                                            .TransformBy(GeoTransform3.Translation(new GeoVector3(dx, dy, 0)));
                                    }
                                }
                            ).Succeeded
                        );
                    }
                }
                else if (op < 52)
                {
                    // Erase 1..2 live entities.
                    var chosen = PickLiveHandles(doc, allKnownHandles, random, 1 + random.Next(2));

                    if (chosen.Count > 0)
                    {
                        focusHandle = chosen[0];
                        Assert.True(
                            doc.ApplyEdit(
                                "ERASE",
                                chosen.Select(h => new CadEditRecord(CadEditRecordKind.Erased, h)).ToArray(),
                                s =>
                                {
                                    foreach (string h in chosen)
                                    {
                                        s.Document.FindEntity(h).Erase();
                                    }
                                }
                            ).Succeeded
                        );
                    }
                }
                else if (op < 64)
                {
                    // Add 1..2 new entities.
                    int count = 1 + random.Next(2);
                    var added = new List<string>();
                    Assert.True(doc.ApplyEdit("ADD", Array.Empty<CadEditRecord>(), s =>
                        {
                            for (int k = 0; k < count; k++)
                            {
                                double ax = random.NextDouble() * 1250.0;
                                double ay = random.NextDouble() * 1000.0;
                                DxfEntity fresh =
                                    k % 2 == 0
                                        ? (DxfEntity)
                                            new DxfLine(new GeoPoint3(ax, ay, 0), new GeoPoint3(ax + 12, ay + 4, 0))
                                        : new DxfCircle(new GeoPoint3(ax, ay, 0), GeoVector3.ZAxis, 3.5);
                                s.Append(s.Document.ModelSpace, fresh);
                                added.Add(fresh.Handle);
                            }
                        }).Succeeded);
                    allKnownHandles.AddRange(added);
                    focusHandle = added[0];
                }
                else if (op < 76 && doc.CanUndo)
                {
                    Assert.True(doc.Undo());
                    undoCount++;
                }
                else if (op < 85 && doc.CanRedo)
                {
                    Assert.True(doc.Redo());
                    redoCount++;
                }
                else if (op < 90)
                {
                    smallLayerOn = !smallLayerOn;
                    Assert.True(CadLayerEditor.SetOn(doc, "SmallLayer", smallLayerOn).Succeeded);
                    layerOnCount++;
                }
                else if (op < 95)
                {
                    smallLayerFrozen = !smallLayerFrozen;
                    Assert.True(CadLayerEditor.SetFrozen(doc, "SmallLayer", smallLayerFrozen).Succeeded);
                    layerFreezeCount++;
                }
                else
                {
                    smallLayerColor = smallLayerColor == 3 ? 1 : 3;
                    Assert.True(CadLayerEditor.SetColor(doc, "SmallLayer", smallLayerColor).Succeeded);
                    layerColorCount++;
                }

                // Keep local layer state synced after Undo/Redo by reading back from the database.
                DxfLayerTableRecord smallRecord = doc.Database.LayerTable["SmallLayer"];
                if (smallRecord != null)
                {
                    smallLayerOn = !smallRecord.IsOff;
                    smallLayerFrozen = smallRecord.IsFrozen;
                    smallLayerColor = smallRecord.ColorIndex;
                }

                DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
                current = doc.GetPickIndex(doc.ModelSpace);

                if (ReferenceEquals(before, current))
                {
                    inPlaceCount++;

                    if (hadWarmRunsBefore && list.PatchedInPlace && current.HasHandlePlaces)
                    {
                        perHandleFastPathCount++;
                    }
                }

                var freshIndex = new PickIndex(list);
                Assert.Same(list, current.List);

                // Compare Window, Crossing, IndicesIn, ItemsNear, Pick (SORTENTS on/off) and IndicesOf across 4 probes.
                for (int q = 0; q < 4; q++)
                {
                    double qx = random.NextDouble() * 1250.0;
                    double qy = random.NextDouble() * 1000.0;

                    if (q == 0 && focusHandle != null)
                    {
                        IReadOnlyList<int> places = freshIndex.IndicesOf(focusHandle);
                        if (places.Count > 0)
                        {
                            DisplayBox fb = list.Items[places[0]].VisibleBounds;
                            if (!fb.IsEmpty && !double.IsInfinity(fb.MinX))
                            {
                                qx = (fb.MinX + fb.MaxX) * 0.5;
                                qy = (fb.MinY + fb.MaxY) * 0.5;
                            }
                        }
                    }
                    else if (q == 1)
                    {
                        string clipHandle = clippedHandles[step % clippedHandles.Count];
                        IReadOnlyList<int> places = freshIndex.IndicesOf(clipHandle);
                        if (places.Count > 0)
                        {
                            DisplayBox cb = list.Items[places[0]].VisibleBounds;
                            if (!cb.IsEmpty)
                            {
                                qx = (cb.MinX + cb.MaxX) * 0.5;
                                qy = (cb.MinY + cb.MaxY) * 0.5;
                            }
                        }
                    }

                    var queryBox = new DisplayBox(qx - 40.0, qy - 40.0, qx + 40.0, qy + 40.0);
                    Assert.Equal(freshIndex.Window(queryBox), current.Window(queryBox));
                    Assert.Equal(freshIndex.Crossing(queryBox), current.Crossing(queryBox));
                    Assert.Equal(freshIndex.IndicesIn(queryBox), current.IndicesIn(queryBox));
                    Assert.Equal(freshIndex.ItemsNear(queryBox), current.ItemsNear(queryBox));

                    current.ByDrawOrder = true;
                    freshIndex.ByDrawOrder = true;
                    Assert.Equal(freshIndex.Pick(qx, qy, 8.0), current.Pick(qx, qy, 8.0));

                    current.ByDrawOrder = false;
                    freshIndex.ByDrawOrder = false;
                    Assert.Equal(freshIndex.Pick(qx, qy, 8.0), current.Pick(qx, qy, 8.0));
                }

                string sampleHandle = allKnownHandles[random.Next(allKnownHandles.Count)];
                Assert.Equal(freshIndex.IndicesOf(sampleHandle), current.IndicesOf(sampleHandle));
            }

            Assert.True(
                inPlaceCount >= 210,
                "Expected almost all file-backed steps to update in place, got " + inPlaceCount + "/" + Steps + "."
            );
            Assert.True(
                perHandleFastPathCount >= 15,
                "Expected TryUpdateByHandles fast path to run repeatedly, got " + perHandleFastPathCount + "."
            );
            Assert.True(undoCount > 0 && redoCount > 0, "Expected both Undo and Redo steps to run.");
            Assert.True(
                layerOnCount > 0 && layerFreezeCount > 0 && layerColorCount > 0,
                "Expected layer on/off, freeze/thaw, and colour steps to run."
            );
        }

        [Fact]
        public void OldDisplayListIsReleasedAfterPatchRegenAndUnshownLayoutInvalidation()
        {
            var db = new DxfDatabase("AC1027");
            var lines = new List<string>();

            for (int i = 0; i < 60; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 10.0, 0, 0), new GeoPoint3(i * 10.0 + 5.0, 0, 0));
                db.ModelSpace.AppendEntity(line);
                lines.Add(line.Handle);
            }

            CadDocument doc = CadDocument.From(db, "release-old-list.dxf");
            CadSpace layout = doc.Spaces.FirstOrDefault(s => !s.IsModel);

            // 1. After a small edit + GetDisplay (without calling GetPickIndex), the old DisplayList2 is released.
            WeakReference oldModelList = MakePickIndexAndCaptureDisplay(doc, doc.ModelSpace);
            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, lines[0]) }, s =>
                    s.Document.FindEntity(lines[0]).TransformBy(GeoTransform3.Translation(new GeoVector3(2, 0, 0)))
                ).Succeeded
            );
            doc.GetDisplay(doc.ModelSpace);
            ForceFullCollect();
            Assert.False(oldModelList.IsAlive);

            // 2. After Regen() (without calling GetDisplay or GetPickIndex), both the old DisplayList2 and PickIndex are released.
            WeakReference beforeRegenList;
            WeakReference beforeRegenIndex;
            CaptureDisplayAndIndex(doc, doc.ModelSpace, out beforeRegenList, out beforeRegenIndex);
            doc.Regen();
            ForceFullCollect();
            Assert.False(beforeRegenList.IsAlive);
            Assert.False(beforeRegenIndex.IsAlive);

            // 3. When a layout has a PickIndex and ModelSpace is edited (invalidating the unshown layout), both are released.
            if (layout != null)
            {
                WeakReference layoutList;
                WeakReference layoutIndex;
                CaptureDisplayAndIndex(doc, layout, out layoutList, out layoutIndex);
                Assert.True(
                    doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, lines[1]) }, s =>
                        s.Document.FindEntity(lines[1]).TransformBy(GeoTransform3.Translation(new GeoVector3(0, 2, 0)))
                    ).Succeeded
                );
                ForceFullCollect();
                Assert.False(layoutList.IsAlive);
                Assert.False(layoutIndex.IsAlive);
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static WeakReference MakePickIndexAndCaptureDisplay(CadDocument doc, CadSpace space)
        {
            PickIndex index = doc.GetPickIndex(space);
            return new WeakReference(index.List);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void CaptureDisplayAndIndex(
            CadDocument doc,
            CadSpace space,
            out WeakReference listRef,
            out WeakReference indexRef
        )
        {
            PickIndex index = doc.GetPickIndex(space);
            listRef = new WeakReference(index.List);
            indexRef = new WeakReference(index);
        }

        private static void ForceFullCollect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        private static List<string> PickLiveHandles(CadDocument doc, List<string> pool, Random random, int count)
        {
            var chosen = new List<string>(count);

            for (int attempts = 0; attempts < count * 8 && chosen.Count < count && pool.Count > 0; attempts++)
            {
                string h = pool[random.Next(pool.Count)];

                if (!chosen.Contains(h) && doc.FindEntity(h) != null)
                {
                    chosen.Add(h);
                }
            }

            return chosen;
        }
    }
}
