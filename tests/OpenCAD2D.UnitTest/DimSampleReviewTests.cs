using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Styles of the dimension samples where words reached one another still: DIMJUST along an extension line on the Lines page,
    /// the arc length symbol on Symbols and Arrows, and the angle of the units pages; with the values that made each so.
    /// </summary>
    public class DimSampleReviewTests
    {
        private static CadStyleSample Sample(CadDimSampleKind kind, string values)
        {
            CadDocument source = CadDocument.From(CadTemplate.CreateMetric(), "styles.dxf");
            var style = CadDimStyleEditor.Read(source.Database.DimStyleTable[source.Database.Dimstyle]);

            foreach (string pair in values.Split(';'))
            {
                string[] parts = pair.Split('=');
                style[parts[0]] = Convert.ChangeType(
                    parts[1],
                    style[parts[0]].GetType(),
                    System.Globalization.CultureInfo.InvariantCulture
                );
            }

            return CadDimStyleEditor.Sample(source.Database, style, kind);
        }

        // The words of each dimension, the arc length symbol taken in with those it stands beside, in the words' own frame.
        private static List<(double X, double Y)[]> Boxes(CadStyleSample sample)
        {
            var boxes = new List<(double X, double Y)[]>();

            for (int s = 0; s < sample.Shapes.Count; s++)
            {
                DxfMText words = sample.Shapes[s].Words;

                if (words == null)
                {
                    continue;
                }

                double width = CadCommands.WordsWidth(sample.Style, words.Contents, words.TextHeight, out double tall);
                double cos = Math.Cos(words.Rotation);
                double sin = Math.Sin(words.Rotation);
                double left = -width / 2.0;
                double right = width / 2.0;
                double bottom = -tall / 2.0;
                double top = tall / 2.0;

                foreach (
                    string handle in sample
                        .Parts.Where(p => p.Dimension == s && p.Part == CadStylePart.ArcSymbol)
                        .SelectMany(p => p.Handles)
                )
                {
                    var arc = (DxfArc)sample.Database.ModelSpace.First(e => e.Handle == handle);
                    double sweep = arc.EndAngle - arc.StartAngle;
                    sweep += sweep < 0.0 ? 2.0 * Math.PI : 0.0;

                    for (int i = 0; i <= 16; i++)
                    {
                        double angle = arc.StartAngle + sweep * i / 16.0;
                        double x = arc.Center.X + arc.Radius * Math.Cos(angle) - words.Location.X;
                        double y = arc.Center.Y + arc.Radius * Math.Sin(angle) - words.Location.Y;
                        left = Math.Min(left, x * cos + y * sin);
                        right = Math.Max(right, x * cos + y * sin);
                        bottom = Math.Min(bottom, -x * sin + y * cos);
                        top = Math.Max(top, -x * sin + y * cos);
                    }
                }

                (double X, double Y) At(double u, double v) =>
                    (words.Location.X + u * cos - v * sin, words.Location.Y + u * sin + v * cos);
                boxes.Add(new[] { At(left, bottom), At(right, bottom), At(right, top), At(left, top) });
            }

            return boxes;
        }

        private static bool Overlap((double X, double Y)[] one, (double X, double Y)[] other)
        {
            foreach ((double X, double Y)[] box in new[] { one, other })
            {
                for (int side = 0; side < 2; side++)
                {
                    double x = box[side + 1].X - box[side].X;
                    double y = box[side + 1].Y - box[side].Y;
                    double[] first = Array.ConvertAll(one, p => p.X * x + p.Y * y);
                    double[] second = Array.ConvertAll(other, p => p.X * x + p.Y * y);

                    if (first.Max() <= second.Min() + 1E-9 || second.Max() <= first.Min() + 1E-9)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        [Theory]
        [InlineData(
            CadDimSampleKind.Lines,
            "Dimalt=False;Dimasz=3.5;Dimatfit=0;Dimdec=2;Dimdli=7;Dimgap=0.625;Dimjust=3;Dimlim=False;Dimscale=25;Dimsoxd=True;Dimtad=1;Dimtih=False;Dimtix=True;Dimtm=0.5;Dimtmove=0;Dimtofl=False;Dimtoh=False;Dimtol=True;Dimtp=0.5;Dimtvp=1;Dimtxt=1.5"
        )]
        [InlineData(
            CadDimSampleKind.Lines,
            "Dimalt=False;Dimasz=2;Dimatfit=1;Dimdec=1;Dimdli=8;Dimgap=0.625;Dimjust=3;Dimlim=False;Dimpost=<> mm;Dimscale=1;Dimsoxd=False;Dimtad=1;Dimtih=False;Dimtix=True;Dimtm=0;Dimtmove=0;Dimtofl=False;Dimtoh=False;Dimtol=False;Dimtp=0;Dimtvp=-0.5;Dimtxt=2"
        )]
        [InlineData(
            CadDimSampleKind.SymbolsAndArrows,
            "Dimalt=True;Dimasz=1;Dimatfit=2;Dimdec=3;Dimdli=6;Dimgap=0.625;Dimjust=1;Dimlim=True;Dimscale=25;Dimsoxd=False;Dimtad=3;Dimtih=False;Dimtix=True;Dimtm=0.125;Dimtmove=0;Dimtofl=False;Dimtoh=False;Dimtol=False;Dimtp=0.25;Dimtvp=1.5;Dimtxt=4"
        )]
        [InlineData(
            CadDimSampleKind.SymbolsAndArrows,
            "Dimalt=True;Dimasz=3.5;Dimatfit=2;Dimdec=4;Dimdli=2;Dimgap=0.625;Dimjust=1;Dimlim=False;Dimpost=<> mm;Dimscale=1;Dimsoxd=False;Dimtad=4;Dimtih=False;Dimtix=True;Dimtm=0.4125;Dimtmove=2;Dimtofl=True;Dimtoh=False;Dimtol=True;Dimtp=0.1;Dimtvp=1.5;Dimtxt=3"
        )]
        [InlineData(
            CadDimSampleKind.PrimaryUnits,
            "Dimalt=True;Dimasz=3.5;Dimatfit=3;Dimdec=4;Dimdli=8;Dimgap=0.625;Dimjust=1;Dimlim=False;Dimscale=1;Dimsoxd=False;Dimtad=4;Dimtih=False;Dimtix=False;Dimtm=0.375;Dimtmove=1;Dimtofl=False;Dimtoh=False;Dimtol=True;Dimtp=0.0875;Dimtvp=1;Dimtxt=5"
        )]
        public void TheWordsAndTheSymbol_StandClear(CadDimSampleKind kind, string values)
        {
            List<(double X, double Y)[]> boxes = Boxes(Sample(kind, values));

            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    Assert.False(Overlap(boxes[i], boxes[j]), i + " lies on " + j);
                }
            }
        }
    }
}
