using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What 150 random MTEXTs told apart from AutoCAD 2021 (accoreconsole, each exploded, 2026-12-28): EXPLODE neither
    /// spreads a justified line nor spaces a distributed one's letters; a line of spaces alone is no TEXT. A paragraph break
    /// at the very end makes no column of its own, as ours already did.
    /// </summary>
    public sealed class MTextAcadColumnAndExplodeTests
    {
        private const string Words = "AB CD EF GH IJ KL MN OP QR ST UV WX AB CD EF GH IJ KL";

        private static (CadDocument Document, DxfMText Mtext) Made(string contents, double width, double height = 2.0)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = height,
                Width = width,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            return (document, (DxfMText)document.FindEntity(mtext.Handle));
        }

        private static string[] Exploded(
            string contents,
            double width,
            DxfAttachmentPoint attachment = DxfAttachmentPoint.TopLeft
        )
        {
            (CadDocument document, DxfMText mtext) = Made(contents, width);
            mtext.Attachment = attachment;
            Run(Session(document), "EXPLODE", new[] { mtext.Handle }, Enter);
            return All<DxfDBText>(document.ModelSpace)
                .Select(t => FormattableString.Invariant($"{t.Position.X:0.###},{t.Position.Y:0.###} [{t.TextString}]"))
                .ToArray();
        }

        // AutoCAD 2021: "\pxqj;" 40 wide explodes into a TEXT a line at the line's start, its words a space apart.
        [Theory]
        [InlineData("")]
        [InlineData("i1,l4,r3,")]
        [InlineData("r3,")]
        public void AJustifiedLineExplodesAsOneTextNotSpread(string indents)
        {
            string[] plain = Exploded(@"\pxql," + indents.TrimEnd(',') + ";" + Words, 40.0);
            string[] justified = Exploded(@"\px" + indents + "qj;" + Words, 40.0);

            Assert.True(plain.Length > 1, string.Join(" | ", plain));
            Assert.Equal(plain, justified);
        }

        // AutoCAD 2021: under a top right attachment \pxqj; explodes into right aligned TEXTs, x -35.37 and -25.62 for lines
        // 35.19 and 25.52 wide in a width of 40 about the location at nought.
        [Fact]
        public void AJustifiedLineExplodesAsTheAttachmentSetsIt()
        {
            string[] right = Exploded(@"\pxqr;" + Words, 40.0, DxfAttachmentPoint.TopRight);
            string[] justified = Exploded(@"\pxqj;" + Words, 40.0, DxfAttachmentPoint.TopRight);

            Assert.Equal(right, justified);
        }

        // AutoCAD 2021: a distributed line is one TEXT in the middle between its start and the right edge: 40 wide with
        // \pxr3,qd; both lines of the check stood about 17 = (0 + 34) / 2, with \pxl4,qd; about 24 = (8 + 40) / 2.
        [Theory]
        [InlineData("")]
        [InlineData("l4,")]
        [InlineData("r3,")]
        public void ADistributedLineExplodesAsOneTextInTheMiddle(string indents)
        {
            string[] centred = Exploded(@"\px" + indents + "qc;" + Words, 40.0);
            string[] distributed = Exploded(@"\px" + indents + "qd;" + Words, 40.0);

            Assert.True(centred.Length > 1, string.Join(" | ", centred));
            Assert.Equal(centred, distributed);
        }

        // AutoCAD 2021: "iiiiiiiiiii \P \P aa" under indents explodes into no TEXT for the line of the one space.
        [Fact]
        public void ALineOfSpacesAloneExplodesIntoNoText()
        {
            string[] texts = Exploded(@"\pxi6,l2,r3;iiiiiiiiiii \P \P aa", 20.0);

            Assert.Equal(2, texts.Length);
        }

        // AutoCAD 2021: "a\Pa\P" in columns that hold a line each is two columns, "a\Pa\Pa\Pa\P\P" five.
        [Theory]
        [InlineData(@"AB\PAB\P", 2)]
        [InlineData(@"AB\PAB\PAB\PAB\P\P", 5)]
        public void ABreakAtTheVeryEndMakesNoColumn(string contents, int columns)
        {
            (CadDocument document, DxfMText mtext) = Made(contents, 40.0, 10.0);
            mtext.Height = 12.0;
            mtext.SetDynamicColumns(40.0, 8.0, true);

            CadMTextLayout layout = CadMTextEdit.LayoutOf(mtext);

            Assert.Equal(columns, layout.ColumnCount);
        }
    }
}
