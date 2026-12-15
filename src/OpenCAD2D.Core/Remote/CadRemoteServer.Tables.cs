using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>The layers and the layouts of a drawing, read and set from outside.</summary>
    public sealed partial class CadRemoteServer
    {
        private static JsonObject Layers(CadDocument document)
        {
            var layers = new JsonArray();

            foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
            {
                var json = new JsonObject()
                    .Set("name", layer.Name)
                    .Set("on", !layer.IsOff)
                    .Set("frozen", layer.IsFrozen)
                    .Set("locked", layer.IsLocked)
                    .Set("plottable", layer.IsPlottable)
                    .Set("colorIndex", (long)layer.ColorIndex)
                    .Set("linetype", layer.LinetypeName)
                    .Set("lineWeight", (long)layer.LineWeight)
                    .Set("description", layer.Description);

                if (layer.TrueColor.HasValue)
                {
                    json.Set("trueColor", (long)layer.TrueColor.Value);
                }

                layers.Add(json);
            }

            return new JsonObject().Set("layers", layers);
        }

        private JsonObject CurrentLayer(CadDocument document, string name)
        {
            if (name != null)
            {
                RefuseIfBusyUnlessRunOwns(document, "The current layer was not changed.");
                CadEditResult result = CadLayerEditor.SetCurrent(document, name);

                if (!result.Succeeded)
                {
                    throw new Refusal(result.Message);
                }
            }

            return new JsonObject().Set("name", document.Database.Clayer);
        }

        private static JsonObject Extents(CadDocument document)
        {
            GeoPoint3 least = document.Database.Extmin;
            GeoPoint3 greatest = document.Database.Extmax;
            return new JsonObject()
                .Set("min", new JsonObject().Set("x", least.X).Set("y", least.Y).Set("z", least.Z))
                .Set("max", new JsonObject().Set("x", greatest.X).Set("y", greatest.Y).Set("z", greatest.Z));
        }

        private static JsonObject Layouts(CadDocument document)
        {
            var names = new JsonArray();

            foreach (CadSpace space in document.Spaces.Where(s => !s.IsBlockEditor))
            {
                names.Add(space.Name);
            }

            return new JsonObject().Set("layouts", names);
        }

        private JsonObject CurrentLayout(CadDocument document, string name)
        {
            if (name != null)
            {
                CadSpace space = SpaceNamed(document, name);
                RefuseIfBusy(document, _host.SessionOf(document), "The layout was not switched.");

                if (!ReferenceEquals(document, _host.ActiveDocument))
                {
                    _host.Activate(document);
                }

                CadEditResult result = document.ShowSpace(space);

                if (!result.Succeeded)
                {
                    throw new Refusal(result.Message);
                }
            }

            return new JsonObject().Set("name", (document.CurrentSpace ?? document.ModelSpace).Name);
        }

        // ---- Layers in a commit --------------------------------------------------------------------------------------

        private static Step PlanNewLayer(
            CadDocument document,
            JsonObject look,
            HashSet<string> added,
            HashSet<string> linetypesAdded
        )
        {
            string name = look?.GetString("name")?.Trim();

            if (!string.IsNullOrEmpty(name) && added.Contains(name))
            {
                throw new Refusal("Layer \"" + name + "\" already exists.");
            }

            DxfColor color = ParseLayerColor(look);
            DxfLineWeight lineWeight = ParseLayerLineWeight(look, DxfLineWeight.ByLineWeightDefault);
            string refused = CadTableRecords.CheckLayer(
                document,
                add: true,
                name,
                color,
                look?.GetString("linetype"),
                lineWeight,
                look != null && look.GetBool("frozen"),
                linetypesAdded
            );

            if (refused != null)
            {
                throw new Refusal(refused);
            }

            added.Add(name);
            return new Step { Kind = StepKind.AddLayer, Layer = look };
        }

        private static Step PlanLayerLook(
            CadDocument document,
            JsonObject look,
            List<CadEditRecord> planned,
            HashSet<string> linetypesAdded
        )
        {
            string name = look?.GetString("name")?.Trim();
            DxfLayerTableRecord existing =
                !string.IsNullOrEmpty(name) && document.Database.LayerTable.Has(name)
                    ? document.Database.LayerTable[name]
                    : null;
            DxfColor color = ParseLayerColor(look, existing?.Color);
            DxfLineWeight lineWeight = ParseLayerLineWeight(
                look,
                existing != null ? existing.LineWeight : DxfLineWeight.ByLineWeightDefault
            );
            string refused = CadTableRecords.CheckLayer(
                document,
                add: false,
                name,
                color,
                look?.GetString("linetype") ?? existing?.LinetypeName,
                lineWeight,
                look != null && look.GetBool("frozen", existing != null && existing.IsFrozen),
                linetypesAdded
            );

            if (refused != null)
            {
                throw new Refusal(refused);
            }

            planned.Add(
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer " + existing.Name, null, "Modified")
                {
                    IsLayerLook = true,
                }
            );
            return new Step { Kind = StepKind.ModifyLayer, Layer = look };
        }

        /// <summary>
        /// Parses and bounds-checks the JSON colour fields of a layer request before handing them to <see cref="CadTableRecords.CheckLayer"/>.
        /// A request that names neither colour field gives <paramref name="fallback"/> where there is one (the layer's own
        /// colour on a modify), colour 7 where there is not.
        /// </summary>
        private static DxfColor ParseLayerColor(JsonObject look, DxfColor fallback = null)
        {
            if (fallback != null && look?.Get("trueColor") == null && look?.Get("colorIndex") == null)
            {
                return fallback;
            }

            object rawTrueColor = look?.Get("trueColor");

            if (rawTrueColor != null)
            {
                if (!(rawTrueColor is long rgb) || rgb < 0 || rgb > 0xFFFFFF)
                {
                    throw new Refusal("A layer's true colour is a 24-bit RGB integer from 0 to 16777215.");
                }

                return DxfColor.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            }

            object rawColorIndex = look?.Get("colorIndex");

            if (rawColorIndex != null && (!(rawColorIndex is long index) || index < 1 || index > 255))
            {
                throw new Refusal("A layer's colour is 1 to 255.");
            }

            return DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(look?.GetLong("colorIndex", 7) ?? 7));
        }

        /// <summary>Parses and bounds-checks the JSON lineweight field of a layer request before handing it to <see cref="CadTableRecords.CheckLayer"/>.</summary>
        private static DxfLineWeight ParseLayerLineWeight(JsonObject look, DxfLineWeight fallback)
        {
            object rawLineWeight = look?.Get("lineWeight");

            if (rawLineWeight == null)
            {
                return fallback;
            }

            if (!(rawLineWeight is long weight) || weight < int.MinValue || weight > int.MaxValue)
            {
                throw new Refusal(
                    "A layer's lineweight is Default or one of AutoCAD's widths, not ByLayer or ByBlock."
                );
            }

            return (DxfLineWeight)(int)weight;
        }

        private static void WriteLayer(CadDocument document, CadEditScope scope, Step step)
        {
            JsonObject look = step.Layer;

            // A modify leaves what the request omits as the layer has it; an add gives an omitted property its default.
            DxfLayerTableRecord existing =
                step.Kind == StepKind.ModifyLayer ? document.Database.LayerTable[look.GetString("name").Trim()] : null;
            CadTableRecords.WriteLayer(
                document,
                scope,
                step.Kind == StepKind.AddLayer,
                look.GetString("name"),
                ParseLayerColor(look, existing?.Color),
                look.GetString("linetype") ?? existing?.LinetypeName ?? "Continuous",
                ParseLayerLineWeight(look, existing?.LineWeight ?? DxfLineWeight.ByLineWeightDefault),
                look.GetBool("on", existing == null || !existing.IsOff),
                look.GetBool("frozen", existing != null && existing.IsFrozen),
                look.GetBool("locked", existing != null && existing.IsLocked),
                look.GetBool("plottable", existing == null || existing.IsPlottable),
                look.GetString("description") ?? existing?.Description ?? string.Empty
            );
        }
    }
}
