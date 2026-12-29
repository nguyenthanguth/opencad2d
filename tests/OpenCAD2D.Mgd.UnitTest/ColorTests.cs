using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The namespace Colors, each answer as AutoCAD 2021 gave it for the same call.</summary>
    public sealed class ColorTests
    {
        private static Color Aci(short index) => Color.FromColorIndex(ColorMethod.ByAci, index);

        // Measured/Aci.txt: the 257 LookUpRgb with the index each gives back, and 1,000 colours with their nearest index.
        [Fact]
        public void EveryIndexAndAThousandColorsAreLookedUpAsAutoCadDoes()
        {
            string[] theirs = ConverterTests.Measured("Aci.txt");
            var ours = new List<string>();

            foreach (string line in theirs)
            {
                string[] words = line.Split(' ');

                if (words[0] == "lookup")
                {
                    int index = int.Parse(words[1], CultureInfo.InvariantCulture);
                    int rgb = EntityColor.LookUpRgb((byte)index);
                    byte back = EntityColor.LookUpAci((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                    ours.Add($"lookup {index} {rgb} back={back}");
                }
                else
                {
                    byte[] c = words[1].Split(',').Select(w => byte.Parse(w, CultureInfo.InvariantCulture)).ToArray();
                    ours.Add($"rgb {words[1]} aci={EntityColor.LookUpAci(c[0], c[1], c[2])}");
                    Assert.Equal(EntityColor.LookUpAci(c[0], c[1], c[2]), Color.FromRgb(c[0], c[1], c[2]).ColorIndex);
                }
            }

            Assert.Equal(1257, theirs.Length);
            Assert.Equal(theirs, ours);
        }

        [Theory]
        [InlineData(0, ColorMethod.ByBlock, "BYBLOCK", -1056964608)]
        [InlineData(1, ColorMethod.ByAci, "red", -1023410175)]
        [InlineData(7, ColorMethod.ByAci, "white", -1023410169)]
        [InlineData(8, ColorMethod.ByAci, "8", -1023410168)]
        [InlineData(255, ColorMethod.ByAci, "255", -1023409921)]
        [InlineData(256, ColorMethod.ByLayer, "BYLAYER", -1073741824)]
        [InlineData(257, ColorMethod.None, "", -939524096)]
        [InlineData(-1, ColorMethod.ByAci, "red", -1023344641)]
        [InlineData(-255, ColorMethod.ByAci, "255", -1023344895)]
        public void AColorOfAnIndexIsWhatAutoCadMakes(short index, ColorMethod method, string words, int number)
        {
            // The method given decides nothing.
            Color color = Color.FromColorIndex(ColorMethod.ByPen, index);

            Assert.Equal(method, color.ColorMethod);
            Assert.Equal(index, color.ColorIndex);
            Assert.Equal(words, color.ToString());
            Assert.Equal(words, color.ColorNameForDisplay);
            Assert.Equal(number, color.EntityColor.TrueColor);
            Assert.Equal((0, 0, 0), ((int)color.Red, (int)color.Green, (int)color.Blue));
            Assert.Equal("AutoCAD Color Index", color.Description);
            Assert.Empty(color.ColorName);
            Assert.False(color.HasBookName);
            Assert.Null(color.DictionaryKey);
        }

        [Theory]
        [InlineData(-256)]
        [InlineData(258)]
        [InlineData(1000)]
        public void AnIndexOutOfRangeIsRefused(short index) =>
            Assert.Equal(ErrorStatus.OutOfRange, Assert.Throws<Exception>(() => Aci(index)).ErrorStatus);

        [Fact]
        public void AColorOfItsOwnKeepsItsRedGreenAndBlue()
        {
            Color color = Color.FromRgb(10, 20, 30);

            Assert.Equal(ColorMethod.ByColor, color.ColorMethod);
            Assert.Equal(168, color.ColorIndex);
            Assert.Equal("10,20,30", color.ToString());
            Assert.Equal(-1039526882, color.EntityColor.TrueColor);
            Assert.Equal(unchecked((int)0xFF0A141E), color.ColorValue.ToArgb());
            Assert.Equal(color, Color.FromColor(System.Drawing.Color.FromArgb(128, 10, 20, 30)));
            Assert.Equal(color, Color.FromColor(System.Windows.Media.Color.FromArgb(128, 10, 20, 30)));
            Assert.Equal(18, Color.FromRgb(0, 0, 0).ColorIndex);
        }

        [Fact]
        public void ValuesDrawnAndTheColorOfNoDrawing()
        {
            Assert.Equal(-65536, Aci(1).ColorValue.ToArgb());
            Assert.Equal(-16777216, Aci(0).ColorValue.ToArgb());
            Assert.Equal(-1, Aci(256).ColorValue.ToArgb());
            Assert.True(Aci(7).IsForeground && Aci(7).IsByAci);
            Assert.True(new Color().IsByLayer);
        }

        [Fact]
        public void ColorsCompareByTheirNumberAsAutoCadDoes()
        {
            Color one = Aci(1);
            Color two = Aci(2);
            Color red = Color.FromRgb(255, 0, 0);
            Color none = null;

            Assert.True(one == Aci(1));
            Assert.False(one == red);
            Assert.False(one == none);
            Assert.False(one.Equals("x"));
            Assert.Equal(-1023410175, one.GetHashCode());
            Assert.Equal(-1, one.CompareTo(two));
            Assert.Equal(1, one.CompareTo(red));
            Assert.Equal(-1, one.CompareTo(null));
            Assert.Equal(1, one > two);
            Assert.Equal(-1, one < two);
            Assert.Equal(-1, two > one);
            Assert.Throws<NullReferenceException>(() => one > none);
            var clone = (Color)one.Clone();
            Assert.NotSame(one, clone);
            Assert.True(clone == one);
        }

        [Fact]
        public void ADisposedColorIsNotRead()
        {
            Color color = Aci(3);
            Assert.True(color.AutoDelete);

            color.Dispose();
            color.Dispose();

            Assert.True(color.IsDisposed);
            Assert.False(color.AutoDelete);
            Assert.False(color == null);
            Assert.Throws<ObjectDisposedException>(() => color.ColorIndex);
            Assert.Throws<ObjectDisposedException>(() => color.ToString());
        }

        [Fact]
        public void NoColorOfABookIsFound()
        {
            var named = Assert.Throws<Exception>(() => Color.FromNames("PANTONE 100 C", "PANTONE+ Solid Coated"));
            Assert.Equal(ErrorStatus.BadColor, named.ErrorStatus);
            Assert.Equal(
                ErrorStatus.BadColor,
                Assert.Throws<Exception>(() => Color.FromDictionaryName("a$b")).ErrorStatus
            );
            Assert.Throws<FormatException>(() => Color.FromDictionaryName("Red"));
            Assert.Throws<FormatException>(() => Color.FromDictionaryName("a$b$c"));
            Assert.Throws<NullReferenceException>(() => Color.FromDictionaryName(null));
        }

        [Fact]
        public void AnEntityColorIsOneNumber()
        {
            var layer = new EntityColor(ColorMethod.ByLayer, -2);
            var pen = new EntityColor(ColorMethod.ByPen, 1000);
            var off = new EntityColor(ColorMethod.LayerOff);
            var low = new EntityColor(ColorMethod.ByAci, -1);

            Assert.Equal((256, -2, -1056964610), ((int)layer.ColorIndex, layer.LayerIndex, layer.TrueColor));
            Assert.Equal((7, 1000, -1006631960), ((int)pen.ColorIndex, (int)pen.PenIndex, pen.TrueColor));
            Assert.Equal((-18, 0, -973078528), ((int)off.ColorIndex, off.LayerIndex, off.TrueColor));
            Assert.True(off.IsLayerOff && off.IsLayerFrozenOrOff && !off.IsLayerFrozen);
            Assert.True(low.IsByAci && low.IsLayerOff);
            Assert.Equal(-1023344641, low.TrueColor);
            Assert.Equal((-1, -1), ((int)low.PenIndex, low.LayerIndex));
            Assert.Equal(new EntityColor(0, 0, 1), new EntityColor(unchecked((int)0xC3000001)));
            Assert.Equal(
                (0, 7, 0),
                ((int)default(EntityColor).ColorMethod, default(EntityColor).ColorIndex, default(EntityColor).TrueColor)
            );
            var invalid = Color.FromEntityColor(pen);
            Assert.Equal(ErrorStatus.InvalidKey, Assert.Throws<Exception>(() => invalid.ColorIndex).ErrorStatus);
            Assert.Equal("Unknown", invalid.ToString());
        }

        [Theory]
        [InlineData(ColorMethod.ByLayer)]
        [InlineData(ColorMethod.ByAci)]
        [InlineData(ColorMethod.ByColor)]
        [InlineData(ColorMethod.ByPen)]
        public void AnEntityColorOfAKindThatNeedsANumberIsRefusedWithoutOne(ColorMethod method) =>
            Assert.Throws<ArgumentOutOfRangeException>(() => new EntityColor(method));

        [Fact]
        public void AnEntityColorOfAnIndexRefusesAsAutoCadDoes()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new EntityColor(ColorMethod.ByColor, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EntityColor(ColorMethod.ByBlock, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EntityColor(ColorMethod.ByPen, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EntityColor(ColorMethod.ByPen, 0x1000000));
            Assert.Throws<ArgumentOutOfRangeException>(() => new EntityColor(ColorMethod.ByAci, 65537));
            Assert.Equal(
                ErrorStatus.OutOfRange,
                Assert.Throws<Exception>(() => new EntityColor(ColorMethod.ByAci, 258)).ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.OutOfRange,
                Assert.Throws<Exception>(() => new EntityColor(ColorMethod.ByLayer, 0x1000000)).ErrorStatus
            );
        }

        [Fact]
        public void ATransparencyIsAlphaLayerOrBlock()
        {
            var one = new Transparency((byte)1);
            var block = new Transparency(TransparencyMethod.ByBlock);

            Assert.True(one.IsByAlpha && !one.IsClear && !one.IsSolid);
            Assert.Equal(1, one.Alpha);
            Assert.Equal("(33554433)", one.ToString());
            Assert.Equal(33554433, one.GetHashCode());
            Assert.Equal("(16777216)", block.ToString());
            Assert.True(block.IsByBlock);
            Assert.True(default(Transparency).IsByLayer);
            Assert.Equal(new Transparency(TransparencyMethod.ByLayer), default);
            Assert.True(new Transparency(TransparencyMethod.ErrorValue).IsInvalid);
            Assert.True(new Transparency((byte)0).IsClear && new Transparency((byte)255).IsSolid);
            Assert.Equal(ErrorStatus.InvalidKey, Assert.Throws<Exception>(() => block.Alpha).ErrorStatus);
            Assert.Equal(ErrorStatus.InvalidKey, Assert.Throws<Exception>(() => block.IsSolid).ErrorStatus);
            Assert.Throws<ArgumentOutOfRangeException>(() => new Transparency(TransparencyMethod.ByAlpha));
        }

        [Fact]
        public void TheListsOfColorsAndTransparenciesGrowAsAutoCadsDo()
        {
            var list = new EntityColorCollection();
            Assert.Equal((0, 10), (list.Count, list.Capacity));
            EntityColor red = Aci(1).EntityColor;
            Assert.Equal(0, list.Add(red));
            list.AddRange(new[] { Aci(2).EntityColor, red });
            Assert.Equal(0, list.IndexOf(red));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Remove(Aci(9).EntityColor));
            Assert.Throws<ArgumentOutOfRangeException>(() => list[3]);
            Assert.Throws<ArgumentNullException>(() => list.AddRange(null));
            Assert.Throws<OverflowException>(() => new EntityColorCollection(-1));
            Assert.Throws<NullReferenceException>(() => new EntityColorCollection((EntityColor[])null));
            list.TrimToSize();
            Assert.Equal(3, list.Capacity);

            EntityColorCollectionEnumerator walk = list.GetEnumerator();
            Assert.Throws<ArgumentOutOfRangeException>(() => walk.Current);
            int seen = 0;

            while (walk.MoveNext())
            {
                seen++;
            }

            Assert.Equal(3, seen);
            Assert.False(walk.MoveNext());
            walk.Reset();
            Assert.True(walk.MoveNext());

            var clear = new TransparencyCollection(new[] { new Transparency((byte)3) });
            Assert.Equal(1, clear.Capacity);
            Assert.Equal(1, clear.Add(default));
            Assert.Equal(2, clear.Cast<Transparency>().Count());
        }

        [Theory]
        [InlineData("RED", -1023410175)]
        [InlineData(" 1 ", -1023410175)]
        [InlineData("white", -1023410169)]
        [InlineData("0", -1056964608)]
        [InlineData("byblock", -1056964608)]
        [InlineData("ByLayer", -1073741824)]
        [InlineData("256", -1073741824)]
        [InlineData("10, 20, 30", -1039526882)]
        [InlineData("RGB:1,2,3", -1040121341)]
        public void WordsAreReadAsAutoCadReadsThem(string words, int number)
        {
            var converter = TypeDescriptor.GetConverter(typeof(Color));
            var color = (Color)converter.ConvertFrom(null, CultureInfo.InvariantCulture, words);
            Assert.Equal(number, color.EntityColor.TrueColor);
        }

        [Theory]
        [InlineData("257")]
        [InlineData("-1")]
        [InlineData("Foreground")]
        [InlineData("1,2")]
        [InlineData("300,0,0")]
        [InlineData("x")]
        [InlineData("")]
        public void OtherWordsAreNoColor(string words) =>
            Assert.Throws<FormatException>(() => new ColorConverter().ConvertFrom(words));

        [Fact]
        public void AnIndexIsWrittenByNumberForTheInvariantCultureAndByNameForAnother()
        {
            var converter = new ColorConverter();

            Assert.Equal("1", converter.ConvertTo(null, CultureInfo.InvariantCulture, Aci(1), typeof(string)));
            Assert.Equal("red", converter.ConvertTo(null, CultureInfo.GetCultureInfo("de-DE"), Aci(1), typeof(string)));
            Assert.Equal("255,0,0", converter.ConvertTo(null, null, Color.FromRgb(255, 0, 0), typeof(string)));
            Assert.Throws<NotSupportedException>(() => converter.ConvertFrom(5));
            Assert.Throws<NotSupportedException>(() => converter.ConvertTo(Aci(1), typeof(int)));
            Assert.Throws<NullReferenceException>(() => converter.ConvertTo(null, null, null, typeof(string)));
        }
    }
}
