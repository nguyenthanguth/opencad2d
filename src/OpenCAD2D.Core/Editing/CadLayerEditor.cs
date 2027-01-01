using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The edits of the layer table, as the layer box, the Layer manager and the LAYER command make them: each one undo step
    /// through <see cref="CadDocument.ApplyEdit"/>, refused as AutoCAD refuses it where AutoCAD would not do it.
    /// </summary>
    public static partial class CadLayerEditor
    {
        // The characters AutoCAD refuses in the name of a layer; | joins an external reference's name to its layer's.
        internal static readonly char[] InvalidNameCharacters =
        {
            '<',
            '>',
            '/',
            '\\',
            '"',
            ':',
            ';',
            '?',
            '*',
            '|',
            '=',
            '`',
        };

        /// <summary>Gets whether a layer of the drawing is locked; false for a layer it has not.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The layer's name.</param>
        /// <returns>True when locked.</returns>
        public static bool IsLocked(DxfDatabase database, string name)
        {
            if (database == null || string.IsNullOrEmpty(name))
            {
                return false;
            }

            DxfLayerTableRecord layer = database.LayerTable.Has(name) ? database.LayerTable[name] : null;
            return layer != null && layer.IsLocked;
        }

        /// <summary>
        /// Makes a layer current, as the layer box does; a frozen layer is refused, as AutoCAD refuses it, and a layer of an
        /// external reference (<c>grid|WALL</c>) in the words AutoCAD 2021 refuses CLAYER set to one.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetCurrent(CadDocument document, string name)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (layer.IsDependent)
            {
                return Refuse(CadTexts.Get("error.layer-editor.cannot-set-clayer-to-that-value"));
            }

            if (layer.IsFrozen)
            {
                return Refuse(CadTexts.Format("error.layer-editor.layer-is-frozen-cannot-be-current", layer.Name));
            }

            string old = document.Database.Clayer;
            string set = layer.Name;
            return document.ApplyEdit(
                "LAYER",
                new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "Current layer", old, set) }, // not translated: the name of an edit, read by programs
                s => s.Database.Clayer = set
            );
        }

        /// <summary>Adds a layer of the colour White (7) and the linetype Continuous, as AutoCAD's New layer.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The name.</param>
        /// <returns>
        /// What came of it; refused where the drawing has a layer of the name, either case, and where the name holds a
        /// character AutoCAD refuses in one, the | of a layer of an external reference among them, in AutoCAD 2021's words:
        /// <c>"b|X" is an invalid layer name.</c>
        /// </returns>
        public static CadEditResult Add(CadDocument document, string name)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                return Refuse(CadTexts.Get("error.layer-editor.a-layer-needs-a-name"));
            }

            string trimmed = name.Trim();

            if (!IsLayerName(trimmed))
            {
                return Refuse(CadTexts.Format("cmd.common.invalid-layer-name-named", trimmed));
            }

            if (document.Database.LayerTable.Has(trimmed))
            {
                return Refuse(CadTexts.Format("error.layer-editor.layer-already-exists", trimmed));
            }

            return document.ApplyEdit(
                "LAYER",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, trimmed) // not translated: the name of an edit, read by programs
                    {
                        AddsLayer = true,
                    },
                },
                s => s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = trimmed, ColorIndex = 7 })
            );
        }

        /// <summary>Switches a layer on or off; the current layer may be switched off, as in AutoCAD.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="on">Whether it is to be on.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetOn(CadDocument document, string name, bool on)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            return Set(document, layer, "On", !layer.IsOff, on, CadXrefLayers.Off, l => l.IsOff = !on);
        }

        /// <summary>Freezes or thaws a layer; the current layer is not frozen, as AutoCAD refuses it.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="frozen">Whether it is to be frozen.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetFrozen(CadDocument document, string name, bool frozen)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (frozen && string.Equals(layer.Name, document.Database.Clayer, StringComparison.OrdinalIgnoreCase))
            {
                return Refuse(CadTexts.Format("error.layer-editor.cannot-freeze-layer-it-is-the", layer.Name));
            }

            return Set(document, layer, "Freeze", layer.IsFrozen, frozen, CadXrefLayers.Frozen, l =>
                l.IsFrozen = frozen
            );
        }

        /// <summary>Locks or unlocks a layer: the objects on a locked layer are drawn but not changed.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="locked">Whether it is to be locked.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetLocked(CadDocument document, string name, bool locked)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            return Set(document, layer, "Lock", layer.IsLocked, locked, CadXrefLayers.Locked, l => l.IsLocked = locked);
        }

        /// <summary>
        /// Switches layers on or off as one edit, one undo step and one announcement, as a command that changes every layer of a
        /// drawing asks for; the same change as <see cref="SetOn(CadDocument, string, bool)"/> for each, none made where a name is not a layer.
        /// </summary>
        internal static CadEditResult SetOn(CadDocument document, IReadOnlyList<string> names, bool on) =>
            SetAll(document, names, "On", l => !l.IsOff, on, CadXrefLayers.Off, l => l.IsOff = !on);

        /// <summary>Freezes or thaws layers as one edit, as <see cref="SetOn(CadDocument, IReadOnlyList{string}, bool)"/> does; the current layer is not frozen.</summary>
        internal static CadEditResult SetFrozen(CadDocument document, IReadOnlyList<string> names, bool frozen) =>
            SetAll(
                document,
                names,
                "Freeze",
                l => l.IsFrozen,
                frozen,
                CadXrefLayers.Frozen,
                l => l.IsFrozen = frozen,
                l =>
                    frozen && string.Equals(l.Name, document.Database.Clayer, StringComparison.OrdinalIgnoreCase)
                        ? CadTexts.Format("cmd.layer-editor.cannot-freeze-layer-it-is-the", l.Name)
                        : null
            );

        /// <summary>Locks or unlocks layers as one edit, as <see cref="SetOn(CadDocument, IReadOnlyList{string}, bool)"/> does.</summary>
        internal static CadEditResult SetLocked(CadDocument document, IReadOnlyList<string> names, bool locked) =>
            SetAll(document, names, "Lock", l => l.IsLocked, locked, CadXrefLayers.Locked, l => l.IsLocked = locked);

        /// <summary>Gives a layer a colour of AutoCAD's index, 1 to 255; a true colour it had is taken out, as AutoCAD's index colour does.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="colorIndex">The index.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetColor(CadDocument document, string name, int colorIndex)
        {
            if (colorIndex < 1 || colorIndex > 255)
            {
                return Find(document, name, out CadEditResult refused) == null
                    ? refused
                    : Refuse(CadTexts.Get("error.layer-editor.a-layers-colour-is-1-to"));
            }

            return SetColor(document, name, DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)colorIndex));
        }

        /// <summary>
        /// Gives a layer a colour as AutoCAD's Select Color dialog does: one of the index, written to group 62 (below nought
        /// while the layer is off), or a true colour, written to group 420 with the index nearest it in 62, so that red, green
        /// and blue 10, 20, 30 is written 420 = 660510 beside the nearest index. ByLayer and ByBlock are refused, as a layer cannot take
        /// them, and a true colour in a file older than AutoCAD 2004 (AC1018), which has none; a DWG of AutoCAD 2000 keeps one as data.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="color">The colour.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetColor(CadDocument document, string name, DxfColor color)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (color == null || (!color.IsByAci && !color.IsByColor))
            {
                return Refuse(CadTexts.Get("error.layer-editor.a-layers-colour-is-one-of"));
            }

            if (color.IsByColor && !document.Database.File.TakesTrueColours)
            {
                return Refuse(CadTexts.Get("error.layer-editor.a-drawing-older-than-autocad-2004"));
            }

            string layerName = layer.Name;
            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Color of " + layerName, // not translated: the name of an edit, read by programs
                layer.Color.ToString(),
                color.ToString()
            )
            {
                IsLayerLook = true,
            };
            return document.ApplyEdit("LAYER", new[] { record }, s =>
                Write(s.Database.LayerTable[layerName], CadXrefLayers.Color, l => l.Color = color)
            );
        }

        /// <summary>
        /// Renames a layer with every object on it, as the Layer manager's name cell and AutoCAD 2021's -RENAME do: the new
        /// name with the spaces around it taken off, so that "  T2  " names it T2, and letters of another case taken
        /// (TEXT to text). Refused in AutoCAD 2021's words: layer 0, <c>Cannot rename layer "0".</c>; a name already used,
        /// letters of either case the same, <c>A layer named "DIM" already exists.</c>; an empty name, one with a character a
        /// layer name cannot hold (&lt; &gt; / \ " : ; ? * | , = `) and a layer of an external reference,
        /// <c>Invalid layer name.</c> Defpoints is renamed, as AutoCAD renames it.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>What came of it; the name it has already is done with nothing written.</returns>
        public static CadEditResult Rename(CadDocument document, string name, string newName)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            string layerName = layer.Name;

            if (layerName == "0")
            {
                return Refuse(CadTexts.Get("error.layer-editor.cannot-rename-layer-0"));
            }

            string wanted = (newName ?? string.Empty).Trim();

            if (layer.IsDependent || !IsLayerName(wanted))
            {
                return Refuse(CadTexts.Get("cmd.common.invalid-layer-name"));
            }

            if (string.Equals(wanted, layerName, StringComparison.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (
                !string.Equals(wanted, layerName, StringComparison.OrdinalIgnoreCase)
                && document.Database.LayerTable.Has(wanted)
            )
            {
                return Refuse(
                    CadTexts.Format(
                        "error.layer-editor.a-layer-named-already-exists",
                        document.Database.LayerTable[wanted].Name
                    )
                );
            }

            return document.ApplyEdit(
                "LAYER",
                new[]
                {
                    // The entities on the layer follow the new name (the library renames the layer they name), and only they are drawn
                    // again, as the layers whose look changed are: the old name and the new one both differ from what was drawn.
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename layer", layerName, wanted) // not translated: the name of an edit, read by programs
                    {
                        IsLayerLook = true,
                    },
                },
                s => s.Database.LayerTable[layerName].Name = wanted
            );
        }

        /// <summary>Whether a name is one AutoCAD takes for a layer: not empty, none of &lt; &gt; / \ " : ; ? * | , = ` in it, nor a control character.</summary>
        /// <param name="name">The name, the spaces around it taken off.</param>
        /// <returns>True when it is.</returns>
        internal static bool IsLayerName(string name) =>
            !string.IsNullOrEmpty(name)
            && name.Length <= 255
            && name.IndexOfAny(InvalidNameCharacters) < 0
            && name.IndexOf(',') < 0
            && !name.Any(char.IsControl);

        /// <summary>
        /// Deletes a layer, as the Layer manager deletes one: only a layer nothing uses. Refused, with the reason, for layer 0,
        /// Defpoints, the current layer, a layer of an external reference (Base|Steel), a layer an entity is on, in any space or
        /// block. A layer a viewport of a layout freezes is deleted, the viewports thawed in the same undo step, which one undo
        /// takes back with the layer.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Delete(CadDocument document, string name)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            string layerName = layer.Name;
            string reason = DeleteRefusal(document.Database, layer);

            if (reason != null)
            {
                return Refuse(reason);
            }

            // A viewport that freezes the layer is thawed in the same step, as AutoCAD deletes a layer frozen in a viewport.
            var names = new[] { layerName };
            List<CadEditRecord> planned = CadViewportLayerEditor.ThawRecords(
                document,
                names,
                out List<string> frozenIn
            );

            // A layer nothing is on is taken out: no entity drawn reads it.
            planned.Add(
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete layer", layerName, null) // not translated: the name of an edit, read by programs
                {
                    ForgetsNames = true,
                }
            );
            return document.ApplyEdit("LAYER", planned, s =>
            {
                CadViewportLayerEditor.ThawIn(s, frozenIn, names);
                s.Database.LayerTable[layerName].Erase();
            });
        }

        /// <summary>
        /// Deletes the layers of the names given that <see cref="Delete"/> would delete, all in one edit: the drawing is read once
        /// for the layers it is drawn on, one copy of it is kept for undo, one change is announced and one undo step brings every
        /// layer back, where deleting them one at a time reads and keeps it for each (20 empty layers of a drawing of 100 000
        /// lines: 3.2 s one by one, 0.2 s together). A name no layer has, and a layer <see cref="Delete"/> refuses, are left out, the
        /// others deleted all the same.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="names">The names of the layers, each deleted once; two layers whose names differ in case only are each
        /// found by the name they have.</param>
        /// <param name="deleted">The names of the layers deleted, in the order given; empty where the edit failed.</param>
        /// <returns>What came of it; done with nothing written where no layer is to be deleted.</returns>
        internal static CadEditResult DeleteUnused(
            CadDocument document,
            IEnumerable<string> names,
            out List<string> deleted
        )
        {
            deleted = new List<string>();
            var chosen = new HashSet<DxfLayerTableRecord>();
            var found = new List<DxfLayerTableRecord>();

            foreach (string name in names)
            {
                // The first layer of the name that is not chosen already, as deleting the first leaves the other the table finds.
                DxfLayerTableRecord layer = string.IsNullOrEmpty(name)
                    ? null
                    : document.Database.LayerTable.FirstOrDefault(l =>
                        !chosen.Contains(l) && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
                    );

                if (layer != null && DeleteRefusal(document.Database, layer) == null)
                {
                    chosen.Add(layer);
                    found.Add(layer);
                    deleted.Add(layer.Name);
                }
            }

            if (deleted.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            List<string> picked = deleted;
            List<CadEditRecord> planned = CadViewportLayerEditor.ThawRecords(
                document,
                found,
                out List<string> frozenIn
            );

            foreach (string layerName in picked)
            {
                planned.Add(
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete layer", layerName, null) // not translated: the name of an edit, read by programs
                    {
                        ForgetsNames = true,
                    }
                );
            }

            CadEditResult result = document.ApplyEdit("LAYER", planned, s =>
            {
                var taken = new HashSet<DxfLayerTableRecord>();
                var layers = new List<DxfLayerTableRecord>();

                foreach (string layerName in picked)
                {
                    layers.Add(CadCommands.LayerNamed(s.Database, layerName, taken));
                }

                CadViewportLayerEditor.ThawIn(s, frozenIn, layers);
                s.Database.LayerTable.Erase(layers);
            });

            if (!result.Succeeded)
            {
                deleted = new List<string>();
            }

            return result;
        }

        /// <summary>Why a layer may not be deleted, as <see cref="Delete"/> says it; null where it may.</summary>
        private static string DeleteRefusal(DxfDatabase database, DxfLayerTableRecord layer)
        {
            string layerName = layer.Name;

            if (layerName == "0" || string.Equals(layerName, "Defpoints", StringComparison.OrdinalIgnoreCase))
            {
                return CadTexts.Format("error.layer-editor.layer-cannot-be-deleted-layer-0", layerName);
            }

            if (string.Equals(layerName, database.Clayer, StringComparison.OrdinalIgnoreCase))
            {
                return CadTexts.Format("error.layer-editor.layer-cannot-be-deleted-it-is", layerName);
            }

            if (layer.IsDependent)
            {
                return CadTexts.Format("error.layer-editor.layer-cannot-be-deleted-it-is-2", layerName);
            }

            if (layer.IsUsed)
            {
                return CadTexts.Format("error.layer-editor.layer-cannot-be-deleted-objects-are", layerName);
            }

            // What the DWG holds unread may name a layer nothing is on, as an entity's data do.
            if (database.UnreadState != null && database.File.UnreadUses().Contains(Convert.ToUInt64(layer.Handle, 16)))
            {
                return CadTexts.Format("error.layer-editor.layer-cannot-be-deleted-objects-of", layerName);
            }

            return null;
        }

        /// <summary>
        /// Gives a layer a linetype the drawing has, as the Layer manager does; one it has not is refused, as the library keeps
        /// no standard linetypes of its own to load one from (AutoCAD's acad.lin is Autodesk's and is not shipped).
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="linetype">The linetype's name, as Continuous or DASHED.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetLinetype(CadDocument document, string name, string linetype)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            string wanted = (linetype ?? string.Empty).Trim();

            if (
                wanted.Length == 0
                || string.Equals(wanted, "ByLayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(wanted, "ByBlock", StringComparison.OrdinalIgnoreCase)
            )
            {
                return Refuse(CadTexts.Get("error.layer-editor.a-layers-linetype-is-one-of"));
            }

            if (!CadLinetypes.CanBeGiven(document.Database, wanted))
            {
                return Refuse(CadTexts.Format("error.layer-editor.the-drawing-has-no-linetype-load", wanted));
            }

            string set = document.Database.LinetypeTable[wanted].Name;
            string layerName = layer.Name;
            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Linetype of " + layerName, // not translated: the name of an edit, read by programs
                layer.LinetypeName,
                set
            )
            {
                IsLayerLook = true,
            };
            return document.ApplyEdit("LAYER", new[] { record }, s =>
                Write(s.Database.LayerTable[layerName], CadXrefLayers.Linetype, l => l.LinetypeName = set)
            );
        }

        /// <summary>Gives a layer a lineweight: Default, or one of AutoCAD's widths; ByLayer and ByBlock are refused, as a layer cannot take them.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="lineWeight">The lineweight.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetLineWeight(CadDocument document, string name, DxfLineWeight lineWeight)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (
                lineWeight == DxfLineWeight.ByLayer
                || lineWeight == DxfLineWeight.ByBlock
                || lineWeight == DxfLineWeight.ByDIPs
                || !Enum.IsDefined(typeof(DxfLineWeight), lineWeight)
            )
            {
                return Refuse(CadTexts.Get("error.layer-editor.a-layers-lineweight-is-default-or"));
            }

            string layerName = layer.Name;
            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Lineweight of " + layerName, // not translated: the name of an edit, read by programs
                layer.LineWeight.ToString(),
                lineWeight.ToString()
            )
            {
                IsLayerLook = true,
            };
            return document.ApplyEdit("LAYER", new[] { record }, s =>
                Write(s.Database.LayerTable[layerName], CadXrefLayers.LineWeight, l => l.LineWeight = lineWeight)
            );
        }

        /// <summary>
        /// Gives a layer a transparency of 0 to 90 per cent, as -LAYER TRansparency does: 50 is written as the alpha 127, as
        /// AutoCAD keeps it, and 0 as solid; one of an external reference marked 128, as AutoCAD 2021 marks it.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="percent">The transparency, from 0 to 90.</param>
        /// <returns>What came of it; refused outside 0 to 90, and failed in a drawing older than AutoCAD 2004, which has none.</returns>
        public static CadEditResult SetTransparency(CadDocument document, string name, int percent)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (percent < 0 || percent > 90)
            {
                return Refuse(CadTexts.Get("error.layer-editor.transparency-is-from-0-to-90"));
            }

            DxfTransparency transparency = TransparencyFromPercent(percent);
            string layerName = layer.Name;
            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Transparency of " + layerName, // not translated: the name of an edit, read by programs
                layer.Transparency.ToString(),
                transparency.ToString()
            );
            return document.ApplyEdit("LAYER", new[] { record }, s =>
                Write(s.Database.LayerTable[layerName], CadXrefLayers.Transparency, l => l.Transparency = transparency)
            );
        }

        /// <summary>The transparency of a layer as AutoCAD's column shows it, in per cent from 0 (solid) to 90: alpha 127 is 50.</summary>
        /// <param name="transparency">The transparency, by alpha.</param>
        /// <returns>The per cent, rounded; 0 for one that is not by alpha.</returns>
        internal static int TransparencyPercent(DxfTransparency transparency) =>
            transparency.IsByAlpha
                ? (int)Math.Round((255 - transparency.Alpha) * 100.0 / 255.0, MidpointRounding.AwayFromZero)
                : 0;

        /// <summary>A layer transparency from a per cent clamped to 0 (solid) through 90: 50 gives alpha 127.</summary>
        internal static DxfTransparency TransparencyFromPercent(int percent) =>
            new DxfTransparency((byte)Math.Floor(255.0 * (100 - Math.Max(0, Math.Min(90, percent))) / 100.0));

        /// <summary>
        /// Gives a layer a plot style of the drawing's plot style names, as -LAYER PStyle and the Plot Style column do. Refused in
        /// a drawing plotted by colour, where AutoCAD names the plot style of a layer by its colour (<c>Color_30</c>) and takes no
        /// other, and for a name the drawing has not.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="plotStyle">The plot style's name, as Normal, letters of either case the same.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetPlotStyle(CadDocument document, string name, string plotStyle)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (document.Database.PlotStyleMode)
            {
                return Refuse(CadTexts.Get("error.layer-editor.the-drawing-plots-by-colour-a"));
            }

            if (layer.IsDependent)
            {
                return Refuse(CadTexts.Get("error.layer-editor.a-layer-of-an-external-reference"));
            }

            string wanted = (plotStyle ?? string.Empty).Trim();
            string set = FindPlotStyle(document.Database, wanted);

            if (set == null)
            {
                return Refuse(CadTexts.Format("error.layer-editor.the-drawing-has-no-plot-style", wanted));
            }

            string layerName = layer.Name;
            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Plot style of " + layerName, // not translated: the name of an edit, read by programs
                layer.PlotStyleName,
                set
            )
            {
                IsLayerLook = true,
            };
            return document.ApplyEdit("LAYER", new[] { record }, s =>
                s.Database.LayerTable[layerName].PlotStyleName = set
            );
        }

        /// <summary>The canonical name of a named plot style in the drawing's plot-style dictionary, ignoring case; null where none matches.</summary>
        internal static string FindPlotStyle(DxfDatabase database, string wanted)
        {
            if (string.IsNullOrEmpty(wanted) || database?.PlotStyleNameDictionary == null)
            {
                return null;
            }

            return database
                .PlotStyleNameDictionary.Select(e => e.Key)
                .FirstOrDefault(k => string.Equals(k, wanted, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Sets whether a layer is plotted, as -LAYER Plot does; one of an external reference marked 8, as AutoCAD 2021 marks it.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="plotted">Whether it is to be plotted.</param>
        /// <returns>What came of it; failed when a drawing older than AutoCAD 2000 is to leave a layer out of plotting.</returns>
        public static CadEditResult SetPlottable(CadDocument document, string name, bool plotted)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            string layerName = layer.Name;
            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Plot " + layerName, // not translated: the name of an edit, read by programs
                layer.IsPlottable ? "Yes" : "No",
                plotted ? "Yes" : "No"
            )
            {
                IsLayerLook = true,
            };
            return document.ApplyEdit("LAYER", new[] { record }, s =>
                Write(s.Database.LayerTable[layerName], CadXrefLayers.Plot, l => l.IsPlottable = plotted)
            );
        }

        /// <summary>Gives a layer a description, as -LAYER Description does; one of an external reference marked 1024, as AutoCAD 2021 marks it.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The layer's name.</param>
        /// <param name="description">The description, on one line; empty takes it out.</param>
        /// <returns>What came of it; refused for a description of several lines.</returns>
        public static CadEditResult SetDescription(CadDocument document, string name, string description)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            string text = description ?? string.Empty;

            if (text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0)
            {
                return Refuse(CadTexts.Get("error.layer-editor.a-description-is-one-line"));
            }

            string layerName = layer.Name;
            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Description of " + layerName, // not translated: the name of an edit, read by programs
                layer.Description,
                text
            )
            {
                DrawsNothing = true,
            };
            return document.ApplyEdit("LAYER", new[] { record }, s =>
                Write(s.Database.LayerTable[layerName], CadXrefLayers.Description, l => l.Description = text)
            );
        }

        /// <summary>
        /// Gives a layer the settings a set of LAYERP kept, those that differ: the way each is written is the way the edit of it
        /// writes it (an external reference's layer marks what the drawing changed). The current layer is not frozen, and a
        /// linetype the drawing no longer has is not given.
        /// </summary>
        internal static void Restore(DxfDatabase database, DxfLayerTableRecord layer, CadLayerLook look)
        {
            bool current = string.Equals(layer.Name, database.Clayer, StringComparison.OrdinalIgnoreCase);

            if (layer.Color.ToString() != look.Color.ToString())
            {
                Write(layer, CadXrefLayers.Color, l => l.Color = look.Color);
            }

            if (layer.IsOff != look.IsOff)
            {
                Write(layer, CadXrefLayers.Off, l => l.IsOff = look.IsOff);
            }

            if (layer.IsFrozen != look.IsFrozen && !(look.IsFrozen && current))
            {
                Write(layer, CadXrefLayers.Frozen, l => l.IsFrozen = look.IsFrozen);
            }

            if (layer.IsLocked != look.IsLocked)
            {
                Write(layer, CadXrefLayers.Locked, l => l.IsLocked = look.IsLocked);
            }

            if (layer.IsPlottable != look.IsPlottable)
            {
                Write(layer, CadXrefLayers.Plot, l => l.IsPlottable = look.IsPlottable);
            }

            if (layer.ViewportVisibilityDefault != look.FrozenInNewViewports)
            {
                layer.ViewportVisibilityDefault = look.FrozenInNewViewports;
            }

            if (
                !string.Equals(layer.LinetypeName, look.LinetypeName, StringComparison.OrdinalIgnoreCase)
                && database.LinetypeTable.Has(look.LinetypeName ?? string.Empty)
            )
            {
                string name = database.LinetypeTable[look.LinetypeName].Name;
                Write(layer, CadXrefLayers.Linetype, l => l.LinetypeName = name);
            }

            if (layer.LineWeight != look.LineWeight)
            {
                Write(layer, CadXrefLayers.LineWeight, l => l.LineWeight = look.LineWeight);
            }

            if (layer.Transparency.ToString() != look.Transparency.ToString())
            {
                Write(layer, CadXrefLayers.Transparency, l => l.Transparency = look.Transparency);
            }
        }

        private static CadEditResult Set(
            CadDocument document,
            DxfLayerTableRecord layer,
            string what,
            bool old,
            bool value,
            int overrideBits,
            Action<DxfLayerTableRecord> write
        ) => Apply(document, new[] { layer.Name }, new[] { Look(what, layer.Name, old, value) }, overrideBits, write);

        /// <summary>
        /// One edit that changes the same look of every layer named, none where a name is not a layer; a name is found as it is
        /// written in the table, else without the spaces at its ends, and a layer named twice (letters of either case) once.
        /// <paramref name="refusal"/> says why a layer may not be changed, or null.
        /// </summary>
        private static CadEditResult SetAll(
            CadDocument document,
            IReadOnlyList<string> names,
            string what,
            Func<DxfLayerTableRecord, bool> old,
            bool value,
            int overrideBits,
            Action<DxfLayerTableRecord> write,
            Func<DxfLayerTableRecord, string> refusal = null
        )
        {
            // The layers are found by one walk of the table, where a name looked up in it each time walks it each time.
            Dictionary<string, DxfLayerTableRecord> byName = LayersByName(document.Database);
            var added = new HashSet<DxfLayerTableRecord>();
            var layerNames = new List<string>(names.Count);
            var records = new List<CadEditRecord>(names.Count);

            foreach (string name in names)
            {
                if (
                    string.IsNullOrWhiteSpace(name)
                    || !(
                        byName.TryGetValue(name, out DxfLayerTableRecord layer)
                        || byName.TryGetValue(name.Trim(), out layer)
                    )
                )
                {
                    return Refuse(CadTexts.Format("cmd.common.layer-not-found", name));
                }

                string refused = refusal?.Invoke(layer);

                if (refused != null)
                {
                    return Refuse(refused);
                }

                if (added.Add(layer))
                {
                    layerNames.Add(layer.Name);
                    records.Add(Look(what, layer.Name, old(layer), value));
                }
            }

            return records.Count == 0
                ? CadEditResult.Done(Array.Empty<CadEditRecord>())
                : Apply(document, layerNames, records, overrideBits, write);
        }

        /// <summary>The layers of a drawing by name, letters of either case the same, the first where two share a name, as the table finds one.</summary>
        internal static Dictionary<string, DxfLayerTableRecord> LayersByName(DxfDatabase database)
        {
            var byName = new Dictionary<string, DxfLayerTableRecord>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                if (!byName.ContainsKey(layer.Name))
                {
                    byName.Add(layer.Name, layer);
                }
            }

            return byName;
        }

        private static CadEditRecord Look(string what, string layerName, bool old, bool value) =>
            new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                what + " " + layerName,
                old ? "Yes" : "No",
                value ? "Yes" : "No"
            )
            {
                IsLayerLook = true,
            };

        private static CadEditResult Apply(
            CadDocument document,
            IReadOnlyList<string> layerNames,
            IReadOnlyList<CadEditRecord> records,
            int overrideBits,
            Action<DxfLayerTableRecord> write
        ) => document.ApplyEdit("LAYER", records, s =>
            {
                Dictionary<string, DxfLayerTableRecord> byName = LayersByName(s.Database);

                foreach (string layerName in layerNames)
                {
                    Write(byName[layerName], overrideBits, write);
                }
            });

        /// <summary>
        /// Changes a layer; one of an external reference also keeps that the drawing changed it, as AutoCAD 2021 keeps it
        /// under VISRETAIN 1 (<see cref="CadXrefLayers"/>), so that the property is read from the drawing, the rest from the
        /// drawing referenced. A layer told to be as it is already keeps no mark, as AutoCAD 2021 keeps none.
        /// </summary>
        private static void Write(DxfLayerTableRecord layer, int overrideBits, Action<DxfLayerTableRecord> write)
        {
            // Only a layer of an external reference is marked, so only its values are read before and after.
            if (!layer.IsDependent)
            {
                write(layer);
                return;
            }

            var before = Held(layer);
            write(layer);

            if (!before.Equals(Held(layer)))
            {
                CadXrefLayers.Mark(layer, overrideBits);
            }
        }

        // What of a layer the writes above change, to tell a change from none.
        private static (DxfColor, string, string, string, string, bool, bool, bool, bool, string) Held(
            DxfLayerTableRecord layer
        ) =>
            (
                layer.Color,
                layer.LinetypeName,
                layer.LineWeight.ToString(),
                layer.Transparency.ToString(),
                layer.PlotStyleName,
                layer.IsPlottable,
                layer.IsOff,
                layer.IsFrozen,
                layer.IsLocked,
                layer.Description
            );

        private static DxfLayerTableRecord Find(CadDocument document, string name, out CadEditResult refused)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            DxfLayerTableRecord layer =
                string.IsNullOrWhiteSpace(name) || !document.Database.LayerTable.Has(name.Trim())
                    ? null
                    : document.Database.LayerTable[name.Trim()];
            refused = layer == null ? Refuse(CadTexts.Format("cmd.common.layer-not-found", name)) : null;
            return layer;
        }

        private const string ReconciledKey = "ADSK_XREC_LAYER_RECONCILED";

        private static readonly int[] LayerGroupOrder = { 100, 100, 2, 70, 62, 420, 430, 6, 290, 370, 390, 347 };

        /// <summary>Gets whether a layer has been marked reconciled via <c>ADSK_XREC_LAYER_RECONCILED</c>.</summary>
        internal static bool IsReconciled(DxfLayerTableRecord layer)
        {
            DxfDBDictionary dict = layer?.ExtensionDictionary;

            if (dict == null || !dict.Contains(ReconciledKey))
            {
                return false;
            }

            if (dict.GetAt(ReconciledKey) is DxfXrecord xrecord)
            {
                foreach (DxfTypedValue group in xrecord.Data)
                {
                    if (group.TypeCode == 290)
                    {
                        return !string.Equals(group.Value?.Trim(), "0", StringComparison.Ordinal);
                    }
                }
            }

            return true;
        }

        /// <summary>Marks a layer reconciled by writing the <c>ADSK_XREC_LAYER_RECONCILED</c> xrecord (<c>280=1, 290=1</c>) in its extension dictionary, as AutoCAD 2021's <c>-LAYER rEconcile</c> does.</summary>
        internal static CadEditResult Reconcile(CadDocument document, string name)
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (IsReconciled(layer))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            string layerName = layer.Name;
            var record = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Reconcile " + layerName, "No", "Yes"); // not translated: the name of an edit, read by programs
            return document.ApplyEdit("LAYER", new[] { record }, s =>
            {
                DxfLayerTableRecord target = s.Database.LayerTable[layerName];

                if (target.ExtensionDictionary == null)
                {
                    target.CreateExtensionDictionary();
                }

                target.ExtensionDictionary.SetAt(
                    ReconciledKey,
                    new DxfXrecord { Data = new[] { new DxfTypedValue(290, "1") } }
                );
            });
        }

        /// <summary>Assigns a material handle (group 347) to a layer, creating <c>ACAD_MATERIAL</c> with <c>ByBlock</c>, <c>ByLayer</c> and <c>Global</c> when absent in R2007+ drawings, as AutoCAD 2021's <c>-LAYER MATerial</c> does.</summary>
        internal static CadEditResult SetMaterial(
            CadDocument document,
            string name,
            string materialName,
            string materialHandle
        )
        {
            DxfLayerTableRecord layer = Find(document, name, out CadEditResult refused);

            if (layer == null)
            {
                return refused;
            }

            if (!layer.Item.File.Supports(1021))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            string layerName = layer.Name;
            string old = layer.Item.File.ValueOf(layer.Item, 347);

            if (
                !string.IsNullOrEmpty(materialHandle)
                && string.Equals(old, materialHandle, StringComparison.OrdinalIgnoreCase)
            )
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            var record = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Material of " + layerName, // not translated: the name of an edit, read by programs
                old ?? string.Empty,
                materialName
            );
            return document.ApplyEdit("LAYER", new[] { record }, s =>
            {
                string handle = materialHandle;

                if (string.IsNullOrEmpty(handle))
                {
                    DxfDBDictionary materials = EnsureMaterialDictionary(s.Database);
                    handle =
                        materials != null && materials.Contains(materialName)
                            ? materials.GetAt(materialName)?.Handle
                            : null;
                }

                if (string.IsNullOrEmpty(handle))
                {
                    return;
                }

                DxfLayerTableRecord target = s.Database.LayerTable[layerName];
                target.Item.File.SetValues(
                    target.Item,
                    new[] { new KeyValuePair<int, string>(347, handle) },
                    LayerGroupOrder,
                    false
                );
            });
        }

        internal static DxfDBDictionary EnsureMaterialDictionary(DxfDatabase database)
        {
            DxfDBDictionary materials = database.MaterialDictionary;

            if (materials == null)
            {
                if (database.NamedObjectsDictionary == null)
                {
                    return null;
                }

                database.NamedObjectsDictionary.SetAt("ACAD_MATERIAL", new DxfDBDictionary());
                materials = database.MaterialDictionary;
            }

            if (materials != null)
            {
                foreach (string builtIn in new[] { "ByBlock", "ByLayer", "Global" })
                {
                    if (!materials.Contains(builtIn))
                    {
                        materials.Add(builtIn, "MATERIAL", b =>
                        {
                            b.Group(100, "AcDbMaterial");
                            b.Group(1, builtIn);
                            b.Group(2, string.Empty);
                        });
                    }
                }
            }

            return materials;
        }

        private static CadEditResult Refuse(string message) => CadEditResult.Refuse(message);
    }
}
