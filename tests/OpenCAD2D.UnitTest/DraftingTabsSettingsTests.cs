using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Unit tests for the Core pieces of Drafting Settings tabs (U10 M4, item F): SELECTIONCYCLING range (-2 to 2)
    /// matching AutoCAD 2021, ToggleSelectionCycling sign handling, DYNPROMPT description, and GlobalSettings round-trip
    /// and validation for DynamicPrompt, QuickProperties quadrant/distance, and SelectionCycling placement/title bar.
    /// </summary>
    public sealed class DraftingTabsSettingsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-drafting-tabs-" + Guid.NewGuid().ToString("N")
        );

        public DraftingTabsSettingsTests()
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
        public void SelectionCyclingVariable_AcceptsMinusTwoToTwo_AndRefusesOutsideRange()
        {
            var document = CadDocument.From(new DxfDatabase("AC1027"), "sc.dxf");
            CadCommandSession session = Session(document);

            Run(session, "SELECTIONCYCLING", "-2");
            Assert.Equal(-2, document.SelectionCycling);

            Run(session, "SELECTIONCYCLING", "-1");
            Assert.Equal(-1, document.SelectionCycling);

            Run(session, "SELECTIONCYCLING", "3");
            Assert.Equal(
                "Requires an integer between -2 and 2.",
                session.History.Last(h => h.StartsWith("Requires", StringComparison.Ordinal))
            );
            session.Escape();

            // Restoring from negative via ToggleSelectionCycling keeps the list-box preference.
            session.ToggleSelectionCycling();
            Assert.Equal(1, document.SelectionCycling);
        }

        [Fact]
        public void Dynprompt_HasVariableDescription()
        {
            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("DYNPROMPT")));
        }

        [Fact]
        public void DraftingTabSettings_DefaultsMatchSpec()
        {
            var settings = new GlobalSettings();

            Assert.True(settings.DynamicPrompt);
            Assert.Equal("Top-Right", settings.QuickPropertiesQuadrant);
            Assert.Equal(50, settings.QuickPropertiesDistance);
            Assert.True(settings.QuickPropertiesCollapse);
            Assert.Equal(3, settings.QuickPropertiesMinRows);
            Assert.Equal("Top-Right", settings.SelectionCyclingQuadrant);
            Assert.Equal(25, settings.SelectionCyclingDistance);
            Assert.False(settings.SelectionCyclingStatic);
            Assert.True(settings.SelectionCyclingTitleBar);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(401)]
        public void DistanceSettings_OutsideZeroToFourHundred_Throw(int invalid)
        {
            var settings = new GlobalSettings();

            Assert.Throws<ArgumentOutOfRangeException>(() => settings.QuickPropertiesDistance = invalid);
            Assert.Throws<ArgumentOutOfRangeException>(() => settings.SelectionCyclingDistance = invalid);
        }

        [Fact]
        public void QuadrantSettings_InvalidName_Throws()
        {
            var settings = new GlobalSettings();

            Assert.Throws<ArgumentException>(() => settings.QuickPropertiesQuadrant = "Center");
            Assert.Throws<ArgumentException>(() => settings.SelectionCyclingQuadrant = "Middle");
        }

        [Fact]
        public void DraftingTabSettings_RoundTripThroughCloneAndJson_AndInvalidJsonFallsBackToDefaults()
        {
            string path = Path.Combine(_folder, "settings.json");
            var settings = new GlobalSettings
            {
                DynamicPrompt = false,
                QuickPropertiesQuadrant = "Bottom-Left",
                QuickPropertiesDistance = 120,
                SelectionCyclingQuadrant = "Top-Left",
                SelectionCyclingDistance = 0,
                SelectionCyclingStatic = true,
                SelectionCyclingTitleBar = false,
            };

            GlobalSettings copy = settings.Clone();
            Assert.False(copy.DynamicPrompt);
            Assert.Equal("Bottom-Left", copy.QuickPropertiesQuadrant);
            Assert.Equal(120, copy.QuickPropertiesDistance);
            Assert.Equal("Top-Left", copy.SelectionCyclingQuadrant);
            Assert.Equal(0, copy.SelectionCyclingDistance);
            Assert.True(copy.SelectionCyclingStatic);
            Assert.False(copy.SelectionCyclingTitleBar);

            settings.Save(path);
            GlobalSettings loaded = GlobalSettings.Load(path);
            Assert.False(loaded.DynamicPrompt);
            Assert.Equal("Bottom-Left", loaded.QuickPropertiesQuadrant);
            Assert.Equal(120, loaded.QuickPropertiesDistance);
            Assert.Equal("Top-Left", loaded.SelectionCyclingQuadrant);
            Assert.Equal(0, loaded.SelectionCyclingDistance);
            Assert.True(loaded.SelectionCyclingStatic);
            Assert.False(loaded.SelectionCyclingTitleBar);

            string badPath = Path.Combine(_folder, "bad.json");
            File.WriteAllText(
                badPath,
                "{\"canvas\":{\"dynamicPrompt\":\"nope\"},\"panels\":{\"quickPropertiesQuadrant\":\"Center\",\"quickPropertiesDistance\":500,\"selectionCyclingQuadrant\":\"Bogus\",\"selectionCyclingDistance\":-5,\"selectionCyclingStatic\":\"x\",\"selectionCyclingTitleBar\":\"y\"}}",
                new UTF8Encoding(false)
            );
            GlobalSettings fallback = GlobalSettings.Load(badPath);
            Assert.True(fallback.DynamicPrompt);
            Assert.Equal("Top-Right", fallback.QuickPropertiesQuadrant);
            Assert.Equal(50, fallback.QuickPropertiesDistance);
            Assert.Equal("Top-Right", fallback.SelectionCyclingQuadrant);
            Assert.Equal(25, fallback.SelectionCyclingDistance);
            Assert.False(fallback.SelectionCyclingStatic);
            Assert.True(fallback.SelectionCyclingTitleBar);
        }
    }
}
