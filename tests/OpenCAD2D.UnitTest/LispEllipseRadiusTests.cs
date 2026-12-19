using System;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>vla-put-MajorRadius</c>, <c>vla-put-MinorRadius</c> and <c>vla-put-RadiusRatio</c> of an ellipse as AutoCAD 2021 answers
    /// them (feedback F-10, measured in acad.exe with <c>vlax-put-property</c> on ellipses made by <c>entmake</c>): a radius that
    /// would make the minor axis longer than the major is refused, and a change of a radius keeps the angles of an arc.
    /// </summary>
    public sealed class LispEllipseRadiusTests : IDisposable
    {
        private const string Refused = "Automation Error. General modeling failure";

        public void Dispose() => WaitingRoutines.EndAll();

        // An ellipse of 10 by 5 at (10, 20) whose major axis points along (8, 6): the arc from parameter 0.5 to 2, which is from
        // the angle 0.266646626938 to 2.312008668672 (AutoCAD's StartAngle and EndAngle for it).
        private static DxfEllipse Make(CadDocument doc, double ratio, bool whole)
        {
            doc = doc ?? throw new ArgumentNullException(nameof(doc));
            double span = whole ? 2.0 * Math.PI : 0.0;
            var ellipse = new DxfEllipse(
                new GeoPoint3(10, 20, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(8, 6, 0),
                ratio,
                whole ? 0.0 : Math.Atan(ratio * Math.Tan(0.5)),
                whole ? span : Math.Atan(ratio * Math.Tan(2.0)) + Math.PI
            );
            doc.Database.ModelSpace.AppendEntity(ellipse);
            return ellipse;
        }

        private static CadCommandSession Scene(DxfEllipse ellipse, CadDocument doc)
        {
            var session = new CadCommandSession(doc);
            session.Feed("(vl-load-com)");
            session.Feed("(setq ell (vlax-ename->vla-object (handent \"" + ellipse.Handle + "\")))");
            return session;
        }

        private static string Put(CadCommandSession session, string put) => session.Lisp.Run(put).Output;

        private static string Error(CadCommandSession session, string put)
        {
            string line = Put(session, put);
            Assert.StartsWith("; error: ", line);
            return line.Substring("; error: ".Length);
        }

        private static (DxfEllipse Ellipse, CadCommandSession Session) Arc(bool whole = false, double ratio = 0.5)
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf");
            DxfEllipse ellipse = Make(doc, ratio, whole);
            return (ellipse, Scene(ellipse, doc));
        }

        [Theory]
        [InlineData("(vla-put-MajorRadius ell 4.9999)")]
        [InlineData("(vla-put-MajorRadius ell 3.0)")]
        [InlineData("(vla-put-MajorRadius ell 0.5)")]
        [InlineData("(vla-put-MinorRadius ell 10.0001)")]
        [InlineData("(vla-put-MinorRadius ell 12.0)")]
        [InlineData("(vla-put-MinorRadius ell 25.0)")]
        public void ARadiusThatMakesTheMinorAxisLongerThanTheMajorOne_IsRefusedAndChangesNothing(string put)
        {
            foreach (bool whole in new[] { true, false })
            {
                (DxfEllipse ellipse, CadCommandSession session) = Arc(whole);
                GeoVector3 axis = ellipse.MajorAxis;
                double start = ellipse.StartParam;
                double end = ellipse.EndParam;

                Assert.Equal(Refused, Error(session, put));

                Assert.Equal(10.0, ellipse.MajorRadius, 9);
                Assert.Equal(5.0, ellipse.MinorRadius, 9);
                Assert.Equal(axis.X, ellipse.MajorAxis.X, 9);
                Assert.Equal(axis.Y, ellipse.MajorAxis.Y, 9);
                Assert.Equal(start, ellipse.StartParam, 9);
                Assert.Equal(end, ellipse.EndParam, 9);
            }
        }

        [Fact]
        public void AMajorRadiusShortOfTheMinorOne_IsRefused_ButAHairShortMakesACircle()
        {
            // AutoCAD refuses a minor radius over the major by more than 1E-7 of it (4.999999 and 10.000002 were measured refused, 4.9999999 and 10.0000009 taken), and below that makes the ellipse a circle.
            (DxfEllipse near, CadCommandSession nearSession) = Arc(whole: true);
            Assert.Equal(Refused, Error(nearSession, "(vla-put-MajorRadius ell 4.999999)"));
            Assert.Equal(10.0, near.MajorRadius, 9);

            (DxfEllipse inside, CadCommandSession insideSession) = Arc(whole: true);
            Put(insideSession, "(vla-put-MajorRadius ell 4.9999999)");
            Assert.Equal(4.9999999, inside.MajorRadius, 9);
            Assert.Equal(4.9999999, inside.MinorRadius, 9);
            Assert.Equal(1.0, inside.RadiusRatio, 12);

            (DxfEllipse minor, CadCommandSession minorSession) = Arc(whole: true);
            Assert.Equal(Refused, Error(minorSession, "(vla-put-MinorRadius ell 10.000002)"));
            Put(minorSession, "(vla-put-MinorRadius ell 10.0000009)");
            Assert.Equal(10.0, minor.MajorRadius, 9);
            Assert.Equal(10.0, minor.MinorRadius, 9);
            Assert.Equal(1.0, minor.RadiusRatio, 12);
        }

        [Fact]
        public void AMajorRadiusEqualToTheMinorOneAndAMinorRadiusEqualToTheMajorOne_MakeACircle()
        {
            (DxfEllipse major, CadCommandSession majorSession) = Arc();
            Put(majorSession, "(vla-put-MajorRadius ell 5.0)");
            Assert.Equal(5.0, major.MajorRadius, 9);
            Assert.Equal(1.0, major.RadiusRatio, 12);
            Assert.Equal(4.0, major.MajorAxis.X, 9);
            Assert.Equal(3.0, major.MajorAxis.Y, 9);

            (DxfEllipse minor, CadCommandSession minorSession) = Arc();
            Put(minorSession, "(vla-put-MinorRadius ell 10.0)");
            Assert.Equal(10.0, minor.MinorRadius, 9);
            Assert.Equal(1.0, minor.RadiusRatio, 12);
        }

        [Fact]
        public void AMajorRadiusAboveTheMinorOne_KeepsTheMinorRadiusAndTheAnglesOfTheArc()
        {
            (DxfEllipse ellipse, CadCommandSession session) = Arc();

            Put(session, "(vla-put-MajorRadius ell 20.0)");

            Assert.Equal(20.0, ellipse.MajorRadius, 9);
            Assert.Equal(5.0, ellipse.MinorRadius, 9);
            Assert.Equal(16.0, ellipse.MajorAxis.X, 9);
            Assert.Equal(12.0, ellipse.MajorAxis.Y, 9);
            // AutoCAD: StartAngle 0.266646626938 and EndAngle 2.312008668672 as before, StartParameter 0.829622754275 and
            // EndParameter 1.795752052554 now.
            Assert.Equal(0.266646626938, ellipse.StartAngle, 9);
            Assert.Equal(2.312008668672, ellipse.EndAngle, 9);
            Assert.Equal(0.829622754275, ellipse.StartParam, 9);
            Assert.Equal(1.795752052554, ellipse.EndParam, 9);
        }

        [Fact]
        public void AMinorRadiusBelowTheMajorOne_KeepsTheAnglesOfTheArc()
        {
            (DxfEllipse ellipse, CadCommandSession session) = Arc();

            Put(session, "(vla-put-MinorRadius ell 2.0)");

            Assert.Equal(10.0, ellipse.MajorRadius, 9);
            Assert.Equal(2.0, ellipse.MinorRadius, 9);
            Assert.Equal(0.2, ellipse.RadiusRatio, 12);
            // AutoCAD: the angles are kept, the parameters move to 0.938788081647 and 1.751854567104.
            Assert.Equal(0.266646626938, ellipse.StartAngle, 9);
            Assert.Equal(2.312008668672, ellipse.EndAngle, 9);
            Assert.Equal(0.938788081647, ellipse.StartParam, 9);
            Assert.Equal(1.751854567104, ellipse.EndParam, 9);
        }

        [Fact]
        public void ARadiusRatioBelowOne_KeepsTheParametersOfTheArcAndMovesItsAngles()
        {
            (DxfEllipse ellipse, CadCommandSession session) = Arc();

            Put(session, "(vla-put-RadiusRatio ell 0.25)");

            Assert.Equal(2.5, ellipse.MinorRadius, 9);
            Assert.Equal(0.5, ellipse.StartParam, 9);
            Assert.Equal(2.0, ellipse.EndParam, 9);
            Assert.Equal(0.135735824245, ellipse.StartAngle, 9);
            Assert.Equal(2.641625404105, ellipse.EndAngle, 9);
        }

        [Theory]
        [InlineData("1.0001", "Automation Error. Invalid input")]
        [InlineData("2.0", "Automation Error. Invalid input")]
        [InlineData("-0.5", "Automation Error. Invalid input")]
        [InlineData("0.0", "Automation Error. Degenerate geometry")]
        public void ARadiusRatioOutOfRange_IsRefusedWithAutoCadsMessage(string ratio, string message)
        {
            (DxfEllipse ellipse, CadCommandSession session) = Arc();

            Assert.Equal(message, Error(session, "(vla-put-RadiusRatio ell " + ratio + ")"));
            Assert.Equal(0.5, ellipse.RadiusRatio, 12);
        }

        [Fact]
        public void ARadiusRatioJustOverOne_IsTakenAsOne_AndOneMillionthOfOneIsNot()
        {
            // AutoCAD takes up to 1 + 1E-7 as 1 and refuses 1 + 1E-6 (and 1 + 2E-7).
            (DxfEllipse ellipse, CadCommandSession session) = Arc();

            Put(session, "(vla-put-RadiusRatio ell 1.0000001)");
            Assert.Equal(1.0, ellipse.RadiusRatio, 12);

            Assert.Equal("Automation Error. Invalid input", Error(session, "(vla-put-RadiusRatio ell 1.000001)"));
            Assert.Equal(1.0, ellipse.RadiusRatio, 12);
        }

        [Theory]
        [InlineData("(vla-put-MajorRadius ell 0.0)")]
        [InlineData("(vla-put-MajorRadius ell -1.0)")]
        [InlineData("(vla-put-MinorRadius ell 0.0)")]
        [InlineData("(vla-put-MinorRadius ell -1.0)")]
        public void ARadiusOfNoLengthOrLess_IsRefusedWithAutoCadsMessage(string put)
        {
            (DxfEllipse ellipse, CadCommandSession session) = Arc();

            Assert.Equal("Automation Error. Description was not provided.", Error(session, put));
            Assert.Equal(10.0, ellipse.MajorRadius, 9);
            Assert.Equal(5.0, ellipse.MinorRadius, 9);
        }

        [Theory]
        [InlineData("(vla-put-MajorRadius ell 3.0)", true)]
        [InlineData("(vla-put-MinorRadius ell 12.0)", true)]
        [InlineData("(vla-put-MajorRadius ell 0.0)", false)]
        [InlineData("(vla-put-MinorRadius ell -1.0)", false)]
        public void ARefusedPut_MarksTheDrawingModifiedAsAutoCadDoes_OnlyWhenTheEllipseWasOpened(
            string put,
            bool modified
        )
        {
            // AutoCAD 2021 (DBMOD read after vla-saveas of the drawing, then a refused put): General modeling failure, as
            // Invalid input for a ratio, leaves DBMOD at 1; a radius of 0 or less (Description was not provided) leaves it at 0.
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf");
            DxfEllipse ellipse = Make(doc, 0.5, true);
            CadCommandSession session = Scene(ellipse, doc);
            int changed = 0;
            doc.Changed += (_, _) => changed++;
            Assert.False(doc.IsModified);

            Error(session, put);

            Assert.Equal(modified, doc.IsModified);
            Assert.Equal(modified ? 1 : 0, changed);
            Assert.Equal(10.0, ellipse.MajorRadius, 9);
            Assert.Equal(5.0, ellipse.MinorRadius, 9);
        }

        [Fact]
        public void AMajorRadiusOnACircle_KeepsItsRadiusAsTheMinorOne()
        {
            (DxfEllipse ellipse, CadCommandSession session) = Arc(whole: true, ratio: 1.0);

            Assert.Equal(Refused, Error(session, "(vla-put-MajorRadius ell 7.0)"));

            Put(session, "(vla-put-MajorRadius ell 20.0)");
            Assert.Equal(20.0, ellipse.MajorRadius, 9);
            Assert.Equal(10.0, ellipse.MinorRadius, 9);
            Assert.Equal(0.5, ellipse.RadiusRatio, 12);
        }
    }
}
