using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What SELECTSIMILAR matches, as AutoCAD 2021 does through SELECTSIMILARMODE: objects of the same kind as one picked and,
    /// by the bits set, of the same colour, layer, linetype, linetype scale, lineweight, plot style, object style (the text,
    /// dimension, multileader or table style) or name (the block of an insert, the pattern of a hatch). The default, 130, is
    /// the layer and the name; 0 matches the kind alone. Colours are compared as the objects hold them, so an object BYLAYER
    /// is not the same as one of the layer's own colour, as AutoCAD compares them.
    /// </summary>
    internal static class CadSelectSimilar
    {
        /// <summary>The colour of the object.</summary>
        internal const int Color = 1;

        /// <summary>The layer of the object.</summary>
        internal const int Layer = 2;

        /// <summary>The linetype of the object.</summary>
        internal const int Linetype = 4;

        /// <summary>The linetype scale of the object.</summary>
        internal const int LinetypeScale = 8;

        /// <summary>The lineweight of the object.</summary>
        internal const int Lineweight = 16;

        /// <summary>The plot style of the object (ByLayer, ByBlock or named entry on STB drawings; ByColor on CTB drawings).</summary>
        internal const int PlotStyle = 32;

        /// <summary>The style of a text, dimension, multileader, table or multiline.</summary>
        internal const int ObjectStyle = 64;

        /// <summary>The name of a block of an insert, or the pattern of a hatch.</summary>
        internal const int Name = 128;

        /// <summary>The value of SELECTSIMILARMODE a new drawing starts with: Layer and Name.</summary>
        internal const int Default = Layer | Name;

        /// <summary>The most SELECTSIMILARMODE can be: every bit set.</summary>
        internal const int All = Color | Layer | Linetype | LinetypeScale | Lineweight | PlotStyle | ObjectStyle | Name;

        /// <summary>The settings, in the order the dialog lists them, each with its bit.</summary>
        internal static readonly KeyValuePair<string, int>[] Settings =
        {
            new KeyValuePair<string, int>(CadTexts.Get("prop.properties.color-2"), Color),
            new KeyValuePair<string, int>(CadTexts.Get("prop.properties.layer"), Layer),
            new KeyValuePair<string, int>(CadTexts.Get("prop.properties.linetype"), Linetype),
            new KeyValuePair<string, int>(CadTexts.Get("prop.properties.linetype-scale"), LinetypeScale),
            new KeyValuePair<string, int>(CadTexts.Get("prop.properties.lineweight"), Lineweight),
            new KeyValuePair<string, int>(CadTexts.Get("prop.properties.plot-style"), PlotStyle),
            new KeyValuePair<string, int>(CadTexts.Get("ui.select-similar-settings.object-style"), ObjectStyle),
            new KeyValuePair<string, int>(CadTexts.Get("prop.properties.name"), Name),
        };

        /// <summary>
        /// Finds the objects of a space like any of the seeds, by the bits of a mode: those of the same kind that match what the
        /// bits name. Objects on a layer that is off or frozen, hidden, or the paper's own viewport are left out, as a pick
        /// leaves them out. The result is in the order of the space.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="space">The space searched.</param>
        /// <param name="seeds">The handles of the objects picked.</param>
        /// <param name="mode">The bits of SELECTSIMILARMODE.</param>
        /// <returns>The handles of the objects found, the seeds that can be picked among them.</returns>
        internal static List<string> Find(CadDocument document, CadSpace space, IEnumerable<string> seeds, int mode)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);

            foreach (string handle in seeds)
            {
                DxfEntity seed = document.FindEntity(handle);

                if (seed != null)
                {
                    keys.Add(KeyOf(seed, mode, document.Database));
                }
            }

            var found = new List<string>();

            if (keys.Count == 0)
            {
                return found;
            }

            ISet<string> hidden =
                space == document.ModelSpace ? CadViewportSnap.FrozenIn(document.ActiveViewport) : null;

            // Gathered once, and only where a reference on a layer off has to be asked about.
            HashSet<string> shown = null;
            DxfLayerTable layers = document.Database.LayerTable;

            foreach (DxfEntity entity in space.Block)
            {
                if (
                    !string.IsNullOrEmpty(entity.Handle)
                    && CanBePicked(document.Database, entity, hidden)
                    && keys.Contains(KeyOf(entity, mode, document.Database))
                    // One on a layer off is picked only where it shows something, as a click picks it.
                    && (
                        !(entity is DxfBlockReference && layers.Has(entity.Layer) && layers[entity.Layer].IsOff)
                        || (shown ?? (shown = document.ShownHandles(space))).Contains(entity.Handle)
                    )
                )
                {
                    found.Add(entity.Handle);
                }
            }

            return found;
        }

        /// <summary>Whether an object can be picked: visible, on a layer that is neither off nor frozen (globally or in the active viewport), and not the paper's own viewport.</summary>
        private static bool CanBePicked(DxfDatabase database, DxfEntity entity, ISet<string> hidden)
        {
            if (entity is DxfViewport viewport && viewport.Number == 1)
            {
                return false;
            }

            if (CadTextBorders.IsBorder(entity) || (hidden != null && hidden.Contains(entity.Layer ?? "0")))
            {
                return false;
            }

            return CadDocument.IsDrawn(database, entity, null);
        }

        /// <summary>
        /// The key two objects share when they are alike under a mode: the kind of the object and the value of each property the
        /// mode names, the linetype scale to nine places, names without regard to case.
        /// </summary>
        internal static string KeyOf(DxfEntity entity, int mode, DxfDatabase database = null)
        {
            var key = new StringBuilder(entity is DxfUnknownEntity unknown ? unknown.DxfName : entity.GetType().Name);

            if ((mode & Color) != 0)
            {
                DxfColor color = entity.Color;
                key.Append('\0')
                    .Append((int)color.ColorMethod)
                    .Append(':')
                    .Append(color.ColorIndex.ToString(CultureInfo.InvariantCulture))
                    .Append(':')
                    .Append(color.ColorValue.ToString(CultureInfo.InvariantCulture));
            }

            if ((mode & Layer) != 0)
            {
                key.Append('\0').Append((entity.Layer ?? string.Empty).ToUpperInvariant());
            }

            if ((mode & Linetype) != 0)
            {
                key.Append('\0').Append((entity.Linetype ?? string.Empty).ToUpperInvariant());
            }

            if ((mode & LinetypeScale) != 0)
            {
                key.Append('\0')
                    .Append(Math.Round(entity.LinetypeScale, 9).ToString("R", CultureInfo.InvariantCulture));
            }

            if ((mode & Lineweight) != 0)
            {
                key.Append('\0').Append((int)entity.LineWeight);
            }

            if ((mode & PlotStyle) != 0)
            {
                DxfDatabase db = database ?? entity.Item?.File?.Database;
                string plotStyle =
                    db == null || db.PlotStyleMode
                        ? "BYCOLOR"
                        : CadProperties.EntityPlotStyleText(db, entity).ToUpperInvariant();
                key.Append('\0').Append(plotStyle);
            }

            if ((mode & ObjectStyle) != 0)
            {
                key.Append('\0').Append(StyleOf(entity).ToUpperInvariant());
            }

            if ((mode & Name) != 0)
            {
                key.Append('\0').Append(NameOf(entity).ToUpperInvariant());
            }

            return key.ToString();
        }

        /// <summary>The style an object is drawn in: its text style, dimension style, multileader style, table style or multiline style; empty for an object with none.</summary>
        private static string StyleOf(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfDBText text:
                    return text.TextStyleName ?? string.Empty;
                case DxfMText mtext:
                    return mtext.TextStyleName ?? string.Empty;
                case DxfDimension dimension:
                    return dimension.DimensionStyleName ?? string.Empty;
                case DxfLeader leader:
                    return leader.DimensionStyleName ?? string.Empty;
                case DxfTolerance tolerance:
                    return tolerance.DimensionStyleName ?? string.Empty;
                case DxfMLeader multileader:
                    return multileader.MLeaderStyle ?? string.Empty;
                case DxfTable table:
                    return table.TableStyleName ?? string.Empty;
                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline):
                    return CadFilterEntities.Group(mline, "MLINE", 2) ?? string.Empty;
                default:
                    return string.Empty;
            }
        }

        /// <summary>The name an object carries: the block of an insert (a dynamic block's own name, not its anonymous one), the pattern of a hatch; empty for an object with none.</summary>
        private static string NameOf(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfBlockReference insert:
                    return CadDynamicBlocks.NameOf(insert) ?? string.Empty;
                case DxfHatch hatch:
                    return hatch.PatternName ?? string.Empty;
                default:
                    return string.Empty;
            }
        }
    }
}
