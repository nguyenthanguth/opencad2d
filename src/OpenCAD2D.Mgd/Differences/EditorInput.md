# OpenCAD2D.EditorInput

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `EditorInput.Editor.PointMonitor`, `EditorInput.Editor.PointFilter`, `EditorInput.Editor.Rollover`, `EditorInput.Editor.MouseHasMoved` | what follows the cursor | M24 |
| `EditorInput.Editor.DrawVector`, `EditorInput.Editor.DrawVectors` | temporary graphics | M23 |
| `EditorInput.Editor.GetCurrentView`, `EditorInput.Editor.SetCurrentView`, `EditorInput.Editor.UpdateTiledViewportsFromDatabase`, `EditorInput.Editor.UpdateTiledViewportsInDatabase` | views and the records of the tiled viewports | M10 |
| `EditorInput.Editor.ApplyCurDwgLayerTableChanges`, `EditorInput.Editor.PostCommandPrompt`, `EditorInput.Editor.TurnForcedPickOn`, `EditorInput.Editor.TurnForcedPickOff`, `EditorInput.Editor.TurnSubentityWindowSelectionOn`, `EditorInput.Editor.TurnSubentityWindowSelectionOff`, `EditorInput.Editor.UseCommandLineInterface` | rarely used; no tool surveyed calls them | M18 |
| `EditorInput.Editor` | its base `MarshalByRefObject` | M18 |
| `EditorInput.SelectionAddedEventArgs.AddSubEntity`, `EditorInput.SelectionAddedEventArgs.RemoveSubEntity`, `EditorInput.SelectionAddedEventArgs.Highlight`, `EditorInput.SelectionRemovedEventArgs.RemoveSubentity`, `EditorInput.PromptForSelectionEndingEventArgs.AddSubEntity`, `EditorInput.PromptForSelectionEndingEventArgs.RemoveSubEntity`, `EditorInput.SelectedSubObject.SelectedSubObject`, `EditorInput.SelectedSubObject.FullSubentityPath` | parts of solids, which are out of scope; `GetSubentities` gives null, as AutoCAD 2021 does for 2D objects | none |
| `EditorInput.DrawJig.ViewportDraw` | what is drawn for each viewport | M23 |
| `EditorInput.Jig.GetDynamicDimensionData`, `EditorInput.Jig.OnDimensionValueChanged` | dimensions of the dynamic input of a tool's own | none |
| `EditorInput.JigPromptOptions.CalculateResult`, `EditorInput.JigPromptOptions.CommonInit` | AutoCAD's own plumbing of the question | none |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `EditorInput.Editor` | `Editor` and `ShowAlertDialog` called on a thread the tool started throw `InvalidOperationException` (AutoCAD 2021 lets it through in its console). `GetPoint` and the others called by a window of the tool's own, outside a command, interrupt a command running as a question of AutoLISP does; not measured in AutoCAD, whose console has no window | M01 |
| `EditorInput.Editor.GetDistance`, `EditorInput.Editor.GetAngle` | Enter refused at " Specify second point:" raises no second question of the events | M16 |
| `EditorInput.Editor.PromptingForPoint`, `EditorInput.Editor.PromptedForPoint` and the other events of the questions | a handler that throws ends the call and the events go on being raised (AutoCAD 2021 raises none any more). The questions of the app's commands and of AutoLISP are told as our commands ask them: CIRCLE's radius asks a point, -LAYER's colour a keyword; Esc at them raises no Prompted event | M16 |
| `EditorInput.Editor.GetPoint`, `EditorInput.Editor.GetDistance` | a message of several lines is written whole once, not again after each refusal. Where any text is taken, "<45" and "*3,3" may be read as AutoCAD's angle override and text the other way round: AutoCAD 2021 overrides the angle at a point prompt and takes "*3,3" as a text at a distance | M16 |
| `EditorInput.Editor.Command` | a prompt left asking is cancelled with its line written once (AutoCAD 2021 writes it twice); a pause asks the command's own prompt and Esc at it cancels and throws eUserBreak (pauses could not be measured: AutoCAD's console hangs on them). Inside a transaction a command erases an object the tool holds open for write (AutoCAD 2021 refuses the object and asks again) | M16 |
| `EditorInput.Editor.CommandAsync` | a command it leaves asking is cancelled at once (AutoCAD 2021 keeps it until the tool's command ends) | M16 |
| `EditorInput.Editor.CurrentUserCoordinateSystem` | a system not parallel to the world's XY plane, seen from above, is refused with eInvalidInput: a mirrored or a tilted one | M16 |
| `EditorInput.Editor.GetFileNameForOpen`, `EditorInput.Editor.GetFileNameForSave` | a URL is refused with words, never downloaded | M16 |
| `EditorInput.Editor.PointToScreen`, `EditorInput.Editor.PointToWorld` | pixels of the drawing area of the current viewport, whatever number is given; with no window eNotApplicable | M16 |
| `EditorInput.Editor.TraceBoundary` | polylines only: an area with an ellipse or a spline in it gives none, with BOUNDARY's words (AutoCAD 2021 gives a region), and there is no `Region` yet. The islands come from the innermost out, and each polyline starts where the app's BOUNDARY starts it | M16 |
| `EditorInput.Editor.Snap` | the aperture is the app's (APERTURE at the view's scale) | M16 |
| `EditorInput.KeywordCollection.CopyTo` | copies into any array with room (AutoCAD 2021 only into one of exactly Count at 0) | M16 |
| `EditorInput.KeywordCollection.Count` | not virtual | M01 |
| `EditorInput.PromptOptions` | a `null` options object throws `ArgumentNullException` (AutoCAD 2021: `NullReferenceException`) | M01 |
| `EditorInput.Keyword` | a keyword with a space in it is one keyword (AutoCAD 2021 takes the first word) | M01 |
| `EditorInput.SelectedObject.SelectedObject`, `EditorInput.SelectedObject.GraphicsSystemMarker`, `EditorInput.SelectedSubObject.GraphicsSystemMarker`, `EditorInput.PickPointSelectedObject.PickPointSelectedObject`, `EditorInput.CrossingOrWindowSelectedObject.CrossingOrWindowSelectedObject`, `EditorInput.FenceSelectedObject.FenceSelectedObject` | the constructors and properties of a `long` marker, which AutoCAD marks obsolete, are not made | M17 |
| `EditorInput.PickPointSelectedObject.ToString`, `EditorInput.CrossingOrWindowSelectedObject.ToString`, `EditorInput.FenceSelectedObject.ToString`, `EditorInput.PromptSelectionResult.ToString`, `EditorInput.SelectionSet` | overrides of the class; `SelectionSet` names `IEnumerable` as well, and the parameter of its `Dispose(bool)` another name | M17 |
| `EditorInput.SelectionSet.Dispose` | the parameter is `disposing` | M17 |
| `EditorInput.EditorUserInteraction.Dispose` | no protected `Dispose(bool)`: there is nothing else to let go of | M16 |
| `EditorInput.SelectionAddedEventArgs.Dispose`, `EditorInput.SelectionRemovedEventArgs.Dispose`, `EditorInput.PromptForSelectionEndingEventArgs.Dispose`, `EditorInput.PromptForEntityEndingEventArgs.Dispose` | no protected `Dispose(bool)`: there is nothing to let go of | M17 |
| `EditorInput.Editor.GetSelection` | The command line's own "Select objects:" is asked, so a window's second corner reads "Specify opposite corner or [Fence/WPolygon/CPolygon]:" (AutoCAD's console: "Specify opposite corner:"), and a message of several lines is written whole once, not at each repeat. A pick finds an object outside the view, a fence orders an object that runs along it by where it starts (AutoCAD 2021: after the others), the group option takes its members as method 0 in the order of their handles, and an object taken twice keeps how it was first taken. Where the objects selected before are all refused, the question ends after the first taken, without ", 1 total". A LISP expression typed there whose value is nil does not end the question (AutoCAD 2021 takes it as Enter, at a command's "Select objects:" too). With `AllowDuplicates`, objects put back by Undo may be given in another order, and after such an Undo a removal keeps the entries left (AutoCAD 2021 then answers Error) | M17 |
| `EditorInput.PromptSelectionOptions.KeywordInput`, `EditorInput.PromptSelectionOptions.UnknownInput`, `EditorInput.Editor.SelectionAdded`, `EditorInput.Editor.SelectionRemoved` | a handler may not ask a question of its own, which throws `InvalidOperationException` (AutoCAD 2021 asks it); where the command runs on a thread of its own, it is called on the drawing's thread while the tool's waits | M17 |
| `EditorInput.SelectionRemovedEventArgs.Remove` | the object stays in the set (AutoCAD 2021's console empties the whole set and answers Error once a handler calls it) | M17 |
| `EditorInput.SelectionDetails.Transform` | the last number of the matrix is 1 (AutoCAD 2021 gives 0 there; the rest is the same, and so is `GetNestedEntity`'s) | M17 |
| `EditorInput.Editor.GetNestedEntity` | an object of an external reference gives the reference itself | M14 |
| `EditorInput.Editor.Drag` | A question asked inside `Sampler` is asked where the answer is given ahead, as AutoCAD 2021's console asks it; while the cursor moves it is refused. Cancel returned for a place of the cursor keeps what was shown and the question waits. A `Sampler` that asks nothing gives the status Error, one that throws ends the command with its message (AutoCAD 2021 stops with a fatal error at both). `DraggingEnded`'s `Offset` is from the last point, not from where the cursor stood, and `Dragging` of a jig says the last question before it | M22 |
| `EditorInput.JigPrompts` | ORTHO, polar, object snaps and tracking apply as at the app's own prompts, whether `GovernedByOrthoMode` is set or not. `DoNotEchoCancelForCtrlC`, `AcceptMouseUpAsPoint`, `InitialBlankTerminatesInput`, `GovernedByUCSDetect`, `NoZDirectionOrtho` and `UseBasePointElevation` change nothing (AutoCAD 2021 gives a typed point no base elevation either). A text ends at a space only with `AnyBlankTerminatesInput` (not measured) | M22 |
| `EditorInput.JigPromptOptions.Cursor` | the crosshairs stay as they are; `RubberBand` draws the band | M22 |
| `EditorInput.PromptDragOptions.Cursor` | the app's cursor | M22 |
| `EditorInput.DragCallback` | the matrix is applied in world coordinates (under a turned UCS not measured in AutoCAD) | M22 |
