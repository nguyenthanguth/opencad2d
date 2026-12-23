using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The width DesignCenter's column had before, as read from the settings file.</summary>
    public sealed class DesignCenterWidenedReadTests
    {
        [Theory]
        [InlineData("312", true)]
        [InlineData("180", true)]
        [InlineData("600", true)]
        [InlineData("50", false)]
        [InlineData("5000", false)]
        [InlineData("1e400", false)]
        public void AWidthNoColumnCanHave_IsNotTaken(string from, bool taken)
        {
            string path = Path.Combine(Path.GetTempPath(), "gk-designcenter-" + Guid.NewGuid().ToString("N") + ".json");

            try
            {
                File.WriteAllText(
                    path,
                    "{ \"designCenterWidened\": { \"from\": " + from + ", \"ofProperties\": true } }"
                );

                Assert.Equal(taken, GlobalSettings.Load(path).DesignCenterWidened.HasValue);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
