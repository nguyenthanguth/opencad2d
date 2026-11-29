using System;
using System.Globalization;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A double in a message comes back as the same double between .NET Framework and .NET 8. The bits below were worked out on
    /// .NET 8 (<c>BitConverter.DoubleToInt64Bits</c> and its <c>"R"</c> and <c>"G17"</c> text), not by a round trip on this runtime:
    /// the Framework's own parser and its <c>"R"</c> are each wrong for some numbers.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class RemoteJsonDoubleTests
    {
        /// <summary>The text .NET 8 writes for a coordinate, and its bits: .NET Framework's parser reads each of them a unit in the last place off.</summary>
        public static readonly object[][] WrittenByNet8 =
        {
            new object[] { 0x40B0EAE90C4B15D2L, "4330.910343830898" },
            new object[] { 0x40B768667E0310CDL, "5992.400360290148" },
            new object[] { 0x40C0E9EC8C3F83D9L, "8659.84803003252" },
            new object[] { 0x40B5C5D779E76BAFL, "5573.841703857222" },
            new object[] { 0x40871C0B68AA3817L, "739.505570726239" },
            new object[] { 0x408185B3FF330B68L, "560.712889097963" },
            new object[] { 0x40B6896E3BEC72DDL, "5769.430601861995" },
            new object[] { 0x40B8770D7D556E1BL, "6263.052693690664" },
            new object[] { 0x4340000000000000L, "9007199254740993.0" },
            new object[] { 0x4340000000000002L, "9007199254740995.0" },
            new object[] { 0x44B52D02C7E14AF6L, "1e23" },
            new object[] { 0x3FB999999999999AL, "0.1" },
        };

        /// <summary>The bits of a coordinate and the shortest of its 15, 16 and 17 digit texts that .NET 8 reads back to it: .NET Framework's <c>"R"</c> text of each reads a unit in the last place off on .NET 8.</summary>
        public static readonly object[][] FrameworkRIsWrong =
        {
            new object[] { 0x40C34680B3DDED01L, "9869.005489102101" },
            new object[] { 0x40B5A1B4B6B66369L, "5537.7059129708005" },
            new object[] { 0x40C2DED1A3C13DA4L, "9661.637809901331" },
            new object[] { 0x409C502C5C66A058L, "1812.0433212314001" },
            new object[] { 0x40C2F504ED2C3A0AL, "9706.038487938251" },
            new object[] { 0x40B3500EAE37601DL, "4944.0573458299305" },
            new object[] { 0x40C2F56B788BCAD7L, "9706.839616273921" },
            new object[] { 0x40B5A3A2B9632746L, "5539.6356412859805" },
        };

        /// <summary>
        /// Texts near the ends of the range of a double and the bits .NET 8 reads them to: the smallest subnormal and the half way
        /// either side of it, the border of the subnormals and the normals, the largest double and one hair past it, and numbers
        /// of 300 and of 1E-300. .NET Framework's own parser is wrong for some of these, and the exact reader here once left
        /// everything past 1E290 and 1E-290 to it.
        /// </summary>
        public static readonly object[][] AtTheEndsOfTheRange =
        {
            new object[] { 0x0000000000000001L, "5e-324" },
            new object[] { 0x0000000000000001L, "4.9406564584124654e-324" },
            new object[] { 0x0000000000000000L, "2.4703282292062327e-324" },
            new object[] { 0x0000000000000001L, "2.4703282292062328e-324" },
            new object[] { 0x0000000000000001L, "7.4109846876186981e-324" },
            new object[] { 0x0000000000000002L, "1e-323" },
            new object[] { 0x0000000000000BDCL, "1.5e-320" },
            new object[] { 0x000012688B70E62BL, "1e-310" },
            new object[] { 0x00072EFF36F50501L, "9.99e-309" },
            new object[] { 0x000FFFFFFFFFFFFFL, "2.2250738585072011e-308" },
            new object[] { 0x0010000000000000L, "2.2250738585072014e-308" },
            new object[] { 0x00000245CBAEC7BAL, "123456789012345678901234567890e-340" },
            new object[] { 0x0000000000000000L, "0.000000000000000000000000000000000000000000000000000001e-270" },
            new object[] { 0x01A56E1FC2F8F359L, "1e-300" },
            new object[] { 0x7E37E43C8800759CL, "1e300" },
            new object[] { 0x7FEFFFFFFFFFFFFFL, "1.7976931348623157e308" },
        };

        [Fact]
        public void TheTextNet8Writes_IsReadToTheSameBitsHere()
        {
            foreach (object[] row in WrittenByNet8)
            {
                var message = (JsonArray)RemoteJson.Parse("[" + row[1] + "]");
                object value = message[0];
                double read = value is long whole ? whole : (double)value;

                Assert.True(
                    BitConverter.DoubleToInt64Bits(read) == (long)row[0],
                    row[1] + " was read as " + read.ToString("G17", CultureInfo.InvariantCulture)
                );
            }
        }

        [Fact]
        public void ATextNearTheEndsOfTheRangeOfADouble_IsReadToTheBitsNet8GivesIt()
        {
            foreach (object[] row in AtTheEndsOfTheRange)
            {
                double read = Read((string)row[1]);

                Assert.True(
                    BitConverter.DoubleToInt64Bits(read) == (long)row[0],
                    row[1] + " was read as " + read.ToString("G17", CultureInfo.InvariantCulture)
                );
            }
        }

        [Fact]
        public void ACoordinateFrameworksRTextGetsWrong_IsWrittenWithEnoughDigitsForNet8()
        {
            foreach (object[] row in FrameworkRIsWrong)
            {
                double value = BitConverter.Int64BitsToDouble((long)row[0]);

                Assert.Equal((string)row[1], RemoteJson.Number(value));
                Assert.Equal((string)row[1], RemoteJson.Write(new JsonArray { value }).Trim('[', ']'));
            }
        }

        [Fact]
        public void ASeededSweepOfCoordinates_ComesBackBitForBit()
        {
            var random = new Random(20261128);

            for (int i = 0; i < 100000; i++)
            {
                double value = random.NextDouble() * 10000.0;
                string text = RemoteJson.Write(new JsonObject().Set("x", value));
                var back = (JsonObject)RemoteJson.Parse(text);

                Assert.True(
                    BitConverter.DoubleToInt64Bits(value) == BitConverter.DoubleToInt64Bits(back.GetDouble("x")),
                    "came back changed: " + value.ToString("G17", CultureInfo.InvariantCulture) + " as " + text
                );
            }
        }

        [Fact]
        public void ADoubleThatHasAShortForm_IsStillWrittenShort()
        {
            Assert.Equal("{\"x\":0.1}", RemoteJson.Write(new JsonObject().Set("x", 0.1)));
            Assert.Equal("{\"x\":2.5}", RemoteJson.Write(new JsonObject().Set("x", 2.5)));
            Assert.Equal("0.1", RemoteJson.Number(0.1));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ANumberOfThreeHundredThousandDigits_IsReadQuicklyAndRoundedByWhatIsPastTheDigitsKept()
        {
            string zeros = new string('0', 300000);
            string ones = new string('1', 300000);

            var clock = System.Diagnostics.Stopwatch.StartNew();
            // 2^53 + 1 and a hair: past the half way, it rounds up, though the hair is 300 000 digits down.
            double above = Read("9007199254740993." + zeros + "1");
            double exactlyHalf = Read("9007199254740993." + zeros);
            double ninth = Read("0." + ones);
            clock.Stop();

            Assert.Equal(0x4340000000000001L, BitConverter.DoubleToInt64Bits(above));
            Assert.Equal(0x4340000000000000L, BitConverter.DoubleToInt64Bits(exactlyHalf));
            Assert.Equal(0x3FBC71C71C71C71CL, BitConverter.DoubleToInt64Bits(ninth));
            Assert.True(clock.ElapsedMilliseconds < 2000, "took " + clock.ElapsedMilliseconds + " ms");
        }

        private static double Read(string text)
        {
            object value = ((JsonArray)RemoteJson.Parse("[" + text + "]"))[0];
            return value is long whole ? whole : (double)value;
        }
    }
}
