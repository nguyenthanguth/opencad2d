namespace OpenCAD2D
{
    /// <summary>The clocks of the drawing TIME shows (<see cref="CadDocumentTimes"/>).</summary>
    public sealed partial class CadDocument
    {
        private CadDocumentTimes _times;

        /// <summary>Gets the clocks of the drawing (TIME, TDINDWG, TDUSRTIMER), started when the drawing was opened.</summary>
        internal CadDocumentTimes Times => _times ?? (_times = new CadDocumentTimes(this));
    }
}
