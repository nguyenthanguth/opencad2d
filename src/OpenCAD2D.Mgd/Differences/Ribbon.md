# OpenCAD2D.Ribbon

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Ribbon.Rule` | every member; only the nested enum is made: the app picks contextual tabs by `ShowContextualTab` alone, with no rules | none |
| `Ribbon.RibbonPaletteSet.ContextualTabDisplayed` | no rules show a tab by themselves, so there is nothing to tell of | none |
| `Ribbon.RibbonPaletteSet.Destroy`, `Ribbon.RibbonPaletteSet.DockStateChanged`, `Ribbon.RibbonPaletteSet.HideFileTabControl`, `Ribbon.RibbonPaletteSet.KeepFocus`, `Ribbon.RibbonPaletteSet.Moved`, `Ribbon.RibbonPaletteSet.ResizeControl`, `Ribbon.RibbonPaletteSet.RestoreRibbonState`, `Ribbon.RibbonPaletteSet.SaveRibbonState`, `Ribbon.RibbonPaletteSet.ShowFileTabControl`, `Ribbon.RibbonPaletteSet.TabActivated`, `Ribbon.RibbonPaletteSet.TabLoaded`, `Ribbon.RibbonPaletteSet.UpdateCommandButtonImages`, `Ribbon.RibbonPaletteSet.UpdateFileTabDisplay`, `Ribbon.RibbonPaletteSet.Visible`, `Ribbon.RibbonPaletteSet.VisibleChanged`, `Ribbon.RibbonPaletteSet.WorkspaceLoaded`, `Ribbon.RibbonPaletteSet.WorkspaceUnloading`, `Ribbon.RibbonServices.GetRibbonDynamicHelpData` | the ribbon is part of the window: it is not hidden, docked or kept by a workspace | none |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Ribbon.RibbonPaletteSet` | no `PaletteSet`: the ribbon is the top of the window | M26 |
| `Ribbon.RibbonServices.CreateRibbonPaletteSet` | gives the palette also before the window is there, and where there is none | M26 |
