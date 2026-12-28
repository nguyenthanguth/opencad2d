# OpenCAD2D.Mgd against AutoCAD 2021's managed API

What a type that has been begun does not have yet, and what behaves differently. A name that is not here and not in the
library is not begun. The names come from AutoCAD 2021's own assemblies; the behaviour was measured in accoreconsole.

## To come

| Type | Members | Package |
|---|---|---|
| `Runtime.CommandClassAttribute`, `Runtime.ExtensionApplicationAttribute` | the types; every public class is read | M19 |
| `Runtime.CommandMethodAttribute` | `GROUP.NAME` typed; `CommandFlags` other than `Transparent` and `UsePickSet` are taken and change nothing; `LocalizedNameId`, the shortcut menu and the help are kept and not used | M19 |
| `ApplicationServices.Application` | every member but `DocumentManager` and `ShowAlertDialog` (system variables, windows, events, `Version`) | M18 |
| `ApplicationServices.DocumentCollection` | every member but `MdiActiveDocument` | M18 |
| `ApplicationServices.Document` | every member but `Name`, `Editor` and `LockDocument()`; its base `DisposableWrapper`; `Database` and `TransactionManager` | M02, M18 |
| `ApplicationServices.DocumentLock` | `Dispose(bool)`; nothing is locked | M18 |
| `EditorInput.Editor` | every member but `Document`, `WriteMessage`, `GetPoint`, `GetString`, `GetInteger`, `GetDouble` and `GetKeywords` (`GetCorner`, `GetDistance`, `GetAngle`, selection, `Command`, `StartUserInteraction`) | M16, M17 |
| `EditorInput.PromptOptions` | `FormatPrompt`, `GetDefaultValueString`, `DoIt` | M16 |
| `EditorInput.PromptResult` and its kinds | `ToString` as AutoCAD writes it | M16 |
| `Geometry.Point3d`, `Geometry.Point2d` | every member but the constructors from numbers, `X`, `Y`, `Z`, `Origin`, equality and `ToString` | M05 |

## Behaves differently

- A command's method that waits for an answer runs on the window's thread where the user typed or clicked it. Run by
  AutoLISP's `command`, a script, a program (Remote, MCP), a macro with words left, or started while another drawing's
  command waits, it runs on a thread of its own: a window it shows then is not the main window's, and it must not touch the
  app's WPF objects.
- `Editor.GetPoint` and the others called by a window of the tool's own, outside a command, interrupt a command running as a
  question of AutoLISP does. Not measured in AutoCAD: accoreconsole has no window.
- A tool that is loaded while no drawing is open finds `MdiActiveDocument` null in `Initialize`.
- `IExtensionApplication.Terminate` runs when the tool is unloaded or reloaded as well as when the app closes: AutoCAD
  unloads no .NET tool.
- A tool that asks again each time it is told Esc is ended by the next command or the closing of its drawing; one that
  catches that too is left waiting on its thread for good, and its command ends.
- A `null` options object throws `ArgumentNullException` (AutoCAD 2021: `NullReferenceException`).
- A keyword with a space in it is one keyword (AutoCAD 2021 takes the first word).
