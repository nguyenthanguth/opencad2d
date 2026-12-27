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
    /// <c>Continuous</c> as its own (group 6) and not ByLayer. A file with no HEADER section at all reads the same but for
    /// CELTYPE, which is ByLayer. A header that says MEASUREMENT 1 and leaves the dimension variables out reads the same
    /// imperial ones (measured in AutoCAD 2021's console on a blank drawing with each).
    /// </summary>
    /// <remarks>
    /// The library reads MEASUREMENT and the dimension variables a header leaves out as AutoCAD does; they are written into the
    /// header of a file read all the same, so that the drawing saved says them to a program that reads them otherwise, as ezdxf
    /// takes a file without MEASUREMENT for a metric one. Each variable the header already has is left as it is. A drawing older
    /// than R2000 (R12, R13, R14) is given the dimension variables its version has and the current dimension style, and no
    /// MEASUREMENT or CELTYPE: an R12 file of LINEs alone reads DIMTXT 0.18.
    /// </remarks>
    internal static class CadHeaderDefaults
    {
        // The dimension variables of AutoCAD's imperial drawing written into a header that leaves them out: the group code, the
        // value, and the version the variable came with (1009 for R12, 1015 for R2000).
        private static readonly (string Name, int Code, string Value, int Since)[] Dimensions =
        {
            ("$DIMASZ", 40, "0.18", 1009),
            ("$DIMEXO", 40, "0.0625", 1009),
            ("$DIMDLI", 40, "0.38", 1009),
            ("$DIMEXE", 40, "0.18", 1009),
            ("$DIMTXT", 40, "0.18", 1009),
            ("$DIMCEN", 40, "0.09", 1009),
            ("$DIMALTF", 40, "25.4", 1009),
            ("$DIMGAP", 40, "0.09", 1009),
            ("$DIMTIH", 70, "1", 1009),
            ("$DIMTOH", 70, "1", 1009),
            ("$DIMTAD", 70, "0", 1009),
            ("$DIMZIN", 70, "0", 1009),
            ("$DIMALTD", 70, "2", 1009),
            ("$DIMTOFL", 70, "0", 1009),
            ("$DIMDEC", 70, "4", 1015),
            ("$DIMTDEC", 70, "4", 1015),
            ("$DIMALTTD", 70, "2", 1015),
            ("$DIMDSEP", 70, "46", 1015),
            ("$DIMTOLJ", 70, "1", 1015),
            ("$DIMTZIN", 70, "0", 1015),
        };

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
        /// <param name="headerless">Whether the file had no HEADER section at all, whose CELTYPE AutoCAD 2021 reads ByLayer.</param>
        internal static void Apply(DxfDatabase database, bool headerless = false)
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
                database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "0"));
                LeftOut.Add(database, null);
            }

            // Only the variables the file's version has are written.
            foreach ((string name, int code, string value, int since) in Dimensions)
            {
                if (database.File.Supports(since) && database.GetHeader(name) == null)
                {
                    database.SetHeader(name, new DxfTypedValue(code, value));
                }
            }

            if (database.GetHeader("$DIMSTYLE") == null && database.DimStyleTable.Has("Standard"))
            {
                database.SetHeader("$DIMSTYLE", new DxfTypedValue(2, "Standard"));
            }

            if (!later)
            {
                return;
            }

            if (headerless)
            {
                ByLayerWhereHeaderless(database);
            }
            else if (database.GetHeader("$CELTYPE") == null && database.LinetypeTable.Has("Continuous"))
            {
                database.SetHeader("$CELTYPE", new DxfTypedValue(6, "Continuous"));
            }
        }

        /// <summary>
        /// Writes CELTYPE ByLayer, as AutoCAD 2021 reads a file with no HEADER section: written even so, since a header that
        /// leaves it out reads Continuous.
        /// </summary>
        /// <param name="database">The drawing read from such a file, with the header it has been given.</param>
        internal static void ByLayerWhereHeaderless(DxfDatabase database)
        {
            if (database.File.HasHeader && database.File.Supports(1015))
            {
                database.SetHeader("$CELTYPE", new DxfTypedValue(6, "ByLayer"));
            }
        }
    }
}
