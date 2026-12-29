# OpenCAD2D.ApplicationServices

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `ApplicationServices.InplaceTextEditor`, `ApplicationServices.InplaceTextEditorSettings` | every member; only the nested enums are made | M18 |
| `ApplicationServices.Core.Application`, `ApplicationServices.Application` | every member but `DocumentManager`, `ShowAlertDialog` and `Invoke` (system variables, windows, events, `Version`) | M18 |
| `ApplicationServices.DocumentCollection` | every member but `MdiActiveDocument`; `ICollection` | M18 |
| `ApplicationServices.Document` | every member but `Name`, `Editor`, `LockDocument()` and `SendStringToExecute`; its base `DisposableWrapper` | M18 |
| `ApplicationServices.DocumentLock` | `Dispose(bool)`; nothing is locked | M18 |
| `ApplicationServices.TransactionManager` | what AutoCAD's has beyond the database's (`QueueForGraphicsFlush`, `FlushGraphics`, `EnableGraphicsFlush`) | M18 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `ApplicationServices.DocumentCollection` | a tool that is loaded while no drawing is open finds `MdiActiveDocument` null in `Initialize` | M01 |
| `ApplicationServices.Document` | a command's method that waits for an answer runs on the window's thread where the user typed or clicked it. Run by AutoLISP's `command`, a script, a program (Remote, MCP), a macro with words left, or started while another drawing's command waits, it runs on a thread of its own (STA): a window it shows then is not the main window's, a modeless one goes when the command ends, and the code must not call the app's WPF objects or `Dispatcher.Invoke` to the window's thread | M01 |
| `ApplicationServices.Core.Application.Invoke` | calls the `c:` commands of `defun`; `vl-acad-defun` is not supported by this AutoLISP, and `[LispFunction]` comes with M19. A function that asks is cancelled | M16 |
| `ApplicationServices.Document.SendStringToExecute` | `echoCommand` false writes what true does; a sent text does not answer a question the tool's own command asks next (AutoCAD 2021 does) | M16 |
| `ApplicationServices.Core.Application.ShowAlertDialog` | with no window the lines are written on the command line | M01 |
| `ApplicationServices.DocumentCollection.MdiActiveDocument` | read only; a tool loaded while no drawing is open finds it null in `Initialize` | M18 |
