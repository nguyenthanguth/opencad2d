# OpenCAD2D.Runtime

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Runtime.Variable` | every member; only the nested enums are made | M18 |
| `Runtime.CommandClassAttribute`, `Runtime.ExtensionApplicationAttribute` | the types; every public class is read | M19 |
| `Runtime.CommandMethodAttribute` | `GROUP.NAME` typed; `CommandFlags` other than `Transparent` and `UsePickSet` are taken and change nothing; `LocalizedNameId`, the shortcut menu and the help are kept and not used; the interface `ICommandLineCallable` | M19 |
| `Runtime.Exception` | the constructors with an inner exception and the members that read it | M04 |
| `Runtime.RXClass` | every member but `Name` and `DxfName`; its base `RXObject` | M07 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Runtime.IExtensionApplication` | `Terminate` runs when the tool is unloaded or reloaded as well as when the app closes: AutoCAD unloads no .NET tool | M01 |
| `Runtime.CommandMethodAttribute` | an `async void` command goes on after `await` on the window's thread, its command already ended; with no window the command waits for it. Another command started while a tool waits at a question hands the tool Cancel first and starts once the tool's code has returned. A tool that asks again each time it is told Cancel is stopped by `OperationCanceledException`; one that catches that and asks again is asked for real in the window, where it can keep the app from closing, and is left waiting for good on a thread of its own | M01 |
| `Runtime.CommandMethodAttribute.GlobalName`, `Runtime.CommandMethodAttribute.GroupName`, `Runtime.CommandMethodAttribute.LocalizedNameId`, `Runtime.CommandMethodAttribute.Flags`, `Runtime.CommandMethodAttribute.ContextMenuExtensionType`, `Runtime.CommandMethodAttribute.HelpFileName`, `Runtime.CommandMethodAttribute.HelpTopic` | not virtual, which no code of a tool can tell in a sealed class | M01 |
| `Runtime.Exception.ErrorStatus` | read only here; AutoCAD's can be set | M04 |
