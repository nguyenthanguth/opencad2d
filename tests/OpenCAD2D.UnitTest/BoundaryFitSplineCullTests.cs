using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A block whose only boundary is a spline of fit points, with no control points in its record: the search for a picked
    /// area keeps it where it is near, as it keeps a block of a spline of control points.
    /// </summary>
    public sealed class BoundaryFitSplineCullTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        private static GeoPoint3 P3(double x, double y) => new GeoPoint3(x, y, 0);

        private static CadDocument SquareWithABlockOfAFitSpline()
        {
            CadDocument document = Blank();
            DxfDatabase database = document.Database;
            var block = new DxfBlockTableRecord { Name = "BLOB" };
            database.BlockTable.Add(block);

            // Closed by ending where it starts.
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[] { P3(40, 50), P3(50, 40), P3(60, 50), P3(50, 60), P3(40, 50) },
                3,
                0.0
            );
            block.AppendEntity(spline);
            database.ModelSpace.AppendEntity(new DxfBlockReference(P3(0, 0), block));
            database.ModelSpace.AppendEntity(new DxfLine(P3(0, 0), P3(100, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(P3(100, 0), P3(100, 100)));
            database.ModelSpace.AppendEntity(new DxfLine(P3(100, 100), P3(0, 100)));
            database.ModelSpace.AppendEntity(new DxfLine(P3(0, 100), P3(0, 0)));
            return CadDocument.From(DxfDatabase.Parse(FitPointsAlone(database.ToText())), "fit.dxf");
        }

        /// <summary>The drawing with the knots and control points of its spline taken out, as a program writes one by its fit points alone.</summary>
        private static string FitPointsAlone(string text)
        {
            string[] lines = text.Replace("\r", string.Empty).Split('\n');
            var kept = new List<string>();
            bool inside = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "0")
                {
                    inside = lines[i + 1] == "SPLINE";
                }

                if (inside && (code == "40" || code == "10" || code == "20" || code == "30"))
                {
                    continue;
                }

                kept.Add(lines[i]);
                kept.Add(inside && (code == "72" || code == "73") ? "0" : lines[i + 1]);
            }

            return string.Join("\n", kept) + "\n";
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheSplineOfTheBlockIsAnIslandOfTheSquareRoundIt(bool viewed)
        {
            CadDocument document = SquareWithABlockOfAFitSpline();
            DisplayBox? within = viewed ? new DisplayBox(-10, -10, 110, 110) : (DisplayBox?)null;

            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                P(5, 5),
                Tol,
                within
            );

            Assert.Equal(2, loops.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APickInsideTheSplineFindsIt(bool viewed)
        {
            CadDocument document = SquareWithABlockOfAFitSpline();
            DisplayBox? within = viewed ? new DisplayBox(-10, -10, 110, 110) : (DisplayBox?)null;

            CadBoundaryLoop loop = Assert.Single(
                CadBoundaryFinder.Find(document, document.ModelSpace, P(50, 50), Tol, within)
            );

            Assert.InRange(loop.Area, 250, 400);
        }
    }
}
