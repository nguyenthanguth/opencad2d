using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // A path seen through a projection: each point carried along onto a plane, at the parameter it had. Only for asking
    // what is nearest; it is not turned round or moved.
    internal sealed class SeenPath : Path
    {
        private readonly Path _path;
        private readonly Matrix3d _map;

        internal SeenPath(Path path, Matrix3d map)
        {
            _path = path;
            _map = map;
            Start = path.Start;
            End = path.End;
        }

        internal override Point3d Point(double t) => _path.Point(t).TransformBy(_map);

        internal override Vector3d Derivative(double t, int order) => _path.Derivative(t, order).TransformBy(_map);

        internal override List<double> Breaks() => _path.Breaks();

        internal override void Reverse() => throw new NotSupportedException();

        internal override void Transform(Matrix3d transform) => throw new NotSupportedException();
    }
}
