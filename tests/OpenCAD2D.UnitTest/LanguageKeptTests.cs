using System;
using System.IO;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A text of the command line that a request holds in a property is still translated when it is shown long after it
    /// was made: where it came from is kept with the string.
    /// </summary>
    public class LanguageKeptTests
    {
        // Far more texts than the small table of the newest holds.
        private static void Churn()
        {
            for (int i = 0; i < 5000; i++)
            {
                CadTexts.Format("cmd.common.unknown-command", i);
            }
        }

        private static void Kept(string text)
        {
            Assert.False(string.IsNullOrEmpty(text));
            Churn();
            Assert.True(CadTexts.HasSource(text), text);
        }

        [Fact]
        public void TheErrorOfAnAttachRequestKeepsItsKey()
        {
            var request = new CadAttachRequest(Blank(), CadAttachKind.Xref)
            {
                FileName = Path.Combine(
                    Path.GetTempPath(),
                    "opencad2d-no-such-" + Guid.NewGuid().ToString("N") + ".dwg"
                ),
            };

            Kept(request.Error);
        }

        [Fact]
        public void TheMessageOfTheLayerTranslatorKeepsItsKey()
        {
            var request = new CadLayerTranslatorRequest(Blank());
            request.Load(
                Path.Combine(Path.GetTempPath(), "opencad2d-no-such-" + Guid.NewGuid().ToString("N") + ".dws")
            );

            Kept(request.Message);
        }

        [Fact]
        public void TheMessageOfConfigureStandardsKeepsItsKey()
        {
            var request = new CadStandardsConfigureRequest(Blank());
            request.Add(new[] { "plan.txt" });

            Kept(request.Message);
        }

        [Fact]
        public void TheTitleOfDrawingPropertiesKeepsItsKey()
        {
            var request = new CadDrawingPropertiesRequest(Blank());

            Kept(request.WindowTitle);
        }
    }
}
