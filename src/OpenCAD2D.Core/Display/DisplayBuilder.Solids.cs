using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>3DSOLIDs, bodies and surfaces, drawn by their edges and isolines as AutoCAD's 2D Wireframe draws them.</summary>
    internal sealed partial class DisplayBuilder
    {
        // ISOLINES is of the drawing shown, not of one referenced or of the copy a preview draws.
        private int SolidIsolines
        {
            get
            {
                DisplayBuilder root = this;

                while (root._host != null)
                {
                    root = root._host;
                }

                return CadSolids.IsolinesOf(root._document?.Database ?? root._database);
            }
        }

        private void DrawSolid(
            DxfUnknownEntity body,
            Frame frame,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            CadSolids.Wires wires = CadSolids.Of(body, SolidIsolines);
            GeoTransform3 projection = frame.Depth == 0 ? _projection : null;
            Affine2 under = projection == null ? frame.Matrix : Affine2.Identity;
            _inBlock = frame.Depth > 0;
            AddWires(wires.EdgeShapes, frame, under, projection, list, style, handle, layerName);
            int isolines = list.Count;
            AddWires(wires.IsolineShapes, frame, under, projection, list, style, handle, layerName);
            _inBlock = false;

            // Object snaps take the edges and not the isolines, as AutoCAD's do.
            for (int k = isolines; k < list.Count; k++)
            {
                list.Items[k].IsIsoline = true;
            }

            // The extents are those of the faces, which the wires may not reach: a sphere at ISOLINES 0 draws nothing.
            if (projection == null && wires.Read.Extents is GeoAabb3 box)
            {
                NoteBoxZ(box, frame);
                list.AddHiddenBounds(handle, PlanOf(box, frame));
            }
        }

        private void AddWires(
            KeyValuePair<DxfCurve, object>[] shapes,
            Frame frame,
            Affine2 under,
            GeoTransform3 projection,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            foreach (KeyValuePair<DxfCurve, object> wire in shapes)
            {
                int before = list.Count;
                NoteShapeZ(wire.Value, frame);
                AddShape(Projected(wire.Value, projection), under, list, style, handle, layerName, false, false);

                // An elliptical arc is read as a spline: its ellipse gives CEN and QUA, as that of an ELLIPSE entity does.
                if (wire.Key is DxfEllipse ellipse && list.Count > before)
                {
                    var meta = new DisplaySnapMeta { Ellipse = BuildSnapEllipse(ellipse, under, projection) };

                    for (int k = before; k < list.Count; k++)
                    {
                        if (list.Items[k] is DisplayPolyline2 chain)
                        {
                            chain.SnapMeta = meta;
                        }
                    }
                }
            }
        }

        private static DisplayBox PlanOf(GeoAabb3 box, Frame frame)
        {
            GeoTransform3 tilted = frame.Transform3D;

            if (tilted == null)
            {
                return frame.Matrix.Transform(new DisplayBox(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y));
            }

            GeoAabb3 placed = box.TransformBy(tilted);
            return new DisplayBox(placed.Min.X, placed.Min.Y, placed.Max.X, placed.Max.Y);
        }
    }
}
