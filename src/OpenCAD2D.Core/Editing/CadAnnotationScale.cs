using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The annotation scale of model space (CANNOSCALE) set as AutoCAD 2021 sets it: the scale named, and with ANNOAUTOSCALE on
    /// each annotative object of model space shown at it as OBJECTSCALE shows it, the layers it takes by the size of the variable.
    /// </summary>
    public static class CadAnnotationScale
    {
        /// <summary>
        /// Sets CANNOSCALE and, where <paramref name="autoScale"/> is above nought, gives the annotative objects of model space the
        /// scale: with 1 those on layers that are on, thawed and not locked, with 2 those on layers that are on and thawed (locked
        /// ones too), with 3 those on layers that are not locked (off and frozen ones too), and with 4 all of them. An object
        /// that cannot be shown at the scale (a kind the presenter lays out at one scale only) is left, and one shown at it already.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The name of a scale of the drawing's list.</param>
        /// <param name="autoScale">The value of ANNOAUTOSCALE.</param>
        /// <returns>How many objects were given the scale.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the name is null.</exception>
        public static int Set(DxfDatabase database, string name, int autoScale)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            database.Cannoscale = name;

            if (autoScale <= 0)
            {
                return 0;
            }

            DxfAnnotationScale scale = CadCommands.ScaleNamed(database, name);

            if (scale == null)
            {
                return 0;
            }

            int given = 0;
            var entities = new List<DxfEntity>();

            foreach (DxfEntity entity in database.ModelSpace)
            {
                entities.Add(entity);
            }

            foreach (DxfEntity entity in entities)
            {
                if (entity.IsErased || entity.Annotative != DxfAnnotativeStates.True || entity.HasContext(scale))
                {
                    continue;
                }

                if (!LayerTaken(database, entity.Layer, autoScale))
                {
                    continue;
                }

                try
                {
                    CadCommands.AddScaleTo(database, entity, scale);
                    given++;
                }
                catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException)
                {
                    // An object that cannot be shown at the scale keeps the scales it has.
                }
            }

            return given;
        }

        /// <summary>
        /// Gives a drawing that has no list of scales (ACAD_SCALELIST) the default list, as AutoCAD 2021 does when it makes a
        /// drawing or reads a file that has none: the 17 metric scales 1:1 to 100:1, or, where the drawing's MEASUREMENT is 0 or
        /// missing, 1:1 and the 16 imperial ones, in AutoCAD's order; a header with no MEASUREMENT and a metric INSUNITS takes
        /// the metric list (<see cref="CadCommands.DefaultScales"/>). A drawing that has a list is left as it is, whatever it
        /// holds, and so is one older than R2007 (AC1021), which has no place for it: its annotation scale stays 1:1.
        /// </summary>
        /// <param name="database">The drawing, one just made or read.</param>
        internal static void EnsureList(DxfDatabase database)
        {
            // A drawing older than R2007 has no place for the list.
            if (!database.File.Supports(1021))
            {
                return;
            }

            DxfObjectContextCollection list;

            try
            {
                list = database.ObjectContextManager?.GetContextCollection("ACDB_ANNOTATIONSCALES");
            }
            catch (Exception)
            {
                // A list that cannot be read is left alone.
                return;
            }

            if (list == null || list.OfType<DxfAnnotationScale>().Any())
            {
                return;
            }

            try
            {
                foreach (CadScaleListRow scale in CadCommands.DefaultScales(database))
                {
                    list.AddContext(
                        new DxfAnnotationScale
                        {
                            Name = scale.Name,
                            PaperUnits = scale.PaperUnits,
                            DrawingUnits = scale.DrawingUnits,
                        }
                    );
                }
            }
            catch (InvalidOperationException)
            {
                // A drawing of R2007 or later that lost its OBJECTS section (a file cut short, recovered) has no place for the list.
            }
        }

        /// <summary>Whether the drawing holds any annotation scales in its scale list.</summary>
        internal static bool HasScales(DxfDatabase database)
        {
            if (database == null)
            {
                return false;
            }

            try
            {
                return DxfObjectContextCollection.Scales(database).Count > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// The name of the scale in the drawing's list whose paper-to-drawing ratio matches <paramref name="customScale"/>
        /// within a billionth, or null where none matches.
        /// </summary>
        internal static string MatchScaleName(DxfDatabase database, double customScale)
        {
            if (database == null || !(customScale > 0.0) || double.IsInfinity(customScale))
            {
                return null;
            }

            try
            {
                foreach (DxfAnnotationScale scale in DxfObjectContextCollection.Scales(database))
                {
                    if (Math.Abs(scale.Scale - customScale) <= 1E-9 * customScale)
                    {
                        return scale.Name;
                    }
                }
            }
            catch (Exception)
            {
                // A drawing whose scale list cannot be read has no matching scale.
            }

            return null;
        }

        private static bool LayerTaken(DxfDatabase database, string layer, int autoScale)
        {
            if (string.IsNullOrEmpty(layer) || !database.LayerTable.Has(layer))
            {
                return true;
            }

            DxfLayerTableRecord record = database.LayerTable[layer];

            bool hidden = record.IsOff || record.IsFrozen;

            // As AutoCAD 2021's console gave them: 1 takes layers on, thawed and unlocked; 2 those on and thawed, locked or not;
            // 3 those unlocked, off or frozen or not; 4 and above all.
            switch (autoScale)
            {
                case 1:
                    return !hidden && !record.IsLocked;
                case 2:
                    return !hidden;
                case 3:
                    return !record.IsLocked;
                default:
                    return autoScale >= 4;
            }
        }
    }
}
