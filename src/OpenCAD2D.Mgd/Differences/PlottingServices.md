# OpenCAD2D.PlottingServices

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `PlottingServices.DsdData.Dwf3dOptions` | 3D DWF: DWF is not written here, and `Publisher` refuses a list of a DWF kind with eNotApplicable | none |
| `PlottingServices.DsdEntryCollection.DeleteUnmanagedObject` | there is no native object behind a wrapper | none |
| `PlottingServices.HostAppServices`, `PlottingServices.PlotLogger` | the plot log: OpenCAD2D keeps none but the plot stamp's | none |
| `PlottingServices.PlotConfig.SaveToPC3` | OpenCAD2D describes no device in a file | none |
| `PlottingServices.PlotInfoValidator.IsCustomPossible` | sheets of a size of their own, which need a PC3 file to hold them | none |
| `PlottingServices.PlotConfigInfoCollection.DeleteUnmanagedObject`, `PlottingServices.PlotEngine.DeleteUnmanagedObject`, `PlottingServices.PlotProgress.DeleteUnmanagedObject`, `PlottingServices.PlotProgressDialog.DeleteUnmanagedObject`, `PlottingServices.PreviewEndPlotInfo.DeleteUnmanagedObject` | there is no native object behind a wrapper | none |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `PlottingServices.PlotConfigManager.StdConfigNames`, `PlottingServices.PlotConfigManager.get_StdConfigNames`, `PlottingServices.PlotProgressDialog.PlotMsgString`, `PlottingServices.PlotProgressDialog.get_PlotMsgString`, `PlottingServices.PlotProgressDialog.set_PlotMsgString` | an indexed property of C++, which C# calls by its accessors: they are methods here, so that the call is the same | none |
| `PlottingServices.PlotConfigInfoCollection.Count`, `PlottingServices.PlotConfigInfo.Clone` | not virtual and an override, which no code of a tool can tell | none |
| `PlottingServices.PlotEngine` | the window draws the pages, so with no window BeginDocument or EndGenerateGraphics is eNotApplicable. A page is drawn as the drawing is at EndGenerateGraphics, its fields evaluated as the first page of its document is drawn; a PDF is written at EndDocument, also where the last page was not said to be the last, where AutoCAD 2021 leaves an empty file. An engine a command left behind does not stop the next command's plot. Plotting is always in the foreground, whatever BACKGROUNDPLOT says | none |
| `PlottingServices.PlotEngine.BeginPage` | a PNG or a JPG holds one page: a second is eInvalidEngineState | none |
| `PlottingServices.PlotEngine.EndPlot` | the engine may begin another plot after it | none |
| `PlottingServices.PlotFactory.CreatePreviewEngine` | the preview is the app's window, with Plot and Close: no next or previous sheet, so the status is Plot or Normal | none |
| `PlottingServices.PlotInfo.OverrideSettings`, `PlottingServices.PlotInfo.ValidatedSettings`, `PlottingServices.PlotInfo.ValidatedConfig`, `PlottingServices.PlotInfo.DeviceOverride` | null where none is set, where AutoCAD 2021 throws | none |
| `PlottingServices.PlotInfoValidator.Validate` | the sheet of a printer alone is matched, by its size; the weights and the threshold are kept and not used; a disabled policy refuses only a printer's sheet that is not there | none |
| `PlottingServices.PlotConfig` | the writers' driver, tag line and dots an inch are OpenCAD2D's; a printer's port, server and dots are not asked of Windows | none |
| `PlottingServices.PlotConfigManager.ColorDependentPlotStyles`, `PlottingServices.PlotConfigManager.NamedPlotStyles` | the tables OpenCAD2D lists, by name; AutoCAD 2021 gives full paths of its folder | none |
| `PlottingServices.PlotConfigManager.RefreshList`, `PlottingServices.PlotConfig.RefreshMediaNameList` | the lists are read at each call, so what they ask for is so already | none |
| `PlottingServices.PlotPageInfo.*` | the counts are of the objects of the space itself, and one for the sheet | none |
| `PlottingServices.PlotProgress`, `PlottingServices.PlotProgressDialog` | shown by the app's panel of a long work, with its title and one Cancel; Esc cancels the plot. With no window nothing is shown and nothing cancels | none |
| `PlottingServices.PlotReactorManager` | a handler added to any manager hears every plot. For the app's own plots BeginPlot carries no progress and the settings are the layout's with the device plotted on; each file the app writes is a plot of its own | none |
| `PlottingServices.DsdData` | `WriteDsd` writes a page setup a sheet names (`Setup=Big\|b.dwg`), where AutoCAD 2021 leaves `Setup=` empty, and keeps keys it does not know within the known sections of a list it read; `ReadDsd` keeps a sheet whose page setup drawing is not there, which AutoCAD 2021 drops. `LogFilePath` is kept and no log is written | none |
| `PlottingServices.DsdEntryCollection`, `PlottingServices.DsdEntryCollection.Count` | `IEnumerable`, which `ICollection` brings; `Count` is not virtual, which no code of a tool can tell of a sealed class | none |
