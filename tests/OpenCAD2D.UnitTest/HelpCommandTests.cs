using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// HELP, 'HELP and F1 as AutoCAD 2021's: the window is asked to open the guide, at the page of the command running where
    /// the guide has one and at the list of the commands where it has not, and the command running goes on.
    /// </summary>
    public sealed class HelpCommandTests
    {
        private const string Guide = "https://nguyenthanguth.github.io/opencad2d/guides/presenter/";

        /// <summary>Takes the requests for the guide, answering each as a window that opens the address does.</summary>
        private static List<string> Opened(CadCommandSession session, bool answer = true)
        {
            var opened = new List<string>();
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "HELP")
                {
                    opened.Add((string)e.Payload);
                    e.Handled = answer;
                }
            };
            return opened;
        }

        [Fact]
        public void Help_AsksTheWindowToOpenTheListOfTheGuide_AndEndsAtOnce()
        {
            CadCommandSession session = Session(Blank());
            List<string> opened = Opened(session);

            Run(session, "HELP");

            Assert.Equal(new[] { Guide + "editing.html#the-commands" }, opened);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Help_WithNoWindowToOpenIt_WritesTheAddressOfTheGuide()
        {
            CadCommandSession session = Session(Blank());
            List<string> opened = Opened(session, answer: false);

            Run(session, "HELP");

            Assert.Equal(new[] { Guide + "editing.html#the-commands" }, opened);
            Assert.Equal("The guide is at " + Guide + "editing.html#the-commands.", session.History.Last());
        }

        [Fact]
        public void HelpTypedAtLinesNextPoint_OpensThePageOfLine_AndLineGoesOn()
        {
            CadCommandSession session = Session(Blank());
            List<string> opened = Opened(session);
            Run(session, "LINE", P(0, 0));

            Run(session, "'HELP");

            string address = Assert.Single(opened);
            Assert.StartsWith(Guide, address, StringComparison.Ordinal);
            Assert.Equal(CadHelp.AddressFor("LINE"), address);
            Assert.Equal(CadHelp.Index, address);
            Assert.False(session.IsTransparent);
            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal("Resuming LINE command.", session.History.Last());
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
        }

        [Fact]
        public void ShowHelpDuringACommand_OpensItsPage_AndTheCommandKeepsItsPrompt()
        {
            CadCommandSession session = Session(Blank());
            List<string> opened = Opened(session);
            Run(session, "CIRCLE");
            string prompt = session.PromptText;

            Assert.True(session.ShowHelp());

            Assert.Equal(new[] { CadHelp.AddressFor("CIRCLE") }, opened);
            Assert.Equal("CIRCLE", session.Current.Name);
            Assert.Equal(prompt, session.PromptText);
        }

        [Fact]
        public void ShowHelpAtAPromptForText_StillOpensThePage()
        {
            CadCommandSession session = Session(Blank());
            List<string> opened = Opened(session);
            Run(session, "TEXT", P(0, 0), "2.5", "30");
            Assert.Equal(CadPromptKind.String, session.Prompt.Kind);

            Assert.True(session.ShowHelp());

            Assert.Equal(new[] { CadHelp.AddressFor("TEXT") }, opened);
            Assert.True(session.IsRunning);
        }

        [Fact]
        public void ACommandTheGuideHasNoPageFor_OpensTheListOfCommands()
        {
            Assert.Equal(Guide + "editing.html#the-commands", CadHelp.AddressFor("NOSUCHCOMMAND"));
            Assert.Equal(Guide + "editing.html#the-commands", CadHelp.AddressFor(null));
        }

        [Fact]
        public void ACommandNamedInAHeading_HasThePageAndAnchorOfThatHeading()
        {
            Assert.Equal(Guide + "plot.html#publish-and--publish", CadHelp.AddressFor("-PUBLISH"));
            Assert.Equal(Guide + "plot.html#publish-and--publish", CadHelp.AddressFor("PUBLISH"));
            Assert.Equal(Guide + "editing.html#matchprop", CadHelp.AddressFor("matchprop"));
        }

        [Fact]
        public void F1IsTheKeyOfHelp()
        {
            Assert.Equal("HELP", CadShortcuts.Default.Keys["F1"]);
            Assert.NotNull(CadCommandRegistry.CreateDefault().Find("HELP"));
        }
    }
}
