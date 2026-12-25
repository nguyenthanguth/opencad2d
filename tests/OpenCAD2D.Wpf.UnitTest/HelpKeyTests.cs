using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// HELP and F1 in the window: the guide is opened by the window's opener (a test sets its own, so no browser starts and no
    /// window shows) at the page of the command running, and the command goes on.
    /// </summary>
    public sealed class HelpKeyTests
    {
        private const string Guide = "https://nguyenthanguth.github.io/opencad2d/guides/presenter/";

        private static MainViewModel Opened(List<string> opened)
        {
            var model = new MainViewModel { OpenGuide = opened.Add };
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "help.dxf"));
            return model;
        }

        [Fact]
        public void F1WhileLineRuns_OpensThePageOfLine_AndLineKeepsItsPrompt()
        {
            var opened = new List<string>();
            MainViewModel model = Opened(opened);
            model.Execute("LINE");
            model.Session.Feed("10,10");
            string prompt = model.Prompt;
            Assert.Equal("Specify next point or [Undo]:", prompt);

            Assert.True(model.RunKey("F1"));

            Assert.Equal(new[] { Guide + "editing.html#the-commands" }, opened);
            Assert.True(model.IsCommandRunning);
            Assert.Equal("LINE", model.Session.Current.Name);
            Assert.Equal(prompt, model.Prompt);
            Assert.Empty(model.Document.ModelSpace.Block.OfType<DxfLine>());
        }

        [Fact]
        public void F1WhereACommandHasItsOwnHeading_OpensThatHeading()
        {
            var opened = new List<string>();
            MainViewModel model = Opened(opened);
            model.Execute("MATCHPROP");

            Assert.True(model.RunKey("F1"));

            Assert.Equal(new[] { Guide + "editing.html#matchprop" }, opened);
            Assert.True(model.IsCommandRunning);
        }

        [Fact]
        public void F1AtTheCommandPrompt_OpensTheListOfCommands_AsNoCommandRun_AndEnterDoesNotRepeatIt()
        {
            var opened = new List<string>();
            MainViewModel model = Opened(opened);
            model.Execute("ZOOM");
            model.Execute("E");
            int written = model.History.Count;

            Assert.True(model.RunKey("F1"));

            Assert.Equal(new[] { Guide + "editing.html#the-commands" }, opened);
            Assert.False(model.IsCommandRunning);
            Assert.Equal(written, model.History.Count);

            // Enter alone runs the last command typed, which is still ZOOM, not HELP.
            model.Execute(string.Empty);
            Assert.Equal(new[] { Guide + "editing.html#the-commands" }, opened);
            Assert.Equal("ZOOM", model.Session.Current.Name);
            model.Escape();
        }

        [Fact]
        public void F1WithNoDrawingOpen_OpensTheListOfCommands()
        {
            var opened = new List<string>();
            var model = new MainViewModel { OpenGuide = opened.Add };

            Assert.True(model.RunKey("F1"));

            Assert.Equal(new[] { Guide + "editing.html#the-commands" }, opened);
        }

        [Fact]
        public void HelpTypedTransparentlyAtAPrompt_OpensThePageOfTheCommand_AndGivesTheCommandBack()
        {
            var opened = new List<string>();
            MainViewModel model = Opened(opened);
            model.Execute("CIRCLE");

            model.Execute("'HELP");

            Assert.Equal(new[] { Guide + "editing.html#the-commands" }, opened);
            Assert.Equal("CIRCLE", model.Session.Current.Name);
            Assert.Equal("Resuming CIRCLE command.", model.History.Last());
        }

        [Fact]
        public void HelpWithNoOpener_WritesTheAddress()
        {
            MainViewModel model = Opened(new List<string>());
            model.OpenGuide = null;

            model.Execute("HELP");

            Assert.Equal("The guide is at " + Guide + "editing.html#the-commands.", model.History.Last());
        }

        [Fact]
        public void TheKeyF1_IsWrittenAsTheShortcutsWriteIt()
        {
            Assert.Equal("F1", CadWorkspace.Gesture(Key.F1, ModifierKeys.None));
        }

        [Fact]
        public void ASettingsFileThatListsItsDefaultKeysWithoutF1_GetsF1ForHelp()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = GlobalSettings.Load(
                    folder.WriteText(
                        "settings.json",
                        "{ \"shortcuts\": { \"keys\": { \"F3\": \"OSNAP\" }, \"knownDefaultKeys\": [\"F3\"] } }"
                    )
                );

                Assert.Equal("HELP", settings.Keys["F1"]);
                Assert.Equal("OSNAP", settings.Keys["F3"]);
            }
        }

        [Fact]
        public void AnF1TheUserBoundToAnotherCommand_IsKept_AndHelpGetsNoSecondKey()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = GlobalSettings.Load(
                    folder.WriteText(
                        "settings.json",
                        "{ \"shortcuts\": { \"keys\": { \"F1\": \"MOVE\" }, \"knownDefaultKeys\": [\"F3\"] } }"
                    )
                );

                Assert.Equal("MOVE", settings.Keys["F1"]);
                Assert.DoesNotContain(settings.Keys, p => p.Value == "HELP");
            }
        }
    }
}
