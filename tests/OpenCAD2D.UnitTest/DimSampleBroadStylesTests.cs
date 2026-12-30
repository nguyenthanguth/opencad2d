using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of the sample dimensions stand clear of one another where the variables that place words are random too:
    /// DIMTAD, DIMJUST, DIMTVP, DIMATFIT, DIMTIX and the others of fit, beside tolerances, alternate units and sizes.
    /// </summary>
    public class DimSampleBroadStylesTests
    {
        private static SortedDictionary<string, object> Values(CadDocument source, int seed)
        {
            var random = new Random(seed);
            var values = CadDimStyleEditor.Read(source.Database.DimStyleTable[source.Database.Dimstyle]);
            int looks = random.Next(5);
            values["Dimalt"] = random.Next(2) == 0;

            if (looks == 1 || looks == 2)
            {
                values["Dimtol"] = true;
                values["Dimtp"] = looks == 1 ? 0.5 : random.Next(1, 40) / 80.0;
                values["Dimtm"] = looks == 1 ? 0.5 : random.Next(1, 40) / 80.0;
            }
            else if (looks == 3)
            {
                values["Dimlim"] = true;
                values["Dimtp"] = 0.25;
                values["Dimtm"] = 0.125;
            }
            else if (looks == 4)
            {
                values["Dimgap"] = -0.625;
            }

            values["Dimtxt"] = 1.5 + random.Next(8) * 0.5;
            values["Dimasz"] = 1.0 + random.Next(6) * 0.5;
            values["Dimdli"] = 2.0 + random.Next(8);
            values["Dimtih"] = random.Next(3) == 0;
            values["Dimtoh"] = random.Next(3) == 0;
            values["Dimdec"] = (short)random.Next(5);
            values["Dimscale"] = random.Next(4) == 0 ? 25.0 : 1.0;
            values["Dimtad"] = (short)random.Next(5);
            values["Dimjust"] = (short)random.Next(5);
            values["Dimtvp"] = (random.Next(9) - 4) * 0.5;
            values["Dimatfit"] = (short)random.Next(4);
            values["Dimtmove"] = (short)random.Next(3);
            values["Dimtix"] = random.Next(4) == 0;
            values["Dimtofl"] = random.Next(2) == 0;
            values["Dimsoxd"] = random.Next(4) == 0;
            values["Dimpost"] = random.Next(5) == 0 ? "<> mm" : string.Empty;
            return values;
        }

        [Theory]
        [InlineData(CadDimSampleKind.Overview)]
        [InlineData(CadDimSampleKind.Lines)]
        [InlineData(CadDimSampleKind.SymbolsAndArrows)]
        [InlineData(CadDimSampleKind.Text)]
        [InlineData(CadDimSampleKind.Fit)]
        [InlineData(CadDimSampleKind.PrimaryUnits)]
        [InlineData(CadDimSampleKind.AlternateUnits)]
        [InlineData(CadDimSampleKind.Tolerances)]
        public void TheWordsOfSixHundredStylesThatPlaceThemAnywhere_StandClear(CadDimSampleKind kind)
        {
            CadDocument source = CadDocument.From(CadTemplate.CreateMetric(), "styles.dxf");
            var crowded = new List<string>();

            for (int seed = 1000; seed < 1600; seed++)
            {
                CadStyleSample sample = CadDimStyleEditor.Sample(source.Database, Values(source, seed), kind);
                var boxes = new List<(double X, double Y)[]>();

                foreach (SampleShape shape in sample.Shapes.Where(s => s.Words != null))
                {
                    double width = CadCommands.WordsWidth(
                        sample.Style,
                        shape.Words.Contents,
                        shape.Words.TextHeight,
                        out double tall
                    );
                    double cos = Math.Cos(shape.Words.Rotation);
                    double sin = Math.Sin(shape.Words.Rotation);
                    var box = new (double X, double Y)[4];

                    for (int i = 0; i < 4; i++)
                    {
                        double along = (i == 0 || i == 3 ? -width : width) / 2.0;
                        double up = (i < 2 ? -tall : tall) / 2.0;
                        box[i] = (
                            shape.Words.Location.X + along * cos - up * sin,
                            shape.Words.Location.Y + along * sin + up * cos
                        );
                    }

                    for (int other = 0; other < boxes.Count; other++)
                    {
                        if (Overlap(box, boxes[other]))
                        {
                            crowded.Add(seed + ":" + other + "-" + boxes.Count);
                        }
                    }

                    boxes.Add(box);
                }
            }

            Assert.True(crowded.Count == 0, crowded.Count + " pairs: " + string.Join(" ", crowded));
        }

        // Two turned boxes overlap unless the way of one of their sides keeps them apart.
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
                    Array.Sort(first);
                    Array.Sort(second);

                    if (first[3] <= second[0] + 1E-9 || second[3] <= first[0] + 1E-9)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
