using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The included angle of ARC and PLINE answered by a pick, measured in AutoCAD 2021: a pick below the base point gives
    /// 270 degrees counter-clockwise, not 90 degrees clockwise, and a negative angle typed stays clockwise.
    /// </summary>
    public sealed class ArcIncludedAnglePickTests
    {
        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        [Fact]
        public void ArcStartCentreAngle_PickedBelowTheCentre_MakesTheArcZeroTo270Degrees()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: ARC 100,0 C 0,0 A then the point 0,-100 gives (50 . 0.0) (51 . 4.71239).
            Run(session, "ARC", "100,0", "C", "0,0", "A", "0,-100");

            DxfArc arc = Assert.Single(All<DxfArc>(document.ModelSpace));
            Assert.Equal(0.0, arc.StartAngle, 6);
            Assert.Equal(1.5 * Math.PI, arc.EndAngle, 6);
        }

        [Fact]
        public void ArcStartCentreAngle_TypedMinus90_StaysClockwise()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: the same with -90 typed gives (50 . 4.71239) (51 . 0.0), 90 degrees clockwise from the start.
            Run(session, "ARC", "100,0", "C", "0,0", "A", "-90");

            DxfArc arc = Assert.Single(All<DxfArc>(document.ModelSpace));
            Assert.Equal(1.5 * Math.PI, arc.StartAngle, 6);
            Assert.Equal(0.0, arc.EndAngle, 6);
        }

        [Fact]
        public void ArcStartEndAngle_PickedBelowTheStart_MakesA270DegreeArc_AndTypedMinus90StaysClockwise()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: ARC 100,0 E 0,100 A then 100,-100 gives centre 100,100 and (50 . 4.71239) (51 . 3.14159);
            // -90 typed gives (50 . 3.14159) (51 . 4.71239).
            Run(session, "ARC", "100,0", "E", "0,100", "A", "100,-100");

            DxfArc picked = Assert.Single(All<DxfArc>(document.ModelSpace));
            Assert.Equal(1.5 * Math.PI, picked.StartAngle, 6);
            Assert.Equal(Math.PI, picked.EndAngle, 6);

            Run(session, "ARC", "100,0", "E", "0,100", "A", "-90");

            DxfArc typed = All<DxfArc>(document.ModelSpace).Last();
            Assert.Equal(Math.PI, typed.StartAngle, 6);
            Assert.Equal(1.5 * Math.PI, typed.EndAngle, 6);
        }

        [Fact]
        public void PlineArcAngle_PickedBelowThePoint_MakesA270DegreeArcSegment_AndTypedMinus90StaysClockwise()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: PLINE 100,0 A A then 100,-100 and the end 0,50 gives bulge 2.41421 (tan 270/4);
            // -90 typed gives -0.414214 (tan -90/4).
            Run(session, "PLINE", "100,0", "A", "A", "100,-100", "0,50", Enter);

            DxfPolyline picked = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(Math.Tan(1.5 * Math.PI / 4.0), picked.GetBulgeAt(0), 5);

            Run(session, "PLINE", "100,0", "A", "A", "-90", "0,50", Enter);

            DxfPolyline typed = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(Math.Tan(-0.5 * Math.PI / 4.0), typed.GetBulgeAt(0), 5);
        }

        [Fact]
        public void PlineArcCentreAngle_PickedBelowTheCentre_MakesA270DegreeArcSegment()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: PLINE 100,0 A CE 0,0 A then 0,-100 gives bulge 2.41421.
            Run(session, "PLINE", "100,0", "A", "CE", "0,0", "A", "0,-100", Enter);

            DxfPolyline pline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(Math.Tan(1.5 * Math.PI / 4.0), pline.GetBulgeAt(0), 5);
        }
    }
}
