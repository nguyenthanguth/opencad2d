using System;
using GeometryHelper;

namespace OpenCAD2D
{
    public sealed partial class CadDocument
    {
        /// <summary>
        /// Gets whether the words of a field are drawn on a grey ground that is not plotted, as AutoCAD's FIELDDISPLAY 1 does;
        /// true until FIELDDISPLAY is set to 0.
        /// </summary>
        public bool FieldDisplay { get; internal set; } = true;

        /// <summary>
        /// Gets or sets what a system variable holds as text for the session that works on the drawing (the window's, or the one
        /// that saves it), which a save evaluates fields with where the caller gives none: a DIESEL <c>$(getvar,cdate)</c> or
        /// <c>$(getvar,users1)</c>, which the DXF header does not hold, is worked out again at save as AutoCAD does. Null where no
        /// session has been given: such a field then keeps the words it showed.
        /// </summary>
        internal Func<string, string> FieldVariable { get; set; }

        /// <summary>
        /// Evaluates the fields of the drawing for a reason, as FIELDEVAL allows: the fields of a drawing just opened (open), about
        /// to be saved (save), regenerated (regen) or plotted (plot). A field that cannot be evaluated keeps what it showed.
        /// </summary>
        /// <param name="reason">One of the bits of FIELDEVAL: 1 open, 2 save, 4 plot, 8 eTransmit, 16 regen.</param>
        /// <param name="variable">What a system variable holds as text, for the command line's session; null for <see cref="FieldVariable"/>, or where there is none (a DIESEL call that reads a variable the header lacks then keeps the words it showed).</param>
        /// <returns>How many texts changed.</returns>
        internal int UpdateFields(int reason, Func<string, string> variable = null)
        {
            try
            {
                return CadFields.UpdateAll(this, reason, variable ?? FieldVariable);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Err("CadDocument: the fields were not updated.", exception);
                return 0;
            }
        }
    }
}
