using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Table records of one drawing brought into another by name, as a commit of the Python <c>Drawing</c> and of a remote
    /// client adds the styles, linetypes and blocks it made in a small drawing of its own.
    /// </summary>
    public static class CadTableRecords
    {
        /// <summary>
        /// Copies the named text styles, linetypes, blocks (each with its objects) and dimension styles of another drawing into a
        /// drawing, in that order, so that a dimension style points at the text style and the blocks the drawing then has: the
        /// way the library merges the tables of a drawing it inserts, but only the records named, so that the defaults a small
        /// drawing is made with (<c>ISO-25</c>) are not added to a drawing that lacks them. Each name is of a record the source
        /// has and the drawing has not. Writes no record of the edit: the caller's <see cref="CadEditScope"/> does.
        /// </summary>
        /// <param name="database">The drawing the records go into.</param>
        /// <param name="source">The drawing they are copied from.</param>
        /// <param name="textStyles">The names of the text styles.</param>
        /// <param name="linetypes">The names of the linetypes.</param>
        /// <param name="blocks">The names of the blocks.</param>
        /// <param name="dimensionStyles">The names of the dimension styles.</param>
        /// <exception cref="ArgumentNullException">Thrown when a drawing or a list is null.</exception>
        /// <exception cref="ArgumentException">Thrown when a name is of a record the source has not, or of one the drawing has.</exception>
        public static void Add(
            DxfDatabase database,
            DxfDatabase source,
            IReadOnlyList<string> textStyles,
            IReadOnlyList<string> linetypes,
            IReadOnlyList<string> blocks,
            IReadOnlyList<string> dimensionStyles
        )
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            Check(database.TextStyleTable, source.TextStyleTable, textStyles, "text style", nameof(textStyles)); // not translated: the name of an edit
            Check(database.LinetypeTable, source.LinetypeTable, linetypes, "linetype", nameof(linetypes));
            Check(database.BlockTable, source.BlockTable, blocks, "block", nameof(blocks));
            Check(
                database.DimStyleTable,
                source.DimStyleTable,
                dimensionStyles,
                "dimension style", // not translated: the name of an edit
                nameof(dimensionStyles)
            );
            database.File.CopyTableRecords(source.File, "STYLE", textStyles.ToList());
            database.File.CopyTableRecords(source.File, "LTYPE", linetypes.ToList());
            CadRemoteServer.CarryBlocks(database, source, blocks.Select(n => source.BlockTable[n]).ToList());
            database.File.CopyTableRecords(source.File, "DIMSTYLE", dimensionStyles.ToList());
        }

        /// <summary>
        /// Gives the copy of a multileader or a table in <paramref name="fragment"/> the name of its style from
        /// <paramref name="source"/>, copying the style definition into <paramref name="fragment"/> so that reading
        /// <c>MLeaderStyle</c> or <c>TableStyleName</c> from the packed copy returns the same style name as the original.
        /// </summary>
        /// <param name="source">The drawing the original entity lives in.</param>
        /// <param name="original">The original entity in <paramref name="source"/>.</param>
        /// <param name="copy">The cloned entity in <paramref name="fragment"/>.</param>
        /// <param name="fragment">The small drawing holding the packed copy.</param>
        /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
        public static void NameStyle(DxfDatabase source, DxfEntity original, DxfEntity copy, DxfDatabase fragment)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (original == null)
            {
                throw new ArgumentNullException(nameof(original));
            }

            if (copy == null)
            {
                throw new ArgumentNullException(nameof(copy));
            }

            if (fragment == null)
            {
                throw new ArgumentNullException(nameof(fragment));
            }

            try
            {
                if (original is DxfMLeader leader && copy is DxfMLeader leaderCopy && leader.MLeaderStyle != null)
                {
                    string name = leader.MLeaderStyle;
                    DxfMLeaderStyle real = CadMLeaderStyleEditor.Find(source, name);

                    if (real != null && CadMLeaderStyleEditor.Find(fragment, name) == null)
                    {
                        CarryMLeaderStyle(fragment, real, name);
                    }

                    leaderCopy.MLeaderStyle = name;
                }
                else if (original is DxfTable table && copy is DxfTable tableCopy && table.TableStyleName != null)
                {
                    string name = table.TableStyleName;
                    DxfTableStyle real = CadTableStyleEditor.Find(source, name);

                    if (real != null && CadTableStyleEditor.Find(fragment, name) == null)
                    {
                        CadTableStyleEditor.WriteNew(fragment, name, CadTableStyleSettings.Of(real));
                    }

                    tableCopy.TableStyle = CadTableStyleEditor.Find(fragment, name);
                }
            }
            catch (Exception ex)
                when (ex is ArgumentException || ex is InvalidOperationException || ex is KeyNotFoundException)
            {
                GeometryHelperLog.Debug("CadTableRecords: the style of " + original + " was not named: " + ex.Message);
            }
        }

        private static void CarryMLeaderStyle(DxfDatabase fragment, DxfMLeaderStyle real, string name)
        {
            CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(real);
            DxfBlockTableRecord arrow = real.ArrowSymbol;
            settings.Arrowhead = CadArrowheads.ClosedFilled;

            if (!fragment.TextStyleTable.Has(settings.TextStyle ?? string.Empty))
            {
                settings.TextStyle = "Standard";
            }

            if (!string.IsNullOrEmpty(settings.BlockName) && !fragment.BlockTable.Has(settings.BlockName))
            {
                settings.BlockName = string.Empty;
            }

            DxfMLeaderStyle style = CadMLeaderStyleEditor.WriteNew(fragment, name, settings);

            if (arrow != null && fragment.BlockTable.Has(arrow.Name))
            {
                style.ArrowSymbol = fragment.BlockTable[arrow.Name];
            }
        }

        /// <summary>
        /// Checks whether a layer look can be added or written to <paramref name="document"/>, returning null when valid or the
        /// refusal message otherwise. Matches the checks applied by the remote server before entering <see cref="CadDocument.ApplyEdit"/>.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="add">True when adding a new layer; false when modifying an existing one.</param>
        /// <param name="name">The layer name.</param>
        /// <param name="color">The layer colour (ACI 1-255 or true colour).</param>
        /// <param name="linetype">The layer linetype name.</param>
        /// <param name="lineWeight">The layer lineweight.</param>
        /// <param name="isFrozen">Whether the layer is to be frozen.</param>
        /// <param name="linetypesAdded">Linetype names being added in the same commit; null for none.</param>
        /// <returns>Null when valid; otherwise the refusal message.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> or <paramref name="color"/> is null.</exception>
        public static string CheckLayer(
            CadDocument document,
            bool add,
            string name,
            DxfColor color,
            string linetype,
            DxfLineWeight lineWeight,
            bool isFrozen,
            IEnumerable<string> linetypesAdded = null
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (color == null)
            {
                throw new ArgumentNullException(nameof(color));
            }

            string trimmedName = name?.Trim();
            DxfLayerTableRecord existing = null;

            if (add)
            {
                if (!CadLayerEditor.IsLayerName(trimmedName))
                {
                    return CadTexts.Format("cmd.common.invalid-layer-name-named", trimmedName);
                }

                if (document.Database.LayerTable.Has(trimmedName))
                {
                    return CadTexts.Format("cmd.table-records.layer-already-exists", trimmedName);
                }
            }
            else
            {
                if (string.IsNullOrEmpty(trimmedName) || !document.Database.LayerTable.Has(trimmedName))
                {
                    return CadTexts.Format("cmd.table-records.the-drawing-has-no-layer", document.Title, trimmedName);
                }

                existing = document.Database.LayerTable[trimmedName];

                if (
                    isFrozen
                    && !existing.IsFrozen
                    && string.Equals(existing.Name, document.Database.Clayer, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return CadTexts.Format("cmd.table-records.cannot-freeze-layer-it-is-the", existing.Name);
                }
            }

            string wantedLinetype = (linetype ?? "Continuous").Trim();

            if (
                wantedLinetype.Length == 0
                || string.Equals(wantedLinetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(wantedLinetype, "ByBlock", StringComparison.OrdinalIgnoreCase)
            )
            {
                return CadTexts.Get("cmd.table-records.a-layers-linetype-is-one-of");
            }

            bool addedLinetype =
                linetypesAdded != null
                && linetypesAdded.Any(n => string.Equals(n, wantedLinetype, StringComparison.OrdinalIgnoreCase));

            // A layer keeps the linetype it has, a reference's too.
            if (
                !addedLinetype
                && !CadLinetypes.CanBeGiven(document.Database, wantedLinetype)
                && !string.Equals(existing?.LinetypeName, wantedLinetype, StringComparison.OrdinalIgnoreCase)
            )
            {
                return CadTexts.Format("cmd.table-records.the-linetype-is-not-in-the", wantedLinetype, document.Title);
            }

            if (color.IsByColor)
            {
                if (!document.Database.File.TakesTrueColours)
                {
                    return CadTexts.Get("cmd.table-records.a-drawing-older-than-autocad-2004");
                }
            }
            else if (!color.IsByAci || color.ColorIndex < 1 || color.ColorIndex > 255)
            {
                return CadTexts.Get("cmd.table-records.a-layers-colour-is-1-to");
            }

            if (
                (existing == null || lineWeight != existing.LineWeight)
                && (
                    lineWeight == DxfLineWeight.ByLayer
                    || lineWeight == DxfLineWeight.ByBlock
                    || lineWeight == DxfLineWeight.ByDIPs
                    || !Enum.IsDefined(typeof(DxfLineWeight), lineWeight)
                )
            )
            {
                return CadTexts.Get("cmd.table-records.a-layers-lineweight-is-default-or");
            }

            return null;
        }

        /// <summary>
        /// Writes a new or existing layer's look inside an open <see cref="CadEditScope"/>, canonicalising the linetype name
        /// from the drawing's linetype table and marking external-reference layer overrides (<c>VISRETAIN</c>) when modifying.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="scope">The edit scope.</param>
        /// <param name="add">True to add a new layer; false to modify an existing one.</param>
        /// <param name="name">The layer name.</param>
        /// <param name="color">The layer colour.</param>
        /// <param name="linetype">The layer linetype name.</param>
        /// <param name="lineWeight">The layer lineweight.</param>
        /// <param name="isOn">Whether the layer is on.</param>
        /// <param name="isFrozen">Whether the layer is frozen.</param>
        /// <param name="isLocked">Whether the layer is locked.</param>
        /// <param name="isPlottable">Whether the layer is plottable.</param>
        /// <param name="description">The layer description.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/>, <paramref name="scope"/> or <paramref name="color"/> is null.</exception>
        public static void WriteLayer(
            CadDocument document,
            CadEditScope scope,
            bool add,
            string name,
            DxfColor color,
            string linetype,
            DxfLineWeight lineWeight,
            bool isOn,
            bool isFrozen,
            bool isLocked,
            bool isPlottable,
            string description
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (scope == null)
            {
                throw new ArgumentNullException(nameof(scope));
            }

            if (color == null)
            {
                throw new ArgumentNullException(nameof(color));
            }

            string trimmedName = (name ?? string.Empty).Trim();
            string cleanDescription = description ?? string.Empty;

            if (add)
            {
                var layer = new DxfLayerTableRecord { Name = trimmedName };
                WriteLayerLook(
                    document.Database,
                    layer,
                    color,
                    linetype,
                    lineWeight,
                    isOn,
                    isFrozen,
                    isLocked,
                    isPlottable,
                    markOverrides: false
                );
                document.Database.LayerTable.Add(layer);
                layer.Description = cleanDescription;
                scope.Record(
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, trimmedName) // not translated: the name of an edit, read by programs
                    {
                        AddsLayer = true,
                    }
                );
                return;
            }

            DxfLayerTableRecord existing = document.Database.LayerTable[trimmedName];
            WriteLayerLook(
                document.Database,
                existing,
                color,
                linetype,
                lineWeight,
                isOn,
                isFrozen,
                isLocked,
                isPlottable,
                markOverrides: true
            );

            if (!string.Equals(existing.Description ?? string.Empty, cleanDescription, StringComparison.Ordinal))
            {
                existing.Description = cleanDescription;
                CadXrefLayers.Mark(existing, CadXrefLayers.Description);
            }
        }

        private static void WriteLayerLook(
            DxfDatabase database,
            DxfLayerTableRecord layer,
            DxfColor nextColor,
            string linetype,
            DxfLineWeight nextWeight,
            bool isOn,
            bool nextFrozen,
            bool nextLocked,
            bool nextPlottable,
            bool markOverrides
        )
        {
            if (!markOverrides || layer.Color.ToString() != nextColor.ToString())
            {
                layer.Color = nextColor;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Color);
                }
            }

            string rawLinetype = (linetype ?? "Continuous").Trim();
            string nextLinetype = database.LinetypeTable.Has(rawLinetype)
                ? database.LinetypeTable[rawLinetype].Name
                : rawLinetype;

            if (!markOverrides || !string.Equals(layer.LinetypeName, nextLinetype, StringComparison.OrdinalIgnoreCase))
            {
                layer.LinetypeName = nextLinetype;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Linetype);
                }
            }

            if (!markOverrides || layer.LineWeight != nextWeight)
            {
                layer.LineWeight = nextWeight;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.LineWeight);
                }
            }

            bool nextOff = !isOn;

            if (!markOverrides || layer.IsOff != nextOff)
            {
                layer.IsOff = nextOff;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Off);
                }
            }

            if (!markOverrides || layer.IsFrozen != nextFrozen)
            {
                layer.IsFrozen = nextFrozen;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Frozen);
                }
            }

            if (!markOverrides || layer.IsLocked != nextLocked)
            {
                layer.IsLocked = nextLocked;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Locked);
                }
            }

            if (!markOverrides || layer.IsPlottable != nextPlottable)
            {
                layer.IsPlottable = nextPlottable;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Plot);
                }
            }
        }

        private static void Check(
            DxfSymbolTable have,
            DxfSymbolTable sent,
            IReadOnlyList<string> names,
            string word,
            string paramName
        )
        {
            if (names == null)
            {
                throw new ArgumentNullException(paramName);
            }

            foreach (string name in names)
            {
                if (string.IsNullOrEmpty(name) || !sent.Has(name))
                {
                    throw new ArgumentException("The source has no " + word + " " + name + ".", paramName);
                }

                if (sent is DxfBlockTable blockTable && blockTable[name].IsLayout)
                {
                    throw new ArgumentException("A layout block cannot be copied: " + name + ".", paramName);
                }

                if (have.Has(name))
                {
                    throw new ArgumentException("The drawing has the " + word + " " + name + " already.", paramName);
                }
            }
        }
    }
}
