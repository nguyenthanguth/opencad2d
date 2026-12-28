# OpenCAD2D.EditorInput

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `EditorInput.Editor` | every member but `Document`, `WriteMessage`, `GetPoint`, `GetString`, `GetInteger`, `GetDouble` and `GetKeywords` (`GetCorner`, `GetDistance`, `GetAngle`, selection, `Command`, `StartUserInteraction`); its base `MarshalByRefObject` | M16, M17 |
| `EditorInput.PromptOptions`, `EditorInput.PromptCornerOptions.DoIt`, `EditorInput.PromptPointOptions.DoIt`, `EditorInput.PromptStringOptions.DoIt`, `EditorInput.PromptIntegerOptions.DoIt`, `EditorInput.PromptDoubleOptions.DoIt`, `EditorInput.PromptDoubleOptions.GetDefaultValueString`, `EditorInput.PromptKeywordOptions.DoIt` | `FormatPrompt`, `GetDefaultValueString`, `DoIt` | M16 |
| `EditorInput.PromptResult`, `EditorInput.PromptPointResult.ToString`, `EditorInput.PromptIntegerResult.ToString`, `EditorInput.PromptDoubleResult.ToString` | `ToString` as AutoCAD writes it | M16 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `EditorInput.Editor` | `Editor` and `ShowAlertDialog` called on a thread the tool started throw `InvalidOperationException` (AutoCAD 2021 lets it through in its console). `GetPoint` and the others called by a window of the tool's own, outside a command, interrupt a command running as a question of AutoLISP does; not measured in AutoCAD, whose console has no window | M01 |
| `EditorInput.KeywordCollection.Count` | not virtual | M01 |
| `EditorInput.PromptOptions` | a `null` options object throws `ArgumentNullException` (AutoCAD 2021: `NullReferenceException`) | M01 |
| `EditorInput.Keyword` | a keyword with a space in it is one keyword (AutoCAD 2021 takes the first word) | M01 |
