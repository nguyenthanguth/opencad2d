using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LISP <c>(osnap pt mode)</c> and CAL's snap functions pinned to AutoCAD 2021 (accoreconsole, 942x534 view):
    /// searches with a square box of APERTURE pixels at the current view's scale (<c>APERTURE / PixelsPerUnit</c>),
    /// and returns snap points of geometry entering that box however far from the probe point they lie.
    /// </summary>
    public class LispOsnapApertureTests
    {
        private static string Value(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        [Fact]
        public void LispOsnap_ScalesWithZoomAndAperturePixels_MatchingAutoCad2021()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", "0,0", "100,0", Enter);

            // ZOOM Extents on (0,0)-(100,0) in 942x534 gives ~0.11 units/px:
            // APERTURE 10 (~1.1 units) misses (50,5); APERTURE 50 (~5.5 units) hits it.
            Run(session, "ZOOM", "E");
            Assert.Equal("10", Value(session, "(setvar \"APERTURE\" 10)"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_mid\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_nea\")"));

            Assert.Equal("50", Value(session, "(setvar \"APERTURE\" 50)"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(osnap '(50 5) \"_end\")"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(osnap '(30 5) \"_end\")"));
            Assert.Equal("(100.0 0.0 0.0)", Value(session, "(osnap '(70 5) \"_end\")"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 5) \"_mid\")"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 5) \"_nea\")"));

            // ZOOM 0.01x (~11 units/px): APERTURE 10 (~110 units) hits (50,5) and even (50,50).
            Run(session, "ZOOM", "0.01x");
            Assert.Equal("10", Value(session, "(setvar \"APERTURE\" 10)"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(osnap '(50 5) \"_end\")"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 5) \"_mid\")"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 5) \"_nea\")"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 50) \"_nea\")"));

            Assert.Equal("50", Value(session, "(setvar \"APERTURE\" 50)"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(osnap '(50 5) \"_end\")"));

            // ZOOM Extents then ZOOM 100x (~0.0011 units/px): both APERTURE 10 and 50 (~0.055 units) miss (50,5).
            Run(session, "ZOOM", "E");
            Run(session, "ZOOM", "100x");
            Assert.Equal("10", Value(session, "(setvar \"APERTURE\" 10)"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_mid\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_nea\")"));

            Assert.Equal("50", Value(session, "(setvar \"APERTURE\" 50)"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_mid\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 5) \"_nea\")"));
        }

        [Fact]
        public void LispOsnap_UsesSquareApertureBoxAtViewScale_MatchingAutoCad2021()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", "0,0", "100,0", Enter);

            // VIEWSIZE 534 in 942x534 => exactly 1 drawing unit per pixel.
            Run(session, "ZOOM", "C", "50,0", "534");
            Assert.Equal("10", Value(session, "(setvar \"APERTURE\" 10)"));

            // Diagonal corner (109, 9) is 12.73 Euclidean > 10, but max(|dx|,|dy|) = 9 <= 10 -> hits (100, 0).
            Assert.Equal("(100.0 0.0 0.0)", Value(session, "(osnap '(109 9) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(112 0) \"_end\")"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 8) \"_nea\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 12) \"_nea\")"));

            Assert.Equal("20", Value(session, "(setvar \"APERTURE\" 20)"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 18) \"_nea\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 22) \"_nea\")"));

            Assert.Equal("50", Value(session, "(setvar \"APERTURE\" 50)"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(osnap '(50 48) \"_nea\")"));
            Assert.Equal("nil", Value(session, "(osnap '(50 52) \"_nea\")"));
        }

        [Fact]
        public void LispOsnap_ReturnsFarSnapPoints_WhenGeometryEntersApertureBox()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", "0,-50", "5000,-50", Enter);
            Run(session, "LINE", "0,-54", "5000,-50", Enter);
            Run(session, "CIRCLE", "200,0", "50");
            Run(session, "ZOOM", "C", "50,0", "534");
            Assert.Equal("10", Value(session, "(setvar \"APERTURE\" 10)"));

            // Both lines enter the 10-unit box around (0, -52); their intersection at (5000, -50) is 5000 units away.
            Assert.Equal("(5000.0 -50.0 0.0)", Value(session, "(osnap '(0 -52) \"_int\")"));
            Assert.Equal("nil", Value(session, "(osnap '(0 -35) \"_int\")"));

            // Circle rim enters the box at (250, 0) and (235.355, 35.355); center (200, 0) has no geometry within 10 units.
            Assert.Equal("(200.0 0.0 0.0)", Value(session, "(osnap '(250 0) \"_cen\")"));
            Assert.Equal("nil", Value(session, "(osnap '(200 0) \"_cen\")"));
            Assert.Equal("(200.0 50.0 0.0)", Value(session, "(osnap '(235.355 35.355) \"_qua\")"));
        }

        [Fact]
        public void CalInt_FindsIntersectionFarOutsideAperture_AtViewScaleAperture()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "0,-5", "100,5", Enter);
            Run(session, "LINE", "0,-50", "5000,-50", Enter);
            Run(session, "LINE", "0,-54", "5000,-50", Enter);
            Run(session, "ZOOM", "C", "50,0", "534");
            Value(session, "(setvar \"APERTURE\" 10)");

            // Both lines lie within 10 units of (20, 0) and (0, -50); intersections lie 30 and 5000 units away
            // (and the second line is ~3 and 4 units away, beyond PickAperture = 1.0, proving CAL int uses APERTURE).
            Run(session, "CAL", "int", P(20, 0));
            Assert.Equal("50,0,0", session.History.Last());

            Run(session, "CAL", "int", P(0, -50));
            Assert.Equal("5000,-50,0", session.History.Last());

            // With APERTURE 2 (2 units), line 2 is ~3 units from (20, 0) (miss) and ~1 unit from (40, 0) (hit).
            Value(session, "(setvar \"APERTURE\" 2)");
            Run(session, "CAL", "int", P(20, 0));
            Assert.Equal("Improper type of object picked.", session.History.Last());

            Run(session, P(40, 0));
            Assert.Equal("50,0,0", session.History.Last());
        }
    }
}
