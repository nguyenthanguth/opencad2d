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

            // In a reference that is tilted, or seen through a viewport with a 3D view, a solid is not seen from above.
            if (frame.Depth > 0 && frame.Transform3D != null)
            {
                Seen(frame.Transform3D, ref under, out projection);
            }

            _inBlock = frame.Depth > 0;
            _turnFrame = _inBlock ? frame : null;
            AddWires(wires.EdgeShapes, null, frame, under, projection, list, style, handle, layerName);

            // An apex has no line of its own, and is not plotted: END and NEA take it, as AutoCAD's do at ISOLINES 0 too, and MID
            // does not of a sampled curve.
            foreach (GeoPoint3 apex in wires.Apexes)
            {
                GeoPoint3 seen = projection == null ? apex : projection.Transform(apex);
                double x = under.X(seen.X, seen.Y);
                double y = under.Y(seen.X, seen.Y);
                list.Add(
                    new DisplayPolyline2(x, y, x, y, style, handle, layerName) { IsSampled = true, IsNotPlotted = true }
                );
            }

            AddWires(
                wires.IsolineShapes,
                wires.IsolineCentres,
                frame,
                under,
                projection,
                list,
                style,
                handle,
                layerName
            );
            _inBlock = false;
            _turnFrame = null;

            // The extents are those of the faces, which the wires may not reach: a sphere at ISOLINES 0 draws nothing.
            if ((frame.Depth > 0 || projection == null) && wires.Read.Extents is GeoAabb3 box)
            {
                NoteBoxZ(box, frame);
                list.AddHiddenBounds(handle, PlanOf(box, frame));
            }
        }

        // What a transformation shows of space from above, as a turn, which keeps a circle a circle, and what the plan does after it.
        private static void Seen(GeoTransform3 whole, ref Affine2 under, out GeoTransform3 turn)
        {
            var x = new GeoVector3(whole[0, 0], whole[0, 1], whole[0, 2]);
            var y = new GeoVector3(whole[1, 0], whole[1, 1], whole[1, 2]);
            double a = x.Length;
            GeoVector3 u = a > 0.0 ? x / a : default;
            double b = y.DotProduct(u);
            GeoVector3 rest = y - u * b;
            double d = rest.Length;
            turn = null;

            // A reference scaled to nothing stays what its plan makes of it.
            if (!(a > 0.0) || !(d > 0.0))
            {
                return;
            }

            GeoVector3 v = rest / d;
            GeoVector3 w = u.CrossProduct(v);
            turn = new GeoTransform3(
                new double[4, 4]
                {
                    { u.X, u.Y, u.Z, 0.0 },
                    { v.X, v.Y, v.Z, 0.0 },
                    { w.X, w.Y, w.Z, 0.0 },
                    { 0.0, 0.0, 0.0, 1.0 },
                }
            );
            under = new Affine2(a, b, 0.0, d, whole[0, 3], whole[1, 3]);
        }

        // The edges of a body, or with a centre for each its isolines, which object snaps do not take, as AutoCAD's do not, but
        // for the centre of the sphere or the torus one lies on.
        private void AddWires(
            KeyValuePair<DxfCurve, object>[] shapes,
            GeoPoint3?[] centres,
            Frame frame,
            Affine2 under,
            GeoTransform3 projection,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            for (int i = 0; i < shapes.Length; i++)
            {
                KeyValuePair<DxfCurve, object> wire = shapes[i];
                int before = list.Count;
                NoteShapeZ(wire.Value, frame);

                // Each wire has its dashes laid out along it, as a line or a circle of its own has.
                if (style.Dashes != null)
                {
                    _placing.Clear();
                    list.BeginCapture(_placing);
                }

                try
                {
                    AddShape(Projected(wire.Value, projection), under, list, style, handle, layerName, false, false);
                }
                finally
                {
                    if (style.Dashes != null)
                    {
                        list.EndCapture();
                    }
                }

                if (style.Dashes != null)
                {
                    PlaceDashes(wire.Key, list, style);
                }

                if (centres != null)
                {
                    DisplaySnapMeta centre = null;

                    if (centres[i] is GeoPoint3 at)
                    {
                        at = projection == null ? at : projection.Transform(at);
                        centre = new DisplaySnapMeta
                        {
                            GeometricCenter = new GeoPoint2(under.X(at.X, at.Y), under.Y(at.X, at.Y)),
                        };
                    }

                    for (int k = before; k < list.Count; k++)
                    {
                        list.Items[k].IsIsoline = true;
                        list.Items[k].SnapMeta = centre;
                    }
                }
                // An elliptical arc is read as a spline: its ellipse gives CEN and QUA, as that of an ELLIPSE entity does.
                else if (wire.Key is DxfEllipse ellipse && list.Count > before)
                {
                    var meta = new DisplaySnapMeta { Ellipse = BuildSnapEllipse(ellipse, under, projection) };
                    meta.Ellipse.HasNoQuadrants = !IsUniform(_turnFrame);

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
