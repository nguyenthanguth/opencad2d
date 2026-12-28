# OpenCAD2D.Colors

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Colors.Color.DeleteUnmanagedObject` | there is no native object behind a wrapper: a tool has no pointer to make one of, ask or delete | M04 |
| `Colors.Color.Audit`, `Colors.Color.DwgIn`, `Colors.Color.DwgOut`, `Colors.Color.DxfIn`, `Colors.Color.DxfOut` | a colour is read and written with its object; a tool has no filers of its own | M07 |
| `Colors.Color` | `FromNames` and `FromDictionaryName` refuse every colour of a book (eBadColor): OpenCAD2D has none; only a colour read from a drawing has its `ColorName` and `BookName`, kept wherever it is given. A read of a disposed colour throws `ObjectDisposedException`, where AutoCAD 2021 stops with a fatal error | M04 |
| `Colors.Color.ColorValue` | of a negative index it is the colour of the index without its sign; AutoCAD 2021 gives another (-1 is 255,163,204) | M04 |
| `Colors.Color.Equals`, `Colors.Color.GetHashCode`, `Colors.Color.ToString`, `Colors.EntityColor.Equals`, `Colors.EntityColor.GetHashCode`, `Colors.Transparency.Equals`, `Colors.Transparency.GetHashCode`, `Colors.Transparency.ToString` | the overrides of C#; the hash of an `EntityColor` is its number | M04 |
| `Colors.EntityColor`, `Colors.Transparency` | a `readonly` struct | M04 |
| `Colors.EntityColorCollection`, `Colors.TransparencyCollection` | also name `ICollection` and `IEnumerable`, which `IList` brings; `IList.Add` of another type throws `InvalidCastException` | M04 |
