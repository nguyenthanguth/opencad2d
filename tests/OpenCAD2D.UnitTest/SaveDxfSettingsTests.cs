using System;
using System.IO;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A typed SAVE of a DXF asks the settings of the DXF, as AutoCAD 2021's (accoreconsole).</summary>
    public sealed class SaveDxfSettingsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-save-" + Guid.NewGuid().ToString("N"));

        public SaveDxfSettingsTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        [Fact]
        public void SaveAsksTheDecimalPlacesOfADxf_AndWritesWithThem()
        {
            CadCommandSession session = Session(Blank());
            string path = Path.Combine(_folder, "plan.dxf");
            Run(session, "LINE", P(0, 0), P(10.123456, 0), Enter, "SAVE", path);

            Assert.StartsWith("Enter decimal places of accuracy (0 to 16)", session.PromptText);
            Run(session, "3");

            Assert.False(session.IsRunning);
            Assert.Contains(
                "Warning:  You have specified a lower precision for the DXF file",
                string.Join("\n", session.History)
            );
            string text = File.ReadAllText(path);
            Assert.Contains("10.123", text);
            Assert.DoesNotContain("10.123456", text);
        }

        [Fact]
        public void SaveOfADwgAsksNoSettings()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "SAVE", Path.Combine(_folder, "plan.dwg"));

            Assert.False(session.IsRunning);
        }
    }
}
