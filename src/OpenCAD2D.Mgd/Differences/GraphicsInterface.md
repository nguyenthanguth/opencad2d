# OpenCAD2D.GraphicsInterface

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `GraphicsInterface.Drawable` | what draws: `Drawable` is there for the base of `DBObject`, with `Bounds`, `Id` and `IsPersistent` | M23 |
| `GraphicsInterface.Drawable.DrawStream`, `GraphicsInterface.Drawable.Drawable`, `GraphicsInterface.Drawable.DrawableType`, `GraphicsInterface.Drawable.SetAttributes`, `GraphicsInterface.Drawable.SubSetAttributes`, `GraphicsInterface.Drawable.SubViewportDraw`, `GraphicsInterface.Drawable.SubViewportDrawLogicalFlags`, `GraphicsInterface.Drawable.SubWorldDraw`, `GraphicsInterface.Drawable.ViewportDraw`, `GraphicsInterface.Drawable.ViewportDrawLogicalFlags`, `GraphicsInterface.Drawable.WorldDraw` | what draws | M23 |
| `GraphicsInterface.DrawableTraits` | every member; only the nested enum is made | M23 |
| `GraphicsInterface.CommonDraw`, `GraphicsInterface.WorldDraw`, `GraphicsInterface.Geometry`, `GraphicsInterface.WorldGeometry`, `GraphicsInterface.SubEntityTraits` | what a jig of tools does not use: curves of other kinds, fills, clipping, the other transformations, the context of the drawing | M23 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `GraphicsInterface.Geometry.Polyline`, `GraphicsInterface.Geometry.Polygon` | drawn as separate lines: a linetype starts anew at each corner | M22 |
