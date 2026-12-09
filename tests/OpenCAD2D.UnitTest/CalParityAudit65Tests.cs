using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit65 (CAL, 'CAL, QuickCalc, and AutoLISP <c>(cal)</c>), organized by audit65 row.
    /// </summary>
    public class CalParityAudit65Tests
    {
        private static string Eval(string expression, CadCommandSession session = null) =>
            CadCalculator.Evaluate(expression, Array.Empty<CadCalcValue>(), session).ToString();

        private static string Refused(string expression, CadCommandSession session = null) =>
            Assert
                .Throws<CadCalcException>(() =>
                    CadCalculator.Evaluate(expression, Array.Empty<CadCalcValue>(), session)
                )
                .Message;

        private static CadCommandSession SessionWithUcsAndAngles(
            GeoPoint3 origin,
            double zRotationRad,
            GeoPoint3 lastPointUcs,
            double angbaseRad = 0.0,
            bool angdirCw = false
        )
        {
            CadDocument doc = Blank();
            double cos = Math.Cos(zRotationRad);
            double sin = Math.Sin(zRotationRad);
            var ucs = new CadUcs(origin, new GeoVector3(cos, sin, 0.0), new GeoVector3(-sin, cos, 0.0));
            doc.Ucs.SetCurrent(ucs);
            doc.Database.Angbase = angbaseRad;
            doc.Database.Angdir = angdirCw;
            CadCommandSession session = Session(doc);
            session.SetLastPoint(ucs.ToWorld(lastPointUcs));
            return session;
        }

        #region Group 1 — Numbers, units, and syntax (rows 2, 3, 5, 12, 14, 15, 16, 20, 21, 22, 23)

        // Row 2: Polar, cylindrical, spherical, relative (@), WCS (*), relative WCS (@*), bare @, ANGBASE/ANGDIR.
        [Fact]
        public void Row02_Vectors_PolarCylindricalSphericalRelativeAndWcs()
        {
            CadCommandSession session = Session(Blank());
            session.SetLastPoint(new GeoPoint3(10.0, 20.0, 30.0));

            CadCalcValue polar = CadCalculator.Evaluate("[10<45]", Array.Empty<CadCalcValue>(), session);
            Assert.True(polar.IsVector);
            Assert.Equal(7.07106781, polar.X, 6);
            Assert.Equal(7.07106781, polar.Y, 6);
            Assert.Equal(0.0, polar.Z, 9);

            CadCalcValue cyl = CadCalculator.Evaluate("[10<45,5]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(7.07106781, cyl.X, 6);
            Assert.Equal(7.07106781, cyl.Y, 6);
            Assert.Equal(5.0, cyl.Z, 9);

            CadCalcValue sph = CadCalculator.Evaluate("[10<45<30]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(6.12372436, sph.X, 6);
            Assert.Equal(6.12372436, sph.Y, 6);
            Assert.Equal(5.0, sph.Z, 6);

            Assert.Equal("10,20,30", Eval("@", session));
            Assert.Equal("10,20,30", Eval("[@]", session));
            Assert.Equal("15,26,30", Eval("[@5,6]", session));
            Assert.Equal("15,26,37", Eval("[@5,6,7]", session));
            Assert.Equal("10,26,30", Eval("[@,6]", session));
            Assert.Equal("10,20,35", Eval("[@,,5]", session));
            Assert.Equal("15,20,30", Eval("[@5]", session));
            Assert.Equal("0,0,0", Eval("[<45]", session));
            Assert.Equal("10,0,0", Eval("[10<]", session));
            Assert.Equal("10,20,30", Eval("[@<45]", session));

            CadCalcValue relPolar = CadCalculator.Evaluate("[@10<90]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(10.0, relPolar.X, 6);
            Assert.Equal(30.0, relPolar.Y, 6);
            Assert.Equal(30.0, relPolar.Z, 6);

            CadCalcValue relCyl = CadCalculator.Evaluate("[@10<90,5]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(10.0, relCyl.X, 6);
            Assert.Equal(30.0, relCyl.Y, 6);
            Assert.Equal(35.0, relCyl.Z, 6);

            Assert.Equal("Vector components must be real numbers", Refused("[*@5,6]", session));
            Assert.Equal("Wrong syntax of vector, maybe ']' missing", Refused("[10<45<30,5]", session));
            Assert.Equal("Wrong syntax of vector, maybe ']' missing", Refused("[10<45,5,6]", session));
            Assert.Equal("Wrong syntax of point (vector)", Refused("[10,20<30]", session));
            Assert.Equal("Wrong syntax of expression", Refused("1@2", session));
        }

        [Fact]
        public void Row02_Vectors_WcsAndRelativeWcsUnderRotatedUcsAndAngbaseAngdir()
        {
            // UCS Origin (10,20,5) Z 90, LASTPOINT (1,2,3) in UCS, ANGBASE=90deg, ANGDIR=CW(1).
            CadCommandSession session = SessionWithUcsAndAngles(
                new GeoPoint3(10.0, 20.0, 5.0),
                Math.PI / 2.0,
                new GeoPoint3(1.0, 2.0, 3.0),
                Math.PI / 2.0,
                angdirCw: true
            );

            CadCalcValue wcsOrigin = CadCalculator.Evaluate("[*10,20,5]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(0.0, wcsOrigin.X, 9);
            Assert.Equal(0.0, wcsOrigin.Y, 9);
            Assert.Equal(0.0, wcsOrigin.Z, 9);

            CadCalcValue relWcsX = CadCalculator.Evaluate("[@*1,0,0]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(1.0, relWcsX.X, 9);
            Assert.Equal(1.0, relWcsX.Y, 9);
            Assert.Equal(3.0, relWcsX.Z, 9);

            CadCalcValue relWcsY = CadCalculator.Evaluate("[@*0,1,0]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(2.0, relWcsY.X, 9);
            Assert.Equal(2.0, relWcsY.Y, 9);
            Assert.Equal(3.0, relWcsY.Z, 9);

            // Polar obeys ANGBASE=90, ANGDIR=1: 0 deg -> +Y (0,10,0); 90 deg -> +X (10,0,0).
            CadCalcValue p0 = CadCalculator.Evaluate("[10<0]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(0.0, p0.X, 9);
            Assert.Equal(10.0, p0.Y, 9);
            Assert.Equal(0.0, p0.Z, 9);

            CadCalcValue p90 = CadCalculator.Evaluate("[10<90]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(10.0, p90.X, 9);
            Assert.Equal(0.0, p90.Y, 9);
            Assert.Equal(0.0, p90.Z, 9);

            // Cylindrical also obeys ANGBASE/ANGDIR; spherical does not (measured in AutoCAD 2021).
            CadCalcValue c0 = CadCalculator.Evaluate("[10<0,5]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(0.0, c0.X, 9);
            Assert.Equal(10.0, c0.Y, 9);
            Assert.Equal(5.0, c0.Z, 9);

            CadCalcValue s0 = CadCalculator.Evaluate("[10<0<30]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(8.66025404, s0.X, 6);
            Assert.Equal(0.0, s0.Y, 9);
            Assert.Equal(5.0, s0.Z, 6);
        }

        // Row 3: Feet-inches, DMS, radians, grads, surveyor bearings, and cardinal N/S/E/W.
        [Theory]
        [InlineData("1'", "12")]
        [InlineData("1.5'", "18")]
        [InlineData("1'6\"", "18")]
        [InlineData("1'-6\"", "18")]
        [InlineData("1' 6\"", "18")]
        [InlineData("1' - 6\"", "6")]
        [InlineData("1' -6\"", "6")]
        [InlineData("1'- 6\"", "6")]
        [InlineData("1' -6-1/2\"", "5.5")]
        [InlineData("1'- 6-1/2\"", "5.5")]
        [InlineData("1' 6-1/2\"", "18.5")]
        [InlineData("1'6-1/2\"", "18.5")]
        [InlineData("1'-6-1/2\"", "18.5")]
        [InlineData("1'6 1/2\"", "18.5")]
        [InlineData("1'-6 1/2\"", "18.5")]
        [InlineData("1'-1/2\"", "12.5")]
        [InlineData("1'1/2\"", "12.5")]
        [InlineData("1'2.5\"", "14.5")]
        [InlineData("1'-6.5\"", "18.5")]
        [InlineData("-1'6\"", "-18")]
        [InlineData("2\"+3\"", "5")]
        [InlineData("1/2\"", "0.5")]
        [InlineData("1-1/2\"", "0.5")]
        [InlineData("1'-6", "6")]
        [InlineData("1'-1/2", "11.5")]
        [InlineData("2*3/4\"", "1.5")]
        [InlineData("1'6\"*2", "36")]
        [InlineData("45d", "45")]
        [InlineData("45D", "45")]
        [InlineData("45d30'", "45.5")]
        [InlineData("45d30'15\"", "45.5041667")]
        [InlineData("45d15\"", "45.0041667")]
        [InlineData("-45d30'", "-45.5")]
        [InlineData("1r", "57.2957795")]
        [InlineData("1R", "57.2957795")]
        [InlineData("100g", "90")]
        [InlineData("100G", "90")]
        [InlineData("1e2d", "100")]
        [InlineData("1e2g", "90")]
        [InlineData("N45dE", "45")]
        [InlineData("n45d30'e", "44.5")]
        [InlineData("N45E", "45")]
        [InlineData("N 45d E", "45")]
        [InlineData("N95dE", "355")]
        [InlineData("S30dW", "240")]
        [InlineData("N45d30'W", "135.5")]
        [InlineData("S45d30'E", "315.5")]
        [InlineData("N0dE", "90")]
        [InlineData("E", "0")]
        [InlineData("N", "90")]
        [InlineData("W", "180")]
        [InlineData("S", "270")]
        public void Row03_FeetInchesAnglesAndSurveyorDirections(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression));
        }

        [Theory]
        [InlineData("1 1/2\"", "Wrong syntax of expression")]
        [InlineData("1'6", "Wrong syntax of expression")]
        [InlineData("1'  6\"", "Wrong syntax of expression")]
        [InlineData("1'\t6\"", "Wrong syntax of expression")]
        [InlineData("N-10dE", "Wrong syntax of expression")]
        [InlineData("NE", "AutoLISP variable NE has no value")]
        [InlineData("E(1)", "Wrong syntax of expression")]
        public void Row03_InvalidFeetInchesAndBearings_AreRefused(string expression, string expectedError)
        {
            Assert.Equal(expectedError, Refused(expression));
        }

        // Row 5: Cross product operator '&'.
        [Theory]
        [InlineData("[1,0,0]&[0,1,0]", "0,0,1")]
        [InlineData("[1,2,3]&[4,5,6]", "-3,6,-3")]
        [InlineData("[1,0,0]*2&[0,1,0]", "0,0,2")]
        [InlineData("[1,0,0]&[0,1,0]*2", "0,0,2")]
        [InlineData("[1,0,0]&[0,1,0]*[0,0,1]", "1")]
        [InlineData("[1,2,3]&[4,5,6]+[1,1,1]", "-2,7,-2")]
        public void Row05_CrossProductOperator(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression));
        }

        [Theory]
        [InlineData("1&2")]
        [InlineData("[1,2]&2")]
        [InlineData("2&[1,2]")]
        [InlineData("[1,0,0]&2*[0,1,0]")]
        public void Row05_CrossProductOperator_RequiresVectors(string expression)
        {
            Assert.Equal("Operator '&' requires vector operands", Refused(expression));
        }

        // Row 12: Small scientific values < 1e-12 are not clamped to 0.
        [Theory]
        [InlineData("1e-12", "1e-12")]
        [InlineData("1e-13", "1e-13")]
        [InlineData("1e-15", "1e-15")]
        [InlineData("-1e-13", "-1e-13")]
        [InlineData("1e-16", "1e-16")]
        [InlineData("[1e-16,1e-12,1e-5]", "1e-16,1e-12,1e-05")]
        public void Row12_SmallValuesBelow1eMinus12_ArePreservedInToStringAndToTyped(string expression, string expected)
        {
            CadCalcValue val = CadCalculator.Evaluate(expression);
            Assert.Equal(expected, val.ToString());
            Assert.NotEqual("0", val.ToTyped());
            Assert.NotEqual("0", val.ToInput());
        }

        [Fact]
        public void Row12_CancellationAndTangQuadrants_PrintZeroWhileSmallValuesStay()
        {
            foreach (
                string zeroExpr in new[]
                {
                    "tang(180)",
                    "tang(360)",
                    "tang(-180)",
                    "tang(540)",
                    "1-0.9-0.1",
                    "0.3-0.2-0.1",
                    "0.7-0.6-0.1",
                    "2-1.9-0.1",
                    "10-9.9-0.1",
                    "1-0.9999999999999999",
                    "0.5-0.4999999999999999",
                }
            )
            {
                CadCalcValue val = CadCalculator.Evaluate(zeroExpr);
                Assert.Equal("0", val.ToString());
                Assert.Equal("0", val.ToTyped());
                Assert.Equal(0.0, val.Number);
            }

            Assert.Equal("1", Eval("tang(45)"));

            // Cancellation differences that AutoCAD 2021 rounds to exact 0.1 (q.out, r.out).
            foreach (string tenthExpr in new[] { "1-0.9", "0.3-0.2", "0.7-0.6", "2-1.9", "10-9.9" })
            {
                Assert.Equal(0.1, CadCalculator.Evaluate(tenthExpr).Number);
            }

            // Non-cancelling sums/differences stay unrounded IEEE doubles, so subtracting the literal keeps
            // AutoCAD 2021's residual (p.out, q.out, r.out).
            Assert.Equal(0.3 - 0.1, CadCalculator.Evaluate("0.3-0.1").Number);
            Assert.Equal(0.1 + 0.2, CadCalculator.Evaluate("0.1+0.2").Number);
            Assert.Equal(0.4 - 0.1, CadCalculator.Evaluate("0.4-0.1").Number);
            Assert.Equal("-2.77555756e-17", Eval("0.3-0.1-0.2"));
            Assert.Equal("5.55111512e-17", Eval("0.1+0.2-0.3"));
            Assert.Equal("-2.77555756e-17", Eval("0.09999999999999998-0.1"));
            Assert.Equal("-2.77555756e-17", Eval("0.19999999999999998-0.2"));
            Assert.Equal("0,-2.77555756e-17,0", Eval("[1,0.3,0]-[1,0.1,0]-[0,0.2,0]"));

            Assert.Equal("0,0,0", Eval("[1,0,0]-[0.9,0,0]-[0.1,0,0]"));
            Assert.Equal("1e-16", Eval("1e-16+0"));
            Assert.Equal("1e-16", Eval("1e-16-0"));
            Assert.Equal("2e-17", Eval("1e-17+1e-17"));
            Assert.Equal("1.11022302e-15", Eval("1+1e-15-1"));
            Assert.Equal("3.99680289e-15", Eval("1+4e-15-1"));
            // AutoCAD 2021 keeps 9.547918011776346E-15 here (rev3-ca65 s.out); rounding it to 1e-14 was wrong.
            Assert.Equal(1 + 9.5e-15 - 1, CadCalculator.Evaluate("1+9.5e-15-1").Number);

            // Note on extra probed edge quirks outside the compact Sum rule: AutoCAD 2021 gives 0 for
            // 0.1-0.0999999999999999 and 1.0061396e-16 for 0.01-0.0099999999999999; neither is pinned here.

            // Polar [10<0] under ANGBASE=90 keeps cosine's ~6.123e-16 rounding (not a +/- cancellation).
            CadCommandSession session = SessionWithUcsAndAngles(
                GeoPoint3.Origin,
                0.0,
                GeoPoint3.Origin,
                Math.PI / 2.0,
                angdirCw: true
            );
            CadCalcValue polar = CadCalculator.Evaluate("[10<0]", Array.Empty<CadCalcValue>(), session);
            Assert.InRange(polar.X, 6.0E-16, 6.2E-16);
            Assert.StartsWith("6.123", polar.ToString(), StringComparison.Ordinal);
            Assert.EndsWith("e-16,10,0", polar.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public void Row02_TurnedUcs_PreservesTinyCoordinatesInU2wW2uAndRelativeWcs()
        {
            CadCommandSession session = SessionWithUcsAndAngles(
                GeoPoint3.Origin,
                Math.PI / 2.0,
                GeoPoint3.Origin,
                0.0,
                angdirCw: false
            );

            CadCalcValue u2w = CadCalculator.Evaluate("u2w([1e-15,0,0])", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(0.0, u2w.X);
            Assert.InRange(u2w.Y, 0.999999E-15, 1.000001E-15);
            Assert.Equal(0.0, u2w.Z);
            Assert.Equal("0,1e-15,0", u2w.ToString());

            CadCalcValue w2u = CadCalculator.Evaluate("w2u([1e-15,0,0])", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(0.0, w2u.X);
            Assert.InRange(w2u.Y, -1.000001E-15, -0.999999E-15);
            Assert.Equal(0.0, w2u.Z);
            Assert.Equal("0,-1e-15,0", w2u.ToString());

            CadCalcValue relWcs = CadCalculator.Evaluate("[@*1e-15,0,0]", Array.Empty<CadCalcValue>(), session);
            Assert.Equal(0.0, relWcs.X);
            Assert.InRange(relWcs.Y, -1.000001E-15, -0.999999E-15);
            Assert.Equal(0.0, relWcs.Z);
            Assert.Equal("0,-1e-15,0", relWcs.ToString());
        }

        // Row 14: Power '^' accepts real-typed integral exponents on negative bases and returns 0 for 0^0 and 0^-1.
        [Theory]
        [InlineData("(-2)^2.0", "4")]
        [InlineData("(-2)^3.0", "-8")]
        [InlineData("(-2)^(4/2)", "4")]
        [InlineData("0^0", "0")]
        [InlineData("0^-1", "0")]
        public void Row14_PowerOperator_IntegralRealExponentAndZeroBase(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression));
        }

        // Row 15: 32-bit integer overflow in +, -, *, literal (no trailing '!').
        [Theory]
        [InlineData("2147483648")]
        [InlineData("-2147483648")]
        [InlineData("2147483647+1")]
        [InlineData("2000000000+2000000000")]
        [InlineData("100000*100000")]
        [InlineData("-2147483648-1")]
        public void Row15_IntegerOverflow_ThrowsWithoutExclamation(string expression)
        {
            Assert.Equal("Integer numbers must be between 2147483647 and -2147483648", Refused(expression));
        }

        // Row 16: Consecutive unary signs are refused.
        [Theory]
        [InlineData("--5")]
        [InlineData("-+5")]
        [InlineData("+-5")]
        [InlineData("++5")]
        public void Row16_ConsecutiveUnarySigns_AreRefused(string expression)
        {
            Assert.Equal("Wrong syntax of expression", Refused(expression));
        }

        // Row 20: asin/acos clamp (1, 1.1], and sqr/abs always return real.
        [Fact]
        public void Row20_AsinAcosClampAndSqrAbsReturnReal()
        {
            Assert.Equal("90", Eval("asin(1.0001)"));
            Assert.Equal("90", Eval("asin(1.1)"));
            Assert.Equal("-90", Eval("asin(-1.1)"));
            Assert.Equal("0", Eval("acos(1.1)"));
            Assert.Equal("180", Eval("acos(-1.1)"));
            Assert.Equal("Argument to ASIN, ACOS must be between -1 and 1", Refused("asin(1.1001)"));
            Assert.Equal("Argument to ASIN, ACOS must be between -1 and 1", Refused("acos(-1.1001)"));

            CadCalcValue sqr3 = CadCalculator.Evaluate("sqr(3)");
            Assert.False(sqr3.IsInteger);
            Assert.Equal(9.0, sqr3.Number, 9);

            CadCalcValue abs3 = CadCalculator.Evaluate("abs(-3)");
            Assert.False(abs3.IsInteger);
            Assert.Equal(3.0, abs3.Number, 9);

            CadCalcValue sum = CadCalculator.Evaluate("sqr(3)+2147483647");
            Assert.False(sum.IsInteger);
            Assert.Equal(2147483656.0, sum.Number, 1);
        }

        // Row 21: trunc checks input x range before truncating.
        [Theory]
        [InlineData("trunc(2147483647.9)")]
        [InlineData("trunc(-2147483648.9)")]
        [InlineData("trunc(2147483647.1)")]
        [InlineData("trunc(-2147483648.1)")]
        public void Row21_TruncChecksInputRangeBeforeTruncating(string expression)
        {
            Assert.Equal("Argument to ROUND and TRUNC must be between 2147483647 and -2147483648", Refused(expression));
        }

        // Row 22: 8 syntax and identifier error messages.
        [Theory]
        [InlineData("foo(1)", "AutoLISP variable FOO has no value")]
        [InlineData("undefvar", "AutoLISP variable UNDEFVAR has no value")]
        [InlineData("pi(1)", "Wrong syntax of expression")]
        [InlineData("()", "Wrong syntax of expression")]
        [InlineData("1.2.3", "Wrong syntax of expression")]
        [InlineData("1e", "Wrong real number exponent")]
        [InlineData("1e+", "Wrong real number exponent")]
        [InlineData("1e-", "Wrong real number exponent")]
        [InlineData("[1,2", "Wrong syntax of vector, maybe ',' missing")]
        [InlineData("cvunit()", "Wrong syntax of expression")]
        public void Row22_SyntaxAndIdentifierErrorMessages(string expression, string expected)
        {
            Assert.Equal(expected, Refused(expression));
        }

        // Row 23: Function signature error messages ('Use ...' and 'requires one argument').
        [Theory]
        [InlineData("sin(1,2)", "Function SIN requires one argument")]
        [InlineData("abs(1,2)", "Function ABS requires one argument")]
        [InlineData("dist", "Use DIST(p1,p2)")]
        [InlineData("dist()", "Use DIST(p1,p2)")]
        [InlineData("dist(1,2)", "Use DIST(p1,p2)")]
        [InlineData("dist([1,2],[3,4],[5,6])", "Use DIST(p1,p2)")]
        [InlineData("ang", "Use ANG(v), ANG(p1,p2), ANG(apex,p1,p2), ANG(apex,p1,p2,p)")]
        [InlineData("ang()", "Use ANG(v), ANG(p1,p2), ANG(apex,p1,p2), ANG(apex,p1,p2,p)")]
        [InlineData("ang(1)", "Use ANG(v), ANG(p1,p2), ANG(apex,p1,p2), ANG(apex,p1,p2,p)")]
        [InlineData("ang([1,2],3)", "Use ANG(v), ANG(p1,p2), ANG(apex,p1,p2), ANG(apex,p1,p2,p)")]
        [InlineData("ill", "Use ILL(p1,p2,p3,p4)")]
        [InlineData("ill(1,2,3,4)", "Use ILL(p1,p2,p3,p4)")]
        [InlineData("ilp", "Use ILP(p1,p2,p3,p4,p5)")]
        [InlineData("vec", "Use VEC(FromPt,ToPt)")]
        [InlineData("vec1", "Use VEC1(FromPt,ToPt)")]
        [InlineData("dpl", "Use DPL(p,p1,p2)")]
        [InlineData("dpp", "Use DPP(p,p1,p2,p3)")]
        [InlineData("plt", "Use PLT(p1,p2,t)")]
        [InlineData("pld", "Use PLD(p1,p2,dist)")]
        [InlineData("cvunit", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,inch)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,inch,mm,extra)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("nor(1)", "Use NOR, NOR(v), NOR(p1,p2), NOR(p1,p2,p3)")]
        [InlineData("nor([1,2],[3,4],[5,6],[7,8])", "Use NOR, NOR(v), NOR(p1,p2), NOR(p1,p2,p3)")]
        public void Row23_FunctionSignatureErrorMessages(string expression, string expected)
        {
            Assert.Equal(expected, Refused(expression));
        }

        #endregion

        #region Group 2 — Functions (rows 1, 7, 8, 9, 17, 18, 24, 26)

        // Row 1: 3-arg ang(apex,p1,p2) is 2D XY counter-clockwise 0..360 with 2D coincide check.
        [Theory]
        [InlineData("ang([0,0],[1,0],[0,1])", "90")]
        [InlineData("ang([0,0],[0,1],[1,0])", "270")]
        [InlineData("ang([0,0,0],[1,0,10],[0,1,20])", "90")]
        [InlineData("ang([0,0,0],[1,0,0],[-1,0,0])", "180")]
        [InlineData("ang([0,0,0],[1,0,0],[2,0,0])", "0")]
        public void Row01_Ang3Arg_2DCounterClockwiseXY(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression));
        }

        [Theory]
        [InlineData("ang([0,0,0],[1,0,0],[0,0,1])")]
        [InlineData("ang([0,0,0],[0,0,0],[1,0,0])")]
        [InlineData("ang([0,0,0],[1,0,0],[0,0,0])")]
        [InlineData("ang([0,0,0],[1,0,0],[1,0,0])")]
        [InlineData("ang([0,0,0],[1,0,0],[1,0,5])")]
        public void Row01_Ang3Arg_2DCoincideError(string expression)
        {
            Assert.Equal("The 2D points in ANG(apex,p1,p2) function coincide", Refused(expression));
        }

        // Row 7: Interactive 0-arg nor and nor() pick circle, arc, or polyline and return unit normal in UCS.
        [Fact]
        public void Row07_InteractiveNor_PromptsPicksNormalInUcsAndRefusesLineOrMiss()
        {
            Assert.Single(CadCalculator.Inputs("nor"));
            Assert.Equal(">> Select circle, arc or polyline for NOR function", CadCalculator.Inputs("nor")[0].Prompt);
            Assert.Single(CadCalculator.Inputs("nor()"));
            Assert.Equal(">> Select circle, arc or polyline for NOR function", CadCalculator.Inputs("nor()")[0].Prompt);

            // Plan has A1 line (0,0)-(100,0), A3 circle at (200,0) R=10, A4 arc at (300,0) R=20, A5 polyline.
            CadCommandSession session = Session(Plan());
            session.SetLastPoint(new GeoPoint3(1.0, 2.0, 3.0));
            Run(session, "CAL", "nor");
            Assert.Equal(">> Select circle, arc or polyline for NOR function:", session.PromptText);

            // Pick line -> refused; pick miss -> refused; pick circle -> 0,0,1; LASTPOINT unchanged.
            Run(session, P(40, 0));
            Assert.Equal("Improper type of object picked.", session.History.Last());
            Assert.Equal(">> Select circle, arc or polyline for NOR function:", session.PromptText);

            Run(session, P(999, 999));
            Assert.Equal("No object picked.", session.History.Last());
            Assert.Equal(">> Select circle, arc or polyline for NOR function:", session.PromptText);

            Run(session, P(210, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("0,0,1", session.History.Last());
            Assert.Equal(new GeoPoint3(1.0, 2.0, 3.0), session.LastPoint3);

            // nor() works the same on arc and polyline.
            Run(session, "CAL", "nor()", P(320, 0));
            Assert.Equal("0,0,1", session.History.Last());

            // Under a Z-rotated 90deg UCS, a tilted circle's WCS normal (0.6,0,0.8) projects to (0,-0.6,0.8).
            DxfDatabase tiltedDb = CadTemplate.CreateMetric();
            tiltedDb.ModelSpace.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0.6, 0.0, 0.8), 10.0));
            CadDocument tiltedDoc = CadDocument.From(tiltedDb, "tilted.dxf");
            var ucsZ90 = new CadUcs(GeoPoint3.Origin, new GeoVector3(0.0, 1.0, 0.0), new GeoVector3(-1.0, 0.0, 0.0));
            tiltedDoc.Ucs.SetCurrent(ucsZ90);
            CadCommandSession tiltedSession = Session(tiltedDoc);
            // Rim point in WCS is (0, 10, 0); pass pick in WCS via P(0, 10).
            Run(tiltedSession, "CAL", "nor", P(0, 10));
            Assert.Equal("0,-0.6,0.8", tiltedSession.History.Last());
        }

        // Row 8: xzof and yzof vector component functions.
        [Theory]
        [InlineData("xzof([1,2,3])", "1,0,3")]
        [InlineData("yzof([1,2,3])", "0,2,3")]
        public void Row08_XzofAndYzof_ExtractComponents(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression));
        }

        [Theory]
        [InlineData("xzof", "Function XZof requires one argument")]
        [InlineData("xzof()", "Function XZof requires one argument")]
        [InlineData("xzof([1,2,3],[4,5,6])", "Function XZof requires one argument")]
        [InlineData("xzof(1)", "Function XZof requires vector argument")]
        [InlineData("yzof", "Function YZof requires one argument")]
        [InlineData("yzof()", "Function YZof requires one argument")]
        [InlineData("yzof([1,2,3],[4,5,6])", "Function YZof requires one argument")]
        [InlineData("yzof(1)", "Function YZof requires vector argument")]
        public void Row08_XzofAndYzof_ErrorMessages(string expression, string expected)
        {
            Assert.Equal(expected, Refused(expression));
        }

        // Rows 9 & 26: cvunit reuses LispUnitTable, supports vectors and full unit categories, no quote stripping, exact rejections.
        [Theory]
        [InlineData("cvunit([1,2,3],inch,mm)", "25.4,50.8,76.2")]
        [InlineData("cvunit([1,2],ft,in)", "12,24,0")]
        [InlineData("cvunit([0,100],celsius,fahrenheit)", "32,212,32")]
        [InlineData("cvunit(1,sq_ft,sq_in)", "144")]
        [InlineData("cvunit(1,sq_inch,sq_mm)", "645.16")]
        [InlineData("cvunit(1,sq_foot,sq_inch)", "144")]
        [InlineData("cvunit(1,sq_yard,sq_foot)", "9")]
        [InlineData("cvunit(1,sq_meter,sq_centimeter)", "10000")]
        [InlineData("cvunit(1,sq_kilometer,sq_meter)", "1000000")]
        [InlineData("cvunit(1,sq_millimetre,sq_mm)", "1")]
        [InlineData("cvunit(1,square_inches,square_mms)", "645.16")]
        [InlineData("cvunit(1,square_feet,square_inches)", "144")]
        [InlineData("cvunit(1,square_yards,square_ft)", "9")]
        [InlineData("cvunit(1,square foot,square inch)", "144")]
        [InlineData("cvunit(1,cu_ft,cu_in)", "1728")]
        [InlineData("cvunit(1,cu_inch,cu_mm)", "16387.064")]
        [InlineData("cvunit(1,cu_foot,cu_inch)", "1728")]
        [InlineData("cvunit(1,cubic_feet,cubic_inches)", "1728")]
        [InlineData("cvunit(1,acre,sq_ft)", "43560")]
        [InlineData("cvunit(1,hectare,sq_m)", "10000")]
        [InlineData("cvunit(1,liter,gallon)", "0.264172051")]
        [InlineData("cvunit(1,kg,lb)", "2.20462262")]
        [InlineData("cvunit(1,hour,minute)", "60")]
        [InlineData("cvunit(1,day,hour)", "24")]
        [InlineData("cvunit(100,celsius,fahrenheit)", "212")]
        [InlineData("cvunit(1,dm,cm)", "10")]
        [InlineData("cvunit(1,micron,mm)", "0.001")]
        [InlineData("cvunit(1,mil,in)", "0.001")]
        [InlineData("cvunit(1,\",mm)", "25.4")]
        [InlineData("cvunit(1,',in)", "12")]
        [InlineData("cvunit(180,degree,radian)", "3.14159265")]
        [InlineData("cvunit(90,degree,grad)", "100")]
        public void Row09_26_Cvunit_VectorsAndSharedUnitTable(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression));
        }

        [Theory]
        [InlineData("cvunit(1,\"in\",\"mm\")", "CVUNIT failed to convert units")]
        [InlineData("cvunit(1,thou,in)", "CVUNIT failed to convert units")]
        [InlineData("cvunit(180,deg,radian)", "CVUNIT failed to convert units")]
        [InlineData("cvunit(180,deg,rad)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,s,min)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,e,m)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,n,m)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,pi,m)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,mm,)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,,mm)", "Use CVUNIT(value,from_units,to_units)")]
        [InlineData("cvunit(1,sq foot,sq inch)", "sq. ft., cu. ft., sq. in., cu. in. are reserved words")]
        [InlineData("cvunit(1,square_foot,square_inch)", "CVUNIT failed to convert units")]
        [InlineData("cvunit(1,sq_feet,sq_in)", "CVUNIT failed to convert units")]
        [InlineData("cvunit(1,sq_inches,sq_mm)", "CVUNIT failed to convert units")]
        [InlineData("cvunit(1,square_inch,square_mm)", "CVUNIT failed to convert units")]
        [InlineData("cvunit(1,cu_feet,cu_in)", "CVUNIT failed to convert units")]
        [InlineData("cvunit(1,gradians,degrees)", "CVUNIT failed to convert units")]
        public void Row09_26_Cvunit_RejectionsMatchAutoCad(string expression, string expected)
        {
            Assert.Equal(expected, Refused(expression));
        }

        [Fact]
        public void Row09_26_AutoLispCvunit_MatchesAcadUntLongSqCuAndRejections()
        {
            CadCommandSession session = Session(Blank());

            LispResult sqIn = session.Lisp.Run("(cvunit 1 \"sq_inch\" \"sq_mm\")");
            Assert.False(sqIn.Failed);
            Assert.Equal(645.16, (double)sqIn.Value, 6);

            LispResult cuIn = session.Lisp.Run("(cvunit 1 \"cu_inch\" \"cu_mm\")");
            Assert.False(cuIn.Failed);
            Assert.Equal(16387.064, (double)cuIn.Value, 6);

            LispResult sqFt = session.Lisp.Run("(cvunit 1 \"square_feet\" \"square_inches\")");
            Assert.False(sqFt.Failed);
            Assert.Equal(144.0, (double)sqFt.Value, 6);

            LispResult cuYd = session.Lisp.Run("(cvunit 1 \"cubic_yards\" \"cubic_feet\")");
            Assert.False(cuYd.Failed);
            Assert.Equal(27.0, (double)cuYd.Value, 6);

            foreach (
                string nilCall in new[]
                {
                    "(cvunit 1 \"sq_feet\" \"sq_in\")",
                    "(cvunit 1 \"square_foot\" \"square_inch\")",
                    "(cvunit 1 \"lbs\" \"kg\")",
                    "(cvunit 180 \"deg\" \"radian\")",
                    "(cvunit 1 \"rad\" \"degree\")",
                    "(cvunit 1 \"gradian\" \"degree\")",
                    "(cvunit 60 \"s\" \"minute\")",
                    "(cvunit 1 \"h\" \"minute\")",
                    "(cvunit 1 \"d\" \"hour\")",
                }
            )
            {
                LispResult res = session.Lisp.Run(nilCall);
                Assert.False(res.Failed);
                Assert.Null(res.Value);
            }
        }

        // Row 17: Coincident points in vec1, plt, pld, and vee1.
        [Fact]
        public void Row17_CoincidentPoints_Vec1PltPldAndVee1()
        {
            Assert.Equal("0,0,0", Eval("vec1([1,1,1],[1,1,1])"));
            Assert.Equal("0,0,0", Eval("plt([0,0],[0,0],0.5)"));
            Assert.Equal("5,6,7", Eval("plt([5,6,7],[5,6,7],0.5)"));
            Assert.Equal(
                "The points 'p1' and 'p2' in function PLD(p1,p2,dist) coincide",
                Refused("pld([0,0],[0,0],3)")
            );
            Assert.Equal(
                "The points 'p1' and 'p2' in function PLD(p1,p2,dist) coincide",
                Refused("pld([0,0],[0,0],0)")
            );

            // Interactive vee1 picking same endpoint twice writes error and re-prompts from the first endpoint.
            CadCommandSession session = Session(Plan());
            Run(session, "CAL", "vee1", P(80, 0), P(80, 0));
            Assert.True(session.IsRunning);
            Assert.Equal("The two picked endpoints must be different.", session.History.Last());

            // Now pick two distinct endpoints on line A1 (0,0)-(100,0) -> (1,0,0).
            Run(session, P(10, 0), P(90, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("1,0,0", session.History.Last());
        }

        // Row 18: 4-arg ang(apex,p1,p2,p) reports coincide whenever any pair of the four points coincides.
        [Theory]
        [InlineData("ang([0,0,0],[1,0,0],[1,0,0],[0,0,1])")]
        [InlineData("ang([0,0,0],[1,0,0],[0,1,0],[0,0,0])")]
        [InlineData("ang([0,0,0],[0,0,0],[1,0,0],[0,0,1])")]
        [InlineData("ang([0,0,0],[1,0,0],[0,0,0],[0,0,1])")]
        [InlineData("ang([0,0,0],[1,0,0],[0,1,0],[1,0,0])")]
        [InlineData("ang([0,0,0],[1,0,0],[0,1,0],[0,1,0])")]
        public void Row18_Ang4Arg_CoincideChecks(string expression)
        {
            Assert.Equal("Points in ANG(apex,p1,p2,p) function coincide", Refused(expression));
        }

        // Row 24: Degenerate geometry error wording for nor, ilp, and dpl.
        [Theory]
        [InlineData("nor([0,0,5])", "The 2D vector for NOR(v) function has zero length")]
        [InlineData("nor([0,0],[0,0])", "The two 2D points defining line in NOR(p1,p2) function coincide")]
        [InlineData("nor([0,0,0],[0,0,5])", "The two 2D points defining line in NOR(p1,p2) function coincide")]
        [InlineData("nor([0,0,0],[1,0,0],[2,0,0])", "The points in NOR(p1,p2,p3) function coincide or are collinear")]
        [InlineData("ilp([0,0,0],[1,0,0],[0,0,5],[1,0,5],[0,1,5])", "The line is parallel to the plane")]
        [InlineData("ilp([0,0,5],[1,0,5],[0,0,5],[1,0,5],[0,1,5])", "The line lies on the plane")]
        [InlineData("dpl([5,5],[0,0],[0,0])", "The two points defining line in function DPL coincide")]
        public void Row24_DegenerateGeometryErrorWording(string expression, string expected)
        {
            Assert.Equal(expected, Refused(expression));
        }

        #endregion

        #region Group 3 — Integration (rows 4, 6, 10, 11, 13, 19, 25)

        // Row 4: AutoLISP variables in CAL, top-level assignment x=expr, and AutoLISP (cal "expr").
        [Fact]
        public void Row04_AutoLispVariablesAssignmentAndCalLispFunction()
        {
            CadCommandSession session = Session(Blank());
            LispResult seed = session.Lisp.Run(
                "(setq a 10 b 2.5 p '(1.0 2.0 3.0) p2 '(4.0 5.0) myStr \"abc\" myNil nil myList '(1 2 3 4) mySym 'foo e 42 d 46 r 47 g 48)"
            );
            Assert.False(seed.Failed);

            // Reading AutoLISP variables (case-insensitive, 2D/3D points, cardinal directions win over LISP vars).
            Assert.Equal("12.5", Eval("A+B", session));
            Assert.Equal("2,3,4", Eval("p+[1,1,1]", session));
            Assert.Equal("5,6,1", Eval("p2+[1,1,1]", session));
            Assert.Equal("0", Eval("e", session));
            Assert.Equal("46", Eval("d", session));
            Assert.Equal("47", Eval("r", session));
            Assert.Equal("48", Eval("g", session));

            Assert.Equal(
                "Value of AutoLISP variable MYSTR must be a point, real or integer",
                Refused("myStr", session)
            );
            Assert.Equal(
                "Value of AutoLISP variable MYLIST must be a point, real or integer",
                Refused("myList", session)
            );
            Assert.Equal(
                "Value of AutoLISP variable MYSYM must be a point, real or integer",
                Refused("mySym", session)
            );
            Assert.Equal("AutoLISP variable MYNIL has no value", Refused("myNil", session));

            // Top-level assignment writes to AutoLISP symbol table; nested/chained/keyword assignments are refused.
            Assert.Equal("3", Eval("x=1+2", session));
            Assert.Equal(3, session.Lisp.GetValue("X"));
            Assert.Equal("30", Eval("x*10", session));
            Assert.Equal("7", Eval("x = 3 + 4", session));
            Assert.Equal(7, session.Lisp.GetValue("X"));

            Assert.Equal("1,2,3", Eval("v=[1,2,3]", session));
            Assert.Equal("2,4,6", Eval("v+p", session));
            Assert.Equal("42", Eval("_x=42", session));
            Assert.Equal(42, session.Lisp.GetValue("_X"));

            Assert.Equal("Wrong syntax of expression", Refused("y=x=5", session));
            Assert.Null(session.Lisp.GetValue("Y"));
            Assert.Equal("AutoLISP variable Z has no value", Refused("(z=7)+1", session));
            Assert.Null(session.Lisp.GetValue("Z"));
            Assert.Equal("Function SIN requires one argument", Refused("sin=5", session));
            Assert.Equal("Wrong syntax of expression", Refused("pi=5", session));
            Assert.Equal("Wrong syntax of expression", Refused("e=5", session));

            // AutoLISP (cal "expr") function.
            LispResult rInt = session.Lisp.Run("(cal \"1+2\")");
            Assert.False(rInt.Failed);
            Assert.Equal(3, rInt.Value);

            LispResult rReal = session.Lisp.Run("(cal \"1/2\")");
            Assert.False(rReal.Failed);
            Assert.Equal(0.5, (double)rReal.Value, 9);

            LispResult rVec = session.Lisp.Run("(cal \"[1,2,3]\")");
            Assert.False(rVec.Failed);
            Assert.Equal("(1.0 2.0 3.0)", LispPrinter.Print(rVec.Value, true));

            LispResult rAssign = session.Lisp.Run("(cal \"q=10+5\")");
            Assert.False(rAssign.Failed);
            Assert.Equal(15, rAssign.Value);
            Assert.Equal(15, session.Lisp.GetValue("Q"));

            // Error in (cal ...) writes Error: message and returns nil without throwing a LISP error.
            LispResult rErr = session.Lisp.Run("(cal \"1/0\")");
            Assert.False(rErr.Failed);
            Assert.Null(rErr.Value);
            Assert.Contains("Division by 0", rErr.Output);

            // Interactive picking functions in (cal ...) do not prompt here: write No object picked. and return nil.
            foreach (string pickCall in new[] { "(cal \"cur\")", "(cal \"end\")" })
            {
                LispResult rPick = session.Lisp.Run(pickCall);
                Assert.False(rPick.Failed);
                Assert.Null(rPick.Value);
                Assert.Contains("No object picked.", rPick.Output);
            }

            // Bad argument types/counts to (cal ...) return nil without error (measured in AutoCAD 2021 probe3).
            foreach (string bad in new[] { "(cal 123)", "(cal \"1\" \"2\")", "(cal nil)" })
            {
                LispResult rBad = session.Lisp.Run(bad);
                Assert.False(rBad.Failed);
                Assert.Null(rBad.Value);
            }
        }

        // Row 6: cur and snap functions preserve 3D Z / ELEVATION and return UCS coordinates; LASTPOINT stores real 3D Z.
        [Fact]
        public void Row06_CurAndSnaps_Preserve3DZAndReturnUcsCoordinates()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 10), new GeoPoint3(100, 0, 20)));
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(200, 0, 5), new GeoVector3(0, 0, 1), 10));
            db.ModelSpace.AppendEntity(new DxfDBPoint(new GeoPoint3(400, 50, 7)));
            CadDocument doc = CadDocument.From(db, "cal3d.dxf");
            CadCommandSession session = Session(doc);

            // Snaps on 3D geometry preserve Z and store 3D LASTPOINT.
            Run(session, "CAL", "end", P(80, 0));
            Assert.Equal("100,0,20", session.History.Last());
            Assert.Equal(new GeoPoint3(100, 0, 20), session.LastPoint3);

            Run(session, "CAL", "mid", P(40, 0));
            Assert.Equal("50,0,15", session.History.Last());
            Assert.Equal(new GeoPoint3(50, 0, 15), session.LastPoint3);

            Run(session, "CAL", "nea", P(40, 0));
            Assert.Equal("40,0,14", session.History.Last());

            Run(session, "CAL", "cen", P(210, 0));
            Assert.Equal("200,0,5", session.History.Last());

            Run(session, "CAL", "nod", P(400, 50));
            Assert.Equal("400,50,7", session.History.Last());

            // cur preserves explicit Z and ELEVATION.
            Run(session, "CAL", "cur", "11,22,33");
            Assert.Equal("11,22,33", session.History.Last());
            Assert.Equal(new GeoPoint3(11, 22, 33), session.LastPoint3);

            doc.Database.Elevation = 5.0;
            Run(session, "CAL", "cur", "11,22");
            Assert.Equal("11,22,5", session.History.Last());

            // Under UCS Origin (10,20,5) Z 90: cur returns UCS coordinates and snaps return UCS coordinates.
            DxfDatabase db2 = CadTemplate.CreateMetric();
            db2.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            db2.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(200, 0, 5), new GeoVector3(0, 0, 1), 10));
            db2.Elevation = 5.0;
            CadDocument doc2 = CadDocument.From(db2, "calucs.dxf");
            doc2.Ucs.SetCurrent(
                new CadUcs(new GeoPoint3(10, 20, 5), new GeoVector3(0, 1, 0), new GeoVector3(-1, 0, 0))
            );
            CadCommandSession session2 = Session(doc2);

            Run(session2, "CAL", "cur", "1,2,3");
            Assert.Equal("1,2,3", session2.History.Last());

            Run(session2, "CAL", "cur", "1,2");
            Assert.Equal("1,2,5", session2.History.Last());

            // WCS line endpoint (100,0,0) in UCS O(10,20,5) Z 90 -> (-20,-90,-5).
            Run(session2, "CAL", "end", P(80, 0));
            Assert.Equal("-20,-90,-5", session2.History.Last());

            // WCS circle center (200,0,5) in UCS O(10,20,5) Z 90 -> (-20,-190,0).
            Run(session2, "CAL", "cen", P(210, 0));
            Assert.Equal("-20,-190,0", session2.History.Last());
        }

        // Row 10: Nested CAL via BeginNested writes its value and fires UiRequested instead of discarding into TransparentResult.
        [Fact]
        public void Row10_NestedCal_WritesResultInsteadOfDiscardingTransparentResult()
        {
            CadCommandSession session = Session(Blank());
            object requested = null;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "CAL")
                {
                    requested = e.Payload;
                    e.Handled = true;
                }
            };

            IEnumerable<CadPrompt> HostBody(CadCommandContext c)
            {
                yield return CadPrompt.ForWaiting("Waiting");
            }

            var host = new CadCommand("HOSTWAIT", HostBody);
            session.Begin(host);
            Assert.True(session.BeginNested(host, session.Registry.Find("CAL")));
            Assert.True(session.IsTransparent);
            Assert.True(session.IsNested);

            Run(session, "1+2");
            Assert.Equal("3", session.History.Last());
            Assert.NotNull(requested);
            Assert.Equal("3", ((CadCalcValue)requested).ToString());
            Assert.False(session.IsNested);
            Assert.Equal("HOSTWAIT", session.Current.Name);
        }

        // Row 11: AutoCAD 2021 parity under TEXTEVAL=0 and TEXTEVAL=1 (measured in probe4.txt).
        [Fact]
        public void Row11_TextEval_MatchesAutoCad2021AtCalExpressionPrompt()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "SETVAR", "TEXTEVAL", "0");
            Run(session, "CAL", "(1+2)*3");
            Assert.False(session.IsRunning);
            Assert.Equal("9", session.History.Last());

            // With TEXTEVAL=1, AutoCAD 2021 itself routes '(' at >> Expression: to AutoLISP (probe4.txt).
            Run(session, "SETVAR", "TEXTEVAL", "1");
            Run(session, "CAL", "(1+2)*3");
            Assert.True(session.IsRunning);
            Assert.Equal(">> Expression:", session.PromptText);
            Assert.Contains(session.History, h => h.Contains("no function definition: 1+2"));

            Run(session, "(+ 1 2)");
            Assert.False(session.IsRunning);
            Assert.Equal("3", session.History.Last());
        }

        // Row 13: Empty Enter at >> Expression: or >>>> Expression: re-prompts instead of exiting CAL.
        [Fact]
        public void Row13_EmptyEnterAtExpressionPrompt_RepromptsInsteadOfExiting()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "CAL", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal(">> Expression:", session.PromptText);
            Run(session, "2+2");
            Assert.False(session.IsRunning);
            Assert.Equal("4", session.History.Last());

            // Transparent 'CAL inside LINE also re-prompts on empty Enter and still cancels on Esc.
            Run(session, "LINE", "'CAL", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal(">>>> Expression:", session.PromptText);
            Run(session, "[10,20]");
            Assert.StartsWith("Specify next point", session.PromptText);
            Run(session, Esc);
            Assert.False(session.IsRunning);
        }

        // Row 19: Specific prompts for mee/dee/vee/vee1/ille and leading '_' support (_end, _mid, _N).
        [Fact]
        public void Row19_PairFunctionPromptsAndLeadingUnderscore()
        {
            Assert.Equal(
                new[] { ">> Select one endpoint for MEE", ">> Select another endpoint for MEE" },
                CadCalculator.Inputs("mee").Select(i => i.Prompt).ToArray()
            );
            Assert.Equal(
                new[] { ">> Select one endpoint for DEE", ">> Select another endpoint for DEE" },
                CadCalculator.Inputs("dee").Select(i => i.Prompt).ToArray()
            );
            Assert.Equal(
                new[] { ">> Select one endpoint for VEE", ">> Select another endpoint for VEE" },
                CadCalculator.Inputs("vee").Select(i => i.Prompt).ToArray()
            );
            Assert.Equal(
                new[] { ">> Select one endpoint for VEE1", ">> Select another endpoint for VEE1" },
                CadCalculator.Inputs("vee1").Select(i => i.Prompt).ToArray()
            );
            Assert.Equal(
                new[]
                {
                    ">> Select one endpoint for ILLE:First line",
                    ">> Select another endpoint for ILLE:First line",
                    ">> Select one endpoint for ILLE:Second line",
                    ">> Select another endpoint for ILLE:Second line",
                },
                CadCalculator.Inputs("ille").Select(i => i.Prompt).ToArray()
            );

            // Leading '_' on snap functions and variable names.
            CadCommandSession session = Session(Plan());
            Run(session, "CAL", "_end");
            Assert.Equal(">> Select entity for END snap:", session.PromptText);
            Run(session, P(80, 0));
            Assert.Equal("100,0,0", session.History.Last());

            Assert.Equal("Function _END takes no arguments", Refused("_end(1)"));
            Assert.Equal("AutoLISP variable _N has no value", Refused("_N"));
        }

        #endregion
    }
}
