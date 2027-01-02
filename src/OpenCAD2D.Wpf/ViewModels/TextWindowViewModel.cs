using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The text window of TEXTSCR and F2, as AutoCAD 2021 shows its own: every line the command line has written, the oldest
    /// first, in one resizable box of read-only text that follows the command line while it is open, and a way to copy the text
    /// selected, or every line where nothing is selected.
    /// </summary>
    public sealed class TextWindowViewModel : ObservableObject
    {
        internal TextWindowViewModel(ObservableCollection<string> lines) => Lines = lines;

        /// <summary>
        /// Gets or sets how the text reaches the clipboard: the Windows clipboard until set; a test sets its own. It throws a
        /// COMException where another program holds the clipboard, and <see cref="CopyToClipboard"/> tries again.
        /// </summary>
        internal System.Action<string> WriteClipboardText { get; set; } = CadWindowsClipboard.SetText;

        /// <summary>Gets or sets where the user is told a copy was given up: the command line, whose history this window shows; null for nowhere.</summary>
        internal System.Action<string> Tell { get; set; }

        /// <summary>
        /// Puts text on the clipboard through <see cref="WriteClipboardText"/>, trying again while another program holds it, and
        /// where it stays held tells the user through <see cref="Tell"/>: the Copy button never raises an error.
        /// </summary>
        /// <param name="text">The text to copy.</param>
        /// <returns>Whether the text was copied.</returns>
        internal bool CopyToClipboard(string text) => CadWindowsClipboard.Write(WriteClipboardText, text, Tell);

        /// <summary>Occurs when AutoLISP's <c>graphscr</c> asks for the text window to be put away; the window that shows it closes itself.</summary>
        public event System.EventHandler CloseRequested;

        /// <summary>Asks the window that shows this one to close, as <c>(graphscr)</c> does; nothing happens where none is shown.</summary>
        public void RequestClose() => CloseRequested?.Invoke(this, System.EventArgs.Empty);

        /// <summary>Gets the lines of the command line's history, the oldest first.</summary>
        public ObservableCollection<string> Lines { get; }

        /// <summary>Gets the title of the window.</summary>
        public string Title => CadTexts.Get("ui.text-window.title.text-window");

        /// <summary>Gets the text a copy puts on the clipboard: the pieces given, one to a row, or every line where none is given.</summary>
        /// <param name="chosen">The text selected in the box, as one piece; none or null for all of it.</param>
        /// <returns>The pieces joined by line breaks.</returns>
        public string TextToCopy(IEnumerable<string> chosen)
        {
            List<string> picked = chosen?.ToList();
            return string.Join("\r\n", picked != null && picked.Count > 0 ? picked : CadShownLines.Of(Lines).ToList());
        }
    }
}
