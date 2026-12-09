using System;
using GeometryHelper.Geometry;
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
    }
}
