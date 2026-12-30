using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.DatabaseServices;
using Xunit;
using Xunit.Abstractions;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The members of the curves read against the same read of the library's objects, both of a drawing in memory, run in
    /// turns. A wrapper keeps the object it found, so a read costs little more: measured 1.1 times as long for the nearest
    /// points, 1.1 to 1.5 for the lengths and 1.2 to 1.5 for the vertices (10 000 polylines of 20: 11 ms against 9), where
    /// each read that looked the handle up took 2.1 to 2.8 times as long.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class CurveSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public CurveSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void TenThousandPolylines_AreReadVertexByVertexAsFastAsTheLibrarys()
        {
            var made = new List<DxfEntity>();

            for (int i = 0; i < 10_000; i++)
            {
                var line = new DxfPolyline();

                for (int k = 0; k < 20; k++)
                {
                    line.AddVertexAt(k, new GeoPoint2(k, i + (k % 2)), 0, 0, 0);
                }

                made.Add(line);
            }

            Compare<Polyline, DxfPolyline>(
                made,
                line =>
                {
                    double sum = 0;

                    for (int i = 0; i < line.NumberOfVertices; i++)
                    {
                        sum += line.GetPoint2dAt(i).X;
                    }

                    return sum;
                },
                line =>
                {
                    double sum = 0;

                    for (int i = 0; i < line.NumberOfVertices; i++)
                    {
                        sum += line.GetPoint2dAt(i).X;
                    }

                    return sum;
                }
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheLengthsOfAHundredThousandLinesAndArcs_CostNoMoreThanTheLibrarys()
        {
            var lines = new List<DxfEntity>();
            var arcs = new List<DxfEntity>();

            for (int i = 0; i < 50_000; i++)
            {
                lines.Add(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
                arcs.Add(new DxfArc(new GeoPoint3(0, i, 0), 10, 0.5, 3));
            }

            Compare<Line, DxfLine>(lines, line => line.Length, line => line.Length);
            Compare<Arc, DxfArc>(arcs, arc => arc.Length, arc => arc.Length);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TenThousandNearestPoints_CostNoMoreThanTheLibrarys()
        {
            var made = new List<DxfEntity>();

            for (int i = 0; i < 10_000; i++)
            {
                var line = new DxfPolyline();
                line.AddVertexAt(0, new GeoPoint2(0, i), 0, 0, 0);
                line.AddVertexAt(1, new GeoPoint2(10, i), 0.4, 0, 0);
                line.AddVertexAt(2, new GeoPoint2(20, i + 5), 0, 0, 0);
                made.Add(line);
            }

            Compare<Polyline, DxfPolyline>(
                made,
                line => line.GetClosestPointTo(new Point3d(7, 3, 0), false).X,
                line => line.GetClosestPointTo(new GeoPoint3(7, 3, 0), false).X
            );
        }

        private void Compare<TOurs, TTheirs>(
            List<DxfEntity> made,
            Func<TOurs, double> ours,
            Func<TTheirs, double> theirs
        )
            where TOurs : DBObject
            where TTheirs : DxfEntity
        {
            var drawing = new DxfDatabase("AC1032");

            foreach (DxfEntity entity in made)
            {
                drawing.ModelSpace.AppendEntity(entity);
            }

            CadDocument document = CadDocument.From(drawing);
            Database db = DatabaseServices.Database.Of(document);
            using Transaction tr = db.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)
                tr.GetObject(
                    ((BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead))[BlockTableRecord.ModelSpace],
                    OpenMode.ForRead
                );
            var wrappers = new List<TOurs>();

            foreach (ObjectId id in space)
            {
                wrappers.Add((TOurs)tr.GetObject(id, OpenMode.ForRead));
            }

            List<TTheirs> objects = drawing.ModelSpace.OfType<TTheirs>().ToList();
            Assert.Equal(objects.Count, wrappers.Count);
            var library = new List<double>();
            var wrapped = new List<double>();
            double a = 0;
            double b = 0;

            // The first pairs are the compiler's: it takes some runs to make the reads as fast as they get.
            for (int run = 0; run < 16; run++)
            {
                library.Add(
                    Time(() =>
                    {
                        a = 0;

                        foreach (TTheirs one in objects)
                        {
                            a += theirs(one);
                        }
                    })
                );
                wrapped.Add(
                    Time(() =>
                    {
                        b = 0;

                        foreach (TOurs one in wrappers)
                        {
                            b += ours(one);
                        }
                    })
                );
            }

            Assert.Equal(a, b, 3);
            double direct = Median(library);
            double other = Median(wrapped);
            string said = SpeedGuard.Describe(wrapped) + " against " + SpeedGuard.Describe(library);
            _output.WriteLine(
                typeof(TOurs).Name + ": " + other.ToString("0.0") + " ms against " + direct.ToString("0.0")
            );

            // A few milliseconds are not held against it: the reads themselves take tens.
            Assert.True(other <= (direct * 1.5) + 5.0, typeof(TOurs).Name + ": " + said);
        }

        private static double Median(List<double> runs) => runs.Skip(6).OrderBy(x => x).ElementAt((runs.Count - 6) / 2);

        // Counted in the processor cycles of the test's own thread (SpeedGuard.Cycles), which another program's work does not
        // add to, so that the two sides are compared alike on a busy machine; as milliseconds of work nothing interrupts.
        private static readonly double PerMillisecond = SpeedGuard.CyclesPerMillisecond();

        private static double Time(Action work) => SpeedGuard.Cycles(work) / PerMillisecond;
    }
}
