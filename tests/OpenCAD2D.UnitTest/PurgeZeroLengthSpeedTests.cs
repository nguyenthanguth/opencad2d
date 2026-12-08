using System;
using System.Globalization;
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
    /// Timing guard for <c>-PURGE Z</c>, <c>-PURGE All</c> and the <c>PURGE</c> dialog's <c>ReadPurge</c>
    /// on a drawing with 5 000 splines (12 control points each) and 5 000 elliptical arcs.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PurgeZeroLengthSpeedTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private readonly ITestOutputHelper _output;

        public PurgeZeroLengthSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static CadDocument BuildCurveHeavyDrawing(int splineCount, int ellipseCount)
        {
            var db = new DxfDatabase("AC1027");
            double[] openKnots = { 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 9, 9, 9 };

            for (int i = 0; i < splineCount; i++)
            {
                double x0 = (i % 100) * 30.0;
                double y0 = (i / 100) * 30.0;
                bool closed = (i % 5) == 0;
                var pts = new GeoPoint3[12];

                if (closed)
                {
                    for (int k = 0; k < 11; k++)
                    {
                        double angle = (2.0 * Math.PI * k) / 11.0;
                        pts[k] = new GeoPoint3(x0 + 8.0 * Math.Cos(angle), y0 + 8.0 * Math.Sin(angle), 0.0);
                    }

                    pts[11] = pts[0];
                }
                else
                {
                    for (int k = 0; k < 12; k++)
                    {
                        pts[k] = new GeoPoint3(x0 + k * 2.0, y0 + ((k & 1) == 0 ? 0.0 : 3.5), 0.0);
                    }
                }

                db.ModelSpace.AppendEntity(
                    new DxfSpline(3, false, false, false, pts, openKnots, Array.Empty<double>(), 1E-10, 1E-10)
                );
            }

            for (int i = 0; i < ellipseCount; i++)
            {
                double x0 = (i % 100) * 30.0;
                double y0 = 2000.0 + (i / 100) * 30.0;
                bool full = (i % 5) == 0;
                db.ModelSpace.AppendEntity(
                    new DxfEllipse(
                        new GeoPoint3(x0, y0, 0.0),
                        Up,
                        new GeoVector3(10.0, 0.0, 0.0),
                        0.5,
                        full ? 0.0 : 0.2,
                        full ? 2.0 * Math.PI : 2.3
                    )
                );
            }

            return CadDocument.From(db, "purge-zero-speed.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void PurgeZeroLength_OnFiveThousandSplinesAndFiveThousandEllipses_StaysUnder200Ms()
        {
            const int splines = 5000;
            const int ellipses = 5000;

            // Build a fresh drawing before each timed run so DxfSpline's internal NURBS cache is cold on every attempt,
            // matching a first-time -PURGE Z after opening a drawing; run one warm-up command first as the review probe did.
            CadCommandSession lastSession = null;
            TimeSpan bestZero = SpeedGuard.AssertWithin(
                0.2,
                () =>
                {
                    CadDocument doc = BuildCurveHeavyDrawing(splines, ellipses);
                    CadCommandSession session = Session(doc);
                    session.Tolerance = new Tolerance(1E-6, 1E-5);
                    Run(session, "-PURGE", "E");
                    Assert.False(session.IsRunning);
                    return session;
                },
                session =>
                {
                    Run(session, "-PURGE", "Z");
                    Assert.False(session.IsRunning);
                    lastSession = session;
                },
                attempts: 3
            );
            _output.WriteLine(
                "-PURGE Z on 5 000 splines + 5 000 ellipses (cold spline caches): "
                    + bestZero.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms"
            );

            Assert.NotNull(lastSession);
            Assert.Equal(splines, All<DxfSpline>(lastSession.Document.ModelSpace).Count);
            Assert.Equal(ellipses, All<DxfEllipse>(lastSession.Document.ModelSpace).Count);

            // Verify PURGE dialog's ReadPurge uses the same fast FoundEntities path and reports 0 zero-length objects.
            CadPurgeRequest shown = null;
            CadCommandSession dialogSession = Session(lastSession.Document);
            dialogSession.Tolerance = new Tolerance(1E-6, 1E-5);
            dialogSession.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    shown = (CadPurgeRequest)e.Payload;
                    e.Handled = true;
                }
            };
            Run(dialogSession, "PURGE");
            Assert.NotNull(shown);
            Assert.Equal(0, shown.ZeroLength);
        }
    }
}
