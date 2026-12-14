using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIMBREAK Auto over a drawing of tens of thousands of objects far from the dimension: the objects whose box does not meet
    /// the dimension's are not opened into their shapes and tried against each line of its picture, so that the break costs
    /// less (79 200 objects took 1.6 s and now take 0.5 s, most of what is left being the box of each object, worked out once), and what
    /// it finds is what it finds without them.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DimBreakSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public DimBreakSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// A level dimension of 100 with its line at y -30 and, round it, a line, words, a block of lines, a polyline and a circle
        /// across its lines; far from it (1 000 and more) <paramref name="lines"/> lines and a tenth of that many blocks of ten.
        /// </summary>
        private static CadDocument Plan(int lines, out string dimension)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            DxfDatabase database = document.Database;
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-20, -15, 0), new GeoPoint3(20, -15, 0)));
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(90, -12, 0),
                    TextString = "ABC",
                    Height = 2.5,
                }
            );
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, -30, 0), GeoVector3.ZAxis, 8));
            var corner = new DxfPolyline();
            corner.AddVertexAt(0, new GeoPoint2(60, -40), 0.0, 0.0, 0.0);
            corner.AddVertexAt(1, new GeoPoint2(70, -20), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(corner);
            var block = new DxfBlockTableRecord { Name = "TEN" };
            database.BlockTable.Add(block);

            for (int i = 0; i < 10; i++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(i * 3, 0, 0), new GeoPoint3(i * 3 + 2, 40, 0)));
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(-4, -25, 0), block));

            var random = new Random(3);
            document.ApplyEdit("far", null, s =>
            {
                for (int i = 0; i < lines; i++)
                {
                    double x = 1000 + random.NextDouble() * 99000;
                    double y = 1000 + random.NextDouble() * 99000;
                    s.Append(
                        document.ModelSpace,
                        new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + random.NextDouble() * 200, y + 50, 0))
                    );
                }

                for (int i = 0; i < lines / 10; i++)
                {
                    s.Append(
                        document.ModelSpace,
                        new DxfBlockReference(
                            new GeoPoint3(1000 + random.NextDouble() * 99000, 1000 + random.NextDouble() * 99000, 0),
                            block
                        )
                    );
                }
            });
            return document;
        }

        private static List<string> Picture(CadDocument document) =>
            Assert
                .Single(All<DxfRotatedDimension>(document.ModelSpace))
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased && l.Layer != "Defpoints")
                .Select(l =>
                    string.Join(
                        ",",
                        new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y }.Select(v =>
                            v.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                        )
                    )
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void TheBreaksOfAnAuto_AreTheSameWithAGreatManyFarObjectsAsWithNone()
        {
            CadDocument near = Plan(0, out string nearDimension);
            CadDocument far = Plan(3000, out string farDimension);
            int unbroken = Picture(near).Count;
            Run(Session(near), "DIMBREAK", new[] { nearDimension }, Enter);
            Run(Session(far), "DIMBREAK", new[] { farDimension }, Enter);

            List<string> expected = Picture(near);
            Assert.True(expected.Count >= unbroken + 4, "the objects round the dimension must break its lines");
            Assert.Equal(expected, Picture(far));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void DimbreakAutoOver79200Objects_TakesUnder1200Milliseconds()
        {
            TimeSpan best = SpeedGuard.AssertWithin(
                1.2,
                () =>
                {
                    CadDocument document = Plan(72000, out string dimension);
                    return (document, dimension);
                },
                state => Run(Session(state.document), "DIMBREAK", new[] { state.dimension }, Enter)
            );
            _output.WriteLine("DIMBREAK Auto over 79 200 objects: " + best.TotalMilliseconds.ToString("0") + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void DimbreakMultipleOver10DimensionsAnd79200Objects_WorksOutTheBoxesOnce()
        {
            TimeSpan best = SpeedGuard.AssertWithin(
                2.0,
                () =>
                {
                    CadDocument document = Plan(72000, out string first);
                    CadCommandSession session = Session(document);
                    var handles = new List<string> { first };

                    for (int k = 1; k < 10; k++)
                    {
                        Run(session, "DLI", P(0, -200 * k), P(100, -200 * k), P(50, -200 * k - 30));
                    }

                    handles.AddRange(
                        All<DxfRotatedDimension>(document.ModelSpace).Select(d => d.Handle).Where(h => h != first)
                    );
                    Assert.Equal(10, handles.Count);
                    return (document, handles.ToArray());
                },
                state =>
                {
                    CadCommandSession session = Session(state.document);
                    Run(session, "DIMBREAK", "M", state.Item2, Enter);
                    Run(session, Enter);
                }
            );
            _output.WriteLine(
                "DIMBREAK Multiple, 10 dimensions, 79 200 objects: " + best.TotalMilliseconds.ToString("0") + " ms"
            );
        }
    }
}
