using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// NCOPY of a text or an attribute out of a mirrored reference, as AutoCAD 2021's console copied it: it reads backwards, as it
    /// stands there, turned by a half turn and upside down.
    /// </summary>
    public sealed class NCopyMirroredTextTests
    {
        private static System.Collections.Generic.IEnumerable<DisplayText2> Shown(CadDocument document) =>
            document.GetDisplay(document.CurrentSpace).Items.OfType<DisplayText2>();

        // The TEXT of a block inserted at (100, 0) with X -1, held left and by its middle: AutoCAD 2021's copy, moved by
        // (0, 300), has its first point at (90, 300) and at (90.2882, 309.541), its point at (80, 312), rotation 180, group 71 4.
        [Theory]
        [InlineData(90.0, 0.0, "Left", 90.0, 300.0)]
        [InlineData(89.0, 10.0, "Middle", 90.2882, 309.541)]
        public void ATextOutOfAMirroredReference_ReadsBackwardsAsItStands(
            double x,
            double y,
            string words,
            double atX,
            double atY
        )
        {
            CadDocument document = Blank();
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            document.Database.FontSearchPath = fonts;
            document.Fonts = new CadFonts(new[] { fonts }, null, null);
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "A", FileName = "arial.ttf" });
            var session = new CadCommandSession(document) { PickAperture = 2.0 };
            foreach (
                string entity in new[]
                {
                    "'((0 . \"BLOCK\") (2 . \"B1\") (70 . 2) (10 0.0 0.0 0.0))",
                    "'((0 . \"TEXT\") (1 . \"Left\") (7 . \"A\") (40 . 5.0) (10 10.0 0.0 0.0))",
                    "'((0 . \"TEXT\") (1 . \"Middle\") (7 . \"A\") (40 . 5.0) (10 10.0 10.0 0.0) (72 . 4) (11 20.0 12.0 0.0))",
                    "'((0 . \"ENDBLK\"))",
                    "'((0 . \"INSERT\") (2 . \"B1\") (10 100.0 0.0 0.0) (41 . -1.0) (42 . 1.0) (43 . 1.0))",
                }
            )
            {
                session.Feed("!(entmake " + entity + ")");
            }

            Run(session, "NCOPY", P(x, y), Enter, "0,0", "0,300");

            DxfDBText copy = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            Assert.Equal(words, copy.TextString);
            Assert.Equal(atX, copy.Position.X, 0.002);
            Assert.Equal(atY, copy.Position.Y, 0.002);
            Assert.Equal(Math.PI, copy.Rotation, 6);
            Assert.True(copy.IsMirroredInY);
            Assert.False(copy.IsMirroredInX);
            Assert.Equal(1.0, copy.Normal.Z, 6);
            if (words == "Middle")
            {
                Assert.Equal(80.0, copy.AlignmentPoint.X, 6);
                Assert.Equal(312.0, copy.AlignmentPoint.Y, 6);
            }
        }

        // Aligned and Fit words run from the image of their first point to that of their second, as AutoCAD 2021's copy has
        // them: from (90, 310) to (60, 310) out of a block mirrored in X, from (110, 290) to (140, 290) mirrored in Y.
        [Theory]
        [InlineData(3, -1.0, 1.0, 75.0, 14.95, 90.0, 10.0, 60.0)]
        [InlineData(5, -1.0, 1.0, 75.0, 12.4, 90.0, 10.0, 60.0)]
        [InlineData(5, 1.0, -1.0, 125.0, -12.4, 110.0, -10.0, 140.0)]
        public void SpannedWordsOutOfAMirroredReference_KeepTheirFirstPoint(
            int mode,
            double sx,
            double sy,
            double pickX,
            double pickY,
            double atX,
            double atY,
            double endX
        )
        {
            CadDocument document = Blank();
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            document.Database.FontSearchPath = fonts;
            document.Fonts = new CadFonts(new[] { fonts }, null, null);
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "A", FileName = "arial.ttf" });
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            foreach (
                string entity in new[]
                {
                    "'((0 . \"BLOCK\") (2 . \"B1\") (70 . 2) (10 0.0 0.0 0.0))",
                    "'((0 . \"TEXT\") (1 . \"HHH\") (7 . \"A\") (40 . 5.0) (10 10.0 10.0 0.0) (11 40.0 10.0 0.0) (72 . "
                        + mode
                        + "))",
                    "'((0 . \"ENDBLK\"))",
                    "'((0 . \"INSERT\") (2 . \"B1\") (10 100.0 0.0 0.0) (41 . "
                        + sx.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                        + ") (42 . "
                        + sy.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                        + ") (43 . 1.0))",
                }
            )
            {
                session.Feed("!(entmake " + entity + ")");
            }

            Run(session, "NCOPY", P(pickX, pickY), Enter, "0,0", "0,300");

            DxfDBText copy = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            Assert.Equal(atX, copy.Position.X, 6);
            Assert.Equal(atY + 300.0, copy.Position.Y, 6);
            Assert.Equal(endX, copy.AlignmentPoint.X, 6);
            Assert.Equal(atY + 300.0, copy.AlignmentPoint.Y, 6);
        }

        [Fact]
        public void AnAttributeOutOfAMirroredReference_KeepsItsLook()
        {
            CadDocument document = Blank();
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            document.Database.FontSearchPath = fonts;
            document.Fonts = new CadFonts(new[] { fonts }, null, null);
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "A", FileName = "arial.ttf" });
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            foreach (
                string entity in new[]
                {
                    "'((0 . \"BLOCK\") (2 . \"IN\") (70 . 2) (10 0.0 0.0 0.0))",
                    "'((0 . \"ATTDEF\") (1 . \"v\") (2 . \"T1\") (3 . \"p\") (70 . 0) (7 . \"A\") (40 . 5.0) (10 10.0 60.0 0.0))",
                    "'((0 . \"ENDBLK\"))",
                    "'((0 . \"BLOCK\") (2 . \"B1\") (70 . 2) (10 0.0 0.0 0.0))",
                    "'((0 . \"INSERT\") (2 . \"IN\") (10 0.0 0.0 0.0) (66 . 1))",
                    "'((0 . \"ATTRIB\") (1 . \"a1\") (2 . \"T1\") (70 . 0) (7 . \"A\") (40 . 5.0) (10 10.0 60.0 0.0))",
                    "'((0 . \"SEQEND\"))",
                    "'((0 . \"ENDBLK\"))",
                    "'((0 . \"INSERT\") (2 . \"B1\") (10 100.0 0.0 0.0) (41 . -1.0) (42 . 1.0) (43 . 1.0))",
                }
            )
            {
                session.Feed("!(entmake " + entity + ")");
            }

            DisplayText2 there = Shown(document).Single(t => t.Text == "a1");
            Run(session, "NCOPY", P(90, 60), Enter, "0,0", "0,300");

            DxfAttributeDefinition copy = document.Database.ModelSpace.OfType<DxfAttributeDefinition>().Single();
            Assert.Equal(90.0, copy.Position.X, 6);
            Assert.Equal(360.0, copy.Position.Y, 6);
            Assert.True(copy.IsMirroredInY);
            Assert.Equal(Math.PI, copy.Rotation, 6);
            Assert.Equal(1.0, copy.Normal.Z, 6);
            DisplayText2 here = Shown(document).Single(t => t.Handle == copy.Handle);
            Assert.True(
                there.X == here.X
                    && there.Y + 300.0 == here.Y
                    && there.Rotation == here.Rotation
                    && there.IsBackward == here.IsBackward,
                there.X
                    + " "
                    + there.Y
                    + " "
                    + there.Rotation
                    + " "
                    + there.IsBackward
                    + " / "
                    + here.X
                    + " "
                    + here.Y
                    + " "
                    + here.Rotation
                    + " "
                    + here.IsBackward
            );

            Assert.True(document.Undo());
            Assert.Empty(document.Database.ModelSpace.OfType<DxfAttributeDefinition>());
            Assert.True(document.Redo());
            DxfAttributeDefinition again = document.Database.ModelSpace.OfType<DxfAttributeDefinition>().Single();
            Assert.True(again.IsMirroredInY);
            Assert.Equal(360.0, again.Position.Y, 6);

            string save = Environment.GetEnvironmentVariable("T1_SAVE");
            if (save != null)
            {
                session.Feed(
                    "!(entmake (list (cons 0 \"TEXT\") (cons 1 \"AVATAR\") (cons 7 \"A\") (cons 40 10.0) (list 10 0.0 0.0 0.0)))"
                );
                session.Feed("!(command \"_.JUSTIFYTEXT\" (entlast) \"\" \"Fit\")");
                DxfDBText justified = document
                    .Database.ModelSpace.OfType<DxfDBText>()
                    .Single(t => t.TextString == "AVATAR");
                Assert.Equal(DxfTextHorizontalMode.TextFit, justified.HorizontalMode);
                foreach ((string name, string version) in new[] { ("a10", "AC1024"), ("a18", "AC1032") })
                {
                    document.SaveAs(System.IO.Path.Combine(save, name + ".dxf"), version, null);
                    document.SaveAs(System.IO.Path.Combine(save, name + ".dwg"), version, null);
                }
            }
        }
    }
}
