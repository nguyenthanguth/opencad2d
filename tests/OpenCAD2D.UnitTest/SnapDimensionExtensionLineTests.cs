using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OSOPTIONS 4 as AutoCAD 2021 measures it: END takes no end of a dimension's extension line at its origin, DIMEXO from
    /// the point dimensioned; the far end, the middle and the nearest point of the line are taken still.
    /// </summary>
    public class SnapDimensionExtensionLineTests
    {
        private static CadCommandSession Dimensioned(string options, CadSnapModes mode, string typed)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "DIMEXO", "5", "DIMEXE", "3", "OSOPTIONS", options);
            Run(session, "DIMLINEAR", "0,0", "100,0", "50,40");
            Run(session, "LINE");
            session.SnapAperture = 2.0;
            session.SnapOverride = mode;
            Run(session, typed);
            return session;
        }

        private static GeoPoint2 Snapped(string options, CadSnapModes mode, string typed) =>
            Dimensioned(options, mode, typed).LastPoint;

        [Theory]
        [InlineData("0", "0,6")]
        [InlineData("3", "0,6")]
        public void WithoutBit4_EndTakesTheOriginEnd(string options, string typed)
        {
            Near(new GeoPoint2(0, 5), Snapped(options, CadSnapModes.Endpoint, typed), 1E-6);
        }

        [Fact]
        public void TheDefaultIsThree_SoEndTakesTheOriginEndUntilBit4IsSet()
        {
            Assert.Equal(3, Blank().OsnapOptions);
        }

        [Fact]
        public void WithBit4_EndTakesNoOriginEnd_ButTheFarEndAndTheMiddle()
        {
            // The end nearest is at the origin: no end of the dimension is taken, as AutoCAD 2021's (osnap) gives nil.
            CadCommandSession refused = Dimensioned("4", CadSnapModes.Endpoint, "0,6");
            Assert.Contains("No Endpoint found for specified point.", refused.History);
            Assert.Equal("Specify first point:", refused.PromptText);
            Near(new GeoPoint2(0, 43), Snapped("4", CadSnapModes.Endpoint, "0,42"), 1E-6);
            Near(new GeoPoint2(0, 24), Snapped("4", CadSnapModes.Midpoint, "0,23"), 1E-6);
            Near(new GeoPoint2(0, 6), Snapped("4", CadSnapModes.Nearest, "0.5,6"), 1E-6);
        }
    }
}
