using System;
using System.Collections.Generic;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The sample of the dimension style previews: the words of its dimensions stand clear of one another with tolerances and
    /// alternate units, in the metric drawing's ISO-25 at DIMSCALE 1.
    /// </summary>
    public class DimSampleWordsTests
    {
        public static IEnumerable<object[]> Samples()
        {
            foreach (string looks in new[] { "plain", "symmetrical", "deviation", "limits", "basic" })
            {
                foreach (bool alternate in new[] { false, true })
                {
                    foreach (CadDimSampleKind kind in (CadDimSampleKind[])Enum.GetValues(typeof(CadDimSampleKind)))
                    {
                        yield return new object[] { looks, alternate, kind };
                    }
                }
            }
        }

        private static CadStyleSample Sample(string looks, bool alternate, CadDimSampleKind kind)
        {
            CadDocument source = CadDocument.From(CadTemplate.CreateMetric(), "styles.dxf");
            var values = CadDimStyleEditor.Read(source.Database.DimStyleTable[source.Database.Dimstyle]);
            values["Dimscale"] = 1.0;
            values["Dimalt"] = alternate;

            if (looks == "symmetrical" || looks == "deviation")
            {
                values["Dimtol"] = true;
                values["Dimtp"] = looks == "symmetrical" ? 0.5 : 0.25;
                values["Dimtm"] = looks == "symmetrical" ? 0.5 : 0.125;
            }
            else if (looks == "limits")
            {
                values["Dimlim"] = true;
                values["Dimtp"] = 0.25;
                values["Dimtm"] = 0.125;
            }
            else if (looks == "basic")
            {
                values["Dimgap"] = -0.625;
            }

            return CadDimStyleEditor.Sample(source.Database, values, kind);
        }

        [Theory]
        [MemberData(nameof(Samples))]
        public void TheWordsOfTwoDimensions_StandClear(string looks, bool alternate, CadDimSampleKind kind)
        {
            CadStyleSample sample = Sample(looks, alternate, kind);
            var boxes = new List<(double X, double Y)[]>();

            foreach (SampleShape shape in sample.Shapes)
            {
                if (shape.Words == null)
                {
                    continue;
                }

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

                Assert.All(boxes, other =>
                    Assert.False(
                        Overlap(box, other),
                        shape.Words.Contents
                            + " "
                            + shape.Words.Attachment
                            + " at "
                            + string.Join(";", box)
                            + " over "
                            + string.Join(";", other)
                    )
                );
                boxes.Add(box);
            }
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

                    if (first[3] <= second[0] || second[3] <= first[0])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // The baseline pair stays DIMDLI apart, and words that fit under the next line stay above their own.
        [Theory]
        [InlineData("plain", false)]
        [InlineData("limits", false)]
        [InlineData("limits", true)]
        public void TheBaselinePair_StaysDimdliApart(string looks, bool alternate)
        {
            CadStyleSample sample = Sample(looks, alternate, CadDimSampleKind.Lines);
            SampleShape first = sample.Shapes[0];

            Assert.Equal(3.75, sample.Shapes[1].Q1.Y - first.Q1.Y, 6);
            Assert.Equal(looks == "plain", first.Words.Location.Y > first.Q1.Y);
        }
    }
}
