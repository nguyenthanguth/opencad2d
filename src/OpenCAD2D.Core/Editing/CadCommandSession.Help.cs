namespace OpenCAD2D
{
    /// <summary>
    /// HELP, 'HELP and F1: the window is asked to open the guide at the page of the command running, as AutoCAD 2021's context
    /// help does, and the command goes on.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        /// <summary>
        /// The address of the page of the guide on the command running: the command a transparent HELP interrupted, or the one F1
        /// was pressed in; the index of the guide when none runs or the guide has no page on it.
        /// </summary>
        internal string HelpAddress()
        {
            CadCommand command = Current != null && Current.Name == "HELP" ? Interrupted : Current;
            return CadHelp.AddressFor(command?.Name);
        }

        /// <summary>
        /// Asks the window to open the guide at the page of the command running, or at its index where none runs or the guide has
        /// no page on it, as F1 does. The command is not ended and its prompt is not changed, at a prompt for text too.
        /// </summary>
        /// <returns>Whether the window opened it; false where there is no window to ask, which HELP answers by writing the address.</returns>
        internal bool ShowHelp() => Request("HELP", Document, HelpAddress());
    }
}
