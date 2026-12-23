using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The sub-units of dimensions, which AutoCAD 2021 lists with -DIMSTYLE STatus and has as no variable, and the stack of
    /// DIMTALN (<c>~.</c>), which puts the decimal points of its halves one over the other.
    /// </summary>
    public class DimSubUnitAppTests
    {
        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        [Theory]
        [InlineData("DIMMZF")]
        [InlineData("DIMMZS")]
        [InlineData("DIMALTMZF")]
        [InlineData("DIMALTMZS")]
        [InlineData("DIMTALN")]
        public void TheSubUnitsAndDimtaln_AreNoVariable_AsAutoCadHasNone(string name)
        {
            CadCommandSession session = Session(Metric());

            Assert.DoesNotContain(session.Registry.Variables, v => v.Name == name);
        }

        [Fact]
        public void Status_ListsTheSubUnitsAsAutoCadDoes_AndNoDimtaln()
        {
            CadCommandSession session = Run(Session(Metric()), "-DIMSTYLE", "STatus");

            Assert.Contains("DIMMZF      100.0000             Sub-zero factor for metric dimensions", session.History);
            Assert.Contains(session.History, l => l.StartsWith("DIMALTMZS", System.StringComparison.Ordinal));
            Assert.DoesNotContain(session.History, l => l.StartsWith("DIMTALN", System.StringComparison.Ordinal));
        }

        [Fact]
        public void AStackOfDimtaln_IsExplodedAsTwoHalvesWithTheirPointsOneOverTheOther()
        {
            CadDocument document = Metric();
            var mtext = new DxfMText
            {
                Contents = "\\S11.5~.2.5;",
                TextHeight = 2.5,
                Attachment = DxfAttachmentPoint.TopLeft,
                Location = new GeoPoint3(0, 0, 0),
            };
            document.Database.ModelSpace.AppendEntity(mtext);

            Run(Session(document), "EXPLODE", new[] { mtext.Handle }, Enter);

            DxfDBText[] pieces = All<DxfDBText>(document.ModelSpace).ToArray();
            Assert.Equal(new[] { "11.5", "2.5" }, pieces.Select(p => p.TextString));
            Assert.True(pieces[0].Position.Y > pieces[1].Position.Y);

            // The lower half has a digit fewer before its point, and stands a digit further right.
            Assert.True(pieces[1].Position.X > pieces[0].Position.X + 0.5);
        }

        [Fact]
        public void AStackOfDimtaln_LeavesTheMoveOfAHalfOutOfTheTextsWidth()
        {
            static double Width(string contents)
            {
                var db = new DxfDatabase("AC1032");
                db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
                var mtext = new DxfMText
                {
                    Contents = contents,
                    TextHeight = 2.5,
                    Location = new GeoPoint3(0, 0, 0),
                };
                db.ModelSpace.AppendEntity(mtext);
                CadDocument document = CadDocument.From(db);
                document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
                return document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle)).ActualWidth;
            }

            // 111.1 over 7.77: the lower half moves two digits right, and the stack is still as wide as its wider half.
            double half = Width("111.1");

            Assert.Equal(half, Width("\\S111.1~.7.77;"), 1);
        }

        [Fact]
        public void AStackOfDimtaln_BreaksTheLinesAsAToleranceStackDoes()
        {
            static (double Width, double Height) Laid(string contents, double width, bool columns)
            {
                var db = new DxfDatabase("AC1032");
                db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
                var mtext = new DxfMText
                {
                    Contents = contents,
                    TextHeight = 2.5,
                    Width = width,
                    Location = new GeoPoint3(0, 0, 0),
                };

                if (columns)
                {
                    mtext.ColumnType = DxfColumnType.StaticColumns;
                    mtext.ColumnCount = 2;
                    mtext.ColumnWidth = width;
                    mtext.ColumnGutterWidth = 1;
                }

                db.ModelSpace.AppendEntity(mtext);
                CadDocument document = CadDocument.From(db);
                document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
                CadMTextLayout layout = document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle));
                return (Math.Round(layout.ActualWidth, 2), Math.Round(layout.ActualHeight, 1));
            }

            const string Words = "AA BB \\S111.1~.1.111; CC DD \\S2~.111.1; EE";

            for (double width = 4; width <= 90; width += 0.25)
            {
                foreach (bool columns in new[] { false, true })
                {
                    var a = Laid(Words.Replace("~.", "^"), width, columns);
                    var b = Laid(Words, width, columns);
                    Assert.Equal((width, columns, a.Width, a.Height), (width, columns, b.Width, b.Height));
                }
            }
        }
    }
}
