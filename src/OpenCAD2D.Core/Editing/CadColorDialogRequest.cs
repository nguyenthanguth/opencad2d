namespace OpenCAD2D
{
    /// <summary>
    /// What <c>acad_colordlg</c> and <c>acad_truecolordlg</c> hand the window with the ACADCOLORDLG request: the colour the
    /// Select Color dialog opens on and whether it offers ByLayer and ByBlock. The window puts the index colour chosen in
    /// <see cref="CadUiRequestEventArgs.Answer"/> as a whole number from 0 to 256 (0 is ByBlock, 256 is ByLayer), or, where
    /// <see cref="OffersTrueColor"/>, a true colour as <c>420:</c> and its value, <c>420:16744448</c>; it leaves the answer
    /// null when the user gives up.
    /// </summary>
    public sealed class CadColorDialogRequest
    {
        /// <summary>What the answer for a true colour starts with.</summary>
        internal const string TrueColorAnswer = "420:";

        internal CadColorDialogRequest(
            int colorNumber,
            bool offersByLayerAndByBlock,
            bool offersTrueColor = false,
            int? trueColor = null
        )
        {
            ColorNumber = colorNumber;
            OffersByLayerAndByBlock = offersByLayerAndByBlock;
            OffersTrueColor = offersTrueColor;
            TrueColor = trueColor;
        }

        /// <summary>Gets the colour the dialog opens on, an index from 0 to 256 (0 is ByBlock, 256 is ByLayer).</summary>
        public int ColorNumber { get; }

        /// <summary>Gets whether ByLayer and ByBlock can be chosen; false where the routine passed nil as the flag.</summary>
        public bool OffersByLayerAndByBlock { get; }

        /// <summary>Gets whether a true colour can be the answer: true for <c>acad_truecolordlg</c>.</summary>
        public bool OffersTrueColor { get; }

        /// <summary>
        /// Gets the true colour the dialog opens on, red times 65536 plus green times 256 plus blue (16744448 is orange); null
        /// where it opens on <see cref="ColorNumber"/>.
        /// </summary>
        public int? TrueColor { get; }
    }
}
