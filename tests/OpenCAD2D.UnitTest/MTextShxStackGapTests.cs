using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// How far a stack moves the pen past its ink in an SHX font, as AutoCAD 2021 sets it: by the right bearing of the
    /// font's 0 (a third of the height in txt.shx, a seventh in romans.shx). In a font whose 0 is a line of 3 that moves the
    /// pen 6 of 10 above, the letters after a stack of zeros stand where they stand after one 0.
    /// </summary>
    public sealed class MTextShxStackGapTests : IDisposable
    {
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        // A unifont 10 above and 2 below of two letters: 0 a line across of 3 moving the pen 6, I a line up 10 moving it 4.
        private static byte[] Zeros()
        {
            var shapes = new SortedDictionary<int, byte[]>
            {
                ['0'] = new byte[] { 1, 0x30, 2, 0x30, 0 },
                ['I'] = new byte[] { 1, 0xA4, 2, 0xAC, 0x40, 0 },
            };
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 unifont 1.0\r\n\x1A"));
            byte[] info = Encoding.ASCII.GetBytes("TEST\0").Concat(new byte[] { 10, 2, 0, 0, 0, 0 }).ToArray();
            void U16(int value) => bytes.AddRange(new[] { (byte)(value & 0xFF), (byte)(value >> 8) });
            U16(shapes.Count + 1);
            U16(0);
            U16(info.Length);
            bytes.AddRange(info);

            foreach (KeyValuePair<int, byte[]> shape in shapes)
            {
                byte[] record = new byte[] { (byte)'n', 0 }
                    .Concat(shape.Value)
                    .ToArray();
                U16(shape.Key);
                U16(record.Length);
                bytes.AddRange(record);
            }

            return bytes.ToArray();
        }

        private double WidthOf(string contents, double widthFactor)
        {
            _folder.Write("ghzero.shx", Zeros());
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "ghzero.shx";
            db.TextStyleTable["Standard"].XScale = widthFactor;
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 10.0,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, null, null);
            return document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle)).ActualWidth;
        }

        [Theory]
        [InlineData(1.0)]
        [InlineData(2.0)]
        public void TheLettersAfterAStack_StandAsAfterALoneZero(double widthFactor)
        {
            Assert.Equal(WidthOf("I0I", widthFactor), WidthOf(@"I\S0/0;I", widthFactor), 6);
        }

        [Theory]
        [InlineData(1.0)]
        [InlineData(2.0)]
        public void TrackedTwiceAsWide_TheLettersAfterAStack_StandAsAfterALoneZero(double widthFactor)
        {
            Assert.Equal(WidthOf(@"\T2;I0I", widthFactor), WidthOf(@"\T2;I\S0/0;I", widthFactor), 6);
        }
    }
}
