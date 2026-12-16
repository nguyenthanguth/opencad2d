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
            return scale == null ? 0 : ApplyAutoScale(database, scale, autoScale);
        }

        /// <summary>
        /// Adds <paramref name="scale"/> to eligible annotative objects of model space according to
        /// <paramref name="autoScale"/> (1..4), returning how many objects were given the scale.
        /// </summary>
        internal static int ApplyAutoScale(DxfDatabase database, DxfAnnotationScale scale, int autoScale)
        {
            if (database == null || scale == null || autoScale <= 0)
            {
                return 0;
            }

            int given = 0;
            var entities = new List<DxfEntity>();
            var blocks = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in database.ModelSpace)
            {
                entities.Add(entity);
            }

            foreach (DxfEntity entity in entities)
            {
                if (entity.IsErased || !IsAnnotative(entity, blocks) || entity.HasContext(scale))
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
        /// Whether <paramref name="entity"/> is annotative, as <see cref="DxfDBObject.Annotative"/> says. An INSERT is annotative as
        /// its block is, so the question is put once to the first INSERT of each block and kept in <paramref name="blocks"/> (by the
        /// block's name, which a drawing holds once whatever its case), where each INSERT asking alone costs the block's extended data
        /// read, and the dynamic block's after it, on a block that is not annotative itself.
        /// </summary>
        private static bool IsAnnotative(DxfEntity entity, Dictionary<string, bool> blocks)
        {
            if (!(entity is DxfBlockReference insert))
            {
                return entity.Annotative == DxfAnnotativeStates.True;
            }

            string name = insert.Name ?? string.Empty;

            if (!blocks.TryGetValue(name, out bool annotative))
            {
                annotative = insert.Annotative == DxfAnnotativeStates.True;
                blocks.Add(name, annotative);
            }

            return annotative;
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

        /// <summary>The extension-dictionary entry AutoCAD 2021 stores a layout viewport's annotation scale under.</summary>
        internal const string ViewportAnnotationScaleKey = "ASDK_XREC_ANNOTATION_SCALE_INFO";

        /// <summary>
        /// Reads the explicit annotation scale stored on <paramref name="viewport"/> in its extension dictionary
        /// (<c>ASDK_XREC_ANNOTATION_SCALE_INFO</c> XRECORD group 340 pointing to a <c>SCALE</c> object in
        /// <c>ACAD_SCALELIST</c>), or null when absent or unresolved.
        /// </summary>
        internal static DxfAnnotationScale ViewportAnnotationScale(DxfDatabase database, DxfViewport viewport)
        {
            if (database == null || viewport == null || viewport.Item?.File == null)
            {
                return null;
            }

            try
            {
                if (viewport.Item.File.ExtensionDictionaryOf(viewport.Item) == null)
                {
                    return null;
                }

                DxfDBDictionary extension = viewport.ExtensionDictionary;

                if (extension == null || !extension.Contains(ViewportAnnotationScaleKey))
                {
                    return null;
                }

                if (!(extension.GetAt(ViewportAnnotationScaleKey) is DxfXrecord record))
                {
                    return null;
                }

                string scaleHandle = null;

                foreach (DxfTypedValue group in record.Data)
                {
                    if (group.TypeCode == 340)
                    {
                        scaleHandle = group.Value?.Trim();
                        break;
                    }
                }

                if (string.IsNullOrEmpty(scaleHandle))
                {
                    return null;
                }

                foreach (DxfAnnotationScale scale in DxfObjectContextCollection.Scales(database))
                {
                    if (string.Equals(scale.Handle, scaleHandle, StringComparison.OrdinalIgnoreCase))
                    {
                        return scale;
                    }
                }
            }
            catch (Exception)
            {
                // A malformed extension dictionary or scale list falls back to custom scale matching.
            }

            return null;
        }

        /// <summary>
        /// The annotation scale name of <paramref name="viewport"/>: its explicit <c>ASDK_XREC_ANNOTATION_SCALE_INFO</c>
        /// scale when present, else the scale in <c>ACAD_SCALELIST</c> matching <see cref="DxfViewport.CustomScale"/>,
        /// or null when neither resolves.
        /// </summary>
        internal static string ViewportScaleName(DxfDatabase database, DxfViewport viewport) =>
            ViewportAnnotationScale(database, viewport)?.Name
            ?? (viewport != null ? MatchScaleName(database, viewport.CustomScale) : null);

        /// <summary>
        /// Writes <paramref name="scale"/> into <paramref name="viewport"/>'s extension dictionary under
        /// <c>ASDK_XREC_ANNOTATION_SCALE_INFO</c> (groups <c>90 = 1</c> and <c>340 = scale.Handle</c>), without altering
        /// <see cref="DxfViewport.CustomScale"/>, matching AutoCAD 2021.
        /// </summary>
        internal static bool SetViewportAnnotationScale(
            DxfDatabase database,
            DxfViewport viewport,
            DxfAnnotationScale scale
        )
        {
            if (database == null || viewport == null || scale == null || viewport.Number == 1)
            {
                return false;
            }

            if (string.IsNullOrEmpty(scale.Handle) || !database.File.Supports(1021))
            {
                return false;
            }

            DxfDBDictionary extension = viewport.ExtensionDictionary;

            if (extension == null)
            {
                viewport.CreateExtensionDictionary();
                extension = viewport.ExtensionDictionary;
            }

            if (extension == null)
            {
                return false;
            }

            DxfTypedValue[] data = { new DxfTypedValue(90, "1"), new DxfTypedValue(340, scale.Handle) };

            if (
                extension.Contains(ViewportAnnotationScaleKey)
                && extension.GetAt(ViewportAnnotationScaleKey) is DxfXrecord existing
            )
            {
                existing.Data = data;
            }
            else
            {
                extension.SetAt(ViewportAnnotationScaleKey, new DxfXrecord { Data = data });
            }

            return true;
        }

        /// <summary>
        /// The current <c>CANNOSCALE</c> name for <paramref name="document"/>: Model Space's <c>Cannoscale</c> on the Model
        /// tab, the active viewport's annotation scale when in <c>MSPACE</c> of a layout viewport, or <c>"1:1"</c> in Paper
        /// Space, matching AutoCAD 2021.
        /// </summary>
        internal static string CurrentScaleName(CadDocument document)
        {
            if (document == null)
            {
                return "1:1";
            }

            if (document.CurrentSpace == null || document.CurrentSpace.IsModel)
            {
                return document.Database.Cannoscale;
            }

            if (document.ActiveViewport is DxfViewport viewport)
            {
                return ViewportScaleName(document.Database, viewport) ?? document.Database.Cannoscale;
            }

            return "1:1";
        }

        /// <summary>
        /// The numeric ratio (<c>PaperUnits / DrawingUnits</c>, AutoCAD's <c>CANNOSCALEVALUE</c>) of the named annotation
        /// scale in <paramref name="database"/>, or <c>1.0</c> when unresolved.
        /// </summary>
        internal static double ScaleValueOf(DxfDatabase database, string name)
        {
            if (database == null || string.IsNullOrEmpty(name))
            {
                return 1.0;
            }

            try
            {
                DxfAnnotationScale scale = CadCommands.ScaleNamed(database, name);

                if (scale != null && scale.Scale > 0.0 && !double.IsInfinity(scale.Scale) && !double.IsNaN(scale.Scale))
                {
                    return scale.Scale;
                }
            }
            catch (Exception)
            {
                // Fall back to 1.0 when the drawing has no readable scale list.
            }

            return 1.0;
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
