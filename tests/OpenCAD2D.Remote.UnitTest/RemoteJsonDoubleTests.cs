using System;
using System.Globalization;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>A double written in a message comes back as the same double, on .NET Framework too.</summary>
    public class RemoteJsonDoubleTests
    {
        [Fact]
        public void ADoubleThatFrameworksRDoesNotRoundTrip_IsWrittenWithEnoughDigits()
        {
            const double value = 0.84551240822557006;

            string text = RemoteJson.Write(new JsonObject().Set("x", value));
            var back = (JsonObject)RemoteJson.Parse(text);

            Assert.Equal(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(back.GetDouble("x")));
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
        }

        [Fact]
        public void ANumberTypedIntoACommand_IsWrittenAsTheMessagesAre()
        {
            double value = 0.84551240822557006;

            string text = RemoteJson.Number(value);

            Assert.Equal(
                BitConverter.DoubleToInt64Bits(value),
                BitConverter.DoubleToInt64Bits(double.Parse(text, CultureInfo.InvariantCulture))
            );
            Assert.Equal("0.1", RemoteJson.Number(0.1));
        }
    }
}
