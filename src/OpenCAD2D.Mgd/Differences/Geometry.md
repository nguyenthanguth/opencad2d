# OpenCAD2D.Geometry

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Geometry.Point2d.Mirror`, `Geometry.Matrix2d.Mirroring`, `Geometry.Matrix3d.Mirroring` | the reflections in a line, which take `Line2d` and `Line3d` | M06 |
| `Geometry.PlanarEntity` | the base `Entity3d` and what comes with it (`IsOn`, `TransformBy`, `ClosestPointTo`, `DistanceTo` and the rest of a surface's), and what takes or gives lines (`IntersectWith`, `ClosestPointToLinearEntity`, `IsParallelTo` and `IsPerpendicularTo` of a `LinearEntity3d`) | M06 |
| `Geometry.Plane.IntersectWith`, `Geometry.BoundedPlane.IntersectWith` | the lines and segments two planes meet in | M06 |
| `Geometry.Interval`, `Geometry.Point3dCollection` | the base `Runtime.DisposableWrapper` and what it gives (`IsDisposed`, `UnmanagedObject`) | M04 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Geometry.Matrix3d.IsInverse` | not made: AutoCAD 2021 answers true for every pair of matrices measured, so a true test would send a tool another way than there | M05 |
| `Geometry.Interval.Subtract` | not made: AutoCAD 2021 throws `NullReferenceException` whatever it is given | M05 |
| `Geometry.Interval.DeleteUnmanagedObject`, `Geometry.Point3dCollection.DeleteUnmanagedObject` | there is nothing unmanaged to delete | M05 |
| `Geometry.Plane.Create`, `Geometry.PlanarEntity.Create`, `Geometry.BoundedPlane.Create` | not made: they take a pointer into AutoCAD's own memory | M05 |
| `Geometry.PlanarEntity.Clone` | declared here until `Entity3d`, which declares it in AutoCAD, is made | M06 |
| `Geometry.Interval.IsPeriodicallyOn` | a period of nought or less gives false (AutoCAD 2021 never comes back); without two bounds, or with nought in the range, `value` is 0, where AutoCAD leaves what was in memory. Where the upper bound is nought or less AutoCAD may answer false though a multiple is in the range (from -3 to 0 by 3.6); we answer true. What the caller's variable holds is not read, as measured | M05 |
| `Geometry.Point3dCollection.Point3dCollection` | reading the place `Count` throws `ArgumentOutOfRangeException`: AutoCAD 2021 gives what is in memory after the last point | M05 |
| `Geometry.Matrix3d.Mirroring` | in a plane of no normal (two directions that run one way) the numbers are not AutoCAD's | M05 |
| `Geometry.PlanarEntity.Dispose` | a plane disposed of throws `ObjectDisposedException`, where AutoCAD 2021 stops with a fatal error | M05 |
| `Geometry.DoubleCollection`, `Geometry.IntegerCollection`, `Geometry.Int32Collection`, `Geometry.UInt32Collection`, `Geometry.IntPtrCollection`, `Geometry.Point2dCollection`, `Geometry.Vector2dCollection`, `Geometry.Vector3dCollection` | `CopyTo` through `ICollection` or `IList` writes what the list holds, as the typed one does (AutoCAD 2021 writes the whole of its room, what was taken out too, and throws `ArgumentException` where that does not fit) | M05 |
| `Geometry.Interval.IsOverlapAtUpper` | where the two ranges touch or overlap by no more than a tolerance of either, fewer than 1 case in 100 of ranges made to do so answers otherwise than AutoCAD 2021 | M05 |
| `Geometry.Point3d.ToString`, `Geometry.Point2d.ToString`, `Geometry.Vector3d.ToString`, `Geometry.Vector2d.ToString` | a number of 7.9e28 or more shows its further digits, where .NET Framework wrote noughts; the signs, separators and currency of a culture are those .NET 8 has for it | M05 |
