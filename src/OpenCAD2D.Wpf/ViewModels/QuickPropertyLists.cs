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
        internal const string Point3AngularDimension = "3 Point Angular Dimension";

        private static readonly IReadOnlyList<string> DimensionLabels = new[]
        {
            "Associative",
            "Dim style",
            "Annotative",
            "Annotative scale",
            "Measurement",
            "Text override",
        };

        private static readonly IReadOnlyList<string> OldPolylineLabels = new[] { "Color", "Layer", "Closed" };

        private static readonly IReadOnlyList<string> BlockReferenceLabels = new[]
        {
            "Layer",
            "Name",
            "Rotation",
            "Annotative scale",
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
            ["Ellipse"] = new[] { "Color", "Layer", "Linetype", "Major radius", "Minor radius" },
            ["Polyline"] = new[] { "Color", "Layer", "Linetype", "Global width", "Closed" },
            ["2D Polyline"] = OldPolylineLabels,
            ["3D Polyline"] = OldPolylineLabels,
            ["Spline"] = new[]
            {
                "Color",
                "Layer",
                "Linetype",
                "Knot parameterization",
                "CV frame",
                "Method",
                "Closed",
            },
            ["Text"] = new[]
            {
                "Layer",
                "Contents",
                "Style",
                "Annotative",
                "Annotative scale",
                "Justify",
                "Paper text height",
                "Height",
                "Model text height",
                "Match orientation to layout",
                "Rotation",
            },
            ["MText"] = new[]
            {
                "Layer",
                "Contents",
                "Style",
                "Annotative",
                "Annotative scale",
                "Justify",
                "Text height",
                "Paper text height",
                "Model text height",
                "Match orientation to layout",
                "Rotation",
            },
            // AutoCAD's CUIX names the default value "Value"; our Properties palette emits it as "Contents".
            ["Attribute Definition"] = new[] { "Color", "Layer", "Tag", "Prompt", "Contents", "Style", "Height" },
            ["Rotated Dimension"] = DimensionLabels,
            ["Aligned Dimension"] = DimensionLabels,
            ["Radial Dimension"] = DimensionLabels,
            ["Radial Dimension Large"] = DimensionLabels,
            ["Diametric Dimension"] = DimensionLabels,
            ["Arc Dimension"] = DimensionLabels,
            ["Ordinate Dimension"] = DimensionLabels,
            ["Angular Dimension"] = DimensionLabels,
            [Point3AngularDimension] = new[]
            {
                "Color",
                "Layer",
                "Associative",
                "Dim style",
                "Annotative",
                "Annotative scale",
                "Measurement",
                "Text override",
            },
            ["Dimension"] = DimensionLabels,
            ["Leader"] = new[]
            {
                "Associative",
                "Dim style",
                "Type",
                "Annotative",
                "Annotative scale",
                "Arrow",
                "Arrow size",
            },
            // AutoCAD's CUIX writes "Horizontal Landing"; our Properties palette emits "Horizontal landing".
            ["Multileader"] = new[]
            {
                "Multileader style",
                "Annotative",
                "Annotative scale",
                "Source block",
                "Contents",
                "Text style",
                "Landing gap",
                "Text frame",
                "Leader type",
                "Horizontal landing",
                "Landing distance",
            },
            ["Block Reference"] = BlockReferenceLabels,
            ["MInsert Block"] = BlockReferenceLabels,
            ["External Reference"] = new[] { "Color", "Layer", "Name", "Path", "Rotation" },
            ["Hatch"] = new[]
            {
                "Color",
                "Layer",
                "Type",
                "Pattern name",
                "Gradient name",
                "Annotative",
                "Angle",
                "Scale",
                "Associative",
                "Color 1",
                "Color 2",
                "Gradient Angle",
                "Background color",
            },
            ["Table"] = new[] { "Layer", "Table style", "Direction", "Table width", "Table height" },
            ["MLine"] = new[] { "Color", "Layer", "Mline style", "Mline justification" },
            ["Viewport"] = new[]
            {
                "Layer",
                "Display locked",
                "Annotation scale",
                "Standard scale",
                "Custom scale",
                "Layer property overrides",
                "Visual style",
                "Shade plot",
            },
            ["Raster Image"] = ImageOrUnderlayLabels,
            ["PDF Underlay"] = ImageOrUnderlayLabels,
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
