using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Stacks with a half that is empty or spaces alone, as the superscript and subscript buttons make them
    /// (<c>\Ssup^ ;</c>, <c>\S^ sub;</c>), against AutoCAD 2021 (accoreconsole, each exploded, 2026-12-28): words 2 high in
    /// arial.ttf, the MTEXT 40 wide at (0, 0).
    /// </summary>
    public sealed class MTextStackEmptyHalfAcadTests
    {
        private static (CadDocument Document, DxfMText Mtext) Made(string contents, DxfAttachmentPoint attachment)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 2.0,
                Width = 40.0,
                Attachment = attachment,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            return (document, (DxfMText)document.FindEntity(mtext.Handle));
        }

        // "x y [words]" of each TEXT and "L x0 y0 x1 y1" of each LINE EXPLODE makes.
        private static string[] Exploded(string contents, DxfAttachmentPoint attachment = DxfAttachmentPoint.TopLeft)
        {
            (CadDocument document, DxfMText mtext) = Made(contents, attachment);
            Run(Session(document), "EXPLODE", new[] { mtext.Handle }, Enter);
            return All<DxfDBText>(document.ModelSpace)
                .Select(t => FormattableString.Invariant($"{t.Position.X:0.00} {t.Position.Y:0.00} [{t.TextString}]"))
                .Concat(
                    All<DxfLine>(document.ModelSpace)
                        .Select(l =>
                            FormattableString.Invariant(
                                $"L {l.StartPoint.X:0.00} {l.StartPoint.Y:0.00} {l.EndPoint.X:0.00} {l.EndPoint.Y:0.00}"
                            )
                        )
                )
                .ToArray();
        }

        private static void Same(string[] expected, string[] found)
        {
            string all = string.Join(" | ", found);
            Assert.True(expected.Length == found.Length, all);
            var left = found.ToList();

            foreach (string one in expected)
            {
                int at = left.FindIndex(f => Close(one, f));
                Assert.True(at >= 0, "no " + one + " in " + all);
                left.RemoveAt(at);
            }
        }

        // The words equal, the numbers within 0.025 (AutoCAD's were written to two places; " sub" measures 0.02 wider here).
        private static bool Close(string a, string b)
        {
            int ai = a.IndexOf('['),
                bi = b.IndexOf('[');

            if ((ai < 0) != (bi < 0) || (ai >= 0 && a.Substring(ai) != b.Substring(bi)))
            {
                return false;
            }

            string[] p = (ai < 0 ? a.Substring(2) : a.Substring(0, ai)).Trim().Split(' ');
            string[] q = (bi < 0 ? b.Substring(2) : b.Substring(0, bi)).Trim().Split(' ');
            return p.Length == q.Length
                && p.Zip(q, (x, y) =>
                        System.Math.Abs(
                            double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)
                                - double.Parse(y, System.Globalization.CultureInfo.InvariantCulture)
                        ) <= 0.025
                    )
                    .All(same => same);
        }

        [Fact]
        public void ALowerHalfOfASpaceHasNoHeight()
        {
            Same(
                new[] { "-0.10 -2.70 [a ]", "2.14 -2.04 [sup]", "2.23 -2.70 [ ]", "6.67 -2.70 [ b]" },
                Exploded(@"a \Ssup^ ; b")
            );
        }

        [Fact]
        public void AnEmptyUpperHalfIsATextWhereItWouldStand()
        {
            Same(
                new[] { "-0.10 -2.70 [a ]", "2.23 0.00 []", "2.14 -2.70 [sub]", "6.67 -2.70 [ b]" },
                Exploded(@"a \S^sub; b")
            );
        }

        [Fact]
        public void AHalfThatStartsWithASpaceStartsAtThePen()
        {
            Same(
                new[] { "-0.10 -2.70 [a ]", "2.23 0.00 []", "2.23 -2.70 [ sub]", "7.51 -2.70 [ b]" },
                Exploded(@"a \S^ sub; b")
            );
        }

        [Fact]
        public void ASpaceAloneIsAsWideAsItsAdvanceLessTheStackGap()
        {
            // The lower half centred under "sup" (4.31 of ink): at 2.23 + (4.31 - 0.65) / 2.
            Same(
                new[]
                {
                    "-0.10 -2.70 [a ]",
                    "2.14 -2.04 [sup]",
                    "4.06 -2.70 [ ]",
                    "6.67 -2.70 [ b]",
                    "L 2.23 -2.37 6.54 -2.37",
                },
                Exploded(@"a \Ssup/ ; b")
            );
            // Two spaces under "1" in a tolerance: the B after them stands their advance further.
            Same(
                new[] { "-0.10 -2.68 [a ]", "1.92 -2.01 [1]", "2.23 -2.68 [  ]", "3.78 -2.68 [ b]" },
                Exploded(@"a \S1^  ; b")
            );
        }

        [Fact]
        public void ADiagonalStackWithASpaceUnderItStandsOnTheBaselineOfTheUpperHalf()
        {
            Same(
                new[]
                {
                    "-0.10 -2.04 [a ]",
                    "2.14 -2.04 [sup]",
                    "7.20 -2.04 [ ]",
                    "7.98 -2.04 [ b]",
                    "L 5.72 -3.68 8.02 -0.40",
                },
                Exploded(@"a \Ssup# ; b")
            );
        }

        [Fact]
        public void ALineAfterSuchAStackAndASmallOneKeepTheirPlaces()
        {
            Same(
                new[]
                {
                    "-0.11 -2.00 [cc]",
                    "-0.10 -6.04 [a ]",
                    "2.14 -5.37 [sup]",
                    "2.23 -6.04 [ ]",
                    "6.67 -6.04 [ b]",
                    "-0.10 -8.70 [dd]",
                    "-0.10 -12.04 [ee]",
                },
                Exploded(@"cc\Pa \Ssup^ ; b\Pdd\Pee")
            );
            // In letters 0.7 high the stack no longer raises the line: the baseline stays at -2.
            Same(
                new[]
                {
                    "-0.10 -2.00 [a]",
                    "1.39 -1.53 [sup]",
                    "1.45 -2.00 [ ]",
                    "4.56 -2.00 [ b]",
                    "-0.10 -5.33 [dd]",
                },
                Exploded(@"a{\H0.7x;\Ssup^ ;} b\Pdd")
            );
        }

        [Fact]
        public void TheSizeOfTheMTextIsAutoCadsOne()
        {
            (CadDocument document, DxfMText mtext) = Made(@"a \Ssup^ ; b", DxfAttachmentPoint.TopLeft);
            var layout = document.LayoutOf(mtext);

            Assert.InRange(layout.ActualWidth, 8.875, 8.895);
            Assert.Equal(2.738, layout.ActualHeight, 2);
        }

        [Fact]
        public void BothHalvesEmptyAreTextsToo()
        {
            (CadDocument document, DxfMText mtext) = Made(@"a \S^; b", DxfAttachmentPoint.TopLeft);
            Run(Session(document), "EXPLODE", new[] { mtext.Handle }, Enter);

            Assert.Equal(2, All<DxfDBText>(document.ModelSpace).Count(t => t.TextString.Length == 0));
        }

        [Fact]
        public void TxtExpTakesAnMTextWithAnEmptyHalf()
        {
            (CadDocument document, DxfMText mtext) = Made(@"a \S^sub; b", DxfAttachmentPoint.TopLeft);
            CadCommandSession session = Session(document);
            Run(session, "TXTEXP", new[] { mtext.Handle }, Enter);

            Assert.Contains("1 text object(s) have been exploded to lines.", session.History);
            Assert.Empty(All<DxfDBText>(document.ModelSpace));
            Assert.Empty(All<DxfMText>(document.ModelSpace));
        }

        [Fact]
        public void ExplodingKeepsTheEmptyTextsThroughUndoAndRedo()
        {
            (CadDocument document, DxfMText mtext) = Made(@"a \S^sub; b", DxfAttachmentPoint.TopLeft);
            CadCommandSession session = Session(document);
            Run(session, "EXPLODE", new[] { mtext.Handle }, Enter);
            int texts = All<DxfDBText>(document.ModelSpace).Count;
            Run(session, "U");
            Assert.Single(All<DxfMText>(document.ModelSpace));
            Run(session, "REDO");

            Assert.Equal(texts, All<DxfDBText>(document.ModelSpace).Count);
        }
    }
}
