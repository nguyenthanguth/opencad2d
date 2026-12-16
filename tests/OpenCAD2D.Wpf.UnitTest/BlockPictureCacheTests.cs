using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the pictures of the blocks keep between one palette and the next: the copy of the drawing and the pictures drawn,
    /// for one state of the drawing; and the tiles' pictures drawn off the window's thread.
    /// </summary>
    public sealed class BlockPictureCacheTests
    {
        private static BlocksPaletteViewModel Open(CadDocument document) =>
            new BlocksPaletteViewModel(new CadInsertRequest(document), null);

        private static byte[] Pixels(ImageSource picture) => BlockPictureTests.Pixels(picture);

        [Fact]
        public void ASecondPaletteOverADrawingNotEditedSince_CopiesNothingAndShowsTheSamePictures()
        {
            CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
            BlocksPaletteViewModel first = Open(document);
            ImageSource[] pictures = first.Tiles.Select(t => t.Picture).ToArray();
            BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
            Assert.Equal(1, cache.Copies);
            Assert.Equal(8, cache.PictureCount);
            Assert.Equal(pictures.Length, cache.PictureCount);

            BlocksPaletteViewModel second = Open(document);
            ImageSource[] again = second.Tiles.Select(t => t.Picture).ToArray();

            Assert.Same(cache, BlockPictureCache.Of(document.Database, document.Fonts));
            Assert.Equal(1, cache.Copies);

            for (int i = 0; i < pictures.Length; i++)
            {
                Assert.Same(pictures[i], again[i]);
            }
        }

        [Fact]
        public void TheGalleryOfTheSameDrawing_ShareTheCopyWithThePalette_AndKeepsItsOwnSizeOfPictures()
        {
            CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
            Assert.NotNull(Open(document).Tiles[0].Picture);
            BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
            var gallery = new BlockPictures(document.Database, document.Fonts, 72, 48);

            ImageSource small = gallery.Draw("LINES");

            Assert.Equal(1, cache.Copies);
            Assert.Equal(48, ((System.Windows.Media.Imaging.BitmapSource)small).PixelHeight);
            Assert.Same(small, gallery.Draw("lines"));
        }

        [Fact]
        public void AnEditOfTheDrawing_GivesTheNextPaletteACacheOfItsOwn()
        {
            CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
            Assert.NotNull(Open(document).Tiles[0].Picture);
            BlockPictureCache before = BlockPictureCache.Of(document.Database, document.Fonts);

            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));

            BlockPictureCache after = BlockPictureCache.Of(document.Database, document.Fonts);
            Assert.NotSame(before, after);
            Assert.True(before.IsRetired);
            Assert.Equal(0, after.Copies);
        }

        [Fact]
        public void TheCopy_IsLetGoWhenNoPictureHasBeenDrawnFromItForAWhile_AndMadeAgainForTheNextOne()
        {
            TimeSpan was = BlockPictureCache.ReleaseAfter;
            BlockPictureCache.ReleaseAfter = TimeSpan.FromMilliseconds(150);

            try
            {
                CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
                var pictures = new BlockPictures(document.Database, document.Fonts, 72, 56);
                ImageSource lines = pictures.Draw("LINES");
                BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
                Assert.True(cache.HoldsCopy);

                var wait = System.Diagnostics.Stopwatch.StartNew();

                while (cache.HoldsCopy && wait.Elapsed.TotalSeconds < 20.0)
                {
                    Thread.Sleep(20);
                }

                Assert.False(cache.HoldsCopy);
                Assert.Same(lines, pictures.Draw("LINES"));
                Assert.Equal(1, cache.Copies);

                ImageSource arcs = pictures.Draw("ARCS");
                Assert.Equal(2, cache.Copies);
                Assert.Equal(
                    0,
                    BlockPictureTests.Differences(
                        Pixels(BlockPictureTests.Before(document, "ARCS", 72, 56)),
                        Pixels(arcs)
                    )
                );
            }
            finally
            {
                BlockPictureCache.ReleaseAfter = was;
            }
        }

        [Fact]
        public void APaletteHeldAcrossAnEdit_DoesNotLeaveTheNextPaletteTheOldPicturesOnceTheCopyWasLetGo()
        {
            TimeSpan was = BlockPictureCache.ReleaseAfter;
            BlockPictureCache.ReleaseAfter = TimeSpan.FromMilliseconds(150);

            try
            {
                CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
                var holder = new BlockPictures(document.Database, document.Fonts, 72, 56);
                byte[] old = Pixels(holder.Draw("LINES"));
                BlockPictureCache held = BlockPictureCache.Of(document.Database, document.Fonts);

                document
                    .Database.BlockTable["LINES"]
                    .AppendEntity(
                        new DxfCircle(new GeoPoint3(20, 10, 0), new GeoVector3(0, 0, 1), 9.0) { ColorIndex = 2 }
                    );

                var wait = System.Diagnostics.Stopwatch.StartNew();

                while (held.HoldsCopy && wait.Elapsed.TotalSeconds < 20.0)
                {
                    Thread.Sleep(20);
                }

                Assert.False(held.HoldsCopy);
                Assert.NotNull(holder.Draw("ARCS"));

                byte[] after = Pixels(Open(document).Tiles.Single(t => t.Name == "LINES").Picture);

                Assert.NotEqual(0, BlockPictureTests.Differences(old, after));
                Assert.Equal(
                    0,
                    BlockPictureTests.Differences(Pixels(BlockPictureTests.Before(document, "LINES", 72, 56)), after)
                );
            }
            finally
            {
                BlockPictureCache.ReleaseAfter = was;
            }
        }

        [Fact]
        public void AnOpenAfterTheCopyWasLetGo_TakesNoTextOfTheDrawingForPicturesTheCacheKeeps()
        {
            TimeSpan was = BlockPictureCache.ReleaseAfter;
            BlockPictureCache.ReleaseAfter = TimeSpan.FromMilliseconds(150);

            try
            {
                CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
                ImageSource[] pictures = Open(document).Tiles.Select(t => t.Picture).ToArray();
                BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
                Assert.Equal(1, cache.Texts);

                var wait = System.Diagnostics.Stopwatch.StartNew();

                while (cache.HoldsCopy && wait.Elapsed.TotalSeconds < 20.0)
                {
                    Thread.Sleep(20);
                }

                Assert.False(cache.HoldsCopy);

                ImageSource[] again = Open(document).Tiles.Select(t => t.Picture).ToArray();

                Assert.Same(cache, BlockPictureCache.Of(document.Database, document.Fonts));
                Assert.Equal(1, cache.Texts);
                Assert.Equal(1, cache.Copies);
                Assert.False(cache.HoldsCopy);

                for (int i = 0; i < pictures.Length; i++)
                {
                    Assert.Same(pictures[i], again[i]);
                }
            }
            finally
            {
                BlockPictureCache.ReleaseAfter = was;
            }
        }

        [Fact]
        public void ThePicturesKept_AreAtMostSixtyFourMegabytes_TheOldestLetGoFirst()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int i = 0; i < 24; i++)
            {
                var block = new DxfBlockTableRecord { Name = "B" + i, Origin = GeoPoint3.Origin };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10 + i, 10, 0)));
            }

            CadDocument document = CadDocument.From(db, "many.dxf");
            var pictures = new BlockPictures(document.Database, document.Fonts, 1000, 1000);
            ImageSource first = pictures.Draw("B0");

            for (int i = 1; i < 24; i++)
            {
                Assert.NotNull(pictures.Draw("B" + i));
            }

            BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
            Assert.Equal(16, cache.PictureCount);
            Assert.NotSame(first, pictures.Draw("B0"));
            Assert.Same(pictures.Draw("B23"), pictures.Draw("B23"));
        }

        [Fact]
        public async Task ATileDrawnAtTheSameTimeByTwoThreads_IsDrawnOnce()
        {
            int draws = 0;
            var picture = new System.Windows.Media.Imaging.WriteableBitmap(
                2,
                2,
                96,
                96,
                System.Windows.Media.PixelFormats.Pbgra32,
                null
            );
            picture.Freeze();
            var tile = new BlockTileViewModel("T", null, name =>
            {
                Interlocked.Increment(ref draws);
                Thread.Sleep(100);
                return picture;
            });
            ImageSource[] seen = new ImageSource[8];
            Task[] readers = Enumerable
                .Range(0, 8)
                .Select(i => Task.Run(() => seen[i] = i % 2 == 0 ? tile.Picture : WaitFor(tile)))
                .ToArray();
            await Task.WhenAll(readers);

            Assert.Equal(1, draws);
            Assert.All(seen, s => Assert.Same(picture, s));
        }

        private static ImageSource WaitFor(BlockTileViewModel tile)
        {
            var wait = System.Diagnostics.Stopwatch.StartNew();
            ImageSource got;

            while ((got = tile.LoadedPicture) == null && wait.Elapsed.TotalSeconds < 20.0)
            {
                Thread.Sleep(10);
            }

            return got;
        }

        [Fact]
        public void ATilesLoadedPicture_IsNullAtOnce_ThenRaisedWhenDrawnOffTheCallingThread_InTheOrderAsked()
        {
            CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
            BlocksPaletteViewModel palette = Open(document);
            var asked = new List<string>();
            var done = new List<string>();
            var finished = new CountdownEvent(palette.Tiles.Count);
            var thread = new List<int>();

            foreach (BlockTileViewModel tile in palette.Tiles)
            {
                BlockTileViewModel shown = tile;
                shown.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(BlockTileViewModel.LoadedPicture))
                    {
                        lock (done)
                        {
                            done.Add(shown.Name);
                            thread.Add(Thread.CurrentThread.ManagedThreadId);
                        }

                        finished.Signal();
                    }
                };
            }

            foreach (BlockTileViewModel tile in palette.Tiles)
            {
                Assert.Null(tile.LoadedPicture);
                asked.Add(tile.Name);
                Assert.Null(tile.LoadedPicture);
            }

            Assert.True(finished.Wait(TimeSpan.FromSeconds(60)));
            Assert.Equal(asked, done);
            Assert.DoesNotContain(Thread.CurrentThread.ManagedThreadId, thread);

            foreach (BlockTileViewModel tile in palette.Tiles)
            {
                Assert.NotNull(tile.LoadedPicture);
                Assert.Same(tile.Picture, tile.LoadedPicture);
                Assert.Equal(
                    0,
                    BlockPictureTests.Differences(
                        Pixels(BlockPictureTests.Before(document, tile.Name, 72, 56)),
                        Pixels(tile.LoadedPicture)
                    )
                );
            }
        }

        [Fact]
        public void AnEraseBeforeTheFirstPicture_DoesNotMakeTheNextPaletteCopyTheDrawingAgain()
        {
            CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
            var stray = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0));
            document.Database.ModelSpace.AppendEntity(stray);
            _ = document.Database.ToText();
            stray.Erase();

            foreach (BlockTileViewModel tile in Open(document).Tiles)
            {
                Assert.NotNull(tile.Picture);
            }

            BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
            Assert.Equal(1, cache.Copies);

            foreach (BlockTileViewModel tile in Open(document).Tiles)
            {
                Assert.NotNull(tile.Picture);
            }

            Assert.Same(cache, BlockPictureCache.Of(document.Database, document.Fonts));
            Assert.Equal(1, cache.Copies);
        }

        [Fact]
        public void TheDrawingIsReadOnTheWindowsThreadOnly_WhateverIsEditedWhileTheQueueDraws()
        {
            DxfDatabase db = BlockPictureTests.Sample();

            for (int i = 0; i < 40; i++)
            {
                var block = new DxfBlockTableRecord { Name = "EXTRA" + i, Origin = GeoPoint3.Origin };
                db.BlockTable.Add(block);

                for (int k = 0; k < 60; k++)
                {
                    block.AppendEntity(new DxfLine(new GeoPoint3(k, 0, 0), new GeoPoint3(k, 10 + i, 0)));
                }
            }

            CadDocument document = CadDocument.From(db, "blocks.dxf");
            var expected = new Dictionary<string, byte[]>();

            foreach (DxfBlockTableRecord block in CadBlocks.Named(document.Database))
            {
                expected[block.Name] = Pixels(BlockPictureTests.Before(document, block.Name, 72, 56));
            }

            BlocksPaletteViewModel palette = Open(document);
            var finished = new CountdownEvent(palette.Tiles.Count);
            var hold = new ManualResetEventSlim();
            BlockPictureQueue.Run(() => hold.Wait(TimeSpan.FromSeconds(60)));

            foreach (BlockTileViewModel tile in palette.Tiles)
            {
                tile.PropertyChanged += (s, e) => finished.Signal();
                Assert.Null(tile.LoadedPicture);
            }

            BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
            Assert.Equal(Thread.CurrentThread.ManagedThreadId, cache.TextThread);

            // Edits on the window's thread, first with the queue held, then while it draws.
            for (int edits = 0; edits < 40; edits++)
            {
                DxfEntity stray = new DxfLine(new GeoPoint3(edits, 0, 0), new GeoPoint3(edits, 5, 0));
                document.Database.ModelSpace.AppendEntity(stray);
                document
                    .Database.BlockTable["EXTRA" + edits]
                    .AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5));

                if (edits % 2 == 0)
                {
                    stray.Erase();
                }
            }

            hold.Set();

            for (int edits = 0; edits < 200 && !finished.IsSet; edits++)
            {
                DxfEntity stray = new DxfLine(new GeoPoint3(edits, 0, 0), new GeoPoint3(edits, 5, 0));
                document.Database.ModelSpace.AppendEntity(stray);
                stray.Erase();
                Thread.Sleep(1);
            }

            Assert.True(finished.Wait(TimeSpan.FromSeconds(60)));
            Assert.Equal(1, cache.Copies);
            Assert.Equal(Thread.CurrentThread.ManagedThreadId, cache.TextThread);

            foreach (BlockTileViewModel tile in palette.Tiles)
            {
                Assert.NotNull(tile.LoadedPicture);
                Assert.Equal(expected[tile.Name], Pixels(tile.LoadedPicture));
            }
        }

        [Fact]
        public void ClosingThePalette_StopsThePicturesNotYetBegun()
        {
            CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
            BlocksPaletteViewModel palette = Open(document);
            var hold = new ManualResetEventSlim();
            BlockPictureQueue.Run(() => hold.Wait(TimeSpan.FromSeconds(60)));

            foreach (BlockTileViewModel tile in palette.Tiles)
            {
                Assert.Null(tile.LoadedPicture);
            }

            palette.StopDrawing();
            hold.Set();
            var drained = new ManualResetEventSlim();
            BlockPictureQueue.Run(drained.Set);
            Assert.True(drained.Wait(TimeSpan.FromSeconds(60)));

            BlockPictureCache cache = BlockPictureCache.Of(document.Database, document.Fonts);
            Assert.Equal(0, cache.PictureCount);
            Assert.Equal(0, cache.Copies);
            Assert.All(palette.Tiles, t => Assert.NotNull(t.Picture));
        }

        [Fact]
        public void APictureThatFailsToDraw_IsAskedForOnceMore_ButNotForever()
        {
            var picture = new System.Windows.Media.Imaging.WriteableBitmap(
                2,
                2,
                96,
                96,
                System.Windows.Media.PixelFormats.Pbgra32,
                null
            );
            picture.Freeze();
            int once = 0;
            int always = 0;
            var flaky = new BlockTileViewModel("F", null, name =>
                Interlocked.Increment(ref once) == 1 ? throw new System.IO.IOException("busy") : picture
            );
            var broken = new BlockTileViewModel("B", null, name =>
            {
                Interlocked.Increment(ref always);
                throw new System.IO.IOException("broken");
            });

            foreach (BlockTileViewModel tile in new[] { flaky, broken })
            {
                BlockTileViewModel shown = tile;
                shown.PropertyChanged += (s, e) => _ = shown.LoadedPicture;
                Assert.Null(shown.LoadedPicture);
            }

            Assert.Same(picture, WaitFor(flaky));
            Assert.Equal(2, Volatile.Read(ref once));

            var drained = new ManualResetEventSlim();
            BlockPictureQueue.Run(drained.Set);
            Assert.True(drained.Wait(TimeSpan.FromSeconds(60)));
            Thread.Sleep(100);
            Assert.Null(broken.LoadedPicture);
            Assert.Equal(2, Volatile.Read(ref always));
        }

        [Fact]
        public void ATileDrawnBeforeItIsAskedForItsLoadedPicture_GivesItAtOnce()
        {
            CadDocument document = CadDocument.From(BlockPictureTests.Sample(), "blocks.dxf");
            BlockTileViewModel tile = Open(document).Tiles.First();
            var raised = new List<string>();
            tile.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            ImageSource picture = tile.Picture;

            Assert.Same(picture, tile.LoadedPicture);
            Thread.Sleep(50);
            Assert.Empty(raised);
        }
    }
}
