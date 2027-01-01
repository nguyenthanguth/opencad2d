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

        internal static readonly string[] SsxOptions =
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

            foreach (CadPrompt prompt in PickedOrNone(c, CadTexts.Get("cmd.get-sel.select-an-object-on-the-source")))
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

            foreach (CadPrompt prompt in PickedOrNone(c, CadTexts.Get("cmd.get-sel.select-an-object-of-the-type")))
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
                layer != null && type != null
                    ? CadTexts.Format("cmd.get-sel.collecting-all-objects-on-layer", type, layer)
                : layer != null ? CadTexts.Format("cmd.get-sel.collecting-all-objects-on-layer-2", layer)
                : type != null ? CadTexts.Format("cmd.get-sel.collecting-all-objects-in-the-drawing", type)
                : CadTexts.Get("cmd.get-sel.collecting-all-objects-in-the-drawing-2")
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
                c.Write(CadTexts.Get("cmd.common.nothing-selected"));
                yield break;
            }

            c.Session.RememberSelection(found);
            c.Write(CadTexts.Plural("cmd.get-sel.objects-have-been-placed-in-the", found.Count));
        }

        /// <summary>
        /// SSX: a filter taken from an object picked (its type, block, linetype, style, layer, thickness, colour and
        /// extrusion) and changed option by option, then every object of the drawing that passes it made the Previous
        /// selection. A red line on the layer A picked gives a filter of LINE, A and colour 1.
        /// </summary>
        private static IEnumerable<CadPrompt> Ssx(CadCommandContext c)
        {
            var filter = new List<KeyValuePair<int, object>>();

            foreach (CadPrompt prompt in PickedOrNone(c, CadTexts.Prompt("cmd.get-sel.select-object", null, "<None>")))
            {
                yield return prompt;
            }

            if (c.Input.Kind == CadInputKind.Selection)
            {
                filter = SsxFilterOf(c.Session, c.Input.Handles[0]);
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            while (true)
            {
                if (filter.Count > 0)
                {
                    c.Write(CadTexts.Format("cmd.get-sel.current-filter", SsxPrinted(filter)));
                }

                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.get-sel.enter-filter-option"), SsxOptions);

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
                    foreach (
                        CadPrompt prompt in PickedOrNone(
                            c,
                            CadTexts.Prompt("cmd.get-sel.select-object", null, "<None>")
                        )
                    )
                    {
                        yield return prompt;
                    }

                    filter =
                        c.Input.Kind == CadInputKind.Selection
                            ? SsxFilterOf(c.Session, c.Input.Handles[0])
                            : new List<KeyValuePair<int, object>>();
                    continue;
                }

                int code = SsxCodeOf(SsxOptions[option]);
                object value = null;

                if (code == 66)
                {
                    value = filter.Any(p => p.Key == 66) ? null : (object)1;
                }
                else if (code == 210)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Prompt("cmd.get-sel.specify-extrusion-vector-to-add", null, "<RETURN to remove>")
                    );

                    if (c.Input.IsPoint)
                    {
                        GeoPoint3 at = InputPoint3(c);
                        value = new[] { at.X, at.Y, at.Z };
                    }
                }
                else
                {
                    yield return CadPrompt.ForString(SsxAsk(code));
                    string typed = c.Input.IsNone ? string.Empty : c.Input.Text?.Trim() ?? string.Empty;

                    if (!SsxTyped(code, typed, out value))
                    {
                        c.Write(SsxColorRange);
                        continue;
                    }
                }

                SsxChange(filter, code, value);
            }

            List<string> found = SsxMatches(c.Session, filter);

            if (found.Count > 0)
            {
                c.Session.RememberSelection(found);
            }

            c.Write(CadTexts.Plural("cmd.get-sel.found", found.Count));
        }

        /// <summary>The number SSX's color option takes is out of range.</summary>
        internal static readonly string SsxColorRange = CadTexts.Get("cmd.get-sel.color-numbers-run-from-0-byblock");

        /// <summary>The DXF code an option of SSX changes: LAyer is 8, Vector 210.</summary>
        internal static int SsxCodeOf(string option) =>
            option == "Block" ? 2
            : option == "Color" ? 62
            : option == "Entity" ? 0
            : option == "Flag" ? 66
            : option == "LAyer" ? 8
            : option == "LType" ? 6
            : option == "Style" ? 7
            : option == "Thickness" ? 39
            : 210;

        /// <summary>What the value of a code is called in the question for it that AutoLISP asks.</summary>
        internal static string SsxWhat(int code) =>
            code == 2 ? "block name" // not translated: asked of AutoLISP
            : code == 62 ? "color number" // not translated: asked of AutoLISP
            : code == 0 ? "entity type" // not translated: asked of AutoLISP
            : code == 8 ? "layer name" // not translated: asked of AutoLISP
            : code == 6 ? "linetype name" // not translated: asked of AutoLISP
            : code == 7 ? "text style name" // not translated: asked of AutoLISP
            : "thickness";

        // The question of the command for the value of a code, a whole sentence for each.
        private static string SsxAsk(int code)
        {
            const string remove = "<RETURN to remove>";

            return code == 2 ? CadTexts.Prompt("cmd.get-sel.enter-block-name-to-add", null, remove)
                : code == 62 ? CadTexts.Prompt("cmd.get-sel.enter-color-number-to-add", null, remove)
                : code == 0 ? CadTexts.Prompt("cmd.get-sel.enter-entity-type-to-add", null, remove)
                : code == 8 ? CadTexts.Prompt("cmd.get-sel.enter-layer-name-to-add", null, remove)
                : code == 6 ? CadTexts.Prompt("cmd.get-sel.enter-linetype-name-to-add", null, remove)
                : code == 7 ? CadTexts.Prompt("cmd.get-sel.enter-text-style-name-to-add", null, remove)
                : CadTexts.Prompt("cmd.get-sel.enter-thickness-to-add", null, remove);
        }

        /// <summary>The value of a code as typed, null to take the code out; false for a colour number that is none.</summary>
        internal static bool SsxTyped(int code, string typed, out object value)
        {
            value = null;

            if (code == 62)
            {
                if (
                    int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int colour)
                    && colour >= 0
                    && colour <= 256
                )
                {
                    value = colour;
                }

                return value != null || typed.Length == 0;
            }

            if (code == 39)
            {
                value = double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out double t)
                    ? t
                    : (object)null;
            }
            else if (typed.Length > 0)
            {
                value = typed;
            }

            return true;
        }

        /// <summary>A value replaces the one the filter has of its code, or is put first; null takes the code out.</summary>
        internal static void SsxChange(List<KeyValuePair<int, object>> filter, int code, object value)
        {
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

        /// <summary>The filter as LISP prints it.</summary>
        internal static string SsxPrinted(List<KeyValuePair<int, object>> filter) =>
            LispInterpreter.Print(LispInterpreter.ListOf(filter.Select(LispEntityData.ToItem).ToList()), true);

        /// <summary>The objects of the drawing the filter keeps; none for no filter.</summary>
        internal static List<string> SsxMatches(CadCommandSession session, List<KeyValuePair<int, object>> filter) =>
            filter.Count > 0
            && LispSelectionFilter.TryParseForSsget(
                LispInterpreter.ListOf(filter.Select(LispEntityData.ToItem).ToList()),
                session.Tolerance,
                out LispSelectionFilter read
            )
                ? LispDrawing.Find(session, new LispDrawing.Request { Mode = "X", Filter = read })
                : new List<string>();

        /// <summary>The filter an object gives: its type, block, linetype, style, layer, thickness, colour and extrusion.</summary>
        internal static List<KeyValuePair<int, object>> SsxFilterOf(CadCommandSession session, string handle)
        {
            List<KeyValuePair<int, object>> groups = LispDrawing.GroupsOf(
                session.Document,
                LispDrawing.FindItem(session.Document, handle)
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
