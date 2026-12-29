using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A part of a circle, counter-clockwise from its start angle to its end angle, as AutoCAD's <c>Arc</c>: one of radius
    /// 10 from 0 to half a turn is 31.415926535897931 long. Where the two angles are the same it has no length.
    /// </summary>
    public class Arc : Curve
    {
        /// <summary>Makes an arc of radius 0 at the origin, in no drawing.</summary>
        public Arc()
            : base(new DxfArc { Radius = 0.0 }) { }

        /// <summary>Makes an arc in the plane of the Z axis, in no drawing.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="radius">The radius; below 0 makes 0.</param>
        /// <param name="startAngle">Radians from the X axis.</param>
        /// <param name="endAngle">Radians from the X axis.</param>
        public Arc(Point3d center, double radius, double startAngle, double endAngle)
            : this(center, Vector3d.ZAxis, radius, startAngle, endAngle) { }

        /// <summary>Makes an arc, in no drawing.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="normal">The normal of its plane.</param>
        /// <param name="radius">The radius; below 0 makes 0.</param>
        /// <param name="startAngle">Radians from the X axis of the plane.</param>
        /// <param name="endAngle">Radians from the X axis of the plane.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a normal of no length.</exception>
        public Arc(Point3d center, Vector3d normal, double radius, double startAngle, double endAngle)
            : base(
                Wrapping.Made(() =>
                    new DxfArc(Wrapping.To(center), Wrapping.To(normal), Math.Max(radius, 0.0), startAngle, endAngle)
                )
            ) { }

        internal Arc(Database database, ulong handle)
            : base(database, handle) { }

        private DxfArc Own => (DxfArc)Dxf;

        /// <summary>Gets or sets the centre.</summary>
        public Point3d Center
        {
            get => Wrapping.From(Own.Center);
            set => Change<DxfArc>(arc => arc.Center = Wrapping.To(value));
        }

        /// <summary>Gets or sets the radius; above 0, else eDegenerateGeometry.</summary>
        public double Radius
        {
            get => Own.Radius;
            set
            {
                if (!(value > 0.0))
                {
                    throw new Exception(ErrorStatus.DegenerateGeometry);
                }

                Change<DxfArc>(arc => arc.Radius = value);
            }
        }

        /// <summary>Gets or sets the angle of the start, radians, 0 up to 2 pi.</summary>
        public double StartAngle
        {
            get => Own.StartAngle;
            set => Change<DxfArc>(arc => arc.StartAngle = value);
        }

        /// <summary>Gets or sets the angle of the end, radians, 0 up to 2 pi.</summary>
        public double EndAngle
        {
            get => Own.EndAngle;
            set => Change<DxfArc>(arc => arc.EndAngle = value);
        }

        /// <summary>Gets the angle the arc goes round, radians.</summary>
        public double TotalAngle
        {
            get
            {
                DxfArc arc = Own;
                return Whole(arc) ? 0.0 : arc.TotalAngle;
            }
        }

        /// <summary>Gets the length.</summary>
        public double Length
        {
            get
            {
                DxfArc arc = Own;
                return Whole(arc) ? 0.0 : arc.Length;
            }
        }

        /// <summary>Gets or sets the normal of the arc's plane.</summary>
        /// <exception cref="Runtime.Exception">eDegenerateGeometry for a vector of no length.</exception>
        public Vector3d Normal
        {
            get => Wrapping.From(Own.Normal);
            set
            {
                Wrapping.Direction(value);
                Change<DxfArc>(arc => arc.Normal = Wrapping.To(value.GetNormal()));
            }
        }

        /// <summary>Gets or sets how far the arc is drawn out into a band, along its normal.</summary>
        public double Thickness
        {
            get => Own.Thickness;
            set => Change<DxfArc>(arc => arc.Thickness = value);
        }
    }

    /// <summary>
    /// An ellipse or a part of one, as AutoCAD's <c>Ellipse</c>. A parameter is the eccentric angle: of one with a major
    /// axis of 20 and a ratio of 0.5, the parameter pi / 2 is the end of the minor axis, 10 from the centre.
    /// </summary>
    public class Ellipse : Curve
    {
        /// <summary>Makes a circle of radius 1 at the origin, in no drawing.</summary>
        public Ellipse()
            : base(Unit(Point3d.Origin)) { }

        /// <summary>
        /// Makes an ellipse, in no drawing. As AutoCAD, what does not make one (a ratio outside 0 to 1, an axis or a normal of
        /// no length, a major axis not square to the normal) makes a circle of radius 1 at the centre.
        /// </summary>
        /// <param name="center">The centre.</param>
        /// <param name="unitNormal">The normal of its plane.</param>
        /// <param name="majorAxis">The half of the major axis, from the centre.</param>
        /// <param name="radiusRatio">The minor axis over the major, above 0 up to 1.</param>
        /// <param name="startAngle">Radians from the major axis.</param>
        /// <param name="endAngle">Radians from the major axis.</param>
        public Ellipse(
            Point3d center,
            Vector3d unitNormal,
            Vector3d majorAxis,
            double radiusRatio,
            double startAngle,
            double endAngle
        )
            : base(Make(center, unitNormal, majorAxis, radiusRatio, startAngle, endAngle)) { }

        internal Ellipse(Database database, ulong handle)
            : base(database, handle) { }

        private DxfEllipse Own => (DxfEllipse)Dxf;

        /// <summary>Gets or sets the centre.</summary>
        public Point3d Center
        {
            get => Wrapping.From(Own.Center);
            set => Change<DxfEllipse>(e => e.Center = Wrapping.To(value));
        }

        /// <summary>Gets the half of the major axis, from the centre.</summary>
        public Vector3d MajorAxis => Wrapping.From(Own.MajorAxis);

        /// <summary>Gets the half of the minor axis, from the centre.</summary>
        public Vector3d MinorAxis => Wrapping.From(Own.MinorAxis);

        /// <summary>Gets the length of the half major axis.</summary>
        public double MajorRadius => Own.MajorRadius;

        /// <summary>Gets the length of the half minor axis.</summary>
        public double MinorRadius => Own.MinorRadius;

        /// <summary>Gets the normal of the ellipse's plane.</summary>
        public Vector3d Normal => Wrapping.From(Own.Normal);

        /// <summary>Gets whether the ellipse is of nothing.</summary>
        public bool IsNull => Own.IsNull;

        /// <summary>Gets or sets the minor axis over the major one, above 0 up to 1.</summary>
        /// <exception cref="Runtime.Exception">eDegenerateGeometry for 0, eInvalidInput outside 0 to 1.</exception>
        public double RadiusRatio
        {
            get => Own.RadiusRatio;
            set
            {
                if (value == 0.0)
                {
                    throw new Exception(ErrorStatus.DegenerateGeometry);
                }

                if (!(value > 0.0 && value <= 1.0))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Change<DxfEllipse>(e => e.RadiusRatio = value);
            }
        }

        /// <summary>Gets or sets the angle of the start from the major axis, radians.</summary>
        public double StartAngle
        {
            get => Own.StartAngle;
            set => Change<DxfEllipse>(e => e.StartAngle = InTurn(value));
        }

        /// <summary>Gets or sets the angle of the end, radians; it reads above the start's, by a turn at most.</summary>
        public double EndAngle
        {
            get
            {
                double start = Own.StartAngle;
                double end = InTurn(Own.GetAngleAtParameter(Own.EndParam));
                return end > start + 1e-12 ? end : end + (2.0 * Math.PI);
            }
            set => Change<DxfEllipse>(e => e.EndAngle = InTurn(value));
        }

        /// <summary>Gets or sets the parameter of the start.</summary>
        public new virtual double StartParam
        {
            get => Own.StartParam;
            set => Change<DxfEllipse>(e => e.StartParam = value < 0.0 ? InTurn(value) : value);
        }

        /// <summary>Gets or sets the parameter of the end.</summary>
        public new virtual double EndParam
        {
            get => Own.EndParam;
            set
            {
                if (value == Own.StartParam)
                {
                    throw new Exception(ErrorStatus.DegenerateGeometry);
                }

                Change<DxfEllipse>(e => e.EndParam = value);
            }
        }

        /// <summary>Gets the angle from the major axis of the point at a parameter.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>Radians.</returns>
        public double GetAngleAtParameter(double value) => Wrapping.Made(() => Own.GetAngleAtParameter(value));

        /// <summary>Gets the parameter of the point at an angle from the major axis.</summary>
        /// <param name="angle">Radians.</param>
        /// <returns>The parameter.</returns>
        public double GetParameterAtAngle(double angle) => Wrapping.Made(() => Own.GetParameterAtAngle(angle));

        /// <summary>Makes the ellipse another, all at once.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="unitNormal">The normal of its plane.</param>
        /// <param name="majorAxis">The half of the major axis.</param>
        /// <param name="radiusRatio">The minor axis over the major.</param>
        /// <param name="startAngle">Radians from the major axis.</param>
        /// <param name="endAngle">Radians from the major axis.</param>
        public new void Set(
            Point3d center,
            Vector3d unitNormal,
            Vector3d majorAxis,
            double radiusRatio,
            double startAngle,
            double endAngle
        ) =>
            Change<DxfEllipse>(e =>
                e.Set(
                    Wrapping.To(center),
                    Wrapping.To(unitNormal),
                    Wrapping.To(majorAxis),
                    radiusRatio,
                    startAngle,
                    endAngle
                )
            );

        private static double InTurn(double angle)
        {
            double within = angle % (2.0 * Math.PI);
            return within < 0.0 ? within + (2.0 * Math.PI) : within;
        }

        private static DxfEllipse Unit(Point3d center) =>
            new DxfEllipse(
                Wrapping.To(center),
                new GeoVector3(0.0, 0.0, 1.0),
                new GeoVector3(1.0, 0.0, 0.0),
                1.0,
                0.0,
                2.0 * Math.PI
            );

        private static DxfEllipse Make(
            Point3d center,
            Vector3d normal,
            Vector3d major,
            double ratio,
            double start,
            double end
        )
        {
            try
            {
                return new DxfEllipse(Wrapping.To(center), Wrapping.To(normal), Wrapping.To(major), ratio, start, end);
            }
            catch (ArgumentException)
            {
                return Unit(center);
            }
        }
    }
}
