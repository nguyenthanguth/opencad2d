using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// \T in a TrueType font against AutoCAD 2021, measured by the actual width (group 42) of MTEXT 9 high: every letter,
    /// the last too, moves the pen by its own advance and the rest of the tracking times the font's average width, and the
    /// right of its box goes with the pen.
    /// </summary>
    public class MTextTrackingTrueTypeTests
    {
        private static double WidthOf(string font, string contents)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = font;
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 9.0,
                Width = 0.0,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            return document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle)).ActualWidth;
        }

        [Theory]
        [InlineData("arial.ttf", "BBBB", "0.75", -5.55)]
        [InlineData("arial.ttf", "BBBB", "1.5", 11.10)]
        [InlineData("arial.ttf", "B", "0.75", -1.387)]
        [InlineData("times.ttf", "BBBB", "0.75", -5.32)]
        [InlineData("times.ttf", "BBBB", "1.5", 10.64)]
        [InlineData("times.ttf", "B", "0.75", -1.33)]
        public void TrackedTrueTypeLetters_MoveAsAutoCadMovesThem(
            string font,
            string words,
            string tracking,
            double added
        )
        {
            double plain = WidthOf(font, words);
            double tracked = WidthOf(font, "{\\T" + tracking + ";" + words + "}");

            Assert.True(Math.Abs((tracked - plain) - added) < 0.02, "plain " + plain + ", tracked " + tracked);
        }

        [Fact]
        public void TrackedShxLetters_AreTheirAdvanceTimesTheTracking()
        {
            // romans.shx 9 high in AutoCAD: "BBBB" 33 wide, 26.25 at 0.75, B 9 a letter and 6 of ink. The presenter's own
            // font, which every machine has, by the same rule: three advances times the tracking and the last letter's ink.
            double one = WidthOf("opencad2d.shx", "B");
            double plain = WidthOf("opencad2d.shx", "BBBB");
            double tracked = WidthOf("opencad2d.shx", "{\\T0.75;BBBB}");

            Assert.Equal(one + ((plain - one) * 0.75), tracked, 6);
        }
    }
}
