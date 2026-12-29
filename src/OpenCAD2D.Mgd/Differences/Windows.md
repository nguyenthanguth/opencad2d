# OpenCAD2D.Windows

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Windows.Window.GetWndPtr`, `Windows.Window.DeleteUnmanagedObject`, `Windows.Window.Window`, `Windows.DocumentWindow` | the members over a native pointer and the tabs of a tool's own | M25 |
| `Windows.StatusBar.GetDefaultPane`, `Windows.StatusBar.RemoveDefaultPane` | the app's own panes are not given to a tool, which adds its own beside them | M28 |
| `Windows.StatusBar.Window` | the status bar is no window of its own | M28 |
| `Windows.StatusBarItem.DisplayContextMenu` | .NET 8 has no System.Windows.Forms.ContextMenu; a tool shows a ContextMenuStrip of its own at PointToScreen | M28 |
| `Windows.StatusBarItem.DeleteUnmanagedObject`, `Windows.StatusBarItem.StatusBarItem`, `Windows.Pane.Pane`, `Windows.TrayItem.TrayItem`, `Windows.TrayItemBubbleWindow.DeleteUnmanagedObject` | the members over a native pointer: there is no native object | M28 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Windows.PaneCollection.Count`, `Windows.TrayItemCollection.Count` | read only: a count is not set | M28 |
| `Windows.PaneCollection.IsFixedSize`, `Windows.PaneCollection.IsReadOnly`, `Windows.TrayItemCollection.IsFixedSize`, `Windows.TrayItemCollection.IsReadOnly`, `Windows.MenuItemCollection.IsFixedSize`, `Windows.MenuItemCollection.IsReadOnly` | not declared virtual, which C# refuses in a sealed class | M28 |
| `Windows.ColorDialog` | the app's Select Color dialog, which has no Color Books tab; it starts on ByLayer with ByLayer and ByBlock offered (AutoCAD's start was not measured) | M28 |
| `Windows.LinetypeDialog`, `Windows.LineWeightDialog` | the app's Select Linetype dialog and the list of its Lineweight Settings; they start on the current linetype and on ByLayer (AutoCAD's start was not measured) | M28 |
| `Windows.OpenFileDialog`, `Windows.SaveFileDialog` | the dialog of Windows, as getfiled; the dialog name keeps nothing, and the flags of URLs, FTP, remote files and shell extensions change nothing | M28 |
| `Windows.Pane.MaximumWidth` | with 0 the pane stops at 300 pixels, so that long words leave the app's own buttons on the bar | M28 |
| `Windows.Pane.Style` | NoBorders and PopOut are drawn; Stretch, Command and PopUp draw as Normal | M28 |
| `Windows.TrayItem.ShowBubbleWindow` | a bubble of the app's look, which goes after ten seconds; only a web page is opened from its link | M28 |

## Not made

| Name | Why |
|---|---|
| `Windows.LayerTransparencyDialog` | the app has no dialog of its own that asks for a transparency |
| `Windows.PlotStyleDialog` | plot styles of objects are not made in OpenCAD2D.Mgd (no `PlotStyleNameId`), so there is nothing to give the name to |
| `Windows.OpenFileOrFolderDialog` | Windows has no dialog that picks a file or a folder at once; `OpenFileDialog` with `AllowFoldersOnly` picks a folder |
