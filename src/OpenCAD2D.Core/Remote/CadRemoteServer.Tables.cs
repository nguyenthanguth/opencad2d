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

        private static JsonObject CurrentLayer(CadDocument document, string name)
        {
            if (name != null)
            {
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

            if (!CadLayerEditor.IsLayerName(name))
            {
                throw new Refusal("\"" + name + "\" is an invalid layer name.");
            }

            if (document.Database.LayerTable.Has(name) || !added.Add(name))
            {
                throw new Refusal("Layer \"" + name + "\" already exists.");
            }

            CheckLook(document, look, linetypesAdded);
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

            if (string.IsNullOrEmpty(name) || !document.Database.LayerTable.Has(name))
            {
                throw new Refusal("The drawing " + document.Title + " has no layer \"" + name + "\".");
            }

            DxfLayerTableRecord layer = document.Database.LayerTable[name];

            if (
                look.GetBool("frozen")
                && !layer.IsFrozen
                && string.Equals(layer.Name, document.Database.Clayer, StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new Refusal("Cannot freeze layer \"" + layer.Name + "\".  It is the CURRENT layer.");
            }

            CheckLook(document, look, linetypesAdded, layer);
            planned.Add(
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer " + layer.Name, null, "Modified")
                {
                    IsLayerLook = true,
                }
            );
            return new Step { Kind = StepKind.ModifyLayer, Layer = look };
        }

        /// <summary>
        /// Refuses a look the drawing cannot give a layer, in words, before anything is applied: its linetype is one the drawing has
        /// or the same commit adds, and its colour and lineweight are valid for a layer in this drawing's version.
        /// </summary>
        private static void CheckLook(
            CadDocument document,
            JsonObject look,
            HashSet<string> linetypesAdded,
            DxfLayerTableRecord existing = null
        )
        {
            string linetype = (look.GetString("linetype") ?? "Continuous").Trim();

            if (
                linetype.Length == 0
                || string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(linetype, "ByBlock", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new Refusal("A layer's linetype is one of the drawing's linetypes, not ByLayer or ByBlock.");
            }

            if (!document.Database.LinetypeTable.Has(linetype) && !linetypesAdded.Contains(linetype))
            {
                throw new Refusal("The linetype " + linetype + " is not in the drawing " + document.Title + ".");
            }

            object rawTrueColor = look.Get("trueColor");

            if (rawTrueColor != null)
            {
                if (!(rawTrueColor is long rgb) || rgb < 0 || rgb > 0xFFFFFF)
                {
                    throw new Refusal("A layer's true colour is a 24-bit RGB integer from 0 to 16777215.");
                }

                if (string.CompareOrdinal(document.Database.Version, "AC1018") < 0)
                {
                    throw new Refusal(
                        "A drawing older than AutoCAD 2004 has no true colours: pick a colour of the index."
                    );
                }
            }
            else
            {
                object rawColorIndex = look.Get("colorIndex");

                if (rawColorIndex != null && (!(rawColorIndex is long index) || index < 1 || index > 255))
                {
                    throw new Refusal("A layer's colour is 1 to 255.");
                }
            }

            object rawLineWeight = look.Get("lineWeight");

            if (rawLineWeight != null)
            {
                if (!(rawLineWeight is long weight) || weight < int.MinValue || weight > int.MaxValue)
                {
                    throw new Refusal(
                        "A layer's lineweight is Default or one of AutoCAD's widths, not ByLayer or ByBlock."
                    );
                }

                var lineWeight = (DxfLineWeight)(int)weight;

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
                    throw new Refusal(
                        "A layer's lineweight is Default or one of AutoCAD's widths, not ByLayer or ByBlock."
                    );
                }
            }
        }

        private static void WriteLayer(CadDocument document, CadEditScope scope, Step step)
        {
            JsonObject look = step.Layer;
            string name = look.GetString("name").Trim();

            if (step.Kind == StepKind.AddLayer)
            {
                // A layer made in code takes its look before it is added.
                var layer = new DxfLayerTableRecord { Name = name };
                WriteLook(document.Database, layer, look, markOverrides: false);
                document.Database.LayerTable.Add(layer);
                layer.Description = look.GetString("description") ?? string.Empty;
                scope.Record(
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, name)
                    {
                        AddsLayer = true,
                    }
                );
                return;
            }

            DxfLayerTableRecord existing = document.Database.LayerTable[name];
            WriteLook(document.Database, existing, look, markOverrides: true);
            string description = look.GetString("description") ?? string.Empty;

            if (!string.Equals(existing.Description ?? string.Empty, description, StringComparison.Ordinal))
            {
                existing.Description = description;
                CadXrefLayers.Mark(existing, CadXrefLayers.Description);
            }
        }

        private static void WriteLook(
            DxfDatabase database,
            DxfLayerTableRecord layer,
            JsonObject look,
            bool markOverrides
        )
        {
            DxfColor nextColor;

            if (look.Get("trueColor") != null)
            {
                int rgb = (int)look.GetLong("trueColor");
                nextColor = DxfColor.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            }
            else
            {
                nextColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)look.GetLong("colorIndex", 7));
            }

            if (!markOverrides || layer.Color.ToString() != nextColor.ToString())
            {
                layer.Color = nextColor;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Color);
                }
            }

            string rawLinetype = (look.GetString("linetype") ?? "Continuous").Trim();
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

            var nextWeight = (DxfLineWeight)look.GetLong("lineWeight", (long)DxfLineWeight.ByLineWeightDefault);

            if (!markOverrides || layer.LineWeight != nextWeight)
            {
                layer.LineWeight = nextWeight;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.LineWeight);
                }
            }

            bool nextOff = !look.GetBool("on", true);

            if (!markOverrides || layer.IsOff != nextOff)
            {
                layer.IsOff = nextOff;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Off);
                }
            }

            bool nextFrozen = look.GetBool("frozen");

            if (!markOverrides || layer.IsFrozen != nextFrozen)
            {
                layer.IsFrozen = nextFrozen;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Frozen);
                }
            }

            bool nextLocked = look.GetBool("locked");

            if (!markOverrides || layer.IsLocked != nextLocked)
            {
                layer.IsLocked = nextLocked;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Locked);
                }
            }

            bool nextPlottable = look.GetBool("plottable", true);

            if (!markOverrides || layer.IsPlottable != nextPlottable)
            {
                layer.IsPlottable = nextPlottable;

                if (markOverrides)
                {
                    CadXrefLayers.Mark(layer, CadXrefLayers.Plot);
                }
            }
        }
    }
}
