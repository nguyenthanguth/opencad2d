using System;
using System.Collections.Generic;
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
        /// Gets or sets what a system variable holds as text for the live command session attached to the drawing (set when a
        /// <see cref="CadCommandSession"/> is created, and by the window and MCP hosts), which a save evaluates fields with where
        /// the caller gives none (a save from a command gives its own session's): a DIESEL <c>$(getvar,cdate)</c> or
        /// <c>$(getvar,expert)</c>, which the DXF header does not hold, is worked out again at save as AutoCAD does. A variable
        /// neither this nor the header holds (USERS1 to USERS5) cannot be worked out, and its field keeps the words it showed.
        /// Null when no session is attached; open and save then fall back to a fresh default-registry lookup, while a direct
        /// <see cref="UpdateFields"/> call with no lookup reads only the header and built-in names.
        /// </summary>
        internal Func<string, string> FieldVariable { get; set; }

        /// <summary>
        /// Evaluates the fields of the drawing for a reason, as FIELDEVAL allows: the fields of a drawing just opened (open), about
        /// to be saved (save), regenerated (regen) or plotted (plot). A field that cannot be evaluated keeps what it showed.
        /// </summary>
        /// <param name="reason">One of the bits of FIELDEVAL: 1 open, 2 save, 4 plot, 8 eTransmit, 16 regen.</param>
        /// <param name="variable">What a system variable holds as text, for the command line's session; null uses <see cref="FieldVariable"/> (and when that is also null, reads only the header and built-in names, so a DIESEL call reading a missing variable keeps the words it showed).</param>
        /// <param name="undo">Optional list that receives callbacks to revert only the texts/fields actually changed by this call.</param>
        /// <returns>How many texts changed.</returns>
        internal int UpdateFields(int reason, Func<string, string> variable = null, IList<Action> undo = null)
        {
            try
            {
                return CadFields.UpdateAll(this, reason, variable ?? FieldVariable, undo);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Err("CadDocument: the fields were not updated.", exception);
                return 0;
            }
        }
    }
}
