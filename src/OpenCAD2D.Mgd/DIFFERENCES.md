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
| `Runtime.CommandMethodAttribute` | `GROUP.NAME` typed; `CommandFlags` other than `Transparent` and `UsePickSet` are taken and change nothing; `LocalizedNameId`, the shortcut menu and the help are kept and not used | M19 |
| `ApplicationServices.Core.Application`, `ApplicationServices.Application` | every member but `DocumentManager` and `ShowAlertDialog` (system variables, windows, events, `Version`) | M18 |
| `ApplicationServices.DocumentCollection` | every member but `MdiActiveDocument`; `ICollection` | M18 |
| `ApplicationServices.Document` | every member but `Name`, `Editor` and `LockDocument()`; its base `DisposableWrapper`; `Database` and `TransactionManager` | M02, M18 |
| `ApplicationServices.DocumentLock` | `Dispose(bool)`; nothing is locked | M18 |
| `EditorInput.Editor` | every member but `Document`, `WriteMessage`, `GetPoint`, `GetString`, `GetInteger`, `GetDouble` and `GetKeywords` (`GetCorner`, `GetDistance`, `GetAngle`, selection, `Command`, `StartUserInteraction`); its base `MarshalByRefObject` | M16, M17 |
| `EditorInput.PromptOptions`, `EditorInput.PromptCornerOptions.DoIt`, `EditorInput.PromptPointOptions.DoIt`, `EditorInput.PromptStringOptions.DoIt`, `EditorInput.PromptIntegerOptions.DoIt`, `EditorInput.PromptDoubleOptions.DoIt`, `EditorInput.PromptDoubleOptions.GetDefaultValueString`, `EditorInput.PromptKeywordOptions.DoIt` | `FormatPrompt`, `GetDefaultValueString`, `DoIt` | M16 |
| `EditorInput.PromptResult`, `EditorInput.PromptPointResult.ToString`, `EditorInput.PromptIntegerResult.ToString`, `EditorInput.PromptDoubleResult.ToString` | `ToString` as AutoCAD writes it | M16 |
| `DatabaseServices.DBObject`, `DatabaseServices.Entity`, `DatabaseServices.Database` | `Color`, `LineWeight`, `Transparency`, `TransformBy`, `Clone`, `SetDatabaseDefaults`, XData, the events, `CurrentSpaceId`, `NamedObjectsDictionaryId`, the header's variables, `DxfOut`, `Save`, `AddDBObject`, `DisableUndoRecording` and `UndoRecording`, and the rest | M07 |
| `DatabaseServices.Curve`, `DatabaseServices.Line`, `DatabaseServices.Circle` | the members of `Curve` and what `Line` and `Circle` have beyond their points, centre and radius; every other curve is read as an `Entity` | M08 |
| `DatabaseServices.DBText` | `Justify`, `AlignmentPoint`, `Oblique`, `Thickness`, `TextStyleId`; a block filled before it is added to the block table | M09 |
| `DatabaseServices.SymbolTable`, `DatabaseServices.SymbolTableRecord`, `DatabaseServices.BlockTable`, `DatabaseServices.BlockTableRecord`, `DatabaseServices.LayerTable`, `DatabaseServices.LayerTableRecord`, `DatabaseServices.SymbolTableEnumerator`, `DatabaseServices.BlockTableRecordEnumerator` | the other tables and records, dictionaries, layouts, viewports; `LayoutId`, `IncludingErased`, the base `DisposableWrapper` of the walkers and the other members not made | M10 |
| `DatabaseServices.HostApplicationServices`, `DatabaseServices.ObjectId`, `DatabaseServices.Handle`, `DatabaseServices.Transaction`, `DatabaseServices.TransactionManager`, `DatabaseServices.OpenCloseTransaction` | the members not made, the bases `RXObject` and `DisposableWrapper`; an `OpenCloseTransaction` has what it has from `Transaction` and no constructor of its own | M07 |
| `Geometry.Point3d`, `Geometry.Point2d` | every member but the constructors from numbers, `X`, `Y`, `Z`, `Origin`, equality and `ToString` | M05 |
| `Geometry.Vector3d` | every member but the constructor from numbers, `X`, `Y`, `Z` and equality | M05 |
| `Runtime.Dictionary.AtKeyAndIdPut`, `Runtime.Dictionary.AtPut`, `Runtime.Dictionary.Remove`, `Runtime.Dictionary.ResetKey` | a tool's own classes and services are not registered: the class dictionary is read only | M19 |
| `Runtime.SystemObjects.ServiceDictionary`, `Runtime.DynamicLinker.ModuleLoadAborted`, `Runtime.DynamicLinker.ModuleLoaded`, `Runtime.DynamicLinker.ModuleLoading`, `Runtime.DynamicLinker.ModuleUnloadAborted`, `Runtime.DynamicLinker.ModuleUnloaded`, `Runtime.DynamicLinker.ModuleUnloading`, `Runtime.DynamicLinkerEventArgs`, `Runtime.ModuleLoadAbortedEventHandler`, `Runtime.ModuleLoadedEventHandler`, `Runtime.ModuleLoadingEventHandler`, `Runtime.ModuleUnloadAbortedEventHandler`, `Runtime.ModuleUnloadedEventHandler`, `Runtime.ModuleUnloadingEventHandler`, `Runtime.ExtensionLoader`, `Runtime.Factory`, `Runtime.ICondition`, `Runtime.EnvVarExistsConditionAttribute`, `Runtime.FileExistsConditionAttribute`, `Runtime.PerDocumentClassAttribute`, `Runtime.LenientResourceManager`, `Runtime.SynchronizationContext` | not made: loading, the conditions of a bundle and their events | M19 |
| `Runtime.SystemObjects.Variables`, `Runtime.Variables`, `Runtime.Variable.RangeInfo`, `Runtime.SystemVariableEnumerator`, `Runtime.VariableChangedEventArgs`, `Runtime.VariableChangedEventHandler`, `Runtime.VariableChangingEventArgs`, `Runtime.VariableChangingEventHandler`, `Runtime.ProgressMeter`, `Runtime.ExceptionFilter`, `Runtime.UnhandledExceptionFilter`, `Runtime.ShowExceptionDialogHandler` | not made: system variables, the progress meter and the dialog of an unhandled exception | M18 |
| `Runtime.Dictionary` | the protected members of `IDictionary` (they are explicit ones here) | M19 |
| `Runtime.Overrule` | not made | M23, M24 |
| `Runtime.IMenuItem` | not made: menus | M28 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `DatabaseServices.DBPoint.DBPoint`, `DatabaseServices.DBPoint.Position`, `DatabaseServices.DBPoint.Normal`, `DatabaseServices.DBPoint.Thickness`, `DatabaseServices.DBPoint.EcsRotation`, `DatabaseServices.Ray.BasePoint`, `DatabaseServices.Ray.SecondPoint`, `DatabaseServices.Solid.Solid`, `DatabaseServices.Solid.Normal`, `DatabaseServices.Solid.Thickness`, `DatabaseServices.Solid.SetPointAt` | a number that is not finite is refused with eInvalidInput in every setter and constructor: AutoCAD 2021 takes NaN into the drawing, the library's writers do not | M03 |
| `DatabaseServices.Ray.UnitDir` | the zero vector is refused with eInvalidInput: AutoCAD 2021 keeps a ray of no direction, and takes one shorter than 1e-12 as zero, where OpenCAD2D makes it of length 1 | M03 |
| `DatabaseServices.Solid.GetPointAt` | a corner of a file's solid that stands at another elevation than the rest reads as the file has it; not measured in AutoCAD 2021 | M08 |
| `ApplicationServices.DocumentCollection` | a tool that is loaded while no drawing is open finds `MdiActiveDocument` null in `Initialize` | M01 |
| `ApplicationServices.Document` | a command's method that waits for an answer runs on the window's thread where the user typed or clicked it. Run by AutoLISP's `command`, a script, a program (Remote, MCP), a macro with words left, or started while another drawing's command waits, it runs on a thread of its own (STA): a window it shows then is not the main window's, a modeless one goes when the command ends, and the code must not call the app's WPF objects or `Dispatcher.Invoke` to the window's thread | M01 |
| `ApplicationServices.Core.Application.ShowAlertDialog` | with no window the lines are written on the command line | M01 |
| `ApplicationServices.DocumentCollection.MdiActiveDocument` | read only; a tool loaded while no drawing is open finds it null in `Initialize` | M18 |
| `EditorInput.Editor` | `Editor` and `ShowAlertDialog` called on a thread the tool started throw `InvalidOperationException` (AutoCAD 2021 lets it through in its console). `GetPoint` and the others called by a window of the tool's own, outside a command, interrupt a command running as a question of AutoLISP does; not measured in AutoCAD, whose console has no window | M01 |
| `EditorInput.KeywordCollection.Count` | not virtual | M01 |
| `EditorInput.PromptOptions` | a `null` options object throws `ArgumentNullException` (AutoCAD 2021: `NullReferenceException`) | M01 |
| `EditorInput.Keyword` | a keyword with a space in it is one keyword (AutoCAD 2021 takes the first word) | M01 |
| `Runtime.IExtensionApplication` | `Terminate` runs when the tool is unloaded or reloaded as well as when the app closes: AutoCAD unloads no .NET tool | M01 |
| `Runtime.CommandMethodAttribute` | an `async void` command goes on after `await` on the window's thread, its command already ended; with no window the command waits for it. Another command started while a tool waits at a question hands the tool Cancel first and starts once the tool's code has returned. A tool that asks again each time it is told Cancel is stopped by `OperationCanceledException`; one that catches that and asks again is asked for real in the window, where it can keep the app from closing, and is left waiting for good on a thread of its own. AutoCAD 2021 refuses to load a tool (`eDuplicateKey`) where a public class and one that derives from it both give a command and no `CommandClass` names the classes; here it loads | M01 |
| `Runtime.CommandMethodAttribute.GlobalName`, `Runtime.CommandMethodAttribute.GroupName`, `Runtime.CommandMethodAttribute.LocalizedNameId`, `Runtime.CommandMethodAttribute.Flags`, `Runtime.CommandMethodAttribute.ContextMenuExtensionType`, `Runtime.CommandMethodAttribute.HelpFileName`, `Runtime.CommandMethodAttribute.HelpTopic` | not virtual, which no code of a tool can tell in a sealed class | M01 |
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
| `Geometry.Point3d.Equals`, `Geometry.Point3d.GetHashCode`, `Geometry.Point3d.ToString`, `Geometry.Point2d.Equals`, `Geometry.Point2d.GetHashCode`, `Geometry.Point2d.ToString` | marked virtual by the C# compiler, which no code of a tool can tell in a struct | M01 |
| `Runtime.DisposableWrapper.Create`, `Runtime.DisposableWrapper.UnmanagedObject`, `Runtime.DisposableWrapper.DeleteUnmanagedObject`, `Runtime.DisposableWrapper.DisposableWrapper`, `Runtime.RXObject.Create`, `Runtime.RXObject.DeleteUnmanagedObject`, `Runtime.RXObject.QueryX`, `Runtime.RXObject.X`, `Runtime.RXObject.RXObject`, `Runtime.Interop.AttachUnmanagedObject`, `Runtime.Interop.DetachUnmanagedObject`, `Runtime.Interop.SetAutoDelete`, `Colors.Color.DeleteUnmanagedObject`, `Runtime.Dictionary.Dictionary` | there is no native object behind a wrapper: a tool has no pointer to make one of, ask or delete | M04 |
| `Runtime.DisposableWrapper.Dispose` | on a class, the class dictionary and the dynamic linker it does nothing, as there is one of each for every tool: AutoCAD 2021 ends the wrapper it gave, which then says `IsDisposed`, and after the linker's the next one it gives throws `NullReferenceException` | M04 |
| `Runtime.DynamicLinker.IsAppBusy`, `Runtime.DynamicLinker.IsAppMdiAware`, `Runtime.DynamicLinker.IsApplicationLocked`, `Runtime.DynamicLinker.SetAppBusy` | these ask about a loaded ARX application, and OpenCAD2D loads none | M04 |
| `Runtime.DynamicLinker` | no native module is loaded: `IsModuleLoaded` is false, `GetLoadedModules` empty, and loading or unloading throws `InvalidOperationException`, as AutoCAD 2021 does for a module it does not find | M04 |
| `Colors.Color.Audit`, `Colors.Color.DwgIn`, `Colors.Color.DwgOut`, `Colors.Color.DxfIn`, `Colors.Color.DxfOut` | a colour is read and written with its object; a tool has no filers of its own | M07 |
| `Colors.Color` | `FromNames` and `FromDictionaryName` refuse every colour of a book (eBadColor): OpenCAD2D has none, so `ColorName` and `BookName` are empty. A read of a disposed colour throws `ObjectDisposedException`, where AutoCAD 2021 stops with a fatal error | M04 |
| `Colors.Color.ColorValue` | of a negative index it is the colour of the index without its sign; AutoCAD 2021 gives another (-1 is 255,163,204) | M04 |
| `Colors.Color.Equals`, `Colors.Color.GetHashCode`, `Colors.Color.ToString`, `Colors.EntityColor.Equals`, `Colors.EntityColor.GetHashCode`, `Colors.Transparency.Equals`, `Colors.Transparency.GetHashCode`, `Colors.Transparency.ToString`, `DatabaseServices.TypedValue.Equals`, `DatabaseServices.TypedValue.GetHashCode`, `DatabaseServices.TypedValue.ToString` | the overrides of C#; the hash of an `EntityColor` is its number | M04 |
| `Colors.EntityColor`, `Colors.Transparency`, `DatabaseServices.TypedValue` | a `readonly` struct | M04 |
| `Colors.EntityColorCollection`, `Colors.TransparencyCollection` | also name `ICollection` and `IEnumerable`, which `IList` brings; `IList.Add` of another type throws `InvalidCastException` | M04 |
| `Runtime.Exception`, `Runtime.Exception.Exception`, `Runtime.Exception.GetObjectData` | no serialization: .NET 8 marks it obsolete | M04 |
| `Runtime.RegistryKey.GetBaseKey`, `Runtime.RegistryKey.Dispose` | without the protected `GetBaseKey(hive, view)` and `Dispose(bool)`, which no code of a tool can reach in a sealed class | M04 |
| `Runtime.Converter` | a unit that is none of the enum (0, 6) is eInvalidInput, where AutoCAD 2021 gives whatever is in memory; an angle that is not a number is written as 0; a raw angle of 1e300 or of infinity is written 6E+99 and 0, where AutoCAD 2021 writes a hundred and more digits of no meaning; at 20 places the last digit of a raw angle's seconds can differ | M04 |
| `Runtime.RXClass` | one object per class, so `ReferenceEquals` is true where AutoCAD gives two wrappers that are equal; no `AddX`, `DelX`, `GetX`, `QueryX` (protocol extensions) and no `EntityAlignment`; `GetRuntimeType` of an abstract class is that class, and of a class OpenCAD2D.Mgd has no type for yet the nearest above it; the application of an image's, a wipeout's and a polygon's classes is named by its first words (`WipeOut`); an object OpenCAD2D has no class of AutoCAD's for (a light, a surface, the sun) is `AcDbEntity` with its DXF name, or `AcDbObject` | M04, M29 |
| `Runtime.RXClass.AddX`, `Runtime.RXClass.DelX`, `Runtime.RXClass.GetX`, `Runtime.RXClass.QueryX`, `Runtime.RXClass.EntityAlignment` | no protocol extensions, and no alignment event yet | M29 |
| `Runtime.RXClass.Create` | answers `object`, as `DBObject` is not an `RXObject` here yet | M07 |
| `Runtime.Dictionary.Item` | read only | M19 |
| `Runtime.Dictionary` | the members of `IDictionary` are explicit ones; only the classes OpenCAD2D knows are in the class dictionary (AutoCAD 2021 has some 1,450) | M19 |
| `Runtime.LispFunctionAttribute`, `Runtime.LispFunctionAttribute.GlobalName`, `Runtime.LispFunctionAttribute.HelpFileName`, `Runtime.LispFunctionAttribute.HelpTopic`, `Runtime.LispFunctionAttribute.LocalizedNameId` | the method is not yet a function of AutoLISP; the properties are not virtual | M19 |
| `Runtime.Utilities.GetRedirectedRegistryValue`, `Runtime.Utilities.GetRedirectedRegistryValueMap` | there is no product key in the registry | M18 |
| `Runtime.CommandClassAttribute`, `Runtime.ExtensionApplicationAttribute` | without the COM interface `_Attribute` | M04 |

## Not made

Types of the two namespaces and of the root one that no bundle makes.

| Name | Why |
|---|---|
| `Autodesk.AutoCAD.UniqueString` | interns strings for native modules |
| `Runtime.ProfileCurve2d`, `Runtime.ExtractOption` | point clouds are left out of OpenCAD2D.Mgd |
| `Runtime.Marshaler`, `Runtime.ManagedHost`, `Runtime.RuntimeSystem`, `Runtime.WrapperAttribute`, `Runtime.SecuredApplicationAttribute` | native pointers, the host of .NET inside AutoCAD, custom ARX classes and RealDWG licences |
| `Runtime.IJavaScriptCallable`, `Runtime.JavaScriptCallbackAttribute`, `Runtime.JavaScriptClassAttribute` | web palettes |
