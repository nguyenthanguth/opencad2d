using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the second review of the command session, input, snaps and selection found: the Text Value of FILTER's Add
    /// Selected Object, which AutoCAD's own selection by filter (checked in AutoCAD 2021 with <c>ssget "X"</c>) matches as
    /// the text itself as well as a pattern.
    /// </summary>
    public sealed class CoreReviewR2V1Tests
    {
        private static DxfDBText TextOf(CadDocument document, string words, string layer = "0")
        {
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = words,
                Height = 2.5,
                Layer = layer,
            };
            document.Database.ModelSpace.AppendEntity(text);
            return text;
        }

        private static CadSelectionFilter Of(params CadFilterLine[] lines)
        {
            var filter = new CadSelectionFilter();

            foreach (CadFilterLine line in lines)
            {
                filter.Lines.Add(line);
            }

            return filter;
        }

        [Theory]
        [InlineData("ROOM #1")]
        [InlineData("A,B")]
        [InlineData("[X]")]
        [InlineData("E@1")]
        [InlineData("A*B")]
        [InlineData("~x")]
        [InlineData("what?")]
        public void ATextWithWildCardCharacters_PassesTheTextValueLineAddSelectedObjectBuildsForIt(string words)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "A.dxf");
            DxfDBText text = TextOf(document, words);
            CadFilterLine line = CadSelectionFilter
                .LinesOf(text)
                .Single(l => l.Property == CadFilterProperty.TextValue);

            Assert.True(line.Passes(text));
            Assert.Equal(new[] { text.Handle }, Of(line).Apply(document, new[] { text.Handle }).ToArray());
        }

        [Fact]
        public void ATextValueThatIsAPattern_StillTakesWhatThePatternMatches_AndNothingElse()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "A.dxf");
            DxfDBText literal = TextOf(document, "ROOM #1");
            DxfDBText digit = TextOf(document, "ROOM 51");
            DxfDBText other = TextOf(document, "ROOM X1");
            var line = new CadFilterLine(CadFilterProperty.TextValue, "ROOM #1");

            string[] all = { literal.Handle, digit.Handle, other.Handle };
            string[] passed = Of(line).Apply(document, all).ToArray();

            // AutoCAD 2021's ssget "X" '((1 . "ROOM #1")) takes the text itself and the one the # matches.
            Assert.Equal(2, passed.Length);
            Assert.Contains(literal.Handle, passed);
            Assert.Contains(digit.Handle, passed);
        }

        [Fact]
        public void ALayerNameWithWildCardCharacters_IsAPatternAsInAutoCad_SoTheRawNameTakesTheOtherLayer()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "A.dxf");
            DxfDBText hash = TextOf(document, "t", "FLOOR#2");
            DxfDBText digit = TextOf(document, "t", "FLOOR32");
            var line = new CadFilterLine(CadFilterProperty.Layer, "FLOOR#2");

            // AutoCAD 2021's ssget "X" '((8 . "FLOOR#2")) takes the objects on FLOOR32 and none on FLOOR#2: the line is a
            // pattern there, and its Add Selected Object writes the raw name, so the presenter does the same.
            Assert.Equal(
                new[] { digit.Handle },
                Of(line).Apply(document, new[] { hash.Handle, digit.Handle }).ToArray()
            );
        }

        [Fact]
        public void ATextValueIsCaseSensitive_AsAutoCadsSelectionByFilterIs()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "A.dxf");
            DxfDBText upper = TextOf(document, "ROOM 1");
            DxfDBText lower = TextOf(document, "room 2");

            // AutoCAD 2021's ssget "X": (1 . "room*") takes "room 2" only and (1 . "ROOM*") takes "ROOM 1" only.
            Assert.Equal(
                new[] { lower.Handle },
                Of(new CadFilterLine(CadFilterProperty.TextValue, "room*"))
                    .Apply(document, new[] { upper.Handle, lower.Handle })
                    .ToArray()
            );
            Assert.Equal(
                new[] { upper.Handle },
                Of(new CadFilterLine(CadFilterProperty.TextValue, "ROOM*"))
                    .Apply(document, new[] { upper.Handle, lower.Handle })
                    .ToArray()
            );
            Assert.False(new CadFilterLine(CadFilterProperty.TextValue, "Room 1").Passes(upper));
        }

        [Theory]
        [InlineData("ROOM 1 ")]
        [InlineData(" ROOM 3")]
        [InlineData("ROOM 1  ")]
        public void ATextWithSpacesAtItsEnds_KeepsThemInTheLineAddSelectedObjectBuilds_AndPassesItself(string words)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "A.dxf");
            DxfDBText text = TextOf(document, words);
            CadFilterLine line = CadSelectionFilter
                .LinesOf(text)
                .Single(l => l.Property == CadFilterProperty.TextValue);

            Assert.Equal(words, line.Value);
            Assert.True(line.Passes(text));

            // The list is kept in filter.nfl and read again with the spaces.
            CadSelectionFilter filter = Of(line);
            filter.SaveAs("Spaces");
            var again = new CadSelectionFilter();
            Assert.Null(again.LoadNfl(filter.ToNfl()));
            Assert.True(again.Restore("Spaces"));
            Assert.Equal(words, again.Lines.Single().Value);
        }

        [Fact]
        public void ATextValueOfSpacesOnly_IsStillRefusedAsInvalidName()
        {
            Assert.Throws<ArgumentException>(() => new CadFilterLine(CadFilterProperty.TextValue, "   "));
            Assert.Equal("WALLS", new CadFilterLine(CadFilterProperty.Layer, " WALLS ").Value);
        }

        private static string Count(CadCommandSession session, string filter) =>
            LispEntityTests.Value(session, "(if (setq s (ssget \"X\" '(" + filter + "))) (sslength s) 0)");

        [Fact]
        public void SsgetTakesATextValueAsWrittenAndAsAPattern_CaseSensitive_AsAutoCad2021Does()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "A.dxf");

            foreach (
                string words in new[] { "ROOM #1", "ROOM 51", "ROOM X1", "room 2", "ROOM 1 ", "A,B", "A", "plain" }
            )
            {
                TextOf(document, words);
            }

            CadCommandSession session = Session(document);

            // AutoCAD 2021 (accoreconsole, ssget "X" over texts like these): the words as written and the pattern.
            Assert.Equal("2", Count(session, "(1 . \"ROOM #1\")")); // ROOM #1 itself and ROOM 51
            Assert.Equal("2", Count(session, "(1 . \"A,B\")")); // A,B itself and A: a comma is an alternative
            Assert.Equal("1", Count(session, "(1 . \"room*\")")); // the pattern is case-sensitive
            Assert.Equal("4", Count(session, "(1 . \"ROOM*\")"));
            Assert.Equal("1", Count(session, "(1 . \"ROOM 1 \")")); // trailing space kept
            Assert.Equal("0", Count(session, "(1 . \"room #1\")"));
        }
    }
}
