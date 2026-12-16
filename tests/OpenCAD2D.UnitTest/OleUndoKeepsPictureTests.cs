using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frames an undo or a redo reads again are drawn with the pictures their binary gave before: they are new objects with
    /// the very bytes of the old, and the drawing keeps what it found by the content of the binary (910 sheets of Excel in a
    /// drawing of 188 MB: 3.8 s to draw them again after an undo of a MOVE of them all, 0.5 s now). A frame whose binary
    /// differs is read again.
    /// </summary>
    public class OleUndoKeepsPictureTests
    {
        /// <summary>A bitmap of 24 bits, one red level all over, so that frames differ: 4 by 2 pixels where no size is given.</summary>
        internal static byte[] Bitmap(byte red, int width = 4, int height = 2)
        {
            int row = (width * 3 + 3) & ~3;
            var file = new List<byte>();
            file.AddRange(new byte[] { (byte)'B', (byte)'M' });
            file.AddRange(BitConverter.GetBytes(14 + 40 + row * height));
            file.AddRange(new byte[4]);
            file.AddRange(BitConverter.GetBytes(14 + 40));
            file.AddRange(BitConverter.GetBytes(40));
            file.AddRange(BitConverter.GetBytes(width));
            file.AddRange(BitConverter.GetBytes(height));
            file.AddRange(BitConverter.GetBytes((short)1));
            file.AddRange(BitConverter.GetBytes((short)24));
            file.AddRange(new byte[24]);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    file.AddRange(new byte[] { 0, 0, red });
                }

                file.AddRange(new byte[row - width * 3]);
            }

            return file.ToArray();
        }

        /// <summary>A drawing of one frame for each red level, each 40 wide and 20 high, side by side from (10, 20).</summary>
        private static CadDocument Drawing(params byte[] reds)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < reds.Length; i++)
            {
                var frame = new DxfOle2Frame(Bitmap(reds[i]));
                database.ModelSpace.AppendEntity(frame);
                double x = 10 + 50 * i;
                frame.Position3d = new DxfRectangle3d(
                    new GeoPoint3(x, 40, 0),
                    new GeoPoint3(x + 40, 40, 0),
                    new GeoPoint3(x, 20, 0),
                    new GeoPoint3(x + 40, 20, 0)
                );
            }

            return CadDocument.From(database, "ole.dxf");
        }

        private static Dictionary<string, DisplayImage2> Images(CadDocument document) =>
            document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplayImage2>()
                .ToDictionary(i => i.Handle, StringComparer.Ordinal);

        [Fact]
        public void AnUndoAndARedoOfAMoveOfFrames_DrawThemWithThePicturesTheyHad_NotReadAgain()
        {
            CadDocument document = Drawing(10, 100, 200);
            Dictionary<string, DisplayImage2> first = Images(document);
            string[] handles = first.Keys.OrderBy(h => h, StringComparer.Ordinal).ToArray();
            DxfOle2Frame before = All<DxfOle2Frame>(document.ModelSpace)[0];
            Assert.Equal(3, handles.Length);

            Run(Session(document), "MOVE", handles, Enter, P(0, 0), P(200, 100));
            Dictionary<string, DisplayImage2> moved = Images(document);
            Assert.All(handles, h => Assert.Same(first[h].Picture, moved[h].Picture));

            Assert.True(document.Undo());
            Assert.NotSame(before, All<DxfOle2Frame>(document.ModelSpace)[0]);
            Dictionary<string, DisplayImage2> undone = Images(document);
            Assert.All(handles, h =>
            {
                Assert.Same(first[h].Picture, undone[h].Picture);
                Assert.Equal(first[h].PictureKey, undone[h].PictureKey);
                Assert.Equal(first[h].Bounds.MinX, undone[h].Bounds.MinX, 9);
            });

            Assert.True(document.Redo());
            Dictionary<string, DisplayImage2> redone = Images(document);
            Assert.All(handles, h =>
            {
                Assert.Same(first[h].Picture, redone[h].Picture);
                Assert.Equal(first[h].Bounds.MinX + 200.0, redone[h].Bounds.MinX, 9);
                Assert.Equal(first[h].Bounds.MinY + 100.0, redone[h].Bounds.MinY, 9);
            });
        }

        [Fact]
        public void AFrameReplacedByOneOfAnotherPicture_IsDrawnWithTheNewPicture_AndAnUndoBringsTheOldBack()
        {
            CadDocument document = Drawing(10, 100);
            Dictionary<string, DisplayImage2> first = Images(document);
            DxfOle2Frame old = All<DxfOle2Frame>(document.ModelSpace)[1];
            string replaced = old.Handle;
            DxfRectangle3d where = old.Position3d;

            Run(Session(document), "ERASE", new[] { replaced }, Enter);
            document.ApplyEdit("replace", null, s =>
            {
                var fresh = new DxfOle2Frame(Bitmap(250));
                s.Append(s.Document.ModelSpace, fresh);
                fresh.Position3d = where;
            });
            Dictionary<string, DisplayImage2> after = Images(document);
            DisplayImage2 shown = after.Values.Single(i => !first.ContainsKey(i.Handle));
            Assert.Equal(2, after.Count);
            Assert.NotEqual(first[replaced].Picture, shown.Picture);

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Dictionary<string, DisplayImage2> undone = Images(document);
            Assert.Equal(2, undone.Count);
            Assert.Same(first[replaced].Picture, undone[replaced].Picture);

            Assert.True(document.Redo());
            Assert.True(document.Redo());
            Dictionary<string, DisplayImage2> redone = Images(document);
            Assert.Equal(2, redone.Count);
            Assert.Contains(redone.Values, i => ReferenceEquals(i.Picture, shown.Picture));
        }

        /// <summary>The frame of a drawing written as text and read again, after the text is changed by the function given.</summary>
        private static DxfOle2Frame FromText(Func<string, string> change)
        {
            string text = change(Drawing(10).Database.ToText());
            return DxfDatabase.Parse(text).ModelSpace.OfType<DxfOle2Frame>().Single();
        }

        /// <summary>Changes the first line of the binary of the only frame of a drawing's text: its digits are the first 64 of the head.</summary>
        private static string WithFirstLine(string text, Func<string, string> change)
        {
            var line = new System.Text.RegularExpressions.Regex("(310\n)([0-9A-Fa-f]+)(\n)");
            return line.Replace(text, m => m.Groups[1].Value + change(m.Groups[2].Value) + m.Groups[3].Value, 1);
        }

        [Fact]
        public void AHeadLineWithAnOddNumberOfDigits_GivesNoKey_ForTheReaderDropsItsLastDigit()
        {
            DxfOle2Frame whole = FromText(t => t);
            DxfOle2Frame odd = FromText(t => WithFirstLine(t, d => d.Substring(0, 63) + "x"));
            DxfOle2Frame longer = FromText(t => WithFirstLine(t, d => d + "0"));

            Assert.NotNull(DisplayBuilder.BinaryKeyOf(whole));
            Assert.Null(DisplayBuilder.BinaryKeyOf(odd));
            Assert.Null(DisplayBuilder.BinaryKeyOf(longer));
        }

        [Fact]
        public void TheSameBinaryWithLettersAndLinesAsTheyAre_AndWithCarriageReturns_GivesTheKeyItHad()
        {
            DxfOle2Frame lf = FromText(t => t);
            string key = DisplayBuilder.BinaryKeyOf(lf);
            DxfOle2Frame crlf = FromText(t => t.Replace("\n", "\r\n"));

            Assert.Equal(key, DisplayBuilder.BinaryKeyOf(crlf));

            // A frame of a file with carriage returns moved: its head is written again, and its key is the one it had.
            crlf.TransformBy(GeoTransform3.Translation(new GeoVector3(500, 70, 0)));
            Assert.Equal(key, DisplayBuilder.BinaryKeyOf(crlf));
            DxfOle2Frame lines = FromText(t => t);
            lines.TransformBy(GeoTransform3.Translation(new GeoVector3(500, 70, 0)));
            Assert.Equal(key, DisplayBuilder.BinaryKeyOf(lines));
        }

        [Fact]
        public void TheStore_DoesNotKeepAPictureWhoseReadingFailed()
        {
            var store = new OlePictureStore(10000);
            store.Add("failed", new DisplayBuilder.OlePicture { Failed = true });
            store.Add("none", new DisplayBuilder.OlePicture());

            Assert.Equal(1, store.Count);
            Assert.False(store.TryGet("failed", out _));
            Assert.True(store.TryGet("none", out _));
        }

        [Fact]
        public void TheKeyOfAFrame_FollowsItsPicture_NotItsCorners()
        {
            CadDocument document = Drawing(10, 10, 100);
            List<DxfOle2Frame> frames = All<DxfOle2Frame>(document.ModelSpace);
            string key = DisplayBuilder.BinaryKeyOf(frames[0]);
            Assert.NotNull(key);

            // The same picture at another place (the corners are in the head of the binary): the same key.
            Assert.Equal(key, DisplayBuilder.BinaryKeyOf(frames[1]));
            DxfOle2Frame clone = (DxfOle2Frame)frames[0].Clone();
            document.Database.ModelSpace.AppendEntity(clone);
            clone.TransformBy(GeoTransform3.Translation(new GeoVector3(500, 70, 0)));
            Assert.Equal(key, DisplayBuilder.BinaryKeyOf(clone));

            // Another picture: another key.
            Assert.NotEqual(key, DisplayBuilder.BinaryKeyOf(frames[2]));
        }

        [Fact]
        public void TheStore_KeepsNoMoreThanItsLimit_AndLetsGoTheOneUsedLongestAgoFirst()
        {
            // Three pictures of 1 000 bytes weigh 3 000 and what each entry adds: a limit of 2 600 holds two of them.
            var store = new OlePictureStore(2600);
            DisplayBuilder.OlePicture a = new DisplayBuilder.OlePicture { Bytes = new byte[1000], Key = "a" };
            DisplayBuilder.OlePicture b = new DisplayBuilder.OlePicture { Bytes = new byte[1000], Key = "b" };
            DisplayBuilder.OlePicture c = new DisplayBuilder.OlePicture { Bytes = new byte[1000], Key = "c" };

            store.Add("a", a);
            store.Add("b", b);
            Assert.Equal(2, store.Count);
            Assert.True(store.Bytes <= 2600);

            // a is used again, so that b is the one let go when c comes.
            Assert.True(store.TryGet("a", out DisplayBuilder.OlePicture found));
            Assert.Same(a, found);
            store.Add("c", c);

            Assert.Equal(2, store.Count);
            Assert.True(store.Bytes <= 2600);
            Assert.True(store.TryGet("a", out _));
            Assert.True(store.TryGet("c", out _));
            Assert.False(store.TryGet("b", out DisplayBuilder.OlePicture gone));
            Assert.Null(gone);
        }

        [Fact]
        public void TheStore_DoesNotKeepAPictureHeavierThanItsLimit_AndKeepsTheFirstOfOneKey()
        {
            var store = new OlePictureStore(1000);
            DisplayBuilder.OlePicture big = new DisplayBuilder.OlePicture { Bytes = new byte[5000] };
            store.Add("big", big);
            Assert.Equal(0, store.Count);
            Assert.Equal(0L, store.Bytes);

            DisplayBuilder.OlePicture first = new DisplayBuilder.OlePicture { Bytes = new byte[100] };
            DisplayBuilder.OlePicture second = new DisplayBuilder.OlePicture { Bytes = new byte[100] };
            store.Add("k", first);
            long weight = store.Bytes;
            store.Add("k", second);

            Assert.Equal(1, store.Count);
            Assert.Equal(weight, store.Bytes);
            Assert.True(store.TryGet("k", out DisplayBuilder.OlePicture kept));
            Assert.Same(first, kept);
        }

        [Fact]
        public void TheStoreOfADrawing_DoesNotKeepTheClosedDrawingAlive()
        {
            WeakReference weak = Closed();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.False(weak.IsAlive);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static WeakReference Closed()
        {
            CadDocument document = Drawing(10, 100);
            Assert.Equal(2, Images(document).Count);
            return new WeakReference(document);
        }
    }
}
