using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>SCREENSIZE</c> through a viewport answers the viewport's pixels, as AutoCAD 2021's (accoreconsole, 2026-12-27: a
    /// viewport 250 by 200 in a paper view of 1.798 pixels to the unit reads 447 by 358, one larger than the screen 942 by 534).
    /// </summary>
    public sealed class ScreenSizeViewportTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        [Fact]
        public void InAViewportScreenSizeIsTheViewportsAndInPaperSpaceTheScreens()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "TILEMODE", "0");
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "ZOOM", "W", "0,0", "420,297");
            Run(session, "-VPORTS", "150,50", "400,250");
            Assert.Equal("(942.0 534.0)", Value(session, "(getvar \"SCREENSIZE\")"));

            Run(session, "MSPACE");

            // 250 by 200 at 534 pixels to 297 units.
            Assert.Equal("(449.0 359.0)", Value(session, "(getvar \"SCREENSIZE\")"));

            // A viewport larger than the screen reads the screen.
            Run(session, "PSPACE");
            Run(session, "ZOOM", "W", "200,100", "220,110");
            Run(session, "MSPACE");
            Assert.Equal("(942.0 534.0)", Value(session, "(getvar \"SCREENSIZE\")"));
        }
    }
}
