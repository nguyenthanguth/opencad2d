using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>The review of C71: VPORTS a tool runs nested in its own command asks its prompts in a layout and no dialog.</summary>
    public sealed class ReviewC71NestedVportsTests
    {
        private static IEnumerable<CadPrompt> Hold()
        {
            while (true)
            {
                yield return CadPrompt.ForWaiting("Holding:");
            }
        }

        [Fact]
        public void VportsNestedInAToolsCommandAsksItsPromptsAndNoDialog()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "a.dxf");
            var session = new CadCommandSession(document);
            Assert.True(document.ShowSpace(document.Spaces.First(s => !s.IsModel), "LAYOUT").Succeeded);
            var asked = new List<string>();
            session.UiRequested += (sender, e) =>
            {
                asked.Add(e.Name);
                e.Handled = true;
            };
            var holder = new CadCommand("HOLDER", c => Hold());
            session.Begin(holder);

            Assert.True(session.BeginNested(holder, session.Registry.Find("VPORTS")));

            Assert.DoesNotContain("VPORTS", asked);
            Assert.StartsWith("Specify corner of viewport", session.PromptText);
        }
    }
}
