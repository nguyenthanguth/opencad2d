using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Level words of a radius or a diameter put outside its circle, after STRETCH takes the chord point: AutoCAD 2021 bends
    /// the leader at nine tenths of where the words stood, along the new radius, and no nearer than two arrowheads off the
    /// circle.
    /// </summary>
    public sealed class RadiusWordsStretchC62Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData("DIMRADIUS", "1", 19.2)]
        [InlineData("DIMRADIUS", "0", 19.2)]
        [InlineData("DIMDIAMETER", "0", 19.2)]
        [InlineData("DIMDIAMETER", "0", 36.0)]
        [InlineData("DIMRADIUS", "0", 17.0)]
        public void Stretch_BendsTheLeaderAtNineTenthsOfWhereTheWordsStood(string command, string above, double picked)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMTIH", "1");
            Run(session, "DIMTOH", "1");
            Run(session, "DIMTAD", above);
            Run(session, "DIMASZ", "2.5");
            Run(session, "DIMSCALE", "1");
            Run(session, "DIMATFIT", "3");
            Run(session, "DIMTMOVE", "0");
            Run(session, "CIRCLE", P(0, 0), "12");
            var circle = document.ModelSpace.Block.OfType<DxfCircle>().Last();
            var on = P(12 * Math.Cos(Math.PI / 6), 12 * Math.Sin(Math.PI / 6));
            Run(session, command, on, P(picked * Math.Cos(Math.PI / 6), picked * Math.Sin(Math.PI / 6)));
            Run(session, "ERASE", new[] { circle.Handle }, Enter);
            var made = document.ModelSpace.Block.OfType<DxfDimension>().Single(d => !d.IsErased);
            double stood = new GeoPoint2(made.TextPosition.X, made.TextPosition.Y).DistanceTo(P(0, 0));

            Run(session, "STRETCH", "C", P(on.X - 0.3, on.Y - 0.3), P(on.X + 0.3, on.Y + 0.3), Enter, P(0, 0), P(4, 5));

            var dimension = Entity<DxfDimension>(document, made.Handle);
            GeoPoint3 chord = dimension is DxfRadialDimension radial
                ? radial.ChordPoint
                : ((DxfDiametricDimension)dimension).ChordPoint;
            double radius = Math.Sqrt(chord.X * chord.X + chord.Y * chord.Y);
            double knee = Math.Max(0.9 * stood, radius + 5.0);
            var at = new GeoPoint3(chord.X * knee / radius, chord.Y * knee / radius, 0);
            Assert.Contains(dimension.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                l.StartPoint.DistanceTo(at) < 1E-6 || l.EndPoint.DistanceTo(at) < 1E-6
            );
            AssertReopens(document);

            Run(session, "U");
            Assert.Equal(
                stood,
                new GeoPoint2(
                    Entity<DxfDimension>(document, made.Handle).TextPosition.X,
                    Entity<DxfDimension>(document, made.Handle).TextPosition.Y
                ).DistanceTo(P(0, 0)),
                9
            );
            Run(session, "REDO");
        }
    }
}
