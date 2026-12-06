"""The vertices of every polyline of a DXF or DWG drawing as numpy arrays, and the extents of all of them.

Run: python coordinates_numpy.py DRAWING   (a .dxf or .dwg file; needs numpy: pip install opencad2d[numpy])
Prints, in handle order, each polyline's handle, vertex count and length, then the extents of every vertex.
"""

import sys
from pathlib import Path

import numpy as np
from numpy.typing import NDArray

import opencad2d  # noqa: F401  (starts .NET and loads the assemblies)
from opencad2d.arrays import to_numpy
from opencad2d.cad import open_file
from GeometryHelper import Tolerance
from GeometryHelper.Dxf import DxfPolyline


def _has_two_distinct_vertices(polyline: DxfPolyline) -> bool:
    """Whether the polyline has at least two vertices farther apart than Tolerance.Default.EqualPoint."""
    if polyline.NumberOfVertices < 2:
        return False
    first = polyline.GetPoint2dAt(0)
    limit = Tolerance.Default.EqualPoint
    return any(polyline.GetPoint2dAt(i).DistanceTo(first) > limit for i in range(1, polyline.NumberOfVertices))


def vertices(polyline: DxfPolyline) -> NDArray[np.float64]:
    """The vertices of a polyline as an array of shape (n, 2), copied from .NET in one block.

    A closed polyline gives its corners once: ToGeoPolyline2 would repeat the first corner at the end.
    A degenerate polyline with fewer than two distinct vertices has no curve shape and returns an empty array.
    """
    if not _has_two_distinct_vertices(polyline):
        return np.empty((0, 2), dtype=np.float64)
    if polyline.Closed:
        return to_numpy(polyline.ToGeoPolygon2().Vertices)
    return to_numpy(polyline.ToGeoPolyline2().Vertices)


def main(argv: list[str]) -> int:
    if len(argv) != 1 or Path(argv[0]).suffix.lower() not in (".dxf", ".dwg"):
        print("usage: python coordinates_numpy.py DRAWING   (a .dxf or .dwg file)", file=sys.stderr)
        return 2
    drawing = open_file(argv[0])
    polylines = drawing.entities(DxfPolyline, layout="Model")  # Entity[DxfPolyline]: its net needs no isinstance
    polylines.sort(key=lambda entity: int(entity.handle, 16))
    arrays: list[NDArray[np.float64]] = []
    for entity in polylines:
        points = vertices(entity.net)
        arrays.append(points)
        print(f"{entity.handle}\t{len(points)}\t{entity.net.Length:.3f}")
    non_empty = [points for points in arrays if len(points)]
    if non_empty:
        every = np.vstack(non_empty)
        low, high = every.min(axis=0), every.max(axis=0)
        print(f"extents\t{low[0]:.3f},{low[1]:.3f}\t{high[0]:.3f},{high[1]:.3f}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
