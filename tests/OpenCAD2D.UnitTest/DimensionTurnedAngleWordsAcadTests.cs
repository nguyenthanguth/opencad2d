using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Angular dimensions whose words have a text angle: AutoCAD 2021 in accoreconsole fits them and leads them out as level
    /// ones, turned (arial.ttf, ISO-25 sizes).
    /// </summary>
    public class DimensionTurnedAngleWordsAcadTests
    {
        private static DxfEntity[] Angle(string first, string second, string turn, string arc)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "turned.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMEXO", "0.625"),
                    ("DIMEXE", "1.25"),
                    ("DIMTAD", "1"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTOFL", "1"),
                    ("DIMADEC", "0"),
                }
            )
            {
                Run(session, name, value);
            }

            Run(session, "DIMANGULAR", Enter, "0,0", first, second, "A", turn, arc);
            return document.ModelSpace.Block.OfType<DxfDimension>().Single().DimBlock.Where(e => !e.IsErased).ToArray();
        }

        [Fact]
        public void WordsOutsideStandBeyondALevelHook()
        {
            DxfEntity[] parts = Angle("18.793852,6.840403", "17.658952,9.389431", "30", "10.962545,4.88084");

            DxfMText words = parts.OfType<DxfMText>().Single();
            Assert.Equal(16.578, words.Location.X, 2);
            Assert.Equal(-0.847, words.Location.Y, 2);
            Assert.Contains(parts.OfType<DxfLine>(), l =>
                Math.Abs(l.StartPoint.Y + 0.847) < 0.01
                && Math.Abs(l.EndPoint.Y + 0.847) < 0.01
                && Math.Abs(Math.Max(l.StartPoint.X, l.EndPoint.X) - 14.47) < 0.01
            );
        }

        [Fact]
        public void TheArrowheadsGoOutWhereTheTurnedWordsLeaveThemNoRoom()
        {
            // An angle of 60 degrees, the arc 12 out: the arrowheads stand outside, on arcs that run past the rays.
            DxfEntity[] parts = Angle("18.793852,6.840403", "3.472964,19.696155", "90", "7.713451,9.192533");

            Assert.Contains(parts.OfType<DxfArc>(), a =>
                Math.Abs(a.Center.X + a.Radius * Math.Cos(a.StartAngle) - 11.972) < 0.01
                && Math.Abs(a.Center.Y + a.Radius * Math.Sin(a.StartAngle) + 0.82) < 0.01
            );
        }
    }
}
