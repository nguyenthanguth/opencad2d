using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The <c>lineweight</c> of a pen in a .ctb or .stb counts from 1, as AutoCAD 2021 reads it: 0 is "Use object lineweight",
    /// 1 the first entry of <c>custom_lineweight_table</c>, 9 the ninth (0.25 mm in AutoCAD's own list), 27 the last (2.11 mm).
    /// Measured with accoreconsole: a CTB whose pens 1, 2, 3, 4 and 5 hold 9, 1, 27, 0 and 8 plotted a PDF at line widths of
    /// 0.254, 0, 2.117, 0.5 (the object's own) and 0.21 mm, a pen holding 28 or 100 (beyond the 27 entries) plotted the object's own 0.5 mm, an STB whose Normal holds 9 plotted every object at 0.254 mm, and AutoCAD's own "DWF Virtual Pens.ctb", whose table starts
    /// <c>0=0.254</c> and whose pens all hold <c>lineweight=1</c>, plotted every pen at 0.254 mm.
    /// </summary>
    public class PlotStyleLineWeightIndexTests
    {
        private static readonly string Folder = TestRun.Folder("plotstyles-lwindex");

        private const string DefaultTable =
            "custom_lineweight_table{\n 0=0.000000\n 1=0.050000\n 2=0.090000\n 3=0.100000\n 4=0.130000\n 5=0.150000\n 6=0.180000\n"
            + " 7=0.200000\n 8=0.250000\n 9=0.300000\n 10=0.350000\n 11=0.400000\n 12=0.450000\n 13=0.500000\n 14=0.530000\n"
            + " 15=0.600000\n 16=0.650000\n 17=0.700000\n 18=0.800000\n 19=0.900000\n 20=1.000000\n 21=1.060000\n 22=1.200000\n"
            + " 23=1.400000\n 24=1.580000\n 25=2.000000\n 26=2.110000\n}\n";

        private static string Styles(params int[] indexes)
        {
            var text = new StringBuilder("plot_style{\n");

            for (int i = 0; i < indexes.Length; i++)
            {
                text.Append(' ')
                    .Append(i)
                    .Append("{\n  name=\"Color_")
                    .Append(i + 1)
                    .Append("\n  localized_name=\"Color_")
                    .Append(i + 1)
                    .Append(
                        "\n  description=\"\n  color_policy=5\n  screen=100\n  linetype=31\n  adaptive_linetype=FALSE\n  lineweight="
                    )
                    .Append(indexes[i])
                    .Append("\n  fill_style=73\n  end_style=4\n  join_style=5\n }\n");
            }

            return text.Append("}\n").ToString();
        }

        private static string Fresh(string name)
        {
            string folder = Path.Combine(Folder, name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        [Fact]
        public void AnIndexOf9PlotsAtTheNinthEntryOfTheList_1AtItsFirst_27AtItsLast_AndNoneBeyondTheListOr0AtTheObjectsOwn()
        {
            CadPlotStyleSheet sheet = CadPlotStyleSheet.FromText(DefaultTable + Styles(9, 1, 27, 0, 8, 28), false);

            Assert.Equal(0.25, sheet.LineWeightOf(sheet.Styles[0]), 6);
            Assert.Equal(0.0, sheet.LineWeightOf(sheet.Styles[1]), 6);
            Assert.Equal(2.11, sheet.LineWeightOf(sheet.Styles[2]), 6);
            Assert.Equal(0.0, sheet.LineWeightOf(sheet.Styles[3]), 6);
            Assert.Equal(0.20, sheet.LineWeightOf(sheet.Styles[4]), 6);
            Assert.Equal(0.0, sheet.LineWeightOf(sheet.Styles[5]), 6);
        }

        [Fact]
        public void ADwfVirtualPensTable_WhoseFirstEntryIs0_254AndWhosePensAllHold1_PlotsEveryPenAt0_254()
        {
            string table = DefaultTable.Replace(" 0=0.000000", " 0=0.254000");
            CadPlotStyleSheet sheet = CadPlotStyleSheet.FromText(table + Styles(1, 1, 1), false);

            Assert.All(sheet.Styles.Take(3), style => Assert.Equal(0.254, sheet.LineWeightOf(style), 6));
        }

        [Fact]
        public void ALineweightChosenByItsMillimetres_IsWrittenAsAutoCADCountsIt_AndReadBackAtTheSameMillimetres()
        {
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();

            Assert.Equal(0, sheet.LineWeightIndexOf(0.0));
            Assert.Equal(9, sheet.LineWeightIndexOf(0.25));
            Assert.Equal(27, sheet.LineWeightIndexOf(2.11));
            Assert.Equal(28, sheet.LineWeightIndexOf(0.77));
            Assert.Equal(28, sheet.LineWeightIndexOf(0.77));
            Assert.Equal(28, sheet.LineWeights.Count);

            sheet.StyleForColorIndex(1).LineWeightIndex = sheet.LineWeightIndexOf(0.25);
            sheet.StyleForColorIndex(2).LineWeightIndex = 1;
            sheet.StyleForColorIndex(3).LineWeightIndex = sheet.LineWeightIndexOf(0.77);

            CadPlotStyleSheet read = CadPlotStyleSheet.Read(sheet.ToBytes());

            Assert.Equal(9, read.Styles[0].LineWeightIndex);
            Assert.Equal(0.25, read.LineWeightOf(read.Styles[0]), 6);
            Assert.Equal(1, read.Styles[1].LineWeightIndex);
            Assert.Equal(0.0, read.LineWeightOf(read.Styles[1]), 6);
            Assert.Equal(28, read.Styles[2].LineWeightIndex);
            Assert.Equal(0.77, read.LineWeightOf(read.Styles[2]), 6);
            Assert.Equal(0.0, read.LineWeightOf(read.Styles[3]), 6);
            Assert.Contains("  lineweight=9\n", read.ToText());
        }

        [Fact]
        public void AnObjectPlottedThroughTheTable_GetsTheNinthEntry_TheHairlineOfIndex1_OrItsOwnLineweightAtIndex0OrBeyondTheList()
        {
            string folder = Fresh("pens");
            CadPlotStyleSheet sheet = CadPlotStyleSheet.FromText(DefaultTable + Styles(9, 1, 28), false);
            sheet.Save(Path.Combine(folder, "pens.ctb"));

            var db = new DxfDatabase("AC1027");
            var red = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0))
            {
                ColorIndex = 1,
                LineWeight = DxfLineWeight.LineWeight050,
            };
            var yellow = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0))
            {
                ColorIndex = 2,
                LineWeight = DxfLineWeight.LineWeight050,
            };
            var green = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(50, 20, 0))
            {
                ColorIndex = 3,
                LineWeight = DxfLineWeight.LineWeight050,
            };
            db.ModelSpace.AppendEntity(red);
            db.ModelSpace.AppendEntity(yellow);
            db.ModelSpace.AppendEntity(green);
            var cyan = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(50, 30, 0))
            {
                ColorIndex = 4,
                LineWeight = DxfLineWeight.LineWeight050,
            };
            db.ModelSpace.AppendEntity(cyan);

            CadDocument doc = CadDocument.From(db, "pens.dxf");
            doc.PlotStyleFolder = folder;
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, "pens.ctb");
            DisplayItem2 ItemOf(string handle) => doc.GetDisplay(doc.ModelSpace).Items.Single(i => i.Handle == handle);

            CadPlotPen first = resolver.PenFor(ItemOf(red.Handle));
            Assert.True(first.HasLineWeight);
            Assert.Equal(0.25, first.LineWeight, 6);

            CadPlotPen hairline = resolver.PenFor(ItemOf(yellow.Handle));
            Assert.True(hairline.HasLineWeight);
            Assert.Equal(0.0, hairline.LineWeight, 6);

            Assert.False(resolver.PenFor(ItemOf(green.Handle)).HasLineWeight);
            Assert.False(resolver.PenFor(ItemOf(cyan.Handle)).HasLineWeight);
        }
    }
}
