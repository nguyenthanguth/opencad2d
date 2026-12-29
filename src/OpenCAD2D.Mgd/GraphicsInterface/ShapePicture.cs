using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.GraphicsInterface
{
    // What tools' code asked to have drawn, in the order asked: entities of no drawing or of the drawing, fills and
    // pictures, each under a transformation and within clip rings. Nothing here is put into the drawing.
    internal sealed class ShapePicture
    {
        private readonly List<CadDrawnPart> _parts = new();

        // What was put on new entities to show them, taken off again once they are drawn.
        private readonly List<Action> _undo = new();

        internal ShapePicture(DxfDatabase drawing, DxfEntity target = null)
        {
            Drawing = drawing;
            Target = target;
        }

        internal DxfDatabase Drawing { get; }

        // The object an overrule draws; null for a jig and a transient.
        internal DxfEntity Target { get; }

        internal IReadOnlyList<CadDrawnPart> Parts => _parts;

        // Whether the object's own drawing is among the parts.
        internal bool HasOwn { get; private set; }

        internal IReadOnlyList<GeoPoint2[]> Clips { get; set; } = Array.Empty<GeoPoint2[]>();

        internal void Add(Entity entity) => Add(entity, Matrix3d.Identity);

        // An entity of a tool, as it is now: a new one that changes after is drawn as it was.
        internal void Add(Entity entity, Matrix3d under)
        {
            int before = _undo.Count;

            foreach (DxfEntity part in entity.Shown(Drawing, _undo))
            {
                // A copy of an insert in no drawing would lose its block.
                Place(entity.Database == null && part is not DxfBlockReference ? (DxfEntity)part.Clone() : part, under);
            }

            if (entity.Database == null && entity.Dxf is not DxfBlockReference)
            {
                Restore(before);
            }
        }

        // An entity made here for one shape, drawn as it is.
        internal void Place(DxfEntity part, Matrix3d under)
        {
            if (!InPlan(under))
            {
                part = (DxfEntity)part.Clone();
                part.TransformBy(Wrapping.To(under));
                under = Matrix3d.Identity;
            }

            _parts.Add(
                new CadDrawnPart
                {
                    Entity = part,
                    Under = under == Matrix3d.Identity ? null : CadPreview.Flat(Wrapping.To(under)),
                    Clips = Clips,
                }
            );
        }

        // The object's own drawing, or a copy of it in another look.
        internal void Own(DxfEntity entity, Matrix3d under)
        {
            HasOwn = true;
            Place(entity, under);
        }

        internal void Fill(double[] ring, DxfEntity styled) =>
            _parts.Add(
                new CadDrawnPart
                {
                    Entity = styled,
                    Fill = ring,
                    Clips = Clips,
                }
            );

        internal void Picture(byte[] picture, string key, double[] corners, DxfEntity styled) =>
            _parts.Add(
                new CadDrawnPart
                {
                    Entity = styled,
                    Picture = picture,
                    PictureKey = key,
                    Corners = corners,
                    Clips = Clips,
                }
            );

        // A part another picture made for an object: its own drawing stands for the object here.
        internal void Take(CadDrawnPart part, Entity entity)
        {
            if (part.Entity == entity.Dxf && part.Fill == null && part.Picture == null)
            {
                int before = _parts.Count;
                Add(entity, part.Under is Affine2 moved ? Plane(moved) : Matrix3d.Identity);

                for (int i = before; i < _parts.Count; i++)
                {
                    _parts[i].Clips = part.Clips;
                }
            }
            else
            {
                _parts.Add(part);
            }
        }

        private static Matrix3d Plane(Affine2 m) =>
            new(new[] { m.A, m.C, 0.0, m.E, m.B, m.D, 0.0, m.F, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 1.0 });

        internal IReadOnlyList<DisplayItem2> Items(DisplayBuilder builder)
        {
            IReadOnlyList<DisplayItem2> items = builder.BuildParts(_parts);
            Done();
            return items;
        }

        internal void Done() => Restore(0);

        // The last put on first, so that an entity shown twice ends with what it had.
        private void Restore(int from)
        {
            for (int i = _undo.Count - 1; i >= from; i--)
            {
                _undo[i]();
                _undo.RemoveAt(i);
            }
        }

        private static bool InPlan(Matrix3d m) =>
            Math.Abs(m[2, 0]) <= 1e-9
            && Math.Abs(m[2, 1]) <= 1e-9
            && Math.Abs(m[0, 2]) <= 1e-9
            && Math.Abs(m[1, 2]) <= 1e-9
            && m[2, 2] > 0.0;
    }
}
