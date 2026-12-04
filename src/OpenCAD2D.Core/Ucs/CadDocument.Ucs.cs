using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>The user coordinate systems of the drawing.</summary>
    public sealed partial class CadDocument
    {
        /// <summary>The name of the step and of the setting the records of a change of the user coordinate systems carry.</summary>
        internal const string UcsProperty = "UCS";

        /// <summary>The name of the step and of the setting the records of a change of the UCS icon (UCSICON) carry.</summary>
        internal const string UcsIconProperty = "UCSICON";

        /// <summary>The setting the records of -XREF Unload and -PDFUNDERLAY Unload/Reload carry: the reference or PDF underlay unloaded or loaded again, put back by U and REDO with the drawing left to its state.</summary>
        internal const string XrefUnloadProperty = "XREFUNLOAD";

        /// <summary>The name of the step and of the setting the records of a change of the viewport configurations carry (-VPORTS): the tiles and the saved configurations, kept in memory and written into the drawing at a save.</summary>
        internal const string VportsProperty = "VPORTS";

        private CadUcsManager _ucs;

        /// <summary>
        /// Gets the user coordinate systems of the drawing, read from it when first asked for, as <see cref="CadUcsManager"/>
        /// says: the current one of each space, the earlier ones and the named ones. A change to them is a step of undo, as in
        /// AutoCAD 2021, and is written into the drawing when it is saved.
        /// </summary>
        public CadUcsManager Ucs => _ucs ?? (_ucs = new CadUcsManager(this));

        /// <summary>
        /// Puts the systems back, or forward, as the records of a step say, where the step changed the drawing as well: the
        /// drawing read again for it does not hold them, as it holds the setting of a viewport (the steps of settings alone are
        /// put back by <see cref="MoveSettings"/>); so are the settings kept in memory, which no reading of the drawing brings
        /// back: UCSICON, -XREF Unload and -PDFUNDERLAY Unload/Reload (through <see cref="XrefUnloadProperty"/>), the viewport
        /// configurations, PDFFRAME (alone or by FRAME) and PDFOSNAP, where an undo group or a reset takes them with a step that
        /// changed the drawing. The old values from the last record back, or the new ones from the first on.
        /// </summary>
        private void MoveUcs(IReadOnlyList<CadEditRecord> records, bool undo)
        {
            for (int k = 0; k < records.Count; k++)
            {
                CadEditRecord record = records[undo ? records.Count - 1 - k : k];

                if (
                    record.Replay != null
                    && (
                        record.Property == UcsProperty
                        || record.Property == UcsIconProperty
                        || record.Property == XrefUnloadProperty
                        || record.Property == VportsProperty
                        || record.Property == PdfFrameProperty
                        || record.Property == PdfOsnapProperty
                    )
                )
                {
                    record.Replay(this, !undo);
                }
            }
        }
    }
}
