# OpenCAD2D.EditorInput

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `EditorInput.Editor` | the other questions (`GetCorner`, `GetDistance`, `GetAngle`, the file names), `Command`, `Drag`, `StartUserInteraction`, the views and the rest but `Document`, `WriteMessage`, `GetPoint`, `GetString`, `GetInteger`, `GetDouble`, `GetKeywords`, choosing objects and their events; `PointMonitor`, `Rollover` and the other events of the cursor are M24's; its base `MarshalByRefObject` | M16, M24 |
| `EditorInput.PromptOptions`, `EditorInput.PromptCornerOptions.DoIt`, `EditorInput.PromptPointOptions.DoIt`, `EditorInput.PromptStringOptions.DoIt`, `EditorInput.PromptIntegerOptions.DoIt`, `EditorInput.PromptDoubleOptions.DoIt`, `EditorInput.PromptDoubleOptions.GetDefaultValueString`, `EditorInput.PromptKeywordOptions.DoIt`, `EditorInput.PromptEntityOptions.DoIt`, `EditorInput.PromptNestedEntityOptions.DoIt` | `FormatPrompt`, `GetDefaultValueString`, `DoIt` | M16 |
| `EditorInput.PromptResult`, `EditorInput.PromptPointResult.ToString`, `EditorInput.PromptIntegerResult.ToString`, `EditorInput.PromptDoubleResult.ToString`, `EditorInput.PromptEntityResult.ToString`, `EditorInput.PromptNestedEntityResult.ToString` | `ToString` as AutoCAD writes it | M16 |
| `EditorInput.SelectionAddedEventArgs.AddSubEntity`, `EditorInput.SelectionAddedEventArgs.RemoveSubEntity`, `EditorInput.SelectionAddedEventArgs.Highlight`, `EditorInput.SelectionRemovedEventArgs.RemoveSubentity`, `EditorInput.PromptForSelectionEndingEventArgs.AddSubEntity`, `EditorInput.PromptForSelectionEndingEventArgs.RemoveSubEntity`, `EditorInput.SelectedSubObject.SelectedSubObject`, `EditorInput.SelectedSubObject.FullSubentityPath` | parts of solids, which are out of scope; `GetSubentities` gives null, as AutoCAD 2021 does for 2D objects | none |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `EditorInput.Editor` | `Editor` and `ShowAlertDialog` called on a thread the tool started throw `InvalidOperationException` (AutoCAD 2021 lets it through in its console). `GetPoint` and the others called by a window of the tool's own, outside a command, interrupt a command running as a question of AutoLISP does; not measured in AutoCAD, whose console has no window | M01 |
| `EditorInput.KeywordCollection.Count` | not virtual | M01 |
| `EditorInput.PromptOptions` | a `null` options object throws `ArgumentNullException` (AutoCAD 2021: `NullReferenceException`) | M01 |
| `EditorInput.Keyword` | a keyword with a space in it is one keyword (AutoCAD 2021 takes the first word) | M01 |
| `EditorInput.SelectedObject.SelectedObject`, `EditorInput.SelectedObject.GraphicsSystemMarker`, `EditorInput.SelectedSubObject.GraphicsSystemMarker`, `EditorInput.PickPointSelectedObject.PickPointSelectedObject`, `EditorInput.CrossingOrWindowSelectedObject.CrossingOrWindowSelectedObject`, `EditorInput.FenceSelectedObject.FenceSelectedObject` | the constructors and properties of a `long` marker, which AutoCAD marks obsolete, are not made | M17 |
| `EditorInput.PickPointSelectedObject.ToString`, `EditorInput.CrossingOrWindowSelectedObject.ToString`, `EditorInput.FenceSelectedObject.ToString`, `EditorInput.PromptSelectionResult.ToString`, `EditorInput.SelectionSet` | overrides of the class; `SelectionSet` names `IEnumerable` as well, and the parameter of its `Dispose(bool)` another name | M17 |
| `EditorInput.SelectionSet.Dispose` | the parameter is `disposing` | M17 |
| `EditorInput.SelectionAddedEventArgs.Dispose`, `EditorInput.SelectionRemovedEventArgs.Dispose`, `EditorInput.PromptForSelectionEndingEventArgs.Dispose`, `EditorInput.PromptForEntityEndingEventArgs.Dispose` | no protected `Dispose(bool)`: there is nothing to let go of | M17 |
| `EditorInput.Editor.GetSelection` | The command line's own "Select objects:" is asked, so a window's second corner reads "Specify opposite corner or [Fence/WPolygon/CPolygon]:" (AutoCAD's console: "Specify opposite corner:"), and a message of several lines is written whole once, not at each repeat. A pick finds an object outside the view, a fence orders an object that runs along it by where it starts (AutoCAD 2021: after the others), the group option takes its members as method 0 in the order of their handles, and an object taken twice keeps how it was first taken. Where the objects selected before are all refused, the question ends after the first taken, without ", 1 total" | M17 |
| `EditorInput.PromptSelectionOptions.KeywordInput`, `EditorInput.PromptSelectionOptions.UnknownInput`, `EditorInput.Editor.SelectionAdded`, `EditorInput.Editor.SelectionRemoved` | a handler may not ask a question of its own; where the command runs on a thread of its own, it is called on the drawing's thread while the tool's waits | M17 |
| `EditorInput.Editor.GetNestedEntity` | an object of an external reference gives the reference itself | M14 |
