using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>The user's answer to the "Command Line - Close Window" confirmation box (UI-07).</summary>
    public enum CommandLineCloseChoice
    {
        /// <summary>Do not close the command line (No, Escape, or title close button); keep the setting unchanged.</summary>
        Cancel,

        /// <summary>Hide the command line and keep asking next time.</summary>
        Hide,

        /// <summary>Hide the command line and turn <see cref="GlobalSettings.AskBeforeHidingCommandLine"/> off.</summary>
        HideAndDontAsk,
    }

    /// <summary>
    /// Batch 4 of acad.pgp's commands that are the window's own: QUIT (and EXIT), COMMANDLINE and COMMANDLINEHIDE, HIDEPALETTES
    /// and SHOWPALETTES (Ctrl+Shift+H), and -OSNAP, each in the words of AutoCAD 2021.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// Asks whether clicking the command line's close cross hides the command line (UI-07); set by the workspace to
        /// <see cref="CommandLineCloseWindow.Ask"/>, or replaced by a test without showing a window.
        /// </summary>
        public Func<CommandLineCloseChoice> ConfirmHideCommandLine { get; set; }

        /// <summary>
        /// Handles a click on the command line's close cross (UI-07): asks through <see cref="ConfirmHideCommandLine"/>
        /// while <see cref="GlobalSettings.AskBeforeHidingCommandLine"/> is on, saves the setting when "Do not show this
        /// message again" is ticked with Yes, and hides the command line without cancelling any running command.
        /// </summary>
        public void CloseCommandLineFromButton()
        {
            if (!IsCommandLineShown)
            {
                return;
            }

            if (_settings.AskBeforeHidingCommandLine)
            {
                CommandLineCloseChoice choice =
                    ConfirmHideCommandLine != null ? ConfirmHideCommandLine() : CommandLineCloseChoice.Hide;

                if (choice == CommandLineCloseChoice.Cancel)
                {
                    return;
                }

                if (choice == CommandLineCloseChoice.HideAndDontAsk)
                {
                    ChangeSettings(
                        s => s.AskBeforeHidingCommandLine = false,
                        // not translated: the reason a log of the settings gives
                        "the command line close confirmation was suppressed"
                    );
                }
            }

            IsCommandLineShown = false;
        }

        // Which of Properties, the Drawings list and the command line were shown when HIDEPALETTES hid them; null while none is hidden by it.
        private bool[] _palettesHiddenFrom;

        /// <summary>
        /// Raised by QUIT or EXIT typed: the window closes once the command has ended, and so asks, as it does when closed by its
        /// x, about the drawings with changes not saved (<see cref="ConfirmExit"/>).
        /// </summary>
        public event EventHandler QuitRequested;

        /// <summary>Gets whether HIDEPALETTES has hidden Properties, the Drawings list, the command line and the palettes, and SHOWPALETTES has not yet shown them again.</summary>
        public bool ArePalettesHidden => _palettesHiddenFrom != null;

        private void AddBatchFourBWindowCommands(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("QUIT", c => RunWindow(Quit)));
            registry.Add(new CadCommand("COMMANDLINE", c => RunWindow(() => IsCommandLineShown = true)));
            registry.Add(new CadCommand("COMMANDLINEHIDE", c => RunWindow(() => IsCommandLineShown = false)));
            registry.Add(new CadCommand("HIDEPALETTES", c => RunWindow(HidePalettes)));
            registry.Add(new CadCommand("SHOWPALETTES", c => RunWindow(ShowPalettes)));
        }

        private static IEnumerable<CadPrompt> RunWindow(Action action)
        {
            action();
            return Array.Empty<CadPrompt>();
        }

        /// <summary>
        /// Runs a command of the window that needs no drawing, typed or as an alias, with none open: QUIT and EXIT, COMMANDLINE
        /// and CLI, COMMANDLINEHIDE, HIDEPALETTES and POFF, SHOWPALETTES and PON, MCPCONFIG, ALIASEDIT, CHECKUPDATES and HELP.
        /// </summary>
        private bool RunWindowCommandWithoutDocument(string word)
        {
            switch (WithoutCommandPrefixes(word))
            {
                case "QUIT":
                case "EXIT":
                    Quit();
                    return true;
                case "COMMANDLINE":
                case "CLI":
                    IsCommandLineShown = true;
                    return true;
                case "COMMANDLINEHIDE":
                    IsCommandLineShown = false;
                    return true;
                case "HIDEPALETTES":
                case "POFF":
                    HidePalettes();
                    return true;
                case "SHOWPALETTES":
                case "PON":
                    ShowPalettes();
                    return true;
                case "CLEANSCREENON":
                    CleanScreenOn();
                    return true;
                case "CLEANSCREENOFF":
                    CleanScreenOff();
                    return true;
                case McpConfigName:
                    CopyMcpConfig();
                    return true;
                case "ALIASEDIT":
                    RequestSettings("Shortcuts"); // not translated: the name of a page of Options
                    return true;
                case "CHECKUPDATES":
                    OpenCheckForUpdates();
                    return true;
                case "ABOUT":
                    OpenAbout();
                    return true;
                case "HELP":
                    HelpWithoutDocument();
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>QUIT: the window asked to close; with no window listening, it says so.</summary>
        private void Quit()
        {
            if (QuitRequested == null)
            {
                Say(CadTexts.Get("ui.main.quit-is-done-by-the-window"));
            }
            else
            {
                QuitRequested(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// HIDEPALETTES: Properties, the Drawings list, the command line and the palettes, floating or docked, hidden, each
        /// remembered as it was; the ribbon stays. A second HIDEPALETTES hides what was opened since, and keeps it too for
        /// SHOWPALETTES.
        /// </summary>
        private void HidePalettes()
        {
            bool[] was = _palettesHiddenFrom ?? new bool[3];
            _palettesHiddenFrom = new[]
            {
                was[0] || IsPropertiesPanelShown,
                was[1] || IsFileListShown,
                was[2] || IsCommandLineShown,
            };
            IsPropertiesPanelShown = false;
            IsFileListShown = false;
            IsCommandLineShown = false;
            SetLayerManagerHidden(_isLayerManagerShown);
            Raise(nameof(ArePalettesHidden));
        }

        /// <summary>SHOWPALETTES: what HIDEPALETTES hid shown again, and what was opened since left open.</summary>
        private void ShowPalettes()
        {
            bool[] was = _palettesHiddenFrom;

            if (was == null)
            {
                return;
            }

            _palettesHiddenFrom = null;
            IsPropertiesPanelShown = was[0] || IsPropertiesPanelShown;
            IsFileListShown = was[1] || IsFileListShown;
            IsCommandLineShown = was[2] || IsCommandLineShown;
            SetLayerManagerHidden(false);
            Raise(nameof(ArePalettesHidden));
        }
    }
}
