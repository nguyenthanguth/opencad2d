# OpenCAD2D.Mgd against AutoCAD 2021's managed API

What a type that has been begun does not have yet, and what is otherwise than AutoCAD's. A type that is neither here nor in
the library is not begun. The names come from AutoCAD 2021's own assemblies; the behaviour was measured in accoreconsole.

A row is three cells: the names, what, and the bundle. A name stands in backticks, as written after `OpenCAD2D.`.

## To come

| Name | What is not there | Bundle |
|---|---|---|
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
