using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A radius or diameter dimension with its words at their default place past a leader of 12 (group 70 of 36, group 40 of 12: as other
    /// writers record one, where AutoCAD 2021 writes a leader of nought) drawn again with no edit. The words stand where
    /// AutoCAD 2021 lays them out, whatever block they stood in before and however many times it is drawn: a circle of radius
    /// 30 at (400, 50) picked at (440, 70) at DIMSCALE 50 (the style Annotative of acad.dwt at 1:50) has its words at y 71.466
    /// after a MOVE of 10 and one back, x 482.901 in AutoCAD's font (annotative at 1:100, words 18 high: 538.970, 79.516), the
    /// same as the dimension of a leader of nought is laid out by (a diameter: y 71.466, x 483.491, the same after a move). Read back from the block, the layout's own offset past the
    /// bend was added to them at every redraw (+34.62 mm along the line each time, in both pictures).
    /// </summary>
    public class AnnotativeRadialRedrawTests
    {
        private static CadDocument Plain()
        {
            CadDocument document = Blank();
            var style = new DxfDimStyleTableRecord { Name = "Scaled50", Dimscale = 50.0 };
            document.Database.DimStyleTable.Add(style);
            document.Database.Dimstyle = "Scaled50";
            document.Database.SetDimstyleData(style);
            return document;
        }

        private static DxfDimension Drawing(CadDocument document, bool annotative, bool diameter, double leader = 12.0)
        {
            var circle = new DxfCircle(new GeoPoint3(400, 50, 0), GeoVector3.ZAxis, 30.0);
            document.Database.ModelSpace.AppendEntity(circle);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, diameter ? "DIMDIAMETER" : "DIMRADIUS", new[] { circle.Handle }, P(440, 70));
            Assert.False(session.IsRunning);
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));

            document.ApplyEdit("default place", null, s =>
            {
                var d = (DxfDimension)s.Document.FindEntity(dimension.Handle);
                d.UsingDefaultTextPosition = true;

                if (d is DxfRadialDimension radial)
                {
                    radial.LeaderLength = leader;
                }
                else
                {
                    ((DxfDiametricDimension)d).LeaderLength = leader;
                }

                if (annotative)
                {
                    var second = (DxfAnnotationScale)
                        document
                            .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                            .GetContext("1:100");
                    CadCommands.AddDimensionScale(document.Database, d, second);
                }
            });

            return dimension;
        }

        private static GeoPoint3 WordsIn(DxfBlockTableRecord block) =>
            block.OfType<DxfMText>().First(t => !t.IsErased).Location;

        private static void AssertAt(GeoPoint3 expected, GeoPoint3 actual, string when)
        {
            Assert.True(
                Math.Abs(actual.X - expected.X) < 0.001 && Math.Abs(actual.Y - expected.Y) < 0.001,
                when + ": (" + actual.X + ", " + actual.Y + ") against (" + expected.X + ", " + expected.Y + ")"
            );
        }

        /// <summary>The words of the same dimension with a leader of nought, which the redraw lays out afresh as for a point on the rim.</summary>
        private static void WordsOfLeaderNought(
            bool annotative,
            bool diameter,
            out GeoPoint3 first,
            out GeoPoint3 second
        )
        {
            CadDocument document = annotative ? AnnotativeDimensionTests.Scaled() : Plain();
            DxfDimension dimension = Drawing(document, annotative, diameter, 0.0);
            Assert.True(CadCommands.Redraw(dimension, document.Database));
            first = WordsIn(dimension.DimBlock);
            second = annotative
                ? WordsIn(
                    document.Database.BlockTable.Single(b =>
                        b.Name.StartsWith("*D", StringComparison.Ordinal) && b.Name != dimension.DimBlock.Name
                    )
                )
                : first;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_radius_or_diameter_with_a_leader_stands_where_AutoCAD_puts_its_words_however_often_it_is_drawn(
            bool diameter
        )
        {
            CadDocument document = Plain();
            DxfDimension dimension = Drawing(document, false, diameter);
            WordsOfLeaderNought(false, diameter, out GeoPoint3 expected, out _);
            Assert.Equal(71.466, expected.Y, 3);

            for (int i = 0; i < 4; i++)
            {
                Assert.True(CadCommands.Redraw(dimension, document.Database));
                AssertAt(expected, WordsIn(dimension.DimBlock), "redraw " + i);
                AssertAt(expected, dimension.TextPosition, "group 11 after redraw " + i);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void An_annotative_radius_or_diameter_with_a_leader_stands_where_AutoCAD_puts_its_words_at_each_scale_however_often_it_is_drawn(
            bool diameter
        )
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfDimension dimension = Drawing(document, true, diameter);
            WordsOfLeaderNought(true, diameter, out GeoPoint3 expected, out GeoPoint3 expectedSecond);
            Assert.Equal(71.466, expected.Y, 3);
            Assert.Equal(79.516, expectedSecond.Y, 3);

            for (int i = 0; i < 4; i++)
            {
                Assert.True(CadCommands.Redraw(dimension, document.Database));
                DxfBlockTableRecord second = document.Database.BlockTable.Single(b =>
                    b.Name.StartsWith("*D", StringComparison.Ordinal) && b.Name != dimension.DimBlock.Name
                );
                AssertAt(expected, WordsIn(dimension.DimBlock), "1:50 after redraw " + i);
                AssertAt(expectedSecond, WordsIn(second), "1:100 after redraw " + i);
                AssertAt(expected, dimension.TextPosition, "group 11 after redraw " + i);
            }
        }

        /// <summary>The numbers of a description to nine places: the text the drawing is written out in keeps fifteen digits.</summary>
        private static List<string> Rounded(List<string> lines) =>
            lines
                .Select(l =>
                    Regex.Replace(l, @"-?\d+\.\d+(E[-+]?\d+)?", m =>
                        Math.Round(double.Parse(m.Value, CultureInfo.InvariantCulture), 9)
                            .ToString("R", CultureInfo.InvariantCulture)
                    )
                )
                .ToList();

        /// <summary>The list of model space as it stands, and as a regeneration of the drawing written out and read again gives it.</summary>
        private static void AssertDisplayAsRegen(CadDocument document, string step)
        {
            CadDocument whole = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "pcm3.dxf");
            whole.Regen();
            List<string> want = Rounded(DisplayPatchTests.Describe(whole.GetDisplay(whole.ModelSpace)));
            List<string> have = Rounded(DisplayPatchTests.Describe(document.GetDisplay(document.ModelSpace)));
            Assert.Equal(want.Count, have.Count);

            for (int i = 0; i < want.Count; i++)
            {
                if (!string.Equals(want[i], have[i], StringComparison.Ordinal))
                {
                    Assert.Fail(step + ": item " + i + "\n  as it stands " + have[i] + "\n  regen        " + want[i]);
                }
            }
        }

        [Fact]
        public void A_redraw_of_a_radius_with_a_leader_undoes_and_redoes_to_the_text_and_display_it_had()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfDimension dimension = Drawing(document, true, false);
            string before = document.Database.ToText();
            AssertDisplayAsRegen(document, "drawn");
            document.ApplyEdit("redraw", null, s => Assert.True(CadCommands.Redraw(dimension, s.Document.Database)));
            string after = document.Database.ToText();
            Assert.NotEqual(before, after);
            AssertDisplayAsRegen(document, "redrawn");

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            AssertDisplayAsRegen(document, "undone");
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
            AssertDisplayAsRegen(document, "redone");

            document.ApplyEdit("redraw", null, s => Assert.True(CadCommands.Redraw(dimension, s.Document.Database)));
            Assert.Equal(after, document.Database.ToText());
            AssertDisplayAsRegen(document, "redrawn again");
        }
    }
}
