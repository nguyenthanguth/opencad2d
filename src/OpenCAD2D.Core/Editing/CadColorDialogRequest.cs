namespace OpenCAD2D
{
    /// <summary>
    /// What <c>acad_colordlg</c> hands the window with the ACADCOLORDLG request: the colour the Select Color dialog opens on
    /// and whether it offers ByLayer and ByBlock. The window puts the index colour chosen in
    /// <see cref="CadUiRequestEventArgs.Answer"/> as a whole number from 0 to 256 (0 is ByBlock, 256 is ByLayer), and leaves it
    /// null when the user gives up.
    /// </summary>
    public sealed class CadColorDialogRequest
    {
        internal CadColorDialogRequest(int colorNumber, bool offersByLayerAndByBlock)
        {
            ColorNumber = colorNumber;
            OffersByLayerAndByBlock = offersByLayerAndByBlock;
        }

        /// <summary>Gets the colour the dialog opens on, an index from 0 to 256 (0 is ByBlock, 256 is ByLayer).</summary>
        public int ColorNumber { get; }

        /// <summary>Gets whether ByLayer and ByBlock can be chosen; false where the routine passed nil as the flag.</summary>
        public bool OffersByLayerAndByBlock { get; }
    }
}
