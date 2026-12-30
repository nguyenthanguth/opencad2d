using System;
using System.Collections.Generic;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.GraphicsInterface
{
    // Where a tool's code is asked to draw.
    internal sealed class ShapeContext : Context
    {
        private readonly Database _database;
        private readonly bool _plot;
        private readonly bool _nested;
        private readonly ShapePicture _picture;

        internal ShapeContext(ShapePicture picture, Database database, bool plot, bool nested)
        {
            _picture = picture;
            _database = database;
            _plot = plot;
            _nested = nested;
        }

        // Looked up where first asked for: few drawings depend on the view.
        internal CadView View
        {
            get
            {
                Database shown = _database;

                // A referenced drawing is looked at where the drawing that references it is.
                while (shown.ReferencedBy != null)
                {
                    shown = shown.ReferencedBy;
                }

                return _view ??= Hosting.OverruleDraw.ViewOf(shown.Document);
            }
        }

        private CadView _view;

        internal bool IsDragged { get; set; }

        internal double PixelsPerUnit => View?.PixelsPerUnit > 0.0 ? View.PixelsPerUnit : 1.0;

        public override Database Database => _database;

        public override bool IsPlotGeneration => _plot;

        public override bool IsPostScriptOut => false;

        public override bool IsBoundaryClipping => _picture.Clips.Count > 0;

        public override bool IsNesting => _nested;
    }

    // The overrules that take an object, the first asked first; where the one now asked stands.
    internal sealed class OverruleChain
    {
        private readonly IReadOnlyList<DrawableOverrule> _overrules;
        private readonly Drawable _subject;
        private int _at;

        internal OverruleChain(IReadOnlyList<DrawableOverrule> overrules, Drawable subject)
        {
            _overrules = overrules;
            _subject = subject;
        }

        // The next overrule for a call of the base about an object; null where the object's own drawing is next. Enter and
        // Leave stand around the call of the one given.
        internal DrawableOverrule Next(Drawable drawable) =>
            ReferenceEquals(drawable, _subject) && _at + 1 < _overrules.Count ? _overrules[_at + 1] : null;

        internal void Enter() => _at++;

        internal void Leave() => _at--;
    }

    // What a DrawJig, an overrule and a drawable of a tool draw with.
    internal sealed class ShapeWorldDraw : WorldDraw
    {
        private readonly ShapeGeometry _geometry;

        internal ShapeWorldDraw(ShapePicture picture, ShapeTraits traits, ShapeContext context)
        {
            _geometry = new ShapeGeometry(picture, traits, context);
            Traits = traits;
            Context = context;
        }

        internal ShapeTraits Traits { get; }

        internal OverruleChain Chain { get; set; }

        public override bool IsDragging => ((ShapeContext)Context).IsDragged;

        public override GraphicsInterface.Geometry RawGeometry => _geometry;

        public override WorldGeometry Geometry => _geometry;

        public override SubEntityTraits SubEntityTraits => Traits;

        public override Context Context { get; }

        public override RegenType RegenType => RegenType.StandardDisplay;

        public override bool RegenAbort => _geometry.Aborted;

        public override int NumberOfIsolines => 8;

        public override double Deviation(DeviationType deviationType, Point3d pointOnCurve) =>
            0.2 / ((ShapeContext)Context).PixelsPerUnit;
    }

    internal sealed class ShapeViewportDraw : ViewportDraw
    {
        private readonly ShapeViewportGeometry _geometry;
        private readonly ShapeContext _context;

        internal ShapeViewportDraw(ShapePicture picture, ShapeTraits traits, ShapeContext context)
        {
            _geometry = new ShapeViewportGeometry(new ShapeGeometry(picture, traits, context), context);
            _context = context;
            Traits = traits;
            Viewport = new ShapeViewport(context.View);
        }

        internal ShapeTraits Traits { get; }

        internal OverruleChain Chain { get; set; }

        public override bool IsDragging => _context.IsDragged;

        public override GraphicsInterface.Geometry RawGeometry => _geometry;

        public override ViewportGeometry Geometry => _geometry;

        public override SubEntityTraits SubEntityTraits => Traits;

        public override Context Context => _context;

        public override RegenType RegenType => RegenType.StandardDisplay;

        public override bool RegenAbort => _geometry.Inner.Aborted;

        public override int NumberOfIsolines => 8;

        public override double Deviation(DeviationType deviationType, Point3d pointOnCurve) =>
            0.2 / _context.PixelsPerUnit;

        public override Viewport Viewport { get; }

        public override ObjectId ViewportObjectId => ObjectId.Null;

        public override int SequenceNumber => 0;
    }

    // The view the app shows, in plan; a unit a pixel where no window shows the drawing.
    internal sealed class ShapeViewport : Viewport
    {
        private readonly CadView _view;

        internal ShapeViewport(CadView view) => _view = view;

        private Point3d Centre => _view == null ? Point3d.Origin : new Point3d(_view.CenterX, _view.CenterY, 0.0);

        private double Pixels => _view?.PixelsPerUnit ?? 1.0;

        public override int AcadWindowId => 2;

        public override bool IsPerspective => false;

        public override Point3d CameraTarget => Centre;

        public override Point3d CameraLocation => Centre + Vector3d.ZAxis;

        public override Vector3d CameraUpVector => Vector3d.YAxis.RotateBy(-(_view?.Twist ?? 0.0), Vector3d.ZAxis);

        public override Extents2d DeviceContextViewportCorners =>
            new(new Point2d(0.0, 0.0), new Point2d(_view?.Width ?? 0.0, _view?.Height ?? 0.0));

        public override Point2d GetNumPixelsInUnitSquare(Point3d givenWorldPoint) => new(Pixels, Pixels);

        public override double LinetypeScaleMultiplier => 1.0;

        public override double LinetypeGenerationCriteria => 3.0 / Pixels;

        public override Matrix3d WorldToEyeTransform => Matrix3d.Identity;

        public override Matrix3d EyeToWorldTransform => Matrix3d.Identity;

        public override Matrix3d ModelToEyeTransform => Matrix3d.Identity;

        public override Matrix3d EyeToModelTransform => Matrix3d.Identity;

        public override Point3d DoPerspective(Point3d value) => value;

        public override Point3d DoInversePerspective(Point3d value) => value;
    }
}
