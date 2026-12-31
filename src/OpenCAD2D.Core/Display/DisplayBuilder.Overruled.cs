using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    internal sealed partial class DisplayBuilder
    {
        private CadDrawOverrules _overrules;

        // Set where Esc stopped an overrule, until the next list is begun.
        private bool _overruleStopped;

        /// <summary>What overrules the drawing of entities in the lists this builder makes; null for the lists of the objects themselves.</summary>
        internal CadDrawOverrules Overrules
        {
            get => _host != null ? _host.Overrules : _overrules;
            set => _overrules = value;
        }

        // Draws an entity as an overrule draws it; false where none does, so that it is drawn as it is. An entity that is not
        // shown (its own visibility, its layer off or frozen) is not asked, and neither is one of no drawing: a piece of a
        // dimension's or a multileader's picture, a scaled copy.
        private bool DrawOverruled(DxfEntity entity, Frame frame, DisplayList2 list, string forcedHandle, bool shown)
        {
            if (_overruleStopped || entity == null || frame.Depth > MaxDepth || string.IsNullOrEmpty(entity.Handle))
            {
                return false;
            }

            LayerSlot slot = LayerSlotOf(entity, frame);
            LayerState layer = slot.State;

            if ((layer != null && !layer.Visible) || (!shown && !entity.Visible) || HasNoAnnotationScale(entity))
            {
                return false;
            }

            var context = new CadOverruleContext
            {
                Document = _document,
                Database = _database,
                Model = frame.Matrix,
                InBlock = frame.Depth > 0,
                IsPlot = _isPlot,
            };
            CadDrawnParts drawn = Overrules.Draw(entity, context);
            _overruleStopped |= context.Stopped;

            if (drawn == null)
            {
                return false;
            }

            // Also where nothing of the object's own is drawn: turning its layer off takes away what the overrule drew.
            NoteLayer(slot);

            // What a tool draws is not told by the entity's layers: the run is drawn whole when a layer it read is switched.
            _runWhole = true;
            _runInexact = true;

            try
            {
                DrawParts(drawn.Parts, entity, frame, list, forcedHandle, shown);
            }
            finally
            {
                drawn.Done?.Invoke();
            }

            return true;
        }

        // The entity is the one overruled, whose handle what is drawn has; null for shapes of no object (a jig's, a
        // transient's), each of which is drawn as a preview is.
        private void DrawParts(
            IReadOnlyList<CadDrawnPart> parts,
            DxfEntity entity,
            Frame frame,
            DisplayList2 list,
            string forcedHandle,
            bool shown
        )
        {
            string handle = entity == null ? null : forcedHandle ?? frame.RootHandle ?? entity.Handle;

            foreach (CadDrawnPart part in parts)
            {
                try
                {
                    Frame under = part.Under is Affine2 moved ? frame.Under(moved) : frame;
                    DisplayClipRegion before = list.CurrentClip;

                    foreach (GeoPoint2[] ring in part.Clips ?? Array.Empty<GeoPoint2[]>())
                    {
                        list.PushClip(WorldRing(ring, frame.Matrix));
                    }

                    try
                    {
                        DrawPart(part, entity, under, list, forcedHandle, handle, shown);
                    }
                    finally
                    {
                        list.PopClip(before);
                    }
                }
                catch (Exception exception) when (!IsBuildCancellation(exception))
                {
                    // One shape that cannot be drawn never stops the others.
                }
            }
        }

        /// <summary>Draws shapes of no object, as <see cref="BuildLoose(IEnumerable{DxfEntity}, Affine2)"/> draws entities.</summary>
        internal IReadOnlyList<DisplayItem2> BuildParts(IReadOnlyList<CadDrawnPart> parts) =>
            Loose(Affine2.Identity, (root, list) =>
            {
                try
                {
                    DrawParts(parts, null, root, list, null, false);
                }
                finally
                {
                    ClearBuildCaches();
                }
            });

        private void DrawPart(
            CadDrawnPart part,
            DxfEntity entity,
            Frame frame,
            DisplayList2 list,
            string forcedHandle,
            string handle,
            bool shown
        )
        {
            if (entity != null && ReferenceEquals(part.Entity, entity))
            {
                DrawEntity(entity, frame, list, forcedHandle, shown);
                return;
            }

            if (part.Fill == null && part.Picture == null)
            {
                if (entity == null)
                {
                    Draw(part.Entity, frame, list, null);
                }
                else
                {
                    // A shape, or a copy of the object in another look, is drawn under the object's handle.
                    DrawEntity(part.Entity, frame, list, handle, true);
                }

                return;
            }

            // A fill or a picture may be on another layer than the object, whose change draws the object again too.
            LayerSlot slot = LayerSlotOf(part.Entity, frame);
            NoteLayer(slot);

            if (slot.State != null && !slot.State.Visible)
            {
                return;
            }

            DisplayStyle style = StyleOf(part.Entity, frame, slot.State);
            Affine2 m = frame.Matrix;

            if (part.Fill != null)
            {
                var ring = new double[part.Fill.Length];

                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    ring[i] = m.X(part.Fill[i], part.Fill[i + 1]);
                    ring[i + 1] = m.Y(part.Fill[i], part.Fill[i + 1]);
                }

                list.Add(new DisplayFill2(new[] { ring }, false, style, handle, slot.Shared));
                return;
            }

            double[] c = part.Corners;
            double x = m.X(c[0], c[1]);
            double y = m.Y(c[0], c[1]);

            list.Add(
                new DisplayImage2(
                    x,
                    y,
                    m.X(c[0] + c[2], c[1] + c[3]) - x,
                    m.Y(c[0] + c[2], c[1] + c[3]) - y,
                    m.X(c[0] + c[4], c[1] + c[5]) - x,
                    m.Y(c[0] + c[4], c[1] + c[5]) - y,
                    null,
                    false,
                    null,
                    string.Empty,
                    style,
                    handle,
                    slot.Shared
                )
                {
                    Picture = part.Picture,
                    PictureKey = part.PictureKey,
                }
            );
        }
    }
}
