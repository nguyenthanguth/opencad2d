using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A box in space, as AutoCAD's <c>BoundBlock3d</c>: a corner and the three edges that run from it, along the axes or
    /// not.
    /// </summary>
    public sealed class BoundBlock3d : Entity3d
    {
        private Point3d _base;
        private Vector3d _one;
        private Vector3d _two;
        private Vector3d _three;
        private bool _box;

        /// <summary>Makes a box of no size at the origin.</summary>
        public BoundBlock3d() { }

        /// <summary>Makes a box of a corner and three edges.</summary>
        /// <param name="point1">The corner.</param>
        /// <param name="dir1">The first edge.</param>
        /// <param name="dir2">The second.</param>
        /// <param name="dir3">The third.</param>
        public BoundBlock3d(Point3d point1, Vector3d dir1, Vector3d dir2, Vector3d dir3) =>
            Set(point1, dir1, dir2, dir3);

        /// <summary>Gets the corner.</summary>
        public Point3d BasePoint => Live(_base);

        /// <summary>Gets the first edge.</summary>
        public Vector3d Direction1 => Live(_one);

        /// <summary>Gets the second edge.</summary>
        public Vector3d Direction2 => Live(_two);

        /// <summary>Gets the third edge.</summary>
        public Vector3d Direction3 => Live(_three);

        /// <summary>Gets or sets whether the box is one along the axes.</summary>
        public bool IsBox
        {
            get => Live(_box);
            set
            {
                Live();
                _box = value;
            }
        }

        /// <summary>The corner of the smallest coordinates.</summary>
        /// <returns>The point.</returns>
        public Point3d GetMinimumPoint() => Corner(false);

        /// <summary>The corner of the largest coordinates.</summary>
        /// <returns>The point.</returns>
        public Point3d GetMaximumPoint() => Corner(true);

        /// <summary>Makes it the box along the axes between two points.</summary>
        /// <param name="basePoint">The smallest corner.</param>
        /// <param name="maximumPoint">The largest.</param>
        public void Set(Point3d basePoint, Point3d maximumPoint)
        {
            Live();
            Along(basePoint, maximumPoint);
        }

        /// <summary>Makes it a corner and three edges.</summary>
        /// <param name="basePoint">The corner.</param>
        /// <param name="dir1">The first edge.</param>
        /// <param name="dir2">The second.</param>
        /// <param name="dir3">The third.</param>
        public void Set(Point3d basePoint, Vector3d dir1, Vector3d dir2, Vector3d dir3)
        {
            Live();
            _base = basePoint;
            _one = dir1;
            _two = dir2;
            _three = dir3;
            _box = false;
        }

        /// <summary>Grows it to hold a point; it becomes a box along the axes.</summary>
        /// <param name="pointToInclude">The point.</param>
        public void Extend(Point3d pointToInclude)
        {
            Point3d low = GetMinimumPoint();
            Point3d high = GetMaximumPoint();
            Along(
                new Point3d(
                    Math.Min(low.X, pointToInclude.X),
                    Math.Min(low.Y, pointToInclude.Y),
                    Math.Min(low.Z, pointToInclude.Z)
                ),
                new Point3d(
                    Math.Max(high.X, pointToInclude.X),
                    Math.Max(high.Y, pointToInclude.Y),
                    Math.Max(high.Z, pointToInclude.Z)
                )
            );
        }

        /// <summary>Grows a box along the axes by a distance on every side.</summary>
        /// <param name="distance">Drawing units.</param>
        public void Swell(double distance)
        {
            var by = new Vector3d(distance, distance, distance);
            Along(GetMinimumPoint() - by, GetMaximumPoint() + by);
        }

        /// <summary>Whether a point is in the box or on it.</summary>
        /// <param name="pointToTest">The point.</param>
        /// <returns>True where it is, within <see cref="Tolerance.Global"/>.</returns>
        public bool Contains(Point3d pointToTest)
        {
            double slack = Tolerance.Global.EqualPoint;
            if (Live(_box) && _one.Y == 0.0 && _one.Z == 0.0 && _two.X == 0.0 && _two.Z == 0.0)
            {
                Point3d low = GetMinimumPoint();
                Point3d high = GetMaximumPoint();
                for (int i = 0; i < 3; i++)
                {
                    if (pointToTest[i] < low[i] - slack || pointToTest[i] > high[i] + slack)
                    {
                        return false;
                    }
                }

                return true;
            }

            Vector3d away = pointToTest - _base;
            double volume = _one.DotProduct(_two.CrossProduct(_three));
            foreach (
                double part in new[]
                {
                    away.DotProduct(_two.CrossProduct(_three)) / volume,
                    _one.DotProduct(away.CrossProduct(_three)) / volume,
                    _one.DotProduct(_two.CrossProduct(away)) / volume,
                }
            )
            {
                if (!(part >= -slack && part <= 1.0 + slack))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether the boxes along the axes round two boxes are apart.</summary>
        /// <param name="block">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsDisjoint(BoundBlock3d block)
        {
            Point3d low = GetMinimumPoint();
            Point3d high = GetMaximumPoint();
            Point3d otherLow = block.GetMinimumPoint();
            Point3d otherHigh = block.GetMaximumPoint();
            double slack = Tolerance.Global.EqualPoint;
            for (int i = 0; i < 3; i++)
            {
                if (low[i] > otherHigh[i] + slack || otherLow[i] > high[i] + slack)
                {
                    return true;
                }
            }

            return false;
        }

        // Starts a box along the axes at one point.
        internal void Start(Point3d point) => Along(point, point);

        private protected override void Apply(Matrix3d transform)
        {
            Point3d at = _base.TransformBy(transform);
            _one = (_base + _one).TransformBy(transform) - at;
            _two = (_base + _two).TransformBy(transform) - at;
            _three = (_base + _three).TransformBy(transform) - at;
            _base = at;
            _box = false;
        }

        private protected override bool Holds(Point3d point, Tolerance tolerance) => Contains(point);

        private protected override bool Same(Entity3d other, Tolerance tolerance)
        {
            var block = (BoundBlock3d)other;
            return _base.IsEqualTo(block._base, tolerance)
                && _one.IsEqualTo(block._one, tolerance)
                && _two.IsEqualTo(block._two, tolerance)
                && _three.IsEqualTo(block._three, tolerance);
        }

        private void Along(Point3d low, Point3d high)
        {
            _base = low;
            _one = new Vector3d(high.X - low.X, 0.0, 0.0);
            _two = new Vector3d(0.0, high.Y - low.Y, 0.0);
            _three = new Vector3d(0.0, 0.0, high.Z - low.Z);
            _box = true;
        }

        private Point3d Corner(bool largest)
        {
            Live();
            var at = new double[3];
            for (int i = 0; i < 3; i++)
            {
                at[i] = _base[i];
                foreach (Vector3d edge in new[] { _one, _two, _three })
                {
                    at[i] += largest ? Math.Max(edge[i], 0.0) : Math.Min(edge[i], 0.0);
                }
            }

            return new Point3d(at[0], at[1], at[2]);
        }

        private T Live<T>(T value)
        {
            Live();
            return value;
        }
    }
}
