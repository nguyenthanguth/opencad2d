using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Radius item of an arc's middle grip (fix3-fb2, CMD-24): a number typed at "Specify radius:" is the new radius, not a
    /// distance from the grip (50 typed on an arc of radius 20 makes radius 50, not 70), and a point picked is as far from the
    /// centre as the radius it makes. The arc A4 of <see cref="EditingDrawings.Plan"/> has radius 20 about (300, 0); its middle grip
    /// is 2 and stands at (314.14, 14.14).
    /// </summary>
    public sealed class GripRadiusTypedTests
    {
        private static CadCommandSession Started(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripAction("A4", 2, CadGripAction.Radius));
            return session;
        }

        [Fact]
        public void ANumberTypedAtTheRadiusPrompt_IsTheNewRadius_WhereverTheCursorIs()
        {
            CadDocument document = Plan();
            CadCommandSession session = Started(document);
            session.Cursor = P(340, 40);

            Run(session, "50");

            Assert.False(session.IsRunning);
            Assert.Equal(50.0, Entity<DxfArc>(document, "A4").Radius, 9);
            Near(P(300, 0), P(Entity<DxfArc>(document, "A4").Center.X, Entity<DxfArc>(document, "A4").Center.Y));
        }

        [Fact]
        public void ANumberTypedAtTheRadiusPrompt_IsTheNewRadiusWithTheCursorInsideTheArcToo()
        {
            CadDocument document = Plan();
            CadCommandSession session = Started(document);
            session.Cursor = P(305, 3);

            Run(session, "7.5");

            Assert.Equal(7.5, Entity<DxfArc>(document, "A4").Radius, 9);
        }

        [Fact]
        public void ANumberTypedWithCopy_MakesACopyOfThatRadius_AndTheOriginalKeepsItsOwn()
        {
            CadDocument document = Plan();
            CadCommandSession session = Started(document);
            int before = document.Database.ModelSpace.OfType<DxfArc>().Count(a => !a.IsErased);
            session.Cursor = P(340, 40);

            Run(session, "Copy");
            Run(session, "50");
            Run(session, Esc);

            Assert.Equal(20.0, Entity<DxfArc>(document, "A4").Radius, 9);
            Assert.Equal(before + 1, document.Database.ModelSpace.OfType<DxfArc>().Count(a => !a.IsErased));
            Assert.Contains(document.Database.ModelSpace.OfType<DxfArc>().Where(a => !a.IsErased), a =>
                Math.Abs(a.Radius - 50.0) < 1E-9 && Math.Abs(a.StartAngle) < 1E-9
            );
        }

        [Fact]
        public void ARadiusOfNoSizeTyped_IsRefusedAndAsksAgain_AndTheArcIsAsItWas()
        {
            CadDocument document = Plan();
            CadCommandSession session = Started(document);
            session.Cursor = P(340, 40);

            Run(session, "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Run(session, "-5");
            Assert.True(session.IsRunning);
            Assert.Equal(20.0, Entity<DxfArc>(document, "A4").Radius, 9);

            Run(session, "30");
            Assert.False(session.IsRunning);
            Assert.Equal(30.0, Entity<DxfArc>(document, "A4").Radius, 9);
        }

        [Fact]
        public void APointPickedAtTheRadiusPrompt_MakesTheRadiusItIsFromTheCentre_WithOrWithoutABasePoint()
        {
            CadDocument document = Plan();
            CadCommandSession session = Started(document);

            Run(session, P(300, 35));
            Assert.Equal(35.0, Entity<DxfArc>(document, "A4").Radius, 9);

            document = Plan();
            session = Started(document);

            // The base point (10, 10) and the point (10, 45) are 35 up from one another, so the grip (314.14, 14.14) goes to
            // (314.14, 49.14), which is sqrt(14.14^2 + 49.14^2) from the centre.
            Run(session, "Base point", P(10, 10), P(10, 45));

            double grip = 20.0 * Math.Sqrt(0.5);
            Assert.Equal(
                Math.Sqrt(grip * grip + (grip + 35.0) * (grip + 35.0)),
                Entity<DxfArc>(document, "A4").Radius,
                9
            );
        }
    }
}
