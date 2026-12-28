# OpenCAD2D.Mgd against AutoCAD 2021's managed API

What a type that has been begun does not have yet, and what is otherwise than AutoCAD's. A type that is neither here nor in
the library is not begun. The names come from AutoCAD 2021's own assemblies; the behaviour was measured in accoreconsole.

`OpenCAD2D.MgdNames compare` reads the two tables below (see [README.md](README.md)). A row is three cells: the names, what,
and the bundle. A name stands in backticks, as written after `OpenCAD2D.`: a type (`EditorInput.Editor`), one of its
members (`EditorInput.Editor.GetCorner`) or all of them (`EditorInput.Editor.*`). Under **To come** a type's row covers
everything it does not have yet. Under **Differs** a type's row covers its kind, base, interfaces and attributes alone, and
a member is named for itself; a pipe in a cell is written `\|`.

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Runtime.Exception` | the constructors with an inner exception and the members that read it | M04 |
| `DatabaseServices.AngularConstraint`, `DatabaseServices.Assoc2dConstraintGroup`, `DatabaseServices.AssocArrayPathParameters`, `DatabaseServices.AssocArrayPolarParameters`, `DatabaseServices.DistanceConstraint`, `DatabaseServices.GeometricalConstraint`, `DatabaseServices.RadiusDiameterConstraint` | every member; only the nested enums are made | M15 |
| `DatabaseServices.BlockPropertiesTable`, `DatabaseServices.TextEditor`, `DatabaseServices.TextEditorParagraph`, `DatabaseServices.TextEditorParagraphTab`, `DatabaseServices.TextEditorSelectionbase`, `DatabaseServices.TextEditorStack` | every member; only the nested enums are made | M09 |
| `DatabaseServices.CompoundObjectId` | every member; only the nested enum is made | M07 |
| `DatabaseServices.GripData`, `DatabaseServices.GripMode`, `DatabaseServices.MultiModesGripPE` | every member; only the nested enums are made | M24 |
| `DatabaseServices.Ole2Frame` | every member; only the nested enum is made | M12 |
| `GraphicsInterface.DrawableTraits` | every member; only the nested enum is made | M23 |
| `LayerManager.LayerFilter` | every member; only the nested enum is made | M31 |
| `ApplicationServices.InplaceTextEditor`, `ApplicationServices.InplaceTextEditorSettings` | every member; only the nested enums are made | M18 |
| `Ribbon.Rule` | every member; only the nested enum is made | M27 |
| `Runtime.Variable` | every member; only the nested enums are made | M18 |
| `UI.RibbonListButton` | every member; only the nested enum is made | M27 |
| `Windows.ColorDialog`, `Windows.OpenFileDialog`, `Windows.SaveFileDialog` | every member; only the nested enums are made | M28 |
| `Windows.Window` | every member; only the nested enum is made | M25 |
| `DatabaseServices.DBPoint`, `DatabaseServices.Ray`, `DatabaseServices.Solid` | what AutoCAD's have that no line of Tables/Wrappers.tsv or part written by hand makes | M08 |
| `Runtime.CommandClassAttribute`, `Runtime.ExtensionApplicationAttribute` | the types; every public class is read | M19 |
| `Runtime.CommandMethodAttribute` | `GROUP.NAME` typed; `CommandFlags` other than `Transparent` and `UsePickSet` are taken and change nothing; `LocalizedNameId`, the shortcut menu and the help are kept and not used | M19 |
| `ApplicationServices.Application` | every member but `DocumentManager` and `ShowAlertDialog` (system variables, windows, events, `Version`) | M18 |
| `ApplicationServices.DocumentCollection` | every member but `MdiActiveDocument` | M18 |
| `ApplicationServices.Document` | every member but `Name`, `Editor` and `LockDocument()`; its base `DisposableWrapper`; `Database` and `TransactionManager` | M02, M18 |
| `ApplicationServices.DocumentLock` | `Dispose(bool)`; nothing is locked | M18 |
| `EditorInput.Editor` | every member but `Document`, `WriteMessage`, `GetPoint`, `GetString`, `GetInteger`, `GetDouble` and `GetKeywords` (`GetCorner`, `GetDistance`, `GetAngle`, selection, `Command`, `StartUserInteraction`) | M16, M17 |
| `EditorInput.PromptOptions` | `FormatPrompt`, `GetDefaultValueString`, `DoIt` | M16 |
| `EditorInput.PromptResult` | `ToString` as AutoCAD writes it, here and in the results made from it | M16 |
| `Geometry.Point2d.Mirror`, `Geometry.Matrix2d.Mirroring`, `Geometry.Matrix3d.Mirroring` | the reflections in a line, which take `Line2d` and `Line3d` | M06 |
| `Geometry.PlanarEntity` | the base `Entity3d` and what comes with it (`IsOn`, `TransformBy`, `ClosestPointTo`, `DistanceTo` and the rest of a surface's), and what takes or gives lines (`IntersectWith`, `ClosestPointToLinearEntity`, `IsParallelTo` and `IsPerpendicularTo` of a `LinearEntity3d`) | M06 |
| `Geometry.Plane.IntersectWith`, `Geometry.BoundedPlane.IntersectWith` | the lines and segments two planes meet in | M06 |
| `Geometry.Interval`, `Geometry.Point3dCollection` | the base `Runtime.DisposableWrapper` and what it gives (`IsDisposed`, `UnmanagedObject`) | M04 |
| `DatabaseServices.Extents3d.AddBlockExtents` | the box of a block's entities | M07 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `DatabaseServices.DBPoint.DBPoint`, `DatabaseServices.DBPoint.Position`, `DatabaseServices.DBPoint.Normal`, `DatabaseServices.DBPoint.Thickness`, `DatabaseServices.DBPoint.EcsRotation`, `DatabaseServices.Ray.BasePoint`, `DatabaseServices.Ray.SecondPoint`, `DatabaseServices.Solid.Solid`, `DatabaseServices.Solid.Normal`, `DatabaseServices.Solid.Thickness`, `DatabaseServices.Solid.SetPointAt` | a number that is not finite is refused with eInvalidInput in every setter and constructor: AutoCAD 2021 takes NaN into the drawing, the library's writers do not | M03 |
| `DatabaseServices.Ray.UnitDir` | the zero vector is refused with eInvalidInput: AutoCAD 2021 keeps a ray of no direction, and takes one shorter than 1e-12 as zero, where OpenCAD2D makes it of length 1 | M03 |
| `DatabaseServices.Solid.GetPointAt` | a corner of a file's solid that stands at another elevation than the rest reads as the file has it; not measured in AutoCAD 2021 | M08 |
| `ApplicationServices.Document` | a command's method that waits for an answer runs on the window's thread where the user typed or clicked it. Run by AutoLISP's `command`, a script, a program (Remote, MCP), a macro with words left, or started while another drawing's command waits, it runs on a thread of its own: a window it shows then is not the main window's, and it must not touch the app's WPF objects | M01 |
| `EditorInput.Editor` | `GetPoint` and the others called by a window of the tool's own, outside a command, interrupt a command running as a question of AutoLISP does. Not measured in AutoCAD: accoreconsole has no window | M01 |
| `ApplicationServices.DocumentCollection` | a tool that is loaded while no drawing is open finds `MdiActiveDocument` null in `Initialize` | M01 |
| `Runtime.IExtensionApplication` | `Terminate` runs when the tool is unloaded or reloaded as well as when the app closes: AutoCAD unloads no .NET tool | M01 |
| `Runtime.CommandMethodAttribute` | a tool that asks again each time it is told Esc is ended by the next command or the closing of its drawing; one that catches that too is left waiting on its thread for good, and its command ends | M01 |
| `EditorInput.PromptOptions` | a `null` options object throws `ArgumentNullException` (AutoCAD 2021: `NullReferenceException`) | M01 |
| `EditorInput.Keyword` | a keyword with a space in it is one keyword (AutoCAD 2021 takes the first word) | M01 |
| `Runtime.Exception.ErrorStatus` | read only here; AutoCAD's can be set | M04 |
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
