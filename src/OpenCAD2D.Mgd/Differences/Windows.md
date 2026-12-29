# OpenCAD2D.Windows

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Windows.StatusBar.GetDefaultPane`, `Windows.StatusBar.RemoveDefaultPane` | the app's own panes are not given to a tool, which adds its own beside them | M28 |
| `Windows.StatusBar.Window` | the status bar is no window of its own | M28 |
| `Windows.StatusBarItem.DisplayContextMenu` | .NET 8 has no System.Windows.Forms.ContextMenu; a tool shows a ContextMenuStrip of its own at PointToScreen | M28 |
| `Windows.StatusBarItem.DeleteUnmanagedObject`, `Windows.StatusBarItem.StatusBarItem`, `Windows.Pane.Pane`, `Windows.TrayItem.TrayItem`, `Windows.TrayItemBubbleWindow.DeleteUnmanagedObject` | the members over a native pointer: there is no native object | M28 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Windows.PaneCollection.Count`, `Windows.TrayItemCollection.Count` | read only: a count is not set | M28 |
| `Windows.PaneCollection.IsFixedSize`, `Windows.PaneCollection.IsReadOnly`, `Windows.TrayItemCollection.IsFixedSize`, `Windows.TrayItemCollection.IsReadOnly`, `Windows.MenuItemCollection.IsFixedSize`, `Windows.MenuItemCollection.IsReadOnly` | not declared virtual, which C# refuses in a sealed class | M28 |
| `Windows.PaletteSet` | one of the app's own palettes, not a window of AutoCAD's look: it floats or docks left or right, its palettes are tabs along the edge from the second on, and its close cross is always there. With a Guid the place, size and side the user left win over what the tool sets before it is first shown; what it sets afterwards applies | M25 |
| `Windows.PaletteSet.Add` | a Windows Forms control only: there is no palette of an HTML page | M25 |
| `Windows.PaletteSet.Visible` | false also while CLEANSCREEN or HIDEPALETTES hide it, so that `Visible = !Visible` shows it again | M25 |
| `Windows.PaletteSet.Dock`, `Windows.PaletteSet.DockEnabled` | Top and Bottom leave it floating and do not let it be dragged there | M25 |
| `Windows.PaletteSet.Size`, `Windows.PaletteSet.DeviceIndependentSize`, `Windows.PaletteSet.MinimumSize`, `Windows.PaletteSet.DeviceIndependentMinimumSize` | the size and least size of the floating set; a docked one has the width of its column | M25 |
| `Windows.PaletteSet.Style` | kept and read back; no flag changes the look | M25 |
| `Windows.PaletteSet.Icon`, `Windows.PaletteSet.LightThemedIcon`, `Windows.PaletteSet.DarkThemedIcon`, `Windows.PaletteSet.LargeLightThemedIcon`, `Windows.PaletteSet.LargeDarkThemedIcon` | kept and read back; the title draws no icon | M25 |
| `Windows.PaletteSet.Opacity`, `Windows.PaletteSet.EnableTransparency`, `Windows.PaletteSet.AutoRollUp`, `Windows.PaletteSet.RolledUp`, `Windows.PaletteSet.Anchored` | the app's palettes have no transparency, roll-up or anchoring: what is set is read back and nothing changes; `EnableTransparency` answers false | M25 |
| `Windows.PaletteSet.WindowState` | always Normal, and setting it changes nothing: docked, the set is part of the app's window | M25 |
| `Windows.PaletteSet.KeepFocus` | without it the drawing takes the keyboard once a button of the palette has drawn, sent a command or asked for a point; AutoCAD also gives it back as the mouse leaves | M25 |
| `Windows.PaletteAddContextMenuEventArgs.RemoveMenuItems` | the items of the app's menu stay | M25 |
| `Windows.Window.GetWndPtr`, `Windows.Window.DeleteUnmanagedObject`, `Windows.Window.Window` | members over a native pointer: there is no native object | M25 |
| `Windows.PaletteSet.AddVisualBrowser`, `Windows.PaletteSet.switchVisualBrowser` | a palette holds no web browser | M25 |
| `Windows.PaletteSet.PaletteSetShowDockBar`, `Windows.PaletteSetShowDockBarEventHandler`, `Windows.PaletteShowDockBarEventArgs`, `Windows.PaletteSetDockSite` | there is no dock bar of auto-hide and no dock site of a tool's own | M25 |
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
| `Windows.DocumentWindow` | a tool's own tabs among the drawings': the tabs along the drawing are the drawings' alone |
