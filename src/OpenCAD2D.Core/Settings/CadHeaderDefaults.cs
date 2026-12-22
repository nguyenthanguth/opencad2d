using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What a DXF the presenter opens is given for the header values it leaves out, as AutoCAD 2021 reads such a file: the
    /// values of its own imperial drawing, whatever else the header says. A file whose header holds nothing but the version,
    /// the code page, the handle seed, the units and the extents reads MEASUREMENT 0, the dimension style Standard current
    /// with arrowheads and text 0.18 high, four decimal places, a decimal point and the text on the line (DIMASZ 0.18,
    /// DIMTXT 0.18, DIMDEC 4, DIMTAD 0), and CELTYPE <c>Continuous</c>, so that a line drawn on it carries the linetype
    /// <c>Continuous</c> as its own (group 6) and not ByLayer. A header that says MEASUREMENT 1 and leaves the dimension
    /// variables out reads the same imperial ones (measured in AutoCAD 2021's console on a blank drawing with each).
    /// </summary>
    /// <remarks>
    /// The library reads a header variable that is left out as the metric drawing of ezdxf has it, which its own drawings
    /// rely on (<see cref="CadTemplate"/> writes what differs), so the values are written into the header of a file read: each
    /// variable it already has is left as it is, and only a value that differs from the library's is written (DIMDEC is 4 in
    /// both for a file of R12). A drawing older than R2000 (R12, R13, R14) is given the dimension variables its version has
    /// and the current dimension style too, and no MEASUREMENT or CELTYPE: an R12 file of LINEs alone reads DIMTXT 0.18.
    /// </remarks>
    internal static class CadHeaderDefaults
    {
        // The drawings whose MEASUREMENT the header left out and Apply wrote as 0: their list of scales follows INSUNITS (see
        // MeasurementWasLeftOut), which the 0 written in no longer says.
        private static readonly ConditionalWeakTable<DxfDatabase, object> LeftOut =
            new ConditionalWeakTable<DxfDatabase, object>();

        /// <summary>
        /// Gets whether <see cref="Apply"/> wrote the MEASUREMENT of a drawing because its header left it out (the 0 of AutoCAD's
        /// own imperial drawing), as against a 0 the file holds. Such a drawing keeps MEASUREMENT 0, and so the imperial hatch and
        /// linetype files, but takes the metric list of scales where its INSUNITS is a metric unit.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>Whether the MEASUREMENT in it is the one written in for the header's silence.</returns>
        internal static bool MeasurementWasLeftOut(DxfDatabase database) => LeftOut.TryGetValue(database, out _);

        /// <summary>
        /// Gets whether <paramref name="database"/> explicitly carries <c>$MEASUREMENT = 1</c> (metric) in its header,
        /// matching AutoCAD 2021 where an absent <c>$MEASUREMENT</c> reads as imperial (0) rather than GeometryHelper's
        /// fallback of 1.
        /// </summary>
        internal static bool IsMetricMeasurement(DxfDatabase database) =>
            database?.GetHeader("$MEASUREMENT") != null && database.Measurement == DxfMeasurementValue.Metric;

        /// <summary>
        /// The MEASUREMENT a drawing is drawn by: its header's. A drawing older than R2000 that leaves it out reads 0 (English), as
        /// AutoCAD 2021 reads it, so that CENTER loaded into one has dashes of 1.25 and not of 31.75; nothing is written into
        /// its header.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The measurement.</returns>
        internal static DxfMeasurementValue MeasurementOf(DxfDatabase database) =>
            database.GetHeader("$MEASUREMENT") == null && !database.File.Supports(1015)
                ? DxfMeasurementValue.English
                : database.Measurement;

        /// <summary>
        /// Writes into the header of a drawing read from a DXF the MEASUREMENT, the dimension variables, the current dimension
        /// style and the current linetype it leaves out, with the values of AutoCAD's own drawing; into one older than R2000
        /// the dimension variables and the current dimension style alone.
        /// </summary>
        /// <param name="database">The drawing just read.</param>
        internal static void Apply(DxfDatabase database)
        {
            // A file of R2000 or later without a HEADER section has nowhere to write them.
            if (!database.File.HasHeader)
            {
                return;
            }

            // In the order a file of R2000 or later is saved in: MEASUREMENT, then the variables.
            bool later = database.File.Supports(1015);

            if (later && database.GetHeader("$MEASUREMENT") == null)
            {
                database.Measurement = DxfMeasurementValue.English;
                LeftOut.Add(database, null);
            }

            // Only the variables the file's version has are written.
            database.TakeLeftOutDimensions(new DxfDimStyleTableRecord());

            if (database.GetHeader("$DIMSTYLE") == null && database.DimStyleTable.Has("Standard"))
            {
                database.Dimstyle = "Standard";
            }

            if (!later)
            {
                return;
            }

            if (database.GetHeader("$CELTYPE") == null && database.LinetypeTable.Has("Continuous"))
            {
                database.Celtype = "Continuous";
            }
        }
    }
}
