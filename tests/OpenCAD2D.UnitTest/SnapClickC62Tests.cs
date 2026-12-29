using System;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A click on nothing after an object snap override at a prompt for a distance or an angle, refused with the prompt's own
    /// words as AutoCAD 2021's console refused a point typed there.
    /// </summary>
    public sealed class SnapClickC62Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void ARadiusClickedOnNothingUnderEnd_IsRefusedAndAskedAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(20, 20));
            string prompt = session.PromptText;
            session.SnapOverride = CadSnapModes.Endpoint;

            Assert.True(session.RefuseSnapClick());

            Assert.Contains("No Endpoint found for specified point.", session.History);
            Assert.Contains("Requires numeric radius, point on circumference, or \"D\".", session.History);
            Assert.Null(session.SnapOverride);
            Assert.Equal(prompt, session.PromptText);
            Run(session, "5");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AnAngleClickedOnNothingUnderEnd_IsRefused()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", "C", P(0, 0), P(10, 0), "A");
            session.SnapOverride = CadSnapModes.Endpoint;

            Assert.True(session.RefuseSnapClick());

            Assert.Contains("No Endpoint found for specified point.", session.History);
            Assert.True(session.IsRunning);
        }
    }
}
