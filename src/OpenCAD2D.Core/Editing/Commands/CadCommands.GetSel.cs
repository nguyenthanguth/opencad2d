using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>GETSEL and SSX, the Express Tools commands: the objects of the drawing like the ones picked.</summary>
    internal static partial class CadCommands
    {
        private static readonly int[] SsxCodes = { 0, 2, 6, 7, 8, 39, 62, 66, 210 };

        private static readonly string[] SsxOptions =
        {
            "Block",
            "Color",
            "Entity",
            "Flag",
            "LAyer",
            "LType",
            "Pick",
            "Style",
            "Thickness",
            "Vector",
        };

        /// <summary>
        /// GETSEL: every object of the drawing on the layer of the first object picked and of the type of the second, Enter
        /// standing for any, made the Previous selection. A line picked for the type and nothing for the layer takes every
        /// line of the drawing, on any layout.
        /// </summary>
        private static IEnumerable<CadPrompt> GetSel(CadCommandContext c)
        {
            string layer = null;
            string type = null;

            foreach (CadPrompt prompt in PickedOrNone(c, "Select an object on the Source layer <*>"))
            {
                yield return prompt;
            }

            if (c.Input.Kind == CadInputKind.Selection)
            {
                layer = c.Document.FindEntity(c.Input.Handles[0])?.Layer;
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            foreach (CadPrompt prompt in PickedOrNone(c, "Select an object of the Type you want <*>"))
            {
                yield return prompt;
            }

            if (c.Input.Kind == CadInputKind.Selection)
            {
                type = c.Document.FindEntity(c.Input.Handles[0])?.DxfName;
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            c.Write(
                layer != null && type != null ? "Collecting all " + type + " objects on layer " + layer + "..."
                : layer != null ? "Collecting ALL objects on layer " + layer + "..."
                : type != null ? "Collecting all " + type + " objects in the drawing..."
                : "Collecting all objects in the drawing..."
            );
            List<string> found = LispDrawing
                .Find(c.Session, new LispDrawing.Request { Mode = "X" })
                .Where(h =>
                {
                    DxfEntity entity = c.Document.FindEntity(h);
                    return entity != null
                        && (layer == null || string.Equals(entity.Layer, layer, StringComparison.OrdinalIgnoreCase))
                        && (type == null || entity.DxfName == type);
                })
                .ToList();

            if (found.Count == 0)
            {
                c.Write("Nothing selected.");
                yield break;
            }

            c.Session.RememberSelection(found);
            c.Write(
                found.Count == 1
                    ? "1 object has been placed in the active selection set."
                    : found.Count + " objects have been placed in the active selection set."
            );
        }

        /// <summary>
        /// SSX: a filter taken from an object picked (its type, block, linetype, style, layer, thickness, colour and
        /// extrusion) and changed option by option, then every object of the drawing that passes it made the Previous
        /// selection. A red line on the layer A picked gives a filter of LINE, A and colour 1.
        /// </summary>
        private static IEnumerable<CadPrompt> Ssx(CadCommandContext c)
        {
            var filter = new List<KeyValuePair<int, object>>();

            foreach (CadPrompt prompt in PickedOrNone(c, "Select object <None>"))
            {
                yield return prompt;
            }

            if (c.Input.Kind == CadInputKind.Selection)
            {
                filter = SsxFilterOf(c, c.Input.Handles[0]);
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            while (true)
            {
                if (filter.Count > 0)
                {
                    c.Write(
                        "Current filter: "
                            + LispInterpreter.Print(
                                LispInterpreter.ListOf(filter.Select(LispEntityData.ToItem).ToList()),
                                true
                            )
                    );
                }

                yield return CadPrompt.ForKeyword("Enter filter option", SsxOptions);

                if (c.Input.IsNone)
                {
                    break;
                }

                int option = Array.FindIndex(SsxOptions, k => c.Input.Is(k));

                if (option < 0)
                {
                    yield break;
                }

                if (SsxOptions[option] == "Pick")
                {
                    foreach (CadPrompt prompt in PickedOrNone(c, "Select object <None>"))
                    {
                        yield return prompt;
                    }

                    filter =
                        c.Input.Kind == CadInputKind.Selection
                            ? SsxFilterOf(c, c.Input.Handles[0])
                            : new List<KeyValuePair<int, object>>();
                    continue;
                }

                int code =
                    SsxOptions[option] == "Block" ? 2
                    : SsxOptions[option] == "Color" ? 62
                    : SsxOptions[option] == "Entity" ? 0
                    : SsxOptions[option] == "Flag" ? 66
                    : SsxOptions[option] == "LAyer" ? 8
                    : SsxOptions[option] == "LType" ? 6
                    : SsxOptions[option] == "Style" ? 7
                    : SsxOptions[option] == "Thickness" ? 39
                    : 210;
                object value = null;

                if (code == 66)
                {
                    value = filter.Any(p => p.Key == 66) ? null : (object)1;
                }
                else if (code == 210)
                {
                    yield return CadPrompt.ForPoint("Specify extrusion Vector to add <RETURN to remove>");

                    if (c.Input.IsPoint)
                    {
                        GeoPoint3 at = InputPoint3(c);
                        value = new[] { at.X, at.Y, at.Z };
                    }
                }
                else
                {
                    string what =
                        code == 2 ? "block name"
                        : code == 62 ? "color number"
                        : code == 0 ? "entity type"
                        : code == 8 ? "layer name"
                        : code == 6 ? "linetype name"
                        : code == 7 ? "text style name"
                        : "thickness";
                    yield return CadPrompt.ForString("Enter " + what + " to add <RETURN to remove>");
                    string typed = c.Input.IsNone ? string.Empty : c.Input.Text?.Trim() ?? string.Empty;

                    if (code == 62)
                    {
                        value =
                            int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int colour)
                            && colour >= 0
                            && colour <= 256
                                ? colour
                                : (object)null;

                        if (value == null && typed.Length > 0)
                        {
                            c.Write("Color numbers run from 0 (ByBlock) to 256 (ByLayer), 1 red to 7 white.");
                            continue;
                        }
                    }
                    else if (code == 39)
                    {
                        value = double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out double t)
                            ? t
                            : (object)null;
                    }
                    else if (typed.Length > 0)
                    {
                        value = typed;
                    }
                }

                // A value replaces the one there, or is put first; nothing takes the code out.
                int held = filter.FindIndex(p => p.Key == code);

                if (value == null)
                {
                    filter.RemoveAll(p => p.Key == code);
                }
                else if (held >= 0)
                {
                    filter[held] = LispEntityData.Pair(code, value);
                }
                else
                {
                    filter.Insert(0, LispEntityData.Pair(code, value));
                }
            }

            List<string> found =
                filter.Count > 0 && SsxFind(c, filter) is List<string> kept ? kept : new List<string>();

            if (found.Count > 0)
            {
                c.Session.RememberSelection(found);
            }

            c.Write(found.Count + " found.");
        }

        private static List<string> SsxFind(CadCommandContext c, List<KeyValuePair<int, object>> filter) =>
            LispSelectionFilter.TryParseForSsget(
                LispInterpreter.ListOf(filter.Select(LispEntityData.ToItem).ToList()),
                c.Session.Tolerance,
                out LispSelectionFilter read
            )
                ? LispDrawing.Find(c.Session, new LispDrawing.Request { Mode = "X", Filter = read })
                : null;

        private static List<KeyValuePair<int, object>> SsxFilterOf(CadCommandContext c, string handle)
        {
            List<KeyValuePair<int, object>> groups = LispDrawing.GroupsOf(
                c.Document,
                LispDrawing.FindItem(c.Document, handle)
            );
            return SsxCodes
                .Where(code => groups.Any(p => p.Key == code))
                .Select(code => groups.First(p => p.Key == code))
                .ToList();
        }

        // One object picked, or Enter for none: the answer is left in c.Input.
        private static IEnumerable<CadPrompt> PickedOrNone(CadCommandContext c, string message)
        {
            yield return CadPrompt.ForEntity(message);
        }
    }
}
