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
| `Runtime.Exception` | the constructors with an inner exception and the members that read it | M04 |
| `Runtime.RXClass` | every member but what the drawing's objects need; its base `RXObject` and its interfaces | M04 |
| `Runtime.CommandClassAttribute`, `Runtime.ExtensionApplicationAttribute` | the types; every public class is read | M19 |
| `Runtime.CommandMethodAttribute` | `GROUP.NAME` typed; `CommandFlags` other than `Transparent` and `UsePickSet` are taken and change nothing; `LocalizedNameId`, the shortcut menu and the help are kept and not used; the interface `ICommandLineCallable` | M19 |
| `ApplicationServices.Core.Application`, `ApplicationServices.Application` | every member but `DocumentManager` and `ShowAlertDialog` (system variables, windows, events, `Version`) | M18 |
| `ApplicationServices.DocumentCollection` | every member but `MdiActiveDocument`; `ICollection` | M18 |
| `ApplicationServices.Document` | every member but `Name`, `Editor` and `LockDocument()`; its base `DisposableWrapper`; `Database` and `TransactionManager` | M02, M18 |
| `ApplicationServices.DocumentLock` | `Dispose(bool)`; nothing is locked | M18 |
| `EditorInput.Editor` | every member but `Document`, `WriteMessage`, `GetPoint`, `GetString`, `GetInteger`, `GetDouble` and `GetKeywords` (`GetCorner`, `GetDistance`, `GetAngle`, selection, `Command`, `StartUserInteraction`); its base `MarshalByRefObject` | M16, M17 |
| `EditorInput.PromptOptions`, `EditorInput.PromptCornerOptions.DoIt`, `EditorInput.PromptPointOptions.DoIt`, `EditorInput.PromptStringOptions.DoIt`, `EditorInput.PromptIntegerOptions.DoIt`, `EditorInput.PromptDoubleOptions.DoIt`, `EditorInput.PromptDoubleOptions.GetDefaultValueString`, `EditorInput.PromptKeywordOptions.DoIt` | `FormatPrompt`, `GetDefaultValueString`, `DoIt` | M16 |
| `EditorInput.PromptResult`, `EditorInput.PromptPointResult.ToString`, `EditorInput.PromptIntegerResult.ToString`, `EditorInput.PromptDoubleResult.ToString` | `ToString` as AutoCAD writes it | M16 |
| `Geometry.Point3d`, `Geometry.Point2d` | every member but the constructors from numbers, `X`, `Y`, `Z`, `Origin`, equality and `ToString` | M05 |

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
| `Runtime.Exception.ErrorStatus` | read only here; AutoCAD's can be set | M04 |
| `EditorInput.KeywordCollection.Count` | not virtual | M01 |
| `EditorInput.PromptOptions` | a `null` options object throws `ArgumentNullException` (AutoCAD 2021: `NullReferenceException`) | M01 |
| `EditorInput.Keyword` | a keyword with a space in it is one keyword (AutoCAD 2021 takes the first word) | M01 |
| `Runtime.IExtensionApplication` | `Terminate` runs when the tool is unloaded or reloaded as well as when the app closes: AutoCAD unloads no .NET tool | M01 |
| `Runtime.CommandMethodAttribute` | an `async void` command goes on after `await` on the window's thread, its command already ended; with no window the command waits for it. Another command started while a tool waits at a question hands the tool Cancel first and starts once the tool's code has returned. A tool that asks again each time it is told Cancel is stopped by `OperationCanceledException`; one that catches that and asks again is asked for real in the window, where it can keep the app from closing, and is left waiting for good on a thread of its own | M01 |
| `Runtime.CommandMethodAttribute.GlobalName`, `Runtime.CommandMethodAttribute.GroupName`, `Runtime.CommandMethodAttribute.LocalizedNameId`, `Runtime.CommandMethodAttribute.Flags`, `Runtime.CommandMethodAttribute.ContextMenuExtensionType`, `Runtime.CommandMethodAttribute.HelpFileName`, `Runtime.CommandMethodAttribute.HelpTopic` | not virtual, which no code of a tool can tell in a sealed class | M01 |
| `Geometry.Point3d.Equals`, `Geometry.Point3d.GetHashCode`, `Geometry.Point3d.ToString`, `Geometry.Point2d.Equals`, `Geometry.Point2d.GetHashCode`, `Geometry.Point2d.ToString` | marked virtual by the C# compiler, which no code of a tool can tell in a struct | M01 |
