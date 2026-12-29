# OpenCAD2D.DatabaseServices

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `DatabaseServices.AngularConstraint`, `DatabaseServices.Assoc2dConstraintGroup`, `DatabaseServices.AssocArrayPathParameters`, `DatabaseServices.AssocArrayPolarParameters`, `DatabaseServices.DistanceConstraint`, `DatabaseServices.GeometricalConstraint`, `DatabaseServices.RadiusDiameterConstraint` | every member; only the nested enums are made | M15 |
| `DatabaseServices.BlockPropertiesTable`, `DatabaseServices.TextEditor`, `DatabaseServices.TextEditorParagraph`, `DatabaseServices.TextEditorParagraphTab`, `DatabaseServices.TextEditorSelectionbase`, `DatabaseServices.TextEditorStack` | every member; only the nested enums are made | M09 |
| `DatabaseServices.CompoundObjectId` | every member; only the nested enum is made | M07 |
| `DatabaseServices.GripData`, `DatabaseServices.GripMode`, `DatabaseServices.MultiModesGripPE` | every member; only the nested enums are made | M24 |
| `DatabaseServices.Ole2Frame` | every member; only the nested enum is made | M12 |
| `DatabaseServices.DBPoint`, `DatabaseServices.Ray`, `DatabaseServices.Solid` | what AutoCAD's have that no line of Tables/Wrappers.tsv or part written by hand makes | M08 |
| `DatabaseServices.DBObject`, `DatabaseServices.Entity`, `DatabaseServices.Database` | `LineWeight`, `TransformBy`, `Clone`, `SetDatabaseDefaults`, XData, the events, `CurrentSpaceId`, `NamedObjectsDictionaryId`, the header's variables, `DxfOut`, `Save`, `AddDBObject`, `DisableUndoRecording` and `UndoRecording`, and the rest | M07 |
| `DatabaseServices.Curve`, `DatabaseServices.Line`, `DatabaseServices.Circle` | the members of `Curve` and what `Line` and `Circle` have beyond their points, centre and radius; every other curve is read as an `Entity` | M08 |
| `DatabaseServices.DBText` | `Justify`, `AlignmentPoint`, `Oblique`, `Thickness`, `TextStyleId`; a block filled before it is added to the block table | M09 |
| `DatabaseServices.SymbolTable`, `DatabaseServices.SymbolTableRecord`, `DatabaseServices.BlockTable`, `DatabaseServices.BlockTableRecord`, `DatabaseServices.LayerTable`, `DatabaseServices.LayerTableRecord`, `DatabaseServices.SymbolTableEnumerator`, `DatabaseServices.BlockTableRecordEnumerator` | the other tables and records, dictionaries, layouts, viewports; `LayoutId`, `IncludingErased`, the base `DisposableWrapper` of the walkers and the other members not made | M10 |
| `DatabaseServices.HostApplicationServices.Product`, `DatabaseServices.HostApplicationServices.Program`, `DatabaseServices.HostApplicationServices.CompanyName`, `DatabaseServices.HostApplicationServices.FindFile` | the names are OpenCAD2D's own; `FindFile` looks in the drawing's folder and OpenCAD2D's support folders, so a file of AutoCAD's own (`txt.shx`, `acad.pat`) is eFilerError unless the user has put it there | M18 |
| `DatabaseServices.HostApplicationServices` | without the base `RXObject`, the addresses of the web (`GetRemoteFile`, `PutRemoteFile`, `GetUrl`), `LoadApplication`, the registry keys, `ColorBookLocation`, `FontMapFileName`, `FatalError`, `UserBreak` and `NotifyCorruptDrawingFoundOnOpen`: OpenCAD2D has no counterpart of them for a tool | M18 |
| `DatabaseServices.ObjectId`, `DatabaseServices.Handle`, `DatabaseServices.Transaction`, `DatabaseServices.TransactionManager`, `DatabaseServices.OpenCloseTransaction` | the members not made, the bases `RXObject` and `DisposableWrapper`; an `OpenCloseTransaction` has what it has from `Transaction` and no constructor of its own | M07 |
| `DatabaseServices.Extents3d.AddBlockExtents` | the box of a block's entities | M07 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `DatabaseServices.DBPoint.DBPoint`, `DatabaseServices.DBPoint.Position`, `DatabaseServices.DBPoint.Normal`, `DatabaseServices.DBPoint.Thickness`, `DatabaseServices.DBPoint.EcsRotation`, `DatabaseServices.Ray.BasePoint`, `DatabaseServices.Ray.SecondPoint`, `DatabaseServices.Solid.Solid`, `DatabaseServices.Solid.Normal`, `DatabaseServices.Solid.Thickness`, `DatabaseServices.Solid.SetPointAt` | a number that is not finite is refused with eInvalidInput in every setter and constructor: AutoCAD 2021 takes NaN into the drawing, the library's writers do not | M03 |
| `DatabaseServices.Ray.UnitDir` | the zero vector is refused with eInvalidInput: AutoCAD 2021 keeps a ray of no direction, and takes one shorter than 1e-12 as zero, where OpenCAD2D makes it of length 1 | M03 |
| `DatabaseServices.Solid.GetPointAt` | a corner of a file's solid that stands at another elevation than the rest reads as the file has it; not measured in AutoCAD 2021 | M08 |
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
| `DatabaseServices.TypedValue.Equals`, `DatabaseServices.TypedValue.GetHashCode`, `DatabaseServices.TypedValue.ToString` | the overrides of C# | M04 |
| `DatabaseServices.Entity.Color` | the foreground, a layer off and a pen, which AutoCAD 2021 keeps on an entity, are eInvalidInput: a drawing of OpenCAD2D holds no such colour | M04 |
| `DatabaseServices.LayerTableRecord.Color` | none, a negative index, the foreground, a layer off and a pen, which AutoCAD 2021 keeps on a layer, are eInvalidInput | M04 |
| `DatabaseServices.Database.Cecolor` | the foreground and a pen, which AutoCAD 2021 keeps, are eInvalidInput; a DXF keeps the nearest index of a true colour, as AutoCAD's does | M04 |
| `DatabaseServices.Database.Cetransparency` | an alpha below 25, more than 90 per cent clear, is eInvalidInput; AutoCAD 2021 takes it, 0 too | M04 |
| `DatabaseServices.Entity.Transparency` | a drawing read from a file older than R2004 keeps the form of its file: a true colour, a colour of a book or a transparency given to an entity, a true colour given to a layer or to `Cecolor`, and such an entity appended, are eInvalidInput and change nothing; AutoCAD 2021 takes them in an R12 and an R2000 drawing | M04 |
| `DatabaseServices.ResultBuffer.Create`, `DatabaseServices.ResultBuffer.DeleteUnmanagedObject` | there is no native buffer here | M17 |
| `DatabaseServices.ResultBuffer.Equals`, `DatabaseServices.ResultBuffer.GetHashCode`, `DatabaseServices.ResultBuffer.ToString` | overrides of the class; equal buffers have one hash, where AutoCAD 2021 gives them two | M17 |
