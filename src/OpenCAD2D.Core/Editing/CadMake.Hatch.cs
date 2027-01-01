using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The edit of <see cref="CadMake"/> that makes a hatch from objects of the drawing, read in the drawing.</summary>
    public static partial class CadMake
    {
        /// <summary>
        /// Makes a hatch of the area the objects of some handles enclose, as the MCP server's <c>add_hatch</c> makes it from the
        /// same handles in a file: the outlines are read by <see cref="CadHatchOutlines"/>, the hatch is copied into the layout with
        /// its layer, colour and linetype, and a layer the drawing lacks is made. One undo step.
        /// </summary>
        private static IReadOnlyList<string> HatchFromHandles(CadDocument document, CadMakeArgs args)
        {
            List<string> handles = args.Texts("handles").Select(h => h?.Trim()).ToList();

            if (handles.Count == 0 || handles.Any(string.IsNullOrEmpty))
            {
                throw new ArgumentException("Give the handles of the objects to hatch inside.");
            }

            CadHatchOutlines.NotTwice(handles);
            string layout = args.Text("layout");
            bool model =
                string.IsNullOrWhiteSpace(layout) || string.Equals(layout, "Model", StringComparison.OrdinalIgnoreCase);
            CadSpace space = model ? document.ModelSpace : Layout(document, layout.Trim());
            List<(GeoPoint2[] Points, double[] Bulges, object[] Edges)> loops = CadHatchOutlines.FromHandles(
                handles,
                space.Name,
                handle =>
                {
                    DxfEntity entity = document.FindEntity(handle);
                    return entity == null || entity.IsErased ? null : entity;
                },
                handle => ReferenceEquals(document.FindSpace(handle), space)
            );
            DxfHatch hatch = CadHatchOutlines.Hatch(
                loops,
                args.Text("pattern"),
                args.Number("scale") ?? 1.0,
                (args.Number("angle") ?? 0.0) * Math.PI / 180.0,
                CadHeaderDefaults.MeasurementOf(document.Database)
            );

            string layer = args.Text("layer");
            string targetLayer;

            if (string.IsNullOrEmpty(layer))
            {
                targetLayer = document.Database.Clayer;
            }
            else
            {
                string trimmed = layer.Trim();

                if (!CadLayerEditor.IsLayerName(trimmed))
                {
                    throw new ArgumentException("\"" + trimmed + "\" is an invalid layer name.");
                }

                targetLayer = trimmed;
            }

            if (!string.IsNullOrEmpty(targetLayer))
            {
                hatch.Layer = targetLayer;
            }

            if (args.Number("color").HasValue)
            {
                double color = args.Number("color").Value;

                if (
                    double.IsNaN(color)
                    || double.IsInfinity(color)
                    || color < 0.0
                    || color > 256.0
                    || color != Math.Floor(color)
                )
                {
                    throw new ArgumentException("The colour index is a whole number from 0 to 256.");
                }

                hatch.ColorIndex = (int)color;
            }

            if (!string.IsNullOrEmpty(args.Text("linetype")))
            {
                hatch.Linetype = args.Text("linetype");
            }

            // The hatch is copied into the drawing from a small drawing of its own, as the server copies any object it is given, so
            // that the drawing's own records of the linetype and the layer are the ones kept.
            var batch = new DxfDatabase("AC1027");
            string linetype = hatch.Linetype;

            if (
                !string.IsNullOrEmpty(linetype)
                && !string.Equals(linetype, "BYLAYER", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(linetype, "BYBLOCK", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(linetype, "CONTINUOUS", StringComparison.OrdinalIgnoreCase)
            )
            {
                if (!CadLinetypes.CanBeGiven(document.Database, linetype))
                {
                    throw new ArgumentException("The drawing has no linetype " + linetype + ".");
                }

                batch.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = linetype });
            }

            batch.ModelSpace.AppendEntity(hatch);
            string made = null;
            CadEditResult result = document.ApplyEdit(Step, Array.Empty<CadEditRecord>(), scope =>
            {
                // A layer the drawing lacks is made by the copy; the layer box and the Layer manager are told.
                bool newLayer =
                    !string.IsNullOrEmpty(hatch.Layer) && !scope.Document.Database.LayerTable.Has(hatch.Layer);
                DxfEntity copy = batch.WblockCloneObjects(new DxfEntity[] { hatch }, space.Block)[0];

                if (string.IsNullOrEmpty(copy.Handle) || copy.IsErased)
                {
                    throw new InvalidOperationException("The drawing did not take the hatch."); // not translated: what the MCP server and Remote read
                }

                scope.Added(space, copy);
                made = copy.Handle;

                if (newLayer)
                {
                    scope.Record(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Layer", null, hatch.Layer)
                        {
                            AddsLayer = true,
                        }
                    );
                }
            });
            Check(result);
            return new[] { made };
        }
    }
}
