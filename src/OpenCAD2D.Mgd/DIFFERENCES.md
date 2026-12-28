# OpenCAD2D.Mgd and AutoCAD 2021's managed interface

What differs, and what is not there yet. A member that is not there does not exist, so that a tool that needs it does not
build. "M07" and so on are the work packages that bring it.

## To come

| What | Package |
|---|---|
| The rest of `DBObject`, `Entity` (`Color`, `LineWeight`, `Transparency`, `TransformBy`, `Clone`, `SetDatabaseDefaults`, XData, the events) and `Database` (`CurrentSpaceId`, `NamedObjectsDictionaryId`, the header's variables, `DxfOut`, `Save`, `AddDBObject`) | M07 |
| `Colors` | M04 |
| `Point3d` and `Vector3d` beyond their three numbers | M05 |
| Curves other than `Line` and `Circle`, and the members of `Curve`: every other entity is read as an `Entity` | M08 |
| `DBText.Justify`, `AlignmentPoint`, `Oblique`, `Thickness`, `TextStyleId`; a block filled before it is added to the block table | M09 |
| The other tables and records, dictionaries, layouts, viewports; `BlockTableRecord.LayoutId`, `IncludingErased` | M10 |
| Deep cloning, `Insert`, `Wblock` | M14 |
| The document's `TransactionManager`, document locks, events of documents | M18 |

## Differences

- A write to an object that is not open for write throws `eNotOpenForWrite`. AutoCAD 2021 stops with a fatal error.
- One object has one wrapper while it is open: two `GetObject` calls of a transaction give the same reference, where AutoCAD gives
  two wrappers of one object.
- `AddNewlyCreatedDBObject` of an object in no drawing throws `eNotInDatabase`. The AutoCAD console hangs on it.
- `AppendEntity` to a block that is not yet in the block table throws `eNotInDatabase`. AutoCAD takes it.
- An entity of an owner of OpenCAD2D (a model's mark, say) is not opened for write (`eNotAllowedForThisProxy`): the owner takes
  its edits through commands only.
- `Erase(false)` brings back an entity erased since the drawing was last read back (by U or an abort); one erased before
  stays erased (`eNotImplementedYet`). Erased table records are not brought back.
- After U, `GetObject(id, mode, true)` of an object the tool never held answers `eWasErased`; AutoCAD gives the erased object.
  An object the tool held before reads as it was.
- `DBObject.Cancel` is for objects `ObjectId.Open` opened. Where two are open for write at once, cancelling the one opened
  first also takes back what the other wrote since.
- A layer or a block with an empty name is refused (`eInvalidInput`); AutoCAD takes it.
- A transaction of a document's drawing left open when its command ends stays open, as in AutoCAD; what it had written joins
  the command's undo step, so a later `Abort` takes back only what it wrote after that.
- `ReadDwgFile` reads the file whole and keeps no lock on it, whatever the sharing asked; a drawing with a password is not read.
  `SaveAs` writes R2000 to 2018.
- `new Database(true, x)` has no `*Paper_Space0`.
