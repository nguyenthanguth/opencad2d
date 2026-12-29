# OpenCAD2D.UI

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `UI.RibbonListButton` | every member; only the nested enum is made | M27 |
| `UI.TaskDialog.CreateFromFile`, `UI.TaskDialog.Load`, `UI.TaskDialog.Save`, `UI.TaskDialog.Source` | a task dialog described in XAML is AutoCAD's own format | M28 |
| `UI.TaskDialog.Id`, `UI.TaskDialog.EnableVerificationHandler`, `UI.TaskDialog.VerificationHandlerData` | no settings are kept of dialogs the user asked not to see again | M28 |
| `UI.TaskDialog.ExtraCheckBoxText`, `UI.TaskDialogCallbackArgs.ExtraCheckBoxChecked` | Windows' task dialog has one check box | M28 |
| `UI.TaskDialog.WindowImage`, `UI.TaskDialog.DefaultWindowImage`, `UI.TaskDialog.WidthInXP` | WindowIcon gives the picture of the title bar; there is no Windows XP here | M28 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `UI.TaskDialog.Show` | the overload with a second check box is not there | M28 |
| `UI.TaskDialogButton.Equals`, `UI.TaskDialogButton.GetHashCode` | C# declares them as overrides of a structure | M28 |
