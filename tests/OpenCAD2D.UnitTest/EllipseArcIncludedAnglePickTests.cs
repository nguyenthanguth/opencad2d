using System;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The included angle of an elliptical arc answered by a pick, measured in AutoCAD 2021: a pick below the centre gives 270
    /// degrees counter-clockwise, as -90 typed does.
    /// </summary>
    public sealed class EllipseArcIncludedAnglePickTests
    {
        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        [Fact]
        public void EllipseArcIncludedAngle_PickedBelowTheCentre_EndsAt270Degrees()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: ELLIPSE A C 0,0 100,0 50, start angle 0, I, then the point 0,-100 gives (41 . 0.0) (42 . 4.71239).
            Run(session, "ELLIPSE", "A", "C", "0,0", "100,0", "50", "0", "I", "0,-100");

            DxfEllipse arc = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Assert.Equal(0.0, arc.StartParam, 5);
            Assert.Equal(1.5 * Math.PI, arc.EndParam, 5);
        }

        [Fact]
        public void EllipseArcIncludedAngle_PickedBelowAndLeftOfTheCentre_EndsWhereAutoCadEndsIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: the same with the point -100,-100 gives (42 . 4.24874).
            Run(session, "ELLIPSE", "A", "C", "0,0", "100,0", "50", "0", "I", "-100,-100");

            DxfEllipse arc = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Assert.Equal(0.0, arc.StartParam, 5);
            Assert.Equal(4.24874, arc.EndParam, 4);
        }
    }
}
