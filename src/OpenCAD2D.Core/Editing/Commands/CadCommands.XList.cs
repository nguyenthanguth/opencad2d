using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>XLIST and -XLIST, the Express Tools command: an object inside a block or xref listed.</summary>
    internal static partial class CadCommands
    {
        private static readonly string[] XListColors =
        {
            "Byblock",
            "Red",
            "Yellow",
            "Green",
            "Cyan",
            "Blue",
            "Magenta",
            "White",
        };

        /// <summary>
        /// XLIST: the kind, block or text style, layer, colour and linetype of an object picked inside a block reference or
        /// xref, on the command line, where AutoCAD 2021's XLIST opens a window and its -XLIST writes these lines.
        /// </summary>
        private static IEnumerable<CadPrompt> XList(CadCommandContext c)
        {
            CadDocument.NestedObject found = null;

            while (found == null)
            {
                yield return CadPrompt.ForEntity("Select nested xref or block object to list");

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                found =
                    c.Input.IsPickedAt && c.Document.FindEntity(c.Input.Handles[0]) is DxfBlockReference top
                        ? c.Document.FindNestedObject(top, c.Input.Point, c.Session.PickAperture)
                        : null;

                if (found == null)
                {
                    c.Write("Object was invalid or was not selected.");
                }
            }

            DxfEntity entity = found.Entity;
            string kind = entity is DxfBlockReference ? "BLOCK" : entity.DxfName;
            c.Write("Object:\t" + kind);

            if (entity is DxfBlockReference insert)
            {
                c.Write("Block name:\t" + insert.BlockTableRecord?.Name);
            }
            else if (entity is DxfDBText text)
            {
                c.Write("Style name:\t" + text.TextStyleName);
            }
            else if (entity is DxfMText words)
            {
                c.Write("Style name:\t" + words.TextStyleName);
            }

            DxfColor colour = entity.Color;
            c.Write("Layer:\t\t" + entity.Layer);
            c.Write(
                "Color:\t\t"
                    + (
                        colour.IsByLayer ? "Bylayer"
                        : colour.IsByBlock ? "Byblock"
                        : colour.ColorIndex >= 0 && colour.ColorIndex < XListColors.Length
                            ? XListColors[colour.ColorIndex]
                        : colour.ColorIndex.ToString(CultureInfo.InvariantCulture)
                    )
            );
            c.Write(
                "Linetype:\t"
                    + (
                        string.Equals(entity.Linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                            ? "Bylayer"
                            : entity.Linetype
                    )
            );
        }
    }
}
