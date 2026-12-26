using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words moved past an arrowhead outside by DIMTEDIT, as AutoCAD 2021 drew them in accoreconsole: one line from the back
    /// of the head to the words, not the short line of the head and a second line over it.
    /// </summary>
    public class DimensionMovedWordsTailAcadTests
    {
        [Fact]
        public void TheLineRunOnToTheWordsIsOneLineFromTheBackOfTheHead()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,0", "0,2", "R", "158.720393", "-2.903357,-6.454564");
            var handle = document.ModelSpace.Block.OfType<DxfDimension>().Single().Handle;
            Run(session, "DIMTEDIT", new[] { handle }, "-5.091395,-6.414107");
            DxfDimension made = document.ModelSpace.Block.OfType<DxfDimension>().Single();

            // Both short lines of the heads stood on their own; the one toward the words is part of the line run on.
            var back = new GeoPoint3(-5.846, -6.12, 0);
            DxfLine run = Assert.Single(made.DimBlock.OfType<DxfLine>(), l =>
                !l.IsErased && (l.StartPoint.DistanceTo(back) < 0.002 || l.EndPoint.DistanceTo(back) < 0.002)
            );
            Assert.True(run.Length > 2.5 + 1.0, $"{run.StartPoint} - {run.EndPoint}");
        }
    }
}
