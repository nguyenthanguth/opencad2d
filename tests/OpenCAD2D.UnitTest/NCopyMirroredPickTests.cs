using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A pick inside a mirrored reference takes a justified text anywhere along the words as they are drawn.</summary>
    public sealed class NCopyMirroredPickTests
    {
        // A block holding words justified at (10, 0), inserted at (100, 0) with X -1: drawn from x = 90 to the right. Arial is
        // measured; Standard's txt.shx is not to be found here, so its words are drawn by their nominal size alone.
        [Theory]
        [InlineData("A")]
        [InlineData("Standard")]
        public void EveryPointAlongRightJustifiedWordsTakesThem(string style)
        {
            CadDocument document = Blank();
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            document.Database.FontSearchPath = fonts;
            document.Fonts = new CadFonts(new[] { fonts }, null, null);
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "A", FileName = "arial.ttf" });
            var session = new CadCommandSession(document);

            foreach (
                string entity in new[]
                {
                    "'((0 . \"BLOCK\") (2 . \"B1\") (70 . 2) (10 0.0 0.0 0.0))",
                    "'((0 . \"TEXT\") (1 . \"Right\") (7 . \""
                        + style
                        + "\") (40 . 5.0) (10 -5.13 0.0 0.0) (72 . 2) (11 10.0 0.0 0.0))",
                    "'((0 . \"ENDBLK\"))",
                    "'((0 . \"INSERT\") (2 . \"B1\") (10 100.0 0.0 0.0) (41 . -1.0) (42 . 1.0) (43 . 1.0))",
                }
            )
            {
                session.Feed("!(entmake " + entity + ")");
            }

            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();

            foreach (double x in new[] { 90.5, 92.5, 97.5, 102.5, 104.5 })
            {
                Assert.True(
                    document.FindNestedObject(insert, new GeoPoint2(x, 2.5), 0.3)?.Entity is DxfDBText,
                    "Not taken at x = " + x
                );
            }

            // And the copy NCOPY makes stands where the words are seen.
            Run(Session(document), "NCOPY", P(97.5, 2.5), Enter, "0,0", "0,300");
            DisplayBox copy = document
                .GetDisplay(document.CurrentSpace)
                .Items.OfType<DisplayText2>()
                .Single(i => i.Bounds.MinY > 200)
                .Bounds;
            Assert.Equal(90.0, copy.MinX, 0.01);
            Assert.Equal(105.0, copy.MaxX, 0.01);

            // Nothing on the other side of the point the words are held at.
            Assert.Null(document.FindNestedObject(insert, new GeoPoint2(80, 2.5), 0.3));
        }
    }
}
