using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// END, MID and CEN of a polyline of model space in a tilted plane, as AutoCAD 2021 gives them in accoreconsole: the
    /// plane of normal (0, -0.6, 0.8) at elevation 2, a segment from (0, 0) to (10, 0), an arc of bulge 0.5 to (20, 0) and a
    /// segment to (20, 10).
    /// </summary>
    public class TiltedModelPolylineSnapTests
    {
        private static CadCommandSession Drawn()
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), "snap.dxf"));
            session.Feed("(setvar \"OSMODE\" 0)");
            session.Feed(
                "(progn (entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 4) (70 . 0) (38 . 2.0) (10 0.0 0.0) (10 10.0 0.0) (42 . 0.5) (10 20.0 0.0) (10 20.0 10.0) (210 0.0 -0.6 0.8))) (princ))"
            );
            return session;
        }

        private static string Snap(CadCommandSession session, double x, double y, string mode)
        {
            string at = x.ToString(CultureInfo.InvariantCulture) + " " + y.ToString(CultureInfo.InvariantCulture);
            int before = session.History.Count;
            session.Feed(
                "(progn (command \"_.ZOOM\" \"_C\" (list "
                    + at
                    + " 0.0) 40) (setq r (osnap (list "
                    + at
                    + " 0.0) \""
                    + mode
                    + "\")) (princ (strcat \"\\n#S \" (if r (strcat (rtos (car r) 2 3) \" \" (rtos (cadr r) 2 3)) \"nil\"))) (princ))"
            );
            return session.History.Skip(before).Last(l => l.StartsWith("#S ", StringComparison.Ordinal)).Substring(3);
        }

        [Theory]
        [InlineData("_end", 10.1, -1.2, "10 -1.2")]
        [InlineData("_end", 20.1, -1.2, "20 -1.2")]
        [InlineData("_mid", 5.1, -1.2, "5 -1.2")]
        [InlineData("_mid", 15.1, -3.2, "15 -3.2")]
        [InlineData("_mid", 20.1, 2.8, "20 2.8")]
        [InlineData("_cen", 15.0, -3.2, "15 1.8")]
        public void Osnap_OnATiltedPolylineOfModelSpace_TakesTheSegmentsPoints(
            string mode,
            double x,
            double y,
            string expected
        )
        {
            Assert.Equal(expected, Snap(Drawn(), x, y, mode));
        }

        // Closed, the last segment an arc of bulge 0.5 from (20, 10) back to (0, 0): its pieces are counted too.
        [Theory]
        [InlineData("_end", 0.1, -1.2, "0 -1.2")]
        [InlineData("_end", 20.1, 6.8, "20 6.8")]
        [InlineData("_mid", 7.6, 6.8, "7.5 6.8")]
        [InlineData("_mid", 15.1, -3.2, "15 -3.2")]
        public void Osnap_OnAClosedTiltedPolyline_TakesItsClosingArcsPointsToo(
            string mode,
            double x,
            double y,
            string expected
        )
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), "snap.dxf"));
            session.Feed("(setvar \"OSMODE\" 0)");
            session.Feed(
                "(progn (entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 4) (70 . 1) (38 . 2.0) (10 0.0 0.0) (10 10.0 0.0) (42 . 0.5) (10 20.0 0.0) (10 20.0 10.0) (42 . 0.5) (210 0.0 -0.6 0.8))) (princ))"
            );

            Assert.Equal(expected, Snap(session, x, y, mode));
        }
    }
}
