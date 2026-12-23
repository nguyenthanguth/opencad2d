namespace OpenCAD2D
{
    public sealed partial class GlobalSettings
    {
        /// <summary>The least CLIPROMPTLINES: no line stands above the floating command line.</summary>
        internal const int CommandPromptLinesLeast = 0;

        /// <summary>The most CLIPROMPTLINES.</summary>
        internal const int CommandPromptLinesMost = 50;

        /// <summary>The most transparency of the floating command line at rest, in percent.</summary>
        internal const int CommandLineTransparencyMost = 80;

        private const int DefaultCommandPromptLines = 3;
        private const int DefaultCommandLineTransparency = 15;

        private int _commandPromptLines = DefaultCommandPromptLines;
        private int _commandLineTransparency = DefaultCommandLineTransparency;

        /// <summary>
        /// Gets or sets where the command line stands once it was dragged; null for one never moved, docked at the bottom.
        /// </summary>
        internal CadCommandLinePlace CommandLinePlace { get; set; }

        /// <summary>
        /// Gets or sets CLIPROMPTLINES: how many of the last lines stand above the floating command line, 0 to 50; 3 by
        /// default, as AutoCAD 2021.
        /// </summary>
        internal int CommandPromptLines
        {
            get => _commandPromptLines;
            set =>
                _commandPromptLines = (int)Range(
                    value,
                    CommandPromptLinesLeast,
                    CommandPromptLinesMost,
                    nameof(CommandPromptLines)
                );
        }

        /// <summary>Gets or sets how see-through the floating command line is at rest, 0 to 80 percent; 15 by default.</summary>
        internal int CommandLineTransparency
        {
            get => _commandLineTransparency;
            set =>
                _commandLineTransparency = (int)Range(
                    value,
                    0,
                    CommandLineTransparencyMost,
                    nameof(CommandLineTransparency)
                );
        }

        /// <summary>
        /// Writes the group of the command line: CLIPROMPTLINES and the transparency as any setting, the place only once the
        /// command line was dragged, so that two apps running do not overwrite each other's values.
        /// </summary>
        private void WriteCommandLine(JsonText w)
        {
            w.Open("commandLine");

            if (CommandLinePlace != null)
            {
                WriteCommandLinePlace(w);
            }

            w.Value("promptLines", _commandPromptLines);
            w.Value("transparency", _commandLineTransparency);
            w.Close();
        }

        private void WriteCommandLinePlace(JsonText w)
        {
            w.Value("dock", CommandLinePlace.Dock);
            w.Value("left", CommandLinePlace.Left);
            w.Value("bottom", CommandLinePlace.BottomGap);
            w.Value("width", CommandLinePlace.Width);
        }
    }
}
