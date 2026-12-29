# OpenCAD2D.LayerManager

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `LayerManager.LayerFilter.ShowEditor` | AutoCAD's dialog of one filter; the Layer manager has its own, which no tool is shown | none |
| `LayerManager.LayerFilter.LayerFilter`, `LayerManager.LayerGroup.LayerGroup`, `LayerManager.LayerFilter.DeleteUnmanagedObject`, `LayerManager.LayerGroup.DeleteUnmanagedObject` | there is no native object: nothing is deleted and no wrapper is made of a pointer | none |

## Differs

| Name | What | Bundle |
|---|---|---|
| `LayerManager.LayerFilter.Filter` | reads the expression as the Layer manager does, not in all as AutoCAD 2021: `!=` takes wild cards (AutoCAD compares the text as it is, so that `NAME!="A*"` passes every layer); a text that is no expression passes no layer (AutoCAD passes every layer for `garbage`, and reads `xx NAME=="A*"` as `NAME=="A*"`); patterns of DESCRIPTION, TRANSPARENCY and PLOTSTYLE match (AutoCAD passed no layer); `NAME==""` passes every layer (AutoCAD none); layer 0 is among the unreconciled | M31 |
| `LayerManager.LayerFilter.NestedFilters` | a filter nested in itself or in one it holds is an ArgumentException (AutoCAD takes it, a tree with no end); the same object comes back each time it is asked for | M31 |
| `LayerManager.LayerFilter.GetFilterExpressionTree` | a text that is no expression of the Layer manager's gives an empty array | M31 |
| `LayerManager.LayerFilter.GenerateNested` | does nothing: AutoCAD 2021 showed no filter made by it either, with and without an external reference | M31 |
| `LayerManager.LayerFilterCollection.Item`, `LayerManager.LayerCollection.Item` | past the last: eInvalidIndex (AutoCAD stops with a fatal error, or gives what lies there) | M31 |
| `LayerManager.LayerFilterCollection`, `LayerManager.LayerCollection` | also name `IEnumerable`, which `ICollection` brings | M31 |
