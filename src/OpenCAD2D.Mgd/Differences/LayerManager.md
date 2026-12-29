# OpenCAD2D.LayerManager

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `LayerManager.LayerFilter.ShowEditor` | AutoCAD's dialog of one filter; the Layer manager has its own, which no tool is shown | none |
| `LayerManager.LayerFilter.LayerFilter`, `LayerManager.LayerGroup.LayerGroup`, `LayerManager.LayerFilter.DeleteUnmanagedObject`, `LayerManager.LayerGroup.DeleteUnmanagedObject` | there is no native object: nothing is deleted and no wrapper is made of a pointer | none |

## Differs

| Name | What | Bundle |
|---|---|---|
| `LayerManager.LayerFilter.Filter` | as the Layer manager reads an expression, which keeps what helps a user where AutoCAD 2021 passes no layer: patterns of DESCRIPTION and PLOTSTYLE match the layer's (AutoCAD reads both as empty), LINEWEIGHT=="Default" passes the layers of the default lineweight; TRANSPARENCY is the per cent rounded (AutoCAD cuts it: alpha 128, which only code sets, is 50 here and 49 there); a text of two rules with no AND or OR between them passes no layer (AutoCAD every one) | M31 |
| `LayerManager.LayerFilter.NestedFilters` | a filter nested in itself or in one it holds is an ArgumentException (AutoCAD takes it, a tree with no end); the same object comes back each time it is asked for | M31 |
| `LayerManager.LayerFilter.GetFilterExpressionTree` | a text that is no expression of the Layer manager's gives an empty array | M31 |
| `LayerManager.LayerFilter.GenerateNested` | does nothing: AutoCAD 2021 showed no filter made by it either, with and without an external reference | M31 |
| `LayerManager.LayerFilterCollection.Item`, `LayerManager.LayerCollection.Item` | past the last: eInvalidIndex (AutoCAD stops with a fatal error, or gives what lies there) | M31 |
| `LayerManager.LayerFilterCollection`, `LayerManager.LayerCollection` | also name `IEnumerable`, which `ICollection` brings | M31 |
