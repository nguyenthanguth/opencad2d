# OpenCAD2D.StatusBar

## Not made

The status bar of AutoCAD's own window library, its items WPF objects with templates of their own. A tool puts its
panes and tray items on the bar with `OpenCAD2D.Windows.Pane` and `TrayItem`.

| Name | Why |
|---|---|
| `StatusBar.StatusBar`, `StatusBar.StatusBarItem`, `StatusBar.Pane`, `StatusBar.TrayItem`, `StatusBar.BubbleWindow`, `StatusBar.BubbleWindowClosedEventArgs` | the same things are `Windows.StatusBar`, `Windows.Pane`, `Windows.TrayItem` and `Windows.TrayItemBubbleWindow` |
| `StatusBar.CustomPane`, `StatusBar.CustomTrayItem`, `StatusBar.PopupPane`, `StatusBar.MenuItem`, `StatusBar.Divider`, `StatusBar.ProgressTrayItem`, `StatusBar.HybridStatusBarItem`, `StatusBar.HardwareAccelerationPane`, `StatusBar.StatusBarToolTip`, `StatusBar.IProvideItems` | content, pop-up lists and templates of AutoCAD's own bar |
