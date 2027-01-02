using System;
using System.Collections.Generic;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The properties the Quick Properties panel shows for each kind of object, keyed by the kind names of
    /// <see cref="CadProperties.KindOf"/>, in the order of AutoCAD 2021's CUIX quick-property lists. Unknown kinds and
    /// mixed selections ("All (n)") fall back to <see cref="General"/> (Color and Layer).
    /// </summary>
    internal static class QuickPropertyLists
    {
        /// <summary>The rows shown for an unknown kind or a mixed selection ("All (n)").</summary>
        internal static readonly IReadOnlyList<string> General = new[] { "Color", "Layer" };

        /// <summary>The Quick Properties key for a three-point angular dimension (<c>AcDb3PointAngularDimension</c>).</summary>
        internal const string Point3AngularDimension = "3 Point Angular Dimension"; // not translated: a name a row or a kind is found by

        private static readonly IReadOnlyList<string> DimensionLabels = new[]
        {
            "Associative",
            "Dim style", // not translated: a name a row or a kind is found by
            "Annotative",
            "Annotative scale", // not translated: a name a row or a kind is found by
            "Measurement",
            "Text override", // not translated: a name a row or a kind is found by
        };

        private static readonly IReadOnlyList<string> OldPolylineLabels = new[] { "Color", "Layer", "Closed" };

        private static readonly IReadOnlyList<string> BlockReferenceLabels = new[]
        {
            "Layer",
            "Name",
            "Rotation",
            "Annotative scale", // not translated: a name a row or a kind is found by
        };

        private static readonly IReadOnlyList<string> ImageOrUnderlayLabels = new[]
        {
            "Layer",
            "Name",
            "Rotation",
            "Width",
            "Height",
        };

        private static readonly Dictionary<string, IReadOnlyList<string>> ByKind = new Dictionary<
            string,
            IReadOnlyList<string>
        >(StringComparer.OrdinalIgnoreCase)
        {
            ["Line"] = new[] { "Color", "Layer", "Linetype", "Length" },
            ["Arc"] = new[] { "Color", "Layer", "Linetype", "Center X", "Center Y", "Radius" },
            ["Circle"] = new[]
            {
                "Color",
                "Layer",
                "Linetype",
                "Center X",
                "Center Y",
                "Radius",
                "Diameter",
                "Circumference",
                "Area",
            },
            ["Ellipse"] = new[] { "Color", "Layer", "Linetype", "Major radius", "Minor radius" }, // not translated: a name a row or a kind is found by
            ["Polyline"] = new[] { "Color", "Layer", "Linetype", "Global width", "Closed" }, // not translated: a name a row or a kind is found by
            ["2D Polyline"] = OldPolylineLabels,
            ["3D Polyline"] = OldPolylineLabels,
            ["Spline"] = new[]
            {
                "Color",
                "Layer",
                "Linetype",
                "Knot parameterization", // not translated: a name a row or a kind is found by
                "CV frame", // not translated: a name a row or a kind is found by
                "Method",
                "Closed",
            },
            ["Text"] = new[]
            {
                "Layer",
                "Contents",
                "Style",
                "Annotative",
                "Annotative scale", // not translated: a name a row or a kind is found by
                "Justify",
                "Paper text height", // not translated: a name a row or a kind is found by
                "Height",
                "Model text height", // not translated: a name a row or a kind is found by
                "Match orientation to layout", // not translated: a name a row or a kind is found by
                "Rotation",
            },
            ["MText"] = new[]
            {
                "Layer",
                "Contents",
                "Style",
                "Annotative",
                "Annotative scale", // not translated: a name a row or a kind is found by
                "Justify",
                "Text height", // not translated: a name a row or a kind is found by
                "Paper text height", // not translated: a name a row or a kind is found by
                "Model text height", // not translated: a name a row or a kind is found by
                "Match orientation to layout", // not translated: a name a row or a kind is found by
                "Rotation",
            },
            // AutoCAD's CUIX names the default value "Value"; our Properties palette emits it as "Contents".
            ["Attribute Definition"] = new[] { "Color", "Layer", "Tag", "Prompt", "Contents", "Style", "Height" }, // not translated: a name a row or a kind is found by
            ["Rotated Dimension"] = DimensionLabels, // not translated: a name a row or a kind is found by
            ["Aligned Dimension"] = DimensionLabels, // not translated: a name a row or a kind is found by
            ["Radial Dimension"] = DimensionLabels, // not translated: a name a row or a kind is found by
            ["Radial Dimension Large"] = DimensionLabels, // not translated: a name a row or a kind is found by
            ["Diametric Dimension"] = DimensionLabels, // not translated: a name a row or a kind is found by
            ["Arc Dimension"] = DimensionLabels, // not translated: a name a row or a kind is found by
            ["Ordinate Dimension"] = DimensionLabels, // not translated: a name a row or a kind is found by
            ["Angular Dimension"] = DimensionLabels, // not translated: a name a row or a kind is found by
            [Point3AngularDimension] = new[]
            {
                "Color",
                "Layer",
                "Associative",
                "Dim style", // not translated: a name a row or a kind is found by
                "Annotative",
                "Annotative scale", // not translated: a name a row or a kind is found by
                "Measurement",
                "Text override", // not translated: a name a row or a kind is found by
            },
            ["Dimension"] = DimensionLabels,
            ["Leader"] = new[]
            {
                "Associative",
                "Dim style", // not translated: a name a row or a kind is found by
                "Type",
                "Annotative",
                "Annotative scale", // not translated: a name a row or a kind is found by
                "Arrow",
                "Arrow size", // not translated: a name a row or a kind is found by
            },
            // AutoCAD's CUIX writes "Horizontal Landing"; our Properties palette emits "Horizontal landing".
            ["Multileader"] = new[]
            {
                "Multileader style", // not translated: a name a row or a kind is found by
                "Annotative",
                "Annotative scale", // not translated: a name a row or a kind is found by
                "Source block", // not translated: a name a row or a kind is found by
                "Contents",
                "Text style", // not translated: a name a row or a kind is found by
                "Landing gap", // not translated: a name a row or a kind is found by
                "Text frame", // not translated: a name a row or a kind is found by
                "Leader type", // not translated: a name a row or a kind is found by
                "Horizontal landing", // not translated: a name a row or a kind is found by
                "Landing distance", // not translated: a name a row or a kind is found by
            },
            ["Block Reference"] = BlockReferenceLabels, // not translated: a name a row or a kind is found by
            ["MInsert Block"] = BlockReferenceLabels, // not translated: a name a row or a kind is found by
            ["External Reference"] = new[] { "Color", "Layer", "Name", "Path", "Rotation" }, // not translated: a name a row or a kind is found by
            ["Hatch"] = new[]
            {
                "Color",
                "Layer",
                "Type",
                "Pattern name", // not translated: a name a row or a kind is found by
                "Gradient name", // not translated: a name a row or a kind is found by
                "Annotative",
                "Angle",
                "Scale",
                "Associative",
                "Color 1",
                "Color 2",
                "Gradient Angle", // not translated: a name a row or a kind is found by
                "Background color", // not translated: a name a row or a kind is found by
            },
            ["Table"] = new[] { "Layer", "Table style", "Direction", "Table width", "Table height" }, // not translated: a name a row or a kind is found by
            ["MLine"] = new[] { "Color", "Layer", "Mline style", "Mline justification" }, // not translated: a name a row or a kind is found by
            ["Viewport"] = new[]
            {
                "Layer",
                "Display locked", // not translated: a name a row or a kind is found by
                "Annotation scale", // not translated: a name a row or a kind is found by
                "Standard scale", // not translated: a name a row or a kind is found by
                "Custom scale", // not translated: a name a row or a kind is found by
                "Layer property overrides", // not translated: a name a row or a kind is found by
                "Visual style", // not translated: a name a row or a kind is found by
                "Shade plot", // not translated: a name a row or a kind is found by
            },
            ["Raster Image"] = ImageOrUnderlayLabels, // not translated: a name a row or a kind is found by
            ["PDF Underlay"] = ImageOrUnderlayLabels, // not translated: a name a row or a kind is found by
        };

        /// <summary>Gets the property labels for <paramref name="kind"/> in display order, or <see cref="General"/> when unknown.</summary>
        /// <param name="kind">A kind name as <see cref="CadProperties.KindOf"/> returns it, or null / "All".</param>
        /// <returns>The labels in AutoCAD's Quick Properties order.</returns>
        internal static IReadOnlyList<string> For(string kind) =>
            !string.IsNullOrEmpty(kind) && ByKind.TryGetValue(kind, out IReadOnlyList<string> list) ? list : General;

        /// <summary>Gets whether <paramref name="kind"/> has its own quick-property list (not the <see cref="General"/> fallback).</summary>
        /// <param name="kind">A kind name as <see cref="CadProperties.KindOf"/> returns it.</param>
        /// <returns>True when the kind has a dedicated list.</returns>
        internal static bool HasOwnList(string kind) => !string.IsNullOrEmpty(kind) && ByKind.ContainsKey(kind);

        /// <summary>Whether <paramref name="kind"/> appends its Custom (dynamic property) rows and Attributes group rows after its standard list.</summary>
        private static bool AppendsBlockExtras(string kind) =>
            string.Equals(kind, "Block Reference", StringComparison.OrdinalIgnoreCase)
            || string.Equals(kind, "MInsert Block", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Extracts the kind name from a selection combo label such as "Circle (1)" or "All (5)", stripping the trailing
        /// " (&lt;count&gt;)" when present.
        /// </summary>
        internal static string KindFromLabel(string selectedKind)
        {
            if (string.IsNullOrEmpty(selectedKind))
            {
                return null;
            }

            if (selectedKind.EndsWith(")", StringComparison.Ordinal))
            {
                int open = selectedKind.LastIndexOf(" (", StringComparison.Ordinal);

                if (open > 0 && open + 2 < selectedKind.Length - 1)
                {
                    bool digits = true;

                    for (int i = open + 2; i < selectedKind.Length - 1; i++)
                    {
                        if (selectedKind[i] < '0' || selectedKind[i] > '9')
                        {
                            digits = false;
                            break;
                        }
                    }

                    if (digits)
                    {
                        return selectedKind.Substring(0, open);
                    }
                }
            }

            return selectedKind;
        }

        /// <summary>
        /// Picks the rows from <paramref name="groups"/> for <paramref name="kind"/> in the order of <see cref="For"/>,
        /// skipping labels that the selected object does not have. For block references, appends every dynamic property
        /// row followed by every attribute row (in block order), matching AutoCAD 2021's CUIX order.
        /// </summary>
        internal static IReadOnlyList<PropertyRowViewModel> SelectRows(
            string kind,
            IReadOnlyList<PropertyGroupViewModel> groups
        )
        {
            if (groups == null || groups.Count == 0)
            {
                return Array.Empty<PropertyRowViewModel>();
            }

            bool withBlockExtras = AppendsBlockExtras(kind);
            var byLabel = new Dictionary<string, PropertyRowViewModel>(StringComparer.Ordinal);
            PropertyGroupViewModel attributes = null;
            PropertyGroupViewModel custom = null;

            foreach (PropertyGroupViewModel group in groups)
            {
                if (withBlockExtras && string.Equals(group.Title, "Attributes", StringComparison.Ordinal))
                {
                    attributes = group;
                    continue;
                }

                if (withBlockExtras && string.Equals(group.Title, CadProperties.CustomGroup, StringComparison.Ordinal))
                {
                    custom = group;
                    continue;
                }

                foreach (PropertyRowViewModel row in group.Rows)
                {
                    if (!byLabel.ContainsKey(row.Label))
                    {
                        byLabel[row.Label] = row;
                    }
                }
            }

            var result = new List<PropertyRowViewModel>();

            foreach (string label in For(kind))
            {
                if (byLabel.TryGetValue(label, out PropertyRowViewModel row))
                {
                    result.Add(row);
                }
            }

            if (custom != null)
            {
                result.AddRange(custom.Rows);
            }

            if (attributes != null)
            {
                result.AddRange(attributes.Rows);
            }

            return result;
        }
    }
}
