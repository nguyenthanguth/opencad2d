using System;
using System.IO;
using System.Runtime.CompilerServices;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The pictures kept for drawing are bounded by what they weigh: the ones asked for longest ago are let go, the scene never.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class CadImageCacheCapacityTests
    {
        private static string Picture(string folder, int number)
        {
            string path = Path.Combine(folder, "p" + number + ".png");

            using (var bitmap = new SKBitmap(1000, 1000))
            {
                bitmap.Erase(new SKColor((byte)(number * 20), 10, 10));

                using (SKImage image = SKImage.FromBitmap(bitmap))
                using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        private static string Folder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "cache-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        [Fact]
        public void SixPicturesOfFourMegabytes_EachInAPassOfItsOwn_UnderACapOfTenMegabytes_KeepTheLastTwo()
        {
            string folder = Folder();
            long was = CadImageCache.Capacity;

            try
            {
                CadImageCache.Capacity = 10L * 1000 * 1000;
                int before = CadImageCache.Count;
                SKImage[] first = new SKImage[6];

                for (int i = 0; i < 6; i++)
                {
                    CadImageCache.BeginPass();
                    first[i] = CadImageCache.Get(Picture(folder, i), 77, true);
                    Assert.NotNull(first[i]);
                }

                Assert.True(CadImageCache.Count - before <= 2, "kept " + (CadImageCache.Count - before));

                // The last two, the scene, are the same pictures; the first was let go and is decoded again, as another picture.
                Assert.Same(first[5], CadImageCache.Get(Path.Combine(folder, "p5.png"), 77, true));
                Assert.Same(first[4], CadImageCache.Get(Path.Combine(folder, "p4.png"), 77, true));
                Assert.NotSame(first[0], CadImageCache.Get(Path.Combine(folder, "p0.png"), 77, true));

                // A picture let go is still good for whoever held it.
                Assert.Equal(1000, first[1].Width);
            }
            finally
            {
                CadImageCache.Capacity = was;
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ASceneOfSixPicturesOverTheCap_KeepsAllSix_ForNothingOfTheSceneIsLetGo()
        {
            string folder = Folder();
            long was = CadImageCache.Capacity;

            try
            {
                CadImageCache.Capacity = 10L * 1000 * 1000;
                CadImageCache.BeginPass();
                SKImage[] scene = new SKImage[6];

                for (int i = 0; i < 6; i++)
                {
                    scene[i] = CadImageCache.Get(Picture(folder, 10 + i), 78, true);
                }

                // A second frame of the same scene finds every picture again: nothing is decoded a second time.
                CadImageCache.BeginPass();

                for (int i = 0; i < 6; i++)
                {
                    Assert.Same(scene[i], CadImageCache.Get(Path.Combine(folder, "p" + (10 + i) + ".png"), 78, true));
                }
            }
            finally
            {
                CadImageCache.Capacity = was;
                Directory.Delete(folder, true);
            }
        }

        // The weak references the pictures of one file hold their scenes by, read from the cache's private entry.
        private static object[] PinReferences(string path)
        {
            Type cache = typeof(CadImageCache);
            var entries = (System.Collections.IDictionary)
                cache
                    .GetField(
                        "Entries",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
                    )
                    .GetValue(null);
            var found = new System.Collections.Generic.List<object>();

            lock (cache
                .GetField("Lock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                .GetValue(null))
            {
                foreach (System.Collections.DictionaryEntry pair in entries)
                {
                    if (!((string)pair.Key).StartsWith(path + "|", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var pins = (System.Collections.IEnumerable)
                        pair
                            .Value.GetType()
                            .GetField(
                                "_pins",
                                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                            )
                            .GetValue(pair.Value);

                    foreach (object pin in pins)
                    {
                        found.Add(pin.GetType().GetProperty("Key").GetValue(pin, null));
                    }
                }
            }

            return found.ToArray();
        }

        [Fact]
        public void ASceneAskingForThePictureFrameAfterFrame_KeepsTheOneWeakReferenceItFirstMade()
        {
            string folder = Folder();

            try
            {
                string path = Picture(folder, 60);

                using (var canvas = new CadImageCache.Scene())
                {
                    CadImageCache.BeginPass(canvas);
                    CadImageCache.Get(path, 91, true, canvas);
                    object[] first = PinReferences(path);
                    Assert.Single(first);

                    // Fifty more frames of a pan: the pin is renewed for each, and no new weak reference is made for it.
                    for (int frame = 0; frame < 50; frame++)
                    {
                        CadImageCache.BeginPass(canvas);
                        CadImageCache.Get(path, 91, true, canvas);
                    }

                    object[] later = PinReferences(path);
                    Assert.Single(later);
                    Assert.Same(first[0], later[0]);
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void APlotOrPreviewBetweenTwoFramesOfTheCanvas_DoesNotLetGoThePicturesOfTheCanvasScene()
        {
            string folder = Folder();
            long was = CadImageCache.Capacity;

            try
            {
                CadImageCache.Capacity = 10L * 1000 * 1000;
                using (var canvas = new CadImageCache.Scene())
                using (var preview = new CadImageCache.Scene())
                {
                    CadImageCache.BeginPass(canvas);
                    SKImage[] scene = new SKImage[6];

                    for (int i = 0; i < 6; i++)
                    {
                        scene[i] = CadImageCache.Get(Picture(folder, 40 + i), 81, true, canvas);
                    }

                    // The preview draws twice before the canvas draws again, and decodes a picture of its own over the cap.
                    CadImageCache.BeginPass(preview);
                    CadImageCache.Get(Picture(folder, 50), 81, true, preview);
                    CadImageCache.BeginPass(preview);
                    CadImageCache.Get(Picture(folder, 50), 81, true, preview);
                    CadImageCache.BeginPass(preview);
                    CadImageCache.Get(Picture(folder, 51), 81, true, preview);

                    // The next frame of the canvas finds every picture of its scene again, none decoded a second time.
                    CadImageCache.BeginPass(canvas);

                    for (int i = 0; i < 6; i++)
                    {
                        Assert.Same(
                            scene[i],
                            CadImageCache.Get(Path.Combine(folder, "p" + (40 + i) + ".png"), 81, true, canvas)
                        );
                    }
                }
            }
            finally
            {
                CadImageCache.Capacity = was;
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void TheScenePicturesOfACallerThatIsGone_AreLetGoLikeAnyOther()
        {
            string folder = Folder();
            long was = CadImageCache.Capacity;

            try
            {
                CadImageCache.Capacity = 10L * 1000 * 1000;
                SKImage first;

                using (var gone = new CadImageCache.Scene())
                {
                    CadImageCache.BeginPass(gone);
                    first = CadImageCache.Get(Picture(folder, 60), 82, true, gone);
                }

                using (var next = new CadImageCache.Scene())
                {
                    CadImageCache.BeginPass(next);
                    CadImageCache.Get(Picture(folder, 61), 82, true, next);
                    CadImageCache.Get(Picture(folder, 62), 82, true, next);
                    CadImageCache.Get(Picture(folder, 63), 82, true, next);

                    // The first picture was asked for in the pass of a scene that is gone: it was let go for the others.
                    Assert.NotSame(first, CadImageCache.Get(Path.Combine(folder, "p60.png"), 82, true, next));
                }
            }
            finally
            {
                CadImageCache.Capacity = was;
                Directory.Delete(folder, true);
            }
        }

        /// <summary>Makes a scene, asks for one picture in a pass of it and lets it go out of reach without disposing of it, as a renderer nobody disposes.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SKImage AskedForByASceneNobodyDisposes(string path)
        {
            var dead = new CadImageCache.Scene();
            CadImageCache.BeginPass(dead);
            return CadImageCache.Get(path, 83, true, dead);
        }

        [Fact]
        public void TheScenePicturesOfARendererNobodyDisposes_AreLetGoOnceItIsCollected()
        {
            string folder = Folder();
            long was = CadImageCache.Capacity;

            try
            {
                CadImageCache.Capacity = 10L * 1000 * 1000;
                SKImage first = AskedForByASceneNobodyDisposes(Picture(folder, 70));
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                using (var next = new CadImageCache.Scene())
                {
                    CadImageCache.BeginPass(next);
                    CadImageCache.Get(Picture(folder, 71), 83, true, next);
                    CadImageCache.Get(Picture(folder, 72), 83, true, next);
                    CadImageCache.Get(Picture(folder, 73), 83, true, next);

                    // No one can draw with the dead scene again, so it keeps nothing: the first picture was let go for the others.
                    Assert.NotSame(first, CadImageCache.Get(Path.Combine(folder, "p70.png"), 83, true, next));
                }
            }
            finally
            {
                CadImageCache.Capacity = was;
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ADecodedPicture_IsToldToTheCollectorAndTakenOffWhenItIsCollected()
        {
            string folder = Folder();
            long was = CadImageCache.Capacity;

            try
            {
                CadImageCache.Capacity = 1;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                long before = CadImageCache.PressureBytes;
                Decode(folder);
                Assert.True(CadImageCache.PressureBytes >= before + 4000000);

                // Two passes later another picture lets the first go; with no one holding it, it is collected.
                CadImageCache.BeginPass();
                CadImageCache.BeginPass();
                CadImageCache.Get(Picture(folder, 31), 80, true);
                CadImageCache.BeginPass();
                CadImageCache.BeginPass();

                for (int i = 0; i < 10 && CadImageCache.PressureBytes > before + 4000000; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }

                Assert.True(CadImageCache.PressureBytes <= before + 4000000, "still " + CadImageCache.PressureBytes);
            }
            finally
            {
                CadImageCache.Capacity = was;
                Directory.Delete(folder, true);
            }
        }

        private static void Decode(string folder)
        {
            CadImageCache.BeginPass();
            Assert.NotNull(CadImageCache.Get(Picture(folder, 30), 79, true));
        }
    }
}
