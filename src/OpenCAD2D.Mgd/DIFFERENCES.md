# OpenCAD2D.Mgd against AutoCAD 2021's managed API

What a type that has been begun does not have yet, and what is otherwise than AutoCAD's. A type that is neither here nor in
the library is not begun. The names come from AutoCAD 2021's own assemblies; the behaviour was measured in accoreconsole.

A row is three cells: the names, what, and the bundle that brings or made it. A name stands in backticks, as written after
`OpenCAD2D.`. Under **To come** a type's row covers everything it does not have yet. Under **Differs** a type's row covers
its kind, base, interfaces and attributes alone, and a member is named for itself.

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Runtime.Exception` | the constructors with an inner exception and the members that read it | M04 |
| `DatabaseServices.DBObject`, `DatabaseServices.Entity`, `DatabaseServices.Database` | `Color`, `LineWeight`, `Transparency`, `TransformBy`, `Clone`, `SetDatabaseDefaults`, XData, the events, `CurrentSpaceId`, `NamedObjectsDictionaryId`, the header's variables, `DxfOut`, `Save`, `AddDBObject`, `DisableUndoRecording` and `UndoRecording`, and the rest | M07 |
| `DatabaseServices.Curve`, `DatabaseServices.Line`, `DatabaseServices.Circle` | the members of `Curve` and what `Line` and `Circle` have beyond their points, centre and radius; every other curve is read as an `Entity` | M08 |
| `DatabaseServices.DBText` | `Justify`, `AlignmentPoint`, `Oblique`, `Thickness`, `TextStyleId`; a block filled before it is added to the block table | M09 |
| `DatabaseServices.SymbolTable`, `DatabaseServices.SymbolTableRecord`, `DatabaseServices.BlockTable`, `DatabaseServices.BlockTableRecord`, `DatabaseServices.LayerTable`, `DatabaseServices.LayerTableRecord`, `DatabaseServices.SymbolTableEnumerator`, `DatabaseServices.BlockTableRecordEnumerator` | the other tables and records, dictionaries, layouts, viewports; `LayoutId`, `IncludingErased`, the base `DisposableWrapper` of the walkers and the other members not made | M10 |
| `DatabaseServices.HostApplicationServices`, `DatabaseServices.ObjectId`, `DatabaseServices.Handle`, `DatabaseServices.Transaction`, `DatabaseServices.TransactionManager`, `DatabaseServices.OpenCloseTransaction` | the members not made, the bases `RXObject` and `DisposableWrapper`; an `OpenCloseTransaction` has what it has from `Transaction` and no constructor of its own | M07 |
| `Runtime.RXClass` | every member but `Name` and `DxfName`; its base `RXObject` | M07 |
| `Geometry.Point3d`, `Geometry.Vector3d` | every member but the constructor from numbers, `X`, `Y`, `Z` and equality | M05 |

Deep cloning, `Insert` and `Wblock` come with M14; the document's `TransactionManager`, document locks and the events of
documents with M18; `Colors` with M04.

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `DatabaseServices.DBObject.UpgradeOpen` | a write to an object that is not open for write throws `eNotOpenForWrite` where AutoCAD 2021 stops with a fatal error; an entity of an owner of OpenCAD2D (a model's mark) is not opened for write (`eNotAllowedForThisProxy`): the owner takes its edits through commands | M02 |
| `DatabaseServices.Transaction.GetObject` | one object has one wrapper while it is open: two calls give the same reference, where AutoCAD gives two wrappers that are equal; a wrapper of a transaction disposed by the tool still reads, where AutoCAD's throws `NullReferenceException`; after U `GetObject(id, mode, true)` of an object the tool never held answers `eWasErased` | M02 |
| `DatabaseServices.Transaction.AddNewlyCreatedDBObject` | an object in no drawing throws `eNotInDatabase` (the AutoCAD console hangs on it) | M02 |
| `DatabaseServices.Transaction.Abort` | in a drawing opened in the background nothing is taken back, as in AutoCAD 2021, where undo recording is off there; `DisableUndoRecording(false)`, which turns it on in AutoCAD, is not there yet | M02 |
| `DatabaseServices.BlockTableRecord.AppendEntity` | a block that is not yet in the block table throws `eNotInDatabase`; AutoCAD takes it | M02 |
| `DatabaseServices.BlockTableRecord.ModelSpace`, `DatabaseServices.BlockTableRecord.PaperSpace` | read only here; AutoCAD's fields can be written | M02 |
| `DatabaseServices.DBObject.Erase` | `Erase(false)` brings back an entity erased since the drawing was last read back (by U or an abort), one erased before stays erased (`eNotImplementedYet`); an erased table record is not brought back; the block of a layout, the tables, the current layer and a layer with entities on it are not erased | M02 |
| `DatabaseServices.DBObject.Cancel`, `DatabaseServices.DBObject.Close`, `DatabaseServices.ObjectId.Open` | not marked `[Obsolete]`, as AutoCAD marks them; `Cancel` is for objects `ObjectId.Open` opened, and cancelling the one of two opened first takes back what the second wrote since | M02 |
| `DatabaseServices.DBObject.OwnerId` | read only; AutoCAD's can be set | M07 |
| `DatabaseServices.SymbolTableRecord.Name` | an empty name is refused (`eInvalidInput`); AutoCAD takes it | M02 |
| `DatabaseServices.TransactionManager.StartTransaction` | a transaction left open when its command ends stays open and what it wrote joins the command's undo step, so that a later `Abort` takes back only what it wrote after that; one opened outside any command is made a step where the next command starts | M02 |
| `DatabaseServices.Transaction.Commit` | where the command was ended under a tool's code that goes on (a layout tab clicked, Remote's cancel, the drawing closed), what was open is aborted, and `Commit`, `Abort` and every write of that code throw `eNotOpenForWrite` and write nothing; not measured in AutoCAD 2021, which has a window for two of the three | M02 |
| `DatabaseServices.Database.ReadDwgFile` | reads the file whole and keeps no lock, whatever the sharing asked; a drawing with a password is not read | M02 |
| `DatabaseServices.Database.SaveAs` | writes R2000 to 2018 | M02 |
| `DatabaseServices.Database.Database` | `new Database(true, x)` has no `*Paper_Space0` | M02 |
| `DatabaseServices.ObjectId` | a `readonly` struct that is also `IEquatable`; a tool's build does not mind | M02 |
| `DatabaseServices.ObjectId.Equals`, `DatabaseServices.ObjectId.GetHashCode`, `DatabaseServices.ObjectId.ToString` | the overrides of a C# struct, and `Equals(ObjectId)` of `IEquatable`; `ToString` writes the handle where AutoCAD writes an address | M02 |
| `DatabaseServices.Handle` | a `readonly` struct that is also `IEquatable` | M02 |
| `DatabaseServices.Handle.Equals`, `DatabaseServices.Handle.GetHashCode`, `DatabaseServices.Handle.ToString` | the overrides of a C# struct, and `Equals(Handle)` of `IEquatable` | M02 |
| `Geometry.Vector3d` | a `readonly` struct that is also `IEquatable` | M02 |
| `Geometry.Vector3d.Equals`, `Geometry.Vector3d.GetHashCode`, `Geometry.Vector3d.ToString` | the overrides of a C# struct, and `Equals(Vector3d)` of `IEquatable` | M02 |
| `Geometry.Point3d` | a `readonly` struct that is also `IEquatable` | M02 |
| `Geometry.Point3d.Equals`, `Geometry.Point3d.GetHashCode`, `Geometry.Point3d.ToString` | the overrides of a C# struct, and `Equals(Point3d)` of `IEquatable` | M02 |
| `Runtime.Exception.ErrorStatus` | read only here; AutoCAD's can be set | M04 |
