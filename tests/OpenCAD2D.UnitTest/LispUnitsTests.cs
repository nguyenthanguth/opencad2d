using System;
using System.Globalization;
using OpenCAD2D.Lisp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoLISP's rtos, angtos, distof and angtof gave in AutoCAD 2021 (accoreconsole, en-US, blank drawing), each text
    /// as it came back: the rows named p1, p2 and p4 are the lines of the measurement files of the L1 interpreter, q1 and
    /// q2 are further lines run the same way for the places those files left open (the 16 digit limit, a turn that rounds
    /// up, DIMZIN in angles). The defaults a bare call takes are LUNITS 2, LUPREC 4, AUNITS 0, AUPREC 0 and DIMZIN 0.
    /// </summary>
    public class LispUnitsTests
    {
        [Theory]
        // AutoCAD 2021 (p1): (rtos 1.5) "1.5000"
        [InlineData(1.5, 2, 4, 0, "1.5000")]
        // AutoCAD 2021 (p1): (rtos 1.5 2 3) "1.500"
        [InlineData(1.5, 2, 3, 0, "1.500")]
        // AutoCAD 2021 (p1): (rtos 1234567.891 2 2) "1234567.89"
        [InlineData(1234567.891, 2, 2, 0, "1234567.89")]
        // AutoCAD 2021 (p1): (rtos 1e20 2 2) "1.00E+20"
        [InlineData(1E20, 2, 2, 0, "1.00E+20")]
        // AutoCAD 2021 (p1): (rtos 2.5 2 0) "3"
        [InlineData(2.5, 2, 0, 0, "3")]
        // AutoCAD 2021 (p1): (rtos 3.5 2 0) "4"
        [InlineData(3.5, 2, 0, 0, "4")]
        // AutoCAD 2021 (p1): (rtos -0.0004 2 3) "0.000"
        [InlineData(-0.0004, 2, 3, 0, "0.000")]
        // AutoCAD 2021 (p2): (rtos 1) "1.0000"
        [InlineData(1.0, 2, 4, 0, "1.0000")]
        // AutoCAD 2021 (p2): (rtos 1.23456789 2 8) "1.23456789"
        [InlineData(1.23456789, 2, 8, 0, "1.23456789")]
        // AutoCAD 2021 (p2): (rtos 1.23456789 2 9) "1.234567890"
        [InlineData(1.23456789, 2, 9, 0, "1.234567890")]
        // AutoCAD 2021 (p2): (rtos 0.5 2 0) "1"
        [InlineData(0.5, 2, 0, 0, "1")]
        // AutoCAD 2021 (p2): (rtos 1.5 2 0) "2"
        [InlineData(1.5, 2, 0, 0, "2")]
        // AutoCAD 2021 (p2): (rtos -1.5 2 0) "-2"
        [InlineData(-1.5, 2, 0, 0, "-2")]
        // AutoCAD 2021 (p2): (rtos -2.5 2 0) "-3"
        [InlineData(-2.5, 2, 0, 0, "-3")]
        // AutoCAD 2021 (p2): (rtos 1.005 2 2) "1.01"
        [InlineData(1.005, 2, 2, 0, "1.01")]
        // AutoCAD 2021 (p2): (rtos 1.015 2 2) "1.02"
        [InlineData(1.015, 2, 2, 0, "1.02")]
        // AutoCAD 2021 (p2): (rtos 12.5 2 9) "12.500000000"
        [InlineData(12.5, 2, 9, 0, "12.500000000")]
        // AutoCAD 2021 (p4): (rtos 0.0001 2 2) "0.00"
        [InlineData(0.0001, 2, 2, 0, "0.00")]
        // AutoCAD 2021 (p4): (rtos 123.456 2) "123.4560"
        [InlineData(123.456, 2, 4, 0, "123.4560")]
        public void ALengthInDecimalUnits_IsWrittenAsAutoCadWritesIt(
            double value,
            int mode,
            int precision,
            int dimzin,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, dimzin));
        }

        [Theory]
        // AutoCAD 2021 (q1): (rtos 1e10 2 2) "10000000000.00"
        [InlineData(1E10, 2, 2, "10000000000.00")]
        // AutoCAD 2021 (q1): (rtos 1e14 2 2) "100000000000000.0"
        [InlineData(1E14, 2, 2, "100000000000000.0")]
        // AutoCAD 2021 (q1): (rtos 1e15 2 2) "1000000000000000"
        [InlineData(1E15, 2, 2, "1000000000000000")]
        // AutoCAD 2021 (q1): (rtos 1e16 2 2) "1.00E+16"
        [InlineData(1E16, 2, 2, "1.00E+16")]
        // AutoCAD 2021 (q1): (rtos 123456789012345678.0 2 2) "1.23E+17"
        [InlineData(123456789012345678.0, 2, 2, "1.23E+17")]
        // AutoCAD 2021 (q1): (rtos 1e19 2 2) "1.00E+19"
        [InlineData(1E19, 2, 2, "1.00E+19")]
        // AutoCAD 2021 (q1): (rtos 1e30 2 0) "1E+30"
        [InlineData(1E30, 2, 0, "1E+30")]
        // AutoCAD 2021 (q1): (rtos 1e15 2 0) "1000000000000000"
        [InlineData(1E15, 2, 0, "1000000000000000")]
        // AutoCAD 2021 (q1): (rtos 1e16 2 0) "1E+16"
        [InlineData(1E16, 2, 0, "1E+16")]
        // AutoCAD 2021 (q1): (rtos 99999999999999.0 2 2) "99999999999999.00"
        [InlineData(99999999999999.0, 2, 2, "99999999999999.00")]
        // AutoCAD 2021: (rtos 1234567890123456.0 2 2) "1234567890123456"
        [InlineData(1234567890123456.0, 2, 2, "1234567890123456")]
        // AutoCAD 2021: (rtos 9007199254740992.0 2 2) "9007199254740992"
        [InlineData(9007199254740992.0, 2, 2, "9007199254740992")]
        // AutoCAD 2021: (rtos 9999999999999994.0 2 2) "9999999999999994"
        [InlineData(9999999999999994.0, 2, 2, "9999999999999994")]
        // AutoCAD 2021: (rtos 9999999999999998.0 2 0) "1E+16", prec 2 "1.00E+16", prec 8 "1.00000000E+16", prec 15 "1.000000000000000E+16"
        [InlineData(9999999999999998.0, 2, 0, "1E+16")]
        [InlineData(9999999999999998.0, 2, 2, "1.00E+16")]
        [InlineData(9999999999999998.0, 2, 8, "1.00000000E+16")]
        [InlineData(9999999999999998.0, 2, 15, "1.000000000000000E+16")]
        [InlineData(-9999999999999998.0, 2, 2, "-1.00E+16")]
        [InlineData(9999999999999998.0, 3, 2, "1.00E+16")]
        [InlineData(9999999999999998.0, 4, 2, "1.00E+16")]
        [InlineData(9999999999999998.0, 5, 2, "1.00E+16")]
        // AutoCAD 2021: (rtos (* 1e99 1e99) 2 2) "1.00E+99", (rtos 2e100 2 8) "2.00000000E+99", (rtos 1e308 2 8) "1.00000000E+99"
        [InlineData(1E198, 2, 2, "1.00E+99")]
        [InlineData(2E100, 2, 8, "2.00000000E+99")]
        [InlineData(1E308, 2, 8, "1.00000000E+99")]
        // AutoCAD 2021 (q2): (rtos (+ 1e14 0.5) 2 2) "100000000000000.5"
        [InlineData(100000000000000.5, 2, 2, "100000000000000.5")]
        // AutoCAD 2021 (q1): (rtos 1.5e-7 2 2) "0.00"
        [InlineData(1.5E-7, 2, 2, "0.00")]
        // AutoCAD 2021 (q1): (rtos 0.0 2 2) "0.00"
        [InlineData(0.0, 2, 2, "0.00")]
        // AutoCAD 2021 (q1): (rtos 1.5 2 16) "1.500000000000000"
        [InlineData(1.5, 2, 16, "1.500000000000000")]
        // AutoCAD 2021 (q1): (rtos 1.5 2 17) "1.500000000000000"
        [InlineData(1.5, 2, 17, "1.500000000000000")]
        // AutoCAD 2021 (q1): (rtos 1.5 2 20) "1.500000000000000"
        [InlineData(1.5, 2, 20, "1.500000000000000")]
        // AutoCAD 2021 (q1): (rtos 1.5 2 100) "1.500000000000000"
        [InlineData(1.5, 2, 100, "1.500000000000000")]
        // AutoCAD 2021 (q2): (rtos 0.5 2 16) "0.5000000000000000"
        [InlineData(0.5, 2, 16, "0.5000000000000000")]
        // AutoCAD 2021 (q2): (rtos (/ 2.0 3) 2 16) "0.6666666666666666"
        [InlineData(2.0 / 3.0, 2, 16, "0.6666666666666666")]
        // AutoCAD 2021 (q2): (rtos (/ 2.0 3) 2 15) "0.666666666666667"
        [InlineData(2.0 / 3.0, 2, 15, "0.666666666666667")]
        // AutoCAD 2021 (q2): (rtos 1e-5 2 20) "0.00001000000000000000"
        [InlineData(1E-5, 2, 20, "0.00001000000000000000")]
        // AutoCAD 2021 (q1): (rtos nan 2 2) "0.00"
        [InlineData(double.NaN, 2, 2, "0.00")]
        // AutoCAD 2021 (q1): (rtos (* 1e308 10) 2 2) "0.00E+99"
        [InlineData(double.PositiveInfinity, 2, 2, "0.00E+99")]
        // AutoCAD 2021 (q1): (rtos (- (* 1e308 10)) 2 2) "0.00E+99"
        [InlineData(double.NegativeInfinity, 2, 2, "0.00E+99")]
        public void ALengthWithMoreThanSixteenDigits_IsCutAtSixteenAndAHugeOneIsScientific(
            double value,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (q8): (rtos inf 3 2) "0.00E+99"
        [InlineData(double.PositiveInfinity, 3, 2, "0.00E+99")]
        // AutoCAD 2021 (q8): (rtos inf 4 2) "0.00E+99"
        [InlineData(double.PositiveInfinity, 4, 2, "0.00E+99")]
        // AutoCAD 2021 (q8): (rtos inf 5 2) "0.00E+99"
        [InlineData(double.PositiveInfinity, 5, 2, "0.00E+99")]
        // AutoCAD 2021 (q8): (rtos (- inf inf) 3 2) "-2147483648'"
        [InlineData(double.NaN, 3, 2, "-2147483648'")]
        // AutoCAD 2021 (q8): (rtos (- inf inf) 5 2) "-2147483648 -1/0"
        [InlineData(double.NaN, 5, 2, "-2147483648 -1/0")]
        // AutoCAD 2021 (q1): (rtos nan 2 2) "0.00", which q8 leaves as it was
        [InlineData(double.NaN, 2, 2, "0.00")]
        public void AnInfinityOrANaNInEngineeringOrFractionalUnits_IsWrittenAsAutoCadWritesIt(
            double value,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (p1): (rtos 12.3456 1 3) "1.235E+01"
        [InlineData(12.3456, 3, "1.235E+01")]
        // AutoCAD 2021 (p2): (rtos 0.0 1 3) "0.000E+00"
        [InlineData(0.0, 3, "0.000E+00")]
        // AutoCAD 2021 (p2): (rtos 1234.5 1 2) "1.23E+03"
        [InlineData(1234.5, 2, "1.23E+03")]
        // AutoCAD 2021 (q1): (rtos 1e-10 1 2) "1.00E-10"
        [InlineData(1E-10, 2, "1.00E-10")]
        // AutoCAD 2021 (q1): (rtos 1.5 1 0) "2E+00"
        [InlineData(1.5, 0, "2E+00")]
        // AutoCAD 2021 (q1): (rtos 1.5 1 16) "1.500000000000000E+00"
        [InlineData(1.5, 16, "1.500000000000000E+00")]
        // AutoCAD 2021 (q1): (rtos 1.5 1 20) "1.500000000000000E+00"
        [InlineData(1.5, 20, "1.500000000000000E+00")]
        // AutoCAD 2021 (q2): (rtos 1.5 1 14) "1.50000000000000E+00"
        [InlineData(1.5, 14, "1.50000000000000E+00")]
        // AutoCAD 2021 (q2): (rtos 1e14 1 20) "1.000000000000000E+14"
        [InlineData(1E14, 20, "1.000000000000000E+14")]
        // AutoCAD 2021: (rtos 9999999999999998.0 1 15) "1.000000000000000E+16"
        [InlineData(9999999999999998.0, 15, "1.000000000000000E+16")]
        // AutoCAD 2021: scientific exponents clamp at +-99
        [InlineData(9.99E98, 2, "9.99E+98")]
        [InlineData(9.999E98, 2, "1.00E+99")]
        [InlineData(9.99E99, 2, "9.99E+99")]
        [InlineData(9.999E99, 2, "1.00E+99")]
        [InlineData(1E100, 2, "1.00E+99")]
        [InlineData(5E100, 2, "5.00E+99")]
        [InlineData(1E198, 8, "1.00000000E+99")]
        [InlineData(-1E198, 2, "-1.00E+99")]
        [InlineData(1E308, 2, "1.00E+99")]
        [InlineData(1E-99, 2, "1.00E-99")]
        [InlineData(5E-100, 2, "5.00E-99")]
        [InlineData(9.99E-100, 2, "9.99E-99")]
        [InlineData(9.999E-100, 2, "1.00E-99")]
        [InlineData(1E-198, 2, "1.00E-99")]
        [InlineData(1E-308, 2, "1.00E-99")]
        [InlineData(1E-320, 2, "1.00E-99")]
        public void ALengthInScientificUnits_IsAMantissaAndAnExponent(double value, int precision, string expected)
        {
            Assert.Equal(expected, LispUnits.Rtos(value, 1, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (p1): (rtos 12.5 3 2) "1'-0.50\""
        [InlineData(12.5, 2, 0, "1'-0.50\"")]
        // AutoCAD 2021 (p2): (rtos -12.5 3 2) "-1'-0.50\""
        [InlineData(-12.5, 2, 0, "-1'-0.50\"")]
        // AutoCAD 2021 (p2): (rtos 12.5 3 0) "1'-1\""
        [InlineData(12.5, 0, 0, "1'-1\"")]
        // AutoCAD 2021 (p4, DIMZIN 0): (rtos 12.0 3 2) "1'"
        [InlineData(12.0, 2, 0, "1'")]
        // AutoCAD 2021 (p4, DIMZIN 0): (rtos 0.0 3 2) "0.00\""
        [InlineData(0.0, 2, 0, "0.00\"")]
        // AutoCAD 2021 (p4, DIMZIN 1): (rtos 12.0 3 2) "1'-0.00\""
        [InlineData(12.0, 2, 1, "1'-0.00\"")]
        // AutoCAD 2021 (p4, DIMZIN 3): (rtos 12.0 3 2) "1'-0.00\""
        [InlineData(12.0, 2, 3, "1'-0.00\"")]
        // AutoCAD 2021 (q1): (rtos 11.999 3 2) "1'"
        [InlineData(11.999, 2, 0, "1'")]
        // AutoCAD 2021 (q2): (rtos 0.00873 3 2) "0.01\""
        [InlineData(0.00873, 2, 0, "0.01\"")]
        // AutoCAD 2021 (q2): (rtos -0.001 3 2) "0.00\""
        [InlineData(-0.001, 2, 0, "0.00\"")]
        // AutoCAD 2021 (q2): (rtos 123456789.123456 3 4) "10288065'-9.1235\""
        [InlineData(123456789.123456, 4, 0, "10288065'-9.1235\"")]
        // AutoCAD 2021 (q1): (rtos 0.5 3 20) "0.5000000000000000\""
        [InlineData(0.5, 20, 0, "0.5000000000000000\"")]
        // AutoCAD 2021 (q2, DIMZIN 8): (rtos 12.5 3 2) "1'-0.5\""
        [InlineData(12.5, 2, 8, "1'-0.5\"")]
        // AutoCAD 2021 (q1, DIMZIN 8): (rtos 12.5 3 0) "1'-1\""
        [InlineData(12.5, 0, 8, "1'-1\"")]
        // AutoCAD 2021 (q2, DIMZIN 8): (rtos 1.0 3 2) "1\""
        [InlineData(1.0, 2, 8, "1\"")]
        // AutoCAD 2021 (q2, DIMZIN 8): (rtos 0.5 3 2) "0.5\""
        [InlineData(0.5, 2, 8, "0.5\"")]
        // AutoCAD 2021 (q2, DIMZIN 4): (rtos 12.5 3 2) "1'-.50\""
        [InlineData(12.5, 2, 4, "1'-.50\"")]
        // AutoCAD 2021 (q2, DIMZIN 4): (rtos 0.5 3 2) ".50\""
        [InlineData(0.5, 2, 4, ".50\"")]
        // AutoCAD 2021 (q2, DIMZIN 12): (rtos 0.0 3 2) "0\""
        [InlineData(0.0, 2, 12, "0\"")]
        // AutoCAD 2021 (q1, DIMZIN 2): (rtos 12.0 3 2) "1'"
        [InlineData(12.0, 2, 2, "1'")]
        // AutoCAD 2021 (q1, DIMZIN 2): (rtos 0.0 3 2) "0'"
        [InlineData(0.0, 2, 2, "0'")]
        // AutoCAD 2021 (q1, DIMZIN 1): (rtos 0.0 3 2) "0'-0.00\""
        [InlineData(0.0, 2, 1, "0'-0.00\"")]
        public void ALengthInEngineeringUnits_IsFeetAndDecimalInches(
            double value,
            int precision,
            int dimzin,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, 3, precision, dimzin));
        }

        [Theory]
        // AutoCAD 2021 (p1): (rtos 12.5 4 2) "1'-0 1/2\""
        [InlineData(12.5, 2, 0, "1'-0 1/2\"")]
        // AutoCAD 2021 (p2): (rtos 0.5 4 2) "1/2\""
        [InlineData(0.5, 2, 0, "1/2\"")]
        // AutoCAD 2021 (p2): (rtos 12.0 4 2) "1'"
        [InlineData(12.0, 2, 0, "1'")]
        // AutoCAD 2021 (p2): (rtos 12.75 4 4) "1'-0 3/4\""
        [InlineData(12.75, 4, 0, "1'-0 3/4\"")]
        // AutoCAD 2021 (p4, DIMZIN 12): (rtos 12.5 4 2) "1'-0 1/2\""
        [InlineData(12.5, 2, 12, "1'-0 1/2\"")]
        // AutoCAD 2021 (p4, DIMZIN 0): (rtos 1.0 4 2) "1\""
        [InlineData(1.0, 2, 0, "1\"")]
        // AutoCAD 2021 (p4, DIMZIN 0): (rtos 0.0 4 2) "0\""
        [InlineData(0.0, 2, 0, "0\"")]
        // AutoCAD 2021 (p4, DIMZIN 1): (rtos 1.0 4 2) "0'-1\""
        [InlineData(1.0, 2, 1, "0'-1\"")]
        // AutoCAD 2021 (p4, DIMZIN 3): (rtos 1.0 4 2) "1\""
        [InlineData(1.0, 2, 3, "1\"")]
        // AutoCAD 2021 (q1): (rtos 12.5 4 0) "1'-1\""
        [InlineData(12.5, 0, 0, "1'-1\"")]
        // AutoCAD 2021 (q1): (rtos 0.001 4 2) "0\""
        [InlineData(0.001, 2, 0, "0\"")]
        // AutoCAD 2021 (q1): (rtos 143.999 4 2) "12'"
        [InlineData(143.999, 2, 0, "12'")]
        // AutoCAD 2021 (q2): (rtos -143.9999 4 2) "-12'"
        [InlineData(-143.9999, 2, 0, "-12'")]
        // AutoCAD 2021 (q2): (rtos -0.001 4 2) "0\""
        [InlineData(-0.001, 2, 0, "0\"")]
        // AutoCAD 2021 (q2): (rtos (/ 1.0 3) 4 9) "171/512\""
        [InlineData(1.0 / 3.0, 9, 0, "171/512\"")]
        // AutoCAD 2021 (q2): (rtos (/ 1.0 3) 4 20) "349525/1048576\""
        [InlineData(1.0 / 3.0, 20, 0, "349525/1048576\"")]
        // AutoCAD 2021 (q2, DIMZIN 8): (rtos 12.5 4 4) "1'-0 1/2\""
        [InlineData(12.5, 4, 8, "1'-0 1/2\"")]
        // AutoCAD 2021 (q1, DIMZIN 2): (rtos 1.0 4 2) "0'-1\""
        [InlineData(1.0, 2, 2, "0'-1\"")]
        // AutoCAD 2021 (q1, DIMZIN 2): (rtos 0.0 4 2) "0'"
        [InlineData(0.0, 2, 2, "0'")]
        // AutoCAD 2021 (q1, DIMZIN 1): (rtos 0.0 4 2) "0'-0\""
        [InlineData(0.0, 2, 1, "0'-0\"")]
        // AutoCAD 2021 (q1, DIMZIN 1): (rtos 0.5 4 2) "0'-0 1/2\""
        [InlineData(0.5, 2, 1, "0'-0 1/2\"")]
        // AutoCAD 2021 (q1, DIMZIN 1): (rtos 12.5 4 2) "1'-0 1/2\""
        [InlineData(12.5, 2, 1, "1'-0 1/2\"")]
        public void ALengthInArchitecturalUnits_IsFeetAndInchesWithAFraction(
            double value,
            int precision,
            int dimzin,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, 4, precision, dimzin));
        }

        [Theory]
        // AutoCAD 2021 (p1): (rtos 12.5 5 2) "12 1/2"
        [InlineData(12.5, 2, "12 1/2")]
        // AutoCAD 2021 (p2): (rtos 12.75 5 4) "12 3/4"
        [InlineData(12.75, 4, "12 3/4")]
        // AutoCAD 2021 (p2): (rtos 0.75 5 4) "3/4"
        [InlineData(0.75, 4, "3/4")]
        // AutoCAD 2021 (p2): (rtos -0.75 5 4) "-3/4"
        [InlineData(-0.75, 4, "-3/4")]
        // AutoCAD 2021 (q1): (rtos 0.5 5 0) "1"
        [InlineData(0.5, 0, "1")]
        // AutoCAD 2021 (q1): (rtos 1.5 5 0) "2"
        [InlineData(1.5, 0, "2")]
        // AutoCAD 2021 (q1): (rtos 12.5 5 9) "12 1/2"
        [InlineData(12.5, 9, "12 1/2")]
        // AutoCAD 2021 (q1): (rtos 12.5 5 20) "12 1/2"
        [InlineData(12.5, 20, "12 1/2")]
        // AutoCAD 2021 (q1): (rtos (/ 1.0 3) 5 8) "85/256"
        [InlineData(1.0 / 3.0, 8, "85/256")]
        // AutoCAD 2021 (q2): (rtos (/ 1.0 3) 5 9) "171/512"
        [InlineData(1.0 / 3.0, 9, "171/512")]
        // AutoCAD 2021 (q2): (rtos (/ 1.0 3) 5 10) "341/1024"
        [InlineData(1.0 / 3.0, 10, "341/1024")]
        // AutoCAD 2021 (q2): (rtos (/ 1.0 3) 5 12) "1365/4096"
        [InlineData(1.0 / 3.0, 12, "1365/4096")]
        // AutoCAD 2021 (q2): (rtos (/ 1.0 3) 5 16) "21845/65536"
        [InlineData(1.0 / 3.0, 16, "21845/65536")]
        // AutoCAD 2021 (q2): (rtos (/ 1.0 3) 5 20) "349525/1048576"
        [InlineData(1.0 / 3.0, 20, "349525/1048576")]
        // AutoCAD 2021 (q1): (rtos 0.9999 5 2) "1"
        [InlineData(0.9999, 2, "1")]
        // AutoCAD 2021 (q2): (rtos -0.001 5 2) "0"
        [InlineData(-0.001, 2, "0")]
        // AutoCAD 2021 (q1): (rtos 1e17 5 2) "1.00E+17"
        [InlineData(1E17, 2, "1.00E+17")]
        public void ALengthInFractionalUnits_IsAWholeNumberAndAFraction(double value, int precision, string expected)
        {
            Assert.Equal(expected, LispUnits.Rtos(value, 5, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (p4, DIMZIN 8): (rtos 1.5) "1.5"
        [InlineData(1.5, 2, 4, 8, "1.5")]
        // AutoCAD 2021 (p4, DIMZIN 8): (rtos 1.0 2 2) "1"
        [InlineData(1.0, 2, 2, 8, "1")]
        // AutoCAD 2021 (p4, DIMZIN 8): (rtos 0.5 2 2) "0.5"
        [InlineData(0.5, 2, 2, 8, "0.5")]
        // AutoCAD 2021 (p4, DIMZIN 4): (rtos 0.5 2 2) ".50"
        [InlineData(0.5, 2, 2, 4, ".50")]
        // AutoCAD 2021 (p4, DIMZIN 4): (rtos 1.5 2 2) "1.50"
        [InlineData(1.5, 2, 2, 4, "1.50")]
        // AutoCAD 2021 (p4, DIMZIN 12): (rtos 0.5 2 2) ".5"
        [InlineData(0.5, 2, 2, 12, ".5")]
        // AutoCAD 2021 (p4, DIMZIN 12): (rtos 0.0 2 2) "0"
        [InlineData(0.0, 2, 2, 12, "0")]
        // AutoCAD 2021 (q2, DIMZIN 8): (rtos 100.0 2 0) "100"
        [InlineData(100.0, 2, 0, 8, "100")]
        // AutoCAD 2021 (q2, DIMZIN 12): (rtos 100.0 2 2) "100"
        [InlineData(100.0, 2, 2, 12, "100")]
        // AutoCAD 2021 (q1, DIMZIN 4): (rtos 0.0 2 2) ".00"
        [InlineData(0.0, 2, 2, 4, ".00")]
        // AutoCAD 2021 (q2, DIMZIN 4): (rtos -0.5 2 2) "-.50"
        [InlineData(-0.5, 2, 2, 4, "-.50")]
        public void ZerosOfADecimalLength_AreDroppedAsDimzinSays(
            double value,
            int mode,
            int precision,
            int dimzin,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, dimzin));
        }

        [Theory]
        // AutoCAD 2021 (q1, DIMZIN 8): (rtos 15.0 1 3) "1.500E+01"
        [InlineData(15.0, 1, 3, 8, "1.500E+01")]
        // AutoCAD 2021 (q1, DIMZIN 4): (rtos 0.5 1 2) "5.00E-01"
        [InlineData(0.5, 1, 2, 4, "5.00E-01")]
        // AutoCAD 2021 (q1, DIMZIN 8): (rtos 0.5 5 2) "1/2"
        [InlineData(0.5, 5, 2, 8, "1/2")]
        public void ScientificAndFractionalLengths_KeepTheirZerosUnderDimzin(
            double value,
            int mode,
            int precision,
            int dimzin,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, dimzin));
        }

        [Fact]
        public void AModeOutsideOneToFive_IsRefusedWithTheMeasuredWording()
        {
            // AutoCAD 2021 (p2): (rtos 12.5 6 2) ; error: bad argument value: rtos mode: 6
            Assert.Equal(
                "rtos mode: 6",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Rtos(12.5, 6, 2, 0)).Message
            );
            // AutoCAD 2021: (rtos 12.5 7 2) ; error: bad argument value: rtos mode: 7
            Assert.Equal(
                "rtos mode: 7",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Rtos(12.5, 7, 2, 0)).Message
            );
            // AutoCAD 2021: (rtos 12.5 6 -1) ; error: bad argument value: rtos mode: 6 (mode checked first)
            Assert.Equal(
                "rtos mode: 6",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Rtos(12.5, 6, -1, 0)).Message
            );
            // AutoCAD 2021 (q1): (rtos 1.5 0) ; error: bad argument value: rtos mode: 0
            Assert.Equal(
                "rtos mode: 0",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Rtos(1.5, 0, 2, 0)).Message
            );
            // AutoCAD 2021 (q1): (rtos 1.5 -1) ; error: bad argument value: rtos mode: -1
            Assert.Equal(
                "rtos mode: -1",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Rtos(1.5, -1, 2, 0)).Message
            );
        }

        [Fact]
        public void ANegativePrecision_IsRefusedWithTheMeasuredWording()
        {
            // AutoCAD 2021 (p2): (rtos 12.5 2 -1) ; error: bad argument value: rtos prec: -1
            Assert.Equal(
                "rtos prec: -1",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Rtos(12.5, 2, -1, 0)).Message
            );
            // AutoCAD 2021 (q1): (angtos 0.5 1 -1) ; error: bad argument value: angtos prec: -1
            Assert.Equal(
                "angtos prec: -1",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Angtos(0.5, 1, -1, 0)).Message
            );
        }

        [Theory]
        // AutoCAD 2021 (p1): (angtos 1.0) "57" (AUNITS 0, AUPREC 0)
        [InlineData(1.0, 0, 0, "57")]
        // AutoCAD 2021 (p1): (angtos pi 0 2) "180.00"
        [InlineData(Math.PI, 0, 2, "180.00")]
        // AutoCAD 2021 (p1): (angtos -1.0 0 2) "302.70"
        [InlineData(-1.0, 0, 2, "302.70")]
        // AutoCAD 2021 (p2): (angtos 0.5 0 4) "28.6479"
        [InlineData(0.5, 0, 4, "28.6479")]
        // AutoCAD 2021 (p2): (angtos 7.0 0 2) "41.07"
        [InlineData(7.0, 0, 2, "41.07")]
        // AutoCAD 2021 (p4): (angtos 1.0 0 4) "57.2958"
        [InlineData(1.0, 0, 4, "57.2958")]
        // AutoCAD 2021 (q1): (angtos 0.5 0 20) "28.64788975654116"
        [InlineData(0.5, 0, 20, "28.64788975654116")]
        // AutoCAD 2021 (q1): (angtos 0.5 0 9) "28.647889757"
        [InlineData(0.5, 0, 9, "28.647889757")]
        // AutoCAD 2021 (q1): (angtos -1e-17 0 2) "0.00"
        [InlineData(-1E-17, 0, 2, "0.00")]
        // AutoCAD 2021 (q1): (angtos (* 2 pi) 0 2) "0.00"
        [InlineData(2.0 * Math.PI, 0, 2, "0.00")]
        // AutoCAD 2021 (q1): (angtos 6.283185 0 2) "0.00"
        [InlineData(6.283185, 0, 2, "0.00")]
        // AutoCAD 2021 (q1): (angtos 6.2831 0 2) "0.00"
        [InlineData(6.2831, 0, 2, "0.00")]
        public void AnAngleInDecimalDegrees_IsWrittenFromNoughtUpToATurn(
            double radians,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (p1): (angtos pi 1 2) "180d0'"
        [InlineData(Math.PI, 2, "180d0'")]
        // AutoCAD 2021 (p2): (angtos 0.5 1 4) "28d38'52\""
        [InlineData(0.5, 4, "28d38'52\"")]
        // AutoCAD 2021 (p2): (angtos 0.5 1 0) "29d"
        [InlineData(0.5, 0, "29d")]
        // AutoCAD 2021 (p2): (angtos 0.5 1 2) "28d39'"
        [InlineData(0.5, 2, "28d39'")]
        // AutoCAD 2021 (p2): (angtos 0.5 1 3) "28d38'52\""
        [InlineData(0.5, 3, "28d38'52\"")]
        // AutoCAD 2021 (p2): (angtos 0.5 1 8) "28d38'52.4031\""
        [InlineData(0.5, 8, "28d38'52.4031\"")]
        // AutoCAD 2021 (q1): (angtos 6.2831 1 2) "0d0'"
        [InlineData(6.2831, 2, "0d0'")]
        // AutoCAD 2021 (q2): (angtos 3.0 1 5) "171d53'14.4\""
        [InlineData(3.0, 5, "171d53'14.4\"")]
        // AutoCAD 2021 (q2): (angtos 3.0 1 6) "171d53'14.42\""
        [InlineData(3.0, 6, "171d53'14.42\"")]
        public void AnAngleInDegreesMinutesAndSeconds_CarriesFromSecondsToDegrees(
            double radians,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, 1, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (p1): (angtos pi 2 2) "200.00g"
        [InlineData(Math.PI, 2, 2, "200.00g")]
        // AutoCAD 2021 (p2): (angtos 0.5 2 3) "31.831g"
        [InlineData(0.5, 2, 3, "31.831g")]
        // AutoCAD 2021 (q1): (angtos 6.2831 2 2) "399.99g"
        [InlineData(6.2831, 2, 2, "399.99g")]
        // AutoCAD 2021 (q1): (angtos 3.0 2 0) "191g"
        [InlineData(3.0, 2, 0, "191g")]
        // AutoCAD 2021 (q2): (angtos 3.0 2 16) "190.9859317102744g"
        [InlineData(3.0, 2, 16, "190.9859317102744g")]
        public void AnAngleInGrads_IsWrittenWithAG(double radians, int mode, int precision, string expected)
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (p1): (angtos pi 3 2) "3.14r"
        [InlineData(Math.PI, 2, "3.14r")]
        // AutoCAD 2021 (p2): (angtos 0.5 3 3) "0.500r"
        [InlineData(0.5, 3, "0.500r")]
        // AutoCAD 2021 (q1): (angtos 6.2831 3 2) "6.28r"
        [InlineData(6.2831, 2, "6.28r")]
        // AutoCAD 2021 (q1): (angtos 3.0 3 0) "3r"
        [InlineData(3.0, 0, "3r")]
        // AutoCAD 2021 (q2): (angtos 3.0 3 16) "3.000000000000000r"
        [InlineData(3.0, 16, "3.000000000000000r")]
        // AutoCAD 2021 (q2): (angtos 3.0 3 20) "3.000000000000000r"
        [InlineData(3.0, 20, "3.000000000000000r")]
        public void AnAngleInRadians_IsWrittenWithAnR(double radians, int precision, string expected)
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, 3, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (p1): (angtos pi 4 2) "W"
        [InlineData(Math.PI, 2, "W")]
        // AutoCAD 2021 (p2): (angtos 0.5 4 0) "N 61d E"
        [InlineData(0.5, 0, "N 61d E")]
        // AutoCAD 2021 (p2): (angtos 0.5 4 2) "N 61d21' E"
        [InlineData(0.5, 2, "N 61d21' E")]
        // AutoCAD 2021 (p2): (angtos 0.5 4 4) "N 61d21'8\" E"
        [InlineData(0.5, 4, "N 61d21'8\" E")]
        // AutoCAD 2021 (p2): (angtos 2.0 4 4) "N 24d35'30\" W"
        [InlineData(2.0, 4, "N 24d35'30\" W")]
        // AutoCAD 2021 (p2): (angtos 4.0 4 4) "S 40d49'1\" W"
        [InlineData(4.0, 4, "S 40d49'1\" W")]
        // AutoCAD 2021 (p2): (angtos 5.5 4 4) "S 45d7'36\" E"
        [InlineData(5.5, 4, "S 45d7'36\" E")]
        // AutoCAD 2021 (p2): (angtos (* 0.5 pi) 4 2) "N"
        [InlineData(0.5 * Math.PI, 2, "N")]
        // AutoCAD 2021 (q1): (angtos 0.0 4 2) "E"
        [InlineData(0.0, 2, "E")]
        // AutoCAD 2021 (q1): (angtos 1.5707 4 0) "N 0d E"
        [InlineData(1.5707, 0, "N 0d E")]
        // AutoCAD 2021 (q1): (angtos 0.5 4 8) "N 61d21'7.5969\" E"
        [InlineData(0.5, 8, "N 61d21'7.5969\" E")]
        public void AnAngleInSurveyorsUnits_IsABearingOrACardinalLetter(double radians, int precision, string expected)
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, 4, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (q1, DIMZIN 8): (angtos 0.5 0 2) "28.65"
        [InlineData(0.5, 0, 2, 8, "28.65")]
        // AutoCAD 2021 (q1, DIMZIN 8): (angtos pi 0 2) "180"
        [InlineData(Math.PI, 0, 2, 8, "180")]
        // AutoCAD 2021 (q1, DIMZIN 8): (angtos pi 1 2) "180d0'"
        [InlineData(Math.PI, 1, 2, 8, "180d0'")]
        // AutoCAD 2021 (q1, DIMZIN 8): (angtos pi 2 2) "200g"
        [InlineData(Math.PI, 2, 2, 8, "200g")]
        // AutoCAD 2021 (q2, DIMZIN 8): (angtos 0.5 1 4) "28d38'52\""
        [InlineData(0.5, 1, 4, 8, "28d38'52\"")]
        // AutoCAD 2021 (q2, DIMZIN 8): (angtos 0.5 1 8) "28d38'52.4031\""
        [InlineData(0.5, 1, 8, 8, "28d38'52.4031\"")]
        // AutoCAD 2021 (q2, DIMZIN 8): (angtos 3.0 3 3) "3r"
        [InlineData(3.0, 3, 3, 8, "3r")]
        // AutoCAD 2021 (q2, DIMZIN 8): (angtos 0.5 4 2) "N 61d21' E"
        [InlineData(0.5, 4, 2, 8, "N 61d21' E")]
        // AutoCAD 2021 (q2, DIMZIN 4): (angtos 0.00873 0 2) ".50"
        [InlineData(0.00873, 0, 2, 4, ".50")]
        // AutoCAD 2021 (q2, DIMZIN 4): (angtos 0.0 0 2) ".00"
        [InlineData(0.0, 0, 2, 4, ".00")]
        // AutoCAD 2021 (q2, DIMZIN 12): (angtos 0.00873 0 2) ".5"
        [InlineData(0.00873, 0, 2, 12, ".5")]
        public void ZerosOfAnAngle_AreDroppedAsDimzinSays(
            double radians,
            int mode,
            int precision,
            int dimzin,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, mode, precision, dimzin));
        }

        [Fact]
        public void AnAngtosModeOutsideZeroToFour_IsRefusedWithTheMeasuredWording()
        {
            // AutoCAD 2021 (p2): (angtos 0.5 5 2) ; error: bad argument value: angtos mode: 5
            Assert.Equal(
                "angtos mode: 5",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Angtos(0.5, 5, 2, 0)).Message
            );
            // AutoCAD 2021 (q1): (angtos 0.5 -1 2) ; error: bad argument value: angtos mode: -1
            Assert.Equal(
                "angtos mode: -1",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Angtos(0.5, -1, 2, 0)).Message
            );
        }

        [Theory]
        // AutoCAD 2021 (p1): (distof "1.5") 1.5 (LUNITS 2); (p2): (distof "1.5" 2) 1.5
        [InlineData("1.5", 2, "1.5")]
        // AutoCAD 2021 (p1): (distof "1'6\"" 4) 18.0
        [InlineData("1'6\"", 4, "18.0")]
        // AutoCAD 2021 (p1): (distof "abc") nil
        [InlineData("abc", 2, "nil")]
        // AutoCAD 2021 (p2): (distof "1.5" 1) 1.5
        [InlineData("1.5", 1, "1.5")]
        // AutoCAD 2021 (p2): (distof "1.5E+01" 1) 15.0
        [InlineData("1.5E+01", 1, "15.0")]
        // AutoCAD 2021 (p2): (distof "1'6\"" 3) 18.0
        [InlineData("1'6\"", 3, "18.0")]
        // AutoCAD 2021 (p2): (distof "1'-6.5\"" 3) 18.5
        [InlineData("1'-6.5\"", 3, "18.5")]
        // AutoCAD 2021 (p2): (distof "1'-6 1/2\"" 4) 18.5
        [InlineData("1'-6 1/2\"", 4, "18.5")]
        // AutoCAD 2021 (p2): (distof "6 1/2" 5) 6.5
        [InlineData("6 1/2", 5, "6.5")]
        // AutoCAD 2021 (p2): (distof "6-1/2" 5) 6.5
        [InlineData("6-1/2", 5, "6.5")]
        // AutoCAD 2021 (p2): (distof "18\"" 2) nil
        [InlineData("18\"", 2, "nil")]
        // AutoCAD 2021 (p2): (distof "1'" 2) nil
        [InlineData("1'", 2, "nil")]
        // AutoCAD 2021 (p2): (distof " 1.5" 2) 1.5
        [InlineData(" 1.5", 2, "1.5")]
        // AutoCAD 2021 (p2): (distof "1.5 " 2) 1.5
        [InlineData("1.5 ", 2, "1.5")]
        // AutoCAD 2021 (p2): (distof "1/2" 2) 0.5
        [InlineData("1/2", 2, "0.5")]
        // AutoCAD 2021 (p2): (distof "" 2) nil
        [InlineData("", 2, "nil")]
        // AutoCAD 2021 (q1): (distof "1e3" 2) 1000.0
        [InlineData("1e3", 2, "1000.0")]
        // AutoCAD 2021 (q1): (distof "1 1/2" 2) 1.5
        [InlineData("1 1/2", 2, "1.5")]
        // AutoCAD 2021 (q1): (distof "18\"" 3) 18.0
        [InlineData("18\"", 3, "18.0")]
        // AutoCAD 2021 (q1): (distof "-1'6\"" 3) -18.0
        [InlineData("-1'6\"", 3, "-18.0")]
        // AutoCAD 2021 (q1): (distof "1'6\"" 5) nil
        [InlineData("1'6\"", 5, "nil")]
        // AutoCAD 2021 (q1): (distof "1.5.2" 2) nil
        [InlineData("1.5.2", 2, "nil")]
        // AutoCAD 2021 (q1): (distof "1,5" 2) nil
        [InlineData("1,5", 2, "nil")]
        // AutoCAD 2021 (q1): (distof "NaN" 2) nil
        [InlineData("NaN", 2, "nil")]
        // AutoCAD 2021 (q1): (distof "1e400" 2) nil
        [InlineData("1e400", 2, "nil")]
        // AutoCAD 2021 (q1): (distof "6 1/2" 3) 6.5
        [InlineData("6 1/2", 3, "6.5")]
        // AutoCAD 2021 (q1): (distof "1/0" 5) nil
        [InlineData("1/0", 5, "nil")]
        // AutoCAD 2021 (q1): (distof "-1/2" 2) -0.5
        [InlineData("-1/2", 2, "-0.5")]
        // AutoCAD 2021 (q1): (distof "+1.5" 2) 1.5
        [InlineData("+1.5", 2, "1.5")]
        // AutoCAD 2021 (q1): (distof ".5" 2) 0.5
        [InlineData(".5", 2, "0.5")]
        // AutoCAD 2021 (q1): (distof "5." 2) 5.0
        [InlineData("5.", 2, "5.0")]
        public void ALengthTyped_IsReadAsAutoCadReadsIt(string text, int mode, string printed)
        {
            AssertReads(printed, LispUnits.Distof(text, mode));
        }

        [Fact]
        public void ADistofModeOutsideOneToFive_IsRefusedWithTheMeasuredWording()
        {
            // AutoCAD 2021 (p2): (distof "1.5" 6) ; error: bad argument value: distof mode: 6
            Assert.Equal(
                "distof mode: 6",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Distof("1.5", 6)).Message
            );
            // AutoCAD 2021 (q1): (distof "1.5" 0) ; error: bad argument value: distof mode: 0
            Assert.Equal(
                "distof mode: 0",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Distof("1.5", 0)).Message
            );
        }

        [Theory]
        // AutoCAD 2021 (p1): (angtof "90") 1.5708 (AUNITS 0); (p2): (angtof "90" 0) 1.5708
        [InlineData("90", 0, "1.5708")]
        // AutoCAD 2021 (p1): (angtof "45d30'" 1) 0.794125
        [InlineData("45d30'", 1, "0.794125")]
        // AutoCAD 2021 (p1): (angtof "100" 2) 1.5708
        [InlineData("100", 2, "1.5708")]
        // AutoCAD 2021 (p2): (angtof "45d30'15\"" 1) 0.794198
        [InlineData("45d30'15\"", 1, "0.794198")]
        // AutoCAD 2021 (p2): (angtof "45d" 1) 0.785398
        [InlineData("45d", 1, "0.785398")]
        // AutoCAD 2021 (p2): (angtof "45" 1) 0.785398
        [InlineData("45", 1, "0.785398")]
        // AutoCAD 2021 (p2): (angtof "100g" 2) 1.5708
        [InlineData("100g", 2, "1.5708")]
        // AutoCAD 2021 (p2): (angtof "1.5r" 3) 1.5
        [InlineData("1.5r", 3, "1.5")]
        // AutoCAD 2021 (p2): (angtof "1.5" 3) 1.5
        [InlineData("1.5", 3, "1.5")]
        // AutoCAD 2021 (p2): (angtof "N45d0'E" 4) 0.785398
        [InlineData("N45d0'E", 4, "0.785398")]
        // AutoCAD 2021 (p2): (angtof "N 45d E" 4) 0.785398
        [InlineData("N 45d E", 4, "0.785398")]
        // AutoCAD 2021 (p2): (angtof "E" 4) 0.0
        [InlineData("E", 4, "0.0")]
        // AutoCAD 2021 (p2): (angtof "N" 4) 1.5708
        [InlineData("N", 4, "1.5708")]
        // AutoCAD 2021 (p2): (angtof "S45dW" 4) 3.92699
        [InlineData("S45dW", 4, "3.92699")]
        // AutoCAD 2021 (p2): (angtof "-90" 0) 4.71239
        [InlineData("-90", 0, "4.71239")]
        // AutoCAD 2021 (p2): (angtof "450" 0) 1.5708
        [InlineData("450", 0, "1.5708")]
        // AutoCAD 2021 (p2): (angtof "abc" 0) nil
        [InlineData("abc", 0, "nil")]
        // AutoCAD 2021 (q1): (angtof "1e2" 0) 1.74533
        [InlineData("1e2", 0, "1.74533")]
        // AutoCAD 2021 (q1): (angtof "45d30'15.5\"" 1) 0.7942
        [InlineData("45d30'15.5\"", 1, "0.7942")]
        // AutoCAD 2021 (q1): (angtof "N45E" 4) 0.785398
        [InlineData("N45E", 4, "0.785398")]
        // AutoCAD 2021 (q1): (angtof "n45dw" 4) 2.35619
        [InlineData("n45dw", 4, "2.35619")]
        // AutoCAD 2021 (q1): (angtof "45r" 0) 1.0177
        [InlineData("45r", 0, "1.0177")]
        // AutoCAD 2021 (q1): (angtof "N100dE" 4) nil
        [InlineData("N100dE", 4, "nil")]
        // AutoCAD 2021 (q1): (angtof "" 0) nil
        [InlineData("", 0, "nil")]
        // AutoCAD 2021 (q1): (angtof "45 " 0) 0.785398
        [InlineData("45 ", 0, "0.785398")]
        // AutoCAD 2021 (q1): (angtof "S" 4) 4.71239
        [InlineData("S", 4, "4.71239")]
        // AutoCAD 2021 (q1): (angtof "W" 4) 3.14159
        [InlineData("W", 4, "3.14159")]
        // AutoCAD 2021 (q1): (angtof "90" 4) 1.5708
        [InlineData("90", 4, "1.5708")]
        // AutoCAD 2021 (q1): (angtof "1e400" 0) nil
        [InlineData("1e400", 0, "nil")]
        // AutoCAD 2021 (q1): (angtof "-0" 0) 0.0
        [InlineData("-0", 0, "0.0")]
        // AutoCAD 2021 (q1): (angtof "720" 0) 0.0
        [InlineData("720", 0, "0.0")]
        // AutoCAD 2021 (q1): (angtof "-1e-20" 0) 0.0
        [InlineData("-1e-20", 0, "0.0")]
        public void AnAngleTyped_IsReadAsAutoCadReadsIt(string text, int mode, string printed)
        {
            AssertReads(printed, LispUnits.Angtof(text, mode));
        }

        [Fact]
        public void AnAngtofModeOutsideZeroToFour_IsRefusedWithTheMeasuredWording()
        {
            // AutoCAD 2021 (p2): (angtof "90" 5) ; error: bad argument value: angtof mode: 5
            Assert.Equal(
                "angtof mode: 5",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Angtof("90", 5)).Message
            );
            // AutoCAD 2021 (q1): (angtof "1.5" -1) ; error: bad argument value: angtof mode: -1
            Assert.Equal(
                "angtof mode: -1",
                Assert.Throws<ArgumentOutOfRangeException>(() => LispUnits.Angtof("1.5", -1)).Message
            );
        }

        [Theory]
        // AutoCAD 2021 (accoreconsole, en-US, blank drawing, DIMZIN 0): angtos at high precision (0..20) across modes 0-4.
        // 0: decimal degrees, DMS (13 second decimals max), grads, radians, surveyor (9 second decimals max).
        [InlineData(0.0, 0, 15, "0.000000000000000")]
        [InlineData(0.0, 0, 20, "0.000000000000000")]
        [InlineData(0.0, 1, 16, "0d0'0.000000000000\"")]
        [InlineData(0.0, 1, 17, "0d0'0.0000000000000\"")]
        [InlineData(0.0, 1, 20, "0d0'0.0000000000000\"")]
        [InlineData(0.0, 2, 20, "0.000000000000000g")]
        [InlineData(0.0, 3, 20, "0.000000000000000r")]
        [InlineData(0.0, 4, 20, "E")]
        // 0.1 radians
        [InlineData(0.1, 0, 15, "5.729577951308232")]
        [InlineData(0.1, 0, 20, "5.729577951308232")]
        [InlineData(0.1, 1, 15, "5d43'46.48062470964\"")]
        [InlineData(0.1, 1, 16, "5d43'46.480624709635\"")]
        [InlineData(0.1, 1, 17, "5d43'46.4806247096354\"")]
        [InlineData(0.1, 1, 20, "5d43'46.4806247096354\"")]
        [InlineData(0.1, 2, 15, "6.366197723675814g")]
        [InlineData(0.1, 2, 16, "6.366197723675813g")]
        [InlineData(0.1, 2, 20, "6.366197723675813g")]
        [InlineData(0.1, 3, 16, "0.1000000000000000r")]
        [InlineData(0.1, 3, 17, "0.09999999999999998r")]
        [InlineData(0.1, 3, 20, "0.09999999999999998r")]
        [InlineData(0.1, 4, 13, "N 84d16'13.519375290\" E")]
        [InlineData(0.1, 4, 16, "N 84d16'13.519375290\" E")]
        [InlineData(0.1, 4, 20, "N 84d16'13.519375290\" E")]
        // 1.4 radians
        [InlineData(1.4, 0, 13, "80.2140913183153")]
        [InlineData(1.4, 0, 14, "80.21409131831523")]
        [InlineData(1.4, 0, 16, "80.21409131831523")]
        [InlineData(1.4, 0, 20, "80.21409131831523")]
        [InlineData(1.4, 1, 15, "80d12'50.72874593487\"")]
        [InlineData(1.4, 1, 16, "80d12'50.728745934866\"")]
        [InlineData(1.4, 1, 17, "80d12'50.7287459348663\"")]
        [InlineData(1.4, 1, 20, "80d12'50.7287459348663\"")]
        [InlineData(1.4, 2, 14, "89.12676813146138g")]
        [InlineData(1.4, 2, 16, "89.12676813146138g")]
        [InlineData(1.4, 2, 20, "89.12676813146138g")]
        [InlineData(1.4, 3, 15, "1.400000000000000r")]
        [InlineData(1.4, 3, 16, "1.399999999999999r")]
        [InlineData(1.4, 3, 20, "1.399999999999999r")]
        [InlineData(1.4, 4, 13, "N 9d47'9.271254065\" E")]
        [InlineData(1.4, 4, 20, "N 9d47'9.271254065\" E")]
        // pi/3 radians
        [InlineData(Math.PI / 3.0, 0, 16, "60.00000000000000")]
        [InlineData(Math.PI / 3.0, 1, 14, "60d0'0.0000000000\"")]
        [InlineData(Math.PI / 3.0, 1, 15, "59d59'59.99999999997\"")]
        [InlineData(Math.PI / 3.0, 1, 16, "59d59'59.999999999974\"")]
        [InlineData(Math.PI / 3.0, 1, 17, "59d59'59.9999999999744\"")]
        [InlineData(Math.PI / 3.0, 1, 20, "59d59'59.9999999999744\"")]
        [InlineData(Math.PI / 3.0, 2, 16, "66.66666666666666g")]
        [InlineData(Math.PI / 3.0, 3, 15, "1.047197551196598r")]
        [InlineData(Math.PI / 3.0, 3, 16, "1.047197551196597r")]
        [InlineData(Math.PI / 3.0, 4, 16, "N 30d0'0.000000000\" E")]
        // 2*pi - 1e-12 radians (mode 0 and 1 wrap to 0 at low precision; mode 2 prints 400g and mode 3 prints 6.2832r)
        [InlineData(2.0 * Math.PI - 1E-12, 0, 8, "0.00000000")]
        [InlineData(2.0 * Math.PI - 1E-12, 0, 16, "359.9999999999427")]
        [InlineData(2.0 * Math.PI - 1E-12, 1, 8, "0d0'0.0000\"")]
        [InlineData(2.0 * Math.PI - 1E-12, 1, 16, "359d59'59.999999793727\"")]
        [InlineData(2.0 * Math.PI - 1E-12, 1, 17, "359d59'59.9999997937266\"")]
        [InlineData(2.0 * Math.PI - 1E-12, 2, 0, "400g")]
        [InlineData(2.0 * Math.PI - 1E-12, 2, 4, "400.0000g")]
        [InlineData(2.0 * Math.PI - 1E-12, 2, 16, "399.9999999999364g")]
        [InlineData(2.0 * Math.PI - 1E-12, 3, 4, "6.2832r")]
        [InlineData(2.0 * Math.PI - 1E-12, 3, 15, "6.283185307178587r")]
        [InlineData(2.0 * Math.PI - 1E-12, 3, 16, "6.283185307178586r")]
        [InlineData(2.0 * Math.PI - 1E-12, 4, 8, "E")]
        [InlineData(2.0 * Math.PI - 1E-12, 4, 13, "S 89d59'59.999999794\" E")]
        [InlineData(2.0 * Math.PI - 1E-12, 4, 20, "S 89d59'59.999999794\" E")]
        // -0.5 radians
        [InlineData(-0.5, 0, 16, "331.3521102434588")]
        [InlineData(-0.5, 1, 16, "331d21'7.596876451717\"")]
        [InlineData(-0.5, 1, 17, "331d21'7.5968764517165\"")]
        [InlineData(-0.5, 1, 20, "331d21'7.5968764517165\"")]
        [InlineData(-0.5, 2, 16, "368.1690113816209g")]
        [InlineData(-0.5, 3, 15, "5.783185307179587r")]
        [InlineData(-0.5, 3, 16, "5.783185307179586r")]
        [InlineData(-0.5, 4, 16, "S 61d21'7.596876452\" E")]
        // 100 and -100 radians (multi-turn wrap)
        [InlineData(100.0, 0, 16, "329.5779513082320")]
        [InlineData(100.0, 1, 16, "329d34'40.624709635208\"")]
        [InlineData(100.0, 1, 17, "329d34'40.6247096352081\"")]
        [InlineData(100.0, 2, 16, "366.1977236758133g")]
        [InlineData(100.0, 3, 15, "5.752220392306202r")]
        [InlineData(100.0, 3, 16, "5.752220392306201r")]
        [InlineData(100.0, 4, 16, "S 59d34'40.624709635\" E")]
        [InlineData(-100.0, 1, 16, "30d25'19.375290364779\"")]
        [InlineData(-100.0, 1, 17, "30d25'19.3752903647791\"")]
        [InlineData(-100.0, 3, 16, "0.5309649148733851r")]
        [InlineData(-100.0, 3, 17, "0.5309649148733850r")]
        // Reviewer's misc22 follow-up angles (0.7, 1.0, 1.5, 3.0)
        [InlineData(0.7, 1, 16, "40d6'25.364372967433\"")]
        [InlineData(0.7, 1, 20, "40d6'25.3643729674332\"")]
        [InlineData(0.7, 2, 16, "44.56338406573069g")]
        [InlineData(1.0, 1, 16, "57d17'44.806247096362\"")]
        [InlineData(1.0, 1, 20, "57d17'44.8062470963623\"")]
        [InlineData(1.5, 1, 16, "85d56'37.209370644543\"")]
        [InlineData(1.5, 1, 20, "85d56'37.2093706445435\"")]
        [InlineData(3.0, 1, 16, "171d53'14.418741289087\"")]
        [InlineData(3.0, 1, 20, "171d53'14.4187412890870\"")]
        public void AnAngleAtHighPrecision_MatchesAutoCad2021AcrossAllModes(
            double radians,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (accoreconsole, DIMZIN 8): trailing zeros dropped on decimal modes at high precision.
        [InlineData(0.1, 3, 16, 8, "0.1r")]
        [InlineData(0.1, 3, 20, 8, "0.09999999999999998r")]
        [InlineData(1.4, 3, 15, 8, "1.4r")]
        [InlineData(1.4, 3, 16, 8, "1.399999999999999r")]
        [InlineData(1.4, 2, 20, 8, "89.12676813146138g")]
        [InlineData(0.0, 0, 20, 8, "0")]
        [InlineData(Math.PI / 3.0, 0, 20, 8, "60")]
        public void AnAngleAtHighPrecisionWithDimzin_MatchesAutoCad2021(
            double radians,
            int mode,
            int precision,
            int dimzin,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, mode, precision, dimzin));
        }

        [Theory]
        // AutoCAD 2021 (accoreconsole, en-US, blank drawing, DIMZIN 0): half-unit rounding across modes 0-4 and
        // precisions 0-4, plus angles one ULP under a full turn.
        [InlineData(11.5 * (Math.PI / 180.0), 1, 0, "11d")]
        [InlineData(5.5 * (Math.PI / 180.0), 1, 0, "6d")]
        [InlineData(5.5 * (Math.PI / 180.0), 0, 0, "6")]
        [InlineData(34.5 * (Math.PI / 180.0), 0, 0, "35")]
        [InlineData(33.5 * (Math.PI / 180.0), 4, 0, "N 57d E")]
        [InlineData(2.75 * (Math.PI / 180.0), 0, 1, "2.8")]
        [InlineData((21.5 / 3600.0) * (Math.PI / 180.0), 1, 4, "0d0'22\"")]
        [InlineData(0.905, 3, 2, "0.90r")]
        [InlineData(0.955, 3, 2, "0.95r")]
        [InlineData(255.5 * (Math.PI / 200.0), 2, 0, "256g")]
        [InlineData(6.275, 3, 1, "6.3r")]
        // DMS and Surveyor half-minute / half-degree boundaries (degrees + 0.5/60 and HalfPi/ThreeHalfPi in radians).
        [InlineData((2.5 / 60.0) * (Math.PI / 180.0), 1, 2, "0d2'")]
        [InlineData((5.5 / 60.0) * (Math.PI / 180.0), 1, 2, "0d5'")]
        [InlineData((30.5 / 60.0) * (Math.PI / 180.0), 1, 1, "0d30'")]
        [InlineData((14.5 / 60.0) * (Math.PI / 180.0), 4, 2, "N 89d45' E")]
        [InlineData((29.5 / 60.0) * (Math.PI / 180.0), 4, 2, "N 89d30' E")]
        [InlineData(26.5 * (Math.PI / 180.0), 4, 0, "N 63d E")]
        [InlineData(89.5 * (Math.PI / 180.0), 4, 0, "N 0d E")]
        [InlineData(90.5 * (Math.PI / 180.0), 4, 0, "N 0d W")]
        [InlineData(135.5 * (Math.PI / 180.0), 4, 0, "N 45d W")]
        // One ULP under a full turn (2*pi - 2^-50) across all five modes.
        [InlineData(2.0 * Math.PI - 8.8817841970012523E-16, 0, 16, "0.000000000000000")]
        [InlineData(2.0 * Math.PI - 8.8817841970012523E-16, 1, 17, "359d59'59.9999999997954\"")]
        [InlineData(2.0 * Math.PI - 8.8817841970012523E-16, 2, 0, "400g")]
        [InlineData(2.0 * Math.PI - 8.8817841970012523E-16, 3, 16, "6.283185307179585r")]
        [InlineData(2.0 * Math.PI - 8.8817841970012523E-16, 4, 0, "S 90d E")]
        public void AnAngleAtHalfUnitAndFullTurnBoundaries_MatchesAutoCad2021(
            double radians,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 (accoreconsole, en-US, blank drawing): Surveyor precision-0 E/W window around 0.5 deg and 29 min.
        [InlineData(0.5 * (Math.PI / 180.0), "E")]
        [InlineData(0.5 * (Math.PI / 180.0) + 1E-14, "N 89d E")]
        [InlineData(0.5 * (Math.PI / 180.0) + 1E-12, "N 89d E")]
        [InlineData(0.5 * (Math.PI / 180.0) + 1E-11, "N 89d E")]
        [InlineData((0.5 - 1.0 / 60.0) * (Math.PI / 180.0), "E")]
        [InlineData((0.5 - 1.0 / 60.0) * (Math.PI / 180.0) - 1E-15, "N 90d E")]
        [InlineData(0.0, "N 90d E")]
        [InlineData(0.5 * Math.PI, "N 0d W")]
        [InlineData(Math.PI, "S 90d W")]
        [InlineData(1.5 * Math.PI, "S 0d E")]
        public void AnAngleInSurveyorsPrecisionZero_MatchesAutoCad2021CardinalWindow(double radians, string expected)
        {
            Assert.Equal(expected, LispUnits.Angtos(radians, 4, 0, 0));
        }

        [Fact]
        public void AnAngleOfNegativeZero_ReadsAsPositiveNought()
        {
            // AutoCAD 2021 (q1): (angtof "-0" 0) 0.0, which prints as 0.0 and not -0.0
            double? read = LispUnits.Angtof("-0", 0);

            Assert.NotNull(read);
            Assert.True(BitConverter.DoubleToInt64Bits(read.Value) >= 0L);
        }

        [Theory]
        // AutoCAD 2021 accoreconsole: rounding at the 16th digit across 1e14..1e17 and both signs.
        // AutoCAD normalizes with a binary table of negative powers of 10 (1e-256..1e-1), adds half-ULP rounding
        // (+ 6*eps fuzz below 16 significant digits; + 2.5e-16 when decimal mode clamps places at exp 1..15),
        // then extracts digits by truncation.
        [InlineData(1E14 + 0.05, 2, 0, "100000000000000")]
        [InlineData(1E14 + 0.05, 2, 1, "100000000000000.1")]
        [InlineData(1E14 + 0.05, 2, 2, "100000000000000.0")]
        [InlineData(999999999999999.0, 2, 0, "999999999999999")]
        [InlineData(999999999999999.0, 2, 2, "999999999999999.1")]
        [InlineData(999999999999999.25, 2, 0, "1000000000000000")]
        [InlineData(999999999999999.25, 2, 2, "999999999999999.2")]
        [InlineData(-999999999999999.0, 2, 8, "-999999999999999.1")]
        [InlineData(-999999999999999.25, 2, 0, "-1000000000000000")]
        [InlineData(1E15 + 0.25, 2, 0, "1000000000000000")]
        [InlineData(1E15 + 0.375, 2, 0, "1000000000000001")]
        [InlineData(1E15 + 0.375, 2, 8, "1000000000000000")]
        [InlineData(1E15 + 0.5, 2, 0, "1000000000000001")]
        [InlineData(1E15 + 0.5, 2, 2, "1000000000000000")]
        [InlineData(1E15 + 0.5, 2, 8, "1000000000000000")]
        [InlineData(1E15 + 0.625, 2, 8, "1000000000000000")]
        [InlineData(1E15 + 0.75, 2, 8, "1000000000000001")]
        [InlineData(1E15 + 1.5, 2, 0, "1000000000000001")]
        [InlineData(1E15 + 1.5, 2, 8, "1000000000000001")]
        [InlineData(1E15 + 1.625, 2, 0, "1000000000000002")]
        [InlineData(1E15 + 1.625, 2, 8, "1000000000000001")]
        [InlineData(1E15 + 1.75, 2, 8, "1000000000000002")]
        [InlineData(1E15 + 2.5, 2, 0, "1000000000000003")]
        [InlineData(1E15 + 2.5, 2, 8, "1000000000000002")]
        [InlineData(1E15 + 3.5, 2, 0, "1000000000000004")]
        [InlineData(1E15 + 3.5, 2, 8, "1000000000000003")]
        [InlineData(-(1E15 + 0.5), 2, 0, "-1000000000000001")]
        [InlineData(-(1E15 + 0.5), 2, 8, "-1000000000000000")]
        [InlineData(-(1E15 + 0.75), 2, 8, "-1000000000000001")]
        [InlineData(-(1E15 + 2.5), 2, 8, "-1000000000000002")]
        [InlineData(2E15 + 0.5, 2, 8, "2000000000000000")]
        [InlineData(2E15 + 1.5, 2, 8, "2000000000000002")]
        [InlineData(3E15 + 0.5, 2, 8, "3000000000000001")]
        [InlineData(4E15 + 0.5, 2, 0, "4000000000000001")]
        [InlineData(4E15 + 0.5, 2, 8, "4000000000000000")]
        [InlineData(5E15 + 0.5, 2, 8, "5000000000000000")]
        [InlineData(8E15 + 1.0, 2, 8, "8000000000000001")]
        [InlineData(9007199254740990.0, 2, 8, "9007199254740992")]
        [InlineData(9007199254740996.0, 2, 8, "9007199254740998")]
        [InlineData(9999999999999980.0, 2, 8, "9999999999999982")]
        [InlineData(9999999999999982.0, 2, 8, "9999999999999982")]
        [InlineData(9999999999999984.0, 2, 8, "9999999999999985")]
        [InlineData(9999999999999986.0, 2, 8, "9999999999999987")]
        [InlineData(9999999999999988.0, 2, 8, "9999999999999989")]
        [InlineData(9999999999999990.0, 2, 8, "9999999999999992")]
        [InlineData(9999999999999992.0, 2, 8, "9999999999999992")]
        [InlineData(9999999999999994.0, 2, 8, "9999999999999994")]
        [InlineData(9999999999999996.0, 2, 8, "9999999999999998")]
        [InlineData(9999999999999996.0, 1, 15, "9.999999999999998E+15")]
        [InlineData(-9999999999999984.0, 2, 8, "-9999999999999985")]
        [InlineData(-9999999999999996.0, 2, 8, "-9999999999999998")]
        [InlineData(-9999999999999998.0, 2, 8, "-1.00000000E+16")]
        [InlineData(1E16 + 10.0, 2, 15, "1.000000000000001E+16")]
        [InlineData(1E16 + 10.0, 2, 16, "1.000000000000000E+16")]
        [InlineData(1E16 + 12.0, 2, 16, "1.000000000000001E+16")]
        [InlineData(1E17 + 48.0, 2, 15, "1.000000000000001E+17")]
        [InlineData(1E17 + 48.0, 2, 16, "1.000000000000000E+17")]
        [InlineData(-1E17, 2, 8, "-1.00000000E+17")]
        public void RoundingAtTheSixteenthDigit_MatchesAutoCad2021AcrossMagnitudesAndSigns(
            double value,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 accoreconsole: rtos mode 5 and mode 4 precision 8..40 (32-bit shift 1 << (prec & 31) and 24-char limit).
        [InlineData(0.3, 5, 8, "77/256")]
        [InlineData(0.3, 5, 10, "307/1024")]
        [InlineData(0.3, 5, 16, "19661/65536")]
        [InlineData(0.3, 5, 24, "5033165/16777216")]
        [InlineData(0.3, 5, 30, "322122547/1073741824")]
        [InlineData(0.3, 5, 31, "-644245093/-2147483648")]
        [InlineData(0.3, 5, 32, "0")]
        [InlineData(0.3, 5, 33, "1/2")]
        [InlineData(0.3, 5, 34, "1/4")]
        [InlineData(0.3, 5, 36, "5/16")]
        [InlineData(0.3, 5, 38, "19/64")]
        [InlineData(0.3, 5, 40, "77/256")]
        [InlineData(0.3, 5, 63, "-644245093/-2147483648")]
        [InlineData(0.3, 5, 64, "0")]
        [InlineData(0.3, 5, 100, "5/16")]
        [InlineData(0.3, 4, 31, "-644245093/-2147483648\"")]
        [InlineData(0.3, 4, 32, "0\"")]
        [InlineData(0.3, 4, 40, "77/256\"")]
        [InlineData(-0.3, 5, 31, "--644245093/-2147483648")]
        [InlineData(-0.3, 4, 31, "--644245093/-2147483648\"")]
        [InlineData(1.0 / 3.0, 5, 8, "85/256")]
        [InlineData(1.0 / 3.0, 5, 20, "349525/1048576")]
        [InlineData(1.0 / 3.0, 5, 30, "357913941/1073741824")]
        [InlineData(1.0 / 3.0, 5, 31, "-357913941/-1073741824")]
        [InlineData(1.0 / 3.0, 5, 32, "0")]
        [InlineData(1.0 / 3.0, 5, 33, "1/2")]
        [InlineData(1.0 / 3.0, 5, 35, "3/8")]
        [InlineData(1.0 / 3.0, 5, 40, "85/256")]
        [InlineData(1.0 / 3.0, 4, 31, "-357913941/-1073741824\"")]
        [InlineData(1.0 / 3.0, 4, 40, "85/256\"")]
        [InlineData(2.71828, 5, 8, "2 23/32")]
        [InlineData(2.71828, 5, 11, "2 1471/2048")]
        [InlineData(2.71828, 5, 15, "2 23537/32768")]
        [InlineData(2.71828, 5, 30, "2 771247277/1073741824")]
        [InlineData(2.71828, 5, 31, "2 -771247277/-1073741824")]
        [InlineData(2.71828, 4, 31, "2.718280000000000E+00")]
        [InlineData(-2.71828, 5, 31, "-2.718280000000000E+00")]
        [InlineData(2.71828, 5, 32, "3")]
        [InlineData(2.71828, 5, 33, "2 1/2")]
        [InlineData(2.71828, 5, 36, "2 11/16")]
        [InlineData(2.71828, 5, 40, "2 23/32")]
        [InlineData(2.71828, 4, 40, "2 23/32\"")]
        [InlineData(123.3, 5, 30, "123 322122547/1073741824")]
        [InlineData(1234.3, 5, 30, "1.234300000000000E+03")]
        [InlineData(12.3, 4, 30, "1.230000000000000E+01")]
        public void FractionalAndArchitecturalLengthsAtHighPrecision_WrapLikeAutoCad2021(
            double value,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 accoreconsole: modes 1-5 at precision 0..10 for 1e15, 1e16, -1e15.
        [InlineData(1E15, 1, 0, "1E+15")]
        [InlineData(1E15, 1, 8, "1.00000000E+15")]
        [InlineData(1E15, 1, 10, "1.0000000000E+15")]
        [InlineData(1E15, 2, 0, "1000000000000000")]
        [InlineData(1E15, 2, 8, "1000000000000000")]
        [InlineData(1E15, 2, 10, "1000000000000000")]
        [InlineData(1E15, 3, 0, "1E+15")]
        [InlineData(1E15, 3, 4, "1.0000E+15")]
        [InlineData(1E15, 3, 8, "1.00000000E+15")]
        [InlineData(1E15, 3, 10, "1.0000000000E+15")]
        [InlineData(1E15, 4, 0, "1E+15")]
        [InlineData(1E15, 4, 4, "1.0000E+15")]
        [InlineData(1E15, 4, 8, "1.00000000E+15")]
        [InlineData(1E15, 4, 10, "1.0000000000E+15")]
        [InlineData(1E15, 5, 0, "1E+15")]
        [InlineData(1E15, 5, 4, "1.0000E+15")]
        [InlineData(1E15, 5, 8, "1.00000000E+15")]
        [InlineData(1E15, 5, 10, "1.0000000000E+15")]
        [InlineData(1E16, 1, 8, "1.00000000E+16")]
        [InlineData(1E16, 2, 8, "1.00000000E+16")]
        [InlineData(1E16, 3, 8, "1.00000000E+16")]
        [InlineData(1E16, 4, 0, "1E+16")]
        [InlineData(1E16, 4, 8, "1.00000000E+16")]
        [InlineData(1E16, 4, 10, "1.0000000000E+16")]
        [InlineData(1E16, 5, 0, "1E+16")]
        [InlineData(1E16, 5, 8, "1.00000000E+16")]
        [InlineData(1E16, 5, 10, "1.0000000000E+16")]
        [InlineData(-1E15, 1, 8, "-1.00000000E+15")]
        [InlineData(-1E15, 2, 8, "-1000000000000000")]
        [InlineData(-1E15, 3, 8, "-1.00000000E+15")]
        [InlineData(-1E15, 4, 0, "-1E+15")]
        [InlineData(-1E15, 4, 8, "-1.00000000E+15")]
        [InlineData(-1E15, 4, 10, "-1.0000000000E+15")]
        [InlineData(-1E15, 5, 0, "-1E+15")]
        [InlineData(-1E15, 5, 8, "-1.00000000E+15")]
        [InlineData(-1E15, 5, 10, "-1.0000000000E+15")]
        // Exact 119999000000 threshold, 24-char engineering fallback, and architectural NaN:
        [InlineData(119999000000.0, 5, 2, "-2147483648 -1/0")]
        [InlineData(119999000001.0, 5, 2, "1.20E+11")]
        [InlineData(25769803775.0, 3, 8, "2147483647'-11.00000000\"")]
        [InlineData(-25769803775.0, 3, 8, "-2.57698038E+10")]
        [InlineData(25769803776.0, 3, 2, "2.58E+10")]
        [InlineData(25769803776.0, 4, 2, "2.58E+10")]
        [InlineData(double.NaN, 4, 2, "0.00E+00")]
        public void LargeLengthsInEngineeringArchitecturalAndFractionalModes_SwitchToScientificLikeAutoCad2021(
            double value,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
        }

        [Theory]
        // AutoCAD 2021 accoreconsole: int extremes 2147483647, -2147483648, 2147483648.0 across modes 1-5.
        [InlineData(2147483647.0, 1, 2, "2.15E+09")]
        [InlineData(2147483647.0, 2, 2, "2147483647.00")]
        [InlineData(2147483647.0, 2, 8, "2147483647.000000")]
        [InlineData(2147483647.0, 3, 2, "178956970'-7.00\"")]
        [InlineData(2147483647.0, 4, 2, "178956970'-7\"")]
        [InlineData(2147483647.0, 5, 2, "2147483647")]
        [InlineData(2147483647.5, 5, 0, "-2147483648")]
        [InlineData(2147483647.5, 5, 2, "2147483647 1/2")]
        [InlineData(-2147483648.0, 1, 2, "-2.15E+09")]
        [InlineData(-2147483648.0, 2, 2, "-2147483648.00")]
        [InlineData(-2147483648.0, 2, 8, "-2147483648.000000")]
        [InlineData(-2147483648.0, 3, 2, "-178956970'-8.00\"")]
        [InlineData(-2147483648.0, 4, 2, "-178956970'-8\"")]
        [InlineData(-2147483648.0, 5, 0, "--2147483648 -1/0")]
        [InlineData(-2147483648.0, 5, 2, "--2147483648 -1/0")]
        [InlineData(-2147483648.0, 5, 8, "--2147483648 -1/0")]
        [InlineData(2147483648.0, 1, 2, "2.15E+09")]
        [InlineData(2147483648.0, 2, 2, "2147483648.00")]
        [InlineData(2147483648.0, 2, 8, "2147483648.000000")]
        [InlineData(2147483648.0, 3, 2, "178956970'-8.00\"")]
        [InlineData(2147483648.0, 4, 2, "178956970'-8\"")]
        [InlineData(2147483648.0, 5, 0, "-2147483648 -1/0")]
        [InlineData(2147483648.0, 5, 2, "-2147483648 -1/0")]
        [InlineData(2147483648.0, 5, 8, "-2147483648 -1/0")]
        [InlineData(-2147483649.0, 3, 2, "-178956970'-9.00\"")]
        [InlineData(-2147483649.0, 4, 2, "-178956970'-9\"")]
        [InlineData(-2147483649.0, 5, 2, "--2147483648 -1/0")]
        public void IntExtremesAcrossAllModes_MatchAutoCad2021(double value, int mode, int precision, string expected)
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
        }

        [Fact]
        public void FractionalModeAcrossPrecisionsEightToForty_MatchesEveryAutoCad2021Measurement()
        {
            // AutoCAD 2021 accoreconsole: (rtos x 5 prec) for prec = 8..40 on 0.3, 1/3, and 2.71828.
            string[] expectedPointThree =
            {
                "77/256",
                "77/256",
                "307/1024",
                "307/1024",
                "1229/4096",
                "1229/4096",
                "4915/16384",
                "4915/16384",
                "19661/65536",
                "19661/65536",
                "78643/262144",
                "78643/262144",
                "314573/1048576",
                "314573/1048576",
                "1258291/4194304",
                "1258291/4194304",
                "5033165/16777216",
                "5033165/16777216",
                "20132659/67108864",
                "20132659/67108864",
                "80530637/268435456",
                "80530637/268435456",
                "322122547/1073741824",
                "-644245093/-2147483648",
                "0",
                "1/2",
                "1/4",
                "1/4",
                "5/16",
                "5/16",
                "19/64",
                "19/64",
                "77/256",
            };
            string[] expectedOneThird =
            {
                "85/256",
                "171/512",
                "341/1024",
                "683/2048",
                "1365/4096",
                "2731/8192",
                "5461/16384",
                "10923/32768",
                "21845/65536",
                "43691/131072",
                "87381/262144",
                "174763/524288",
                "349525/1048576",
                "699051/2097152",
                "1398101/4194304",
                "2796203/8388608",
                "5592405/16777216",
                "11184811/33554432",
                "22369621/67108864",
                "44739243/134217728",
                "89478485/268435456",
                "178956971/536870912",
                "357913941/1073741824",
                "-357913941/-1073741824",
                "0",
                "1/2",
                "1/4",
                "3/8",
                "5/16",
                "11/32",
                "21/64",
                "43/128",
                "85/256",
            };
            string[] expectedEuler =
            {
                "2 23/32",
                "2 23/32",
                "2 23/32",
                "2 1471/2048",
                "2 1471/2048",
                "2 1471/2048",
                "2 1471/2048",
                "2 23537/32768",
                "2 47073/65536",
                "2 47073/65536",
                "2 188293/262144",
                "2 188293/262144",
                "2 753171/1048576",
                "2 753171/1048576",
                "2 3012685/4194304",
                "2 6025369/8388608",
                "2 12050739/16777216",
                "2 24101477/33554432",
                "2 48202955/67108864",
                "2 48202955/67108864",
                "2 192811819/268435456",
                "2 385623639/536870912",
                "2 771247277/1073741824",
                "2 -771247277/-1073741824",
                "3",
                "2 1/2",
                "2 3/4",
                "2 3/4",
                "2 11/16",
                "2 23/32",
                "2 23/32",
                "2 23/32",
                "2 23/32",
            };

            for (int precision = 8; precision <= 40; precision++)
            {
                Assert.Equal(expectedPointThree[precision - 8], LispUnits.Rtos(0.3, 5, precision, 0));
                Assert.Equal(expectedOneThird[precision - 8], LispUnits.Rtos(1.0 / 3.0, 5, precision, 0));
                Assert.Equal(expectedEuler[precision - 8], LispUnits.Rtos(2.71828, 5, precision, 0));
            }
        }

        [Fact]
        public void ModesOneToFiveAtPrecisionsZeroToTenForLargePowers_MatchAutoCad2021()
        {
            // AutoCAD 2021 accoreconsole: (rtos val mode prec) for modes 1..5, prec 0..10 on 1e15, 1e16, and -1e15.
            double[] values = { 1E15, 1E16, -1E15 };

            foreach (double value in values)
            {
                string sign = value < 0.0 ? "-" : string.Empty;
                int exp = Math.Abs(value) >= 1E16 ? 16 : 15;

                for (int mode = 1; mode <= 5; mode++)
                {
                    for (int precision = 0; precision <= 10; precision++)
                    {
                        string expected =
                            mode == 2 && exp == 15
                                ? sign + "1000000000000000"
                                : sign
                                    + (precision == 0 ? "1" : "1." + new string('0', precision))
                                    + "E+"
                                    + exp.ToString(CultureInfo.InvariantCulture);
                        Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
                    }
                }
            }
        }

        /// <summary>
        /// A number as AutoCAD printed it (six significant digits, so within half a unit of the sixth) or "nil" for none.
        /// </summary>
        private static void AssertReads(string printed, double? actual)
        {
            if (printed == "nil")
            {
                Assert.Null(actual);
                return;
            }

            Assert.NotNull(actual);
            double expected = double.Parse(printed, CultureInfo.InvariantCulture);
            Assert.Equal(expected, actual.Value, Math.Max(Math.Abs(expected), 1E-3) * 5.1E-6);
        }
    }
}
