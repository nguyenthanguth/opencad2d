# OpenCAD2D.Geometry

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Geometry.Point3d`, `Geometry.Point2d` | every member but the constructors from numbers, `X`, `Y`, `Z`, `Origin`, equality and `ToString` | M05 |
| `Geometry.Vector3d` | every member but the constructor from numbers, `X`, `Y`, `Z` and equality | M05 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Geometry.Vector3d` | a `readonly` struct that is also `IEquatable` | M02 |
| `Geometry.Vector3d.Equals`, `Geometry.Vector3d.GetHashCode`, `Geometry.Vector3d.ToString` | the overrides of a C# struct, and `Equals(Vector3d)` of `IEquatable` | M02 |
| `Geometry.Point3d.Equals`, `Geometry.Point3d.GetHashCode`, `Geometry.Point3d.ToString`, `Geometry.Point2d.Equals`, `Geometry.Point2d.GetHashCode`, `Geometry.Point2d.ToString` | marked virtual by the C# compiler, which no code of a tool can tell in a struct | M01 |
