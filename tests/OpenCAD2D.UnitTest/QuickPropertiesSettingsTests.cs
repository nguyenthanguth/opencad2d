using System;
using System.IO;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GlobalSettings keys for Quick Properties collapse and minimum visible rows (D-B4): defaults, range validation
    /// (1 to 30), Clone preservation, JSON round-trip under <c>panels</c>, and invalid-value fallback.
    /// </summary>
    public sealed class QuickPropertiesSettingsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-qpsettings-" + Guid.NewGuid().ToString("N")
        );

        public QuickPropertiesSettingsTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        [Fact]
        public void Defaults_AreCollapseOn_AndThreeMinimumRows()
        {
            var settings = new GlobalSettings();

            Assert.True(settings.QuickPropertiesCollapse);
            Assert.Equal(3, settings.QuickPropertiesMinRows);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(31)]
        public void QuickPropertiesMinRows_OutsideOneToThirty_Throws(int invalid)
        {
            var settings = new GlobalSettings();

            Assert.Throws<ArgumentOutOfRangeException>(() => settings.QuickPropertiesMinRows = invalid);
        }

        [Fact]
        public void QuickPropertiesSettings_RoundTripThroughJsonAndClone()
        {
            string path = Path.Combine(_folder, "settings.json");
            var settings = new GlobalSettings { QuickPropertiesCollapse = false, QuickPropertiesMinRows = 8 };

            GlobalSettings copy = settings.Clone();
            Assert.False(copy.QuickPropertiesCollapse);
            Assert.Equal(8, copy.QuickPropertiesMinRows);

            settings.Save(path);
            string json = File.ReadAllText(path);
            Assert.Contains("\"quickPropertiesCollapse\": false", json);
            Assert.Contains("\"quickPropertiesMinRows\": 8", json);

            GlobalSettings loaded = GlobalSettings.Load(path);
            Assert.False(loaded.QuickPropertiesCollapse);
            Assert.Equal(8, loaded.QuickPropertiesMinRows);
        }

        [Fact]
        public void QuickPropertiesMinRows_BoundaryValuesOneAndThirty_AreAccepted_AndInvalidJsonFallsBackToDefault()
        {
            var settings = new GlobalSettings { QuickPropertiesMinRows = 1 };
            Assert.Equal(1, settings.QuickPropertiesMinRows);
            settings.QuickPropertiesMinRows = 30;
            Assert.Equal(30, settings.QuickPropertiesMinRows);

            string path = Path.Combine(_folder, "bad.json");
            File.WriteAllText(
                path,
                "{\"panels\":{\"quickPropertiesCollapse\":\"nope\",\"quickPropertiesMinRows\":99}}",
                new UTF8Encoding(false)
            );
            GlobalSettings loaded = GlobalSettings.Load(path);
            Assert.True(loaded.QuickPropertiesCollapse);
            Assert.Equal(3, loaded.QuickPropertiesMinRows);
        }
    }
}
