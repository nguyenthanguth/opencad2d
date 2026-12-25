# Editing as AutoCAD does

How a drawing is changed in the presenter: every change is one edit and one undo step, a command asks its prompts on a
command line with AutoCAD's names and aliases, a click can snap to a point of the drawing, a grip drags a point, Properties
sets a value in place, and a layer is switched, frozen or locked. All of it works on a
[`CadDocument`](xref:OpenCAD2D.CadDocument) with no window, and every example below was run on the plate of
[Opening, drawing and picking](display.md): four lines, a circle and a TEXT.

## One edit, one undo step

Nothing changes the drawing but [`CadDocument.ApplyEdit`](xref:OpenCAD2D.CadDocument). It is given a name for
the step, the changes it plans to existing entities, and the action that writes them:

```csharp
string handle = circle.Handle;
CadEditResult result = document.ApplyEdit("ERASE",
    new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) },
    scope => scope.Document.FindEntity(handle).Erase());
// result: Done (1); document.EntityCount 5; document.NextUndo 'ERASE (1)'
```

| Step | What happens |
|---|---|
| the gate | the document's [`ICadEditGate`](xref:OpenCAD2D.ICadEditGate) is asked about each planned change of an existing entity; one refusal refuses the whole edit, with nothing written |
| the owners | a change to an entity whose owner takes its own edits is handed to the owner first (see [Owners](owners.md)) |
| the action | it writes the change through the entity's own members (`TransformBy`, its setters, `Erase`) and adds entities with `scope.Append(space, entity)` (the space must be one of this drawing: another drawing's is an `ArgumentException`); if it throws, the drawing is read back as it stood, and the result says `Failed` |
| the record | the step is kept for undo, the display lists and pick indexes of the spaces it touched are dropped, and `Changed` is raised |

A [`CadEditResult`](xref:OpenCAD2D.CadEditResult) says `Succeeded`, `Refused` (before anything was written) or
neither (failed), with the `Message` the command line shows and the [`CadEditRecord`](xref:OpenCAD2D.CadEditRecord)s
of what was done. A record has a kind (`Added`, `Erased`, `Transformed`, `PropertyChanged`, `Reshaped`, `TableChanged`,
`SettingChanged`), a handle, and for a property its label and its old and new values as text.

A command that makes several edits is one step: `BeginGroup(name)` opens a group, `EndGroup()` closes it and the outermost
one makes its edits a single step, and `CancelGroup()` takes them all back. While a group is open `CanUndo` is false and
`SaveAs` throws "A command is running: end it before saving." `SavingInGroup(save)` is the way to save from inside a group:
it closes the group for `save` and opens it again, and what the group does after the save is one undo step with what it did
before, so that a command of two circles, a save and a third is one `Undo()`; a group cancelled after the save takes back
only the third circle.

## Undo and redo

```csharp
document.Undo();                 // the drawing as it stood before the last step
document.Redo();
document.CanUndo; document.NextUndo; document.CanRedo; document.NextRedo;
document.IsModified;             // stays true after U back to the saved point until saved again (matching AutoCAD 2021 DBMOD)
```

The library writes a change into the drawing at once and has no undo of its own, and a record written anew is written in
the library's style, not in the bytes the file had. So an edit is not undone by setting its old values back. The document keeps the drawing
as it stood before the first edit and after every step, each saved to bytes and compressed (a drawing of 10 MB takes about a
tenth of that), and undoing a step reads the drawing it stood at before. The save of a step is not a copy of the drawing: the
drawing saves itself as the few long runs of the bytes it was read from and a record for each thing the edits wrote anew, and a
step keeps the runs where they lie and the records it wrote, and packs a run once, in blocks of 4 MB, for every step that has it.
So what a step costs is what it changed, not the size of the drawing. A single-layer `-LAYER` `ON` in a DWG of 309 000
objects (185 MB as text), 100 in a row: where the drawing was written at every step they took 30 to 35 s (110 to 130 ms
each, and 430 to 550 ms where a collection of the whole heap fell in the step, which it did at 6 in 10), 457 MB allocated and
1.2 CPU-seconds of packing and 25 MB held for each step; now they take 11.4 s (88 ms at the median, 200 to 330 ms at the 1 in 5
that has a collection), 215 MB allocated (211 MB of it by the reading ahead below, 4 MB without it) and 0.4 CPU-seconds
for each step, a few kilobytes held for it, and the drawing packed at the first step only. The drawing is packed whole
again at the first step after an undo or a redo, which read it into a new array (about a CPU-second in that DWG, on the
worker threads), and the steps after that share its blocks. Undoing every step gives the
drawing back byte for byte: the plate, saved after six edits and every one undone, is the 5 127 bytes it was opened as.

On a large drawing most of an undo was reading those bytes back and meeting every entity of the drawing read for the first
time, when the display is patched. So after every step, undo and redo, a worker thread reads ahead the drawings the next
undo and the next redo go to, from the same bytes, and makes their index of handles; the undo then takes the drawing ready
and draws again only the entities its step touched. On a drawing of 1 000 000 entities the undo of a one-line MOVE and its
display take about 0.4 s where they took about 2.2 s, once the drawing has been read ahead (about 2 s after the step). An
undo asked sooner waits for a reading already begun, or reads the bytes itself as before, and takes about 1.5 s where it
took 2.6 s. After an edit the reading waits 75 ms for quiet before it begins, and does not begin if another edit comes first, so a script or the MCP server adding 200 lines one after the other reads nothing between them (a 185 MB drawing was made and thrown away 200 times); an undo asked within those 75 ms reads the drawing itself at once. The drawing it gives is the one read from the bytes before, byte for byte. Up to three such drawings are held
besides the one shown, each about 520 MB at that size once read and indexed.

The drawing an undo leaves is the one a redo goes back to, and the drawing a redo leaves the one the next undo goes back to.
Where it was itself read from the bytes of its step and nothing has written into it since, it is not read again: the worker
saves it, sets it against the bytes, and takes it as it is where the two are the same byte for byte. So undo after undo
reads one drawing ahead, not two: at 1 000 000 entities a run of undos and redos allocates about 35 GB where it allocated
47, and a redo 3 s after an undo takes about 0.3 s under .NET Framework 4.8 where its drawing was not yet read and it took
1.6 to 1.9 s. The drawings held when nothing is being read are as before, one each side of the one shown. An edit stops
the readings still running and they read again after it: an ERASE of 10 000 objects of a drawing of 100 000 straight
after an undo takes about 185 ms under .NET 10 where it took 220 (110 once the readings are done). The Block Editor's Save
Block and its changes discarded on closing read ahead the drawing the next undo goes to, as any step does; the first undo
after them, with finding an entity, takes about 1 ms where it read the drawing then and took 300.

A drawing of more than 256 MB as text (the 58 MB DWG of 10 699 model entities and 50 951 blocks is 801 MB as DXF text; a
drawing of 1 000 000 entities is 77 MB and does as described above) is too large to read twice. The size of the drawing shown
decides: where it is over the limit no redo is read ahead and only the drawing the next undo goes to is (a small drawing shown
with a large one to undo to reads both, as before). The readings run at below-normal priority, so a settled `U` still takes
0.01 s, and a redo reads its drawing when it is asked, 1.2 to 4 s on that drawing. The state kept for each step is packed one at
a time in the whole process, on a quarter of the processors (one at least) at below-normal priority; a state is not a copy of
the 801 MB (see above), so it holds the runs of the drawing's own bytes only until it is packed, and is not saved into an
array of 801 MB at every step as it was. Ten `add_line` in a row on the drawing, on the same build with and without the
one-at-a-time rule, ran 86 threads and 33.7 CPU-seconds and settled after 18 s, and run 28 threads and 13.1 CPU-seconds and
settle after 9 s (measured before states shared their packed blocks). A drawing below 256 MB does as before. (`CadSnapshot` readings ahead for a reset run at low priority too.)

### Commands that change nothing

Every command that ends is a step of the undo list, as AutoCAD 2021 makes it, **a command that changed nothing as well**: `DIST`,
`ID`, `LIST`, `AREA`, `REGEN`, a `ZOOM Previous` with nothing to go back to, a `SETVAR` that kept the value, and a command that
Esc ended at its first prompt. `U` takes it back and writes its name, and the edits of the command before it stay. In AutoCAD
2021, `LINE`, `CIRCLE`, `DIST`, `LIST` (cancelled) and two `U` write "LIST" and then "DIST" and keep both objects; the presenter
wrote "CIRCLE" and then "LINE" and emptied the drawing, and a `U` after a cancelled `PLINE` took back the `-LAYER M` before it.

Such a step holds no edit: it shares the drawing kept before it, so that **nothing is saved or packed for it** (1 000 `LIST` and
Esc in a drawing of 100 000 lines add 1 000 steps, keep no drawing and allocate 1.5 MB, the test
`AThousandCommandsThatChangedNothing_KeepNoDrawing_AndAllocateLessThanOneCopyOfIt`; 1 000 `LIST` of a selected object in 300 000 lines
take 0.05 to 0.08 ms each, with the steps as without them; the first step of a session keeps the drawing once, as the first edit does,
about 30 MB there), taking it back or putting it again reads no drawing, and it
leaves the drawing as modified as it was (`IsModified`, AutoCAD's DBMOD: 0 after a `DIST` and the `U` that takes it back). It is
counted as any step is: `UNDO 2` writes "ID DIST" for an `ID` and a `DIST`, a group of `UNDO BEgin` and `End` holds it ("GROUP ID
DIST"), and under `UNDO Control One` a `DIST` is the one step kept, so that `U` takes it back and the line drawn before it can no
longer be. REDO puts it again and writes its name and "Everything has been redone". It forgets the steps undone, as a step does:
a `DIST` that Esc ended after a `U`, and `REDO` says "Nothing to redo".

What makes none: `U`, `UNDO` and `REDO`; a command that is not run, an unknown name or one refused as it starts (`MSPACE` on the
Model tab), after which `REDO` still brings back what `U` took; a transparent command inside another (`'ZOOM` inside `LINE`), whose work is the step of the command it is in; one that
opened or closed the Block Editor or a reference edit, whose session is one step; and a command run for a program, which keeps
what it did before: one a Remote client types (`FeedForProgram`), the commands the MCP server runs and the `LIST` of
`CadInquiry.List` leave a step only where they changed the drawing, and a command inside a group a tool or a plan opened is one step or
none, as the group is. The Block Editor's *has unsaved changes* does not count a step of no edits, and closing the editor drops them.

A routine of AutoLISP is a step where it runs a command: `(command "ID" "2,2")` typed is a step that `U` writes as "GROUP (Lisp
Expression)", a `c:TE` that runs `(command "DIST" ...)` one that `U` and `REDO` write as "GROUP TE"; a routine that runs no command
and changes nothing (`(princ)`, a `c:` function that only reads) is none. The forms typed after a command join its step, a step of
no edits too: `REGEN`, `entmake` and `U` take the `REGEN` and the `entmake` together, as AutoCAD 2021 does.

Elsewhere in this guide "no undo step" for a command means no step that holds an edit: the step of no edits is made all the same.

### How long the undo list is

The undo list holds no more than 1 GB of drawings, each counted as an eighth of its text (what packing makes of the 801 MB text
above: about 100 MB), whether it is packed yet or not, so that where the list is cut is the same whatever the packing workers
have done: about ten edits of the drawing above, about eight hundred of one of 10 MB as text. Past it the oldest steps are let go
of, as UNDO Control One lets go of all but the last: `U` takes back the steps that are left, then says "Everything has been
undone", and "Nothing to undo" after that, as at the beginning of the list. The step just made is always left to undo, a group
(UNDO BEgin and End, or steps that join) is let go of whole or not at all, and the steps undone and waiting for a redo are never
let go of. The Block Editor lets steps go as any, and holds itself the drawing it opened at or last saved at, which `BCLOSE` Discard reads back; a reference edit lets go of nothing from the step before it began (its steps become one at `REFCLOSE`) and of the steps before that as any. The UNDO Mark and Back marks set below the
place the list now begins are forgotten (UNDO Back then takes back what is left and says "Everything has been undone"), and a
snapshot whose point was let go of is reset to from its own bytes, the slower reset, with the undo list starting afresh.

After an undo or a redo `Database` is a [`DxfDatabase`](xref:GeometryHelper.Dxf.DxfDatabase) read from those bytes: a new
one, or the one an undo or a redo left where it goes back to it unchanged. The circle that `FindEntity(handle)` gave before
the undo is not the object it gives after, so keep handles, not entities, across a step. The
[`CadSpace`](xref:OpenCAD2D.CadSpace) objects stay and are pointed at the new drawing.

`Save()` writes to the file the drawing was opened from, `SaveAs(path)` to another, which it is then known by. A drawing
opened from a stream or given in memory has no file: `HasFile` is false and `Save()` throws until `SaveAs` gives it one.

### Snapshot and reset of a drawing in memory

```csharp
CadSnapshot start = document.TakeSnapshot();   // the drawing as it stands; a few ms the first time, then nothing
// ... an episode of edits, as many as wanted ...
document.Reset(start);                         // the drawing as it was, to the byte; as often as wanted
```

For a program that runs an episode of edits on a drawing many times from the same start (training a model, trying layouts) and
cannot read the file again each time. The document keeps the drawing at every step already, so a snapshot is a point of the undo
list (the number of steps behind it, the last of them and the drawing kept there), and a reset is one jump of the list back to it:
what `Undo` does for one step, done once over all the steps since. The drawing is read from the kept bytes once, not once per step
(`DxfDatabase.Open` of the bytes is lazy: 2 ms for 10 000 entities), only the entities the steps touched are drawn again, as after
an undo, and the display lists, the cached `CadSpatialIndex` and the pictures of dimensions come out as a REGEN would make them.
The steps made since are then forgotten, as a new edit after an undo forgets the steps undone, so a thousand episodes hold no more
steps than one, and the steps before the snapshot stay undoable as long as the undo list holds the point of the snapshot. Where it does not (a snapshot A, edits, a snapshot B, a reset to A, then a reset to B: the first reset cut B's point off the list) the reset reads the drawing back from the snapshot's bytes and the undo list starts afresh, so that what the user did before is no longer undoable. The reset after the first is faster still: it reads ahead, on a
worker thread, the drawing the next reset goes to while the episode runs, with its index of handles, as an undo reads its
neighbours ahead; unlike those readings an edit does not stop it.

| What | Time (10 000 entities, 100 edits since the snapshot) |
|---|---|
| open the DXF and draw model space | 20 to 40 ms; a DWG of the same objects 17 to 27 ms; 80 ms with SHX text in the test drawing |
| `Reset`, the next one's drawing read ahead | 0.2 ms, then 1 to 2 ms to draw what the episode touched |
| `Reset`, the first to a snapshot | 4 to 6 ms, then 5 to 10 ms to draw what the episode touched |
| `Reset` from the snapshot's own bytes (below) | 3 to 6 ms, then every display list made again: 10 to 40 ms |

Where the list no longer holds the point (the drawing was undone below it and edited again, a Block Editor session joined the steps,
or a reset to an earlier snapshot cut the list), `Reset` reads the drawing back from the bytes the snapshot keeps, as a failed edit
is taken back (`CadChangeKind.Rollback`): the drawing is as exact, every display list is drawn again, and the undo list starts afresh
with the drawing, nothing left to undo and `IsModified` true. The views of the spaces and the user coordinate system, which the
steps put back, are not restored on that path. A reset to a point below where the list stands goes forward the same way.
`Changed` is raised as for an undo, the step named `RESET`, with the handles the steps since touched.

`TakeSnapshot` and `Reset` throw `InvalidOperationException` while a command's group of edits is open (`IsInGroup`) and while the
Block Editor or a reference edit is open, and `Reset` an `ArgumentException` for a snapshot of another document. A change written
into `Database` directly, not through `ApplyEdit`, after the first step is not in a snapshot, as it is not in an undo. In the app, the
Remote request `reset` is refused while a command runs in the drawing, as a commit is; the reset is not one more undo step, as that
would keep every episode's steps for ever. Python's [`drawing.snapshot()` and `drawing.reset()`](../python.md#a-snapshot-and-reset-many-episodes-from-the-same-start)
call these.

## The command line

A [`CadCommandSession`](xref:OpenCAD2D.CadCommandSession) is the command line of one document. It knows no
window: the canvas and the line the user types on call `Feed(point)`, `Feed(text)`, `FeedSelection(handles)`, `Enter()` and
`Escape()`, and a test calls them the same way.

```csharp
var session = new CadCommandSession(document);
session.Feed("L");                  // an alias of LINE
session.Feed("0,100");
session.Feed("@50<0");
session.Feed("@0,20");
session.Enter();
// session.History:
//   Command: L
//   LINE
//   Specify first point: 0,100
//   Specify next point or [Undo]: @50<0
//   Specify next point or [Undo]: @0,20
//   Specify next point or [Close/Undo]:
// document.EntityCount 8; document.NextUndo 'LINE (2)', the two segments one step
```

| The user | Does |
|---|---|
| types a name or an alias and Enter | starts the command, with or without the `_` and `.` AutoCAD takes off the front (`_REGEN`, `.REGEN`, `_.REGEN`, `_U` and `.U` are REGEN and U); Enter alone runs the last one again; a name that is none gives `Unknown command "FOO".  Press F1 for help.`, the name given without those prefixes (`_.FOO` too) |
| answers a point | as `x,y`, `@dx,dy`, `@distance<angle` or `distance<angle`; a number alone at a point prompt enters direct distance along the 3D ray from the base point (at its own Z) — or from `LASTPOINT` (at `LASTPOINT`'s Z) at a point prompt with no base point such as `SETVAR` (`GRIDUNIT 5`) or AutoLISP `getpoint` — toward the cursor on the current `ELEVATION` plane (staying planar at the origin's Z under `ORTHOMODE = 1` with a base point, with an angle override, during `TK` tracking, or with no cursor), matching AutoCAD 2021 |
| answers a distance or an angle with no base point by two points | a point typed or picked asks ` Specify second point:` (with AutoCAD 2021's leading space across `getdist`/`getangle` two-point prompts: SCALE/ROTATE Reference and Points, FILLETRAD, POLARDIST, SNAPANG, OFFSET distance, CIRCLE TTR radius, and AutoLISP `getdist`/`getangle`/`getorient`; plain point pairs such as RECTANG Rotation Pick points keep `Specify second point:` with no leading space), its rubber band from the first, and the distance between them, or the direction from the first to the second, is the answer, as AutoCAD 2021 takes them: POLARDIST 0,0 then 3,4 is 5, SNAPANG 0,0 then 1,1 is 45. `@dx,dy` at the second is measured from the first, the last point is left as it was, the prompt's keywords and point modifiers are taken there, Enter is the prompt's Enter, and text gets the prompt's refusal ("Requires numeric distance or two points.", "Requires valid numeric angle or two points.") and is asked again |
| answers with a keyword | by its capital letters, as `U` for `Undo` in `[Close/Undo]` |
| selects first, then starts a command | MOVE, COPY, ERASE, ROTATE, SCALE, MIRROR, MIRROR3D and EXPLODE take the selection made before them, and ask "Select objects:" where there is none |
| answers "Select objects:" | by a click, a window, a crossing, a lasso, or one of AutoCAD 2021's options typed (below); Shift held takes out what a click, a box or a lasso picks |
| presses Enter, Space or the right button where a command cannot go on without a point or a name | asks again with the words a text it cannot take gets, as AutoCAD 2021 does: ROTATE and SCALE at `Specify base point:` say `Invalid point.`, MIRROR at the points of its line `Invalid 2D point.`, ALIGN at its source and destination points `Invalid input.`, TEXT at the point of a justification `Invalid point.`, MTEXT at its first corner `Invalid point.`, POLYGON at its centre `Point or option keyword required.`, -BLOCK at its base point the same, -ATTDEF at its tag `Tag cannot be null`; only Esc ends the command there (Enter where AutoCAD takes a default, as at the angle of ROTATE, still takes it) |
| presses Esc | ends the command; what a LINE drew stays, as in AutoCAD, and what a MOVE had not yet done is not done |

A number typed at a prompt is read as AutoCAD 2021 reads it (measured in accoreconsole). Written with an exponent it is taken
only when the exponent is from -99 to 99, whatever its value: `9E99`, `10E99` and `1E-99` are taken, `1E100`, `1E-100`, `0.1E101` and
`0E100` are not. A number written in digits has no such limit (a one and a hundred noughts is taken; a one and 309 noughts is past a
double and is not), and an integer prompt takes no exponent at all. An angle is taken only up to 1E8 radians, 5729577951 degrees
(`1E9` is taken, `1E10` is not; 6.3661977E9 grads is taken, 6.3661978E9 is not), in whatever units it is typed. A number refused is
answered by the words of its prompt (a point prompt: `Point or option keyword required.`, `Invalid point.` where it has no
options; a radius: `Requires numeric radius, point on circumference, or "D".`; an angle: `Requires valid numeric angle, second point,
or option keyword.`; `SETVAR` of a real variable: `Requires numeric distance or two points.`, of an angle `Requires valid numeric
angle or two points.`; `LTSCALE`: `Requires numeric value.`) and the prompt is asked again. The same limit holds for `distof` and
`angtof` (nil), for the text a routine gives to `command` (a real of `1e200` is refused at the prompt) and for `getreal`, and the Properties palette Length and Angle rows, the polar angle box of Drafting Settings and the angle box of
Drawing Units read numbers by the same limits. A result of `'CAL` is given to the prompt in digits, so that `1e60*1e60` is taken. A point
given to `command` as a list, and a value given to `setvar`, `atof` or `read`, are not typed text and have no limit.

A command that fails part way has its edits taken back. Its outcome is `session.LastOutcome`: `Completed`, `Cancelled` or
`Failed`. A selection of entities on a locked layer is taken without them, and the line says "1 was on a locked layer." right after
the "N found" of the pick or window that took them (`2 found`, `1 was on a locked layer.`, then the next `Select objects:`), as
AutoCAD 2021 words it. They leave the set there and then, so that a locked line picked and then another say `1 found`,
`1 was on a locked layer.` and `1 found, 1 total`. SELECT and the commands that say nothing of a locked layer keep them.

A prompt can carry a preview, `session.Prompt.Preview`, which a window draws under the cursor as AutoCAD 2021 drags the
object about to be made. `Items(cursor)` gives the display items of what a point picked there would make, made by the
command's own code; `Moves(cursor)` gives the transformations the copies of `Handles` are drawn under, as ROTATE by a
Reference or an array's copies; `ShowsBand` says whether the rubber band is drawn with it. RECTANG asking its other
corner, first corner (0, 0), previews at (30, 20) one closed polyline through (0, 0), (30, 0), (30, 20) and (0, 20), the
rectangle a pick there adds.

At a prompt for one object, `Items(cursor)` is what picking the object under the cursor would give, as FILLET's second
object gives both objects trimmed and the arc. The objects a command changes are previewed as they would be, copies of
them made by the command's own code; nothing is written to the drawing or to the history while a preview is made. Where
`Fades` is true the items are pieces the pick would take out rather than objects it makes, as TRIM and
BREAK give them: a line from (-50, 0) to (100, 0) crossed at the origin, hovered at (-25, 0), previews the 50 from
(-50, 0) to (0, 0), drawn faded. A window sets `Shift` while Shift is held, and the answer previewed carries it: TRIM then
previews what EXTEND would do to the object, not faded, and EXTEND the piece TRIM would take out. At a prompt for a line
of text a window sets `Typed` to the text typed so far, and `Items` is that text as the command would make it, wherever
the cursor is: TEXT at "Enter text" previews its line. A prompt for a keyword can carry a preview too, of what Enter
makes, as -ARRAY's "Rotate arrayed objects?" does. The canvas draws the words in a preview (a dimension's measured value, as
DIMLINEAR's "500") as the
letters of their font, filled in the colour of their run, as the finished object draws them, and by their box alone only
where QTEXTMODE is 1.

"Select objects:" takes the options of AutoCAD 2021, each by its capital letters or any start of its name that fits it
alone (`AL` for ALL, `B` for BOX). Only ERASE, MOVE, COPY, ROTATE, SCALE and SELECT offer SUbobject and Object. There
`S` starts both SIngle and SUbobject, so they ask `Ambiguous response, please clarify...` and `SIngle or SUbobject?`,
where any option of the list is taken; in a routine's `command` it is an invalid selection instead. At every other command
and at a plain `(ssget)` `S` is taken and does nothing:

| Option | Takes |
|---|---|
| `W`, `C` | a window or a crossing by two corners (`Specify first corner:`, `Specify opposite corner:`), whichever way the box is drawn |
| `BOX` | two corners, a window drawn left to right and a crossing right to left |
| `F` | what a fence crosses, by points (`Specify first fence point or pick/drag cursor:`, `Specify next fence point or [Undo]:`) until Enter |
| `WP`, `CP` | what lies inside a polygon or what it touches, by points (`First polygon point or pick/drag cursor:`, `Specify endpoint of line or [Undo]:`) until Enter, refusing zero-length (`Invalid point, polygon segment is zero length.`) and self-intersecting (`Invalid point, polygon segments cannot intersect.`) segments |
| `ALL`, `L`, `P` | every object of the space not on a frozen layer (and in the Block Editor every parameter and action of the block too, but not at BVHIDE's and BVSHOW's, which take objects alone; AutoLISP's `(ssget "A")` holds them as well) (nor on a layer frozen in the active viewport; objects on off layers or hidden by HIDEOBJECTS are taken, and objects on locked layers are found then left out by editing commands with "N was/were on a locked layer."), the newest first, as AutoCAD 2021 counts them (a command that copies them, or an AutoLISP routine that walks the set, meets the last object made first); the last selectable object made in the space (skipping off/frozen/viewport-frozen layers and paper viewport 1 while keeping hidden objects from HIDEOBJECTS); the objects the command before took |
| `G` | the selectable members of a selectable group by name (`Enter group name:`), skipping frozen/viewport-frozen layers and re-prompting on unselectable (`That group is not selectable.` / `Invalid group name.`) or unknown (`Invalid group name.`) groups |
| `R`, `A` | from `R` on, what is picked is taken out (`Remove objects:`) until `A` |
| `U` | takes back the last change of the selection; with nothing selected and nothing to take back it says `All selections have been undone.` |
| `M` | points picked until Enter, then the objects at each (`N selected, M found (D duplicate)`) |
| `SI` | ends the selection with the first objects taken, with no `Select objects:` line after them |
| `AU` | a click on an object picks it, on nothing starts a box, as without it |
| `SU`, `O` | accepted by ERASE, MOVE, COPY, ROTATE, SCALE and SELECT as AutoCAD 2021's `SUbobject` and `Object` keywords and do nothing (no 3D sub-object selection in 2D); the other commands and a plain `(ssget)` refuse them and do not list them |

The line counts as AutoCAD's: `1 found`, `2 found, 1 group` (when `PICKSTYLE` bit 1 expands selectable groups), `2 found (1 duplicate), 3 total`, `1 found` when removing on an empty selection, and `1 found, 1 removed, 2 total`. The total is written, as AutoCAD 2021 writes it, once an earlier pick or option of the same selection found something and this one does too, even where the set was emptied between: a pick, `U` and another pick say `1 found` and `1 found, 1 total`. A pick that a filter drops or a locked layer keeps out counts too: under a LINE filter a picked circle says `0 found` and the line after it `1 found, 1 total`, and under `":L"` a locked line says `1 found`, `1 was on a locked layer.` and the next pick `1 found, 1 total`. A window round nothing does not count, and says `0 found` alone. A command that asks its objects again with none gathered starts the count afresh. With `PICKADD` 0 a click or a box dragged replaces the set, while an option typed adds to it (`ALL` after a picked line, of four objects, says `4 found (1 duplicate), 4 total`); an option that finds nothing counts for the total, and after a click or a box it empties the set (`0 found, 0 total`). Anything else is
`*Invalid selection*` with `Expects a point or` and the options (ending with `/SUbobject/Object` at ERASE, MOVE, COPY, ROTATE, SCALE and SELECT). Window, Crossing, BOX, Fence, WPolygon and CPolygon draw
their band on the canvas as their points are given (`CadPrompt.Band`), and
[`PickIndex`](xref:OpenCAD2D.PickIndex) answers them: `Fence(points)`, `WindowPolygon(ring)` and
`CrossingPolygon(ring)` over 100 000 lines each take under 70 milliseconds.

A window, a crossing, a fence or a polygon typed or picked at `Select objects:` takes its objects the newest first, as AutoCAD 2021 holds
the set (five lines made at y 0, 10, 20, 30 and 40 come as 40, 30, 20, 10, 0), so that Previous, `(ssget "P")` and a routine
that walks the set of `(ssget)` meet them in that order, and -BLOCK builds its block from them in it. Where the session has a
view (the window has, a script or a test does not), Window, Crossing and WPolygon take only the objects the view shows (a line
across the edge counts, one wholly outside does not), while CPolygon and Fence are not held to the current view and take every
object their geometry crosses (AutoCAD 2021 holds them to its virtual screen, VSMIN to VSMAX, which the presenter does not have).

SELECT asks `Select objects:` with every one of these ways, and Last, Previous, Remove and Add, until Enter, keeps objects on locked layers without a locked-layer warning (editing commands report them when using Previous), and keeps what it took as
the Previous set (`(ssget "_P")`, or `P` at the next command's prompt); an Enter with nothing picked leaves the Previous set of the
command before. Typed with `PICKADD` 2 (the default), it leaves the objects it took selected as the implied set the next command takes at once, and the next typed
SELECT takes them with `1 found` and no prompt; with `PICKADD` 0, 1 or 3, or when run by a routine `(command "_.SELECT" ss "")`, it leaves nothing selected
(AutoCAD 2021, console). With the Multiple option the points are only gathered, unlit, until Enter: two points on nothing are two
misses and no window (`SELECT`, `M`, `-4,-4`, `12,8`, Enter says `0 found` and asks `Select objects:` again, though the box between
them holds two lines), and with one point on an object among them it says `3 selected, 1 found`, the count of points shown only
where something was found.

The commands that ask the corners themselves draw the same band. STRETCH uses `Select objects:` with the standard
selection options except `Group` (`Window`, `Last`, `Crossing`, `BOX`, `ALL`, `Fence`, `WPolygon`, `CPolygon`, `Add`,
`Remove`, `Multiple`, `Previous`, `Undo`, `AUto`, `SIngle`), and its `Specify opposite corner:` draws the box of
`Select objects:` (solid blue, filled, dragged left to right; dashed green, filled, right to left; the crossing or
window the typed C or W makes), while its CP draws the polygon through the points given. The crossing and the fence of
TRIM and EXTEND draw their box and their line through all the points so far. Every other prompt that asks the opposite
corner of a box from a first corner (ZOOM Window, the windows of PLOT, EXPORT and PDF output, the rectangle of XCLIP
and IMAGECLIP, MVIEW, a unit cell) draws the rectangle of the two corners, in the rubber band's pen, and no line from
the first corner to the cursor. A prompt that draws a preview of its own (RECTANG, MTEXT, TABLE) draws that alone.

EXPLODE of a mirrored INSERT leaves its TEXT readable, as AutoCAD 2021 does at MIRRTEXT 0, a TEXT on the left of its
baseline too. MIRROR follows the drawing's MIRRTEXT, as AutoCAD 2021 does. At 0, AutoCAD's default, a TEXT, an MTEXT and the attributes
of an INSERT stay readable: the box of their words is mirrored, and they read within the half of the circle they read in
before. "ABC" 2.5 high turned 30 degrees at the origin, mirrored across the line y = 10, reads at 330 degrees from
(-1.25, 17.835); turned 120 degrees and mirrored across an upright, it reads at 240. A text aligned between (0, 0) and
(20, 0) mirrored across x = 30 runs from (40, 0) to (60, 0); an MTEXT attached top left at the origin, mirrored across
x = 40, is attached top right at (80, 0). Where the drawing's fonts read the letters, a TEXT is mirrored by the ink of its
words, as AutoCAD mirrors it: "ABC" of txt.shx 2.5 high at the origin, inked to 6.667, mirrored across x = 100 starts at
193.333; one on the right of its baseline by the box from where its words start to its point, and one in the middle about
its point. Where they are not read, the box of the words is the display's estimate. Turned over across its baseline, a
text is turned about the middle of the ink of its words: "Q1" of arial.ttf 1.5 high, whose Q reaches below the baseline,
about a line 0.705 above it rather than 0.75. A vertical SHX text keeps its column axis across an upright flip without
shifting by horizontal ink asymmetry (`romans.shx` `"1"` at `(20, 40)` mirrored across `x = 40` stands at `(60, 40)`) and
flips across its baseline about the vertical ink midpoint (`txt.shx` `"AB1"` height `10` at `(20, 40)` mirrored across
`y = 30` stands at `(20, 60)`). At 1 a TEXT, an attribute definition and the attributes of an INSERT are
mirrored in the drawing's plane: their normal stays (0, 0, 1) and they are written backwards (flag 2 of group 71), "ABC"
at the origin mirrored across x = 100 standing at (200, 0) and across y = 100 at (0, 200) turned 180 degrees, never upside
down. The attributes of an INSERT already mirrored, whose normal is (0, 0, -1), keep it and are written backwards too.

An INSERT is written as AutoCAD 2021's MIRROR writes it, under either MIRRTEXT: its x factor turned the other way, its y
and z as they were, and turned to its mirrored y axis less a quarter turn. An INSERT at (20, 10) mirrored across y = 100
is written at (20, 190) with an x factor of -1 turned 180 degrees; across x = 100, -1 turned nought; across y = x, -1
turned 270; one scaled 2 by 3 is written -2 by 3, and one already written -1 by 1 comes back 1 by 1. A MINSERT is written
so too, its columns spaced the other way and its rows as they were: 3 columns 15 apart and 2 rows 8 apart mirrored across
y = 100 are written -1 turned 180 degrees, 44 of -15 and 45 of 8. An annotative INSERT is written so in its record and in
each of its contexts, each from its own factors and angle: its context of 1:2, scaled by 2, mirrored across y = 100 is
written -2 by 2 turned 180. A dynamic block's INSERT keeps the values its parameters are set to, under MIRROR as under COPY:
a door flipped (Hand 1) is copied flipped, the same anonymous block placed, written -1 turned 180 across y = 100.

COPY, MIRROR, ROTATE and SCALE with Copy and ARRAY copy what an application keeps in the entity's extension dictionary, as
AutoCAD 2021's do (checked in its console on a LINE and a CIRCLE): the copy gets a dictionary of its own, owned by it, holding
a new XRECORD for each XRECORD of the original's and a new dictionary for each dictionary of XRECORDs, under the same names,
ordered by name as AutoCAD keeps them (the names compared as lower-case letters: "10" before "9", "_a" before "a", "AcDbX" before
"OC_Y"). What a copied XRECORD points at (330, 340, 350 and 360 among its data) among the objects copied, the original entity
and the original's other entries, it points at the copies of; an ownership pointer (350, 360) at an XRECORD, or a dictionary of
them, outside the objects copied names a clone of it, owned by the copied XRECORD and in no dictionary of the drawing, two
pointers at one object sharing the clone; any other pointer, at an entity or by 330 or 340, stays. An entity whose dictionary is
empty is copied with an empty one; one whose dictionary holds only other kinds of object (its contexts, a clip, fields) is
copied with what is written for those. The copy of an annotative hatch holds a view context, its contexts move with it, and a
hatch moved in place holds the view context of the place it stood (see "Annotative texts" in the guide to text).

MIRROR keeps the normal of a hatch and reflects its loops and seed points in its plane, as AutoCAD 2021 does. MIRRHATCH, kept
by the session and 0 as AutoCAD's default is, leaves the lines of the pattern as they were (base, angle and offset, in the record
and in the contexts of the scales); at 1 they are reflected with the rest (a line at 30 degrees across a line at 45 degrees is a
line at 60). The direction of the pattern of a context is reflected either way. ROTATE takes its angle from nought up to a whole
turn, so a turn of 360 degrees touches nothing and the line of a pattern that stood at 30 degrees, turned -30, is written at 360.
-OBJECTSCALE Add on a hatch writes its view context from its default context as it stands.

MIRROR3D mirrors the objects across a plane, as AutoCAD 2021 asks it: `Specify first point of mirror plane (3 points) or
[Object/Last/Zaxis/View/XY/YZ/ZX/3points] <3points>:`, a point being the first of three, Enter asking for it, and then
`Delete source objects? [Yes/No] <N>:`. Three points of a plan have no Z and lie in the XY plane ("The three points are
collinear." and "The 1st and 2nd point coincide." ask the point again). Object takes the plane of a circle, an arc or a 2D
polyline ("Improper type of object picked." for any other object); Last the plane of the last MIRROR3D, the XY plane through
the origin where there was none; Zaxis a point on the plane and one on its normal ("The two points coincide."); View a point
on the plane parallel to the view, the XY plane in a plan, `<0,0,0>` by default; XY, YZ and ZX a point on the plane parallel
to that plane of the UCS, `<0,0,0>` by default. Each object moves as its `TransformBy` mirrors it (a line across the XY plane
keeps its points and takes the normal (0, 0, -1), a line from (0, 0) to (0, 50) across the YZ plane through (40, 0) runs from
(80, 0) to (80, 50)), and a hatch follows MIRRHATCH, as it does under MIRROR. The mirror image replaces the source where Yes
is answered, as MIRROR's does. A circle, an arc, a polyline (a heavy POLYLINE too), a leader and a SOLID keep the image of
their normal, under MIRROR as under MIRROR3D, as AutoCAD 2021 leaves them (probed in its console): a circle across a vertical
line keeps (0, 0, 1) and across the XY plane takes (0, 0, -1) with its centre where it was; the arrowhead of a leader is
filled the same triangle, its ring written from the other corner. A point's symbol is turned with the mirror (180 degrees
across a vertical line), and the TEXT of any justification and the annotative TEXT and MTEXT that `TransformBy` now keeps
readable (see the DXF text guide) are drawn by MIRROR as they were: its own flip of the words, probed against AutoCAD
2021's, is not changed. An MTEXT is mirrored in its plane under MIRRTEXT 1, its normal
turned over (a mirror across y = 100 of one along x at (100, 10) stands at (100, 190) with the normal (0, 0, -1)), and kept
readable under 0, a text of another plane than the drawing's too. An MTEXT or the words of a multileader of a normal that
points down are drawn as seen from behind, as AutoCAD 2021 draws them: the letters mirrored, the lines running down to the
other side of their direction. "II" held at its top left at (30, 20), mirrored across x = 100 at MIRRTEXT 1, reads
leftwards from (170, 20) below that point. A TEXT of that normal, as EXPLODE makes of such words, is drawn mirrored too;
JUSTIFYTEXT, SCALETEXT about a base point and TXT2MTXT keep these words where they are, and MIRROR keeps their normal.

At MIRRTEXT 1 an MTEXT along x mirrored across a level line is of normal (0, 0, -1) and is written with no direction
(group 11), as AutoCAD writes it: a record of no direction reads along the world's x axis put into its plane, here
(1, 0, 0) turned 180 degrees. A multileader's sizes, the height of its words, its arrows and its landing gap, are kept to
the bit by a mirror: 4 stays 4 across a line at 45 degrees, not 4.000000000000001.

A multileader keeps the drawing's plane under either MIRRTEXT, as AutoCAD's MIRROR keeps it. At 0 its words keep reading
along x and stand as far from the mirrored landing as they stood from the landing, held by their other side where the
mirror crosses the plane's x axis: "ABC" held top left at (30.45, 20.09), landed at (30, 20), mirrored across x = 100 is
held top right at (169.55, 20.09), its base point at the left of the words less the landing gap. A mirror line at 45
degrees turns the plane's x axis square to itself, not back, and the words are held by the same side. At 1 the words are
mirrored with the rest and say they run against the plane's x axis. A multileader of a block is based where a leader from
the left meets the block, the box from 150 to 180 at (150, 25). A plan dimension likewise keeps normal `(0, 0, 1)` under
either MIRRTEXT, keeps its explicit text rotation (group 53) and horizontal direction (group 51, including on ordinate
dimensions) unchanged across vertical, horizontal and diagonal mirror lines, normalises its stored rotation to
`[0, 360°)`, reflects any oblique slant (`DIMEDIT` Oblique) so its extension lines and text position mirror as in
AutoCAD 2021, and redraws its picture.

### Selecting first

With PICKFIRST 1, the default, objects selected before a command (picked or boxed on the canvas, grips showing) are taken by the
commands that start with `Select objects:`, as AutoCAD 2021 takes them: the command does not ask, writes `N found` where AutoCAD
writes it, goes on to its next question, and the grips are gone when it ends. A line on layer Steel selected and then LAYISO
says `1 found` and `Layer Steel has been isolated.`, with no `Select objects on the layer(s) to be isolated or [Settings]:` between; the same
for a circle on layer 0 as well, `2 layers have been isolated. Layer Steel is current.` PICKFIRST 0 makes every command ask.

What takes the selection was probed in AutoCAD 2021's console, one command at a time (SSSETFIRST sets the selection, then the
command is typed; the console does not clear it between lines as long as the line is not led by Esc):

- Commands that take it and say `N found`: ERASE, MOVE, COPY, ROTATE, SCALE, MIRROR, STRETCH (the objects are moved whole, no
  window is asked), EXPLODE, ARRAY, ARRAYRECT, ARRAYPOLAR, ARRAYPATH, -ARRAY, CHANGE, CHPROP, COPYCLIP, CUTCLIP, -COPYTOLAYER,
  LAYCUR, LAYISO, GROUP, HIDEOBJECTS, ISOLATEOBJECTS, LIST, XCLIP, -OVERKILL, JOIN, REVERSE, HATCHGENERATEBOUNDARY, HATCHSETORIGIN,
  -HATCHEDIT, DELCONSTRAINT, DCDISPLAY, CONSTRAINTBAR, and BURST, TXTEXP and TXT2MTXT (Express Tools, not in the
  console; their LISP asks with `SSGET`, which takes the selection and writes `N found`).
- Commands that take it and say nothing: ALIGN, DRAWORDER, MIRROR3D, SELECTSIMILAR, RESETBLOCK (`1 block reset.`), OBJECTSCALE,
  -OBJECTSCALE, AIOBJECTSCALEADD, AIOBJECTSCALEREMOVE.
- Commands that filter it: JUSTIFYTEXT and SCALETEXT count the texts and MTEXTs (`2 found` of a selection of nine), DIMDISASSOCIATE and
  DIMREASSOCIATE the dimensions, TRANSPARENCY, IMAGEADJUST and PDFADJUST the images or underlays (a line selected says `0 found` and
  the command asks `Select image(s):`); TEXTALIGN, MLEADERALIGN, MLEADERCOLLECT, STLOUT and XCLIP say `N found` and then how many
  were filtered out or ineligible, and where none is left ask again.
- Commands for one object that take it when exactly one object is selected, and say nothing: PEDIT (a line too, which it offers to
  turn into a polyline; two objects selected and it asks `Select polyline or [Multiple]:`), SPLINEDIT (the one spline among a mixed
  selection), HATCHEDIT, TEXTEDIT.
- In Quick mode TRIM and EXTEND take a click on empty space at `Select object to trim or shift-select to extend or [...]:` as
  the first point of a fence (`Specify next fence point or [Undo]:`, then Enter trims or extends what the fence crossed, one
  object after another, and the prompt comes back), and a press and drag on empty space as a freehand path that does the
  same when the button is let go, as AutoCAD 2021 does; the path is drawn dashed green while it is dragged. Across a pair of
  walls 10 apart, a fence or a path crossing a line that runs over both takes out the 10 between them, for each line it
  crosses, in one undo step. A press on an object is still a pick of it, and in Standard mode a click on empty space says
  `Nothing selected.` as before.
- TRIM and EXTEND take it as the cutting or boundary edges (`Select cutting edges ...`, `2 found`) in Standard mode
  (TRIMEXTENDMODE 0); in Quick mode they ask as before and report `Edge=None` in their `Current settings:` line even
  when `EDGEMODE` is 1, matching AutoCAD 2021. Both commands accept a `REGION` as a cutting or boundary edge (without
  extending its boundary loops even when `EDGEMODE` is 1), honour `PROJMODE` (`0` None checks true 3D intersections;
  `1` UCS and `2` View shift the edge along world Z when each object lies at one constant world Z), and TRIM reports
  `Cannot TRIM this object.` for non-trimmable entities and `Does not intersect with the cutting edge.` in Standard mode
  when no cutting edge meets the curve or multiline. A polyline of two sides or more, lightweight or heavy (a POLYLINE that is not fitted), is its own cutting edge
  (in Quick mode, and in Standard mode when it was selected among the edges) and is trimmed on the side picked, as AutoCAD
  2021 trims it: for (0, 0), (100, 100), (100, 0), (0, 100), which cross at (50, 50), a pick at (10, 10) leaves (50, 50),
  (100, 100), (100, 0), (0, 100); a pick at (70, 70) takes only the stretch to the vertex (100, 100) and leaves two
  polylines, (0, 0), (50, 50) and (100, 100), (100, 0), (0, 100); a pick at (100, 50), on a side nothing cuts, takes that
  whole side; a closed one is opened where the piece went, so that the square (0, 0), (100, 0), (100, 100), (0, 100), (0, 0)
  closed, picked at (100, 50), leaves (100, 100), (0, 100), (0, 0), (100, 0), its first vertex once. A side meets the sides next to it
  only away from their shared vertex: an arc side that the straight side after it crosses is cut there. Its corners bound the piece as the edges that cut it do: a rectangle (0, 0) to (100, 60) cut by a line at X 50, picked at (100, 40) on the right side, loses that side from corner to corner and leaves (100, 60), (0, 60), (0, 0), (100, 0), and picked at (80, 0) it loses the stretch from the line to the corner (100, 0); a rectangle with nothing cutting it loses the side picked. A vertex in the middle of a straight run is no corner: for (0, 0), (50, 0), (100, 0) and a line at X 75, a pick at (60, 0) takes the stretch from (0, 0) to the line. A vertex given twice in the run does not end it, and another side of the polyline that passes through a vertex cuts there: (0, 0), (50, 0), (100, 0), (100, 50), (50, 50), (50, -50), picked at (25, 0), loses only the stretch up to (50, 0). A closed heavy polyline is left in the pieces its first vertex divides, unless the piece taken out runs over that vertex: the rectangle above as a POLYLINE, picked at (100, 40), leaves (0, 0), (100, 0) and (100, 60), (0, 60), (0, 0); with the first vertex at (50, 0) on the bottom run, a pick at (75, 0) takes the whole run from (0, 0) to (100, 0) and leaves (100, 0), (100, 60), (0, 60), (0, 0). Quick mode erases a polyline only where it has a single side and nothing cuts it. Two things AutoCAD 2021 does with a straight run are not copied: it erases the whole polyline when the pick is on the first half of the first side of the run and the cut lies on a later side ((0, 0), (100, 0), (200, 0) with a line at X 150 and a pick at (25, 0) erases it, where here the stretch from the start to the line goes), and it leaves a closed lightweight polyline untouched when its first vertex is in the run and the pick is on the side after that vertex. A command started in Standard mode asks the edges as AutoCAD
  2021's console does, `Select objects or [mOde] <select all>:`; mOde asks `Enter a trim mode option [Quick/Standard]
  <Standard>:` (`Enter an extend mode option` for EXTEND), Quick going on in Quick mode and Standard asking the edges
  again. Once an edge is picked the prompt is `Select objects:` in the next rounds, as AutoCAD 2021 asks it (the `cuTting edges` and `Boundary edges` options, which ask `Select objects or <select all>:`, likewise), and `mOde` is not taken once an edge is picked; Undo is offered after any pick, one that cut nothing (`Does not intersect with the cutting edge.`) included, and takes that pick back. Switching `mOde` from Quick to Standard inside the trim/extend loop keeps the loop open (offering
  `cuTting edges`/`Boundary edges`, `Fence` and `Edge`) without interrupting to ask for edges.
- Commands that ask whatever is selected: REGION, UNION, INTERSECT, SUBTRACT and MASSPROP, and the commands that pick one object, LAYOFF,
  LAYFRZ, LAYLCK, LAYULK, FILLET, CHAMFER, OFFSET, BREAK, DIVIDE, MEASURE, LENGTHEN, DIMBREAK and DIMSPACE. LAYDEL and LAYMRG ask; MATCHPROP
  takes a single pre-selected object as its source object and asks when more than one is selected.

### The commands

[`CadCommandRegistry.CreateDefault()`](xref:OpenCAD2D.CadCommandRegistry) makes the registry of 410 commands, named as AutoCAD names them, and of the system variables SETVAR sets:

| Group | Commands |
|---|---|
| view | ZOOM ([All/Center/Dynamic/Extents/Previous/Scale/Window/Object]: Extents fits finite objects of the current space including Off non-frozen layers and excluding Frozen layers, invisible entities, XLINE/RAY and the paper sheet, falling back to limits when empty, with AutoCAD 2021's tight `1/180` margin; All fits the union of limits and extents; Extents, All and Object recompute `EXTMIN`/`EXTMAX` for the active space (preserving transformed 3D Z extents for tilted block references including bulged `LWPOLYLINE` arcs and external references attached at non-zero Z or non-Z normals); Object accepts objects on locked layers and Off layers; Center asks the centre and a height or an `nX`/`nXP`; Scale `n` or a plain factor keeps `VIEWCTR` and sets `VIEWSIZE` from the space's limits fitted to the view aspect divided by `n`, while `nX` scales relative to the current view and `nXP` sets paper scale through an unlocked viewport or scales relative outside one; degenerate Window writes `*Invalid*`; a number of nought or less answers `Value must be positive and nonzero.` and asks again, and other invalid text answers `Requires a distance, numberX, or option keyword.` at the first prompt or `Requires a distance (or numberX).` at Scale/Center and asks again; Dynamic says it is the window's; with no window the session keeps a 942 by 534 pixel view per space — model space starting from the drawing's saved `*Active` VPORT centre and height (or 10 units high about the origin when none is saved), each layout using the same first-view rule as the window (restoring a paper-space viewport 1 already present when the layout was opened — carried over across `-LAYOUT Rename`, `-LAYOUT Delete` and their undo — or else, on pixel-span aspect `(W - 1) / (H - 1)` = 941/533 in the 942 by 534 console: for a layout unconfigured at load, initializing AutoCAD 2021's default page setup, `PaperBounds`, paper `LIMMIN`/`LIMMAX` and paper-space viewport 1 — Letter 11 by 8.5 in with 0.25 in margins when imperial giving 8.993 at (5.25, 4.0, 0.0), or ISO A4 297 by 210 mm with 20 and 7.5 mm margins when metric giving 222.18 at (128.5, 97.5, 0.0), undone in-place by `U` alongside the space switch and preserved across save and reopen — or for a layout configured in the session before first visit, fitting the full sheet with AutoCAD 2021's 1.058 factor, a rule OpenCAD2D also applies on first visit to layouts created via `-LAYOUT N` or `CadLayouts.Add`, independent of entities or viewports added afterwards; and for a layout already carrying a page setup at load with no saved viewport 1, fitting its paper limits with the lower-left pinned to `LIMMIN`, such as 9.0 at (7.94465, 4.5, 0.0) on default 12 by 9 limits or 297.0 at (257.174, 143.5, 0.0) on (-5, -5) to (415, 292), with OpenCAD2D templates, `PAGESETUP` and `-PLOT` keeping `$PLIMMIN`/`$PLIMMAX` in step with `*Paper_Space`'s sheet while `LIMMIN`/`LIMMAX` in a layout are read-only, reading the layout's limits and refusing writes with AutoCAD's paper-margins message), and each Block Editor space from its block extents (or 10 units high about the origin when empty) — with cross-space `-VIEW Restore` applied immediately in both headless sessions and the window as one undo step that also pushes the destination space's previous view onto its `ZOOM Previous` list, which ZOOM, PAN, -VIEW and `(osnap)` work on), PAN, -PAN, REGEN (prints `Regenerating model.` in Model/MSPACE and `Regenerating layout.` in Paper Space), REGENALL (prints `Regenerating layout.` then `Regenerating model.` in Paper Space/MSPACE), VIEWRES (asks fast zooms `[Yes/No] <Y>:` and circle zoom percent `1-20000`, regenerating on change; OpenCAD2D keeps the circle zoom percent but does not act on it), PROPERTIES, OPTIONS, QSAVE, MSPACE, PSPACE, VPSCALE, VPCLIP (Polygonal, Delete), VPMAX, VPMIN, SCALELISTEDIT, -SCALELISTEDIT (?, Add, Delete, Reset, Exit), VIEW, -VIEW (?, Delete, Orthographic, Restore, Save, sEttings, Window), REDRAW, REDRAWALL, ISOLATEOBJECTS, HIDEOBJECTS, UNISOLATEOBJECTS, VPORTS, -VPORTS (Save, Restore, Delete, Join, SIngle, ?, 2, 3, 4, Toggle, MOde); and the draw-order variable `DRAWORDERCTL` (0–3, default 3; OpenCAD2D keeps the value but does not act on it) |
| edit | MOVE (3D displacement and base/second points, remembering 3D `Displacement` default), COPY (3D displacement, base/second points, Array, Fit, mOde Single and Multiple; COPYMODE), ERASE, OOPS, ROTATE, SCALE, MIRROR, MIRROR3D (Object, Last, Zaxis, View, XY, YZ, ZX, 3points), EXPLODE, MATCHPROP, LAYER, LAYERCLOSE, UNDO, U, REDO |
| draw | LINE (Close, Undo; U puts the last point back at the vertex left, so that `@5,0` goes on from it, as it does in PLINE, the Polygonal of VPCLIP and MVIEW, HATCH draW boundary, 3DPOLY, MLINE, LEADER, WIPEOUT and XCLIP Polygonal; Enter at the first point goes on from the end of the line, arc or polyline drawn last, an arc or a polyline ending in arc mode — including after `Line` back to `Arc` or a bare `Arc` switch after a straight segment — asking `Length of line:` along its leaving tangent, where a point measures the distance from the end, a negative number draws opposite the tangent, and `0` creates a zero-length line with `Zero length line created at (x, y, z)` (printing the world elevation, such as `(10.0000, 0.0000, 4.0000)` at `ELEVATION 4` or `(10.0000, 0.0000, 7.0000)` under a UCS at Z 3 with `ELEVATION 4`), while a polyline ending in line mode asks `Specify next point or [Undo]:`, all measured in AutoCAD 2021), PLINE (Arc, Close, Halfwidth, Length — where a point measures the distance from the last vertex, a negative length draws backwards and reverses direction, `0` adds a zero-length vertex preserving direction, and `LASTPOINT` moves to the created vertex; typing a point equal to the last vertex in line mode likewise adds a zero-length vertex without error, measured in AutoCAD 2021 — Undo, Width; arcs by Angle, CEnter, Direction, Radius, Second pt; an arc end straight back along the way the polyline came, by a point, Close or Direction, says `*Invalid*` and asks again), 3DPOLY (Close, Undo; a 3D polyline whose vertices lie on the current construction plane or each snapped object's Z when `OSNAPZ = 0`, the Z typed being left out), CIRCLE (3P, 2P, Ttr, which touches the sides of a polyline as it touches lines, and with Ttr and 3P a circle that goes round a circle or arc it touches is one of those drawn, the nearest to the picks being that whose points of touching lie the least squared distance from them in all: the circle of 30 round two circles of 10 about (0, 0) and (30, 0), the circle of 33.0940 round three of 10 about (0, 0), (40, 0) and (20, 34.641), as AutoCAD 2021 draws them; two lines 20 apart with a radius of 10 are no circle ("Circle does not exist.") in AutoCAD and here, takes a point at its radius prompt as two points `Specify second point:` and asks again for a radius of nought or less — and in a fresh session with no remembered radius, pressing Enter at the radius, Diameter or Ttr radius prompt prints AutoCAD 2021's refusal message and asks again; and Tan, Tan, Tan as 3P with `_tan` before each pick, which takes the sides of a LWPOLYLINE or 2D polyline too; touching objects that share an elevation keeps that world Z with normal `(0, 0, 1)` — for example `(2, 2, 5)` on a 50 by 30 LWPOLYLINE or heavy 2D POLYLINE at Z 5 with radius 2, even in a UCS at Z 3 — while objects at different elevations or a 3P starting with a plain point fall back to `UCS.Origin.Z + ELEVATION`, as plain CIRCLE does, measured in AutoCAD 2021), ARC (three points; Start, Center, End, Angle or chord Length; Center first; Start, End, Angle, Direction or Radius; Enter to go on from the last line or arc; Ctrl held to draw the other way; rejects overflow-sized radii that produce non-finite or zero-sweep arcs and endpoints on the start ray within point tolerance with `*Invalid*`), RECTANG (Chamfer, Elevation, Fillet, Thickness, Width; Area — adjusting for corners only when the fillet or chamfer fits both sides — Dimensions, Rotation), WIPEOUT (points, Polyline, Frames), SPLINE (Method: Fit, CV; Knots, Degree, Object; start and end Tangency, toLerance, Undo, Close), BLEND (CONtinuity: Tangent, Smooth), ELLIPSE (Arc when `PELLIPSE = 0`; the major axis runs from the centre to the first end of an axis given, or a quarter turn from there where the other axis is the longer, and an arc's angles count from it; its start and end are asked as angles — including typed unit marks such as `100g`, `90d`, `1.5r`, `N45dE` and `<<` overrides — or, with Parameter, as parameters, and the end is kept past the start, even past 2 pi; with `PELLIPSE = 1`, the first prompt omits `Arc` as `Specify axis endpoint of elliptical arc or [Center]:` and ELLIPSE builds AutoCAD 2021's closed 16-vertex heavy 2D polyline of circular biarcs), POINT, XLINE (Hor, Ver, Ang with Reference — measured relative to the reference line without adding `ANGBASE` while applying `ANGDIR` — Bisect, Offset with Through), RAY, POLYGON, DONUT, TRACE, SKETCH (Type, Increment, toLerance), TEXT and -TEXT (Justify, Style, or a justification keyword such as `MC` directly at the start prompt; remembers the last justification across runs and across save/reopen in the drawing's `TEXTJUSTIFY` variable in `AcDbVariableDictionary`, `"."` until set, read-only in `SETVAR`, writable as a string via AutoLISP `setvar`, and undone by `U`, shown in its banner and prompt; a height of nought or less writes `Value must be positive and nonzero.` and non-numeric text writes `Requires numeric distance or second point.`, both asking again; Enter goes on below the last text (after an `Align` (`72 = 3`) text, continuing switches to `Left` (`72 = 0`) at the fitted height and steps perpendicular to the baseline by `5/3` of that height); -TEXT takes one line at `Enter text:` and ends immediately, as AutoCAD 2021 does), MTEXT and -MTEXT (Height, Justify, Line spacing — synced with `TSPACEFAC` and `TSPACETYPE` — Rotation, Style — resetting height to `TEXTSIZE` when the chosen style has height 0, and making the style current only at the end when the MTEXT is placed, after `TEXTSIZE`, skipping the setter when already current unless repairing a dangling `$TEXTSTYLE` — Width, Columns; new MTEXTs carry `FlowDirection = ByStyle`, written as no group 72 in a DXF and as 5 in a DWG, as AutoCAD 2021 reads them), REVCLOUD (Arc length, Object, Rectangular, Polygonal, Freehand, Style, Modify), MLEADER, MLEADERSTYLE, LEADER (Annotation: Tolerance, Copy, Block, None, Mtext; Format: Spline, STraight, Arrow, None; Undo), QLEADER, TOLERANCE, MVIEW, LAYOUT and -LAYOUT (Copy, Delete, New, Template, Rename, SAveas, Set, ?), DIVIDE (Block), MEASURE (Block); typed 2D points of the measured draw commands lie on the current construction plane (`UCS.Origin.Z + ELEVATION`, with `ELEVATION` keeping paper space separate from model space, `RECTANG`'s non-zero `Elevation` mode overriding it directly until reset to `0`, and `XLINE` `Offset` at a distance keeping the source object's world Z and 3D direction while `Through` uses the through point's Z), while object-snapped points keep the snapped object's world Z when `OSNAPZ = 0` and project to the construction plane when `OSNAPZ = 1`, measured in AutoCAD 2021 (`SKETCH` honours `UCS.Origin.Z + ELEVATION` and object-snap Z when `OSNAPZ = 0` across Lines, Polyline and Spline modes); `TOLERANCE` follows the same elevation rule (until measured interactively in AutoCAD 2021) |
| shapes and hatching | SOLID, REGION, HATCH, HATCHSETORIGIN, -HATCH (Properties, Select objects, draW boundary, remove Boundaries, Advanced: Boundary set, Retain boundary, Island detection, Style, Associativity, Gap tolerance, separate Hatches; DRaw order, Origin, ANnotative, hatch COlor, LAyer, Transparency, Undo), GRADIENT, HATCHEDIT, -HATCHEDIT (DIsassociate, Style, Properties, DRaw order, ADd boundaries, Remove boundaries, recreate Boundary, ASsociate, separate Hatches, Origin, ANnotative, hatch COlor, LAyer, Transparency), HATCHGENERATEBOUNDARY, HATCHSETBOUNDARY, HATCHTOBACK, BOUNDARY, -BOUNDARY (Advanced options), SPLINEDIT (Fit data: Add, Close, Delete, Kink, Move, Purge, Tangents, toLerance; Close, Open, Join, Move vertex, Refine: Add, Delete, Elevate order, Move, Weight; rEverse, convert to Polyline, Undo), CLASSICINSERT |
| multilines | MLINE (Justification, Scale, STyle; Close, Undo), MLEDIT and -MLEDIT (CC, OC, MC, CT, OT, MT, CJ, AV, DV, CS, CA, WA; Undo), MLSTYLE (?, Current, New, Modify, Rename, Delete, Load, Save), and the variables CMLJUST, CMLSCALE and CMLSTYLE (see [Multilines](#multilines)) |
| inquiry | DIST (Multiple points: Arc, Close, Length, Undo, Total; two-point mode keeps LASTPOINT on the first point), AREA (Arc, Length, Add area, Subtract area), ID, LIST, DBLIST, MEASUREGEOM (Distance, Radius, Angle, ARea, Volume, Quick, Mode), MASSPROP (regions), STATUS, TIME (Display, ON, OFF, Reset), LIMITS (ON, OFF) |
| layers | -LAYER (?, Make, Set, New, Rename, ON, OFF, Color, Ltype, LWeight, TRansparency, MATerial, Plot, PStyle, Freeze, Thaw, LOck, Unlock, Description, rEconcile, stAte: ?, Save, Restore, Edit, Name, Delete, Import, EXport), LAYERSTATE, LAYOFF, LAYON, LAYFRZ, LAYTHW, LAYLCK, LAYULK, LAYISO (Settings: Off [Vpfreeze/Off], Lock and fade), LAYUNISO, LAYERP, LAYERPMODE, LAYWALK, LAYTRANS, LAYMRG and -LAYMRG (Name, Undo), LAYDEL and -LAYDEL (Name, Undo), LAYCUR, LAYMCUR, LAYMCH and -LAYMCH (Name), COPYTOLAYER and -COPYTOLAYER (?, =, Displacement, eXit), VPLAYER (?, Color, Ltype, LWeight, TRansparency, Freeze, Thaw, Reset, reMoveoverrides, Newfrz, Vpvisdflt), LAYVPI, and the variable LAYLOCKFADECTL |
| utilities | SELECTALL, SELECTSIMILAR (SEttings), ADDSELECTED, ADCENTER (ADC, DC, DCENTER), ADCCLOSE, SHEETSET, SHEETSETHIDE (see [Sheet sets](sheet-sets.md)), TOOLPALETTES (TP), TOOLPALETTESCLOSE, TEXTSCR, HELP (F1, 'HELP: the guide, see [HELP and F1](#help-and-f1)), CHECKUPDATES (see [Updates](app.md#updates)), UNITS, -UNITS, SCRIPT, RSCRIPT, DELAY, RESUME, UNDEFINE, REDEFINE, REINIT, SAVE, SETVAR (?), SYSVDLG, COLOR, -COLOR (Truecolor, COlorbook), LWEIGHT, -LWEIGHT (?), QUICKCALC, CAL, QUICKPROPERTIES |
| modify | TRIM, EXTEND, BREAK, BREAKATPOINT, JOIN, LENGTHEN, PEDIT (Close, Open, Join, Width, Edit vertex — with 3D polyline Move and Insert honouring the current construction-plane elevation and snapped Z when `OSNAPZ = 0` — Fit, Spline, Decurve, Ltype gen, Reverse, Undo; Multiple; a 3D polyline's Spline curve too; a spline made a polyline within a precision), REVCLOUDPROPERTIES (Arc length), OFFSET, FILLET, CHAMFER, STRETCH (honours 3D Z displacements for whole objects, `LINE` endpoints, `ARC` centres and `DIMLINEAR` origin points while keeping `DIMLINEAR` dimension-line Z and `LWPOLYLINE` elevation), ARRAY, ARRAYRECT, ARRAYPATH, ARRAYPOLAR, ARRAYEDIT, -ARRAY, OVERKILL, -OVERKILL, ALIGN, CHANGE (Properties: Color, Elev, LAyer, LType, ltScale, LWeight, Thickness, TRansparency, Material, PLotstyle in named-plot-style drawings, Annotative — offering the shared value of selected objects or `<varies>` and preserving values on Enter), CHPROP (the same less Elev), SETBYLAYER and -SETBYLAYER (Settings; `SETBYLAYERMODE` bits: 1 Color, 2 Linetype, 4 Lineweight, 8 Material, 16 PlotStyle, 32 ByBlock, 64 Include blocks, 128 Transparency), REVERSE, CHSPACE, BURST, TXTEXP, and the variable SETBYLAYERMODE |
| blocks | BLOCK, -BLOCK, INSERT, -INSERT, BLOCKSPALETTE, BLOCKSPALETTECLOSE, MINSERT, WBLOCK, -WBLOCK, ATTDEF, -ATTDEF, EATTEDIT, ATTEDIT, -ATTEDIT, ATTSYNC (?, Name, Select; a name typed may be a wildcard and every attributed block it matches is synced; what is picked that is no block, or a block with no attribute definitions, refused and another asked for, in the words of AutoCAD's own table of strings; an INSERT of a dynamic block naming the dynamic block, not its anonymous *U block; a dynamic block synced bringing in line the INSERTs of its *U blocks too, against its own definitions, each keeping its dynamic properties and the places they give its attributes; an attribute made anew for a tag out of order keeps its extended data and extension dictionary, as one synced in place does), BATTMAN, ATTEXT, -ATTEXT (Cdf, Sdf, Dxf, Objects), BASE, BEDIT, -BEDIT (?), BSAVE, BSAVEAS, BCLOSE (Save, Discard, Cancel), ATTREDEF, BAUTHORPALETTE, BAUTHORPALETTECLOSE, BPARAMETER (Alignment, Base, pOint, Linear, Polar, Xy, Rotation, Flip, Visibility, looKup; Name, Label, Chain, Description, Palette, Value set), BACTION (Array, Lookup, Flip, Move, Rotate, Scale, sTretch, Polar stretch; Multiplier, Offset), BCPARAMETER, -BCPARAMETER (LInear, Horizontal, Vertical, Aligned, ANgular, Radial, Diameter, Convert), BVSTATE, -BVSTATE (New, Set, Delete), BVHIDE, BVSHOW (Current, All), BCONSTRUCTION (Show all, Hide all; Convert, Revert), BATTORDER, BLOOKUPTABLE, BTABLE (Palette), BGRIPSET (0, 1, 2, 4, Reposition), BCYCLEORDER, BTESTBLOCK, RESETBLOCK, REFEDIT, -REFEDIT (Ok, Next; All, Nested), REFSET (Add, Remove), REFCLOSE (Save, Discard), and the variables REFEDITNAME and XFADECTL |
| text and clipboard | TEXTEDIT, MLEADERCONTENTEDIT, MTEDIT, COPYCLIP, CUTCLIP, COPYBASE, PASTECLIP, PASTEBLOCK, PASTEORIG, PASTESPEC |
| annotation | DIMOVERRIDE (Clear overrides), TEXTALIGN (alIgnment, Options, Point), MLEADEREDIT / AIMLEADEREDITADD / AIMLEADEREDITREMOVE (Remove leaders, Add leaders), MLEADERALIGN (Options), MLEADERCOLLECT (Vertical, Horizontal, Wrap), ATTIPEDIT, SPELL (All, Dictionary), SCALETEXT (Existing, Left, Center, Middle, Right, TL to BR; Paper height, Match object, Scale factor, Reference), JUSTIFYTEXT (Left, Align, Fit, Center, Middle, Right, TL to BR), TXT2MTXT (Settings), ATTDISP (Normal, ON, OFF), FIELD (Height, Justify), UPDATEFIELD, ANNORESET, ANNOUPDATE (see [Annotation commands](#annotation-commands)) |
| plot | PLOT, -PLOT, PREVIEW, PAGESETUP, PNGOUT, JPGOUT, BMPOUT, WMFOUT, PSOUT (what to plot, preview, units, scale, size), STLOUT, SVGOUT, EXPORT, -EXPORT (Dwf, dwfX, Pdf) ([Plotting](plot.md)) |
| dimension | DIM (Angular, Baseline, Continue, Ordinate, aliGn, Distribute, Layer, Undo), DIMLINEAR (Mtext, Text, Angle, Horizontal, Vertical, Rotated), DIMALIGNED (Mtext, Text, Angle), DIMRADIUS (Mtext, Text, Angle), DIMDIAMETER (Mtext, Text, Angle), DIMANGULAR (Mtext, Text, Angle, Quadrant), DIMARC (Mtext, Text, Angle, Partial, Leader), DIMORDINATE (Xdatum, Ydatum, Mtext, Text, Angle), DIMCONTINUE, DIMBASELINE, QDIM, DIMEDIT, DIMTEDIT, DIMSPACE, DIMBREAK, DIMINSPECT, -DIMINSPECT (Add, Remove; Round, Angular, None), DIMJOGLINE (Remove), DIMJOGGED (Mtext, Text, Angle), DIMREASSOCIATE (Select object), DIMDISASSOCIATE, DIMREGEN, DIMCENTER, CENTERMARK, CENTERLINE, -DIMSTYLE (ANnotative, Save, Restore, STatus, Variables, Apply, ?), DIMUPDATE |
| parametric | GCCOINCIDENT (Object, Autoconstrain), GCCOLLINEAR, GCEQUAL (Multiple), GCCONCENTRIC, GCPARALLEL, GCPERPENDICULAR, GCTANGENT, GCFIX (Object), GCHORIZONTAL, GCVERTICAL (2Points), GCSYMMETRIC (2Points), GCSMOOTH, GEOMCONSTRAINT, AUTOCONSTRAIN (Settings), CONSTRAINTBAR (Show, Hide, Reset), DELCONSTRAINT, DCLINEAR, DCHORIZONTAL, DCVERTICAL, DCALIGNED, DCANGULAR, DCRADIUS, DCDIAMETER, DIMCONSTRAINT, DCCONVERT, DCFORM, DCDISPLAY, -PARAMETERS (New, Edit, Rename, Delete, ?), PARAMETERS, PARAMETERSCLOSE, CONSTRAINTSETTINGS; the variables CCONSTRAINTFORM, CONSTRAINTBARDISPLAY, CONSTRAINTBARMODE, CONSTRAINTINFER, CONSTRAINTNAMEFORMAT, DYNCONSTRAINTMODE, CONSTRAINTSOLVEMODE, PARAMETERCOPYMODE, PARAMETERSSTATUS, CONSTRAINTRELAX (see Parametric constraints below) |
| tables | TABLE, -TABLE (Style, Width, Height, data Link), TABLESTYLE, TABLEDIT, TABLEEXPORT, DATALINK, DATALINKUPDATE, DATAEXTRACTION, -DATAEXTRACTION |
| express | NCOPY, FLATTEN, TCOUNT, TORIENT, BLOCKREPLACE, -BLOCKREPLACE, COPYM, BCOUNT (see [below](#ncopy-flatten-tcount-torient-blockreplace-copym-and-bcount)) |
| selection | SELECT, QSELECT, FILTER, FIND, DRAWORDER (Above objects, Under objects, Front, Back), TEXTTOFRONT, GROUP, -GROUP (?, Order, Add, Remove, Explode, REName, Selectable, Create), UNGROUP, CLASSICGROUP, GROUPEDIT (Name; Add objects, Remove objects, REName) |
| OLE objects | INSERTOBJ (a bitmap or a PNG, as a static picture), OLEOPEN (an object's document in its application), OLERESET (a frame back to its size at 100 percent), and the variables OLEFRAME, OLEHIDE and OLEQUALITY (see OLE objects below) |
| metafiles | WMFIN (Basepoint, Scale, X, Y, Z, Rotate, Explode, REpeat), and the variables WMFBKGND and WMFFOREGND (see WMFIN below) |
| references and images | CLIP, ADJUST, XATTACH, IMAGEATTACH, PDFATTACH, -PDFATTACH (Unit), PDFIMPORT, -PDFIMPORT (File, Polygonal, All, Settings), PDFADJUST, -PDFADJUST (Fade, Contrast, Monochrome), PDFCLIP (ON, OFF, Delete, New boundary), PDFLAYERS, -PDFUNDERLAY (?, Detach, Path, Reload, Unload), XREF, EXTERNALREFERENCES, IMAGE, -XREF (?, Bind, Detach, Path, pathType, Unload, Reload, Overlay, Attach — preserving typed 3D insertion Z), XOPEN, XBIND, -XBIND (Block, Dimstyle, LAyer, LType, Style), -IMAGE (?, Detach, Path, Reload, Unload, Attach), IMAGECLIP (ON, OFF, Delete, New boundary), IMAGEQUALITY (High, Draft), IMAGEADJUST, -IMAGEADJUST (Contrast, Fade, Brightness), XCLIP (ON, OFF, Clipdepth, Delete, generate Polyline, New boundary), TRANSPARENCY |
| housekeeping | PURGE, -PURGE (Blocks, DEtailviewstyles, Dimstyles, Groups, LAyers, LTypes, MAterials, MUltileaderstyles, Plotstyles, SHapes, textSTyles, Mlinestyles, SEctionviewstyles, Tablestyles, Visualstyles, Regapps, Zero-length geometry, Empty text objects, Orphaned data, All), RENAME, -RENAME (Block, dEtailviewstyle, Dimstyle, LAyer, LType, Material, multileadeRstyle, seCtionviewstyle, Style, Tablestyle, Ucs, VIew, VPort) |
| properties and links | DWGPROPS (the Drawing Properties dialog), HYPERLINK, -HYPERLINK (Remove, Insert: Area, Object) (see [Drawing properties, hyperlinks, GROUPEDIT, ATTREDEF and MEASUREGEOM Quick](#drawing-properties-hyperlinks-groupedit-attredef-and-measuregeom-quick)) |

**-ATTDEF, -BLOCK, -INSERT, AUDIT and prompts of two lines.**

-ATTDEF writes `Current attribute modes:` and, on the next line, `Invisible=N  Constant=N  Verify=N  Preset=N  Lock position=Y  Annotative=N  Multiple line=N` (two spaces between the modes; `Multiple line=` and the `Multiple lines` option are hidden when `ATTMULTI` is 0/OFF), then asks `Enter an option to change [Invisible/Constant/Verify/Preset/Lock position/Annotative/Multiple lines] <done>:` and shows the two lines again after each toggle. The first five modes carry to the
next -ATTDEF of the session while `Annotative` and `Multiple line` reset to `N` on every call, as AutoCAD 2021 does; the justification chosen with Justify carries too, shown as typed in `Current text style:  "Standard"  Text height:  2.5000  Justify:  MC` (showing the model height `height / scale` when the chosen text style is annotative); the point is then asked as `Specify middle point of text or [Justify/Style]:`, Justify lists
`Enter an option [Left/Center/Right/Align/Middle/Fit/TL/TC/TR/ML/MC/MR/BL/BC/BR]:` and asks the point of the choice with no options
left (`Specify middle point of text:`), Style asks `Enter style name or [?] <Standard>:` and shows the style line again, and the
height is `Specify height <2.5000>:` — or `Specify paper height <2.5000>:` when the chosen text style is annotative, and skipped when the style has a fixed height (non-positive values print `Value must be positive and nonzero.` and ask again). Constant asks `Enter attribute value:` where the others ask the prompt and the default.
When `Multiple lines` is enabled on an R2000 (`AC1015`) or later drawing (including new R2013 template drawings), -ATTDEF loops `Next line or <done>:` after a non-empty first line (joining lines with `\P`), then asks `Specify location of multiline attribute:` and `Specify opposite corner or [Height/Justify/Line spacing/Rotation/Style/Width]:` (where `Style` resets height to the style's fixed height or `TEXTSIZE`, resets line spacing to At least / 1x, keeps `TEXTSTYLE` unchanged, updates the chosen variable-height style's last height (group 42) to the height used on commit, and for a fixed-height style keeps both the entity height and `TEXTSIZE` at the style's fixed height even when `Height` is typed, matching AutoCAD 2021) to embed an MTEXT definition; on drawings older than R2000 (R12/R14), choosing `Multiple lines` refuses immediately at the mode prompt with GeometryHelper's message (`A DXF older than R2000 (AC1015) has no attribute of several lines: an MTEXT embedded in an ATTRIB or ATTDEF needs R2000 (AC1015) or later.`) and stays on the mode prompt (this R12/R14 refusal is OpenCAD2D's and GeometryHelper's own limit, not AutoCAD 2021's, which accepts multiline attributes on an open R12/R14 drawing). `-INSERT` prompts multiline attributes by printing `<prompt> - default value:` with each line indented four spaces, `<prompt> <accept default>:` (or `<prompt>:` when empty) and `Next line or <done>:`.
Enter at `Specify start point of text or [Justify/Style]:` puts the new attribute definition directly below the last one that stands in the space (an undo takes the last out and the one before it is then the last; one of several lines counts, going on from the point its box is held by, justified and turned as the box is: held top left at 10,10 and 2.5 high, the next is held top left at 10,5.8333 and its baseline starts at 10,3.3333), five thirds of its height down along its rotation (height 5, rotation 30 at 10,10 gives 14.1667,2.78312), in its justification, height and rotation, and asks nothing more; with none made yet it writes `Point or option keyword required.` and asks again, and Enter at the point after Justify writes `Invalid point.` and asks again (all measured in accoreconsole). The Attribute Definition dialog with `Multiple lines` ticked makes the same MTEXT definition as -ATTDEF's, keeping the line breaks of its Default as `\P`; a drawing older than R2000 refuses it with the message above. An INSERT with `ATTREQ` 0, and the `ATTDIA` dialog, give a multiline attribute the contents of its definition's MTEXT (`Line1\PLine2`), where they gave it the words joined by spaces.
An annotative text style makes the resulting attribute definition annotative and scales the paper height by `1 / scale` (even when `Annotative=N`); toggling `Annotative=Y` under a non-annotative style makes the definition annotative at the current scale without scaling the typed height.
-BLOCK asks the base point as `Specify insertion base point or [Annotative/mOde]:`. Annotative asks `Create annotative block [Yes/No] <Y>:` (setting uniform scaling `281 = 1` when `Yes`) and, whatever the answer, `Orient relative to sheet in paper space viewports [Yes/No] <N>:`, then the base point
again; mOde asks `Choose mode for selected object conversion [Convert to block/Retain/Delete] <Delete>:` and the base point
again, Retain keeping the objects, Convert to block putting a reference where they were and Delete, the default, erasing them. `WBLOCK` and `-WBLOCK` default to `.dwg` (`new block.dwg` in the dialog); `-WBLOCK` prompts `<path> already exists, do you want to replace it? [Yes/No] <N>:` (repeating with `Yes or No, please.` on invalid input, suppressed when `EXPERT >= 2`), re-prompts `Enter name of existing block or [= (block=output file)/* (whole drawing)] <define new drawing>:` after `Block "<name>" not found.` (including `=`) or `Cannot WBLOCK externally referenced block.`, and with `*` (Entire drawing) writes a copy of the drawing preserving Paper Space layouts, header variables and the dimension styles named below (of the dimension styles it drops the unused ones that the DIMSTYLE table does not list, except one that an XRECORD or other data points at and those of external references) while purging unreferenced blocks, layers, linetypes, text/mline/table/multileader/plot styles, empty groups and registered applications. `-WBLOCK` `<define new drawing>` asks `Specify insertion base point or [mOde]:` with the same conversion modes (`Delete` at the start of each command, remembering the choice while the command runs). BLOCK, -BLOCK, WBLOCK and -WBLOCK keep `INSUNITS = 0` (Unitless) rather than substituting millimetres, and WBLOCK / -WBLOCK set the target drawing's `$INSUNITS` before cloning objects so `RASTERVARIABLES` group 72 matches the written units (for example 5 for inches). A file of objects or of a block has the styles of the drawing, not those of a new one, as AutoCAD 2021 writes it: layer 0 and the current layer; the text style Standard, and Annotative where an object is in it or it is current; the table and multiline style Standard, and every table, multiline and multileader style that an object of the file is drawn in, those of nested blocks included, so that a multiline in a style WALL keeps it; the dimension styles of the list in the head of the drawing's DIMSTYLE table, used or not, the current one, which is the file's current one, those the written objects are drawn in, ISO-25 and Annotative, and Standard where a dimension, leader or tolerance of the drawing is drawn in it (AutoCAD 2021 keeps six styles in that list, the ones made or drawn in last, so of 20 styles B1 to B20 of an AutoCAD drawing the file has B15 to B20; a drawing made here lists every style made in it, and a style that an inserted file or a bound external reference brings is not listed, as in AutoCAD; a child style such as SITE$0 comes only where something in the file is drawn in it, a style of an external reference goes in no file of objects or of a block unless an object written is drawn in it, and then under the name Bind gives it (`xr$0$XD` for `xr|XD`), as does a layer, linetype or text style of a reference that does not go with the objects (AutoCAD 2021 refuses a DXF with the bar in the name of a dimension style, or of a record not marked dependent on a reference; a paste into another drawing does the same, a paste into the drawing copied from keeps every name); and a drawing of R12, which lists none, gives its current style); and the dimension variables, overrides included (DIMTXT 9 over a style of 2.5 gives a file with 9). A file with no multileader has the multileader style Standard of a new drawing and no Annotative. An imperial drawing whose Annotative style has DIMTXT 7 gives a file with 7, and MEASUREMENT 0. Still not carried: a current text, multiline, multileader or table style that no object of the file is in (Annotative apart). In
a block holds its base point as AutoCAD 2021 stores it (checked in its console): the block's own base point is (0, 0, 0) and its objects
are moved by minus the point chosen, so -BLOCK at 105,50 of a line from (105, 50) to (115, 50) and a circle of radius 5 about (110, 60)
stores the line from (0, 0) to (10, 0) and the circle about (5, 10), and the reference that Convert to block leaves, like one inserted
at 105,50, stands at the point chosen and shows them where they were. BLOCK, -BLOCK, WBLOCK with Convert to block and ATTREDEF all
store it so. In a UCS other than the world's the block is defined in the axes of the UCS as well: in UCS Z 90 a line drawn from 0,0 to 10,0 is stored in the block
from (0, 0) to (10, 0), the objects turned back about the base point, and the reference that Convert to block leaves, like one put in that
UCS at rotation 0, is turned by the UCS (rotation 90) so that the objects stand where they were drawn. A file WBLOCK writes holds
its objects in the UCS axes with the base point at its origin (its INSBASE is nought), so the file inserted in the world shows them
as they were drawn in the UCS. A dimension is copied into the block with a picture of its own at any base point, so that a move of the original never carries the block's picture; a table the block turns back (a UCS other than the world's) is drawn anew in a picture of its own, its rows as they are, and one only moved keeps its picture; an OLE frame is kept upright in the block, its centre where the turn puts it, as MOVE and ROTATE keep it. A block made before this, by the presenter, keeps the point chosen as its base point, and draws as it did. A selection
holding an object the library cannot move (an extruded, revolved, lofted or swept surface, a solid with no data of its shape, a mesh or a proxy, an MLINE without its style; a 3DSOLID, a BODY, a REGION and a plane or NURBS surface it moves with the rest) is
kept as it stands, with the point chosen as the block's own base point, and in a UCS whose axes are not the world's the command says so: `An EXTRUDEDSURFACE cannot be turned to the axes of the UCS: the
block is defined in the world axes.` WBLOCK of such a selection writes the file with the objects as they stand, the base point chosen (or the block's own) kept as the file's INSBASE where the objects cannot be moved to its origin (in the world UCS too, without a word), and says the world axes once where it also makes the block (Convert to block). A name in use asks `Block "GHB3" already exists. Redefine it? [Yes/No] <N>:` (repeating with `Yes or No, please.` on invalid input, in both `-BLOCK` and `-INSERT name=file`), writes `Block "GHB3" redefined` when redefined, and on `No` or Enter in `-INSERT name=file` ends the command quietly without inserting anything. In `-INSERT`, a file path without `=` reuses the local block of its stem directly when it already exists (without asking to redefine), extensionless file paths default to `.dwg`, a name that is no block of the drawing is looked for as `name.dwg` (a `.dxf` is not looked for, as AutoCAD 2021 does not) first as given (from the current folder), then in the folder of the drawing and in each of the support folders (a path with a folder is taken as given or from the folder of the drawing and never searched for by its file name alone, as AutoCAD 2021 does not), so that `-INSERT detail1` of a drawing in `D:\Plans` inserts `D:\Plans\detail1.dwg` (a block of the drawing of that name is inserted whatever file there is; a path with spaces may be typed quoted or not; `*"path"` is invalid in AutoCAD 2021 too, `*name` and `*path` are not), redefining an external reference or dependent block via `name=file` fails after Yes with `** Error: Cannot redefine Xrefs or their dependents.`, `*name=file` is refused with `** Error: You may not explode blocks using the` and `"block name=file name" syntax.`, inserting or redefining a file that defines a block of the target name fails with `Block <name> references itself` and `*Invalid*`, and each duplicate named block from the file prints `Duplicate definition of block <name>  ignored.` (before `Block "<name>" redefined` on redefinition); `?` asks `Enter block(s) to list <*>:` (names or
patterns, letters of either case the same), writes `Defined blocks.`, each block that matches quoted and indented two spaces in
the order of the names, and the table of counts of what matched (user blocks, external references, dependent blocks, unnamed
blocks), and ends the command. An external reference is listed with `Xref: resolved` (`unloaded`, `not found`) and each block
of its drawing, while it is loaded, with `Xdep: "grid"`, as AutoCAD 2021 writes them: `"grid"` and `"grid|TAG"` for the block
TAG of the drawing grid, the notes from the 37th column, or 3 spaces after a name that reaches it. These blocks are held while the
reference is loaded and not in the drawing's table or its file, as AutoCAD keeps them in memory and writes none; -INSERT of one
says `Cannot insert dependent block.` and -BLOCK refuses its name. -INSERT's and MINSERT's `?` (including typed `? *`) prompt `Enter block(s) to list <*>:`, list the user's blocks alone with the table of user blocks and unnamed blocks (`User     Unnamed`), and end the command, as AutoCAD 2021 lists what they can insert. -INSERT writes
`Units: Millimeters   Conversion:    1.0000` with the conversion in a field of ten and offers `[Basepoint/Scale/X/Y/Z/Rotate/Explode/REpeat]` at the insertion
point: Explode asks `Explode block [Yes/No] <Yes>:` and the point again, and the block is exploded where it is placed; REpeat
(typed `RE`, as `R` is Rotate) places the block again and again until Enter; Scale and X offer `<1>`, and a negative X scale
factor defaults Z to `|X|` as AutoCAD 2021 does. Prefixing a block name with `*` (`-INSERT *<block>`) asks `Block cannot be exploded. Insert as block? [Yes/No] <N>:` when the block has exploding disabled (`280 = 0`, repeating with `Yes or No, please.` and continuing as a normal insert on Yes), and for an explodable block omits the `Units:` line (still applying unit conversion silently), prompts `Specify insertion point for block:`, `Specify scale factor for XYZ axes:` (requiring a positive nonzero scale, Enter giving 1) and `Specify rotation angle <0>:`, and remembers `*<block>` as the default name for the next `-INSERT`. EXPLODE, BURST and `-INSERT` with Explode of a block reference keep every
exploded plan dimension's stored rotation / horizontal direction in `[0, 360°)`; when the reference is mirrored they also
restore each flipped dimension's normal from `(0, 0, -1)` back to `(0, 0, 1)`, reflect any oblique slant, clear group 12
and redraw a fresh `*D` block so the exploded dimension sits where the inserted one was drawn. Explicit text rotation (group
53) stays unchanged across EXPLODE, MIRROR, ROTATE and SCALE; a 3D non-uniformly scaled insert (including `|sx| == |sy| != |sz|`,
such as `(2, 2, 1, R30)` or nested `(1, 2, 1)` inside `(2, 1, 1)`) writes the transformed horizontal direction (group 51,
for example `150°` for `(-1, 2, R30)` and `(-2, 2, 1, R30)`, `180°` for `(-2, 1)` and `330°` for `(2, 1, R30)` and
`(2, 2, 1, R30)`), 3D-uniform EXPLODE (`|sx| == |sy| == |sz|`) clears group 51 to `0°` on non-ordinate dimensions, and
MIRROR, ROTATE and SCALE leave group 51 unchanged (on ordinate dimensions too under MIRROR).
Redrawn dimension pictures draw an explicit text rotation at `53 - 51` wrapped into `[0, 360°)` (for example `55°` for
`(2, 1, R30)`, `235°` for `(-1, 2, R30)` and `45°` when `51 = 340°` and `53 = 25°`). Commands that set a text angle
(`DIMTEDIT` Angle, `DIMEDIT` Rotate, `DIMORDINATE` Angle and creation Angle options) treat a typed UCS `0` as the style's
default (so a creation `Angle` of `0` leaves group 53 at `0` and draws the default text direction — for example, a vertical
`DIMLINEAR` with `A 0` draws at `90°`, not `0°`) and otherwise store `53 = (world angle + 51)` wrapped into `[0, 360°)` so
a dimension carrying a non-zero group 51 draws at the world angle typed in the current UCS (for example, a `DIMORDINATE`
in `UCS Z 20°` with text angle `25°` stores `51 = 340°`, `53 = 25°` and draws at `45°`, and with text angle `340°` stores
`53 = 340°` and draws at `0°` world). A dimension with no horizontal direction (`51 = 0`) cannot hold a text angle that
comes to world `0°`, since `53 = 0` is the default, so its text returns to the default. `ROTATE` (including Copy),
non-associative `ARRAYPOLAR` / `ARRAYPATH`, and associative path-array source rebuilds / `ARRAYEDIT` Base point turns
redraw turned plan dimensions carrying an explicit text rotation, and `-BLOCK` / `WBLOCK` in a rotated UCS write the UCS
turn into group 51, so every `*D` picture agrees with group 53, matching AutoCAD 2021. Creating an associative array
(`ARRAYRECT`, `ARRAYPOLAR`, `ARRAYPATH`) or replacing its source objects with `ARRAYEDIT` REPlace also redraws every
copied plan dimension (not only turned ones carrying group 53) so the source `*D` picture is drawn in place rather than
left at the original world location.
AUDIT asks `Fix any errors
detected? [Yes/No] <N>:` (refusing non-Yes/No input with `Yes or No, please.`) and reports as AutoCAD 2021's console does: `Auditing Header`, `Auditing Tables`, `Auditing Entities
Pass 1`, `Pass 1 100     objects audited` (the count of objects rounded up to a hundred, from the presenter's own count),
`Auditing Entities Pass 2` and its count, `Auditing Blocks`, ` 0       Blocks audited`, `Auditing AcDsRecords`, a line for each
error found, `Total errors found 1 fixed 0` and `Erased 0 objects` (reporting the actual count of entities erased during `AUDIT Yes`, such as entities with non-finite coordinates). DIMLINEAR's `Specify dimension line location or` and the options
`[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:`, PLINE's arc segment prompt and -DIMSTYLE's option prompt are written on two
lines in the history, as AutoCAD writes them; the command line shows each on one line.

A block that inserts itself, directly or through other blocks, is told under `Auditing Blocks`, before ` 2       Blocks audited`, as AutoCAD 2021's console tells it (measured in accoreconsole): `Blocks are self referencing`, then a line `Block "A" references block "B"` for each step of the path walked, and with `Yes` `The reference to block "B" from block "A" will be deleted` (the block the closing INSERT stands in first, then the block it places). Each block of the table is walked along its INSERTs in order. Answering No, a walk stops at the first loop it meets, so each block that reaches a loop gives one error: `A` and `B` inserting each other give 2 (`A, B, A` and `B, A, B`), and `D` inserting `A`, which inserts itself, gives 2 (`A, A` and `D, A, A`). Answering Yes, the INSERT that closes a loop is replaced by a text `Circular block ref "A"` 2.5 high at the origin (its handle, layer, colour, linetype, lineweight and extended data kept, as AutoCAD 2021 leaves them (measured); its attributes and a MINSERT's array go) and the walk goes on, so the same two blocks give `Total errors found 1 fixed 1` and `D` none. An anonymous block is named without its number (`*U` for `*U12`). The replacement is one undo step, `AUDIT`. AutoCAD 2021's console RECOVER leaves the loops as they are, in a DXF and in a DWG (measured in accoreconsole), and prints nothing of them; the presenter's RECOVER is on purpose an open followed by AUDIT Yes, so it fixes them and tells them as AUDIT does. The Remote `audit` request and the MCP `audit` tool count it as `SelfReferencingBlock`.

**Multilines (R2.1).**

<a id="multilines"></a>

MLINE (`ML`) writes `Current settings: Justification = Top, Scale = 20.00, Style = STANDARD` and asks `Specify start point or
[Justification/Scale/STyle]:`; each option asks its question (`Enter justification type [Top/Zero/Bottom] <top>:`, `Enter
mline scale <20.00>:`, `Enter mline style name or [?]:`, the question mark listing `Loaded mline styles:`) and comes back to
the settings and the start. Then `Specify next point:` (accepting hidden `_U`/`U`/`Undo` silently while keeping the
start point, refusing invalid text with `2D point or option keyword required.`), with `[Undo]` from the second point
and `[Close/Undo]` from the third, until Enter. The multiline is drawn under the cursor as the points so far and the
cursor make it, and is made as the command ends, one undo step; a scale of nought or below is taken, as AutoCAD takes
it. When `FILLMODE` is on and the multiline's `MLINESTYLE` has fill enabled (bit 1, `FillColor`), the display fills
each segment between its outermost elements and any active outer round end caps behind the element lines; the fill is
display-only and ignored by crossing selection and picking, as in AutoCAD 2021. The settings are the drawing's
`$CMLJUST`, `$CMLSCALE` and `$CMLSTYLE`, which CMLJUST, CMLSCALE and CMLSTYLE set. A drawing with no style STANDARD is
given the one AutoCAD starts with by a finished MLINE or by an MLSTYLE edit, in the same undo step as the multiline or
the edit (one Undo takes both back); Esc or Cancel before that leaves the drawing as it was, with no style and no undo
step. The multiline is a `DxfUnknownEntity` written by [`DxfMlineBuilder`](xref:GeometryHelper.Dxf.DxfMlineBuilder) as
AutoCAD writes it, so that MOVE, COPY, ROTATE, SCALE and MIRROR move it (its scale follows a scale, its elements stay on
the same side of its line in a mirror).

`-MLEDIT` (and `MLEDIT` with no window) asks `Enter mline editing option [CC/OC/MC/CT/OT/MT/CJ/AV/DV/CS/CA/WA]:` on the
command line even when a window is attached, whereas `MLEDIT` in the window opens the Multiline Edit Tools dialog. The
crosses, tees and corner joint ask `Select first mline:` and `Select second mline:`, and `Select first mline or [Undo]:`
once a pair was tried; the others ask `Select mline:` (the cuts and the weld then `Select second point:`). A pick that
is no multiline is `Please pick mlines only.`, two that do not meet `These multilines do not intersect.`, the second
point of a cut on another multiline `Please pick the same mline.`; Undo takes back the last edit of the command and
drops `[Undo]` from the prompt (as AutoCAD 2021 does even when earlier edits remain), writing `Command has been
completely undone.` only when no edits remain; Enter ends the command (including before the first edit). The records are
those AutoCAD 2021 left, the numbers read back from accoreconsole: for a style of three elements at 0.5, 0 and -0.5 at
scale 1 through (0, 0)-(100, 0) crossed by (50, -50)-(50, 50), CC breaks all three elements of the first from 50 to 51
(the width of the second), OC also breaks the outer two of the second from 49 to 50, and MC breaks the outer two of
each. CT, OT and MT trim or extend the first (picked on the part to keep) to the line of the second, its elements
stopping 1 short of it at the second's near edge, the merged tee running the middle element on to the second's middle
element (49.5); OT and MT also open the second's near element across the first's width; the end caps of the end moved
are left off (flag 4 or 8). CJ moves both ends to where the lines meet and mitres the elements across the corner,
matched by rank from the inside of the bend to the outside: of (0, 0)-(80, 0) and (100, -50)-(100, 50) picked at
(20, 0) and (100, -30), the first runs on to (100, 0) with its elements 1, 0.5 and 0 past it and the second stops at 49,
49.5 and the whole. For differing element counts, outer elements pair from both sides inward and extra middle elements
of the wider multiline meet the narrower one's central element, matching AutoCAD 2021 whenever the narrower multiline
has up to 3 elements and on every wider multiline; this differs from AutoCAD 2021 when the narrower multiline has 4 or
more elements, where OpenCAD2D connects inner elements without gaps (for P4 vs P5 left, P4's `-4` ends at x = 57 vs
AutoCAD's 47; P4 vs P5 right, at 39 vs 47; P5 vs P6 left, P5's `-7` tail is 12 vs 2; P4 vs P6 left, P4's `-4` tail is
12 vs 2). AV puts a vertex on the line at the pick (`(50, 0.3)` gives `(50, 0)`), DV takes the nearest vertex out, CS
cuts the element picked between two picks, CA every element, WA welds what is cut between two picks. A pick on nothing
asks again without a word, and Enter at `Select first mline:` or `Select mline:` ends the command cleanly, as AutoCAD's
console answers. CJ with a closed multiline, and a tee whose first (the stem) is closed, are `Invalid operation on a
closed multiline.`; CT onto a closed multiline trims the stem to its near element and leaves the closed one whole, and OT and
MT do the same and open the near element across the stem (a stem (100, 100)-(100, -50) onto a square of 200 at scale 20 opens
its first side from 80 to 100). A stem whose element would meet the closed multiline's element before its start or past its end,
where another segment goes on (the stem 12 from the corner of that square, whose elements stand at 12, 7, -3 and -8 at scale 10),
is `Invalid operation on a self intersecting multiline.` in AutoCAD 2021, and the presenter does as it does: the elements that
meet are stopped, the others left running, the closed multiline left whole. AutoCAD says the same of a tee onto an open
multiline past a vertex it turns at. The crosses CC, OC and MC say it too, and change neither multiline, where an element would be
broken past the end of an element that another segment goes on from: the L (0, 0)-(100, 0)-(100, 100) at scale 20 crossed by
the vertical (85, -60)-(85, 60), whose second element stands at 105, is refused (a vertical at 80 is crossed; 85, 95 and 100 are refused), and so is a crossing
of the second segment at y = 5, 10 or 15, where the break starts before the segment does. A cross meets a segment on its line, run
on past the first segment's start or the last segment's end of an open multiline (a vertical at x = -10 crosses the L; one at
x = 105 is `These multilines do not intersect.`). CJ near an open end runs the end on to where the lines meet. The crosses and the
corner joint do not work on the segments the picks lie on: of every pair of segments of the two multilines whose lines meet on
both (or past a free end, as above) AutoCAD 2021 takes the pair whose meeting is nearest the picks, the distance along the first
multiline from its pick added to that along the second from its pick, the later pair where two are as near (the L above and
the Z (50, -30)-(50, 30)-(150, 30), picked at (20, 0) and (130, 30), are crossed at (100, 30), though the first pick is on the L's
first segment, which meets the Z's first at (50, 0) as well). A closed multiline's distance along itself counts from its start the
shorter way round, so that a crossing near its last segment counts as near its start: the rectangle (0, 0)-(200, 0)-(200, 100)-(0, 100)
crossed by the horizontal (-20, 50)-(220, 50), picked on its bottom edge at (70, 0), has the left edge broken (550 along the 600, counted
as 50) where the second is picked at (175, 50) and the right edge where it is picked at (185, 50), and two crossings as near as each
other go to the earlier segment of a closed multiline (the later of an open one; 900 random crosses of a square, a rectangle and a
triangle 183 differed from AutoCAD before and 85 now). Where no pair can be made the lines may still meet past a vertex of one multiline's
first or last segment while the other runs on past its free end: a cross says `Invalid
operation on a self intersecting multiline.` and a corner joint says nothing and puts that first multiline's start caps off,
as AutoCAD does; any other miss is `These multilines do not intersect.` (the L crossed by (30, -60)-(30, -40)-(xe, -40) is
refused as self intersecting for xe up to 99.9 and does not meet it at 100). AutoCAD takes a closed multiline as the run of
its segments from the first to the last, as it takes an open one: its first segment is run on past its start and its last past
its end, and no other, so that for the square (0, 0)-(100, 0)-(100, 100)-(0, 100) a vertical (x, -60)-(x, 60) is crossed up to
x = 80 and refused as self intersecting from 82 to 100 (within the width of the corner), and past the corner (100, 0), on the line
of the first side beyond its end, is `These multilines do not intersect.` (x = 102 to 140), where a horizontal (60, y)-(160, y) across
the right side is `Invalid operation on a self intersecting multiline.` for every y below 20, those past the corner (100, 0) among them
(369 crosses of the square, 120 that differed now 3). A cross whose break lies wholly past the free end
of the last segment (the L crossed by the horizontal (30, 140)-(110, 140)) takes nothing out of it: AutoCAD writes that break
inside out and draws a stray piece there, which the presenter does not copy. CS, CA and
WA from one segment to another cut from the first pick to the end of its segment, the segments between whole and the next
segment up to the second pick (on a closed multiline the shorter way round between the picks, whichever is picked first: the
square of 100 cut from (30, 100) to (50, 0) leaves the top edge cut for 30, the left edge cut whole and the bottom one for 50, and
the same where the picks are given the other way round, the 220 through (100, 100) and (100, 0) being the longer; 700 random cuts of
six closed shapes, each followed by a moved vertex, 320 differed from AutoCAD before and 57 now, all of them CA at mitred corners): CA from (50, 0) to (100, 50) on (0, 0)-(100, 0)-(100, 100) at scale 20 leaves the first segment
drawn to 50 and the second from 50 (70 for the bottom element, which starts at the outer corner); round the first vertex of a
closed one AutoCAD starts the cut on the first segment at the vertex, so that a stub of the outer element is left at the
corner, and the presenter does the same. A merged cross or tee of four elements breaks the elements pair by pair from the
outside: the outer pair of one across the outer pair of the other, the inner pair across the inner pair (AutoCAD 2021's
numbers at offsets 1, 0.5, -0.5, -1, scale 10: 90 to 110 and 95 to 105). WA takes out every stop and start that lies between
the two picks, one by one, as AutoCAD 2021 does, so that a cut the picks cover whole is welded and one they cover half is left
turned inside out: the bottom element cut from 60 to 120 on (0, 0)-(200, 0), welded between two picks on the top element at 20
and 90, is left drawn from 0 to 120 and not at all after it. Round the first vertex of a closed multiline the outer element
keeps the stop at the vertex, which AutoCAD leaves too: the square of 100 cut from (0, 50) to (50, 0) and welded between the same
picks has its top element whole and its bottom one drawn only from 0 to 20 on the first segment, before the corner. A pick on a
cut finds nothing there, as nothing is drawn.

The tees work on a pair of segments as the crosses do, found a little differently (AutoCAD 2021's numbers at scale 20). The stem is
run on past the free end of its first or last segment, and the second is met on one of its segments (the end of its last
is not on it) or run on past its own free end: of those pairs the one whose meeting is nearest the picks is taken (the distance
along the stem from its pick added to that along the second from its pick, a closed second's distance along itself counted from its
start the shorter way round as the crosses count it: 600 random tees onto a square, a rectangle and a triangle 201 differed from AutoCAD
before and 176 now), and that pair alone says whether the tee is made, or
`These multilines do not intersect.` where the second is met past its free end. Two pairs as near as each other (a stem that runs along
a segment of the second between them) go to the one on the earlier segment of the second where one meets it on a segment and the
other past its free end, else to the one whose stem segment is farther from the stem's pick, then the nearer along the stem, then the earlier,
as 334 of 356 such tees did. The end of the stem kept
is the one on the side of the meeting its pick is on (the stem (30, -60)-(30, -100)-(80, -100) picked on its second segment at
(55, -100), onto (0, 0)-(100, 0), has its start moved to (30, 0) with both elements starting 20 along, at the second's near
edge). Where none can be made, it is `Invalid operation on a self intersecting multiline.` if any pair has the stem run on past
its free end to a second that is met past a vertex of its own on an end segment, or a stem that is met past a vertex of its own while
the second is met past its free end (the stem (130, -100)-(130, -60)-(180, -60) onto (0, 0)-(100, 0), whose line x = 130 meets the
second past its end), the stem's start caps put off and nothing else changed; every other miss, such as the
stem (130, -60)-(130, -100)-(180, -100) run on to the same line, is `These multilines do not intersect.`. A pick on the very point
the lines meet keeps the start of that multiline in a corner joint; the same multiline picked twice is nothing said for a cross or a
tee (AutoCAD asks for the first again) and `These multilines do not intersect.` for a corner joint. A break across the second that
reaches the end of its last segment leaves nothing beyond it, as a cross's does. Each element of the stem stops at
the second's near element wherever the two meet: on the piece of that element's mitred path nearest the segment of the pair, which within the width
of a corner of the second is not the segment itself (the stem (100, 150)-(160, 150)-(160, 250) onto (70, 40)-(70, 120)-(30, 120)-(30, 240), picked at (113, 150) and (30, 223), has its
first element start 20 along from (30, 150) and its second 60, where it meets the first side's outer element at x = 90; 8 253 tees of stems of one or two segments onto seconds of two or three whose picks lie clear of the other multiline, 1 847 of them differing from AutoCAD before and 598 now).

A cross near a corner breaks each element on the segment of its own line the crossing is nearest the picks on, so that within the
width of a multiline of a corner the elements of one crossing are broken on different segments: a break that runs past the end of
an element over a corner is written from where it starts to the end of that segment, the next segment whole and the rest of the
break as the start of the one after it, where each of the two lines of the other multiline meets the element's path once (the
staircase (0, 0)-(100, 0)-(100, 100)-(200, 100) crossed by the vertical (82, -60)-(82, 60), picked at (20, 0) and (82, -30), holds
`{0, 82}` and `{0, 82, 102}` on its first segment, nothing on its second and `{2}` on its third for the first element). A line that meets
the element's path twice or not at all (the U (0, 0)-(100, 0)-(100, 100)-(0, 100) crossed by the same vertical; the L crossed at
x = 85) is `Invalid operation on a self intersecting multiline.`, and the elements are broken one by one up to the one it is said
of, the ones before it left broken (the staircase crossed by the horizontal (40, 82)-(160, 82) across its second segment breaks
the first element and says it of the second). A cross that runs the second multiline on past its end (OC, MC), and a break that
ends exactly on a vertex, are not copied.

**Grips, STRETCH and the modify commands on a multiline.** A multiline has a grip at each vertex of its line, as AutoCAD
2021's `GetGripPoints`; dragging one moves the vertex as `MoveVertexAt` does: a segment that keeps its way keeps its cuts where
they were along it, one that turns is drawn whole again (cut 30 to 60 on (100, 0)-(100, 100), the vertex moved to (100, -10),
the cut is 40 to 70 from it). Where a cut goes across a vertex (the L of 100 by 100 cut from (50, 0) to (100, 50), whose second segment holds 50 for its first
element), a move that makes the segment before whole puts a nought in front of the next list (the vertex (100, 0) moved to
(100, -10) holds 0 and 60) and leaves the end of the multiline with nothing past its last vertex; a segment that turns keeps such a
list as it was, and no stretch goes below nought. A closed multiline is moved the same way, its first segment following its last (the
square of 100 cut from (100, 50) to (50, 100) across (100, 100), whose vertex (100, 100) goes to (90, 90), holds 0 and 50 there for
its first element where it held 50), but for the first segment and the last, which join the end of the points to their start:
AutoCAD puts no nought in front of their lists (the triangle (0, 0)-(100, 0)-(50, 80) cut from (75, 40) to (25, 40) across (50, 80),
whose vertex (100, 0) goes to (90, 0), still holds `{47.1699}` at (50, 80)), except that an empty list on the last segment (a cut that
goes across it from the segment before) gets its nought when the move makes the segment before whole (the square of 100 cut from (15, 0)
to (15, 100), whose vertex (100, 100) goes to (108, 91), holds `{0}` for both elements at (0, 100) where it held `{}`). A stop that comes
to lie at or past the end of a segment of a closed multiline is left out, an odd list or an even (the six-sided staircase (0, 0)-(100, 0)-(100, 50)-(50, 50)-(50, 100)-(0, 100) cut from
(75, 50) to (50, 92), whose vertex (50, 100) goes to (50, 90), holds `{}` for the first element at (50, 50) where it held `{42}`). A closed multiline whose move shortens a segment until a cut that reaches its end starts at the
end leaves that stop out, the element drawn to the end (the six-sided staircase (0, 0)-(100, 0)-(100, 50)-(50, 50)-(50, 100)-(0, 100)
cut across (0, 0) from (0, 10) to (10, 0), whose vertex (0, 0) goes to (0, 10), holds `{0}` and no longer `{0, 90}` on its last segment) and the list that goes on
across the next vertex then gets its nought (`{0, 10}`), where a move that carries the start of a cut that goes on across a vertex back past the start of the segment
leaves that list at nought and neither a start of nought twice nor one below it. MLEDIT's CS and CA take nothing out of an element where the picks lie beyond
the end of its stretch, as at the concave corner (50, 50) of the staircase, cut from (60, 50) to (50, 60), where the second element of the third side runs
50 along from the outer corner (120, 70) and the cut starts at 60 (288 moves of the staircase and 700 of four shapes probed,
107 differed from AutoCAD before and 8 now). Where the first pick of CA lies off an element's stretch (short of its start or past its end: the second element
of the staircase (0, 0)-(120, 0)-(120, 60)-(70, 60)-(70, 120)-(0, 120), closed, which starts 20 along the side from (70, 60), picked at (70, 78)), AutoCAD cuts that element
at the second pick alone: with the second pick at (0, 60) the first element is cut from 18 along the third side to 60 along the last, the second element only up to
80 along the last, the sides between it left whole. The stretch of an element before the first vertex of a closed multiline is left where a cut runs on round past that vertex, and
where the two ways round between the picks are as long as each other the cut does not run past the first vertex (700 cuts of six closed shapes: 57 differed from AutoCAD before and 0 now, 600
random cuts of open and closed shapes: 117 differed before and 87 now, all the rest at the last vertex of an open multiline of six vertices). STRETCH moves the vertices inside its window the same way, and the whole multiline where all are
inside. TRIM and EXTEND work on a multiline as AutoCAD 2021 does: an edge counts only where it crosses every element as many
times (one that meets some element more often than another leaves the multiline as it is), each element at its own hit, which
near a corner can be on different segments: the edge (120, -30)-(95, 20) meets the top element of (0, 0)-(100, 0)-(100, 100) at
scale 20 at (100, 10) on its second segment and the bottom one at 115 on its first, so that picked past it the multiline ends at
(100, 10) with the bottom element stopped at 115 and cut away on the second segment, and picked before it the multiline starts at
(115, 0) with its top element cut away on the first segment (a first segment that runs back, as AutoCAD writes it); the new end
stands on the multiline's line where the
element that runs furthest still reaches the edge, each element stopping where it meets the edge (trimmed by the edge
(40, -60)-(60, 60) and picked before it, (0, 0)-(100, 0) at scale 20 starts at 46.67, its top element at 50); a piece taken
out between two edges leaves two multilines, and a closed one opens between the two cuts round the pick. Near a corner of a closed multiline an edge meets the elements on different
segments, and each element is then taken between its own two cuts of the pair the pick lies between, as the element nearest the
pick says (the square of 100 cut by the edge (120, -30)-(95, 20) and the line x = 50, picked at (75, 0), leaves the top element from
(100, 10) round to (50, 0) and the bottom one from (115, -20) round to (50, -20)). EXTEND runs the
nearer end on to the nearest edge every element meets. A multiline is a cutting or boundary edge for other objects by its
elements. OFFSET says `Cannot offset that object.`, FILLET `Fillet requires 2 lines, arcs, or circles.`, CHAMFER `Chamfer
requires 2 lines.`, LENGTHEN `Cannot LENGTHEN this object.` and BREAK `Object can't be broken` and asks again, AutoCAD's words.
BREAK of a closed polyline or spline takes out the stretch between the two points in the order of the object's own parameter,
whichever point is picked first, so the stretch that runs through its first vertex stays: on a rectangle 1 000 by 500 from
(0, 0), BREAK at (800, 0) then (200, 0), or (200, 0) then (800, 0), leaves (800, 0), (1 000, 0), (1 000, 500), (0, 500),
(0, 0), (200, 0); a circle or an ellipse loses the arc counter-clockwise from the first point to the second (AutoCAD 2021's
console). EXPLODE of an external reference says `1 was an external reference.` at "Select objects:" and `None found.` at Enter; XPLODE counts it
invalid (`1 objects found. 1 invalid.`) and asks for no option.

FILLET and CHAMFER refuse two objects that lie in two planes, as AutoCAD 2021 does, and change neither: two lines at different
heights that cross in the plan (a line along X at Z 0 and one along Y at Z 500) write `Lines are non coplanar.`, a line and a
polyline `Line and polyline are non coplanar.`, any other two objects `Two entities are non coplanar.`; two parallel lines
share a plane at any heights and are rounded as before, and heights less than 0.00001 apart count as one, the limit AutoCAD 2021 was measured to use (an arc, circle or spline with a polyline keeps `Cannot fillet between these two entities.` at any heights).

XLINE Offset and OFFSET keep one distance between them, OFFSETDIST, as AutoCAD 2021 does: after OFFSET 7 the XLINE Offset prompt is `Specify offset distance or [Through] <7.0000>:`, and an XLINE Offset by 5 makes OFFSET offer `<5.0000>`.

A new drawing starts FILLET with the radius 0, as acad.dwt and acadiso.dwt do (`Current settings: Mode = TRIM, Radius = 0.0000`): the first FILLET of two lines, or of a polyline, leaves the corners sharp until FILLETRAD or Radius is set. At the Polyline option's `Select 2D polyline or [Radius]:` (CHAMFER's `[Distance/Angle/Method]`) `L` takes the object made last; where that is no 2D polyline, or a line is picked, `Object selected is not a 2D polyline` is written and the prompt is asked again.

FILLET and CHAMFER take a second object picked with Shift held as "shift-select to apply corner": both objects are cut or run
to their corner whatever FILLETRAD or the chamfer distances say, in the preview too, and the radius and distances stay as set. CHAMFER on two adjacent segments of one polyline applies Dist1 (or Length and Angle) to the segment picked first and Dist2 to the segment picked second, and refuses invalid chamfer angles (negative, clockwise under ANGDIR = 1, 180 degrees or more, or angles whose sum with the corner angle reaches 180 degrees) with `Invalid chamfer angle.`, matching AutoCAD 2021. A closed polyline whose first vertex is rounded or cut (by Polyline or by two segments picked at that vertex) starts at the end of that corner and finishes at its beginning, as AutoCAD 2021 writes it: a closed 20 by 20 square from (0, 0) filleted by 3 reads (3, 0), (17, 0), (20, 3) and so on to (0, 17), (0, 3). FILLET and CHAMFER also join a lightweight or old-style 2D polyline with a line or a second polyline into one polyline in Trim mode (a line and a closed polyline, as AutoCAD 2021 leaves them, make one open polyline that goes on in the direction the polyline had, and two polylines one in the direction of the first picked: with a closed square (0, 0), (100, 0), (100, 100), (0, 100) and a line from (50, -50) to (50, 50), FILLET R5 picked at (80, 0) and (50, -30) reads (50, -50), (50, -5), arc, (55, 0), (100, 0), (100, 100), (0, 100), (0, 0), and picked at (20, 0) reads (0, 0), (45, 0), arc, (50, -5), (50, -50); the side picked decides which part of the ring is kept) (keeping the surviving polyline's handle, type and layer, or adding a standalone arc/line in No trim mode), handle non-adjacent straight segments on an open polyline, support `Polyline` (`_P`) and pairwise corners on old-style 2D polylines (`DxfPolyline2d`, preserving spline-fit group 70 and control-frame vertices on `FILLET`/`CHAMFER` Polyline, refusing two segments of one curve-fit polyline with `Cannot fillet polyline arc segments.` / `Cannot chamfer polyline arc segments.`, and refusing fitted heavy polylines paired with a line with `Cannot fillet a line with a splined or curved polyline.` / `Cannot chamfer a line with a splined or curved polyline.` or with another polyline with `Cannot fillet between these two entities.` / `Cannot chamfer between these two entities.`), reporting `N was/were parallel` for collinear corners of any polyline, and on polylines containing arc (`bulge`) segments (preserving arc radius on chamfer and exact tangent arcs on fillet), and FILLET rounds or meets a planar spline with a line, arc or circle (extending along AutoCAD's extension path or trimming the spline in place). Collinear lines write `Collinear lines connot be filleted.` / `Collinear lines connot be chamfered.`, parallel lines in CHAMFER write `Lines are parallel` and `*Invalid*`, picking an arc or circle in CHAMFER writes `Chamfer requires 2 lines (not arc segments).` and re-prompts, and invalid pairs with a polyline write `Cannot fillet between these two entities.`. With `Edge = Extend`, TRIM and EXTEND in Standard `<select all>` mode also check non-overlapping objects whose extensions cross the picked object (while Quick mode leaves `Edge = Extend` off, matching AutoCAD 2021).
LENGTHEN (shortening), TRIM and BREAK keep the handle of a line, an arc, a ray, a LWPOLYLINE, an elliptical arc and a spline: the
first piece kept is that object (its extension dictionary and extended data stay), and the other pieces are new objects; a
circle cut to an arc keeps its handle too, as the ARC (the console shows CIRCLE:181 become ARC:181), but an old-style POLYLINE
and a 3D polyline are erased and drawn again, as AutoCAD 2021 makes new objects of them when they are cut or shortened.
LENGTHEN lengthens an old-style or a 3D polyline too, in place with the handle kept (a 3D one along its own direction: the end
of (0, 0, 0), (10, 0, 0), (10, 10, 5) given Delta 3 goes to (10, 12.6833, 6.3416)). EXTEND runs an open old-style 2D polyline or
a 3D polyline on as well, as AutoCAD 2021 does (checked in its console): the end of (0, 0), (10, 0), (10, 10) picked at (10, 9)
goes to (10, 30) on a line at y 30, the handle kept; a curve-fit old-style 2D polyline moves its end vertex and updates its
end bulge along the end arc or line segment, keeping its fit, and a spline-fit old-style 2D polyline or 3D polyline adds the intersection
along the end control-frame segment and refits by the drawing's `SPLINETYPE` and `SPLINESEGS` (for example, a cubic spline-fit 3D polyline through `(0, 0, 0)`, `(10, 5, 0)`, `(20, 0, 0)`, `(30, 0, 0)` at `SPLINESEGS 8` extended to `x = 50` gains control vertex `(50, 0, 0)` and 17 spline vertices ending at `(50, 0, 0)`). EXTEND also extends linear, rotated and aligned dimensions (`DIMLINEAR`, `DIMROTATED`, `DIMALIGNED`, including mirrored `-Z` plan dimensions and via `Fence`, `Crossing`, `Edge=Extend` and hover preview, and Shift-select in `TRIM`) by treating the segment between the two extension-line origins (groups 13 and 14) as the extended line, moving the origin nearer the pick along that line to the nearest boundary, updating group 10 when the second origin moves (honouring mirrored `-Z` rotations and oblique extension lines), keeping any custom text position, untying only the moved origin on an associative dimension (writing `Dimension extension disassociated.` while keeping the unmoved origin tied to its object, or `Dimension disassociated.` when the last tie is dropped), and redrawing and re-measuring in one undo step (writing `No edge in that direction.` when a boundary lies only behind the picked end or `Path does not intersect with the bounding edge.` otherwise). When the run-on path misses
every bounding edge, `LINE`, `ARC`, `LWPOLYLINE`, old-style 2D polylines and 3D polylines write `Path does not intersect with
the bounding edge.`, while elliptical arcs, rays, open splines and zero-length end segments write `Object does not intersect an edge.`. EXTEND
also runs a ray's start end back to the nearest boundary behind its base point (a ray from (0, 0) along (1, 0) picked at
(5, 0) or (100, 0) moves to (-10, 0) on a line at x = -10, then (-20, 0) on x = -20, keeping its handle, or says `Object does
not intersect an edge.` when no boundary lies behind its start) and extends an open spline past its picked end as AutoCAD 2021
does (keeping its handle and every old control point, elevating a curved quadratic to cubic, appending or prepending a C2
curvature-decay cubic span and/or straight tangent span — a natural fit spline through (0, 0), (10, 10) and (20, 0) extended to
x = 25 goes from 5 to 8 control points ending at (25, -7.5) with group 70 1288 and fit points cleared, and a degree-3 CV spline
through (0, 0), (5, 10), (15, 10) and (20, 0) over [0, 1] extended to x = 22 goes from 4 to 7 control points ending at
(22, -5.504) with end knot 1.15841 — or writing `Object does not intersect an edge.` when the path misses every boundary or when extending a degree-1 spline with 3 or more control points at its end). EXTEND also extends a `DIMORDINATE` dimension (including via `Fence`, `Crossing`, `Edge=Extend` and hover preview, and Shift-select in `TRIM`) along the chord between its feature point (13) and leader endpoint (14), moving whichever end lies nearer the pick to the nearest boundary edge ahead and redrawing the dimension in one undo step (an X-datum `(10, 0)`–`(10, 10)` picked at `(10, 8)` with a boundary at `y = 20` moves `14` to `(10, 20)` and keeps associativity; a jogged `(10, 0)`–`(15, 10)` picked at `(10, 2)` with `y = -10` moves `13` to `(5, -10)` with measurement `5.0`, disassociating an associative ordinate with `Dimension disassociated.`; a boundary only past the opposite end writes `No edge in that direction.`, and any other miss writes `Path does not intersect with the bounding edge.`). TRIM trims linear dimensions (`DIMLINEAR`, `DIMALIGNED`, and `DIMROTATED`, including mirrored `-Z` plan dimensions) against explicit cutting edges by intersecting them with the origin chord (`13`–`14`), moving the picked side's origin to the cut, updating `DimLinePoint` (`10`, honouring mirrored `-Z` rotations and oblique extension lines), re-measuring and redrawing in one undo step (trimming `(0, 2)`–`(20, 4)` at `y = 10` by `x = 12` on the right moves `14` to `(12, 3.2)` and `10` to `(12, 10)` with value `12.0`; trimming an associative dimension drops only that extension's tie with `Dimension extension disassociated.` — or `Dimension disassociated.` when none remains — restored on `U`; picking between two cutting edges refuses with `Dimensions may not be split`; when no explicit cutting edges are chosen — or when explicit cutting edges miss — Standard mode writes `Does not intersect with the cutting edge.` while Quick mode without explicit cutting edges erases the picked dimension even when a nearby edge crosses it, and explicit `cuTting edges` in Quick mode trims to them rather than erasing; a `Fence` or `Crossing` over a linear dimension writes AutoCAD's `Cannot TRIM this object.` and leaves it unchanged). For objects that cannot be extended, EXTEND uses AutoCAD
2021's wording per kind, without the library's exception words: `Cannot EXTEND this object.` in capitals for a circle, a
construction line, a closed lightweight polyline, a closed ellipse, a closed spline, and non-curve objects (text, MTEXT,
block reference, hatch, point, solid, leader, wipeout, attribute definition, radial/diameter/angular dimension), and `Cannot extend
a closed polyline.` for a closed old-style 2D polyline or a closed 3D polyline. On locked layers, both EXTEND and TRIM report
`1 was on a locked layer.` for a single locked object or `<N> were on a locked layer.` once per `Fence`, `Crossing` or `eRase`
selection batch, matching AutoCAD 2021.
LENGTHEN Percent and Total say `Value must be positive and nonzero.` for 0 or less and ask the value again, as AutoCAD 2021
does, not the first question. LENGTHEN Total Angle requires an angle strictly between 0 and 360 degrees: 0 or less, 360 or more,
and a positive turn when ANGDIR is 1 say `Value must be greater than 0 and less than 360.` and ask `Specify total angle` again.
LENGTHEN Dynamic runs on a line, an arc and an elliptical arc only, as AutoCAD 2021 does (checked in its window): on an open
lightweight polyline of one segment or more, an old-style 2D polyline, a 3D polyline or a spline it says `Cannot LENGTHEN this
object by dynamic point.` and asks "Select an object to change" again, the object as it was. Every other refusal is `Cannot LENGTHEN
this object.` in capitals: a closed polyline (Dynamic and Delta alike), a circle, a whole ellipse, a ray, a construction line, a
multiline, a text, and a spline Delta, Percent or Total would run on (Delta -10, Percent 50 and Total 80 shorten a spline of 179.884 as
AutoCAD does). On a polyline whose last segment has no length (a vertex given twice) Delta says `Cannot lengthen this object: its end
segment has no length.` and asks the next object, the lengthenings before it kept, and EXTEND says `Object does not intersect an edge.`,
as AutoCAD 2021 does.
OFFSET Through a point past an end of an open arc, ellipse, polyline or spline measures to the line tangent at that end, as
AutoCAD 2021 does, not to the end or to the circle: on the arc of radius 10 about (0, 0) from 30 to 100 degrees, Through (12, -6)
gives the arc of radius 7.3923 (12 cos 30 degrees less 6 sin 30 degrees), and on the polyline (0, 0), (10, 0), (10, 10), Through
(12, 14) gives (0, -2), (12, -2), (12, 10). Where the nearest place of the curve is a vertex inside it, or the point stands
beside the curve, the distance is the usual one. A polyline picked on the side nearest one of its corners is offset to the
side the point is on seen from the whole polyline, as AutoCAD 2021 does, not from the segment that leaves the corner: beside
the corner (100, 0) of the triangle (0, 0), (100, 0), (0, 100) the point (105, -20) is outside it and OFFSET 10 of the closed
polyline gives (-10, -10), (124.1421, -10), (-10, 124.1421). A polyline whose end vertex is given twice, as FILLET Polyline leaves one after an arc, is taken by the way of its nearest segment that has a length (the one after the vertex, else the one before), so the copy goes to the side of the point as it does without the repeat; a vertex given twice in the middle is taken the same way. FILLET Polyline and RECTANG Fillet whose radius uses a whole side (5 on a square of
10) keep the two vertices at each seam, one for the end of one arc and one for the start of the next, as AutoCAD 2021 keeps them.
Esc in the middle of MLINE makes nothing: AutoCAD 2021 adds the multiline to the drawing only when the command ends (its
drawing holds no entity while MLINE asks the next point), and the presenter does the same; the console cannot send Esc, so this
is read from that and not seen.

In OFFSET Multiple, `Undo` takes back the last offset and returns to `Select object to offset or [Exit/Undo] <Exit>:`, as
AutoCAD 2021 does. `OFFSET` honours `OFFSETGAPTYPE` (`0` extends polyline corners, `1` fillets them with an arc of the offset
radius, `2` chamfers them at the offset distance; `0`–`2`, kept in app settings and undone by `U`) and preserves per-vertex
start and end widths on lightweight polylines (inserted fillet or chamfer corner vertices inherit the preceding segment's
ending width). `OFFSET` also takes a heavy 2D `POLYLINE` and gives a heavy polyline of the same layer and look, its
per-vertex widths kept along the segments they belong to (a taper from 0 to 5 stays a taper from 0 to 5); `OFFSETGAPTYPE`
applies to lightweight polylines only, a heavy one being offset with extended corners, and a curve-fit or spline-fit heavy
polyline gives a plain polyline through the points it is drawn through. In PEDIT Multiple, `Undo` after `Join` brings the joined polylines back into the editing set so following
options such as `Width` apply to all restored polylines. In STRETCH, only `Crossing` boxes and `CPolygon` rings stretch
vertices (including fit-point and CV `SPLINE` entities, simple/curve-fit/spline-fit heavy 2D `POLYLINE` entities, and
aligned dimension origin and dimension-line points, matching AutoCAD 2021): a `Window` or left-to-right implied box moves
its enclosed objects whole without stretching vertices of other crossed
objects, and an object taken by both a `Crossing` box and a `Window` box keeps how it was first selected (`C` then `W` stretches;
`W` then `C` moves whole, measured in AutoCAD 2021). `CPolygon` selects with the polygon itself rather than its bounding box,
the gathered selection is remembered as `Previous`, and objects on locked layers are reported right after each pick or box's
`N found` line (`2 were on a locked layer.`, or `1 was on a locked layer.` after each of two boxes). In classic `-ARRAY`, the
last chosen array type (`<R>` or `<P>`) is remembered as the default for the next run, and Polar with `Rotate = No` uses the
reference point of the last selected object (center for circle/arc/ellipse, start point or first vertex for line/polyline/spline,
insertion point for text/mtext/block/point) unless `Base` is specified. In `-OVERKILL`, `Optimize polylines = Yes` still merges
consecutive collinear segments within a polyline even when both `Combine partial overlap` and `Combine end-to-end` are `No`,
while suppressing the overlap count line as AutoCAD 2021 does.

In the window MLEDIT shows the Multiline Edit Tools dialog (`-MLEDIT` always prompts on the command line): the twelve
tools as pictures in AutoCAD's rows of four (Closed Cross, Closed Tee, Corner Joint, Cut Single; Open Cross, Open Tee,
Add Vertex, Cut All; Merged Cross, Merged Tee, Delete Vertex, Weld All). A tool clicked closes it and MLEDIT asks that
tool's multilines as the typed option of its letters; Close ends the command. MLSTYLE shows the Multiline Style dialog:
Current multiline style, the Styles, Set Current, New, Modify, Rename (the name edited in the list), Delete, Load (Load
Multiline Styles: a file, acad.mln to start with, and one of its styles) and Save, the Description and a preview of the
style picked, drawn as MLINE draws it. New asks Create New Multiline Style (the name and the style to start with), then
New Multiline Style: Description; Caps (Line, Outer arc and Inner arcs at the start and end, the angles from 10 to
170); Fill color; Display joints; Elements with Offset, Color and Linetype, Add (at most 16) and Delete (one kept).
Select Color..., last in the Fill color and Color lists, shows Select Color with ByLayer and ByBlock; an index colour
outside the list is added to it by its number, and a true colour is kept as its nearest index, all an MLINESTYLE record
holds. Linetype... shows Select Linetype, BYLAYER and BYBLOCK first, with its Load.... Modify shows the same page, all
but the description greyed for STANDARD and a style a multiline is drawn by. Each button acts at once, as AutoCAD's do,
each an edit of MLSTYLE's one undo step; Set Current is taken on OK, so Cancel keeps the styles made but not the style
set current. The refusals are those of the typed questions below, and Load and Save resolve relative `.mln` names
through the same support, drawing and Documents folders. With no window both ask on the command line.

MLSTYLE has no typed form in AutoCAD 2021 (its console opens the Multiline Styles dialog and waits, and has no -MLSTYLE), so
with no window the presenter asks its own: `Current multiline style: STANDARD`, then `Enter an option [?/Current/New/Modify/Rename/Delete/Load/Save] <exit>:`. New asks
`Enter name of new multiline style:` (kept in capitals in the record, the entry as typed) and then `Enter style option
[Description/Elements/Caps/Fill/Joints/Angles/Done] <Done>:`; Elements lists the elements, the greatest offset first, and asks
`[Add/Delete/Change/Done]` with the offset, colour and linetype of each; Caps toggles `StartLine`, `StartOuter`, `StartInner`,
`EndLine`, `EndOuter` and `EndInner`; Fill is `[Off/Color]`, Joints shows a line across each joint, Angles asks the angles of
the start and end (10 to 170). Modify asks the same of a style of the drawing; STANDARD and a style a multiline is drawn by can
have only their description changed, as the dialog allows. Rename, Delete, Load and Save are the dialog's buttons as questions:
Rename asks the style (the current one on Enter) and `Enter new name for WALLS:`, its multilines named anew (STANDARD is `The
STANDARD multiline style cannot be renamed.`); Delete removes a style that is not STANDARD, current or drawn by a multiline;
Load asks `Enter name of multiline style file <acad.mln>:` (looked for as a support file; a name with no folder is looked for in the
support folders and else beside the drawing, in Documents where the drawing has no file yet, and Save writes it there and says the
full path) and `Enter name of style to load or
[?]:`, the question mark listing the file's styles; Save asks the style and the file and writes it as acad.mln is written,
the file's other styles kept and one of the same name written over.

**OLE objects (R3.2 follow-up).**

A drawing's OLE frames ([`DxfOle2Frame`](xref:GeometryHelper.Dxf.DxfOle2Frame)) are drawn and edited. A frame that holds a bitmap, a
pasted picture or one INSERTOBJ made, shows its picture on the frame as a `DisplayImage2` that carries the bytes of the .bmp
instead of a file name; two drawings holding the same picture decode it once. The frame is drawn over it as OLEFRAME says: 0 no
frame, 1 frames shown and plotted, 2, the default, frames shown and left off a plot (the same `IsNotPlotted` as XCLIPFRAME 2); at 0 a
point on the picture picks it, and its grips are not shown, as AutoCAD 2021 says the frame must be displayed for them to be. A
frame whose picture is a metafile is drawn as AutoCAD 2021 draws a sheet of Excel: as the raster of the presentation the
application left in the object (`\2OlePres000`, which `DxfOle2Frame.GetPresentationData` gives; Excel leaves a metafile of the standard
form, 16 193 by 503 hundredths of a millimetre, 161.9 by 5.0 mm, for a row of cells), and a static metafile or enhanced metafile the
same. On Windows the metafile is played through GDI (gdi32, no further package), when the picture is first drawn and not when the drawing is opened, into a bitmap over white, at the size it is
shown at: the pixels its longer side is drawn across on the screen (or, in a plot, in the output, a PDF's at 288 dots an inch),
rounded up to a power of two of 64 to 2 048, and never beyond 150 dots an inch (that row, shown 300 pixels across, is 512 by 16
pixels, and at most 956 by 30), the text in the fonts the system picks, Korean included. Zooming in plays it again, larger, once
the view needs more than one and a half times what the picture holds (the picture held is drawn until the new one is ready);
zooming out keeps the larger one. A drawing of 613 Excel sheets shown whole adds about 35 MB of bitmaps, where playing each at
150 dots an inch added 2 GB; the bitmap is laid on the frame as a bitmap's picture is, equal pictures sharing one decoded image, and the plot, the PDF
and the raster writers draw the frame's picture too. A plot (and the plot preview) plays its own bitmap at exactly the size its output
needs, 256 pixels where the frame is 200 across, apart from the one the canvas holds: it neither enlarges that one nor takes its size
from it, so a plot gives the same pixels however far the canvas was zoomed before. An object the presenter cannot draw (one with no presentation, a frame whose compound
file is damaged, a metafile GDI refuses, any platform but Windows) is drawn as its frame alone with its kind
(`Microsoft Excel Worksheet`, `OLE Package`) written in its corner, a tenth of its shorter side high, as the name of an image not found
is, the reason said in the log at Debug. OLEHIDE leaves frames out of the display and of every plot: 1 those of model space, 2 those of paper space, 3 all. A plot at
the plot quality Monochrome (group 73 of 0, the Plot quality row) draws the picture in black and white, by its luminance, and the
other qualities in its colours. OLEFRAME, OLEHIDE and OLEQUALITY are the document's, set by SETVAR or typed alone
(`Enter new value for OLEFRAME <2>:`, `Requires an integer between 0 and 2.`) and kept while it is open: AutoCAD keeps OLEFRAME in the
drawing and the other two in the registry, but a DXF has no place for them, and each change is a lightweight undo step, undone by U as in AutoCAD 2021.

A frame has four corner grips, from the lower left to the upper left, upper right and lower right, as AutoCAD 2021's
`GetGripPoints` gives them (a frame 40 by 20 with its lower left corner at (10, 20) has (10, 20), (10, 40), (50, 40) and (50, 20)).
Dragging one scales the frame about the corner across from it, as AutoCAD 2021's `MoveGripPointsAt` does (the corner (50, 40) of that
frame dragged to (60, 45) makes it 50 by 25; dragged to (50, 50) it is 40 by 30 with Lock aspect off and 60 by 30 with it on,
both sides by the larger factor, 1.5): each side by the point's distance from the kept corner over the grip's, the
frame kept on its side of that corner however far the point goes, never turned over. MOVE, COPY, SCALE and ARRAY move a frame as the
library does. ROTATE keeps it upright, as AutoCAD 2021's GUI does (its ROTATE of 30 degrees "only moves the picture"): the frame's
centre goes round the base point, the frame as large as it was and along x and y, its rotation still 0; MIRROR about a line along x or y
makes the box of the mirrored corners, the picture not turned over, and about any other line moves the frame's centre to its
mirror image in the same way, which accoreconsole 2021 could not show (it leaves a mirrored frame as it is). The Properties palette
has a group OLE: Position X and Y (the lower left corner), Width and Height, Scale width and Scale height in percent of the
size at 100 percent, Lock aspect, Type (Static, Embedded or Linked, read only), Plot quality (Monochrome, Low graphics or High
graphics) and Source application (read only); Width and Height size the frame from its upper left corner and the other side follows
while Lock aspect is on, Scale width and Scale height take the percent with or without its sign.

INSERTOBJ (`IO`) shows AutoCAD's Insert Object dialog: Create New, whose Object Type list says that no object type can be made
here (OK off), and Create from File, picked at first, with the File box, Browse... (the window's Open dialog titled Insert
Object, of the one type `Picture (*.bmp;*.png)`) and Link and Display As Icon greyed; with FILEDIA 0 it asks `Enter name of
picture file to insert:`. The picture
becomes a static OLE object (`new DxfOle2Frame(bytes)`: 96 dots an inch where it gives none, so that 40 by 30 pixels are 10.5820 by
7.9365 millimetres) with its upper left corner at the upper left of the view, as AutoCAD places an object inserted, in the space
worked in and on the current layer, its plot quality that of OLEQUALITY where that is 0, 1 or 2, and one undo step. A name that is
not a file is answered `Can't find file.`; one that is no .bmp or .png is refused, `.JPG files cannot be inserted by the presenter,
which takes a bitmap or a PNG picture: nothing was inserted.`, and one that is no picture, `The file is no picture an OLE object
can be made of:` and why. Objects of Create New, Link, Display as Icon and the documents of other applications need the
application's own server and are not made, and AutoCAD makes an object of Paint of a bitmap where this makes a static one. PASTECLIP of a picture
on the Windows clipboard (a bitmap another application copied, read as a PNG) makes the same frame where the clipboard holds no
objects and no text, as AutoCAD pastes words as an MTEXT before a picture; PASTESPEC offers it as Image (PNG), and PASTEBLOCK and
PASTEORIG refuse it.

Objects copied in AutoCAD (Ctrl+C, COPYCLIP, or Ctrl+Shift+C, COPYBASE) are pasted here by PASTECLIP (Ctrl+V), PASTEBLOCK (Ctrl+Shift+V)
and PASTEORIG, as AutoCAD pastes them between two of its own windows. AutoCAD puts no objects on the Windows clipboard: it writes
them with WBLOCK to a temporary drawing (`A$C1B2C3D4E.DWG` in the temp folder) and puts a record that names the file under a format
called `AutoCAD.r` and a number (`AutoCAD.r22` from AutoCAD 2021; any number is accepted, and the newest `AutoCAD.r` format on the
clipboard is read). The window reads the record (the file's name, the drawing copied from, and the base point: the point picked
after Ctrl+Shift+C, and after Ctrl+C a point AutoCAD chooses itself, which need not be a corner of the objects) and the drawing:
PASTECLIP asks `Specify insertion point` and puts the objects there, each keeping its offset from that base point as AutoCAD
pastes them (a line from (100, 200) to (300, 200) copied with Ctrl+Shift+C by the base point (100, 200) and pasted at
(1000, 500) runs from (1000, 500) to (1200, 500)); PASTEBLOCK makes one
block named `A$C` and eight hexadecimal digits and inserts it there; PASTEORIG puts the objects where they were in AutoCAD. Layers,
linetypes, text and dimension styles and blocks come along, those of the drawing keeping their own where the name exists, and the
objects are scaled by the temporary drawing's INSUNITS as objects copied here are. Where the clipboard holds objects copied here
too, they are pasted, not AutoCAD's. Where AutoCAD's temporary drawing has gone or cannot be read, or the record is not one
this reads, the command line says so (`The drawing AutoCAD copied the objects to, ..., is gone: copy the objects in AutoCAD
again.`) and PASTECLIP then pastes the words the clipboard holds beside them as an MTEXT, or else its picture as an OLE object
(as it would with no AutoCAD objects), while PASTEBLOCK and PASTEORIG paste nothing. Paste Special lists the picture as Image
(PNG) too. Only this way is done: what is copied here is not put on the clipboard in AutoCAD's format.

OLEOPEN and OLERESET are the Open and Reset of the OLE menu of the Edit menu (the right-click menu of an object that is an OLE
frame, after Group: Open, Reset, and Text Size... and Convert... grey, as they are not built). They ask `Select OLE objects:`, taking the
OLE frames among the objects selected before, and act on them as the menu items do (accoreconsole 2021 has no command of either name,
so the words below are the presenter's). OLEOPEN opens the first of the frames, by handle, in its application, as a hyperlink to a file
is opened by the program of the system: an object embedded of Office has its document written to
`OpenCAD2D\ole\<handle>-<hash>-<document>.xlsx` in the temporary folder, named by the frame's handle where that is 1 to 16
hexadecimal digits (a handle is text of the file, and a hash of it stands in for one that is not) a hash of the document and 8 digits of the drawing that opens it (so that two drawings holding the same object, or two instances of the app, never share one file), so that the same
document of a drawing is the same file and is left as it is where it is there already, the application holding it open, and written with no mark of the web
on it (whether AutoCAD marks its copy was not measured) (`.xlsx`, `.xlsm`, `.xlsb`, `.docx`, `.docm`, `.pptx`, `.pptm`, or `.xls`, `.doc`,
`.ppt` for the older Office; `DxfOle2Frame.GetEmbeddedDocument`) and that file is opened, `Opening C:\Users\me\AppData\Local\Temp\OpenCAD2D\ole\2F-5b1c09aa-9e41c7d0.xlsx.
What is saved there is put back into the drawing, its picture as it was.`, or `The file ... could not be opened.` where the system could not; the window answers
the request OPENDOCUMENT through the function that opens a hyperlink's file. A link opens the file it names (`The linked file C:\a.xlsx was not found.` where
it is not there) when that is a document: Office's types, `.csv`, `.txt`, `.rtf`, `.pdf`, `.dwg`, `.dxf` or a picture (`.png`, `.jpg`, `.jpeg`, `.bmp`, `.gif`, `.tif`,
`.tiff`); a link to a program or any other type is not run from a drawing, and the command says its path (`The linked file ... is not opened: only documents are, and a
program is not run from a drawing.`); with no window to open it the command says the path, `The document of the OLE object 2F is written to ...`. A static
picture answers `A static picture has no application to open it.`, and an object that is no document of Excel, Word or PowerPoint
(a file packed, `OLE Package`) `The document of the OLE Package object cannot be taken out: it is not a document of Excel, Word or PowerPoint.`;
with no OLE frame selected, `No OLE object was selected.`
Where the window opened the file of an object embedded, the file is followed (every half second): when the application saves it (Excel saves through a
temporary file and a rename; the file counts as saved when its time and size stand still over two polls and it can be read, so a file the
application still holds locked waits) and its bytes are not those the object holds, they are put into the object on the window's thread: for an object
of Office 2007 or later the stream `Package` of the frame's compound file is replaced and every other stream kept (`DxfOle2Frame.SetEmbeddedDocument`), the frame, its
corners and its picture otherwise as they were, in one undo step named OLEOPEN that marks the drawing modified, `The OLE object 2F was updated from
2F-5b1c09aa-9e41c7d0.xlsx.` on the command line; a file that is no workbook (`not a zip`) is refused with the reason, `The OLE object 2F was not updated from ...`, and the
frame left as it was. While a command is running (at a prompt or in a dialog of its own), the drawing is being saved or a sheet set is being published, or the frame is erased, the change waits, and is put in a second after the command, the save or the publish ends, or when the erase is undone; a save of the same bytes the frame holds is no step, so that after an undo of the update the next save is put in again. The picture the frame draws is the presentation the object kept
(`\2OlePres000`), which is not redrawn: the drawing shows the old sheet until the object is updated by AutoCAD's OLE server (the picture is not rebuilt here, as that needs the
application; what AutoCAD does with a stale picture was not measured). An erased frame is still followed (U brings it back); the drawing closed ends the following and deletes the file (left where
the application holds it open). A link is not followed: its file is the application's own. With no window to open the file, nothing is followed.
OLERESET puts each frame back to its size at 100 percent, the width and height the drawing keeps beside it from when it was pasted (Scale
width and Scale height of 100 in Properties), its upper left corner kept, in one undo step, both sizes set or neither, and counts them: `2 OLE objects reset.`
OLESCALE, OLELINKS, OLECONVERT and COPYLINK are not built.

**WMFIN.** WMFIN brings a Windows Metafile in as a block, as AutoCAD 2021's console runs it (probed through standard input; its
IMPORT takes no .wmf, answering `Can't find file.` to one that is there, so IMPORT here still refuses one). The window's Open dialog,
titled Import WMF, of the one type `Metafile (*.wmf)` gives the file; with FILEDIA 0, or with no window, it asks `Enter name of WMF
file to import (no extension):`, a name without .wmf taken with it and one without a folder looked for beside the drawing. A name that
is no file is answered `Cannot find the specified metafile`, one that is no metafile `The file is no Windows Metafile:` and why
(AutoCAD says nothing), and a metafile that draws nothing is not imported. The file is read by the presenter's own reader, the
placeable header (or none) and these records: SetWindowOrg and SetWindowExt, MoveTo and LineTo, Polyline, Polygon, PolyPolygon,
Rectangle, RoundRect, Ellipse, Arc, Pie and Chord, CreatePenIndirect, CreateBrushIndirect and CreateFontIndirect with SelectObject
and DeleteObject, TextOut and ExtTextOut, SetTextColor and SetTextAlign, SaveDC and RestoreDC, and IntersectClipRect; bitmaps,
regions (SelectClipRegion, OffsetClipRgn and ExcludeClipRect change nothing in AutoCAD's console, so they change nothing here),
hatch and pattern brushes, the mapping mode and the viewport are read past.

The picture becomes block WMF0 (WMF1 for the next, and so on) of the unit inches, and an INSERT of it as INSERT places one: `Units:
Unitless   Conversion:   25.4000` (the factor from inches to the drawing's INSUNITS: 25.4 for millimetres, 1 for inches or for none,
0.0254 for metres, 2.54 for centimetres), then the insertion point with `Basepoint/Scale/X/Y/Z/Rotate/Explode/REpeat` (Explode and
REpeat each ask `[Yes/No] <Yes>` and ask the point again; REpeat places the block again until Esc), the scale and the rotation.
The block is laid out as AutoCAD lays it: its top left at the origin of the block and y down, fitted into half the view (half its
width and half its height in the units of the view, whatever the unit of the drawing; 8.82739 by 5 where there is no view) with its aspect
kept, a logical point (x, y) of the file at (x f, -y f) where f is the smaller of the half view's width over the window's width and its
height over its height, the window's origin not taken (a window of 1 000 by 1 000 and a line from (100, 100) to (900, 900) in a view
10 high are the points (0.5, -0.5) and (4.5, -4.5), the INSERT scaled 25.4, which AutoCAD gives in a console of millimetres), and the
window 1 by 1 where the file sets none. A window of a width or height below nought (a y-up metafile gives its height below nought)
is laid out as AutoCAD lays it, case by case: a width below nought turns x over and fits by the height alone (a window of -1 000
by 1 000 puts (100, 100) at (-0.5, -0.5)); a height below nought turns y over (the point at (0.883, 0.883) in a window of 1 000 by
-1 000) and fits by the width alone; both below nought fits by the larger of the two, draws upright, and gives the pens no width.
Each MoveTo and LineTo is a polyline of two vertices, a Polyline record one open polyline, a Rectangle, Polygon, PolyPolygon, RoundRect, Pie
and Chord a closed one, an Ellipse an open one of 101 points that ends where it starts, an Arc an open one of a hundred
pieces to the turn; all are 2D polylines of the width of the pen times f (nought for a null pen, which draws no line) in the
colour index AutoCAD gives it (below), 7 for black and white; the closed shapes take the colour of the brush, the pen's where the brush
is hollow, and an Ellipse the pen's. A MoveTo and LineTo is cut by the clip IntersectClipRect sets (a clip is the intersection of the
rectangles given, kept and given back by SaveDC and RestoreDC): a line is cut where it crosses the clip, one that runs across the
clip along one axis and outside it along the other is cut across the first alone (a horizontal line above the clip, from x 0 to 1 000
with the clip from 200 to 600, is cut to 200 to 600 and stays where it was), a line that misses the clip altogether is left whole, and
one that runs along an axis and misses it is dropped; a Polyline, Polygon or Rectangle is never cut. SaveDC and RestoreDC (a number
below nought that many saves back, above it that save) give back the pen, brush, font, text colour, alignment and clip.
A text is a TEXT of the style `WMF-` and the face and a number (`WMF-Arial0`, then `WMF-Arial1` for another look of Arial in the
file; `WMF-Courier New0`), the style's font the face with its bold and italic file, its character set and its pitch and family;
the looks are told apart by the face (the case of its name does not matter), bold (a weight of 700; 600 is regular), italic,
character set and pitch and family, and not by underline or strike-out. The bytes of the text are read as Windows-1252, whatever
the character set of the font (AutoCAD 2021 does so: the bytes CF F0 E8 E2 E5 F2 of a Russian font are Ïðèâåò, and 80 is the euro
sign). The ascent of the font's cell, its Windows ascent times the em rounded to a unit of the file (362 for Arial of 400, 333 for
Courier New, 400 for Tahoma; 72 for Arial of 80), is how far the baseline lies below the reference point, which is the top left of
the cell, and the text's height is 0.8 of it (80 units high at f 0.005 is 0.288, Arial's 72 of 80 being 0.9 of the em). A text turned a
quarter reaches 0.0175 of the em further, and one turned to any other angle by a measure of its face that AutoCAD gave
(0.1525 of the em for Arial, 0.205 for Courier New, 0.05 for Tahoma; 0.1 for a face not measured), which is why the height of a text
at 45 degrees is about 0.85 of the em for Arial (0.84 of an em of 80) and not 0.72. A text aligned to the bottom of the cell lies the descent times the em times
1.26 (the ascent over the height of the capitals, Arial's 0.905 over 0.716) above the point; one aligned to the baseline lies on it.
A text aligned to the centre or the right is not justified (AutoCAD 2021 leaves it left justified): it starts half the width of
its text, or all of it, back from the point, the width being the advances of its letters in the font times the same 1.26, which is
1152 for "Hello" in Arial of 400, 1749 in Courier New, 1211 in Tahoma. A font whose file is not found is taken as Arial.
WMFBKGND and WMFFOREGND are variables of 0 or 1 that AutoCAD keeps and its console ignores, so they are only kept here too. WMFOPTS
(Wire Frame, Wide Lines) is a dialog of the full AutoCAD with no command in its console, and is not built.
The colour index is not the nearest of the colours the indexes show on the screen: WMFIN takes the nearest, by distance in red,
green and blue (the lowest index of the nearest), of a palette of its own, found by probing 72 000 colours through the console
(99.7 per cent of them agree): the first seven indexes, the 24 hues of 15 degrees in ten indexes each (full, then half washed out,
then the four lower levels of each: 166, 128, 76 and 38 of 255 for the full and 166, 127, 77 and 38 for the washed out, so that 12
is (166, 0, 0), where the screen has (204, 0, 0)), and the greys 250 to 255 at 84, 118, 152, 187, 221 and 255, black being 7 as
white is. Dark green (0, 160, 0) is 92 and (128, 128, 128) is 251, which the nearest colour of the screen's palette gave 94 and 8.

**Shapes and hatching (batch 3 of acad.pgp).**

The prompts of these were read from AutoCAD 2021 (its resources and accoreconsole probes). SOLID asks `Specify first
point:`, `Specify second point:`, `Specify third point:` and `Specify fourth point or <exit>:`, and keeps the corners in the
order they are picked, so that the area runs 1, 2, 4, 3 round; Enter at the fourth makes a triangle of the third corner
twice. It goes on with `Specify third point:`, the third and fourth corners of the last solid the first and second of the
next (after a triangle, the third corner twice), until Enter; the whole command is one undo step. A strip of (0, 0), (10, 0),
(0, 10), (10, 10), (0, 20), (10, 20) is two solids, the second from (0, 10) and (10, 10).

-BOUNDARY asks `Specify internal point or [Advanced options]:` and keeps the area round each point until Enter, which makes
them all with its islands as closed polylines, one `BOUNDARY created 2 polylines`; Esc makes none, and a point in an area already
picked says `This area has already been specified.` and adds nothing (AutoCAD's console stops -BOUNDARY with no word, so this follows
its documented behaviour; BOUNDARY with its dialog still makes each area at its point). Advanced options asks `Enter an option [Boundary set/Island detection/Object type]:` until
Enter: Boundary set asks `Specify candidate set for boundary [New/Everything] <Everything>:` (as `-HATCH` does), Island detection reads and writes `HPISLANDDETECTIONMODE` (refusing invalid input with `Yes or No, please.`; off makes the outer loop alone), Object type reads and writes `HPBOUND` (`1` Polyline, `0` Region), and BOUNDARY takes the same settings for the rest of the session.
BOUNDARY (`BO`) shows the window's Boundary Creation dialog first, as AutoCAD 2021's: Pick Points, Island detection, Boundary
retention (Retain boundaries, always on, and the object type, Polyline or Region) and the boundary set: Current viewport,
every object shown, or Existing set. New closes the dialog, asks `Select objects:` and shows it again with Existing set
chosen, the areas then found among those objects alone (a point inside a square of 60 within one of 100, the outer square
alone picked, makes the 100 by 100 polyline). Pick Points keeps the settings, shared with -BOUNDARY, and asks `Pick internal
point:` until Enter; Cancel ends the command with nothing kept. The request is a public
[`CadBoundaryRequest`](xref:OpenCAD2D.CadBoundaryRequest); with no window BOUNDARY asks the points at once.
An area with an ellipse or a spline in it, as a side of the area or as an island, makes no polyline either: `Spline or
ellipse detected. Cannot create boundary.`, as AutoCAD refuses it (HATCH takes such an area). An ellipse or spline elsewhere
in the drawing does not stop it. With the object type Region (`HPBOUND` 0), -BOUNDARY and BOUNDARY make a region of each loop instead
(`BOUNDARY created 2 regions`), an island a region of its own and not a hole in the outer one; whole ellipses and elliptic-arc loops make regions, while a
spline still refuses (ACIS spline surfaces are not written).

REGION asks `Select objects:` and makes a region of every closed loop the objects make: a circle, a whole ellipse and a closed
polyline (lightweight or heavy 2D, including curve-fitted and spline-fitted) each alone, and coplanar lines, arcs, elliptical arcs and open polylines (including curve-fitted and spline-fitted heavy 2D `POLYLINE`) that close simple planar faces after pruning degree-1 dangling tails (four LINEs round a
rectangle are one loop; a square with a corner dangling tail makes one region and keeps the tail; seven LINEs forming two adjacent 10 by 10 squares make three regions of areas 100, 100 and 200; eight LINEs forming two corner-sharing squares make two). When every open edge in the selection is a line on one 3D line, it writes `All open edges cannot be colinear.` before the loop count; when open edges are not coplanar, it writes `Open objects must be coplanar.` (omitting `N loop(s) extracted.`) while still building regions from any closed objects selected alongside them. Self-intersecting or degenerate loops are rejected with `N loop(s) rejected.` and AutoCAD 2021's reason lines (`Self intersections`, `Vertex with degree greater than two`, or `Unable to cover wire`) without deleting their source curves. It says `5 loops extracted.` and `5 Regions created.` as AutoCAD 2021 does of eight objects (a
rectangle, two circles, four lines and a polyline of bulges), erases the source curves of created regions when `DELOBJ` is non-zero (default `3`; `DELOBJ = 0` retains them), and makes the regions as one undo step on the current layer (selecting nothing exits quietly); a
circle inside a rectangle is a region of its own, not a hole (SUBTRACT makes one). A closed spline makes none (the spline is said). The data is written for the
drawing's version, SAT text up to R2010 and SAB in the data store of the file from R2013
([regions](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/entities.md#regions)); a region is drawn by the curves of its loops, listed by LIST (`Area:`, `Perimeter:`
and the bounding box, as AutoCAD lists one), measured by AREA and MEASUREGEOM (`Area = 1121.4602, Trimmed area = 0.0000 , Perimeter = 171.4159`; `AREA Object` writes `Selected object does not have an area` and keeps asking `Select objects:` on lines, arcs, rays or xlines, and Add/Subtract mode prints `Total area = ...` again on Enter after measuring at least one area),
named Region with its area and perimeter in Properties, and exploded by EXPLODE into its curves as AutoCAD explodes it.
A region is moved, rotated, scaled and mirrored by MOVE, ROTATE, SCALE and MIRROR, copied by COPY (and by pasting) and stretched
as AutoCAD does: its ACIS data is written anew for the body it becomes, the loops in their order, a mirror running them
back, a copy with a record and a GUID of its own (a box 40 by 30 moved by (100, 50) has its first side from (100, 50), and
mirrored across x = 50 it keeps its normal (0, 0, 1)). STRETCH holds the start of each curve of a loop (the centre of a whole
circle) as its stretch points, and one inside the window moves the whole region, as AutoCAD's does; a region shows no grips
(AutoCAD 2021's GetGripPoints gives it none). A DWG of R2004, R2010, R2013 or R2018 keeps it (the DWG
writer writes no R2000 or R2007 yet), and saved as another version of DXF (`SAVEAS`, `DXFOUT`) a region is written for that
version, SAT text up to R2010 and the data store from R2013.

UNION (`UNI`) asks `Select objects:` and makes of the regions chosen what any of them covers: the first, in the order selected,
is a REGION still and takes the shape, the others are erased, and the result keeps the first's handle, layer,
linetype and lineweight but is ByLayer in colour, as AutoCAD 2021 leaves it (a box of colour 1 united with a circle of colour
2 is ByLayer). A box 40 by 30 and a circle of radius 10 on its right edge give one region of area 1 357.08 whose circle is
still an arc; two far apart give one region of two faces, which EXPLODE breaks into a region each. Objects that are not regions
are passed over, and of regions in several planes those of the plane most of them share are combined and the others left as they are; fewer than two say `At least 2 solids, surfaces, or coplanar regions
must be selected.`, and nothing chosen ends it with no word. SUBTRACT (`SU`) writes `Select solids, surfaces, and regions to
subtract from ..`, asks `Select objects:`, writes `Select solids, surfaces, and regions to subtract ..` and asks again: the second
choice is taken from the union of the first, excluding any region already chosen in the first set (the box less the circle of radius 10 on its edge has area 1 042.92, less a circle
of radius 5 inside it, a face with a hole of 1 121.46); a choice that holds no remaining region says `No solids, surfaces, or regions
selected.`, and fewer than two coplanar in all `At least two solids, surfaces, or coplanar regions must be selected.` INTERSECT
(`IN`) keeps what every region chosen covers (two circles of radius 10 ten apart, a lens of 122.84). Where nothing is left
the three say `Null region created - deleted` and erase them all. Each is one undo step, and the answer keeps arcs and ellipses
as such, its area, perimeter and the number of regions the same as AutoCAD's solid modeler gives for the shapes probed
([regions](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/entities.md#regions)).

-HATCH writes `Current hatch pattern:  ANSI31` and asks `Specify internal point or [Properties/Select objects/draW
boundary/remove Boundaries/Advanced/DRaw order/Origin/ANnotative/hatch COlor/LAyer/Transparency]:` until Enter, then makes
the hatch as one undo step. A point in an area already specified says `This area has already been specified.`; Undo takes the
last pick back; Select objects takes closed objects and asks again. Properties types the pattern as HATCHEDIT does and goes
back to the prompt; for a gradient it asks `Enter a gradient name or [?/Single color/Two color] <GR_LINEAR>:`, `Specify an
angle for the gradient <0>:` and `Center the gradient [Yes/No] <Yes>:` (Yes writes shift `0.0`, No writes `1.0`). Two color asks `New gradient color
[Truecolor/COlorbook] <5 (blue)>:` and `New gradient second color:[Truecolor/COlorbook] <2 (yellow)>:`, each a name, an
index, red, green and blue as `255,128,0`, or Truecolor and `Red,Green,Blue:`; a colour that is none is said so, `A color
number or standard color name is required.`, and asked again. Single color asks the first and then `Specify a shade or tint
value (0-1) <1.0000>:`, and goes back to the prompt with the name and angle as they were, as AutoCAD does. The gradient is
written as AutoCAD writes one of one colour: the colour at 0, its shade or tint at 1, group 452 of 1 and the value in group
462. The end is the colour's hue and saturation at the lightness the value says (red at 0.25 ends in 128, 0, 0; at 1 in white;
(255, 200, 200) at 0.5 in a full red), the way AutoCAD 2021 worked out the ends of 45 pairs of colour and tint it was probed
with; a value outside 0 to 1 is the nearer end.

-HATCH stores what it is given as AutoCAD 2021 does. Select objects takes closed objects, chains separate open curves (lines, arcs, open polylines, elliptic arcs and splines) whose endpoints meet into closed loops, accepts standalone open polylines as `NotClosed` loops, and detects `TEXT`, `MTEXT` (as padded `Textbox` / `TextIsland` islands) and `INSERT` block geometry in both Pick internal point and Select objects. An object whose heights are within the point tolerance of the floor (0.001 mm by default) is a boundary object as one at height nought is, in a block as in the space: a block of four lines at a height of 2E-15, as a drawing moved and turned leaves a height of nought, closes its square, and so does a block of lines 5 up: as AutoCAD 2021 does, an object at any height (a line, circle, arc, ellipse, spline, polyline or old-style polyline whose plane is that of the drawing, in a block or in the space, an INSERT at any height too) is projected onto the plane and closes an area as one at height nought, the four sides of a square each at a height of its own included; a spline whose control points (or fit points) are on no plane or on one straight line is projected too, the plan of its curve in space, weights kept (one on a plane that is not the plane of the drawing is left out, as AutoCAD 2021 leaves it out) (the cubic of the control points (20, -20, 0), (40, 40, 30), (80, 70, -30) and (70, 130, 0) across a square of 100 crosses its bottom at x = 27.76 and its top at x = 70.93 and splits it as the same spline on the floor does, in the space, in a block and in a turned and stretched INSERT, closed or open), and a spline of fit points is the cubic AutoCAD fits through them in space (through those four points it crosses at x = 23.84 and x = 78.69); a line that climbs more than 1.42E-3 of its run and more than the point tolerance in itself (1.40 over 1000 is taken, 1.425 is not, measured in AutoCAD 2021) is not a boundary object, in a block as in the space: a block that holds one, or a circle, an ellipse or a polyline off the plane of the drawing, still closes what its other entities close, in a block, in a block in a block and in an array (MINSERT), as in AutoCAD 2021, which leaves out that object only. The hatch and the boundary kept (a polyline of the kind PLINETYPE asks, or a region) are made in the plane of the UCS, as AutoCAD 2021 makes them (probed in accoreconsole, whatever the height of the objects that close the area): at the Z of the UCS origin plus `ELEVATION` (`PELEVATION` in paper space), so that under a UCS whose origin is (0, 0, 5) a square of lines at 0 or at 5 gives a hatch (group 10 `0 0 5`) and an LWPOLYLINE at elevation 5, with the `ELEVATION 3` of the world UCS giving 3 and the two together 8; in the world UCS with `ELEVATION` 0 the square at 5 still gives 0. Pick internal point, Select objects, draW boundary, `HPSEPARATE` and a boundary kept as a region (the region lies in that plane, its exploded lines at Z 5) all do so, and an associative hatch keeps its height when its objects move, whatever the UCS is then and whatever its loops are made of (lines, arcs, polylines, circles, ellipses, splines); a loop is built on the floor and moves up with the plane of the hatch, so HATCHSETBOUNDARY and `-HATCHEDIT` Add put an ellipse onto a hatch at any height as well. A draW boundary polyline stands at the height of its first point, an object snapped at 7 giving 7, with the hatch in the plane of the UCS. A UCS turned out of the plane of the drawing cannot be made current here. A closed object selected is a loop of edges: a rectangle `0,0 10,10` is
four line edges, (0 0)-(10 0), (10 0)-(10 10), (10 10)-(0 10), (0 10)-(0 0), in the polyline's own order from its first
vertex and the way it runs, a bulged side an arc edge (`72 2`, with its centre, radius and start and end angles, `73` 0 for
one that runs clockwise), a circle one arc edge from 0 round; a loop found round a point keeps its polyline for straight/arc shapes and exact analytic ellipse and spline edges whenever an ellipse or spline bounds it. The outer loop
of each area is flagged 1, a loop inside it 16 and one inside that 0, so three squares 30, 20 and 10 wide one in another
are 92 1, 16 and 0 (a loop made round a point is flagged as a polyline too, 3, 18 and 2, without the derived bit that
would make AutoCAD 2021 want the pixel size of group 47). Every loop is stored whatever the island style is; the style,
group 75, says which areas are filled (the display and the plot fill the loops it names: Normal every loop, an island within an
island left empty; Outer the outermost loop less the islands just inside it, whatever lies deeper left out; Ignore the outermost
loop alone, a square of 100 with an island of 60 and, inside that, one of 20 filled whole), and is the value of HPISLANDDETECTION (0 Normal, 1 Outer, 2 Ignore; 1 at the start,
as AutoCAD's, so `Enter hatching style [Ignore/Outer/Normal] <Outer>:`). The seed points, `98`, are the point picked once
for each loop found round it, and one point at the origin for objects selected. The loops of objects selected are listed in the order the objects were selected, the nesting alone flagging them (a rectangle
inside a rectangle selected first has its loop first, flagged 16, then the outer, flagged 1), and `ALL` gives the newest
object first, as AutoCAD 2021 does (console, probes pg and pi). For AutoLISP the points of a hatch's
edges and seeds are three-dimensional, `(72 . 1) (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)`, as AutoCAD gives them. After SOLID
the pattern prompt offers `<Solid>`, choosing `_S` writes `_SOLID` (while `S`/`SOLID` writes `SOLID`), choosing `_U` writes `_U` (while `U`/`_USER` writes `_USER`), and gradients write `SOLID` (Normal), `SOLID,_O` (Outer) or `SOLID,_I` (Ignore) while leaving `Current hatch pattern:` on the non-gradient pattern.

A block reference selected gives a loop for each of its objects, as AutoCAD 2021: a closed one a loop of its own, and an
open one (a line, an arc, an open polyline) a loop flagged not closed (group 92 = 33, 48 inside a closed one), lines that
meet ends not being joined into one. Point picking still follows what closes an area. SOLID and a gradient keep the open
loops beside a closed one and fill the closed ones alone; where nothing is closed they say `Unable to fill the boundary with
solid.` A drawing that holds a colour hatch of open loops alone draws and plots nothing for it. A pattern takes open loops alone, but one line or one arc by itself says `Unable to hatch the boundary.` A hatch
with an open loop has no area. `recreate Boundary` and HATCHGENERATEBOUNDARY make an open polyline of each open loop.
HATCHSETBOUNDARY joins the lines of a block that meet ends, as before.

A line inside a closed shape does not cut the pattern, unless lines close an island there. AutoCAD 2021 leaves the middle
crossing out where a pattern line crosses the loops an odd number of times, so its lines near such an open loop can differ
from ours. A hatch of a block reference whose block is defined again reads its loops anew when the reference is next moved or
changed.

The Hatch dialog of HATCH's seTtings and of HATCHEDIT has the same settings in a third column: Gradient colours (One color
with a Shade to Tint slider, the second swatch hidden, or Two color), Hatch color, Background, Layer and Transparency (Use
Current, ByLayer, ByBlock or a value from 0 to 90, 95 refused `Requires an integer between 0 and 90.`), Hatch origin (Use
current origin, the Origin X, Y greyed; Specified origin with Origin X, Y, or Default to boundary extents and its corner;
Store as default origin; Click to set new origin, by HATCH and by HATCHEDIT, closes the dialog, asks `Specify origin point:` and shows the
dialog again with the point as Origin X, Y and Specified origin on, Esc showing it as it was) and Gap tolerance (0 to 5000,
`Value must be between 0 and 5000.`). A specified origin not stored
as default lays the hatches of this HATCH alone, the current origin given back when it ends; a corner of the extents is kept
either way, as -HATCH keeps it. In the dialog's preview swatch, a custom pattern whose file cannot be read or holds no matching definition is shown as an empty preview frame (pattern name `UNAVAILABLE`) rather than falling back to a solid fill.

HATCHSETORIGIN (Set Origin of a hatch's right-click menu) asks `Select hatch objects:` (hatches selected before it are
taken, anything else picked is left out, and a hatch on a locked layer is passed over with `1 was on a locked layer.`), then
`Select new hatch origin:`, and lays the pattern of every hatch from the point, one undo step, nothing said. A hatch keeps
no origin of its own: it is in the base points of its pattern lines, so the command moves each line's base point by what
the origin moves, found from the pattern the presenter holds (ANSI32 at 30 degrees and scale 2 set to (10, 5) and then to
(20, 20) has its first line based at (20, 20), not at (30, 25)). A pattern of a file of its own name on the support path
(ZIGLINE in ZIGLINE.pat) is read from that file, so a hatch of it laid from (10, 5) and set to (0, 0) has its lines moved by (-10, -5);
a pattern that neither the presenter nor such a file has is reported at (0, 0) and left unchanged when moving its origin, as AutoCAD 2021 leaves it. AutoCAD 2021 takes a hatch selected before the command (`1 found`, then `Select new hatch origin:`). Every new hatch and every `HATCHSETORIGIN` call also writes the origin point into the `ACAD` extended data (`1010`), including solid fills and gradients, and `HPBACKGROUNDCOLOR` is stored on `SOLID` hatches as well as patterned and user-defined hatches (not gradients). User-defined hatches lay their line families from the hatch origin (`HPORIGIN`, `-HATCH` `Origin`, `HATCHSETORIGIN`, `-HATCHEDIT` `Origin`, and the Properties palette) and preserve that origin when angle, spacing or double-hatch is edited.

HATCH asks `Pick internal point or [Select objects/Undo/seTtings]:` and takes, besides those words, `remove Boundaries` (the
same questions as -HATCH's, taking the loops of the objects selected out of the hatch) and `Origin` (-HATCH's, kept in the
settings the next hatch is made with), which the Hatch Creation tab starts. Select objects takes the closed objects and
goes back to the point prompt, as AutoCAD does, Enter making the hatch (it ended the command before). The Options that -HATCH keeps
are HATCH's too: island detection off keeps the outer loop of each area alone, Create separate hatches makes one hatch of
each area picked, Retain Boundary Objects keeps a polyline (or a `REGION` for picked ellipse/elliptic-arc boundaries, matching AutoCAD 2021, and always a `SPLINE` for spline loops, unlike AutoCAD 2021, since ACIS spline surfaces are not written) of each derived (picked) boundary found and associates the hatch with it without duplicating objects chosen by Select objects (the variable HPBOUNDRETAIN, 0 or 1), and the
draw order is the one -HATCH's DRaw order set. Associative hatches (`HPASSOC` = 1) update their loops automatically in the same undo step when a boundary or island object (including `TEXT`, `MTEXT`, and `INSERT` boundary objects) is moved, scaled, rotated, stretched or reshaped, drop an erased island loop (or a picked island loop that opens, whether multi-object or a closed polyline whose closed flag is cleared) while staying associative, keep associativity when transformed or copied/mirrored together with all their boundary objects, and disassociate with `Hatch boundary associativity removed.` when an outer boundary object is erased, the outer boundary of a picked (derived) hatch opens, the hatch is transformed alone, or a SOLID or gradient fill is left with no loop closed: a square's polyline hatched SOLID and opened by `PEDIT` `Open`, `BREAK`, `LENGTHEN`, AutoLISP `entmod` or Closed set to No leaves the hatch as it was, tied to nothing, as AutoCAD 2021 does with CONSTRAINTINFER 0 or 1 (the notice of `PEDIT` comes when it ends, none where `Undo` takes the opening back). A pattern hatch chosen by Select objects stays associative there, its loop flagged not closed, and so does a SOLID one with another square still closed. Multi-object open-curve boundaries chosen by Select objects (such as four `LINE`s, `LINE` + `ARC`, `LINE` + elliptic arc, or open polylines) stay associative with no notice when opened (updating their edges in place and setting `NotClosed`, `33` outer or `48` island, then clearing `NotClosed` once endpoints meet again; erasing one curve of a selected multi-object island keeps the remaining curves as a `NotClosed` island loop), and a Select-objects closed polyline whose closed flag is cleared likewise stays as a `NotClosed` loop (`48` for an island, `33` outer) with its open edges. Whether a boundary was picked or chosen by Select objects follows the `Derived` flag of its loop (or, for a loop stored as a polyline, which only a picked boundary is), as AutoCAD 2021 does, never where the seed point lies: four `LINE`s of the square (-20, -20) to (20, 20) hatched by Select objects, then moved with the hatch by (200, 0), which carries the seed to (200, 0), stay associative when one line is moved by (0, -5), stored as `33` with the seed at (200, 0) and no notice; so does a half `ELLIPSE` with its `LINE`. A hatch picked in an older OpenCAD2D and saved without the flag is now treated as chosen by Select objects; this follows the rule above and was not measured on such a file in AutoCAD 2021. HPDLGMODE (0 to 2, 2 at the start, as AutoCAD) says how HATCH shows its settings:
2 the Hatch Creation tab of the window, 1 the Hatch dialog first (shown where a window shows it, nothing where there is none),
0 the command line alone.

HATCHGENERATEBOUNDARY asks `Select hatch objects:` (the hatches selected before it are taken instead) and makes, as AutoCAD
2021's console does (probed: a square hatched round a circle gave a polyline and a CIRCLE, on the current layer, with nothing
said), a closed polyline on the current layer round each loop of each hatch, and a circle for a loop that is one whole circle
(a circle cut in two or three arcs where other objects cross it is still a circle), an `ELLIPSE` or `SPLINE` for a loop of a single ellipse or spline, and polylines with ellipses or splines for composite loops. The objects follow nothing, and the hatch is
left as it is; one undo step. A hatch not flat to the plan is passed over with
`1 loop of ellipses, splines or a tilted hatch cannot be made a boundary and was passed over.`

HATCHSETBOUNDARY asks `Select hatch object:`, `Select objects to be used for the new boundary:` and `Erase selected linework?
[Yes/No] <N>:` (the three prompts AutoCAD 2021 asks). When given a single closed boundary (one closed object or open curves chained into one loop), it replaces the hatch's loops and seed points (`(0, 0)`), follows the new objects where the hatch was associative, and erases unlocked objects when answered Yes (reporting any on locked layers without erasing them, and disassociating the hatch). When given multiple nested or disjoint closed boundaries, it answers `Unable to hatch the boundary.` and leaves the hatch unchanged, matching AutoCAD 2021. A square 100 by 60
hatched round a circle of radius 10 and given a closed polyline 100 by 60 elsewhere fills 6 000 square units after, one loop.
Objects that are not closed are counted, `1 object is not closed and cannot be a hatch boundary.`, and where none is closed `Valid
hatch boundary not found.` and nothing is changed.

-HATCHEDIT asks `Select hatch object:` (a single hatch selected before it is taken instead) and `Enter hatch option
[DIsassociate/Style/Properties/DRaw order/ADd boundaries/Remove boundaries/recreate Boundary/ASsociate/separate
Hatches/Origin/ANnotative/hatch COlor/LAyer/Transparency] <Properties>:`, the words of AutoCAD 2021's. Each option is one undo step on
the hatch selected. DIsassociate says `Hatch
boundary associativity removed.` Style asks Ignore, Outer or Normal. Properties asks the pattern, scale and angle as -HATCH's
Properties does and lays them on each hatch, which keeps its own origin, association, island style and annotative state. DRaw order asks the five
orders of -HATCH. ADd boundaries asks `Specify internal point or [Select objects]:` until Enter and adds each area found, or the
loops of the closed objects selected (prepending their seed points ahead of existing seeds, matching AutoCAD 2021), to the hatch, which follows their objects too where it followed those it had. Remove
boundaries asks `Select objects:` and takes out the loops made of the objects selected (for a hatch that follows none, the loop
with the same corners), an outer loop taking its nested islands with it while selecting one island leaves sibling islands alone. recreate Boundary asks `Enter type of boundary object
[Region/Polyline] <Polyline>:` and `Reassociate hatch with new boundary? [Yes/No] <N>:`, and makes on the current layer a closed
polyline round each loop (a loop that was a circle is a polyline of its arcs, as AutoCAD made it; a region where Region is
chosen, which the hatch does not follow); with Yes the hatch follows the polylines. ASsociate asks `Specify internal point or
[Select objects]:` and makes the hatch follow the objects that make the areas found, each loop those of the loop with the same
corners. separate Hatches makes one hatch of each area (an outer loop and the islands nested inside it, regardless of loop order), each following its own objects.
Origin asks `[Use current origin/Set new origin/Default to boundary extents] <Use current origin>:` (`Set new origin` asks `Select point:`, `Default to boundary extents` asks `[bottom Left/bottom Right/top rIght/top lEft/Center] <bottom Left>:`), then `Store as default origin? [Yes/No] <N>:` (updating `HPORIGIN` on Yes; `Use current origin` ends at once).
ANnotative (changing only the annotative state while keeping each hatch's own pattern), hatch COlor (the colour and the background, the drawing's current colour for a dot, no background for a dot at the
second), LAyer and Transparency ask as -HATCH asks them, but change the hatches, not the settings of the next hatch.

The contextual Hatch Creation tab (green, as the Array tab is) is shown while HATCH or GRADIENT runs with HPDLGMODE 2, and the
Hatch Editor tab while hatches are selected and no command runs (other objects selected with them do not hide it). Both have the
panels Boundaries, Pattern, Properties, Origin, Options and Close. Boundaries: Pick Points, Select, Remove, and for a hatch made Recreate
(-HATCHEDIT's recreate Boundary) and Display Boundary Objects (the hatch and the objects it follows selected together, for their grips),
and Retain Boundary Objects. Pattern: the preview and the gallery of the type's patterns, or of the nine gradients. Properties: Type
(Pattern, User defined, Solid, Gradient), Color and Background (the first and second colour of a gradient; the Select Color dialog,
Use Current, None), Layer, Transparency (Use current, ByLayer, ByBlock, 0 to 90), Angle, Scale or Spacing, Double and the ISO pen width.
Origin: Set Origin, the corners and the middle, Use current origin and Store as default origin. Options: Associative (turned off
the hatch lets go of its objects; turned on it asks for them as ASsociate does), Annotative, Match Properties (in both tabs the Inherit Properties step
of HATCH and of -HATCHEDIT), Gap
tolerance, Create separate hatches, island detection (Normal, Outer, Ignore or No Island Detection), Draw order, and Hatch Settings
(the Hatch dialog). In the Hatch Creation tab Match Properties (Use Current Origin, Use Source Hatch Origin) leaves what HATCH is
doing and asks `Select hatch object:` (the step is the hidden option `Inherit properties` of HATCH, which can also be typed): the
hatch picked gives the hatches made next its pattern, scale and angle (a pattern whose file an earlier choice named is taken from the
presenter's own set again), the angle, spacing and crossing of lines the user made, its gradient and the gradient's angle, or its
solid fill, and what its kind has no use for (the pattern's scale for a solid fill) is left as it was. A pattern that is not one of the presenter's own set (a custom pattern, as one a drawing came with, or one of a .pat file) is held by the lines of the hatch picked, and has those lines copied (taken back to plain lines where the hatch is annotative, so that a new annotative hatch is not scaled twice): the next hatches take its name and its lines, laid from their own origin (as picked, with the angle and scale of the hatch picked; if the angle or scale is changed before the hatch is made, or another pattern is named, the lines are not used and HATCH says as before that the pattern is in no pattern file found), and a hatch picked that holds no lines of such a pattern is refused (`The pattern GONE is in no pattern file and the hatch picked has no lines of it: no properties were inherited.`) and changes nothing; HATCH tells it as AutoCAD
does (`Inherited Properties: Name <ANSI37>, Scale <2.0000>, Angle <45>`, the scale to four places as -HATCH's own scale prompt writes it, a
factor whatever LUNITS says, and the angle as AUPREC and AUNITS do, a gradient or a fill of lines told by its angle alone) and asks for a point again, the areas picked kept. Use Source
Hatch Origin sets HPINHERIT to 1: the origin of the hatch picked is then the origin of the hatches this run makes; Use Current
Origin sets 0: they are laid from the origin set (an origin an earlier inherit of the same run took is dropped; one that Origin, Set new origin set stays). What is no hatch is
refused (`Selected object must be a hatch object or associative hatch block.`). In the Hatch Editor tab Match Properties works the other way round from MATCHPROP: it runs the hidden option `Inherit properties` of -HATCHEDIT, which asks `Select hatch object:` and lays what the hatch picked is filled with on the hatches being edited, whatever each was (a gradient picked turns a pattern hatch into that gradient, a pattern picked turns a gradient hatch into that pattern, with the pattern, scale and angle, or the lines, spacing and crossing, or the solid fill, as above), and tells it as above. Use Current Origin leaves each hatch laid from its own origin; Use Source Hatch Origin (HPINHERIT 1) lays each from the origin of the hatch picked. Every hatch edited keeps its boundaries, its association with its objects, its island style and its annotation; all of them change in one undo step, and Esc at the prompt changes none. A pattern that is not one of the presenter's own set is carried the same way, its lines copied onto each hatch edited, before an annotative hatch is made annotative again so that they are scaled with the rest (an annotative hatch given such a pattern stays annotative with its scales), and moved by the difference between its origin and the source's (a hatch another program wrote carries no origin of ours, so Use Current Origin lays its lines from the drawing origin); one with no lines anywhere is refused and every hatch is left as it was. A miss is asked again, and so is an object that is no hatch. The buttons Pick Points, Select, Remove,
Match Properties and Close first leave the prompt of one of HATCH's options (Select objects, remove Boundaries, the point of Origin)
with Enter, so that each acts as it does at the start; at the corner of a window they do nothing, for only a corner or Esc answers
it. A value is the setting of the next hatch at once (HPNAME, HPANG, HPSCALE and the
others read it) and Close makes the hatch of the areas picked; in the Hatch Editor tab each value is one undo step named HATCHEDIT
on every hatch selected, changing that value alone in each hatch (Angle 45 with an ANSI31 hatch at scale 10 and a BRICK hatch at
scale 50 selected leaves each its own pattern and scale; a pattern or gradient chosen in the gallery, or a type chosen, is given to
every hatch whatever it was, and a colour goes where each hatch's own type has its colour, a gradient's first or second colour, the
colour or the background of the others), the pattern lines laid again from the origin each hatch has, and Close lets
go of the hatches. The boundary
buttons run the commands of the words above, so that the command line shows what they ask; a hatch selected stays selected, and its
tab stays, once the command ends.

draW boundary asks `Retain polyline boundary? [Yes/No] <N>:`, `Specify start point:`, `Specify next point or [Arc/Length/Undo]:`
(`[Arc/Close/Length/Undo]` from the third point) and `Specify start point for new boundary or <Accept>:`, and makes a loop of
each shape drawn, in the order the shapes were drawn (an island drawn first is loop 0, as AutoCAD keeps them) and each as drawn (a
square drawn clockwise stays so), one wholly inside another an island: a loop with none round it is flagged External, one inside
one Outermost, deeper ones nothing (a square 50 across with one 10 across inside it and one 5 across inside that is flagged 1, 16
and 0; two squares that overlap are each External, and a square that shares an edge with the outer one is inside it).
A shape drawn over itself is flagged as AutoCAD flags it, which is not by depth alone: a square drawn twice is two loops
flagged 17 and 17 (External and Outermost), drawn three times 0, 17 and 17, four times 0, 17, 17 and 0; inside a square of
100, two of 20 are 1, 16 and 16, three of 20 are 1, 0, 16 and 16, four are 1, 0, 16, 16 and 0; the square of 100 drawn twice
with one of 20 inside is 17, 17 and 0 (as AutoCAD 2021's console flags them). The same shapes picked by Select objects are 17
loops for a square and 16 circles over each other, and by a point 2, the circles one island. Enter leaves
a shape open: it is a loop that is not closed, kept as the edges drawn and flagged NotClosed (33, or 48 inside another loop; the
line (60, 0) to (80, 0) beside a square is one line edge, and an open triangle of two edges stays two, not closed across), and
only beside a closed shape: open shapes alone make no hatch and AutoCAD says `Unable to fill the boundary with solid.` (or
`Unable to hatch the boundary.`), HPGAPTOL closing none of them. A shape left open on its first point is a closed loop of the
corners before it. Retained, each shape is a polyline made before the hatch (an open shape stays an open polyline, a shape left
open on its first point an open one with the first point again), even where no hatch is made; with associativity on the hatch
follows those polylines (each loop its own, an open one too), and associativity stays on afterwards. Not retained, the hatch is
not associative, and associativity stays off afterwards, as AutoCAD leaves HPASSOC. Length goes on along the way the last segment left
its end (the tangent of an arc), takes zero (adding a coincident vertex and resetting the direction east) and negative lengths (running
back and turning the direction round) and updates LASTPOINT so a relative point such as `@0,20` follows from its end. Arc asks `Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of
arc] <Endpoint>:` (CLose from the second segment on) and draws the arc segments of PLINE: by its end point leaving along the way the shape
came (east at the first point, or the way the last line was drawn), or by an included Angle, a CEnter, a Direction, a Radius or a
Second pt; Line goes back to straight segments, CLose closes the shape with an arc leaving the way it came (or straight when already on the start point), Undo takes the last
segment off and goes on in line mode (`All segments already undone.` at the first point, staying in arc mode), an end that makes no arc (one at the last point, straight ahead, or straight back along the way the shape came) says
`*Invalid*`, and Enter ends the shape (open, as above; CLose or Close to close it). A line from (0, 0) to (100, 0), an arc to (100, 50) and a line to (0, 50) closed is
5 981.75 square units, the half circle of radius 25 on the right included. A shape of two points is a loop when Close closed it
(a line and back, a hatch of no area, as AutoCAD makes it), or left open (a one-edge loop beside a closed shape); two points of one place make none. A shape that closes no area says nothing as it ends and, where no hatch is made, `Unable to fill the boundary with solid.` (a solid or gradient) or `Unable to hatch the boundary.` as the hatch is asked for; one point and Enter goes back to the main prompt, keeping the shapes drawn. remove Boundaries asks `Select objects or [Add
boundaries]:` and takes out the loops the objects selected make (an island by its circle, say; the outer loop going takes the
area with it), asks `Select objects or [Add boundaries/Undo]:` again, Undo bringing the last removal back and Add boundaries
going back to the point prompt. Origin asks `[Use current origin/Set new origin/Default to boundary extents] <Use current
origin>:`: Set new origin asks `Select point:` and `Store as default origin? [Yes/No] <N>:` (Yes keeps it for the next hatches,
No lays this -HATCH's hatches from it alone), and Default to boundary extents asks `[bottom Left/bottom Right/top rIght/top
lEft/Center] <bottom Left>:` and lays each hatch's pattern from that corner, or the middle, of the box round its outer loops,
the corner kept as HPORIGINMODE keeps it. hatch COlor asks `New color [Truecolor/COlorbook/. (for use current)] <use
current>:` and `New background color [Truecolor/COlorbook/. (for none)] <None>:`, LAyer `Specify layer or [. (for use
current)] <use current>:` (`Cannot find layer "NOSUCH".` and asks again for a layer the drawing has not), and Transparency
`Specify transparency value (0-90) or [. (for use current)] <use current>:` (a whole number, ByLayer or ByBlock; the alpha is
255 times what is left, rounded down, 127 for 50), a dot putting each back to the current one; they are kept in the
document's hatch settings, as AutoCAD keeps HPCOLOR, HPBACKGROUNDCOLOR, HPLAYER and HPTRANSPARENCY. ANnotative asks `Create
annotative hatch [Yes/No] <N>:` (`<Y>` once chosen, kept in the document's hatch settings); each hatch made after Yes is
annotative at the annotation scale of its space (CANNOSCALE in model space, 1:1 in a layout), as AutoCAD 2021 makes one: its
pattern lines multiplied by 1 over the scale and a context of that scale under its extension dictionary (see "Annotative objects"
below). The settings are read as they are when a point or Enter comes: a transparent `'HPSCALE 3` (or `'HPNAME`, `'HPANG`) typed while the prompt waits is the scale of the hatch made, as in AutoCAD 2021 (measured).

Advanced asks `Enter an option [Boundary set/Retain boundary/Island detection/Style/Associativity/Gap tolerance/separate
Hatches]:` until Enter: Boundary set asks `Specify candidate set for boundary [New/Everything] <Everything>:`, New taking
`Select objects:` and then finding an area among those objects alone; a point where they close none says `Valid hatch
boundary not found.` and the search goes on among every object, as AutoCAD 2021's console does (with the set of one square, a point
in another hatches that square all the same), Everything all the objects of the space again; Retain boundary keeps a boundary of each loop as well, as
`HPBOUND` and `PLINETYPE` ask, as AutoCAD 2021 makes them (measured): a region for each loop at `HPBOUND` 0 (`1 loop extracted.`
and `1 Region created.` for each), else a closed polyline, a 2D POLYLINE at `PLINETYPE` 0 and a LWPOLYLINE at 1 and 2 (an ellipse or
a spline has no corners and keeps a region where the drawing can hold one), Style is `[Ignore/Outer/Normal]`, Gap tolerance asks `Specify
a boundary gap tolerance value <0>:` from 0 to 5000 (`Value must be between 0 and 5000.` outside), says `HPGAPTOL set to 3` and
closes loose ends as AutoCAD 2021 does, by how far they have to go on: a loose end is taken on along its own way (a line along its
direction, an arc along its own circle, not its tangent: the arc of radius 50 ending at (96.9846, 67.1010) above a line at y 64 closes at
(98, 64), where the tangent would meet it at 98.113) and closes where that reaches a line or arc no further than twice the gap and a
pixel of the view (a line ending 3 off the middle of another, in a view 140 high on a screen 534 pixels high, where a pixel is 0.262,
closes at a gap of 1.4 and not at 1.35; 2 off, at 0.9 and not at 0.85), or where it meets the way another loose end goes on, the
shorter of the two ways no further than the gap and half a pixel (two lines whose ends are 5 and 5 apart across a corner close at 4.9
and not 4.8), and the longer no further than twice the gap and a pixel; two ends facing each other on one line, or not met so, are joined
by a straight edge of no object where they stand no further apart than the gap and half a pixel (two lines 4 apart close at 3.9 and not
3). A drawing with no view, as a test, has no pixel. A square 100 by 100 with a gap of 2 in one side is hatched at a gap of 1 where there
is no pixel (HATCH takes the same value),
and separate Hatches makes one hatch of each pick (with `HPORIGINMODE` 1 to 5 computing the corner or centre from the combined extents of all loops in the run, matching AutoCAD 2021). DRaw order asks `Enter draw order [do Not assign/send to Back/bring to
Front/send beHind boundary/bring in front of bounDary] <send beHind boundary>:`, as AutoCAD starts (HPDRAWORDER 3): the hatch
is put under the lowest object of its boundary, and -HATCH and HATCH share the choice. HATCH draws the hatch behind its
boundary now too, as AutoCAD 2021's does: a square of four lines hatched by HATCH has the hatch first in the draw order. Invoked from AutoLISP `(command "_.HATCH" ...)`, HATCH runs AutoCAD 2021's classic sequence (`Enter a pattern name or [?/Solid/User defined/Gradient] <...>:`, scale/angle or user-defined/gradient prompts, then `Select objects to define hatch boundary or <direct hatch>,` with direct-hatch drawing on empty Enter, making a non-associative hatch). A
hatch whose loops no object makes (draW boundary) stays on top. GRADIENT sets the type to a gradient and asks `Pick internal point or [Select objects/remove Boundaries]:`, as AutoCAD 2021 does; HATCHTOBACK sends every hatch of the current space behind the other objects (`1 hatch object(s)
sent to back.`, or `No hatch objects found.`).

SPLINEDIT asks `Select spline:` and `Enter an option [Close/Join/Fit data/Edit vertex/convert to Polyline/Reverse/Undo/eXit] <eXit>:` (Open in place of Close and without Join once closed, offering Fit data on both fit and CV splines, matching AutoCAD 2021). Close makes a spline of fit
points the closed cubic AutoCAD makes through them and its first point again (one clamped cubic, closed and not periodic, with
the unit vector from the last point to the second as its tangent at both ends: the spline through (0, 0), (100, 0), (120, 30)
and (20, 60) gets the 7 control points of AutoCAD's run, the second at (26.6667, -20), where the SPLINE command's Close, whose tangent is the
cubic's through the first four points, puts it at (29.9006, -14.7332)), and Open (both top-level and under Fit data) purges fit data and drops the closing span by splitting at the last interior knot; a
spline of control points is closed as AutoCAD closes one, its control points taken as the points of one period with uniform
knots a step apart (the cubic of 7 control points gets AutoCAD's periodic form of 10 control points and the knots 0, 0, 0, 0, 1
to 6, 7, 7, 7, 7), and Open gives the 7 points back with the knots 0, 0, 0, 0, 1, 2, 3, 4, 4, 4, 4, whatever knots it had
(its curve is then the uniform one of those points). Reverse (`R`) says `Spline has been reversed.`; convert to Polyline (`P`) asks `Specify a precision <10>:` (re-prompting on values outside `0..99`, sharing the remembered precision with `PEDIT`, honouring `PLINECONVERTMODE` for arcs vs lines and `PLINETYPE = 0` for heavy 2D `POLYLINE`) and replaces the spline, ending the command.

Fit data asks `Enter a fit data option` and, on a line of its own as AutoCAD breaks it,
`[Add/Close/Delete/Kink/Move/Purge/Tangents/toLerance/eXit] <eXit>:` (Open for Close once it is closed). Add asks `Specify existing fit point on spline <exit>:` and then `Specify new fit point to add <exit>:`
for each point, put in after the one before it; at the first point it asks `Specify new point or [After/Before] <exit>:`, a
point typed going before it. Delete takes out the fit point picked down to two points on an open spline or three distinct points on a closed one (at the minimum it writes `Cannot delete beyond this.` and returns to the fit data menu), Add ignores a point coincident with its neighbour, Move moves the marked fit point (`Specify new location or [Next/Previous/Select point/eXit] <N>:`, collapsing a point moved onto its neighbour or writing `Cannot reduce to a point.` at the minimum), and each change
fits the cubic through the points anew, as AutoCAD does; a pick that is no fit point says `Not a fit point.`. Kink asks
`Specify a point on the spline <exit>:` and puts a knot in at the nearest point of the curve until it stands three times (a
knot the spline has already counts), the curve kept and a corner allowed there: at the fit point (20, 0) of the spline above
the knots 28.28 stand three times and the fourth 1E-8 past, as AutoCAD wrote them. Purge takes the fit data out and goes
back to the top menu. Tangents asks `Specify start tangent or [System default]:` and `Specify end tangent or [System
default]:`, a point each: the start tangent runs from the point to the first fit point and the end from the last fit point to
the point, and System default at the end takes both away. toLerance asks `Enter fit tolerance <1.0000E-10>:` (re-prompting with `Value must be positive.` on negative values; fresh `SPLINE` fit curves default to `1.0000E-10`, matching `LIST`) and writes it;
AutoCAD fits a curve that passes near the points, through the points moved by up to the tolerance (0.5 for the five points above
moves the three inner ones up by 0.5); the presenter keeps the curve through the points. Join asks `Select
any open curves to join to source:` and takes what meets an end of the spline, as JOIN does (a line, an arc, a polyline, a
spline), saying `1 object joined to source` and, for the curves it could not take, `, 1 object discarded from the operation`;
the fit data go with it. Edit vertex (`E`) asks `Enter a vertex editing option [Add/Delete/Elevate order/Move/Weight/eXit] <eXit>:`: Add
(`Specify a point on the spline <exit>:`) puts a knot in at the nearest point, the curve kept and a control point more,
Delete (`Specify control vertex to delete:`, `Not a control vertex.` for a pick that is none) takes a control point out (lowering the degree by 1 when `NumControlPoints == Degree + 1` down to degree 1 / 2 vertices, writing `Cannot delete beyond this.` at the minimum),
Elevate order (`Enter new order <4>:`) raises the degree to one less than the order, Move moves the marked control vertex (`Specify new location or [Next/Previous/Select point/eXit] <N>:`), and Weight says
`Spline is not rational. Will make it so.` for a spline that is not and asks `Enter new weight (current = 1.0000) or
[Next/Previous/Select point/eXit] <N>:` of each control vertex in turn (refusing `<= 0` with `Value must be positive and nonzero.`). The fit data go with the first change of Edit vertex, not
before. Elevate order goes to order 26 as AutoCAD's does (degree 25): the library raises a spline with its control points as AutoCAD's
(`DxfSpline.ElevateDegree`) and draws it, a spline of degree 25 being a `GeoSpline3` like any other.
**SPLINE and BLEND.**

SPLINE (`SPL`, and Spline in the ribbon's Draw slide-out) writes `Current settings: Method=Fit   Knots=Chord` and asks
`Specify first point or [Method/Knots/Object]:`; for the control-vertex method the line is `Method=CV   Degree=3` and the
options `[Method/Degree/Object]`. Method asks `Enter spline creation method [Fit/CV] <Fit>:`, Knots `Enter knot
parameterization [Chord/Square root/Uniform] <Chord>:` and Degree `Enter degree of spline <3>:` (1 to 10, asked again for any
other); the three are kept as the variables SPLMETHOD (0 Fit, 1 CV), SPLKNOTS (0, 1, 2) and SPLDEGREE for the next SPLINE.
The fit method asks `Enter next point or [start Tangency/toLerance]:` and then `[end Tangency/toLerance/Undo]:`, from the
third point `[end Tangency/toLerance/Undo/Close]:`, and draws the cubic through the points as `DxfSpline.FitData` fits it:
the four points (10, 10), (30, 40), (60, 10) and (80, 50) give the 6 control points AutoCAD wrote and the knots 0, 0, 0, 0,
36.0555, 78.4819, 123.2033 four times, and Close prompts `Specify tangent:` (refusing non-points with `Invalid point.`); a point picked sets the closed seam tangent `(p0 - picked)` normalized (overriding any earlier start tangent), while Enter closes into AutoCAD 2021's non-periodic closed fit spline with 7 control points (for 4 fit points), using the unit derivative at `t = 0` of the centripetal cubic through the first four ring points as the seam tangent regardless of `SPLKNOTS` (giving Area `151.8783` and Circumference `43.7485` for the 10 by 10 square). A start tangent is a point picked, the
direction to it from the first point, and an end tangent the direction to it from the last point, which ends the command; the
three points above with the start tangent (20, 10) and the end tangent (0, 0) have the control points AutoCAD wrote.
toLerance asks `Specify fit tolerance <0.0000>:` and writes it to the spline (AutoCAD fits a curve that passes near the points
by up to the tolerance; the presenter's curve passes through them). The control-vertex method asks `Enter next point:`, then
`[Undo]:` and from the third point `[Close/Undo]:`, and makes the clamped uniform spline on the points of the degree set
(lowered to the points less one where they are fewer, so that two points are a straight spline of degree 1); Close makes the
periodic spline AutoCAD makes (4 points of degree 3 have 7 control points and the knots 0, 0, 0, 0, 1, 2, 3, 4, 4, 4, 4; 3
points keep the degree 3 and have 6). Enter ends the command, and makes nothing of one point. The spline through the points
and the cursor is drawn while the next point is asked. Object asks `Select spline-fit polyline:` in Fit method and `Select polyline:` in CV method, and converts each polyline
fitted with a spline (PEDIT Spline) to the spline on its frame, in the polyline's layer, colour and look, erasing the source polyline when `DELOBJ` is non-zero (default `3`; `DELOBJ = 0` retains it); anything else is `Only spline fitted polylines can be converted to splines.` and `Unable to convert
the selected object.`, and Enter with nothing picked `None found.`.

BLEND (Blend in the Modify title's menu) writes `Continuity = Tangent` and asks `Select first object or [CONtinuity]:` and
`Select second object:` and makes a spline from the end of the first open line, arc, elliptical arc, polyline or spline
nearest the pick to the end of the second nearest its pick, on the current layer. A circle or a closed curve is `Cannot
BLEND this object.`, and the same curve twice `Cannot blend an entity with itself at the specified location.`. CONtinuity
asks `Enter continuity [Tangent/Smooth] <Tangent>:` and keeps the answer for the next BLEND. Tangent makes the cubic that
leaves the first end along the first curve and arrives along the second, each handle a third of the distance between the
ends long, as AutoCAD writes it to the digit: the lines (0, 0) to (30, 0) and (50, 20) to (80, 20) picked at their near
ends have the control points (30, 0), (39.4281, 0), (40.5719, 20) and (50, 20) and the knots 0 to 28.2843. Smooth makes the
degree 5 spline that also takes the curvature of each curve at its end (a line's nought, an arc's one over its radius); its
control points are not AutoCAD's, whose Smooth spline starts by running back along the first curve before it turns.

INSERT (I) and BLOCKSPALETTE show AutoCAD 2021's **Blocks** palette, a window beside the drawing that stays open until
BLOCKSPALETTECLOSE or its cross closes it: INSERT shows it and ends, and INSERT again brings the one open to the front. It has
the tabs **Current drawing**, **Recent** and **Other drawing** (**Browse…** picks a DWG or a DXF; with FILEDIA 0 the command
line asks `Enter name of drawing file`), a filter, a picture of each block, and the insertion options: Insertion Point,
scale and Rotation (each typed in the palette or asked on the command line), Repeat Placement and Explode. A click on a block
starts its INSERT on the drawing shown with those options, ending any command running first; with Insertion Point unticked the
block is placed at 0,0 at once. The palette follows the drawing shown and its blocks, keeping the filter and the options,
closes with the last drawing, and opens where and as big as it was left. It can be resized (400 by 400 at the least) and
[floats or docks](app.md#palettes-that-float-or-dock). It lists the blocks again once a command or a script is done and makes only the tiles seen: with 5 000 blocks a
LINE costs what it costs with the palette closed, and one new block is listed, its picture asked for, in under 0.1 s: a block made or defined
again while the palette is open is copied alone for its picture, so that the drawing is not written again. A layer or
a text style changed, or a layer merged or deleted, does not draw the pictures again until the palette is opened anew. A script or a program (the Remote client, a Python tool, MCP) that runs INSERT is shown no palette: it is asked
-INSERT's prompts, as AutoLISP's `(command "INSERT" ...)` is.

CLASSICINSERT shows the same Insert palette as INSERT: AutoCAD's classic Insert dialog asks the same things (the block
or file, insertion point, scale and rotation each given or specified on screen, explode) in another frame, so it is not
built apart.

**The command-line forms and SAVE (batch 4 of acad.pgp).**

The prompts and messages of these were read from AutoCAD 2021 (its resources and accoreconsole probes). -PAN (`-P`) asks
`Specify base point or displacement:` and `Specify second point:` as PAN does, and refuses Enter at the first, `Requires
two points, or a displacement followed by ENTER.`, asking again where PAN ends. Where a window shows the drawing PAN is real-time instead
("Press ESC or ENTER to exit, or right-click to display shortcut menu.", see [the keys and the mouse](app.md#the-keys-and-the-mouse)); where none does,
as in a script, AutoLISP's `command` or a program, PAN asks these two points as AutoCAD 2021's `(command "_.PAN")` does.

-TEXT asks the same banner, start-point options (`Justify`, `Style`, hidden justification keywords, and Enter to go on below
the text written last), height and rotation prompts as TEXT, and ends immediately after one `Enter text:` line (an empty line
makes no text and clears the continue-below state so the next `-TEXT` Enter refuses with `Point or option keyword required.`,
whereas an intervening command such as `LINE` keeps it), matching AutoCAD 2021.

While TEXT (and DTEXT) waits at `Enter text:`, a click on the drawing ends the line being typed and starts the next one at the
point clicked, as AutoCAD 2021 does: the words typed so far make their line, and the next line keeps the justification,
height and rotation. A click with nothing typed makes no line and only moves where the next one starts: with a height of 2.5,
"First" typed at (0, 0) and a click at (40, 30) then "Second" give two texts, at (0, 0) and (40, 30). -TEXT, and TEXT run by
a script or AutoLISP, take no click there (`Point is not valid here.`).

-MTEXT (`-T`) asks the corners and the options of MTEXT (`Specify opposite corner or
[Height/Justify/Line spacing/Rotation/Style/Width/Columns]:`, re-prompting on non-positive height/column settings, negative width, out-of-range `0.25x`–`4x` line spacing and nonexistent styles) and then, where MTEXT opens its editor, `MText:` a line at a time
until a blank one; the lines are the paragraphs of one text (`Hello\PWorld`), dynamic columns record their frame height and laid-out total width, and a blank first line makes an MTEXT of no words,
as AutoCAD 2021 does. Both `-TEXT` and `-MTEXT` check `LIMCHECK` (`**Outside limits`).

LAYOUT and -LAYOUT (`LO`, `-LO`) ask alike, in the words of AutoCAD 2021: `Enter layout option [Copy/Delete/New/Template/Rename/SAveas/Set/?] <set>:`,
Set the default. The layout offered by Set, Rename, Copy, Delete and SAveas is the one shown, or the first tab where Model is
shown (`Enter layout to make current <Layout1>:`). Set says `Cannot find layout "X".`
for a name that is none; `?` writes `Active Layouts:` and a row `Layout: Layout1       Block name: *Paper_Space.` for each
sheet, by name. New asks `Enter new Layout name <Layout2>:`, the first LayoutN not taken, says nothing when it is made, and
`Layout "X" already exists, not created.` otherwise. Rename asks the layout and `Enter new layout name:` (a change of letters
alone is allowed), and says `Layout "Plan" renamed to "Sheet1".`. Copy asks `Enter name of layout to copy <Layout1>:` and `Enter
layout name for copy <Layout1 (2)>:`, makes a layout of the page settings of the first and a copy of everything in its sheet,
its viewports among it, and says `Layout "Layout1" copied to "Layout1 (2)".`. Delete asks `Enter name of layout to delete
<Layout1>:`, takes the layout with its block and what is drawn in it out, and says `Layout "Plan" deleted.`; where it was the
sheet shown, the next tab is shown (else the one before it), and where it was the only sheet a new layout is made and shown, as
AutoCAD 2021 leaves a drawing one, on the tab after the deleted one and named as AutoCAD 2021 names it, the first LayoutN that no layout has and none deleted in the
session had (deleting Layout1 leaves Layout2 on tab 2, deleting that one Layout3 on tab 3; a Layout1 renamed Plan and deleted leaves Layout1 again;
the names deleted are kept for the session, not saved in the file, and an Undo of a delete takes its name back out, as AutoCAD does); the tabs left keep their numbers (Layout1 1, C 3, D 4), as AutoCAD keeps them, and the next new
layout takes the number after the highest. The sheet whose block is `*Paper_Space`, drawn in the ENTITIES section, cannot just go: a
DXF without that block is refused by AutoCAD 2021 ("Missing Default entry *Paper_Space in SymbolTable:BLOCK_RECORD"), so the layout
that follows it (the last one where there is none) takes the block: what was drawn in the deleted sheet goes, what was drawn in its own
stays, and the layout keeps its own name, tab, page settings, handle, sheet viewport (its grid, snap and view), last active viewport, draw order and the handles
of everything in its sheet (a layout that had no sheet viewport yet is given a new one made from its own sheet), as AutoCAD 2021 leaves it (checked in its console: Layout2 had the handle 5E, its viewport 1 and its second viewport before Layout1
was deleted and has them after, on the same handles). A sheet of a sheet set that names the deleted layout by its handle is therefore missing, and the sheet of
the layout that followed is still found. Its viewports keep the colour, linetype, lineweight, transparency and plot style a layer is overridden to in them
(Copy gives its copies the same).
The named views saved in the layout taken out stay in the drawing in no layout, as AutoCAD 2021 leaves the views of a deleted layout (checked in its console), and the views saved in the layout that took the block stay in it.
Model is refused by Copy, Delete and Rename (`May not delete Model tab.`), and a name with one of the characters < > / \ " : ; ? * | , = or a backtick in it, or
longer than 255 letters, by New, Rename and Copy. Each option is one undo step.

Reordering and copying layouts by tab position also go through `CadLayouts.Move` (one undo step named `TABORDER`, writing consecutive `DxfLayout.TabOrder` values `1..N` in group 71 while keeping Model at `0`, with no undo step when the order is unchanged) and `CadLayouts.Copy` (one undo step named `LAYOUT`, naming copies `Layout1 (2)`, `Layout1 (3)` and placing them before the target layout or at the end). Saved DXF drawings preserve the reordered `TabOrder` on reopen, and `U`/`REDO` restore the prior tab order in one step. `LAYOUTTAB` (`0` or `1`, default `1`, kept in settings under `appearance` › `showLayoutTabs`) hides or shows the Model and layout tabs.

Template asks `Enter file name:` (a name with no extension is looked for as .dwt, in the folder of the drawing where it is not
found as typed, and `"nofile.dwt": Can't find file.` says it is not there) and `Enter layout name(s) or [?]:`; `?` writes
`Layout(s) in drawing:` and the sheets of the file, and asks again, names are parted by commas and take wild cards (`Lay*`), a name
the file has no sheet of is passed over, and where none is found `The specified layout(s) were not found in <file>.` is said and the
question asked again; Enter ends it. The file may be a DWT or DWG (read as a DWG) or a DXF. Each sheet comes as the last tabs, with
its page settings and everything in it, its own viewport 1 made again, and its layers, linetypes and styles; the layout shown does not change,
nothing is said, and the whole is one undo step. A layer's colour, linetype, lineweight, transparency and plot style for a
viewport come with the sheet; a drawing with no true colours takes the nearest colour of the index, one of AutoCAD 2000 no
transparency, and one plotted by colour no plot style. A sheet takes its own name where the drawing has no layout of that name, else
`Layout3-Plan`: the first N that no layout of the drawing starts with (the numbers AutoCAD 2021 gave: with Layout1, Layout2 and Plan
there, a second Plan was Layout3-Plan and Layout1 then Layout4-Layout1). SAveas asks `Enter layout to save to template <Layout1>:`
and `Enter name of output file:` and writes the drawing as a template of that one layout: the other layouts out, model space empty,
the layers, linetypes, styles and blocks as they are, as AutoCAD 2021 writes it. A name with no extension takes .dwt; .dwt and .dwg
are written as a DWG of AutoCAD 2018, .dxf as a DXF after the questions DXFOUT asks of its settings; a file of the name is replaced
without asking, as AutoCAD's console does. Model says `May not save Model tab.`, a name that is no layout `Layout "x" does not exist.`.
With FILEDIA 1 in the window both forms show AutoCAD 2021's dialogs instead of the file questions. Template shows Select
Template From File (an Open dialog of Drawing Template (*.dwt), Drawing (*.dwg) and DXF (*.dxf)), then Insert Layout(s)
([`CadInsertLayoutRequest`](xref:OpenCAD2D.CadInsertLayoutRequest)): the file's layouts in the order of its
tabs, the first picked, Ctrl or Shift picking several; OK brings in those picked as the typed names do, one undo step, and
Cancel in either dialog brings nothing in. A template of Layout1, Plan, Sect and Cover with Plan and Cover picked adds Plan
and Cover after the drawing's last tab. SAveas shows Create Drawing File (a Save dialog offering `Layout1.dwt`, of
AutoCAD Drawing Template (*.dwt), the AutoCAD 2018 DWG and the DXF versions; a DXF type gives the version, no question asked),
and for a .dwt Template Options ([`CadTemplateOptionsRequest`](xref:OpenCAD2D.CadTemplateOptionsRequest)):
the description, written into the DWG's template section where AutoCAD keeps it, the measurement, English or Metric
(MEASUREMENT 0 or 1, the drawing's to start), and New Layer Notification greyed, since the presenter keeps no reconciled
layers. Cancel in Template Options writes nothing. With FILEDIA 0, or no window, the command line asks as the console does.

-XBIND (`-XB`, XBIND, `XB`) asks `Enter symbol type to bind [Block/Dimstyle/LAyer/LType/Style]:` and `Enter dependent Layer
name(s):`, names with wildcards parted by commas, and binds what an external reference brought into the drawing, as
AutoCAD 2021's console does: the layer `grid|WALL` becomes `grid$0$WALL` (`grid$1$WALL` where that is taken) and is the
drawing's own, with what drew by it and the linetype, text style or dimension style it names following, and `1 Layer(s) bound.`
or `No matching Layer names found.` (a name the drawing made itself is never matched). Block makes the block `grid$0$BLK` of
the block BLK of the drawing grid references, with a copy of what it draws, from the file the reference names; the layers,
linetypes and text styles its entities use are bound with it, as AutoCAD 2021 binds them (a line on WALL and a text on DOOR in
MYSTYLE come as `grid$0$WALL`, `grid$0$DOOR` and `grid$0$MYSTYLE`, the reference's `grid|WALL` gone with them), layer 0 and what
the block does not use left as they were. The block's geometric and dimensional constraints come with it, with the
parameters they read. A dimension in the block binds its dimension style the same way, with every setting
of it and the text style it uses: a dimension in MYDIM (text 5 high, arrows 3, scale 2, text style MYSTYLE) comes in
`grid$0$MYDIM`, of the same contents, whose text style is `grid$0$MYSTYLE`; one in Standard comes in `grid$0$Standard`, with
`grid$0$Standard` for its text style, and the drawing's own Standard is not touched. XBIND's Dimstyle and Style kinds list the
reference's styles only where the drawing holds them as records, which the presenter does not make of a reference's styles. The command ends immediately after binding or reporting `No matching ... names found.` (empty input included), as AutoCAD 2021 does, and is one undo step. In the window XBIND shows the Xbind dialog: the Xrefs on the left, a tree of each reference
with its Block, Dimstyle, Layer, Linetype and Textstyle definitions (the blocks read from the file it names), closed to start,
a reference or a kind opened and closed by its ▸ or ▾ or a double-click (a definition's double-click adds it), Definitions to Bind
on the right, Add (a definition, or every one under a kind or a reference, each listed once) and Remove between them. OK
binds those listed as -XBIND binds them, `1 Layer(s) bound.` written for each kind, the whole one undo step; with no window
XBIND asks -XBIND's questions.

SAVE asks, with FILEDIA 0 or no window, `Save drawing as <file>:` and, where the file is there, `A drawing with this name
already exists.` and `Do you want to replace it? <N>:`. A drawing that has a file keeps it: the file typed is a copy, as in
AutoCAD 2021 (measured in accoreconsole: DWGNAME stays), so that after `SAVE issue1.dwg` on `master.dwg` a QSAVE writes
`master.dwg` and leaves `issue1.dwg` as it was saved; the copy leaves the drawing as modified as it was. A drawing with no file
is known by the name afterwards, as after SAVEAS (which also asks the format). A name ending in .dwg is written in the
drawing's current DWG version when it is a supported DWG version (such as R2010), else in the DWG type of Options' Save as,
else AutoCAD 2018, and any other as a DXF. The copy is a save in its events (BeginSave, SaveComplete, vlr-beginSave), its fields, its save time stamp and the .bak of a file it replaces (ISAVEBAK 1). With a window and FILEDIA 1 it shows the Save Drawing As dialog, and another name chosen there is a copy in the same way, of the type chosen (a template type is saved as SAVEAS saves it). AutoCAD's dialog is not measured (the console has none); the typed form is.
**Viewports, filters, QuickCalc and Quick Properties (batch 4 of acad.pgp).**

VPORTS (`VIEWPORTS`) shows the Viewports dialog in model space: New Viewports applies a standard configuration (Single, Two:
Vertical and Horizontal, Three: Right, Left, Above, Below, Vertical and Horizontal, Four: Equal, Right and Left) to the whole
display or to the current viewport, previewed, and saves the result under the new name where one is typed; Named Viewports
restores a configuration saved, or deletes it. -VPORTS asks AutoCAD 2021's `Enter an option
[Save/Restore/Delete/Join/SIngle/?/2/3/4/Toggle/MOde] <3>:`; 2 asks `Enter a configuration option [Horizontal/Vertical]
<Vertical>:`, 3 `Enter a configuration option [Horizontal/Vertical/Above/Below/Left/Right] <Right>:`, and each splits the
current viewport. With no window to show the dialog VPORTS asks the same prompts, as AutoCAD 2021's console does. The
viewport that stays current is the one AutoCAD keeps (probed in accoreconsole): the right half of 2
Vertical, the top of 2 Horizontal, the big one of 3 Right, the lower right of 4; the new ones take the next free numbers
(CVPORT 3, 4, 5). Every new viewport shows the whole of what the one split showed, its centre kept, fitted to its own shape:
a view 100 wide and 100 high split by 2 Vertical on a square area is 100 wide and 200 high in each half. -VPORTS 4 makes four
equal tiles and asks nothing more, as AutoCAD 2021's does. Four: Right and Four: Left, which AutoCAD offers in the ribbon and the
dialog only, are made by the macro of AutoCAD's ribbon (`(ai_tiledvp 4 "_R")`: SIngle, 2, 2, Join, 3 Horizontal and the tile in the
middle made current), run in accoreconsole from six starting states: the large tile is three quarters wide (Right: on the left,
`0.0000,0.0000 0.7500,1.0000`; Left: on the right, `0.2500,0.0000 1.0000,1.0000`), the other three a quarter wide and a third high,
and the middle one of them is current and listed first, then the top one, the large one and the bottom one, with the numbers
AutoCAD gives (5, 2, 4, 3 from one viewport). The first prompt of -VPORTS takes `4Right` and `4Left` without showing them, so that
the View tab's list can start them as `-VPORTS 4Right` and `-VPORTS 4Left`, the whole display re-tiled in one undo step, which
Redo brings back with the middle tile current. Each item of that list runs `-VPORTS SI` first, as the macro does (so Two: Vertical
from Four: Equal gives two tiles), the two one undo step; typed -VPORTS 2, 3 and 4 split the current viewport, as AutoCAD's
command does. The Viewports dialog's Four: Right and Four: Left are as they were (the large half current, the other half in
three), which awaits a check in AutoCAD's own dialog: its code is separate from the macro's. SIngle keeps the
current viewport alone (nothing where it is alone already); Save asks `Enter name for new viewport configuration or [?]:`
and, for a name in use, `Viewport configuration "A" already exists.  Replace it? <N>`; Restore asks `Enter name of viewport
configuration to restore or [?]:` and says `Cannot find viewport configuration "NOPE".` before asking again; Delete takes
names and wild cards (`Deleted 2 viewport configurations.`, `Deleted one viewport configuration.`, `No matching viewport
configurations found.`); ? writes `Current configuration:`, each `id# 2` with its `   corners: 0.5000,0.0000
1.0000,1.0000`, and each configuration named, in the order of the names with `*Multiple` first (`No matching viewport
configurations found.` where none matches the pattern); Toggle shows the current viewport alone and brings the others back the
next time, as AutoCAD keeps them under `*Multiple`, written over by each Toggle of several tiles (three tiles toggled, split into
two and toggled again leave the two as `*Multiple`); Delete with `*` deletes `*Multiple` with the rest, Restore of `*Multiple` or
`*Active` ends at once with nothing said or changed, and Save refuses any invalid symbol name (such as `*Active`,
`A|B`, `A,B` or `A/B`) with `Invalid viewport configuration name.` and asks again; Join asks `Select dominant viewport
<current viewport>:` and `Select viewport to join:`, a viewport picked by a click in it, and refuses two that make no
rectangle (`The selected viewports do not form a rectangle.`). Each change is one undo step. In a layout (worked
through a viewport too, which they leave for the paper as VPCLIP does) VPORTS and -VPORTS ask MVIEW's prompts, as
AutoCAD's do. The tiles are
[`CadDocument.TiledViewports`](xref:OpenCAD2D.CadTiledViewports), read from the `*Active` records of the
drawing's VPORT table and written back when it is saved: the current viewport into the first `*Active` record, which keeps
the snap and grid, the others and each configuration as copies of it with their own corners (10, 20, 11, 21) and views (12,
22, 40, 41). A drawing never split is saved with its VPORT table as it was. The window lays the canvas over the current
viewport, framed in the accent, and draws the others beside it with their own views; a click in one makes it current. Each viewport
keeps its own view whichever is current (a click from tile to tile moves no view: the canvas takes the height of the tile it
comes to over the tile's own shape, not the zoom of the tile it left), and model space (tiled or untiled) is labelled
`[-][Top][2D Wireframe]`, matching AutoCAD 2021. What is selected is drawn selected in every viewport, in the selection colour, with its grips (the
first 100 objects, drawn through the same shapes and colours as on the canvas: plain squares, polyline segment-middle
bars, table stretch and grey table-breaking triangles, MTEXT width/height/corner and clip-flip triangles, and dynamic
block custom grips in `GRIPDYNCOLOR`; the hot grips of a running GRIP edit or Shift-clicked selection show hot in every
viewport while hover stays per tile); while any other command runs the grips are gone from every viewport, as from the canvas. A drawing saved with
tiles opens with them: the canvas takes the view of the current viewport (its centre and height, 12, 22 and 40, the height kept
as AutoCAD keeps it, the width following the shape of the canvas), and the others are drawn with theirs; a drawing with one viewport
still opens fitted to its extents. The other viewports are drawn again only when what they show changes (an edit, a selection,
their own view or size), not when the current viewport is panned or zoomed. Where drawing them took 50 ms or more the last time
(three other tiles over 100 000 lines take about 0.4 s), they keep their pictures after an edit and are drawn a quarter of a
second after the last edit, so that a run of edits (Undo held down, a script) costs one pass, not one for each. MOde asks `Apply viewport configuration to
[Display/Current viewport] <Display>:` and then the options again, as AutoCAD 2021's -VPORTS does; the answer is what the
Viewports dialog starts with in Apply to. 2, 3 and 4 split the current viewport whichever it is (probed in accoreconsole
from one viewport to seven: the same corners and the same viewport current in both modes), so the mode changes nothing
there. In the dialog a click in a tile of the preview picks it (framed in the accent) and Change view to gives it *Current*
or a named model view of the drawing, its name then written in the tile: OK shows each new viewport with the view given, its
centre kept and its size fitted to the tile's shape, and with *Active Model Configuration* picked the tiles as they are take
theirs, all in the one undo step. Visual Style lists the drawing's visual styles as AutoCAD's list names them (2dWireframe as
2D Wireframe; AutoCAD's own Basic, Brighten, Flat, Gouraud and the like left out; 2D Wireframe alone where the drawing has
none); the presenter draws each as 2D Wireframe. Named Viewports has Rename beside Delete: the configuration picked takes the
name typed, one undo step, refused with `Viewport configuration "Plan" already exists.` or `Invalid viewport configuration
name.`.

FILTER (`FI`) shows the Object Selection Filters dialog. Its Select Filter list is AutoCAD 2021's (read from its resources):
the kinds of object (Arc, Attribute, Block, Circle, Dimension, Hatch, Line, Polyline, Text, Viewport, Xline and the rest),
the properties (Arc Center, Arc Radius, Block Name, Block Position, Block Rotation, Circle Center, Circle Radius, Color,
Dimension Style, Elevation, Layer, Line Start, Line End, Linetype, Linetype Scale, Normal Vector, Point Position, Text
Position, Text Value, Text Style Name, Text Height, Text Rotation, Thickness, Viewport Center, Xdata ID) and the begin and
end of AND, OR, XOR and NOT groups. A line is `Object = Line`, `Layer = WALLS` (wild cards taken), `Color = 1 - Red` (300
says `Invalid Color number.`), or a test on a number or a point with its operator, `=`, `!=`, `<`, `<=`, `>` or `>=`:
`Arc Radius >= 15.0000`, and for a point the operator of each of X, Y and Z, where `*` leaves a coordinate out: `Line End
X >= 100.0000  Y * 0.0000  Z * 0.0000` passes the lines that end at X 100 or more; a rotation is in degrees. Lines outside a
group all have to hold; a group does what its name says (AND all its operands, OR one at least, XOR exactly one of two, NOT
the one), a group may hold groups, and `Apply` refuses a list that is not well formed in AutoCAD's words (`Invalid Filter
list - Begin/end clause mismatch.`, `Premature end.`, `Empty clause/bad nesting.`, `Wrong number of XOR/NOT operands.`,
`Maximum nesting exceeded.`). A filter that takes the circles whose radius is under 1: Object = Circle, Begin NOT, Circle
Radius >= 1, End NOT. Add to List, Substitute, Add Selected Object (the dialog closes while one object is picked, and its
kind, layer, colour, linetype and what belongs to its kind, an arc's centre and radius, a text's position, words, style,
height and rotation, join the list), Edit Item, Delete, Clear List, and named lists (`Null Filter name not allowed.`,
`Invalid characters in Filter name.`, `Invalid Filter name.` for `*unnamed`, `Cannot delete *unnamed Filter list.`) kept in
AutoCAD's own file, `filter.nfl`, which FILTER reads each time it starts: in the app it is `%AppData%\OpenCAD2D\filter.nfl`,
`Filter.nfl  --  Do not edit this file.` then, for each list, `:ai_lisp|NAME` with its tests as the lists of an AutoLISP `ssget`
filter (`(8 . "WALLS")`, `(-4 . ">=")` and `(40 . 15.0)`, `(-4 . "<NOT")`) and `:ai_str|NAME` with the lines as the dialog
lists them; a file that does not read says `Syntax error in Named Filter List file.  Delete filter.nfl.`
([`CadSelectionFilter.ToNfl`](xref:OpenCAD2D.CadSelectionFilter.ToNfl),
[`LoadNfl`](xref:OpenCAD2D.CadSelectionFilter.LoadNfl*)). Apply writes `Applying filter to selection.`, asks
`Select objects:`, says how many `were filtered out`, and keeps what passed as the Previous set, so the next command takes it
with P, then `Exiting filtered selection.`. Invoked transparently (`'FILTER` or `'FI`) at another command's `Select objects:`
prompt, each pick is filtered as it is made (`1 found`, then `1 was filtered out`), and what passed joins the parent selection before the parent command resumes (with no window, it writes the dialog
message and resumes the parent; invoking `'FILTER` nested inside an active `FILTER` is refused with `** That command may not be invoked transparently **`). A Text Value takes a text's words as written as well as a pattern, with the case kept and the spaces at its ends
(`room*` takes `room 2` and not `ROOM 1`), as AutoCAD 2021's selection by filter does, so Add Selected Object on the text
`ROOM #1` selects it (and `ROOM 51`, which the `#` matches); AutoLISP's `ssget` with a group 1 filter does the same. A layer,
linetype, block or style name is a pattern only, its case ignored, so `FLOOR#2` takes the objects on FLOOR32, as AutoCAD's
does. A test on a property tests the objects that have it: `Arc Radius` an arc, `Text
Height` a text or an MTEXT; AutoCAD tests any object that has the same group code, so combine a property with its Object
line as the help does. The list is that of AutoCAD's acfilterres.dll in full: MultiLine Style, Shape Position, Shape Name and
Transparency are properties too (a name or pattern for the style and the shape's name, X, Y and Z for the position, as the
others), and Material, Position Marker and the surfaces Blend, Network, Patch, Fillet, Offset and Extend are kinds of object.
Transparency is a whole number of per cent from 0 to 90, as the Properties palette says it, or ByLayer or ByBlock (below 0 in
the tests, ByLayer first), tested with `=`, `!=`, `<`, `<=`, `>` or `>=`; anything else says `Invalid Value.`; Select...
lists ByLayer, ByBlock and the per cents in use. In `filter.nfl` it is `(440 . n)`: 0 for ByLayer, 16777216 for ByBlock, and
33554432 and the floored alpha (`floor(255 * (100 - p) / 100)`, e.g. `10% -> 229`, `50% -> 127`, `90% -> 25`) otherwise.
`Thickness` covers `LINE`, `CIRCLE`, `ARC`, `TEXT`, `POINT`, `SOLID`, `LWPOLYLINE` and heavy 2D `POLYLINE`; `Elevation` matches
`LWPOLYLINE` and heavy 2D `POLYLINE` (not `HATCH`); `Normal Vector` also covers `ELLIPSE`, `SOLID`, heavy 2D `POLYLINE`,
`DIMENSION`, `LEADER`, `TOLERANCE` and planar `SPLINE` (not `MLEADER`, which carries no group `210` in AutoCAD 2021). The six surfaces AutoCAD makes by an operation are plain SURFACE objects
in AutoCAD 2021 (probed: `Surface.CreateOffsetSurface` and `CreateFilletSurface` give the DXF name SURFACE), so each of the six
kinds matches every plain SURFACE and none is told from another; Material and Position Marker match nothing the presenter
holds. The redefine prompt `A Filter with this name already exists.` is not built.

QUICKCALC (`QC`) shows the QuickCalc palette (resized down to 280 by 360, and opened where and as big as it was left), which stays open while commands run: the input, evaluated by Enter or =
against the active drawing's session (so `getvar`, `w2u`/`u2w` and AutoLISP variables use the current drawing and UCS), the
history (a line double-clicked comes back), the number pad with its memory (MC, MR, MS, M+, M-), Scientific (sin, cos, tan
as `tang`, log, 10^x, asin, acos, atan, ln, e^x, r2d, d2r, abs, rnd, trunc), Clear, Clear History, Paste value to command
line, and the buttons that pick in the drawing: Get Coordinates, Distance Between Two Points, Angle of Line Defined by Two
Points, Intersection of Two Lines Defined by Four Points, each asking `>> Enter a point:` through CAL and putting the value
into the input (refused while a command runs, `Acquiring points from the drawing area is not possible during a command`).
CAL asks `>> Expression:` (empty Enter re-prompts; Esc cancels) and writes the value as AutoCAD 2021's command line does,
whatever the units: a whole number as it is, a real number to nine significant digits (preserving genuine small values
below `1e-12` such as `1e-16` and residuals AutoCAD prints such as `0.3-0.1-0.2` = `-2.77555756e-17` and `0.1+0.2-0.3` =
`5.55111512e-17`, while exact quadrant `tang(180)`/`tang(360)` and cancelling differences such as `1-0.9-0.1` and
`10-9.9-0.1` give `0`), and a point as `x,y,z`. `1+2*3` is 7, `sqrt(16)+2` 6, `dist([0,0],[300,400])` 500, `1/3`
0.333333333, `ang([0,0],[300,400])` 53.1301024, `[100,50]+[20,30]` 120,80,0, `[1,0,0]&[0,1,0]` 0,0,1 (cross product `&`
at `*`/`/` precedence); `2^3^2` is 64 (the powers are taken from the left; `(-2)^2.0` is 4, `0^0` and `0^-1` are 0; 32-bit
integer overflow in `+`, `-`, `*` or literals reports `Integer numbers must be between 2147483647 and -2147483648`;
consecutive unary signs like `--5` are refused). Vectors accept Cartesian `[x,y,z]`, polar `[r<ang]`, cylindrical
`[r<ang,z]` (polar and cylindrical obey `ANGBASE`/`ANGDIR`), spherical `[r<ang1<ang2]`, relative `[@...]`, WCS `[*...]`,
relative WCS `[@*...]`, and bare `@` (`LASTPOINT` in the current UCS). Numbers accept feet-inches (`1'`, `1'6"`,
`1'-6"`, `1' 6"`, `1'-6-1/2"`, `1/2"`; a space before or after the dash such as `1' - 6"`, `1' -6"` or `1'- 6"` subtracts,
giving `6`, and two spaces such as `1'  6"` are refused), DMS (`45d30'15"`), radians (`1r`), grads (`100g`), surveyor bearings (`N45d30'E`, `S30dW`) and
cardinal directions `E`/`N`/`W`/`S` (0/90/180/270, always taking precedence over AutoLISP variables). Expressions read
AutoLISP integer, real and 2D/3D point variables (refusing other types with `Value of AutoLISP variable <NAME> must be a
point, real or integer`) and support top-level assignment `x=expr` into the document's AutoLISP symbol table; AutoLISP
routines can also call `(cal "expr")`. CAL asks for what the expression picks in the drawing, in the order it meets it,
preserving 3D Z / `ELEVATION` and returning coordinates in the current UCS (updating `LASTPOINT` with the 3D world point):
`cur` `>> Enter a point:`; the snap functions `end`, `ins`, `int`, `mid`, `cen`, `nea`, `nod`, `qua`, `per` and `tan` (also
with leading `_`, as `_end`) `>> Select entity for END snap:` (the point of the object picked that the snap gives, wherever
on it the pick lay: `end` the end nearest the pick, `qua` the nearest quadrant; `per` and `tan` from the last point, the
foot or touching point nearest the pick; `int` finds the crossing of two objects entering the `APERTURE`-pixel box around
the pick at the current view's scale, however far from the pick the crossing lies; an object with no such point says
`Improper type of object picked.`, a pick on nothing `No object picked.`, and the prompt comes again); `rad` `>> Select
circle, arc or polyline segment for RAD function:` (a circle, an arc, or the arc segment of a polyline nearest the pick,
whose radius it gives; a straight segment of a polyline is `Polyline arc segment must be picked.`, any other object
`Improper type of object picked.`); `nor` / `nor()` `>> Select circle, arc or polyline for NOR function:` (the unit normal
of a circle, arc or polyline in the current UCS, leaving `LASTPOINT` unchanged); and `mee`, `vee`, `vee1`, `dee` (asking
`>> Select one endpoint for <FUNC>:` / `>> Select another endpoint for <FUNC>:`, with `vee1` writing `The two picked
endpoints must be different.` and re-prompting on coincident picks) and `ille` (`>> Select one/another endpoint for
ILLE:First/Second line:`). `dist(end,end)` picks two ends. The vector functions are `vec(p1,p2)`, `vec1` (returning `0,0,0`
for coincident points), `nor(v)`, `nor(p1,p2)`, `nor(p1,p2,p3)`, `dpl(p,p1,p2)`, `dpp(p,p1,p2,p3)`, `plt(p1,p2,t)` (linear
interpolation `p1 + t*(p2 - p1)`), `pld(p1,p2,dist)`, `ilp` (distinguishing `The line is parallel to the plane` from `The
line lies on the plane`), `ang(apex,p1,p2)` (2D XY counter-clockwise 0..360 with 2D coincide checks) and
`ang(apex,p1,p2,p)` (3D with all-pair coincide checks); `abs` of a point is its length, `asin`/`acos` clamp `(1, 1.1]` as
AutoCAD 2021 does, `sqr`/`abs` return reals, `trunc` checks input range before truncating, and `cvunit(value,from,to)`
converts scalars and vectors using the shared `acad.unt`-based table (lengths including `'` and `"`, areas `sq_ft`/
`sq_inch`/`square_feet`/`acre`/`hectare`/`square foot`, volumes `cu_ft`/`cu_inch`/`cubic_feet`/`liter`/`gallon`, angles
`degree`/`radian`/`grad`, mass, time and temperature; unquoted unit words, refusing CAL keywords and `sq `/`cu ` reserved
forms as AutoCAD 2021 does). `tan` is the snap, not the
tangent of an angle (`tang`, as AutoCAD's); `app` is no function of AutoCAD 2021's CAL. A wrong expression writes `Error:`
and AutoCAD's reason (`Operators '+', '-' require operands of the same type`, `Division by 0`) and asks again. Typed as
`'CAL` at a prompt for a point, a distance or an angle, CAL runs inside the command: its prompts are written after `>>`, so
`>>>> Expression:`, nothing is written for the value, and once `Resuming LINE command.` is written the value is typed at
the prompt that was waiting, the point as `11,21,0` or the distance as `7`; Esc ends both (a nested `CAL` command writes
its result normally instead of discarding it). The calculator is [`CadCalculator`](xref:OpenCAD2D.CadCalculator).
`getvar(name)` reads a system variable of the drawing, the name as it stands, not worked out: `getvar(textsize)` 3.5, an
angle in radians (`getvar(snapang)` 0.523598776 for 30 degrees), a switch 0 or 1, a point as `x,y,z` (a point of two
coordinates with 0 for the third); `getvar(nosuchvar)` says `Unknown AutoCAD system variable NOSUCHVAR`, a text variable
`Only real, integer or point AutoCAD system variables accepted`, and anything but a name `Use GETVAR(AutoCAD_system_variable)`.
`w2u(p)` and `u2w(p)` change a point between the world and the current user coordinate system (with UCS Origin 10,20,0,
`w2u([1,2,3])` is -9,-18,3 and `u2w([1,2,3])` 11,22,3; with UCS Z 90 `w2u([1,0,0])` is 0,-1,0). `rot(p,origin,angle)` turns
a point about the line through the origin parallel to Z and `rot(p,p1ax,p2ax,angle)` about the line through two points, the
angle in degrees (`rot([1,0,0],[0,0,0],[0,1,0],90)` is 0,0,-1; a point on the axis says `The point to be rotated lies on the
axis of rotation`). `xof`, `yof` and `zof` keep one coordinate of a vector or number (`xof([1,2,3])` 1,0,0), `xyof`, `xzof`
and `yzof` keep two (`xzof([1,2,3])` 1,0,3, `yzof([1,2,3])` 0,2,3), and `rxof`, `ryof` and `rzof` give one as a real number;
each says `Function Xof requires one argument` or `requires vector argument` as AutoCAD's does. QuickCalc's Units
Conversion and Variables palette panels are not built.

QUICKPROPERTIES (`QP`) shows the Quick Properties panel near the cursor over the objects selected (asking
`Select objects:` where none are): the kind and count in its title drop-down, then the properties of that kind in the
order of AutoCAD 2021's CUIX lists (for example Color, Layer, Linetype and Length for a line; 9 rows for a circle; Dim
style, Annotative, Measurement and Text override for a dimension, with no Color or Layer except 3-point angular
dimensions (which include Color and Layer as in AutoCAD's CUIX); Layer, Name, Rotation, Annotative scale, dynamic
properties and then attributes in block order for a block reference; Color and Layer for a mixed selection or an
unknown kind, switching to a kind's own list when chosen in the title drop-down), edited in place (drop-downs, typed
boxes and check boxes) as in Properties, one undo step each. At most 12 rows show at once before the list scrolls.
When `GlobalSettings.QuickPropertiesCollapse` is on (the default, `panels.quickPropertiesCollapse`), a panel with more
rows than `GlobalSettings.QuickPropertiesMinRows` (1 to 30, 3 by default, `panels.quickPropertiesMinRows`) opens
collapsed to the first N rows with a grip at the bottom, unrolls when the mouse enters it and rolls back up 1 s after
the mouse leaves. QPMODE starts at -1, as AutoCAD 2021's does; 1 shows the panel for every selection with no command
running, 2 shows it only for kinds that have their own quick-property list (not the General fallback), 0 and below keep
it off, and Ctrl+Shift+P switches its sign, saying `<Quick Properties panel on>` or `<Quick Properties panel off>`.
QPLOCATION starts at 0 and takes 0 or 1 (`Requires 0 or 1 only.` for the rest) as AutoCAD 2021's does: 0 places the
panel by the cursor using `GlobalSettings.QuickPropertiesQuadrant` (`Top-Right`, `Top-Left`, `Bottom-Right`,
`Bottom-Left`, default `Top-Right`) and `GlobalSettings.QuickPropertiesDistance` (0 to 400 px, default 50), and 1 keeps
it at its static position (updated when dragged); either way it clamps inside the work area of the monitor the window
is on so it stays clear of the monitor edges and taskbar. The lists cannot be edited (no CUI); QPMODE and QPLOCATION
last for the session, and Drafting Settings › Quick Properties edits them alongside the placement and collapse
settings.

A dimension's picture is laid out from its style as AutoCAD 2021 lays it out: DIMTAD puts the words on the line, which
is broken about them by DIMGAP (0), above it (1, and JIS, 3), on the side away from the points measured (2) or below it
(4); DIMJUST puts them in the middle, next to an extension line or over one; and where the words and the arrowheads do
not both fit, DIMTIX, DIMSOXD, DIMATFIT and DIMTOFL say what moves outside, DIMTIH and DIMTOH whether the words stay
level. With ISO-25's sizes a dimension of 100 has its words "100" in the middle, one of 5 its words inside and its
arrowheads outside, and one of 7 its arrowheads inside and its words 3.75 past the second extension line. The arrowheads
need two lengths and two gaps between the extension lines, 6.25 with those sizes (outside at 6.24, inside at 6.26), and
words their width and a gap each side, above the line as on it. The line starts
at the back of each arrowhead, 2.5 in from its tip, but for the ticks, Dot small, Dot small blank, Integral and None,
which take no room and never move out. Words on the line (DIMTAD 0) fit between the arrowheads with two gaps each side:
"8" of opencad2d moves out of a dimension of 8. Under DIMATFIT 3 words wider than the arrowheads' room stay
inside and the arrowheads go out: "12" of opencad2d widened 1.8 times, 5.188 wide, stays between extension lines 12
apart. DIMTVP lifts the words of DIMTAD 0 by that many times their height, the line
broken about them below 0.7; a DIMGAP below nought draws a box round the words, the gap clear of them.

DIMTMOVE says where words go that the fit moves out or DIMTEDIT puts by hand. Under 0 they stand beside the line, which
DIMTEDIT moves to run through the point given, the words above it there (on it for DIMTAD 0, the line broken a gap
clear of them, and run on to a gap short of them past an end); kept level by DIMTOH past an end, they stand on a level
landing, or with none a gap past the end where the line is within 15 degrees of level, as AutoCAD 2021 draws them at 5,
10 and 15 degrees. Under 2 the fit puts them over the line, away from the
points, DIMEXE, one and a half DIMGAP and half their height out (their height more where they stand below it as they
read): "4" moved out of a dimension of 4 stands 5.9375 below the middle of its line; DIMTEDIT puts their middle at the
point. Under 1 the same place is a leader's end, the leader from the middle of the line a third as far along again, and
a landing on to the words. Words DIMTOH keeps level stand DIMEXE, half DIMGAP and their height out instead, square off
the middle of the line and level at any angle of it: that "4" 6.5625 below, and the "0.5000" of a continued dimension
of 0.5 in acad.dwt's Standard on a leader straight up from the middle to 0.4088 (Arial's 0.1838 high words, acad.dwt's Standard text style being Arial), a level
landing two gaps long on away from the line, the words a gap past it; DIMTEDIT draws a leader to words at or beyond a DIMGAP plus the larger of an arrowhead and half the words' height with DIMEXE from the line (probed over arrowheads of 1.5 to 6, words 2.5 and 4 high, gaps of 0.3 to 1.5 and DIMEXE 0 to 2.5), 3.15 with ISO-25's sizes and 4.625 with arrowheads of 4, the words starting at the point, and none to words nearer.
DIMTEDIT Left, Right and Center set the dimension's horizontal justification (`DIMJUST` override 1, 2 or 0, chosen on linear dimensions from the world X span between extension-line origins so mirrored and `-Z`-normal dimensions match AutoCAD 2021, while walking `ACAD` `DSTYLE` overrides in code/value pairs so a `1070` value of `280` such as `DIMDSEP` is kept intact) with default text placement restored (without setting a manual text position) on linear, angular, arc length, radial and diametric dimensions — and refuse ordinate dimensions with `Cannot justify text.` — while Center preserves any explicit text angle and Home resets explicit text rotation back to 0 (and resets radial/diametric leader length to 0) without clearing `DIMJUST`, matching AutoCAD 2021. Under
DIMTIH they stand level, centred on the line, which is broken about them: 6.895 in on that line. Under DIMTMOVE 1 words
put past an end of the line, on its way, have the line run on from the end to them, to the near edge of words on it and
to the far edge of words above it, a gap past each: "100" 5 wide put 20 past the end of a line 100 long has it run on to
116.875 on it and 123.125 above it.
Words that reach within an arrowhead and the gap and their width of an extension line are laid again as AutoCAD 2021 draws them: "100" of Arial (5.28 wide, 6.53 with its gaps) on a line 100 long, arrowheads 2.5. Under 0, put before the line within 5.765 of it they stand 5.765 before it, a line 2.5 long run back to them and the arrowheads inside; put exactly on the first extension line (as AutoCAD reads a point there, a point at 0 and not 0.001) they stand 5.765 past the second, the line run on 2.5 to them; put on the line between the extension lines within 5.765 of one, they stay and the arrowheads turn out on lines 2.5 long, the line running whole from one extension line to the other, broken a gap clear of the words only where that leaves some before them (3.5 in: from 0 to 0.235 and from 6.765). Words above the line, clear of the arrowheads, leave them inside. Under 1 and 2 words on the line within that reach turn the arrowheads out and leave the line whole, and words put before an end of it have the line run back to them only once they stand clear of the arrowhead's length, never a break where it would take only one end of the line. A letter the face lacks is measured as AutoCAD 2021 draws it from another font where the canvas gives no measure: U+4E2D of Arial 2.5 high is 2.7095 wide and 3.2821 high, U+2205 2.4454 and 2.6927.
Moved words are drawn by AutoCAD 2021's rules for an ordinate dimension too: DIMTEDIT runs its leader to the words, a gap
short of them on it (DIMTAD 0) or under them where they stand beside it, jogged where the point is to one side of the
feature: the point (1200, 0) measuring 1200, its words moved to (1208, 50), has
its leader up to 35.764, across 8 as it rises 5, then 5 more to 45.764; the first leg is never shorter than two
arrowheads (words moved to (1192, 15): up to 5, across, up 5 more).
Under DIMTMOVE 2 the leader stays where it ends and does not run on under the words.

The block of a dimension is written as AutoCAD 2021 writes it: every part has the colour ByBlock, or the one the style names
(DIMCLRD for the dimension line, its arrowheads and leaders, DIMCLRE for the extension lines and center marks, DIMCLRT for the
words), so a dimension given the colour red is red all over, whatever its layer. The lines have the lineweight ByBlock, or the
style's (DIMLWD, DIMLWE), and the linetype the style names, ByLayer where it names none; arrowheads and words have the lineweight
ByLayer. The definition points are ByBlock and the words begin with DIMTOLJ's alignment code (`\A1;60.00`).

Words put by hand beside a radius or a diameter, on a level landing, keep their point (group 11) when the text height, arrow
size, precision or rotation changes, and the landing runs out to them, or back toward the centre where they stand on that side of
its start. The point moves along the landing only when the standard place passes it: "R15.00" next to the start of its landing is
moved out from 6 to 11 along it at a height of 5, and stays there when the height is set back to 2.5. Words the style turns along
their line (DIMTIH or DIMTOH off) keep their point.

Level words put past a linear or aligned dimension (DIMTIH or DIMTOH on) stand on a landing too, and the dimension line runs
through its start: new words or a new height move the line, not the words' point. Words moved free of their line (DIMTMOVE 2) are
levelled by DIMTIH while they are between the extension lines and nearer the dimension line than an arrowhead, or than DIMGAP,
half their height and DIMEXE together where that is more (3.125 for words 2.5 high with a gap of 0.625 and DIMEXE 1.25); anywhere
else by DIMTOH.

DIMLINEAR asks `Specify dimension line location or\n[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:`, DIMALIGNED asks
`Specify dimension line location or\n[Mtext/Text/Angle]:` (putting `[Mtext/Text/Angle]` on a second line after both two
origins and `<select object>`), DIMRADIUS and DIMDIAMETER ask `Select arc or circle:` (repeating after an ineligible pick with `Object selected is not a circle or arc.` or quietly after a miss, as DIMJOGGED does, while DIMCENTER repeats with `No Object Found.` on a miss and DIMARC repeats `Select arc or polyline arc segment:` with `Object selected is not an arc or polyline arc segment.` or quietly after a miss) and `Specify dimension line location or [Mtext/Text/Angle]:`
on one line, and DIMANGULAR re-prompts on non-eligible picks at `Select arc, circle, line, or <specify vertex>:` (`Object selected is not a line, arc or circle.`) and `Select second line:` (silently on a `POINT`, `Object selected is not a line.` on other non-lines), exits with `Lines are parallel.` when the same line or a parallel line is picked second, and asks `Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:` on one line
(each refusing unrecognised text with `Invalid point input.`, and DIMANGULAR's `Quadrant` asking `Specify quadrant:` —
re-asking silently on invalid text or Enter — to lock the measured sector, offer that sector's angle at `Enter
dimension text <...>:`, write XDATA `ACAD_DSTYLE_DIMANGULAR_EXTENSION` (`1070 387`, `1070 1`), and place the dimension text at the chosen location), as AutoCAD 2021: `<select object>` (Enter at the first origin prompt) takes a line, the picked
segment of a light polyline (straight or arc, tied directly to the picked segment's ends), a circle (measuring its
diameter along the chosen horizontal, vertical or rotated direction for DIMLINEAR, or through the pick point for
DIMALIGNED, tied as Quadrant at each end's angle) or an arc (its chord ends), refusing any other object with
`Object selected is not a line, arc or circle.` and asking `Select object to dimension:` again. Mtext and Text ask
`Enter dimension text <measured>:` (in DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER, DIMANGULAR, DIMARC, DIMORDINATE,
DIMJOGGED and DIM, with Enter restoring the associative measurement; Text takes one typed line, Mtext opens the in-place MTEXT editor at the cursor holding `<>`, the measurement, in the style's text height and text style, and a line typed at the prompt, in a script, AutoLISP or a program, is the answer as well): lengths follow the current dimension style's
DIMLFAC (negative factors applying only in paper space), DIMLUNIT (6 as decimal), DIMDEC and DIMZIN (`<100.0000>` for a
100-long DIMLINEAR at DIMLUNIT 2 DIMDEC 4, `<250>` at DIMLFAC 2.5 DIMDEC 2 DIMZIN 8, `<8'-4.00">` at
DIMLUNIT 3 DIMDEC 2), and angles follow DIMAUNIT, DIMADEC (DIMDEC at -1) and DIMZIN (`<45>` at DIMAUNIT 0
DIMADEC 0, `<45d30'>` at DIMAUNIT 1 DIMADEC 2, `<50.00g>` at DIMAUNIT 2 DIMADEC 2, `<0.785r>` at DIMAUNIT 3
DIMADEC 3), omitting DIMPOST, DIMDSEP, DIMRND, DIMALT and prefix/degree symbols as AutoCAD 2021 does
(DIMEDIT New keeps `<<>>` before objects are selected, and QDIM has no Text option). Typing a single space (`" "`) suppresses the dimension text and leaves the dimension line unbroken; `<>` is replaced only at its first occurrence; `\X` splits the override into two texts, one above and one below the dimension line. On linear and aligned dimensions the point of the words (group 11, the grip, the point of `DIMTEDIT`) is the middle between the two, so they stand one each side of the line through it under `DIMTAD` 1 to 4 as under 0; the two are fitted, broken about, boxed and led to as one block as high as both and the gap each side of the line between them; at the end of a leader (`DIMTMOVE` 1) each line starts where the leader ends; and words turned to an angle are one text of two lines (as in AutoCAD 2021); in a UCS turned about Z the DIM commands write group 51 and lay each picture out along the UCS axes (in one turned 160 degrees, 51 is 200 and level words read at 160), as AutoCAD 2021 does; all dimension creation commands (`DIMLINEAR`, `DIMALIGNED`, `DIMRADIUS`, `DIMDIAMETER`, `DIMJOGGED`, `DIMANGULAR`, `DIMARC`, `DIMORDINATE`, `DIMCONTINUE`, `DIMBASELINE`, and `DIM` on circles/arcs) echo the plain unrounded measurement (`Dimension text = 10.0000`, without `DIMPOST`, `DIMRND`, text overrides, or `R`/diameter/degree prefixes) on the command line, and paper-space creation with negative `DIMLFAC` applies `|DIMLFAC|` to the `*D` block `MTEXT` immediately on creation. On radial, diameter and jogged dimensions (`DIMRADIUS`, `DIMDIAMETER`, `DIMJOGGED`, `QDIM` Radius/Diameter, `DIMTEDIT`, redraws and Properties `Text override`), the default `R` / Unicode `∅` (`U+2205`) diameter prefix is placed after any leading tolerance alignment code (`\A1;`/`\A2;`) and also appears on alternate units when `DIMALT` is on (unless `DIMAPOST` contains `[]`), while any `DIMPOST` containing `<>` (such as `R<>`, `L=<> mm` or `<> mm`) replaces the primary prefix and a plain suffix without `<>` (such as `mm`) keeps it; `[]` placeholders in text overrides expand alternate units alongside `<>`, matching AutoCAD 2021. Angle turns the words
(`Specify angle of dimension text:`, refusing invalid text with `Invalid Input.`), and Rotated sets the line's angle (`Specify angle of dimension line <0>:`, refusing invalid text with `Invalid Input.`):
0,0 to 100,0 rotated 30 at (50, 40) measures 86.6025. Both unfixed DIMLINEAR (base angle 0) and
Rotated (base angle R) pick between R and R + 90 degrees (mod 360) in the UCS frame turned by R: the line flips to
R + 90 when the location lies outside (or on the edge of) the origins' span along R and strictly inside their span
across R, or when the projection along R is at most 1e-6, and otherwise keeps R (0,0 to 100,0 with R 60 gives 86.6025
at 150 degrees at (50, 30) and 50 at 60 degrees at (50, 5); 0,0 to 10,0 with R 89 at (5, 5) gives 9.9985 at 179
degrees; 0,0 to 10,0.0001 with R 90 gives 10 at 180 degrees at (5, 5) and 0.0001 at 90 degrees at (20, 5); 0,0 to 10,0
with R 90 gives 10 at 180 degrees anywhere (and 10 at 0 degrees with R 270); 0,0 to 0,10 with R 0 gives 10 at 90
degrees; 0,0 to -10,10 with R 45 gives 14.1421 at 135 degrees; unfixed 0,0 to 100,50 gives 100 at 0 degrees in the
corners such as (200, 60) and 50 at 90 degrees beside the span at (150, 25)). QDIM uses the same
rule with base angle 0 except that it stays level on the X-span edge (flips only strictly outside the X span and
strictly inside the Y span: (0, 0) to (100, 50) at (100, 25) gives 100 at 0 degrees) and stores upright dimensions at 270
degrees in the UCS (normalised to [0, 360) in world space, e.g. 300 degrees in a UCS turned 30 degrees) with the same
drawn picture, stepping upright Baseline and Staggered rows outward (with Baseline snapping `datumPoint` to the first row point at or after it along the axis — clamping past the last point — then stepping left and right independently, Staggered dropping the last point of an odd count and keeping the innermost dimension centred while alternating `DIMJUST` 2 and 1 outward, `QDIM` editing and replacing selected existing linear and ordinate dimensions, remembering the last linear/ordinate mode between runs while defaulting a single circle/arc to `<Radius>`, writing `LeaderLength = 0.0` on Radius/Diameter, honouring `seTtings` `Intersection` priority for corner `DIMASSOC` ties, and writing `No objects found to dimension.` / `Invalid number of dimension points found.` / `One dimension point removed`, matching AutoCAD 2021). Explicit Horizontal and Vertical never flip,
creating a 0 dimension when the origins have zero projection along them, and drop Horizontal/Vertical/Rotated and the
line break from the prompt (`Specify dimension line location or [Mtext/Text/Angle]:`), while Rotated keeps all six
options until Horizontal or Vertical is chosen, as in AutoCAD 2021. Two origins typed or picked with no snap that holds on to an object make a dimension nothing follows, and DIMLINEAR, DIMALIGNED and 3-point DIMANGULAR say `Non-associative dimension created.` before asking the line's place (DIMASSOC 2); their origin/vertex point prompts refuse invalid text with `Invalid point input.`, and `Dimension text = ...` echoes the measured value even when overridden via `Text`/`Mtext`. `DIMEDIT` `Rotate` and `DIMTEDIT` `Angle` write `Assigning default text angle.` when given `0` (or `360`), and `DIMTEDIT` keeps prompting `Select dimension:` on non-dimensions (`Selected object is not a dimension.`) and misses (`No object selected.`), refusing invalid angle input with `Invalid Input.`. Words turned by Angle stand centred on the line whatever DIMTAD says, the line broken where their turned box
and the gap cross it: "100" 5.25 wide and 2.5 high turned 45 breaks it 2.65 each side of the middle. Turned words
fit between the extension lines by the reach of their box, grown by DIMGAP, along the line (its width over the cosine of
the turn and its height over the sine: "100" turned 30 needs 7.55, turned 60 6.56, turned 90 3.8), more than the chord the
line takes through them; with the arrowheads they need that reach or the chord and two arrowheads and gaps, whichever is
more ("12345.6789" turned 10 needs 25.8). Where they do not fit they stand outside, on the line, an arrowhead (two where the
arrowheads are out) and half the chord past the end, level with its end on a slanting line; under DIMTMOVE 1 the leader runs
square off the line to a level landing and they are turned about the middle of their start (DIMTMOVE 2 puts their middle
4.1154 up), unless half the height of their turned box, (width / 2 + gap) sin t + (height / 2 + gap) cos t, reaches twice as far as
the leader would rise (twice 4.1154 here): then AutoCAD draws no leader and no landing and their middle stands on that start ("1234567890"
18.9 wide turned 60 on a line of 5 has 9.67 against 8.23, at (3.125, 34.117); 13 digits turned 30, 8.14, keep the leader and 14, 8.62, lose
it; probed over styles of other sizes, gaps and DIMEXE: every one with a leader under 1.98 times and every one without over 2.01), and
DIMJUST 3 and 4 put them on the extension line, which is not run on. A DIMTVP that is not nought lifts them.
A DIMLINEAR of 100 at DIMSCALE 100 (0.18 sizes) with its words turned 30 has them at (154.38, 30) outside the second line, the
arrowheads in, and turned 20 at (171.185, 30). Turned words put by DIMTEDIT turn the arrowheads out where they reach within an
arrowhead and half their chord of an extension line, whatever their height, unless they are wider than the line.
Turned words put past an end of a slanting line under DIMTMOVE 0 stay at their point, and the whole dimension line, its extension
lines and arrowheads move out along its normal: AutoCAD 2021 takes the chord the line makes through the box of the words (3.3153 for
"100" turned 20 on a line at 30 degrees) level, not along the line, so the line ends that chord short of the point along x and moves
by its share across the line, the chord times the sine of the line's slope, to the side the words lie (1.6577 further out at 30
degrees, 2.0235 at 90, 1.117 at 200 for a line of 40 with the words put 8 past its end and 5 over it; the other way for a line leaning
the other way and for words before its start, where the sign follows which way the words lie in x). On a short line they stand an
arrowhead and the cosine's share of the chord past the arrowhead's end (a line of 7.2 at 30 degrees: 12.5711 along). Under DIMTMOVE 1
turned words put near an end of the line, over it or past it, where the level of their point lies beyond the level of that end,
have the shorter of two leaders: the line run on from its end to that level and a level landing back from there to a gap beyond
the words (an arrowhead long at least, the words moving out where it would be shorter), or the straight leader from the middle of
the line to their point. "100" put 8 past the end of an upright line of 40 and 5 over it has its line run on to 48 and a landing of
2.5, the words 0.765 further out; the run and the landing together (the run to the level of the point and the landing across it
over the sine of the slope) are shorter than the straight leader up to 45 across for that line (60 at 5 past the end, 36.67 at 12),
and at 13.2713 across for a line of 40 at 60 degrees with the words 8 past its end (30.987 each way), so 13 over it is run on and 14
over has the leader from the middle; 5.5 across at 30 degrees, 8.85 at 45, 17.53 at 70. Every size of the style, the distance of
the line from its points, the words' length and their angle leave the choice as it is, and the distance past the end hardly moves it.
Words over the line by less than DIMGAP and an arrowhead (or half their height and DIMEXE, whichever is more) are run on to
whatever the length of the line, on a line of 10 at 20 degrees too (the landing 2.5, the words moved in to stand at its end), so a
line of 40 at 20 degrees is run on up to 3.566 over it, where 28 degrees and more had it up to 5. A line leaning back (120 and 135
degrees) is run on as long as the level of the point is beyond its end (13 across but not 14 at 120 degrees for a line of 25).
The run is never less than an arrowhead: the level of the words 2.04 on is made 2.5 on a line at 140 degrees, and the landing and
the words move along with its end (0.459 along, 0.295 higher); the same for an upright line of 7.2 with the words 1.44 past its end,
which stand 1.06 higher. Words over the start of a long line below its level are run on backwards. The run is not for words
past an end alone: turned words put between the extension lines are run on to their level in the same way where it lies beyond
the nearer end ("100" turned 20, put 2 along a line of 40 at 30 degrees and 3 under it, has the line run on backwards 3.196
and a landing of 2.735; put 1.5 along and 1 under it, 0.116 below the level of the start, the arrowheads turn out, the run is
made the two arrowheads of their short line and the words move down 2.384 to its level, the line between the extension lines
drawn once). Turned words put within the leader's reach of the line (3.125 or less over it or under it) and not run on stand
where they were put and break the line by their chord (6.63 for "100" turned 20 on a line at 30 degrees), but centred on the
middle of what the line takes of their box (half the width and a gap along them, half the height and a gap across), not on
the foot of their point: 0.18 on for words 1 under it, 0.18 back for 1 over it, 1.69 on for 2 over and 2.37 for 2.25 over it,
where the box only grazes it, and no break where the line meets the box past its end. Where that break would take part of an
arrowhead (it starts less than 2.5 from the end) the arrowheads turn out and the line is whole, drawn twice: words 2.25 over a
line of 40 at 30 degrees and 2 along it, the break from 3.05 and the arrowheads in at 4 along. On a line too short for its arrowheads they stand out
on a line of their own, and the run starts where that line ends (two arrowheads out at least); the line between the extension lines
is then drawn twice where the leader goes from its middle and once where the line is run on (lines of 3, 5 and 6). On a level line
the words put past an end within the leader's reach are laid on the line, which is run to a gap and half their width short of them
("100" turned 20 put 8 past a line of 40 and 2 over it is centred at (48, 30), the line run on to 44.735). Turned words on the middle of a short slanting line under DIMTMOVE 1 that turn
its arrowheads out have the line between the extension lines drawn twice, as AutoCAD 2021 draws it (29 of 29 probed, none on a level
line). Words kept level by DIMTOH or DIMTIH on a slanting line fit by the same reach of their box as turned ones ("123456789" on a line
of 9 at 30 degrees reaches 10.3 and goes out on a leader square to the line), and, put out under DIMTMOVE 1, lose their leader as
turned words do where half the height of their box across the line reaches twice the leader's rise ("1234567890" on a line of 9 at 45
degrees, middle at (5.4032, 35.9041) along the line and across it). Where the line, run on, reaches the level of the leader's
knee (4.117 over the middle of the line for the style of the probes: their height, DIMEXE and half a gap) the level words are put
out to it instead of standing with no leader: the line reaches that level run = 4.117 cot s - l / 2 beyond the nearer end (4.63 for
a line of 5 at 30 degrees, 1.62 at 45, 1.35 at 120, 2.63 for a line of 9 at 30), and where that is more than nothing the line is
run on to it, an arrowhead at least (two where the arrowheads stand out on a short line of their own, so 5 for a line of 5 at 30
degrees: no more is drawn to it, and 6.13 on a line of 2 starts the run where that short line ends), and a level landing
leaves from the bend towards the side of the knee: under DIMTAD 1 as long as the words and their gaps and an arrowhead (30.394 for 14
digits), under DIMTAD 0 an arrowhead (2.5), the words starting an arrowhead and a gap along it and level with the landing under
DIMTAD 0, a gap and half their height over it under 1. The line between the extension lines is then drawn once. Where the line
never reaches the level (run below nothing: 9 digits on a line of 5 at 60 degrees, 8 at 75) there is no run and no leader, the
words stand centred where they would start, and the line between the extension lines is drawn twice where the arrowheads stand
out (tw19: 64 pictures that differed; tw32, 1 152 more of lines of 2 to 12 at 20 to 65 degrees and their mirrors). Words put out
by the fit and then turned (DIMTEDIT Angle) on a slanting line are laid the same way where their box reaches as high, with a landing
an arrowhead long whatever DIMTAD says and their middle a gap and half their width past its end, level with it ("1234567890123456"
turned 60 on a line of 5 at 30 degrees: a landing of 2.5 level with the end of the short line the arrowhead stands on, the
words centred 15.9 past its end); words turned 90 on a line at 20 degrees are laid differently and not yet. Every dimension
made writes the middle of its words (group 11) and its measurement (42), as AutoCAD writes them with its block; words the
fit puts past a leader under DIMTMOVE 1 are written by their start, level with their middle, as AutoCAD 2021 writes
them: that "0.5000" of a continued dimension of 0.5, its middle at (100.8933, 20.4088), as (100.52, 20.4088).
DIMTFILL draws a mask behind the words, the MTEXT's background 1.25 times their height, of the drawing's background for 1
and of DIMTFILLCLR for 2; DIMTXTDIRECTION, words read from right to left, turns them half round where they stand, a
level dimension's to 180 degrees and an upright one's to 270, as AutoCAD 2021 writes them into its block; under DIMTMOVE
1 a leader's words stand on the other side of their point.

Radius, diameter and angular dimensions follow the same variables. A radius of 20 with its line put 45 from the centre
has its arrowhead outside the rim, its line from the back of it on under the words, and a line from the centre to the
rim by DIMTOFL, or with DIMTOFL off the centre mark of DIMCEN (centre lines too where DIMCEN is below nought); put 8 from
the centre, the arrowhead stands inside and the line runs in past the words. Inside a small circle DIMATFIT 3 keeps the
words where they are put, no nearer the rim than two arrowheads and the gap; 0 to 2 put them in the middle of the line
where they fit, else outside past the rim next to it, however far out the line was put: "R20" put 35 out stands 8.75 from
the centre. DIMTIX puts the words outside next to the rim wherever the point was under DIMATFIT 3 (and under DIMTMOVE 1,
whatever DIMATFIT), a diameter's far arrowhead outside with them and DIMTOFL's line through, or without DIMTOFL the
centre marked; level words are decided by DIMTIH there and stand on a landing an arrowhead long: with Arial 2.5 high,
"R20" put 40 out at 30 degrees stands 28.6 out, its line from 22.5 to 32.5. Under DIMATFIT 0 to 2 (and 0 to 2 with DIMTMOVE 2)
DIMTIX keeps the words inside however tight the radius, the arrowhead going out on its short line where they leave it no
room: a radius of 5 has its line whole to the rim and the arrowhead outside, and with DIMTOFL off no line and the
centre marked. What a tight radius does with its words is decided by the room their box takes along the line, grown by
DIMGAP: its width and a gap each side along a level line ("R6" of Arial 2.5 high, 4.03 wide, takes 5.28), its height and a gap
each side along an upright one (3.80), and, where DIMTIH keeps the words level across a slanting line, the length the box
reaches along the line (6.47 at 30 degrees; the chord of the line through the box's middle, 6.10, for the larger
decisions below). Words that stand on the line (DIMTAD 0, and DIMTAD 1 and 4 kept level on a slanting line) need the chord
and an arrowhead and two gaps to stay in with the arrowhead out, and three arrowheads past the chord to keep the arrowhead in
as well: "R15" of Arial 2.5 high with DIMASZ 2.5 and DIMGAP 0.625 keeps its words in from a radius of 10.5 and its
arrowhead in from 14.74, so a radius of 12 has the arrowhead outside on its short line and its words in the middle of the
line it would have left, 4.114 out at 30 degrees. DIMATFIT 0 moves both out below the first radius, 1 keeps the words in from
the box alone (5.28 for "R6") and moves the arrowhead out until the second, 2 moves the words out and keeps the arrowhead in
from DIMASZ and two gaps, 3.75, putting the line on from the rim. Words off the line (DIMTAD 1, level on an exactly level
line) need the box alone and take the arrowhead in with them. Level words moved out stand on a landing from the rim and two
arrowheads, no more. A diameter's words on its line (DIMTAD 0) take a gap each side and, with the arrowheads inside, the
arrowheads' room too, two arrowheads and two gaps past their chord: "%%c6" 4.357 wide fits a diameter of 6 under DIMATFIT 1,
and needs 11.86 with its arrowheads in, the line through the circle broken a gap clear of it. An angle's extension lines run from DIMEXO off its points to DIMEXE past
the arc wherever that is any length: points 20 out and the arc 20.3 out give lines from 20.625 to 21.55. An angle of 60
degrees with its arc 30 from the vertex has its arc from the back of one arrowhead to the back of the other, 4.78 to
55.22 degrees, the arrowheads set along their chords; an angle of 8 degrees has its words and arrowheads outside past
its first ray, the arc run on and a line along it to the words, or under DIMTMOVE 1 and 2 over the arc, out along the
middle of its sweep: under 1 past a leader from the arc to two arrowheads beyond it (beyond the farthest point where
that is further), under 2 their middle there, or where the points lie beyond the arc where the words first fit between
the extension lines. DIMJUST 1 puts an angle's words next to its second ray, 2 next to its first. Words of an angle moved by DIMTEDIT stand
on the arc, which then runs through the point given, under DIMTMOVE 0 ("60°" moved 50 out at 30 degrees stands 51.9
out, above the arc as it reads), level past a leader from the middle of the arc under 1, and turned along the arc under
2. The arc point of an angle's words put by hand (group 10 of three points, 16 of two lines) is written two thirds of the way
round from its first ray where the point stands nearer that ray than the second as seen from the vertex (the short way round), and
a third where nearer the second: an angle of 60 degrees from 0 with its words put at 215 degrees or at 22.7 has it at 40 degrees, put
at 100 or at 35 at 20; the arc through the point itself under 0, the arc it was on under 1 and 2, and exactly between the rays
AutoCAD's choice is its own rounding. Probed with 648 pictures of angles of three points and of two lines under DIMTMOVE 0, 1 and
2 and 576 with the rays given the other way round and an angle past a half turn: 326 and 151 differing before, 4 and 17 now; the
e3 ring of 13 968 pictures at 240 out went from 3 479 differing to 40, 26 of them the words put at 210 degrees, exactly between the
rays. Those of a radius or a diameter slide along its line, which stays, to where the point falls on it under 0 and 1, and
stand at the point under 2, but under DIMTMOVE 0 and DIMATFIT 0 to 2 DIMTEDIT turns the line toward the point: "R20" of a
circle of 20 put 35 out at 30 degrees, moved to 15 out at 120 degrees, has its line at 120 degrees, its words 15 out on
it with the line whole to the arrowhead; moved 25 out they stand 28.6 out, the arrowhead outside (inside under DIMATFIT 2,
the words then 26.25 out). Under DIMATFIT 3 words moved within the room next to the rim are pushed out and written 36, those
inside held back from the rim as they are put there (15 out stands 11.25 out), group 11 the point of the line they stand by.
A radius made under 1 or 2 keeps its line through the point the circle was picked at. Words of an angle moved under
DIMTMOVE 1 or 2 onto the arc break it about them, as words in the middle of it do, and under 0 send the arrowheads outside
with the arc drawn whole where they cut into an arrowhead's room ("60°" put 6 degrees from the first ray of an angle of
60 at 35 out); under 1 their leader is drawn only past a band round the arc, whose two edges follow the direction the point lies in
from the vertex (c is the cosine of that direction: 1 level with the vertex, 0 straight above or below it) and the landing (half the
words, the gap and an arrowhead): out, the edge is a length of 1.0 to 1.3 plus 0.53 landings (c 0) rising to 1.07 (c 0.95) and 0.98
(c 1); in, it is 0.94 plus up to 2.0 more as c falls (2.0 times (1 - c) to the power 2.1) plus the landing times c. Words 2.5 high of
Arial with a gap of 0.625 ("60°" 4.92 wide, a landing of 5.58) have their edges 6.7 out and 6.5 in level with the vertex, 4.2 out and
2.9 in just off straight above it, and 6.5 out and 5.8 in at 30 degrees (the leader appears from 6.6 there); a longer landing moves
the outside edge a unit for a unit level with the vertex and half a unit above it (DIMASZ 4 puts it 8.2 out beside the vertex), and
the inside edge above it not at all; taller words narrow the inside by 0.2 a unit of height. Fitted to what AutoCAD 2021 draws over
30 000 probes of "60°" put every 0.25 to 0.5 round an angle of 60 degrees at the origin, its arc 30 out, at 20 directions or 72, in SHX
and Arial with DIMASZ 1.5 to 4, DIMTXT 1.8 to 4, DIMGAP 0.3 to 1.5 and DIMADEC 0 and 4 (a7 of 5 832 probes 101 differing down to 71,
a6 21 to 11, a5 49 to 33, a4 13 to 4; the probes of other sizes about a quarter fewer). It is a fit, not a rule: no box of the
words against the arc, the rays or the arrowheads follows both edges (an ellipse about the point, grown to the landing, differed 420
of 11 400 probes, a box 590). The band jumps where the point crosses the height of the arc's middle (15 for an arc of 30 at 30
degrees: probed every 0.1 either side of it, the leader came and went at exactly 15), and between the height of the vertex and that
height it narrows as the point rises: out by 0.18 landings, in on the left of the vertex by 0.23 and on the right wider by 0.18. Not
followed: words straight above or below the vertex get a landing under them. The fit is of DIMEXE 1.25 and DIMSCALE 1, and the
band follows both: its lengths grow with DIMSCALE, and each unit of DIMEXE past 1.25 (times the scale) moves both edges by 1.0 level
with the vertex, 1.3 at 45 degrees from it and 1.7 straight above it (a little less on the left of the vertex): DIMEXE 2.5 puts the
edges of "60°" 7.75 out and 7.75 in level with the vertex, 6.0 out and 5.0 in at 85 degrees, where 1.25 gives 6.5, 4.0 and 3.0 (6 984
probes of Arial at the arc of 30: 80 differing of 582 with DIMEXE 2.5 before, 6 now; DIMSCALE 2 69 to 25 and 0.5 37 to 7). Words exactly above or below the vertex have their band from the room of the words and a gap (0.48 a unit), of
DIMASZ and DIMEXE together (1.13 a unit) and of their height (0.09), in place of one landing: DIMASZ 4 puts its outer edge 7.75
out (6.0 with 2.5), DIMEXE 2.5 7.5 (88 of 1 552 probes differing before, 30 now). What the rule is, found on arcs of 240 out
where the curve is nearly straight: the words stay on the arc where some point of the circle has the sum of its distances to two
opposite corners of the box of the words and their landing (half the words, a gap and an arrowhead each side of the point, half
their height up and down; the diagonal that rises to the right where the point lies right of and above the arc's middle, or left
of and below it, else the one that falls) no more than twice that half width and DIMEXE. The curve of the arc is in it as AutoCAD
2021 draws it: a corner is as far from a point of the circle as its distance from the circle (its distance from the vertex less the
radius) and the chord at the radius between their directions make it, as if the circle were unrolled (the straight distance
between them is what the first form of the rule took, and it is up to 1.5 off on the side of the arc away from the middle at 30 out,
as much as 1 over the radius times the landing squared), and the diagonal is flatter by 0.7 of the sagitta of a landing, the
landing squared over the radius, up or down. AutoCAD 2021's band of "60°" is centred out of the circle by about half that sagitta
(0.6 out at 30 out, 0.37 at 45, 0.2 at 90) where the words stand above the vertex, and on it where they stand beside it, which the
straight distances had centred on it all round. The rule reads arcs of 1.3 landings out or more (7 out for "60°" of 2.5-high Arial
with a gap of 0.625 and arrowheads of 2.5, a landing of 5.58; the nearest arcs probed are 8 out, 1.4 landings of SHX's 5.83); the probes where the leader presence differed, at an angle of 60 degrees with its words put every 0.25 round it at 5 degrees'
steps, the five exact directions 30, 90, 150, 270 and 330 degrees left out: 94 of 6 499 at an arc of 38 out by the fit or the straight
rule and 19 now, 165 of 6 984 at 45 (12 styles of DIMASZ, DIMTXT, DIMGAP, DIMADEC, DIMEXE, DIMEXO and DIMSCALE) and 19 now (Arial
162 and 24), 164 and 21 at 60, 73 and 6 at 90, 28 and 6 at 240 (12 styles 47 and 10; Arial 16 and 7, 12 styles 43 and 14); along the
arc of 240 at heights from -60 to 180 the straight rule had none wrong of 3 492 and this has 1. At an arc of 30 out, where the rule
had been worse than the fit (142 wrong of 6 984, 104 of 5 670 and 183 of 6 860 against 106, 58 and 135), what was left is the
landing's sagitta (the landing squared over the radius) again, by the direction of the point: inside the circle the band is up to
0.35 of it wider than the rule near 40 and 200 degrees and up to 0.5 narrower near 100 and 260, outside it up to 0.5 wider or 0.25
narrower, which the rule takes at every 10 degrees (read between them); the band narrows as the point rises from the vertex's level to
the height of the arc's middle, by 1.6 sagittas on the left inside, 0.7 on the left outside and 0.9 on the right outside, wider by 1.0
on the right inside, times the rise over the middle's rise; and the diagonal of the box turns over at that height, the height itself
included. Both are one over the radius times the landing squared, so they move the band 0.06 at 240 out; at 30 out the leader
presence differs in 63 of 6 984 (106 by the fit; Arial 57 and 103), 29 of 5 670 (58; Arial 17 and 82) and 93 of 6 860 (130; Arial 75
and 108), and in every style of the 12 no more than by the fit (the wide words of DIMSCALE 2, which put 2.6 landings out, 14 against
23). Words exactly above or below the vertex keep their landing under them, and the words of an arc length dimension and arcs
nearer than 1.3 landings keep the fit. The correction is in full up to 16 landings out and falls off as one over the radius beyond
(the table fitted at 30 out over-corrected at 240, 43 landings out: it is 0.37 of it there), which takes the probes at 240 out from 6
to 4 differing of 6 499 (Arial 7 to 4), from 10 to 6 of 6 984 (Arial 14 to 10) and from 1 to 2 of 3 492 along it; the jump of the band
at the height of the arc's middle, in AutoCAD's pictures of an angle at 30 out, is 70 of 558 pictures differing before and 11 now (SHX;
Arial 64 and 2), the rest having been the arc point of the words (see above).
On arcs under 5.1 landings out a second table by direction, in the same units times how far the landing is over the radius past
1/5.14, and four narrowing scalars more (NearCorrections, NearNarrowing) were fitted to AutoCAD's pictures of an angle from 0 with
its arc 8, 10, 12, 14, 16 and 20 out, "60°" put every 0.25 at 36 directions (17 612 probes, 1.4 to 3.4 landings of SHX's 5.83): the
rule with the first table alone had 1 238 wrong, the fit of the nearer arcs 1 060 (293, 276, 199 and 146 at 8 to 14 out) and this 415
(154, 92, 61, 44, 39 and 25). It reaches the arcs of 30 out whose landing is longer too (DIMASZ 4, DIMGAP 1.5, DIMSCALE 2): e8 63 to
48 of 6 984 differing, aq 93 to 75 and taq 75 to 63 of 6 860.
That fit saw one landing, and lost on others (te11 24 to 26), so the second table and its scalars are fitted again across landings:
the rings of 8 to 20 out, rings 1.5 to 4.5 landings out with DIMASZ 4, DIMTXT 4 and 1.8 and DIMSCALE 2 (SHX) and with Arial 2.5 and 4
high and at DIMSCALE 2 (114 000 probes), and the arcs of 30 and 45 out. Leader presence differing from AutoCAD's pictures, before and
now: e8 48 to 37 of 6 984 (Arial 50 to 38), e11 18 to 14 (Arial 26 to 22), taq 63 to 61 of 6 860, SHX's other landings 1 590 to
1 486 and Arial's 1 029 to 951; worse: aq 75 to 78 and the rings of 8 to 20 out 413 to 432 of 17 612. The rings of DIMTXT 4 (words 4
high, arrowheads 2.5) stay about 7 per cent wrong at 1.5 landings out: no table of this form follows them. The jump of the band at the
height of an arc's middle keeps 11 of 558 pictures differing (Arial 2): a profile of the narrowing, a power of the rise, a distance
in landings instead of the share of the middle's height and a landing power each traded against aq and taq, and no rule was found.
An angle whose first ray stands elsewhere than at 0 degrees has another band: AutoCAD 2021 draws the leader of "60°" round an angle
from 30 to 90 degrees up to 2.5 sooner or later than round one from 0 on the same directions (inside the circle near the arc's middle
and mirrored, 1 to 2.5 wider on some directions, 0.5 to 1.75 narrower on others, in blocks that are the same over several first rays and
change between 15 degrees' steps). OrientedCorrections holds the table of ArcCorrections for the first ray at every 15 degrees from 15 to
345, fitted to 79 000 probes of "60°" put every 0.25 at 36 directions round angles of 60 degrees at 30 out; the rows are read linearly
between the first rays, and the first ray of an angle of 60 degrees is the one it is read by. The probes
wrong: 709 of 36 278 (first rays at 30 to 330 degrees) are 27 now; 741 of 42 874 (first rays at 15 degrees' steps from 0) are 43; read
from the first rays of 30 degrees' steps only, the 15 between them had 731 of 39 576 and have 275, so a first ray between two of 15
is read about that well; and at 60 out (first rays at 30, 120, 210 and 300), 161 of 13 192 and 81.
An angle of another size is read as the angle of 60 degrees with the same middle, that is by the direction of its middle less 30
degrees (the first ray itself where it is 60 wide): "30°", "90°", "120°" and "150°" put every 0.25 at 36 directions round angles of
those sizes from 0, 45, 90, ... 315 degrees, their arc 30 out (26 384 probes of each size), had 188, 208, 722 and 848 probes wrong
read by the first ray and have 13, 25, 349 and 380 read by the middle (by the second ray 192, 187, 616 and 838; an index moved a
twentieth of the sweep's excess over 60 degrees from the middle leaves 44 to 59 wrong at 30 and 90 degrees, so the middle is
the index, not near it). The 1.4 per cent left at 120 and 150 degrees is the words' width, not the angle: "120°" (7.08 wide, 4
characters) put round an angle of 60 degrees has 371 of 25 481 wrong where "60°" has 27 of 36 278, so the band of words of other
widths than "60°" was still the table of the narrow words (see the next paragraph). The pictures differing from AutoCAD's of
the angles of two lines and three points given the other way round and reflex (p2) are 17 of 576 before and 6 now.
Words wider or narrower than "60°" have another band: AutoCAD 2021's edges for "120°" lie 0.5 to 1.0 farther out and 0 to 1.0
farther in than for "60°" on the same directions and the same first rays (the same on every first ray outside the circle, in
blocks of first rays inside), and the rule's own scaling by the words' width (the landing's sagitta, room squared over the radius)
over-corrected some directions so far that words 8 wide had a leader on the circle itself. The sagitta is now the landing of
"60°" in the same style times the words' landing over the radius, which is the same where the words are "60°", and WidthCorrections
adds a table by direction (inside and outside the circle, 36 directions, the same for every first ray) at nodes of how far the
words' landing is over that of "60°" as a share of it: "6°" 0.18 under it, and "120°", "60.0°", "60.00°", "60.000°", "60.0000°" and
"60.000000°" 0.14, 0.29, 0.46, 0.64, 0.82 and 1.18 over it, read linearly between the nodes and held beyond them, fitted together
for SHX and Arial to 270 000 probes of an angle of 60 degrees from 0, 45, ... 315 degrees with its arc 30 out (words put every 0.25 at
36 directions, from 7 in to 16 out) and to the "60.0000°" probes of the arcs of 30, 45, 60 and 240 out. The probes wrong before and
now (SHX, then Arial): "6°" 141 and 182 to 94 and 70, "120°" 373 and 255 to 217 and 168, "60.0°" 666 and 469 to 309 and 245,
"60.00°" 858 and 767 to 411 and 362, "60.000°" 1 218 and 998 to 560 and 469, "60.0000°" 2 127 and 1 491 to 788 and 606,
"60.000000°" (first rays 0, 90, 180 and 270) 1 771 and 1 379 to 505 and 445. A table fitted to four first rays took the other four
from 138 to 84 of 13 192, so a first ray between those probed is read about as well; a table by the direction from the arc's middle,
or one for each first ray, took what it was fitted to lower and the first rays held out back up (106 of 13 192).
The sum is held to 0.04 less than twice the half width and DIMEXE, which is where AutoCAD's edges lay between probes 0.25 apart.
A radius or a diameter put inside under 1 keeps its words as DIMATFIT 3 does, whatever DIMATFIT; under 2, words on its line over a
radius's centre or over the rim, from inside or out (a diameter's from the back of its arrowhead in), put the arrowheads
outside, pointing in, each on a line an arrowhead long, and DIMTOFL runs the line whole from the centre, or the far rim,
to the rim, else DIMCEN marks the centre: "R20" put 1 out under ISO-25, and in acad.dwt's Standard "R20" put 19.4 to
20.6 out. Put 8 out they leave the arrowhead inside and the line broken about them. DIMTIH keeps words put under 2 level,
inside the circle or out, whatever DIMTOH says, and the line is broken where it runs through their box grown by DIMGAP:
"R20" of Arial 0.18 high put 10 out at 30 degrees breaks it from 9.636 to 10.364. Level words stand on a slanting line
wherever it runs through that box, further off it than half their height, and the break is centred on the middle of what
the line takes of the box, not on the foot of their middle: "%%c40" of Arial put at (-1.5, 2.598), 3 off a diameter picked
at 30 degrees through the centre, breaks it from -2 to 5.88 along it (middle 1.94), and the same put 4 off leaves it
whole. Words behind the centre of a radius leave the arrowhead inside and the line whole unless their box takes the line
to the centre or past it and the stretch it takes starts within an arrowhead and a half of the centre, or the point of the words
is within two arrowheads of the centre (the box taking the line to the centre at least): "R8" put at (-3.531, -0.884) of a circle picked at 30 degrees (3.5 behind the centre along the line, 1 off it) stays
inside, put 2 behind and 1 off it pushes the arrowhead out; "R20" put 4 behind it on its line (the box takes the line to 0.25 short
of the centre) stays inside, put 2.5 behind and 3 across it (0.066 short) too, and put 4 along and 3 across it (5.0 from the centre,
the box taking the line from 5.4) pushes it out, which put 5 along and 3 across (5.83) does not (r6 8 differing down to 0, d3 7
and td3 6 of 760 down to 0). Words outside kept level on a line
within 15 degrees of level stand on no landing of their own, a gap past the end of the line, as on a linear dimension.
Level words under DIMTAD 1 and 4 put past the rim stand on their landing of an arrowhead, the words on it, as they do under
DIMTAD 0, or above a landing of their own, by how they fit the line (the radius, or the diameter) as DIMATFIT 3 fits them: they
stand on the landing where the line is longer than the room their box reaches along it, but the arrowheads do not take their
place (the line is not longer than an arrowhead and two gaps for a radius, two arrowheads and two gaps for a diameter) and the
words and the arrowheads do not both fit (the line is not longer than the chord through the box and those); where the arrowheads
fit and are the larger of the two, a tie going to them, the words stand above their own landing, as they do where both fit. A line
within 15 degrees of upright is no exception, and a diameter is decided like a radius: "R8" put 10.4 out at 30 degrees under
DIMATFIT 3 stands on a landing from 13 out, 16.402 along; with Arial 2.5 high, DIMASZ 2.5 and DIMGAP 0.625 "R8" at 60 degrees
stands on its landing and "R10" at 45 above one 6.59 long, "R5" at 85 on its landing, "%%c6" at 90 on it and "%%c7" above one
4.98 long, "%%c10" at 45 on it and "%%c12" above one 6.9 long (of these sizes a diameter of 14 or more never stands on it; td2, 924
diameters and radii by 21 angles, 166 differing down to 8, and 0 with the points rounded to six decimals as AutoCAD was given
them; with the SHX font 156 down to 12 and 8, the ties of "R6" and "R7" straight up falling either way); a radius picked at 30 degrees under DIMTMOVE 1 with level words, the point put 150 degrees round, has its line
run on through the centre to the height of the point and the words stand level there, group 11 the end of the line.
Level words under DIMTAD 1 and 4 put inside a radius or a diameter under DIMATFIT 3 keep to the line, level with a landing an
arrowhead long, only where it has the room: two arrowheads, 0.3 of an arrowhead more as the line leans from upright (over its
first 22 degrees), 1.125 of the words' height on a line that runs down and, as the line leans, the width of the words times the
cosine of its angle from level (0.3 plus 0.65 of the cosine more, 0.4 on a line that runs down) and a gap times the cosine and a
quarter; a diameter has its whole length. Else they stand above (DIMTAD 4: below) a landing an arrowhead, a gap and the words
long, at the same place along it: "R8" put 4 out at 30 degrees has its landing from 2.598 to -4.563 (7.161) and the words 1.9
above it at -2.545, at 60 degrees the landing 2.5 long and the words on it. Within 15 degrees of level only the arrowheads and the
height count, and the landing is the words and a gap long. Under DIMTMOVE 1 words put behind the centre of a radius (or outside
the circle and behind it, for a diameter) stand above a landing of the words and a gap, as past the rim. Fitted over the 17 000
pictures of "R5" to "R55.5555" put at half the radius, with DIMASZ 1.5 to 4, DIMGAP 0.3 to 1.5 and DIMTXT 1.8 to 3.5, at 20 to 340
degrees (those that differed from AutoCAD's: 34 of 1 292 before, 19 now; 216 of 6 438 and 80; 554 of 9 460 and 140; the width and a
gap times the cosine had asked wide words on steep lines too much room). A line of exactly two arrowheads does not
keep them (a radius of 5 under DIMASZ 2.5 or of 8 under DIMASZ 4 put at half the radius 10, 170, 190 and 350 degrees left them
off 14 times of 16; the other two are float noise in AutoCAD). Not followed: a diameter of 6 put out at 1.6 times its radius
keeps its words on the line at steep angles (80 to 100, 260 to 280), as diameters of 4 to 12 do in windows of angle that
no one rule fits (d2 of 924 probes: 156 differing).
Words of a jogged radius whose box (grown by the gap) straddles the rim leave the line a box all on their own side of their
point, not about it: "R20" of a circle of 20 with its centre drawn 100 below, put 32 out at 30 degrees, stands 21.795 out
and has the line gone from 21.795 to 29.295, not from 18.045 to 25.545; put inside, 18.2 out, the line is gone from 10.7
to 18.2. Words exactly on the rim count as inside it: they stay at their point and the box goes to the inside (j2 16 of 16).
Words put past the rim but within the room of the arrowhead stand where the fit would put them: of a radius or a diameter
under DIMATFIT 3 (and 0 to 2 for a diameter, as for a radius) they stand no nearer the rim than two arrowheads, the gap and
half their width, or two arrowheads where DIMTOH keeps them level on a landing: "R20.0000" of Arial put 20.2 out from a
circle of 20 in acad.dwt's Standard stands 20.979 out whether it was put 20.2, 20.5 or 20.9 out, and put 21 out stands at the
point. A point on the rim is outside it. Under DIMTMOVE 2 words on a radius's line put over its centre push the
arrowheads out when their near end is within an arrowhead of the centre. On a line exactly level the words DIMTOH or DIMTIH
keep level are the words that stand along it, with no landing; on an exactly upright line the landing runs left where the
line runs down and right where it runs up, outside the rim and in: "R20" put 25 out straight down has its landing from
(-0.18, -25) to (0, -25) and its words' middle at (-0.7994, -25). A linear or aligned dimension whose points run straight
down does the same for level words outside its line.
A radius or a diameter records its words (group 11) as AutoCAD 2021 does: under DIMTMOVE 1 and 2 by the point they were
put at, under 0 by the point of the line or landing they stand by, their middle without DIMTAD's lift: "R20" put 40 out
at 30 degrees under DIMTAD 1 writes (34.641, 20), its middle 0.18 above the line.
A radius or a diameter is written with a leader of nought (group 40) and, where its words stand at the point it was put
at, as one put by hand: group 70 of 164 for a radius and 163 for a diameter (flag 128), group 11 the point they were put
at. Where the fit or the room next to the rim put them, group 70 is 36 and 35 and group 11 the middle of the words as
laid out. That is DIMATFIT 0 to 2 under DIMTMOVE 0, DIMTIX, and a point put past the rim within the room of an arrowhead
(DIMTMOVE 0 or 1): in acad.dwt's Standard with DIMTAD 1, "R20" of a circle of 20 about the origin put at (35, 12) writes
164 and (35, 12) under DIMATFIT 3, 36 and (9.3153, 3.3861) under DIMATFIT 0, and put at (20.3, 0.1) writes 36 and
(20.9782, 0.2852). AutoCAD's own regeneration of such a file keeps the words where they stand, as the presenter draws
them. DIMTEDIT's Home on a radius or a diameter writes 36 and a leader of nought, and sets the words as DIMRADIUS does
for a point on the rim.
A radius or a diameter that another writer recorded with its words at their default place and a leader above nought is
drawn the same way, the leader and the words of its block ignored, as AutoCAD 2021 draws it on MOVE: group 40 of 12 and
group 11 at (600, 200) on a radius of 30 at DIMSCALE 50 give the words at the fit's place (y 71.466) and a leader of
nought, and the same after a move of 10 and one back. Drawn again with no edit, at one scale or at each scale of an
annotative one, the words stay where the first drawing put them. The record keeps its leader (group 40) as it was
written, where AutoCAD's MOVE writes nought; nothing reads it for the layout.
Level words (DIMTAD 1 or 4) off a line that runs down keep the room of one more line of words, their height, past two
arrowheads, outside the rim and in: "R20" of Arial 0.18 high, a circle of 20, put 20.3 out straight down has its landing
20.5438 out, not 20.36, and put 19.6 out 19.4562. Level words on a line within 15 degrees of level (but not exactly
15 or exactly level), inside as outside, have no landing: "R20" put 14 out at 3 degrees in a circle of 20 about the
origin, DIMTIH on, DIMTAD 0, has its line end at the point itself, (13.9808, 0.7327), which is group 11, and its words'
middle (13.3614, 0.7327), a gap and half their width past it.
The words are measured in the font of the dimension's text style, laid out as the canvas lays out an MTEXT, as AutoCAD
measures them: "R20" of arial.ttf 2.5 high is 5.965 wide and 2.553 high, "100" of opencad2d 4.5 wide and widened 1.5
times 6.75. A TrueType font is read from the Fonts folders of Windows (including its bold and italic faces, so `"100.0000"`
at height 2.5 in Arial measures 14.0194 regular, 14.1183 bold and 14.0825 italic as in AutoCAD 2021), an SHX font where the
fonts set on the document find it, the canvas's own opencad2d wherever fonts are on; the style's width factor and oblique
angle count. An SHX
letter is measured as AutoCAD measures its ink: an arc of less than a half circle reaches the rectangle of its chord
and of the line along it touching the arc, a longer one the square about its circle, so that isocp.shx's 3 is 0.441421
of the height wide where its strokes are 0.4; where the pen is put down counts though it moves no further (monotxt.shx's
1, half the height wide); ink left of the pen, as italic.shx's f, does not count. Words whose ink has no width, as "I"
of isocp.shx, are nought wide; words of a font not found take 0.7 of their height a letter. DIMARC (DAR) dimensions the
length of an arc: below 90 degrees of sweep its extension lines run along the middle of the arc, from 90 up from the
centre; the arc symbol stands before the words (DIMARCSYM 0), over them (1) or nowhere (2); Partial measures between two
points of the arc, and Leader, offered past 90 degrees, draws a leader from the words' arc to the arc measured. A point
in the sector the arc does not sweep dimensions the rest of its circle, and a point on the arc's centre (such as `CEN`
osnap) likewise dimensions the rest of its circle for sweeps under 180 degrees while keeping sweeps of 180 degrees or
more (e.g. a 0–90 or 45–135 arc of radius 10 placed on its centre measures 47.1239, whereas a 0–270 arc keeps 47.1239),
matching AutoCAD 2021. The arc segment of a polyline is dimensioned as an
arc, picked on the segment (a straight one, or one with no pick on an arc, is "Object selected is not an arc or polyline
arc segment."). The dimension's arc point (group 10) is a third of the way along where the arc measured is from the centre
out, and two thirds where the words do not fit between the extension lines (the same for an angle of three points or of two
lines): the arc of 50 from 10 to 40 degrees put 70 out, below 90 degrees, has it a third of the way between where its
extension lines meet its arc, at 21.45 degrees, not at 20; an angle of 20 degrees at radius 1 in text 0.18 high, its arc put
1.2 out, has its words outside and its arc point at 13.33 degrees, where one of 40 degrees has it at 13.33 too, a third of 40.
An arc length dimension has it on the far side from its words: two thirds of the way for words nearer its first end than its
middle (outside past the first end, DIMJUST 0 and 2; beside the first ray, DIMJUST 2), a third for words in the middle or
nearer the second end (outside past the second end, DIMJUST 1; beside the second ray, DIMJUST 1). The arc of 3 through 10
degrees put 3.6 out has it at 3.61 degrees for DIMJUST 1 and at 6.39 for DIMJUST 0 and 2. Redrawing an arc length
dimension whose text is at its default position (`-DIMSTYLE Apply`, `DIMOVERRIDE`, `DIMTEDIT` Left/Right/Center), or an
angular one under `-DIMSTYLE Apply`, updates group 10 between one third and two thirds whenever the fit changes (manually
moved text and grip-placed arc points stay where they are). Under `DIMTIX`, an arc length dimension with its words on the
arc keeps its arrowheads inside unless they do not fit between the extension lines or an on-arc text break cuts into
them, and `DIMSOXD` drops them only when they are pushed outside; with its words above the arc (DIMTAD 1, DIMTIH 0) it
keeps them inside even when they do not fit, and `DIMSOXD` drops them.
Words kept level (DIMTIH) fit by what they take of the arc where it runs through their middle: their width (with the arc
symbol and two gaps) times the sine of the direction of the arc's middle, plus their height (and two gaps) times its cosine,
plus a gap at either end of the arc; the arc of 10 put 12 out takes its level words from a chord of 0.57 at 1.6 degrees to
1.43 at 92 (to 0.01 where AutoCAD stops at 0.02), so the arc of 3 through 20 degrees from 10 (a chord of 1.04) keeps its words
"1.0472" between its extension lines, an arrowhead outside each end. An angle of three points fits its level words so too (rays
10 long, the arc 12 out, chords of 0.2 to 1.6: every one of 432 pictures as AutoCAD draws it), and the arc symbol over the words
(DIMARCSYM 1) adds 0.3 of their height, the arc taken out above them as far as the symbol stands. What they are fitted against
is the chord and a third of what the arc has beyond it, which counts from wide sweeps on; with both arrowheads it is what is left
of the sweep once each arrowhead has taken its turn of the arc: the arc of 1 through 135 degrees from 10 (no symbol) keeps its
words and both arrowheads between its extension lines when dimensioned from 0.695 out, the words alone, the arrowheads outside,
from 0.58 to there. Where words and arrowheads each fit but not both, the ones that take more stay between the rays: arcs of 10
put 12 out under DIMASZ 0.5 keep the arrowheads between the rays for chords of 1.0 to 1.8 (the words "2" outside), the words
alone from 1.85, and both from 1.95; and with the arc symbol before them, aligned words need 0.15 more than the room both
take (0.85 of their height; level words the same, but only where the arc's middle points within a window about the vertical, 75 to 102
degrees or 259 to 288 for "1.0472" and its symbol, 64 to 114 for a single digit and its symbol, the symbol then lying along the
chord: arcs of 10 put 12 out, DIMASZ 0.36, take words and both arrowheads from a chord of 2.35 from 70 degrees, 2.22 from 66 and
from 96; the same window holds for DIMDEC 2, 3 and 6, the symbol and a box of 1.01, 1.13 and 1.51). On sweeps from 90 to 115 degrees
it is still wanted, the window moved down to smaller directions of the arc's middle by 0.214 degrees for each degree of sweep from 13,
0.2475 of the words' height at 100 degrees and less as the sweep widens, the whole 0.45 within 5 degrees of the window's edges (0.45,
fitted with the put distance by 0.02, was too much for the middle of it; by 0.01 the arc of 1 from 25 degrees through 98 puts both
arrowheads between the rays from 1.16 and through 100 from 1.14):
the arc of 1 through 100 degrees from 10 put 1.12 out (DIMARCSYM 0) has its
arrowheads outside, from 1.14 between the rays, where the words alone gave 1.09. On sweeps from 100 to 165 degrees the symbol takes more room as the sweep widens, by the
words' height (0.09 of it at 100 degrees, 0.24 at 150, 0.32 at 165, scaling with the text) and the sine of the direction of the arc's middle (the arc of 1 through 150 degrees from 10 keeps
"2.6180" with the symbol between its rays from 0.70 out, not from 0.68); the height counts for more by 4.3 units for each unit DIMGAP is short of half the
text's height (and for less for each unit past it), DIMASZ taking no part: the arc of 1 through 120 degrees from 10 keeps its words in from 1.34 out for text 0.36 and
DIMGAP 0.045, from 1.01 out for text 0.18 and DIMGAP 0.18. Level words outside stand past the first end of the arc
(the second for DIMJUST 1), to the right where the arc, a third of the way round, stands above the horizontal and to the left where it
stands below it, the room of the arc symbol between the landing and them whichever side (the arc of 1 through 179.99 degrees put 0.45
out has its words to the left from 170 degrees, where the end points up but the arc a third along has dropped, and to the right from
350); the words of an angle run right where its arc point, two thirds round, stands more than 0.05 above the vertex, else left.
Words between the extension lines under DIMJUST 1 and 2 of an arc length dimension stand an arrowhead and a gap from their
ray, then half of what the fit asked for (aligned words above or below the arc leave no gaps round them), along the arc, past
the middle where the arc is short: level words of 2.0944 and the symbol, on the arc of 3 through 40 degrees from 10 put 3.6
out, stand 3.0088 from the centre across and 1.9766 up for DIMJUST 1, to 0.001 as AutoCAD (before, 0.013 off). AutoCAD lays the
arrowhead and the half of the words next to it by chords, not arcs, so the words stand a cube of each over 24 radii squared further
along (0.00125 for the arc of 3 through 40 degrees put 2.4 out, DIMJUST 1, aligned words with the symbol: 0.63 for their half, 0.18
for the arrowhead): 76 of 216 and 280 of 384 such pictures differed, now 18 and 4. Where the break of the arc about such words
reaches an arrowhead's room, both arrowheads go outside and the arc is not drawn: "4.1888" level by the second ray of the arc of 3
through 80 degrees from 10 put 1.8 out, DIMJUST 1, has them outside, as at 85 and 90, but between the rays at 75, the break ending 2.9
degrees short of the arrowhead's back. Aligned, such words read as the middle of the arc reads, not by their own tangent: the arc of 3
through 70 degrees from 135 put 1.8 out has "3.6652" by the second ray turned 96 degrees, where the tangent there at 276 would read
upright.
A dimension put on its arc has its extension lines run in from the ends where two arrowheads fit between them, out where they
do not, and one scaled until its arc point is nearer the centre than the arc is, as AutoCAD 2021 keeps the arc moved in,
is measured on that arc (the arc of 1 through 20 degrees put 1.2 out and scaled by 5 reads 1.7453, not the rest of the circle).
A sweep counts as 90 degrees, and its extension lines run from the centre, from a millionth of a radian short of it (an arc of 1
from 0 to 1.570796 radians, put 0.8 out, has its arc point at 30 degrees on the circle of 0.8, the point (0.6928, 0.4); one
to 1.5707952268, a tenth of a millionth further short, moves its arc in along the middle and has it at (0.7246, 0.3586)).
An arc of more than half a circle (from a thousandth of a millionth of a radian short of 180 degrees; one that starts at 0 degrees,
from 5 millionths over, as AutoCAD keeps that as under half a circle until then) is laid out another way. Level words outside
still stand past the first end, but run out the other way, to the right where the arc a third of the way round stands below the
horizontal and to the left where it stands above, and the arc point is a third of the way round, never two thirds: the arc of 1
through 180.0001 degrees put 0.45 out, no symbol, has from 140 degrees its words at (0.4397, 0.4012) and its arc point at (-0.4229,
-0.1539), from 20 degrees its words at (-0.1942, -0.0241), where one of 179.99 degrees has them the other way. The words stay in,
between the rays or not, once the arc beyond the half circle is two gaps long, whatever they, the arrowheads or the symbol take
(radius times the sweep past 180 degrees, 2.005 DIMGAP: the arc of 1 from 0 through 210 degrees has "3.6652" outside at 0.3 and in the
middle of the arc from 0.35, where 0.35 times 30 degrees is 0.18; DIMGAP 0.18 moves it to 0.7, text 0.36 and DIMASZ 0.36 leave it),
and both arrowheads with them once it is two gaps and two arrowheads long (through 270 degrees from 0.35 out, where the room between
the rays gave 0.42). Level words outside take the arrowheads out with them where the box of the words (the symbol before them
counted, no gap) comes within 0.9 gaps of an arrowhead that would stand in, and the arc's middle, to the half turn, points from
a direction on: 101.5 degrees for a box (the words, the symbol and two gaps) 0.93 wide, 30 degrees less for each unit wider and 40
more for each unit the radius is past 0.3 (in text heights, scaled with the text; not below 100.2 up to 185 degrees of sweep): the arc of 1 through 181 degrees put 0.45 out has
its arrowheads outside from 20 to 30 degrees from the horizontal, in at 10 and 40, with the symbol from 10 to 30. The landing is then
as with them in, an arrowhead along the arc from the first end, not two: from 20 degrees put 0.3 out, no symbol, the words stand at
(-0.353, -0.0772). Not as AutoCAD yet: the arc point of aligned words outside such an arc, which is a third of the way round near the
arc and two thirds a few hundredths further out (from 0.32 at 181 degrees to 0.37 at 200).
Aligned words past the half circle fit what they take against the room a little differently from the arc, by the width of the words
and DIMGAP (and with the symbol, DIMASZ): the arc of 1 from 0 through 200 degrees with the symbol before the words (DIMARCSYM 0)
takes its arrowheads in with them from 0.65 out, not from 0.67, and without the symbol it takes its words in from 0.47, not from
0.45, and its arrowheads from 0.50 (sweeps to 230 degrees, text 0.18 and 0.36, DIMASZ 0.18 and 0.36, DIMGAP 0.09 and 0.18; one step
of 0.01 in the put distance off now and then). The words by a ray (DIMJUST 1 and 2) on arcs of 90 to 140 degrees take their
arrowheads in as much sooner: aligned from 0.93 out on the arc of 1 from 10 through 130 degrees, level ones (DIMJUST 1) from 0.95,
where they took 0.94 and 0.96. Not as AutoCAD yet: where the arrowheads go outside with level words outside (the lower edge of the
window, which the text, the gap, the arrowhead and the sweep all move by a few degrees), the words in by the room of level words on
arcs of 90 to 140 degrees by a step, and the words by a ray at 210 degrees and more standing a few thousandths off.
Level words off the arc (DIMTAD 2 and 3) fit by the same box without the gap at either end of the arc: their width, the symbol
before them and two gaps times the sine of the direction of the arc's middle, plus their height, the symbol over them and two
gaps times its cosine (an arc of 10 from 15 degrees put 12 out, DIMTAD 2, takes its words "0.6400" between its extension lines
from a chord of 0.64, not 0.6); they stand with the symbol clear of the arc too, half the room of the symbol before them
further out along the sine and half of what is over them along the cosine, 0.165 further out at 4 degrees for the symbol before
them. An angle of three points fits them so too. A dimension moved in along the middle of its arc and followed through a scale
reads its distance from the arc point it holds and the radius the arc has come to: the arc of 1 through 80 degrees from 10 put
0.8 out has its arc point 0.8264 from the centre after a scale by 1.5 (0.8346 on the first radius) and 0.8067 after one by 0.1,
the radius of the point it held, not 0.8.
DIMORDINATE
(DOR) measures a point from the origin of the UCS along X where its leader runs up or down, along Y where it runs aside:
(300, 40) with its leader ending at (310, 80) is an X datum of 300, the leader jogged two arrowheads before its end; both point prompts refuse unrecognised text with `Invalid point input.`, and an unsnapped feature point writes `Non-associative dimension created.` under `DIMASSOC 2`.
Under DIMFXLON its first leg runs DIMFXL up to the jog, no nearer the point than DIMEXO: a jog at 30 and DIMFXL 10 start
it at 20.
DIMCONTINUE, DIMBASELINE and QDIM's Ordinate go on from an ordinate dimension, each leader ending level with the last.
DIMJOGLINE (DJL) puts a jog in the line of a linear dimension (including mirrored `-Z` rotated dimensions with oblique extension lines, projecting both picked and default jogs onto the mirrored dimension line), kept as AutoCAD keeps it (`ACAD_DSTYLE_DIMJAG_POSITION`, flag `3` for a picked point and `1` for Enter on a fresh dimension) and
drawn 1.5 times the height of the words; Remove clears bit 0 (`3 -> 2`, `1 -> 0`) while keeping the saved `1010` jog position so adding the jog back with Enter restores that position, and picking a non-linear entity reports `Object selected is not a linear dimension.` and re-prompts (while Remove on a linear dimension without an active jog re-prompts `Select jog to remove:`). DIMEDIT Oblique slants the extension lines of a linear or
an aligned dimension to the angle typed, from the x axis, and keeps it as AutoCAD 2021 keeps it, from the dimension line
(group 52, Oblique): 60 typed for a dimension rotated 30 is kept as 30, for an aligned one from (0, 100) to (100, 150) as
33.435, and -30 for a level one as 330; on a mirrored `-Z` dimension the typed angle turns clockwise around the flipped
normal (so 60 typed in the world UCS for a 150-degree rotated `-Z` dimension stores 210 and draws extension lines at
-60 / 120 degrees), perpendicular or parallel obliquing angles clear group 52 to 0, and pressing Enter at
`Enter obliquing angle (press ENTER for none):` leaves the existing oblique angle unchanged. DIMSPACE keeps prompting `Select base dimension:` when given a non-dimension (`Selected object is not a dimension.`), accepts any dimension as the base (printing `Ignoring unsupported dimension type.` after the spacing value when the base or any selected dimension is a radial or ordinate dimension and spacing remaining linear/angular ones from the first supported one, or exiting with `Invalid Input.` when the selection leaves no supported dimension to space), and re-prompts `Enter value or [Auto] <Auto>:` on negative values (`Invalid spacing value, spacing value cannot be negative.`). DIMBREAK keeps its breaks as AutoCAD 2021 keeps them (reporting `Selected object is not a dimension or multileader.` and re-prompting when the first pick is neither a dimension nor a multileader, and preserving each split line's linetype), a BREAKDATA under
ACAD_BREAKDATA in the dimension's extension dictionary: Auto one break for each object whose box meets the dimension's,
whether it crosses a line of it or not, the newest first, naming
it (the object naming the BREAKDATA among its reactors), Manual the two points picked and the line they break (0 and 1
the extension lines, 3 the dimension line); Remove takes it out. Where the style keeps no break size, a break is 0.125
wide, or 3.75 in a drawing of MEASUREMENT 1, times DIMSCALE (0.25 at a scale of 2, 0.0625 at 0.5), as AutoCAD 2021 breaks it.
Auto breaks at lines, polylines, circles, arcs, ellipses, splines, xlines and rays, the lines followed as straight pieces where
they are curves, and at TEXT and MTEXT over the whole box the words are drawn in, the break size beyond it each side (words
turned 45 degrees at (-3, -21), 15.83 by 2.5, break a vertical line at x = 0 from -18.0625 to -14.4020, the stretch inside the
turned box, not that of the box they would fill upright), and at each shape of a block reference in its place, as AutoCAD 2021
does, not over the block's box (a rectangle block 6 by 4 held at (-3, -12) breaks the line at -12 and at -8, one scaled by 2
at -12 and -4, one turned 30 degrees at -10.2679 and -5.6491); a hatch is no cutter, only its boundary where that is drawn; a line
that only touches a dimension line with its end breaks it as well, and one lying along it does not. A dimension drawn anew, by DIMEDIT, a change of its
style or a grip, is broken again where it keeps breaks, whether DIMBREAK here or AutoCAD broke it, and AutoCAD 2021 opening
the drawing breaks it again from what the presenter kept: a dimension broken here by hand from (20, -130) to (30, -130),
given new words in AutoCAD, has its line from 0.18 to 20 and from 30 on. Manual breaks the line nearest the first point
picked (the extension lines 0 and 1, then the dimension line or the arc of an angular dimension, 3; a tie going to the
lesser number), carrying both points along it and leaving out the stretch between them where at least one of them falls
on what the dimension draws of that line, the other held at its end where it falls beyond: a level dimension from (0, 0) to
(100, 0), its line at y 20, broken from (40, 20) to (120, 20) has its line out from 40 on, and from (0, 10) to (100, 10)
its first extension line cut at y 10 and no more; both points off the drawn stretch break nothing, and on an arc both must
fall within it. An angular dimension's rays are 0 and 1 as AutoCAD numbers them, a radius's or a diameter's centre mark
no line to break. DIMBREAK takes a multileader at its first prompt too: Auto breaks each leader line where an object
crosses it, a gap of the multileader style's break size times its scale, 0.125 at 1 and 0.25 at 2, half either side of
the crossing (a line from (0, 0) to (100, -1.25) crossed at x 40 is broken from (39.9375, -0.499219) to (40.0625,
-0.500781)), none in the arrow or the dogleg, an object that crosses only the dogleg named in the BREAKDATA all the same;
Manual breaks the leader line and the segment nearest the first point from the foot of the first point to the foot of the
second, held at the ends of the line where one falls beyond and nothing broken where it falls past a vertex between two
segments; breaks that meet are one; Remove takes them out. The breaks are kept in the leader line as AutoCAD 2021 keeps
them (90, 11 and 12 of its LEADER_LINE) and drawn from there. The breaks of an Auto follow what they were made at, as AutoCAD
2021 draws a dimension or a multileader again from its BREAKDATA after an edit: a line at x 30 across a level dimension from (0, 0)
to (100, 0), its line at y 20, moved 10 to the right breaks the dimension line at x 40 and no longer at 30; moved off it, the
line is whole and the BREAKDATA still names it; erased, it is taken out of the BREAKDATA, which goes with the last; the
dimension itself moved, turned or scaled is broken again where the lines named cross it now (moved 10 up, at x 30 on its line
at y 30; moved 50 to the right, away from the line, whole). An object the BREAKDATA does not name breaks nothing, wherever it
is drawn or moved to later; Auto names every object whose box meets the dimension's (a line from (10, 0.5) to (20, 15)
inside the box of the level dimension above crosses nothing, is named all the same, and breaks the dimension line from
16.489 to 16.614 where it is moved 10 up), AutoCAD taking about a pixel of its view beyond the box where the presenter, with no
view, takes none. Another dimension breaks one at the lines of its picture. A break by hand goes with the dimension, its points
carried where it is moved or turned (from (60, 20) to (70, 20), moved 10 to the right, kept from (70, 20) to (80, 20)); a
multileader keeps the points as picked and takes their feet on its leader line again where it is moved. Auto breaks the arc
of an angular dimension and of an arc length one as it breaks a line, a gap of the break size along the arc (0.125 on an arc of
84.85 at 45 degrees leaves arcs from 0.002121 to 0.784662 and from 0.786135 to 1.568675 radians), and the leader of an ordinate
dimension where a line crosses it. Manual on an ordinate or an arc length dimension breaks the line nearest the first point as
it does on a level one, numbered as AutoCAD 2021 numbers them: the leader of an ordinate 0 (a leader jogged to the side has three
legs, 0 the leg from the point, 1 the jog, 2 the last leg), the rays of an arc length dimension 0 at the first end of the length
and 1 at the second, its arc 3. The X ordinate of (20, 30) with its leader to (20, 200), broken from (60, 70) to (60, 90), has
its leader from 30.0625 to 70 and from 90 up; an arc length dimension of an arc of 50 from 0 to 90 degrees put 250 out, broken
from (100, 25) to (140, 35), has its first ray from 50.0625 to 100 and from 140 to 250.18. AutoCAD, picking in a view, moves a
point within some 15 units of a window 700 across of such a line to its middle or its end before it breaks (a break of the leader
above from (20, 70) to (20, 90) is kept as one point at its middle, 115.076, and cuts nothing), which the presenter, with no view,
does not copy. A dimension that keeps a break by hand and is scaled is drawn again, as AutoCAD 2021 draws it, its offsets and
arrowheads as the style sets them, not scaled with it (a level dimension from (0, 0) to (100, 0) scaled by 2 has its extension
lines from 0.0625 to 40.18, not from 0.125 to 40.36), the points of the break carried by the scale. A dimension copied has a
BREAKDATA of its own naming the same objects, the points of a break by hand carried by the move, and is drawn again where it keeps a
break at an object: copied 100 to the right, away from the line it was broken at, it is whole, the line still named; copied 10 up,
across the line, it is broken there. An arc length dimension of words of no height draws no arc symbol, which was an arc of no
radius. DIMBREAK Multiple takes dimensions and multileaders both — at `Select dimensions:`, windows, crossings, picks and `ALL` exclude unlocked objects of other kinds before counting (a window over an unlocked line, linear dimension and multileader reports `2 found`, and a window over only an unlocked line reports `0 found`, while locked-layer objects are still counted and reported as on a locked layer, as measured in AutoCAD 2021) — then
asks `Select object to break dimensions or [Auto/Remove] <Auto>:`. DIMJOGGED (DJO, JOG) draws a jogged radius of an arc or a
circle, its line from a centre put in place of one off the drawing: along the radius's parallel, across at DIMJOGANG and
on to the rim, the jog half way between the two lines. A circle of 50 about the origin, its centre drawn at (0, -100),
its words put at (30, 0) and its jog at (15, -50) has its lines from (0, -100) to (65, -100), on to (-35, 0) and on to the
arrowhead at the rim. Words put on the other side of the rim from the foot of the centre drawn go three quarters of the
way from that centre to the rim, as AutoCAD 2021 puts them: put 80 out at 14 degrees they stand at (36.38, -15.905). Under DIMTIH the words stay level, on the line whatever DIMTAD says where it is not level, and the line is broken where it runs through their box grown by the gap; where that box reaches past the back of the arrowhead the line is still drawn from the back to the box's far end, over the arrowhead, as AutoCAD 2021 draws it: "R8" put 4 along a radius of 8 at 30 degrees has a line from 5.5 to 6.708. Its
grips are the chord point, the centre drawn, the jog and the words. DIM dimensions what is clicked: a line, then where its
dimension goes or a second line for the angle; a circle's diameter, an arc's radius; a click on a side of a polyline takes
that side alone, as AutoCAD 2021's window does with a RECTANG or a PLINE: a straight side as a line (a click at (50, 50) on the
top edge of a RECTANG 0,0 100,50 and then at (50, 80) makes the linear dimension of 100 from (100, 50) to (0, 50), tied to marker 3
of the polyline; beside a slanting side it is aligned; a click on a second side or line makes their angle, the one picked second
as the dimension's first line) and a bulging side as an arc (its radius, with Diameter and Angular among the options, the
radius tied as the Center of the side's marker); a click on nothing (or a typed or
snapped point) starts a linear dimension, asking `Specify second extension line origin or [Undo]:` (Undo steps back to
DIM's first prompt) and then `Specify dimension line location or second line for angle [Mtext/Text/text aNgle/Undo]:`
(no Horizontal/Vertical/Rotated, refusing unrecognised text silently by re-asking with no message; Mtext and Text ask for the words, `text aNgle` (`N`) turns them, Undo steps back to the
second origin keeping entered text and text angle, Enter exits DIM, and `Non-associative dimension created.` is written
when placed from unsnapped points under DIMASSOC 2). Angular on an arc asks "Specify angular dimension location or [Radius/Diameter/Mtext/Text/text aNgle/Undo]",
and Radius or Diameter there go back to the arc's own prompt, the words given on the way kept. Its options run the commands of their names: `Ordinate` loops `Specify feature location or [Undo]:` (with `Undo` at `Specify leader endpoint or [Xdatum/Ydatum/Mtext/Text/Angle/Undo]:` cancelling the current feature point, and `Undo` or Enter at the feature prompt returning to `DIM`), and `Layer` loops `Enter layer name or select object to specify layer to place dimensions or . for use current [?/eXit] <"Use Current">:` (supporting `?` layer listing, layer names — creating a missing valid `DIMLAYER` with default properties when a dimension is placed — `.`, entity picks and `eXit`/Enter). DIM asks as
AutoCAD 2021's own DIM does: a circle offers Radius or Diameter and no angle ("Specify diameter dimension location or
[Radius/Mtext/Text/text aNgle/Undo]"), an arc also Angular; Continue asks "Select extension line origin to continue or
[Baseline]" and Baseline "Select extension line origin as baseline or [Continue]" (each turns into the other), then
"Specify second extension line origin or [Select/Undo] <Select>" (and "Specify feature location or [Undo/Select] <Select>" for ordinate rows in both `DIMCONTINUE` and `DIMBASELINE`), with Offset for the spacing of a baseline row; the
row goes on from the extension line picked, where DIMCONTINUE and DIMBASELINE go on from the last dimension.
A new dimension is drawn by the drawing's current dimension variables (its header's), not its style's, and writes each
that differs from the style as an override, in the order of their groups, as AutoCAD 2021 does: DIMSCALE 10 typed with
ISO-25 current draws the words of a dimension 25 high and its arrowheads 25 long, and DIMBASELINE puts each next line
37.5 further out; a drawing saved with DIMASZ 5 and DIMCLRD 1 over ISO-25's 2.5 and ByBlock draws arrowheads 5 long and a
red line, and writes `1070 41, 1040 5` then `1070 176, 1070 1`. Where the drawing's DIMSTYLE names no style of it, the
dimension is drawn by the header all the same, in the style fallen back on (Standard, else the first), each variable other
than that style's written; a leader is compared with the same style. DIMSCALE 0 draws at 1 in model
space and, through a viewport, at one over the viewport's scale, as a leader does: 2 through one of 1:2, written as
`1070 40, 1040 2`, every kind of dimension alike. As AutoCAD 2021 (DIMCONTINUEMODE 1), DIMCONTINUE and DIMBASELINE draw
in the style of the dimension they go on from, with its overrides and its DIMSCALE, on its layer, whatever style, scale
and layer are current and whatever DIM's LAyer names: based on a dimension made with DIMASZ 4 over ISO-25, a dimension
writes `41` again though DIMASZ is back to 2.5, and based on one made on L1 at DIMSCALE 2, it goes on L1 and writes
`1070 40, 1040 2`, DIMBASELINE's line twice the current `$DIMDLI` further out. A row from a dimension of an annotative style is drawn at the annotation scale, child styles or none (words of 2.5 drawn 125 high at 1:50). DIMBASELINE spaces its lines by the current `$DIMDLI` times the annotation scale where the current style is annotative (3.75 gives 187.5, whatever the base or a child style is), else times the base dimension's `DIMSCALE` (the current one under DIMCONTINUEMODE 0), matching AutoCAD 2021. DIMCONTINUE draws each linear
and angular dimension with DIMTMOVE 1 where that is nought and writes it first (`279 41` from that base): words too wide
for a continued dimension of 0.5 stand over its line past a leader from its middle. DIMBASELINE adds nothing of its own,
nor do the rows of ordinate dimensions and QDIM; a style that holds DIMTMOVE 1 already gets no `279`. DIMCONTINUEMODE,
kept by the session and 1 as it starts, set to 0 draws the rows in the current style, overrides and DIMSCALE on the
current layer, whatever DIMLAYER or DIM's LAyer names, as AutoCAD 2021 does: from that dimension made on L1 at DIMSCALE
2, with L2 current at 1, DIMCONTINUE goes on L2 writing `279` alone and DIMBASELINE writes nothing, its line DIMDLI
further out. DIMRADIUS and
DIMDIAMETER write DIMUPT 1 (`1070 288, 1070 1`) where the style has it off, and DIMJOGGED writes DIMJOGANG whatever the
style has (`1070 50, 1040 45`), so that a change of the style's jog angle leaves it as it was made.

Dimension block styling follows AutoCAD 2021 across colour, linetype, suppression and ticks: `DIMCLRD` colours the default
closed-filled arrowhead `SOLID` (without `DIMLWD`) while `DIMCLRE` and `DIMLWE` colour and weight radial and diameter centre
marks and centre lines (`DIMCEN` `-0.5` styles all six centre-line segments). `DIMLTYPE`, `DIMLTEX1` and `DIMLTEX2` set the
linetypes of dimension lines and arcs, extension lines and ordinate leaders (`DIMORDINATE` takes `DIMLTEX2`, and `DIMBREAK`
preserves those linetypes). `DIMSD1` and `DIMSD2` drop each half's dimension line or arc and arrowhead on linear, aligned,
inside-arrow angular and arc-length, inside diameter and inside radius (`DIMSD1` drops the centre-side half) dimensions, run
the kept half under text off the line for `DIMTAD` 1–4, move outside linear text left when `DIMSD2` is on, draw the single
dimension line from the kept end (or the back of its inside arrowhead) back across the span on level (including `DIMTSZ`),
slanted, upright and turned-text outside `DIMSD1` dimensions (`DIMTAD` 0–1 and `DIMTOFL`, with only the kept arrow's tail
when arrows are outside and no `DIMTOFL` half-line when either `DIMSD1` or `DIMSD2` is on), keep both
outside arrows and arcs on narrow angular and arc-length dimensions unless both are on, and leave outside radial and diameter
dimensions unchanged. `DIMTSZ` (> 0) overrides `DIMBLK`/`DIMSAH` to draw oblique ticks oriented along the readable dimension
direction — `DIMTSZ` `0.25` on a 10-long `DIMLINEAR` draws ticks from `(-0.25, 4.75)` to `(0.25, 5.25)` and `(9.75, 4.75)` to
`(10.25, 5.25)` — draws both ticks on `DIMJOGGED` (at the chord point and at the inner text break, or at the jog end when
text is off the line) while applying `DIMDLE` to both ends, extends linear, aligned and inside radial/diameter lines by
`DIMDLE` (as a separate line starting at the
tick when one half is suppressed by `DIMSD1`/`DIMSD2`), and uses `2 * DIMTSZ` for radial and diameter landings, `QDIM`
radial/diameter leaders, `DIMTEDIT` left/right insets, ordinate jog legs and closed-filled arrowheads on angular and
arc-length dimensions.

A dimension made with DIMASSOC 2 (the default) whose points were picked with an object snap (or typed after an object-snap
override such as `_end 1,0`, as measured for DIMLINEAR and DIM) is associative, as in AutoCAD
2021: DIMLINEAR, DIMALIGNED and DIM tie each origin snapped with ENDpoint, MIDpoint, CENter, QUAdrant, NODe, INSertion
(on TEXT, MTEXT, ATTDEF, ATTRIB and INSERT) or NEArest to its line, arc, circle, polyline segment, point or text/block
(both ends where a line is selected), and one snapped with INTersection or APParent intersection to the two lines, arcs,
circles or polyline segments whose curves or extensions cross there. An end where several lines, arcs or polylines meet is
tied to the one drawn last, wherever the cursor stood, as AutoCAD 2021 ties it: the corner (0, 0) of a line to (100, 0)
and a line drawn after it up to (0, 100) is the start of the second. A point snapped with PERpendicular (to a line, an
arc, a circle or a polyline segment; on a line or a straight segment the foot may lie past its end, on the line run on,
as AutoCAD 2021's snap gives it, while an arc gives none off its run) or TANgent (to an arc, a circle or an arc of a
polyline) is tied with the point it was drawn from, as AutoCAD writes it: from (20, 120) square to (100, -20)-(100, 60)
the first origin is (100, 120), tied at parameter 1.75; past the end of a polyline's segment the foot is tied to that
segment. The second origin is drawn from the first, the ends of an angle of three points from its
vertex, and the first origin, the vertex and an ordinate's feature from the last point given (LASTPOINT), which
`CadPrompt.SnapFrom` hands the window's snap. An ordinate's feature keeps no last point, as AutoCAD keeps none. A
segment of a polyline is named by its marker, 1 for the first, and a point on an arc of a polyline by its angle counted
on from the arc's start: a polyline from (0, 200) to (100, 200) and round a half circle to (100, 300) has the end of the
half circle at marker 2 and 7.85398, its center at 4.71239. When the object moves, a tangent is drawn again from its
point, and so is a perpendicular whose point is tied to an object; one drawn from a point tied to nothing keeps its
parameter on the object, or, where that runs past the end of its line, goes to the foot from the origin of the world, as
AutoCAD 2021 moves it: DIMALIGNED from (0, 0) perpendicular to (100, -20)-(100, 60) measures 100, and 120 once that line
is moved 20 to the right; a first origin drawn from (37, 123) square to that line, at parameter 1.7875, goes to (120, 0)
when it moves by (20, 7). DIMRADIUS, DIMDIAMETER and DIMJOGGED tie the center of the circle or arc (with `DIMJOGGED` shifting whole on `MOVE`, extending its chord and text along the radius on `SCALE`, and untying on self-move), DIMANGULAR
of an arc its two ends and center, of two lines the four ends (the line selected second written first, groups 13 and 14,
as AutoCAD writes it), of three points those snapped, DIMARC the ends of the length (the arc's start and end, its first
and second points even where it measures the rest of the circle, or the points of a Partial length as nearest points at
their angles) and the arc's center (with a fourth `Defpoints` point at `ArcPoint`, group 10, in `*D`), DIMORDINATE its feature. DIMARC writes the point of a Partial length that lies
further along the arc as its first (groups 13 and 14), and its parameters (40 and 41) in the order the points were given,
counted on from the arc's start past a turn where the arc crosses 0 degrees: the part from 20 to 60 degrees of the arc from
300 to 100 degrees writes 6.632251 and 7.330383. The ties of an arc from 300 to 100 degrees are a StartPoint at 5.235988,
an Endpoint at 8.028514 (the end counted on past the turn) and the center at 5.235988, the arc's start; those of the arc
segment of a polyline carry its marker, the segment's path start vertex the StartPoint and its end vertex the Endpoint
whichever way the arc turns. Three points of an angle along one ray
measure nothing, the arc's point on the ray as far out as the point given wherever that was put, as AutoCAD measures
them; an angle whose legs come to lie along one ray with its arc on them measures nothing too, and the whole turn where
its arc lies off them.
DIMANGULAR of a circle measures from the point the circle was picked at, about its center, to a second point
(`Specify second angle endpoint:`), both brought onto the circle, and ties them as AutoCAD 2021 does: the first and the
center to the circle, the second as a nearest point of what it was snapped to, a line at the parameter of the point on
the circle run on, another arc or circle, an arc of a polyline (its segment the marker) or a POINT at nought, the circle
itself or nothing at its angle on the circle. A circle of 25 about
(200, 0) picked at (225, 0), with the second point the end (300, 40) of a line from (260, 40), measures 21.8 degrees to
(223.212, 9.285), the second point tied at -0.9197 along the line. When the objects move, a second point so tied past
the end of its line, or to a POINT, is dropped and stays where it is, as AutoCAD drops it; one within its line goes to
its point on the line. The arc of any angle goes through a point a third of the way round from the leg it starts at, as
far out as the point given, as AutoCAD writes it (put at (50, 550) in the right angle at (0, 500), it passes (61.237,
535.355)), and an angle of three points that follows its objects keeps its arc that far out at the same share of the
angle, inside the legs where it measured less than half a turn and outside where it measured more;
DIMCONTINUE and DIMBASELINE tie their first point to what the last dimension's second (or the base's first) was tied to,
and QDIM the ends of lines, the vertices of polylines and the centers of circles, all kept in a DIMASSOC as AutoCAD keeps
it. Every edit
that changes those objects, whatever command or grip makes it, carries the dimension with it in the same undo step: a line
from (0, 0) to (100, 0) moved by (10, 5) takes its dimension, 20 above, whole to (10, 5), (110, 5) and a line at 25; its end
stretched to (120, 30) moves the second origin there and measures 120, the dimension line staying 20 up, as STRETCH moves
the origins and the line point of a linear dimension inside its window as AutoCAD's does; the same end dragged by its grip,
the dimension not stretched with it, leaves the dimension line 20 beyond the origin nearer it, at 50, as AutoCAD 2021
leaves it (30 for an end at (120, 10), 20 for one at (120, -30)). Where that would put the line nearer the other origin
than it keeps from the nearer one, it goes as far from the other instead, the same way, as AutoCAD 2021 puts it:
origins (0, 0) and (60, 40) with the line between them at 20, the first moved up to (0, 5), put the line at 60; of two
origins as far from a line between them, the one it lies across from counts as the nearer, else the first. STRETCH of a
polyline's vertex
keeps the height of an arc off its chord, as AutoCAD's does: the half circle from (100, 200) to (100, 300) whose end goes to (100, 320) takes a bulge
of 100 / 120, its center at (89, 260); a circle of 25
scaled twice about its center gives its radius 50 drawn out the same way, its words where they stood, as AutoCAD keeps
them; words that grow or shrink by a digit keep their end on the leader's side, "R9.0000" outside to the right of its
circle becoming "R13.5000" moving its middle 0.07 to the right, as AutoCAD moves group 11. An arc length dimension keeps
its arc as far out, a third of the way along the arc measured, its words in the middle, as AutoCAD moves it with its arc
moved, turned, scaled or lengthened; the ends of its leader (16 and 17) and its angles (40 and 41) stay as AutoCAD leaves
them. Each dimension that follows writes the middle of its words (group 11) and its measurement (42) anew, as AutoCAD
writes them when it updates one. An aligned dimension keeps its line as far from
the line measured, square to it: 20 above (0, 0)-(100, 0), the end stretched to (120, 30), its line point goes to
(115.149, 49.403). TRIM, EXTEND and LENGTHEN carry the end they move; BREAK splitting a line, arc or polyline transfers any far-end `StartPoint`/`Endpoint` reference onto the new piece (updating the polyline segment marker) so the dimension keeps its span instead of shrinking to the break point; MIRROR of an arc in place (`Erase source = Yes`) swaps `StartPoint`/`Endpoint` references on tied dimensions (`DIMARC`, `DIMLINEAR`, `DIMANGULAR`) so arc and angular dimensions stay unflipped; an ordinate's leader end follows its point along the
axis measured alone, (100, -40) to (110, -40) for a point moved by (10, 5); an angle of two lines keeps its arc as far from
the vertex and at the same share of the angle. Erasing tied objects, or moving/stretching/grip-dragging a dimension off one
or more tied origins, drops only the affected ties (keeping any remaining origins tied) and writes `Dimension disassociated.`
when no ties remain, `Dimension extension disassociated.` when one drops while others remain, or `<N> dimension extensions disassociated.`
when several drop while others remain (matching AutoCAD 2021; when triggered by AutoLISP `entmod`, the notice prints after the idle `Command:` prompt once evaluation finishes, or after the active command's next prompt if evaluated at a command prompt). The arrow of a tied LEADER goes with its object, the other vertices where they were: a line moved 20 up takes the arrow 20 up. A LEADER moved or turned without its object so that its arrow leaves it is untied too, with `Dimension disassociated.`: moved 50 away it is untied, turned about its arrow it stays tied. EXPLODE and `-INSERT *` tie the dimensions and leaders of a block again, to the pieces made of its objects and to the objects of the space: a dimension keeps the points that still lie on them (exploded in place both, exploded 300 away from its line none), and a LEADER's arrow is brought back to its object. Under `DIMASSOC 0`, dimension creation commands (`DIMLINEAR`,
`DIMALIGNED`, `DIMRADIUS`, `DIMDIAMETER`, `DIMJOGGED`, `DIMANGULAR`, `DIMARC`, `DIMORDINATE`, `DIMCONTINUE` and
`DIMBASELINE`) prompt `Enter dimension text <...>:` (plus `Enter text location (or press ENTER):` on `DIMANGULAR` and
`DIMARC`, keeping the measured sector or arc span from the dimension-line point while taking the radius and text position from the text location—drawing one whole arc when the text falls outside—and omitting `Dimension text = ...`) and insert exploded entities directly into the current space on `DIMLAYER`
(or `CLAYER`) with `ByBlock` properties resolved to `ByLayer` and `Defpoints` points omitted (while `QDIM` still creates
`DIMENSION` entities, as in AutoCAD 2021). `ERASE` and `EXPLODE` on an associative dimension release its `DIMASSOC` and
persistent reactors from source objects immediately (matching AutoCAD 2021). `LIST` writes `associative: yes`,
`associative: partial` (when only a subset of required defining points is tied) or `associative: no`. DIMREASSOCIATE
writes `Select dimensions to reassociate ...`, prompts `Select objects or [Disassociated]:` (`Disassociated` selecting
all unlocked non-associative and partially associative dimensions in the current space), and asks each selected dimension
for its points again: linear/aligned (`Specify first extension line origin or [Select object] <next>:`, tying those
snapped—including `PER` and `TAN` from the first origin with `75 = 0`—or via `Select object` to a line, light polyline
segment, arc or circle, refusing other objects with `Object selected is not a line, arc or circle`), 2-line angular
(`Select first line <next>:` / `Select second line <next>:`), 3-point/arc/circle angular (`Specify angle vertex or
[Select arc or circle] <next>:` -> `Select arc or circle <next>:` or first/second angle endpoints), ordinate (`Specify
feature location <next>:`), arc length (`Select arc or polyline arc segment:`), and radial/diameter/jogged (`Select arc
or circle <next>:`, refusing other objects with `Object selected is not an arc or circle.`), refusing bad text at `<next>`
point prompts with `Invalid input.` / `Invalid point input.` as AutoCAD 2021 does, and writing
`Dimension point not reassociated.` when a typed or unsnapped point cannot be tied. DIMDISASSOCIATE writes
`Select dimensions to disassociate ...`, unties associative dimensions, counts non-associative
selected dimensions as well (`1 disassociated.`), and exits quietly when no unlocked dimensions are selected (AutoCAD
2021 has no `-DIMDISASSOCIATE` command). Legacy `DIMASO` is registered as an `ON`/`OFF` drawing system variable: setting
it writes `DIMASO support will be discontinued, DIMASSOC has been set to 0.` (or `1.`) and sets `DIMASSOC` accordingly. A copy of a dimension alone is tied to nothing; copied with
its objects, it is tied to their copies, as AutoCAD's COPY and -ARRAY tie it (preserving xref handles, DXF groups 301 and 302, when copying or renumbering point references). Each copy of a dimension (COPY, ARRAY, a grip's Copy)
gets a picture block of its own, and a dimension made here is written with flag 32 of group 70, so a plain MOVE takes its
picture with it. The window hands the
snap with its point through `CadCommandSession.Feed(CadSnapResult, bool)`; a point typed or fed with `Feed(GeoPoint2)` ties
nothing.

A point snapped on an object inside a block reference, or inside a reference nested in one, is tied to it as AutoCAD 2021
ties it: DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER, DIMANGULAR and DIMREASSOCIATE keep the chain of references and the
object of the block definition, and the dimension follows a move, turn or scale of the reference, another value of a
dynamic block, an edit of the block (BEDIT, REFEDIT) and, on an external reference, the reference's own move. An
object of a reference scaled unevenly is not taken by DIMRADIUS, DIMDIAMETER, DIMANGULAR or `Select object` of DIMLINEAR and
DIMALIGNED (`Mirrored or non-uniformly scaled block references are not permitted.`, AutoCAD's words; one of a mirrored
reference is taken, as there). Where a reference already tied is later scaled unevenly, the tie is kept and the points
stay where they are; AutoCAD 2021 moves them to the block's own coordinates. A drawing copied into another one (COPYCLIP,
WBLOCK, INSERT of a file) does not take ties into blocks with it yet. XREF Bind lets go the ties into the external
reference, where AutoCAD 2021 keeps them.

PEDIT (PE) asks AutoCAD 2021's prompts and stores what AutoCAD stores, checked against AutoCAD's own console. A line or an
arc picked is made a LWPOLYLINE after `Do you want to turn it into one? <Y>`, an arc's from its start counter-clockwise:
the arc through (100, 0), (150, 50) and (200, 0) is the vertex (200, 0) of bulge 1, then (100, 0). Fit and Spline make the
LWPOLYLINE the POLYLINE AutoCAD makes, its handle kept: Spline of (0, 0), (100, 0), (100, 50), (0, 80) at SPLINETYPE 6
and SPLINESEGS 8 is the first vertex of the frame (flag 16), the 9 of the curve (flag 8) from (0, 0) through (75, 28.75)
to (0, 80), then the rest of the frame. A POLYLINE left straight when it is edited alone is a LWPOLYLINE again, as
AutoCAD's PLINETYPE 1 and 2 make it; Multiple leaves it a POLYLINE, as AutoCAD does. PEDITACCEPT 1 turns a line or an arc
into a polyline without the question, and Multiple's `Convert Lines, Arcs and Splines to polylines [Yes/No]?` is not
asked. PLINETYPE 0 makes PLINE, POLYGON, DONUT and PEDIT's lines and arcs old-style POLYLINEs and leaves a POLYLINE
edited alone one, as AutoCAD 2021 does at 0: PLINE from (0, 100) to (100, 100) and, 2 to 4 wide, to (100, 200) is a
POLYLINE whose second vertex has widths 2 and 4. RECTANG and REVCLOUD make LWPOLYLINEs whatever it is, as AutoCAD's do.
JOIN takes a POLYLINE as it takes a LWPOLYLINE, and what it does to one is what AutoCAD 2021's console did: a line joined
into the POLYLINE PLINE drew at PLINETYPE 0 leaves it a POLYLINE at 0 and makes it a LWPOLYLINE of its handle at 1 and 2,
and a LWPOLYLINE stays one at 0. Objects picked at once are joined into a LWPOLYLINE at every PLINETYPE, as AutoCAD's console
made them when it ran interactively (14 November): four lines, a line and an arc, a POLYLINE and a line, two POLYLINEs, and a
POLYLINE, an arc and a line each gave one, `2 objects converted to 1 polyline` for a POLYLINE and a line. The one -BOUNDARY
makes of a loop is a POLYLINE at 0 as PLINE's is: AutoCAD's console stops -BOUNDARY with no word, so that one follows PLINE.
A spline picked is made a polyline of lines within a precision, `Specify a precision <10>:` (0 to 99, the last one used the
default; `Specify a precision for spline conversion <10>:` in Multiple, asked once where a spline is among the objects), as
AutoCAD 2021 makes it: the spline through (0, 0), (100, 50), (200, 0) and (300, 80) at 2 is the 8 vertices (0, 0), (44.653,
34.646), (100, 50), (135.471, 34.364), (200, 0), (222.784, 3.048), (262.139, 33.007) and (300, 80), the knots of a spline of
fit points, here the fit points, among them. A precision that would give more than 10 000 vertices asks `Using a precision
value greater than 81 may cause performance problems.  Do you want to continue? [Yes/No]: <N>:`, 81 the largest that gives
no more, and No asks the precision again with that one as the default. The counts of vertices are those of
`DxfSpline.ToPolylineWithPrecision`, which AutoCAD's PEDIT gave exactly for every spline of control points probed (48 counts
of four splines of degree 2 to 5, and the vertices of two of them) and for 96 of 119 counts of seven cubics through fit
points; in the 23 others the presenter makes 1 to 24 vertices more than AutoCAD, up to 2.4 per cent, at precision 8 and over.
Probed again on 14 splines at 17 precisions (238 counts, 52 of them off, 1 to 22 more), the fault is not the fit points'
(the same NURBS made of control points alone gives AutoCAD's own counts to the vertex, and PEDIT's equal
`ToPolylineWithPrecision`'s in all 238): AutoCAD halves the parameter range to a tolerance c over (precision + 1) squared,
where the vertices of each of its polylines separate the pieces halved from those kept to 0.03 per cent, and c is one over the
largest second derivative M only where that is at an end of the spline (the cubics of one span, and the cubics
of two spans whose largest is at an end, to 1E-4); where it stands at a knot inside, c is 0.06 to 3.9 per cent above 1/M (1.0102
for a cubic of two spans of knots 0, 1, 2, 1.0385 for the zig-zag through (0, 0), (30, 40), (60, 0), (90, 40), (120, 0)), so that
the library, which takes M at the knot, halves a little more. What AutoCAD takes M at there is not found: not a point of a
grid of the parameter or of the length, not a second difference of the polyline, and not one point beside the knot (the
distance differs from spline to spline).
Both are kept by the session, PEDITACCEPT 0, PLINECONVERTMODE 0 (0 lines, 1 arcs when converting splines in PEDIT and SPLINEDIT) and PLINETYPE 2 until set. Edit vertex marks the vertex with a cross,
the first one the view shows (`No visible vertices` where it shows none); Next and Previous stop at the ends, Insert puts a
vertex after the marked one as wide as its segment ends and marks it, Width re-prompts immediately with `Value must be positive.` on negative starting or ending widths, Tangent on a `LWPOLYLINE` keeps vertex tangents during the PEDIT session and applies them on Fit (leaving the polyline a `LWPOLYLINE` if exited without Fit), Break splits at two vertices or at a single interior vertex (`0 < a < N - 1`, leaving two open pieces on both open and closed polylines; `v0` and `vLast` write `*Invalid*`), and Straighten at one vertex straightens the segment that leaves it. Spline leaves 2-vertex open or closed polylines unchanged. Multiple returns to `Select polyline or [Multiple]:` when no editable polylines remain (answering `No` on lines/arcs/splines, pressing Enter on an empty selection, or after `No valid objects selected.` on unsupported entities), and joins within a fuzz
distance by Extend, Add or Both: the lines (0, 0) to (100, 0), (103, 0) to (103, 50) and (100, 50) to (0, 52) joined at 4
by Both are one polyline through (103, 0) and (103, 49.94), "2 segments added to polyline". Extend runs an arc at an end
round its circle, on or back, to where the other end segment meets it, of two crossings the one nearer the two ends
together: the arc about (0, 0) of radius 100 from 0 to 80 degrees and the line from (10, 130) to (10, 200) meet at
(10, 99.4987), the arc's bulge 0.38517039, as AutoCAD 2021 joins them; an arc whose circle nothing crosses is not
extended, and Both adds a segment there. Extend joins two ends where they meet within the fuzz of both, however far
apart the ends are: (100, 0) and (130, 30), 42.4 apart, meet at (130, 0) at a fuzz of 35. A run is one undo step, and
Undo takes back its last option.

A 3D polyline picked is edited with AutoCAD 2021's options for one,
`Enter an option [Close/Join/Edit vertex/Spline curve/Decurve/Reverse/Undo]:` (Open where it is closed), and its vertex
options `[Next/Previous/Break/Insert/Move/Regen/Straighten/eXit] <N>`. Spline curve fits it as SPLINETYPE and SPLINESEGS
ask: the 3DPOLY (0, 0, 0), (100, 0, 10),
(100, 100, 20), (0, 100, 30) is the first vertex of the frame, the 9 of the curve through (75, 50, 15), then the rest of
the frame, and closed it is fitted again round the frame, 32 vertices of the curve, as AutoCAD stores them. Reverse turns
the frame round, the first vertex of a closed one too, and fits it again; Decurve straightens it; a vertex moved or put in
lies on the current construction plane (`UCS.Origin.Z + ELEVATION`) or at the snapped object's Z when `OSNAPZ` is 0,
and a fitted polyline is fitted again on its frame. Join asks the objects and adds none, as AutoCAD 2021's
console did for lines and 3D polylines meeting an end. Multiple takes 3D polylines in, as AutoCAD 2021 does (probed in its
console): a 3D polyline selected alone asks no question about lines, arcs and splines and offers the options of a 2D
one, `[Close/Open/Join/Width/Fit/Spline/Decurve/Ltype gen/Reverse/Undo]`; Close, Open, Spline, Decurve and Reverse do to
it what they do alone, Width and Ltype gen ask their questions and leave it as it is, Fit leaves it, and Join asks the
fuzz distance and adds no segment to it (`0 segments added to polyline`).

REVCLOUD draws a cloud round a rectangle (Rectangular, the type it starts with), a polygon (Polygonal), the cursor's path
(Freehand), or an object picked (Object: a line, arc, circle, ellipse, polyline or spline), placing the new cloud on the
current layer with current properties, erasing the source object when `DELOBJ` is non-zero (and refusing objects on locked
layers with `Object on locked layer.`) or keeping the source object when `DELOBJ` is 0 (allowing locked-layer sources). The cloud is
a LWPOLYLINE of arcs of 110 degrees (bulge 0.52056705) bulging out, their vertices an arc length apart along the path, the
corners not kept; a last arc shorter than half an arc length is taken into the one before. A circle of radius 20 at an arc
length of 5 is the 25 vertices AutoCAD 2021 makes, to 8 places, and the outline 60 by 40 at 7 is 29, from (0, 0) to
(0, 4). Arc length asks AutoCAD 2021's one approximate length, `Specify approximate length of arc <15.0000>:`, kept by
the session as REVCLOUDAPPROXARCLEN and not scaled by DIMSCALE, as in 2021, which has no REVCLOUDSCALEMODE. At
REVCLOUDARCVARIANCE 1, as AutoCAD starts, each arc is drawn between two thirds of it and four thirds, and the first prompt
says so, `Minimum arc length: 4.0000   Maximum arc length: 8.0000` for 6; at 0 each arc is the length, as the clouds above
were checked. REVCLOUDARCVARIANCE is an on-off switch, `Enter new value for REVCLOUDARCVARIANCE <ON>:`. REVCLOUDCREATEMODE
sets the type it starts with. Calligraphy widens each arc from nought to a tenth of the longest arc.

The shapes shorter than their arcs and the variables beside these were read from AutoCAD 2021's console, run through standard
input (15 November). A path shorter than the longest arc (the approximate length at REVCLOUDARCVARIANCE 0, four thirds of it
at 1) is a cloud of two vertices, its start and the point halfway along it, bulging the positive way whatever the shape: a
line 15 long at arcs of 20 is (0, 0) and (7.5, 0), a rectangle 10 by 10 (0, 0) and (10, 10), a circle of radius 3 (3, 0) and
(-3, 0); from one arc long on the vertices lie an arc length apart as before (a line 20 long is (0, 0) and (20, 0)). A
shape that gives only one vertex is too small: Object says `Unable to convert object, object is too small for the cloud's
arcs.` and asks again, Rectangular and Polygonal say `Invalid shape to create revision cloud.` and draw nothing (a rectangle
5 by 5 at arcs of 20). Below six vertices Rectangular says it all the same and draws what it has (25 by 25, five vertices), and
Polygonal draws nothing (the square of 25 gives none, the square of 28 six). The first cloud drawn while REVCLOUDAPPROXARCLEN
is nought sets it to the length it was drawn with, and the next clouds keep that length whatever the view shows; a command
ended before it drew anything, and Modify, leave it. REVCLOUDMINARCLENGTH and REVCLOUDMAXARCLENGTH (0.5 to begin with, and kept in the settings file from one session to the next, as AutoCAD keeps them in its profile; the approximate length is not kept) are
written by Arc length and by REVCLOUDPROPERTIES, to two thirds and four thirds of the length at REVCLOUDARCVARIANCE 1 and to the
length itself at 0 (30 gives 20 and 40, or 30 and 30), and nothing else changes them; the command goes by the approximate
length, not by them. Run by a routine's `command` (`(command "_.revcloud" "_A" 10 "" "_O" (entlast) "")`) REVCLOUD asks as AutoCAD 2021 does then: `Minimum arc length: 0.5000   Maximum arc length: 0.5000   Style: Normal   Type: Freehand`, `Specify start point or [Arc length/Object/Style] <Object>:`, and Arc length asks `Specify minimum length of arc <0.5000>:` and `Specify maximum length of arc <10.0000>:`, which offers the longer of the new minimum and the maximum it had; both are kept as REVCLOUDMINARCLENGTH and REVCLOUDMAXARCLENGTH and read back at the next start (15 for both in a metric drawing that has none set). An underscore in front of an option, `_A`, is taken off at every prompt. REVCLOUDARCSTYLE is a text, "Normal" or "Calligraphy" as the Style option sets it, which SETVAR takes
whatever it says; only exactly "Calligraphy" draws calligraphy. REVCLOUDGRIPS is a switch, ON to begin with, kept by the document: ON shows the few grips of the shape a cloud goes
round (below), OFF a grip at each vertex and each arc as for any polyline. At REVCLOUDARCVARIANCE
1 AutoCAD's arcs vary at random from one cloud to the next (three rectangles of the same corners gave three sequences, each arc
between two thirds and four thirds of the length, evenly spread), where the presenter's are one fixed sequence of the same kind.
A Freehand cloud typed point by point in the console takes every point typed as a vertex, so the rule of the arc length along
the cursor's path is the window's alone and was not probed.

AutoCAD 2021's console, run interactively (14 November, its commands read from standard input; a script file runs the older
REVCLOUD), fixed these. The line `Minimum arc length: ...   Style: ...   Type: ...` is said when the command starts and when
the type is changed, not after Arc length or Style. Rectangular's first prompt is `Specify first corner point`, Polygonal's
`Specify start point` and Freehand's `Specify first point`. Rectangular runs from the first corner along the UCS side of its X
to the UCS Y of the second (aligning to a rotated UCS as AutoCAD 2021 does), so that in WCS the corners (0, 0) and (100, 60) at arcs of 10 give 32 vertices up the left side, along the
top and down the right, clockwise, the bulge -0.52056705, and (0, 60) and (100, 0) go down the left side, counter-clockwise,
the bulge positive. OpenCAD2D refuses paths whose perimeter exceeds 65,535 minimum arc lengths (AutoCAD 2021 accepted 65,520 and refused 65,580): Rectangular and Polygonal write `Invalid shape to create revision cloud.`, and Object writes `Unable to convert object, object is too large for the cloud's arcs.`. Rectangular and Polygonal end with no message; Object and Freehand say `Revision cloud finished.` Every
cloud carries the data `RevcloudProps`, a 1070 of 0 and a 1040 of its approximate arc length, which REVCLOUDPROPERTIES
looks for. While REVCLOUDAPPROXARCLEN is nought the first cloud takes a twentieth of the diagonal of the view in the
drawing's units (a view 100 high and 942 by 534 pixels: 10.1389, AutoCAD's own 10.1277, a tenth of a per cent less for the
pixels its window leaves out), whatever DIMSCALE and the units are; with no view, as in a test, 15 in millimetres and 0.5 in
inches. AutoCAD measures a viewport that is not the whole window by a rule that is not found (for a 942 by 534 window, the
height counted is twice the smaller of the distances of the viewport's top and bottom from the window's middle line, and
the viewport's width as it is), so a
layout's viewport worked in does not give AutoCAD's length.

Modify asks `Select polyline to modify:`, `Specify next point or [First point]:` (First point: `Specify a start point:`),
`Specify next point or [Undo]:` until a point on the cloud, within the pick box, ends the path (Enter ends the command with
nothing changed), `Pick a side to erase:` and `Reverse direction [Yes/No] <No>:`, and says nothing at the end. The cloud is
cut where the path starts and ends and the side picked goes; the new arcs are laid from the start of the path, an arc
length apart, the last one shorter, and the cloud begins at the end of the path, as AutoCAD writes it: with the corners
(0, 0) and (100, 60) at arcs of 10, the path from (50, 0) down to (50, -23), across to (80, -23) and up to (80, 0), 76 long,
and the bottom between 50 and 80 picked, the 37 vertices are (80, 0), (80, -6), (80, -16), (77, -23), (67, -23), (57, -23),
(50, -20), (50, -10), (50, 0), (40, 0) and on round the old cloud to (90, 0). Picked at (45, 0) the path starts on the arc
there, at (45, -2.6028), and the arcs cut at its ends keep their shape, bulges -0.24469844 and -0.11067678. Every arc of the
result bulges the way those of the old cloud do, the other way where Reverse direction is Yes, even where that is into the
shape the cloud now bounds. The cloud picked is erased and a new one takes its place, of a handle of its own, on the layer
of the old and with its `RevcloudProps`, as AutoCAD 2021 does (the cloud of REVCLOUDPROPERTIES keeps its handle).

REVCLOUDPROPERTIES asks `Select objects:` (only revision clouds, those with the data above, count), `Select property to
change [Arc length]:` and `Specify approximate length of arc <10.0000>:`, the length the first cloud was drawn with, and sets
REVCLOUDAPPROXARCLEN to the answer. Each cloud selected is drawn again in place from its first vertex along the polygon of
its own vertices, with arcs of the new length, bulging the way its own do: a rectangle of arcs 10 long given 20 is the cloud
REVCLOUD draws with 20, a polygon cloud is drawn along the chords of its arcs, which cut its corners, so that the polygon
(0, 0), (73, 0), (80, 41), (20, 52) drawn at 10 and given 15 has its sixth vertex at (72.5898, 4.2770) and not (73.3366,
1.9715), as AutoCAD's console draws it. A cloud that is no cloud (no data) ends the command with nothing changed.

A first point of Modify's path nearer the start than a little over an arc (1.1825 arcs, which AutoCAD's console puts between 1.18
and 1.185: at arcs of 20 a point 23.6 from the start ends the command and one 23.7 from it goes on; at 100, 118 and 118.5; at 50, 59
and 59.5; at 7, 8.2 and 8.3) ends the command at once, nothing said and nothing changed. The first arc counts, which varies at
random in AutoCAD at REVCLOUDARCVARIANCE 1; the points after the first go on whatever their distance.

Grips of a revision cloud, while REVCLOUDGRIPS is ON, are the few grips of the shape the cloud goes round, as AutoCAD 2021's
`GetGripPoints` gives them (run in its console through a plugin). A closed cloud of six vertices or more with the REVCLOUD data
whose vertices all lie on one circle has the grips of the circle: the centre, then the quadrants to the right, to the left, above
and below. Any other has a vertex grip at each corner of its path, from its first vertex, and a middle grip at each side that
follows: the corners are the vertices where the direction changes (the first vertex always), and a corner the arcs cut off, a
vertex before it and one after it with the chord between them leaving the lines of both sides, is the point where the two lines
meet, so that the cloud round the rectangle (0, 0) to (60, 40) with arcs 10 long has 8 grips, (0, 0), (0, 20), (0, 40), (30, 40),
(60, 40), (60, 20), (60, 0), (30, 0), and the cloud round the polygon (100, 0), (160, 0), (160, 40), (130, 60), (100, 40) has 10,
(130, 60) among them, which is no vertex of it. An open cloud, one of fewer than six vertices and a polyline with no cloud data
keep the grips of a polyline; so does every cloud with REVCLOUDGRIPS OFF. A grip dragged draws the cloud again along the new
shape, in place and as one undo step: a corner is moved to the point, a side by as much as its middle grip was, the centre of a
circle likewise, and a quadrant gives the circle the radius that reaches the point. The arcs are 1.1 times the mean chord of
the cloud before (a cloud of 20 arcs 10 long, its top middle dragged up 5 on a rectangle 60 by 40, is 19 vertices 11 apart; one
of arcs 40 long round a rectangle 120 by 100 is drawn again with arcs of 41.657), laid from the first vertex, the last arc taking
what is left, bulging the way they did, the data of the cloud kept. A cloud too small for two arcs is refused. The grips of a cloud
with few grips have no grip menu. Left as it is: AutoCAD's own rule for which polyline is a cloud (it ignores the data, and takes
a polyline whose arcs are 110 degrees) and the ellipse it fits to some clouds, whose axes it finds from the vertices only roughly.

TABLE (TB) shows the Insert Table dialog ([`CadInsertTableRequest`](xref:OpenCAD2D.CadInsertTableRequest)),
asks `Specify insertion point:` (or two corners for Specify window) and opens the title for typing in the MTEXT editor:
Tab goes to the next cell, Shift+Tab to the one before, Enter to the one below and Esc ends. Tab in the last cell adds a
row under it, as AutoCAD's table editor does, of the cell styles and the height of the last row and empty, and goes to its
first cell; the row is an undo step of its own. While a cell is typed in, its row grows to hold the lines as they come and
shrinks back as they are taken out, never below the height it stood at, and the rows under it move down with it, as
AutoCAD's in-place editor shows them: in AutoCAD's Standard style a data cell typed with two lines makes its row 15.07
high instead of 9, with three lines 22.57, and the editor stands where the cell now is. The table is drawn anew from a
preview of the words ([`CadTableLive`](xref:OpenCAD2D.CadTableLive)) only while a row differs from what it
stood at, and costs one cell's layout a key (1.4 ms in a table of 50 rows by 20 columns, against 89 ms to lay the whole
table out); nothing is written to the drawing until the editor closes, which is one undo step with the rows the preview
showed, and Esc leaves the table as it was. Five columns 63.5 wide and
four rows of data of AutoCAD's Standard make a table 317.5 wide and 56 high, its title 11 high and its other rows 9.
When placed by a window (-TABLE with Auto columns and a fixed row count, as measured in AutoCAD 2021; Specify window in
TABLE follows the same rule), any window height above the minimum is added equally to every row (for metric Standard with four data rows, a 120-high window makes the
title 21.6667 and the other five rows 19.6667; -TABLE with Auto columns and fixed rows always starts from one-line
minimums regardless of the remembered cell height), while windows at or below the minimum height (including zero height)
still make the table at its minimum row heights (11 and 9 in metric Standard). Fixed columns placed by a window divide
the window width and clamp each column to the style's minimum width (header text height plus both horizontal margins —
7.5 in metric Standard, or title text height plus both horizontal margins for a single column) even on a zero-width
window, without changing the remembered cell width in -TABLE.
A table is drawn with its first row in the Title cell style of its table style, its second in the Header and the rest in
the Data, each look a cell does not give of its own; where the table or its style leaves the title out, the first row is
the header, and where the header is left out too, every row is data, as AutoCAD 2021 reads such a table.
-TABLE prints the current style banner (`Current table style: Standard  Cell width: 63.5000  Cell height: 1 line(s)`), asks the columns (`Auto` to fit columns across a picked window without overwriting the remembered column count, `from Style` — which ends immediately when no style holds a starting table, or `data Link`), the rows of data (`Auto` to fit rows into the picked window without overwriting the remembered row count, or 1 to 32767, re-prompting with `Value must be positive and nonzero.` on non-positive values, as in AutoCAD 2021) and the insertion point or first/second corner (`Style` — prompting `Enter table style name <Standard>:`, refusing unknown names and `?` with `Invalid table style name.`, and leaving `CTABLESTYLE` unchanged, whereas picking another style in the `TABLE` dialog still sets `CTABLESTYLE` in the new table's undo step, `Width` — `Enter cell width`, `Height` — `Enter minimum cell height`, multiplying the title, header and data row heights by the chosen line count) on the command line, and TABLEDIT a cell
A table cell whose words are taken out in the cell editor and closed with Enter, Tab or a click away is written empty; Esc leaves the cell as it was. TABLE and -TABLE in a drawing of R12, which has no place for a table, write `A drawing of R12 holds no table.` and end at once (AutoCAD 2021 opens such a drawing as a current one and makes the table; OpenCAD2D keeps the drawing's version).
to type in (returning silently when empty space or a table on a locked layer is picked, and stopping rather than opening a content-locked cell); a double click or F2 on a cell runs it. TABLESTYLE (TS) shows the Table Style dialog
([`CadTableStyleEditor`](xref:OpenCAD2D.CadTableStyleEditor)); a style changed draws its tables anew. A double click on a style in the list of the Table Style dialog, as in the Text Style, Dimension Style, Multileader Style and Multiline Style dialogs, makes it current, as Set Current does; Modify… is its own button. The Format of a cell style in the Modify Table Style dialog opens the Table Cell Format dialog and keeps the kind of data, its unit and the format string in the style (`DxfTableStyle.DataType`, `SetDataType`, `Format` and `SetFormat`, groups 90, 91 and 1 of each cell style, written by a file of AutoCAD 2007 or later); the starting table and the type of a cell style stay grey. A
click in a cell selects it with the Table Cell tab ([`CadTableEditor`](xref:OpenCAD2D.CadTableEditor)):
rows and columns put in and taken out, cells merged and unmerged, their alignment, fill and borders, the arrows moving
the cell and Delete emptying it, each one undo step that draws the table anew in its block. A number typed in a cell is
kept as a number, as AutoCAD 2021 reads a text it parses: 1 is the whole number 1 and 007 the whole number 7, 1.5 a
number shown in the drawing's units (1.5000 at LUNITS 2 and LUPREC 4, 1.50 at LUPREC 2), 1e3 one shown 1.0000E+03, and
1/2 one of 0.5 shown 1/2 (1-1/2 and 1 1/2 shown 1 1/2, 1/3 shown 5/16 at LUPREC 4), each set top right where the cell has
no alignment of its own; 1,5 is the point (1, 5, 0), shown 1.0000, 5.0000, 0.0000. The autofill counts each on in its
format, 1.5 to 2.5000, 3.5000 and 4.5000 and 1/2 to 1 1/2, 2 1/2 and 3 1/2, and copies a point. A number typed over a
number keeps the cell's kind and format, as AutoCAD keeps them: 12 over 1.25 is shown 12.0000, and 1.5 over the whole
number 12 is the whole number 1. Thousands typed with commas, 1,500, are a number of the thousands format (the whole
number 1500 of `%th[\,]` shown 1,500; 1,500.5 shown 1,500.5000; a comma before other than three figures, as 1,50, is a
point), and a length in feet and inches, 12'6", 12'-6", 12'6-1/2" or 6 1/2", is a number of inches (12'6" the number 150
shown 12'-6"; 6.5" and 12.5' a number of the engineering units, shown 0'-6.5000" and 12'-6.0000"), each set top right;
a length with a space before its figures, 12ft and 12"6 are not read as lengths and stay text. A date or a time, in the
order of the culture of the machine, is a date of the kind 8 (the 16 bytes of a SYSTEMTIME in the groups 92 and 310) of
the format AutoCAD 2021 gives it: 1/1/2020 of `%x`, shown 1/1/2020; 12:30 of `%X`, shown 12:30:00 PM, a time of the day
being on 30 December 1899; and 1/1/2020 12:30 of `%c`, shown 1/1/2020 12:30:00 PM. A month in words (Jan 1 2020, 1 January
2020), a year of two figures (1/1/49 is 2049 and 1/1/50 is 1950), no year (the present one), 12:30 PM and 1:5 are read as
well; a day or a time that does not exist (2/30/2020, 24:00), a fraction of a second (12:30:45.5), a weekday, a zone and
a point as the mark (3.4.2020 in en-US) stay text. A date typed over a date keeps the cell's format and shows in it
(`%d/%m/%Y` shows 3/7/2020 as 07/03/2020), and the editor opens a date as 1/1/2020, 12:30:00 PM or 1/1/2020 12:30:00 PM
whatever the format. The editor opens a number as AutoCAD 2021's
`GetTextString(FormatOption.ForEditing)` writes it ([`DxfTable.TextStringForEditing`](xref:GeometryHelper.Dxf.DxfTable.TextStringForEditing(System.Int32,System.Int32))),
the number as it is to 16 figures with its zeros and the places of its units left off: a cell that shows 1.5000 opens as 1.5,
a third as 0.333333333333333, 1e3 as 1.000000000000000E+03, 1/3 as 10923/32768, 12.5 in feet and inches as 1'-0 1/2" and a
point as 1.5, 2.25, -0.1; the words that opened are kept when they are given back. A text typed over a cell of a number
or a point is refused, the message "Cell C3 holds a number, and "abc" is not a number." and the cell left as it was, as
AutoCAD 2021's SetValue of it throws eInvalidInput (12mm, 1/1/2020 and 12:30 too, and a number over a point or a point over a number);
so is anything that is no date or time over a cell of a date ("Cell A3 holds a date, and "abc" is not a date.", a number too);
empty words still clear the cell. In a cell that holds no number, b1 and 12mm stay text, as does a number in a cell made to
hold text. Drawn anew,
each row grows to
hold its cells, as AutoCAD lays a table out: a cell's words wrap at the cell's width less its margins, as an MTEXT of that
width, and need their actual height and the margins above and below; a row is as high as its tallest cell needs and is never
made lower, and never lower than one line, four thirds of the text height, of its first cell: in a table whose data is 8 high a
first cell given a height of 6 makes its row 11, not the 13.67 the cells beside it at 8 would (a second cell of 12 holding one
word makes 15, its word and the margins, and an empty cell beside the first adds nothing). In AutoCAD's Standard, "HEA300 S355 with end
plates both sides" in opencad2d in a column 30 wide takes four lines (HEA300, S355 with, end plates, both sides) and makes its row 30.41 high, as AutoCAD 2021 laid it
out, and the row keeps 30.41 when the words are made short again. Cells merged across rows grow the rows they span
together: the rows are first as high as their own cells need, then each block, taken in the order of its top left cell,
row by row, shares its need among its rows in proportion to the heights they stand at, as AutoCAD 2021's GenerateLayout
did (12 lines in two rows of 9 need 90.43 and make 45.21 each, not 9 and 81.43; in rows of 12 and 20 they make 33.91 and
56.51; a block over rows that already hold its words changes none). A row is laid out by the text height and the text style
of the cell's own, else those its table keeps of its own for the kind of row, else its table style's: a table of its own
data height of 8 makes an empty data row 13.67 high (8 times 4/3 and two margins of 1.5), where its style's 4.5 made it 9. A block cell
whose block is not fitted to the cell asks the box its extents fill at the cell's scale and turn, and the margins: a block 10 by
40 at scale 1 makes its row 43 and, at scale 2, 83; across two merged rows of 8 it makes 21.5 each (41.5 at scale 2), shared as
the words of a merged block are; one wider than its column widens the column, 100 wide making a column of 30 103, the columns
laid out before the rows; turned 45 degrees it asks the 38.36 its turned box and the margins make in both. A block fitted to its
cell asks nothing and is drawn at the scale that fits its box, turned, in the cell less its margins. The least a column is
dragged to or set to ([`CadTableEditor.MinimumColumnWidth`](xref:OpenCAD2D.CadTableEditor.MinimumColumnWidth(GeometryHelper.Dxf.DxfTable,System.Int32)))
is the 9 of two margins and the title's text of 6, or where a block cell not fitted to its cell starts in the column, the
width its block asks and the margins if that is more: a block 30 wide makes 33, 63 at scale 2 and 31.28 turned 45 degrees,
and a block across two columns asks the one it starts in alone. A block cell in the first column still stands its row at the one line, 4/3 of
the text height and the margins, 9, fitted or not (a block 2 by 2 in rows of 3 makes them 9, not 5). The words of an attribute
definition of the block are in its extents, as AutoCAD 2021 counts them: those the cell gives it, else its own, none where
they are empty or the definition is invisible, a constant definition its own whatever the cell gives (a block 20 by 4 and a definition at x 22
of words 15.9 wide makes a column 40.9 wide at 2.5 high, 22 + 15.9 and the margins), measured in the fonts of the drawing, or
of the document where the drawing names none; a definition whose font is not found is left out, as it was. AutoCAD lays a
block out by two boxes where its definition is not constant. The room it takes, the least a column or row of an unfitted block
may be and the box the block is aligned in its cell by, is the box of the words in Arial (arial.ttf, found in the fonts of the
drawing, the document and Windows), whatever the font of the definition's style: 4.66, 6.79 and 15.91 wide for AB, M12 and
DEFAULT at 2.5, where txt.shx makes 4.17, 5.83 and 16.67, a block 20 by 10 with AB at x 22 asking a column of 22 + 4.66 and the
margins, 29.66. The scale that fits a block to its cell comes from the box of the words in the definition's own font, in one
pass of AutoCAD's layout: the block with AB, in a cell 40 wide, is fitted at 37 over 26.17, 1.41401, and the column, which that
scale gives 26.66 of Arial to hold, is widened to 40.69607, where the block fills it by its Arial box (a constant definition is
the same box in both, and a block with none has one). The presenter does that pass, and draws a block fitted in a cell it has
not widened at the scale that fits the wider of the two boxes, 1.38787, inside it; it asks nothing of the least a drag of the
column goes to, as AutoCAD's MinimumColumnWidth does not. AutoCAD run twice (its `GenerateLayout` and `RecomputeTableBlock`
both) goes on from the widened column, 1.44061 and 41.40525 for that block, and a third time further, 1.8 % a pass: the
presenter does it once and keeps the scale in the cell's 144, as AutoCAD stores it, so that a table drawn again finds the block
fitted to its widened cell and does not widen it again; a column set to another width is fitted anew. Each ATTRIB of the INSERT
in the table's block is drawn at the scale and turn of the block. A cell written in a table of 100 rows of 20 columns
is written and drawn in about 50 ms.

A table style keeps the true colours and book colours it has through every change that does not give another colour, and
keeps the margins its kinds of rows have of their own unless the margins are changed. A cell's fill and borders take a true
colour. A drawing of AutoCAD 2000 has no true colours: one typed or pasted there becomes the nearest colour of the index. A
table copied by SCALE with Copy has its margins scaled, as SCALE scales them: margins of 3 are 6 at a factor of 2. Rows and
columns are sized by the margins each cell is drawn with, so a table style whose data rows have margins of their own (2.5 by
4 under a title of 1 by 0.8) makes a data row of one line of 4.5 high 14, where the style's own margins would make 7.6. A row is raised for a word too long for its cell, broken
between its letters, and not for words turned a quarter, which run up or down their cell.

TABLEEXPORT (Export of a table's right-click menu) asks `Select a table:` (asked again, `Object selected is not a table.`,
for any other object), then the file, by the window's Export Data dialog of Comma Delimited (*.csv) or, with FILEDIA 0 or
no window, `Enter file name <file>:`, and writes the table as comma separated values: a line for each row ended by a
carriage return and a line feed, a field for each column holding the text of the cell as it shows, its formatting codes
taken off (`{\fArial|b1;Bold} plain` is `Bold plain`, `\S1/2;` is `1/2`), the fields of a block of merged cells but the
first empty, a field with a comma, a double quote or a line break put in double quotes and its quotes doubled. A table of
two rows holding `Name`, `Qty`, `Nut, M8` and `12` gives `Name,Qty` and `"Nut, M8",12`. AutoCAD 2021's console says `Select a table:` and
`Object selected is not a table.` just so, but ends the command after the pick with no file question (FILEDIA 0 too) and writes
nothing, so the layout of its file is still the documentation's. The file is written in the
system's ANSI code page (named outright, so the same on .NET Framework and .NET 8; UTF-8 where the system gives none), `.csv` added to a name with none; a file that cannot be written says `Can't  open file.` (two spaces,
as AutoCAD 2021 spells it), and nothing is said when it is written. The drawing is not changed, so the undo step of TABLEEXPORT holds no edit.
The table menu's Table Style items stay grey: Save as New Table Style and Set As Table in Current Table Style keep a
starting table in the style, which the library's table style does not hold.

### Data links and data extraction

DATALINK opens the Data Link Manager (a drawing of AutoCAD 2007 or later; with no window it lists the links). A data link
is a DATALINK object of the drawing's ACAD_DATALINK dictionary, made as AutoCAD 2021 makes the link of its Excel adapter
(`AcExcel`, read from the Data Links sample drawing): its tooltip, its connection string (`parts.xlsx!Sheet1!A1:C5`; the
sheet alone for the entire sheet, the name alone for a named range), its options, its update options (`0x1C0001` as AutoCAD
sets them: update row heights and column widths, allow writing to the source, the `0x20000` flag where the workbook's formatting
is not used), when it was last updated, the objects it is tied to and its custom data (`ACEXCEL_UPDATEOPTIONS`,
`ACEXCEL_CONNECTION_STRING` and `ACEXCEL_SOURCEDATE`, the date of the file as a SYSTEMTIME). The sources are an `.xlsx`
workbook and a `.csv` file, read by code of the presenter's own (no Excel): shared and inline strings, numbers shown as their
formats show them (percent, thousands, decimals, dates and times), booleans, the value last kept with a formula (nothing
is evaluated), a cell's alignment, fill and text colour. A workbook of the older `.xls` kind is told so and not read. The
manager's New Excel Data Link (name, file with its full, relative or no path, entire sheet, named range or range, a preview,
Use Excel formatting and Allow writing to the source file), Edit, Rename, Delete (`The data link is being used and cannot be
deleted.` while a table uses it) and Update are each one undo step; a name in use says `Data link name in use.`

A table is linked to a link by Link Cell (the Table Cell tab and the cell's `Data Link...`, which opens Select a Data
Link), by TABLE's `From a data link` or by -TABLE's `data Link` option (`Enter the name of a data link or [?]:`). The data is
put in from the cell, rows and columns added to hold it, a merged title in the way made single cells, and the block is linked as
one range in the table's TABLECONTENT as AutoCAD links one. DATALINKUPDATE asks `Select an option [Update data link/Write data
link] <Update>:` then `Select objects or [Data link/all data linKs]:` (tables, a link by name with `?` to list, or all) and
says `n data link(s) updated successfully.`, `could not be updated`, `written out successfully`, `could not be written out` or
`do not allow their data to be written out`, as AutoCAD 2021's string tables give them. An update reads the source again and
makes each table's block the size of the data again, the rows and columns it adds or takes out moving the references of the table's
formulas as Insert and Delete of a row or column do (a formula in B1 that reads A6, with two rows added in the block above it, reads
A8 afterwards); Write puts the table's cells back in the workbook or the CSV file, the other cells and parts as they were: in a workbook only
the cells whose words differ from what the workbook shows are written (12.345 shown as 12.35 in the format 0.00, or 1/3 shown as
General shows it, is left as it is when nobody edited it), a cell with a formula is left, and a cell that holds a number, a
percentage, a date, a time or TRUE/FALSE keeps its type and its format where the new words read as one (10% typed over 25% leaves 0.1 in
the percent format, 2.5 mm over 7.5 in the format 0.0 "mm" leaves 2.5, 05/01/2024 over a date shown dd/mm/yyyy leaves the 5th of
January and 12:45 over a time shown h:mm leaves 0.53125, the date read day first or month first as the cell's format shows it back,
and as words where it would not show as typed), so that the formulas that use the cell go on working; a number typed over a cell of
words is written as a number unless the cell's format is text (@), and words that do not read as the cell's type are written as words. The cell menu's Data Links (Edit Data Link, Update Table Data
Links, Download Changes from Source File, Upload User Changes to Source File, Detach Data Link) and the ribbon's Link Cell,
Download from Source and Upload to Source do the same.

DATAEXTRACTION (alias EATTEXT, the Extract Data button of the Insert tab's Linking & Extraction panel) is the Data Extraction
wizard of eight pages: Begin (a new extraction, a .dxe as a template, or one to edit; Next asks where the .dxe is saved),
Define Data Source (drawing files and folders, the current drawing, or the objects selected, which closes the wizard for the
picking and shows it again at the page; extract from blocks, xrefs, model space only), Select Objects (the object types and
block names with their counts, merged case-insensitively and ignoring erased attribute definitions, Display all, blocks only, non-blocks only, blocks with attributes only, in-use only),
Select Properties (by category: Attribute, Dynamic Block — with angular dynamic properties converted to degrees — Drawing, General, Geometry, Misc), Refine Data (the columns in their
order, renamed, combine identical rows with a Count, the Count and Name columns, a sort, a filter of AutoCAD's eleven
conditions applied to individual objects before combining identical rows and to `Count` after combining, a preview), Choose Output (a table in the drawing, a file of `.xlsx`, `.csv` or `.txt`) and Table Style (the style
and the title). Finish saves the settings, writes the file and asks `Specify insertion point:` for the table. The table is
made of a title row (merged), the header row and the data rows; its header and data cells are one range linked to a data link
named `Data Extraction - file.dxe`, adapter `Autodesk.AutoCAD.DataExtraction.DxDataLinkAdapter`, options 5, update options
`0x60000`, connection string the .dxe's name, as AutoCAD 2021 wrote it in its Data Extraction sample. DATALINKUPDATE runs the
extraction again from the .dxe on the drawing as it stands and makes the table's block the size of the result. -DATAEXTRACTION
asks the same by the command line: `Enter name of an existing data extraction file or [New] <New>:`, what to extract from, the
types and properties (names separated by commas, All, or ? to list), the combining and the Count and Name columns, a column to
sort by, the table and its title, an output file, and the .dxe's name. The .dxe is XML of the presenter's own
(`OpenCAD2DDataExtraction`): the .dxe AutoCAD writes is a serialised .NET object that only AutoCAD reads, and is refused
in words, as the presenter's is not read by AutoCAD. A table of a drawing before AutoCAD 2007 is inserted with no link and
the command line says so. Not built: sheet sets as a source, `.xls` and `.mdb` output, Link External Data, formula columns, totals
footers, folder monitoring, an xref's own objects, the notifications of out-of-date tables.

While cells are selected the table is framed by its column letters (A, B ... Z, AA) and row numbers, those of the
selection on amber, as AutoCAD 2021 draws them with TABLEINDICATOR 1; TABLEINDICATOR 0 hides them, and the variable is
kept on the machine, as AutoCAD keeps it in the registry. Their fill is Table Indicator Color, on the right-click menu of
a whole table and in Options › OpenCAD2D › Colours. A press in a cell dragged across others selects the range from it to
the cell under the cursor, held at the table's edge off it and grown to every merged block it meets, so that a range
touching the title takes every column. The cells carry a grip at the middle of each side and the autofill diamond at
their bottom right corner. An edge grip moves that line of the table: the column left of it (or the row above it)
changes alone and the table grows or shrinks with it; no column goes narrower than AutoCAD's minimum, its two margins and
its tallest text (9 in Standard), nor a row lower than its text needs. The autofill diamond dragged down, up, right or
left fills the cells passed over from the selection ([`CadTableDrag`](xref:OpenCAD2D.CadTableDrag)),
showing their coming values and the last one in a tip: a 1 dragged three cells down gives 2, 3 and 4, and dragged up
counts back, as AutoCAD 2021 fills them; a right click while dragging chooses Fill Series, Fill Series Without
Formatting, Copy Cells, Copy Cells Without Formatting or Fill Formatting Only. A whole table selected has its move grip at
the top left, a column grip at each line between columns, which moves the line with the table's width kept (with Ctrl
the column left of it alone changes and the table follows), stretch grips for its width, its height and both, and the
table breaking grip, drawn grey and not offered. A line dragged shows the new line dashed and "C width = 38.0000" or
"Row 3 height = 15.0000", or with dynamic input a field over the table (left of it for a row) that takes the size typed;
Esc drops it, and each drag is one undo step (Autofill, Column Width, Row Height, Table Size). The drags follow the
object snaps, ORTHO and polar tracking from the grip, as the other grip drags do: with Endpoint on, a column's line
dragged near the end of a line at 53 goes to 53, and with ORTHO the corner's stretch grip dragged right and a little down
stretches the width alone. A table whose rows flow up is worked the same way from its first row at the bottom: the line
over its fourth row dragged up 6 makes that row 6 higher, and a 1 dragged up three cells gives 2, 3 and 4. The
right-click menu of cells is AutoCAD's: Cut, Copy, Paste, Cell Style, Background Fill…, Alignment, Borders…, Locking, Data
Format…, Match Cell, Remove All Property Overrides, Data Link… (or the Data Links submenu when the cell is linked), Insert (Block…, Field…, Formula), Edit Text, Delete All Contents,
Columns and Rows (Insert, Delete, Size Equally, Resize), Merge, Unmerge and Properties work; Manage Content…
and Quick Properties are grey. Columns › Resize and Rows › Resize start the drag of the selection's right (or bottom) line as though its edge grip
had been clicked: the line follows the cursor, and a click, Enter or a size typed makes it.

**Table cells: Cut, Copy, Paste, Match Cell, Locking, Data Format, Cell Styles, Borders, Block, Field and Formula.** The Table
Cell tab and the right-click menu of cells do the rest of what AutoCAD 2021's do to a cell, each one undo step.
Ctrl+C and Ctrl+X on cells selected take them as a snapshot
([`CadTableCellClip`](xref:OpenCAD2D.CadTableCellClip), held by the window for any of its drawings): each cell
with its words as they were typed (or its number with its kind, unit and format, its block with its scale, turn and attribute
values, its field or formula) and its own look (alignment, text height, style and colour, fill, the four borders), and the
blocks of merged cells within them. Cut then takes the contents out as Delete does and keeps the look. Ctrl+V gives the
cells to the range selected from its top left cell; a range of whole multiples of the cells copied is filled with them side by
side (A3:B3 pasted into A5:D7 makes three rows of two pairs), what falls past the table is left out, the merges the paste meets
are taken out, and the references of a formula pasted move by the rows and columns it moved (`=Sum(A1:A3)` of A4 pasted into B5
is `=Sum(B2:B4)`; `$` holds one). Paste with nothing held is left to PASTECLIP. MATCHCELL (Match Cell) asks `Select source
cell:` (the cell selected when the button is pressed) and `Select destination cell:` until Enter, giving each the source's look
and its data format, the words kept. Cell Locking sets Unlocked, Content Locked, Format Locked or Content and Format Locked in
the TABLECONTENT of the table ([`DxfTable.SetCellState`](xref:GeometryHelper.Dxf.DxfTable.SetCellState(System.Int32,System.Int32,GeometryHelper.Dxf.DxfCellState))),
which a table of none is given first; a cell locked in its content refuses typing, Delete, Cut, Paste, Autofill and a block,
field or formula, one locked in its format refuses its alignment, fill, borders, data format, cell style and Paste, each
said as `The cell A3 is locked: its content is not changed.`; the locks of a file AutoCAD wrote are kept and honoured, and
reach a DXF and a DWG of R2007 or later. Data Format opens the Table Cell Format dialog (Custom Table Cell Format…) on the kind,
unit and format of the first cell, or a kind chosen in its menu gives its usual format at once: Angle (`%au`), Currency
(`%lu2%pr2%ps[$,]%th44`), Date (`%x`, `%X`, `%c`), Decimal Number, General, Percentage (`%lu2%pr0%ps[,%]%ct8[100]`, 0.5 shown
50%), Point, Text and Whole Number, with a sample of 1234.5678 written so; leading and trailing zero suppression write `%zs4`, `%zs8` and `%zs12` matching AutoCAD 2021, while the zero-feet and zero-inches bits of the format are kept through the dialog; a cell of a number shows its format as the library
writes it, the prefix and suffix (`%ps`) and the factor (`%ct8`) included. Cell Borders… opens the Cell Border Properties
dialog: the lines chosen (All, Outside, Inside, Bottom, Left, Top, Right, or No Border to hide them all) are given the
lineweight and colour chosen; the linetype, double line and its spacing are greyed, as the DXF of R2000 to R2018 holds no group for them.
The Cell Styles box lists the table style's cell styles, Title, Header and Data and those made with Create New Cell Style… (a
name and the cell style it starts with, kept in the table style's CELLSTYLEMAP, id 101 on:
[`DxfTableStyle.AddCellStyle`](xref:GeometryHelper.Dxf.DxfTableStyle.AddCellStyle(System.String,System.String))), and Manage Cell Styles…
(New, Rename, Delete; Title, Header and Data stay; a cell style a table has a cell in is not deleted, as AutoCAD 2021 refuses it: give the cells another style first).
A cell given a cell style takes its look as its own overrides and its id in
its TABLECONTENT ([`DxfTable.SetCellStyleId`](xref:GeometryHelper.Dxf.DxfTable.SetCellStyleId(System.Int32,System.Int32,System.Int32))); the
user's cell styles stay in a DXF, a DWG keeps the three and the looks the cells were given. Insert › Block… puts a block of the
drawing in the cell as a block cell (AutoFit, or a scale, and a turn; the cell's block attributes take their definitions' text:
[`DxfTable.SetBlockTableRecord`](xref:GeometryHelper.Dxf.DxfTable.SetBlockTableRecord(System.Int32,System.Int32,GeometryHelper.Dxf.DxfBlockTableRecord,System.Boolean))).
Insert › Field… opens the Field dialog and shows the words the field comes to, the field kept in the cell
([`DxfTable.SetFieldCode`](xref:GeometryHelper.Dxf.DxfTable.SetFieldCode(System.Int32,System.Int32,System.Int32,System.String))).
Insert › Formula (Sum, Average, Count, Cell, Equation) runs EDITTABLECELL, which asks `Select a table cell:`, the kind, and the
corners of the range (`Select first corner of table cell range:`, `Select second corner of table cell range:`) or the cell
or the words of the equation, and writes `=Sum(A3:B4)`, `=B2` or `=A1*B1+2` as AutoCAD 2021 writes a formula (a field of the
evaluator AcExpr). The cell shows what the formula comes to (a whole number where every number in it is whole, as `=2*3+1`
is 7), and every formula and field of the table is worked out again after each edit of it (in passes, until none changes a cell, so a formula that reads another's result follows it; the cells of a
loop are found first), in the same undo step, and when the drawing is opened or saved by FIELDEVAL; a cell of words in a formula, or a
division by nought, shows `#####`, and so does a formula that reads its own cell, directly or through other formulas (AutoCAD 2021
does not go round again, so it is the same at every update). Sum, Average and Count take ranges and cells (`Sum(A1:A3, C1)`); an empty cell counts nought
in a sum and is left out of an average and a count, and `Count` always gives a whole number even over decimal cells; a range typed past the table is cut to it. Rows and columns put in or taken out of the table
move the references of its formulas as AutoCAD 2021 moves them: with a row put in above row 4, `=Sum(A3:A5)` becomes `=Sum(A3:A6)`, with row 4
taken out `=Sum(A3:A4)`, a `$` anchor going along, and a reference to a cell taken out becoming `#ERR` (`#####`). A number may be written
in scientific form, `3e9`, `1.5E-3*2`, `2E+2` (with digits after the `e`), in a formula of a cell and in a field's `\AcExpr`: it is a real
number, never a whole one. In a field a whole number past 32 bits shows `####` (`3000000000`, `2147483647+1`) and `3e9` or
`3000000000.0` does not; a cell shows `3000000000` as that number.

MLEADERSTYLE (MLS), and the last item of the multileader style box of the Annotate tab, show the Multileader Style
Manager ([`CadMLeaderStyleEditor`](xref:OpenCAD2D.CadMLeaderStyleEditor)): Set Current, New…, Modify…
and Delete, which is refused for Standard, the current style and a style a multileader is drawn in. A double click on a style makes it current. A drawing of no
multileader style is given Standard first, metric: arrows 2.5, a break of 3.75, a landing of 8, text 2.5 high and a
landing gap of 2. Modify writes the Leader Format, Leader Structure and Content tabs into the drawing's MLEADERSTYLE and
gives every multileader of the style its values, those it has of its own kept: a style's text made 2.5 high leaves a
multileader whose words were set 6 high at 6. The Symbol list of Leader Format shows each arrowhead with its picture, as
AutoCAD's list shows it and as the First, Second and Leader lists of the Dimension Style dialog show theirs, a user arrow
drawn from its block. Each of those lists ends with `User Arrow...`, under a line, which opens the same Select Custom
Arrow Block as Leader Settings does (below), the dialog dimmed under it: OK makes the block named the arrow of the
list (of First, DIMBLK, DIMBLK1 and DIMBLK2; of Second, DIMBLK2; of Leader, DIMLDRBLK; in the multileader style, its
arrow block), lists it above `User Arrow...` and the sample shows it, drawn as an INSERT of the block at the tip of
each arrow, as big as the arrow size and turned to point the way; Cancel leaves the arrow as it was. The name is saved
with the drawing.
MLEADER asks `Specify leader arrowhead location or [leader Landing first/Content first/Options]
<Options>:` and remembers both the chosen placement order and the last keyword picked at each of the four first-prompts (arrowhead, landing, MText content-first and block content-first) independently across runs: `leader Landing first` asks the landing before the remaining leader vertices and arrowhead, `Content first` asks the text box corners (`Specify first corner of text` / `Specify opposite corner`, refusing invalid text with `Point or option keyword required.`, or `Specify insertion point for text or [OVerwrite/...]` when the style carries default text) or block insertion point (`Specify insertion point for block`) before the leader vertices and arrowhead (anchoring right-side MText at its picked left edge with the landing past its measured width — falling back to `0.7 × height × characters` when the drawing's font is not loaded — and projecting block arrowheads from the resolved landing), and `Options` (or Enter) offers `Leader type` (`Straight`/`sPline`/`None`), `leader lAnding` (`Use landing` and fixed landing distance, rejecting negatives with `Value must be positive.`), `Content type` (`Block`/`Mtext`/`None`), `Maxpoints` (reading the style's `MaxLeaderSegmentsPoints`, rejecting negatives with `Value must be positive.` and `1` with `Invalid Input.`, with `0` asking `Specify next point or [End] <End>:` unconstrained in every placement order), `First angle`, `Second angle` (reading the style's constraints, accepting only `15`, `30`, `45`, `60`, `90` and `180` degrees and rejecting other numbers with `Invalid Input.`, applying `First angle` to the arrowhead segment, `Second angle` to the next segment from the arrowhead, and leaving further segments unconstrained) and `eXit options`. When the current style sets `DefaultMText`, arrowhead-first and landing-first modes ask `Overwrite default text [Yes/No] <No>:` before `Enter text:`. `Enter text:` opens the in-place MTEXT editor at the landing (at the upper left corner of the box in content-first mode), in the style's text height and text style, as MTEXT does; a line typed at the prompt, in a script, AutoLISP or a program, is the answer as well, and an empty answer draws nothing. DIMEDIT New asks its text the same way. MLEADER draws in the current style (CMLEADERSTYLE, else Standard, keeping AutoCAD 2021's template horizontal attachments `AttachmentMiddleOfTop` on both sides for new/metric drawings, while using `AttachmentBottomOfTopLine` on the right for the imperial Standard auto-created on a drawing read with no multileader style): a
multileader of a style of words and arrows 4 high has words and arrows 4 high. The second point is where the leader lands, as in
AutoCAD 2021: for horizontal attachment (`TextAttachmentDirection = 0`), the leader line runs from the arrow to it, the dogleg goes on from it away from the arrow (comparing the landing against the second-to-last leader vertex — the arrowhead for a 2-point leader — within point tolerance), and the words stand past the
dogleg and the gap, held at their left for a landing on the right and at their right for one on the left (or kept `TopLeft` shifted left by their width — measured in the drawing's font or estimated at `0.7 × height × characters` when the font is not read — when `TextAlignAlwaysLeft` is set), shifted vertically by the side's attachment type (0–8, using the last line's baseline descender depth and the ink-box height when measured, prefixing `\L` for `AttachmentAllLine`, with `AttachmentMiddleOfTop` aligning the first
line's middle with the landing: an arrow at (100, 100), a landing at (150, 150), a dogleg of 0.36 and a gap of 0.09 give words
0.18 high held at (150.45, 150.09); at 1:50 the dogleg is 18, the gap 4.5 and the words held at (172.5, 154.5)); for vertical attachment (`TextAttachmentDirection = 1`), no horizontal dogleg is drawn and the words are placed `TopCenter` (or `TopLeft` shifted left by half their width when `TextAlignAlwaysLeft` is set) above the landing when `landing.Y >= approach.Y` within point tolerance (`approach` being the second-to-last leader vertex, i.e., the arrowhead for a 2-point leader; text at `landing.Y + gap + whole` stacked by the measured ink-box height and `CONTEXT_DATA` base point group 10 at `landing`) or below it otherwise (text at `landing.Y - gap` and `CONTEXT_DATA` group 10 at `landing.Y - 2 * gap - whole`); the first line's
middle is half the words' height and the depth of the last line's ink below its baseline, measured in the font of their text style where the
presenter reads it, as AutoCAD 2021 holds them: "HELLO" of arial.ttf 0.18 high, whose O hangs 0.00307 below the baseline, is held
0.09153 above the landing (154.5767 at 1:50), "B-12", "x" and "TEXT" 0.09, "gjpqy" 0.11646 and "Default_Text" 0.11499 (txt.shx 0.12
and 0.105); a font that is not read leaves half the height. The groups are those of AutoCAD's command, where the library's
template (ezdxf's) writes others: the flow of the words by the style (172 of 5), a background colour of -1073741824, a background scale
of 0, no automatic column height (295 of 0), the overrides of the content type and of 14 and 18 alone (90 of 279552, no override of the
text colour), and in an annotative multileader the scale in its context alone (40 of 50 at 1:50) with the record's own scale the
style's (45 of 1, its override clear). Each change is one undo step. In a drawing
of R2007 or later with no style to draw in, MLEADER first makes Standard current, as AutoCAD 2021 gives a drawing it reads with none (measured): in a metric drawing (MEASUREMENT 1) text and arrows 4, a gap of 2, a landing of 0.36 and a break of 0.125, in an imperial one (MEASUREMENT 0) text and arrows 0.18, a gap of 0.09, a landing of 0.36 and a break of 0.125, and in both right attachment `AttachmentBottomOfTopLine` (group 178 = 6). A new drawing of the presenter's own template has the Standard of AutoCAD's templates instead: acadiso.dwt's in millimetres (text and arrows 4, a landing of 8, a gap of 2, a break of 3.75) and acad.dwt's in inches (0.18, 0.36, 0.09, 0.125), `AttachmentMiddleOfTop` on both sides. That drawing also holds the multileader style Annotative beside Standard, as
both templates do: Standard with the same values, made annotative (scale 1); PURGE deletes it (`Deleting multileader style "Annotative".`) and keeps Standard.
A style of no content draws the leader alone, asking no text, its dogleg from the landing away from
the arrow, as AutoCAD 2021 draws it. A style of block content (Type Block on the Content tab: Source block, one of the
drawing's own blocks, Attachment Center extents or Insertion point, Color and Scale) asks "Enter attribute values" and
each attribute's prompt with its default, "Enter tag number <TAGNUMBER>:", and places the block past the end of the
dogleg (or directly at the landing when the dogleg is disabled): Center extents meets the block's box on the side towards
the arrow (the circle of radius 5 of TAG, landed at (20, 10) with a dogleg of 0.36, stands at (25.36, 10)), while
Insertion point places the block's base point at the dogleg end ((20.36, 10), or (20, 10) with no dogleg), as AutoCAD 2021
places it. AutoCAD's own blocks of the list (Detail callout, Slot, Circle, Box,
Hexagon, Triangle) are not offered. Scale multileaders to layout and Specify scale are greyed while Annotative is ticked.

MLEADERSCALE is the scale of the multileaders drawn next, as in AutoCAD 2021: making a style current, by Set Current or
`CMLEADERSTYLE`, gives it the style's scale (nought for an annotative style), even for the style already current; set by
itself it leaves the style alone, so that with a style of scale 5 current, MLEADERSCALE 2 draws words 4 high at 8 while
the style keeps 5; a new scale of the current style in the Manager's Modify leaves MLEADERSCALE as it is (AutoCAD 2021
changes the style's scale through `entmod` or the .NET API the same way; the Modify dialog itself cannot be run in accoreconsole), and the next MLEADER is drawn at MLEADERSCALE until the style is made current again. While the current style
is annotative (made so in the Modify, or made current) MLEADERSCALE reads 0 and takes 0 only (`Cannot set MLEADERSCALE to that value.` and `*Invalid*` for any other number); the value it held is kept, and
comes back when the style is no longer annotative (set to 2.5 with Five current, Five made annotative and then not: 2.5, not Five's scale 5), as the drawing file keeps it too. Making an annotative style
current keeps the style's own scale, which Annotative ticked off gives.
Nought draws at 1, or through a viewport of 1:10 at 10; a value below nought says `Cannot set
MLEADERSCALE to that value.` followed by `*Invalid*`, and a name of no style at CMLEADERSTYLE `Cannot set CMLEADERSTYLE to that value.` followed by `*Invalid*`. A scale
other than the style's is the multileader's own, as AutoCAD writes it. The variable is kept in the drawing's
DICTIONARYVAR MLEADERSCALE, which AutoCAD 2021 reads (a `$MLEADERSCALE` of the header it ignores), and reads 1 in a drawing
that has none, whatever its current style's scale.

LEADER (LEAD) asks as AutoCAD 2021 does, on the command line: `Specify leader start point:`, `Specify next point:`, then
`Specify next point or [Annotation/Format/Undo] <Annotation>:` (refusing invalid input at its point, format and annotation
option prompts with `Invalid Input.`). Format (`Enter leader format option [Spline/STraight/Arrow/None] <Exit>:`, accepting
`E`/`Exit` and refusing `X`) makes the leader a spline or straight, with an
arrow or none; Undo takes the last point back. The words are typed line by line at `Enter first line of annotation text
or <options>:` and `Enter next line of annotation text:`, or Enter gives `Enter an annotation option
[Tolerance/Copy/Block/None/Mtext] <Mtext>:`: Copy (`Select an object to copy:`, refusing other objects with `Please select
an mtext, text, block reference, or tolerance object.` and looping until a valid object is picked or Enter returns to the
annotation options) clones an MTEXT keeping its layer, colour, linetype, width, line spacing and background fill (with
rotation reset to the UCS X axis and annotative scale contexts dropped), makes a new MTEXT on the current layer and colour from a TEXT picked, or copies an INSERT picked
to the leader's end, its scale kept and turned to the X axis of the UCS, with no hook (an INSERT at (500, 500) scaled 1.5
by 2.5 and turned 0.3 is copied to (10, 320) scaled 1.5 by 2.5 and turned 0, as AutoCAD 2021 copies it); a TOLERANCE
is copied there along the UCS's X, its insertion point on the end where the leader runs right and set back its first
row's width where it runs left, so that its right side meets the end: `{\Fgdt;j}%%v0.1` at DIMTXT 0.18 in Arial copied
to a leader ending at (90, 105) stands at (89.07704, 105), as AutoCAD 2021 puts it, and a leader steeper than 15 degrees
takes a hook as words do: copied to a leader from (200, 40) to (210, 45), the frame stands at (210, 45) and the leader
runs through (209.82, 45), DIMASZ short of the end. Block places an INSERT as INSERT does, None leaves the leader
pointing to nothing, and Mtext opens the MTEXT editor; Tolerance shows the Geometric Tolerance dialog and puts its frame
at the leader's end as Copy puts a copied one, Cancel or an empty dialog leaving the leader pointing to nothing (with no
window to show the dialog, the option is asked again). While the points are picked the leader is previewed at the cursor, its arrowhead and its line or
spline as the leader made there draws them. The leader is drawn by the current dimension style and DIMSCALE: its MTEXT stands
DIMGAP past the last point, to the right where the last segment runs right or straight up or down, and a hook DIMASZ
long runs on to it where that segment is steeper than 15 degrees and `DIMASZ` is above zero (when `DIMASZ` is `0`, no hook
vertex is inserted and `HasHookLine` is false): a leader from (0, 0) to (10, 10) with DIMASZ 2.5 ends
(7.5, 10), (10, 10), its words middle-left at (10.625, 10) with DIMGAP 0.625, or bottom-left at (10.625, 10.625) with
DIMTAD 1, as ISO-25 has it. Every dimension variable other than the
style's is written as the leader's override, as AutoCAD writes them, in the order of their groups: DIMSCALE 2 gives `1070
40, 1040 2` and words twice DIMTXT high, and DIMEXO 0.5, DIMCLRD 1, DIMCLRT 2, the arrow `_Dot` and DIMLWD 0.30 give 42,
176, 178, 341 and 371 in that order. Words typed take DIMCLRT, the current colour where it is BYBLOCK. In a UCS other
than the world's, a moved one too, the last segment is measured along the UCS's axes, as AutoCAD 2021 measures it: the
words run along its X, DIMGAP along it from the end (and DIMGAP up its Y with DIMTAD 1), and a leader steeper than 15
degrees to that X takes its hook along that X, the hook's vertex DIMASZ short of the end; in a UCS turned 30 degrees a
leader from the UCS's (0, 0) to (10, 10) ends at the world's (3.66, 13.66), its hook's vertex at (3.50, 13.57) with
DIMASZ 0.18, its words 0.625 along the UCS's X from there. A frame on a leader to the left there is set back its width
along the world's X and the leader's end moved to the frame's right side, as AutoCAD 2021 does: from the UCS's (0, 400)
to (-10, 400), the end picked at the world's (-208.660, 341.410) moves to (-208.784, 341.872). QLEADER (LE) draws by the drawing's Leader Settings, which Settings or Enter at `Specify first leader point,
or [Settings] <Settings>:` shows where there is a window (with none, the command line says so and QLEADER draws by the
settings the drawing has). AutoCAD 2021 keeps them per drawing, in an XRECORD under the key `AcadDim` of the named object
dictionary with group 90 of 990106, and `CadQLeaderSettings` reads and writes that record as AutoCAD's QLEADER reads it
(checked in its console): 60 the annotation type, 61 the reuse (2 is Reuse Current, 340 the words kept), 62 the text on
the right side and 63 on the left, 64 Underline bottom line, 65 Spline, 66 No Limit, 67 the Maximum points, 68 Prompt for
width, 69 Always left justify, 70 and 71 the angle constraints, 72 Frame text, 170 the tab shown. QLEADER never writes it
itself; the dialog's OK writes it, and the arrowhead as DIMLDRBLK, an override of the current dimension style, in one
undo step. With the defaults it takes three points, asks `Specify text width <0.0000>:` and sets the middle of the words'
top line at the end on the right and of their bottom line on the left; DIMGAP and DIMTAD 0 are written as overrides on
every leader, as AutoCAD 2021 writes them. Each setting is followed as AutoCAD 2021 follows it: a row of the Attachment
tab hangs the words from their top, middle or bottom, `Middle of top line` half DIMTXT above the end; Underline bottom
line writes DIMTAD 1 and stands them DIMGAP above it; Frame text writes DIMGAP below nought; Always left justify asks no
width and sets the words' right edge DIMGAP short of an end on their right; a segment held to an angle takes the point
square onto the nearest ray, (100, 30) held level from the origin being (100, 0), and the preview at the cursor runs to
the point held, so that the cursor at (100, 30) previews the segment to (100, 0); Copy an Object stands the copy of words
by its middle and copies an INSERT or a TOLERANCE as LEADER's Copy does; Block Reference asks the block and INSERT's
prompts; Tolerance shows the Geometric Tolerance dialog after the points and puts its frame at the end as LEADER does;
None ends the leader with no annotation, and so do Tolerance's Cancel and an empty dialog; Reuse Next keeps the next
words or frame, the settings then turned to Reuse Current, which copies them to each later leader with nothing asked,
and copies an INSERT or a TOLERANCE kept to the leader's end as Copy does. In a turned UCS QLEADER raises its words up
the world's Y, as AutoCAD 2021 does: Middle of top line half DIMTXT above the end whatever the UCS. How far the words'
point is raised the leader writes as group 213, DIMGAP left out, as AutoCAD 2021 writes it in any UCS: (0, -0.09, 0)
for Middle of top line at DIMTXT 0.18, (0, 0.09, 0) for Middle of bottom line, their width along X as well where
Always left justify sets them back on the left, and none for the other rows, Underline bottom line and LEADER. Its angle
constraints are held there as AutoCAD 2021 holds them, the way the point was picked read along the UCS's axes but the
point laid off along the world's: in a UCS turned 30 degrees, the UCS's (310, 503) from its (300, 500) held level is 10
along the world's X, and its (305, 510) held to 45 degrees is (7.5, 7.5) on in the world. A leader to words, a frame or a
block made in a UCS other than the world's writes the UCS's X as its horizontal direction (group 211, (0.866, 0.5, 0)
in a UCS turned 30 degrees), one of no annotation the world's X. A leader arrow other
than the style's is written as the leader's DIMLDRBLK override, `1070 341, 1005` and the handle of `_Dot`. The
Arrowhead list of Leader Settings shows each arrowhead with its picture, drawn as a leader draws it, and ends with
`User Arrow...`, which opens AutoCAD's Select Custom Arrow Block over the dialog, Leader Settings dimmed and blocked
until it closes: an editable list of the drawing's blocks (all but layouts, anonymous blocks and external references),
A to Z whatever their case, the block in use as the arrow chosen when it opens, else the user arrow kept, else the first.
OK takes a name typed in either case: the block becomes the arrow, joins the list just above `User Arrow...` and is
written on OK of Leader Settings as DIMLDRBLK and as group 3 of the settings; a name the drawing has not leaves the
dialog open, its box framed orange and the line under it saying `The drawing has no block TAGX.`. In a drawing of no
block the dialog still opens, its list greyed, OK greyed while its box is empty, and the line says `The drawing has no
block to use as an arrow. Make one with BLOCK first, or Cancel.`; Cancel, Esc and the close button leave the arrow as
it was. LEADER and QLEADER are each one undo step.

ERASE of a leader's note (its MTEXT, TOLERANCE or INSERT) leaves the leader pointing to nothing, in the same undo step,
as AutoCAD 2021's ERASE does; a leader erased with its note is left as it was. OOPS brings the note back without the link,
as in AutoCAD. A second `entdel` brings it back without the link too; AutoCAD keeps it only where both `entdel` calls stand
in one LISP expression. `entdel` twice of the leader itself brings it back pointing at the note that stands, with no second
note, as AutoCAD 2021 does. A leader copied with its note (COPY, MIRROR, ROTATE and SCALE with Copy, ARRAY) points at the
copy of the note, and one copied without it points to nothing, as AutoCAD's copies do. The pieces EXPLODE, BURST, FLATTEN,
`-INSERT *` and NCOPY take out of a block point to nothing.

TOLERANCE (TOL) shows the Geometric Tolerance dialog, every box empty, then asks `Enter tolerance location:`, the frame
following the cursor by its insertion point until the point is picked (placed at `UCS.Origin.Z + ELEVATION`, or the snapped
object's world Z when `OSNAPZ = 0`); it is put along the X axis of the UCS in the
current layer and dimension style, each current dimension variable other than the style's written as an override, as
dimensions and leaders write them (DIMTXT 5 typed over ISO-25 gives `1070 140, 1040 5` and rows 10 high), one undo step.
The dialog has two rows of a symbol (the Sym box opens the Symbol
dialog of the fourteen symbols and the blank), two tolerances (the box before a value toggles the diameter sign, the box
after it opens the Material Condition dialog of M, L, S and the blank) and three datums (a letter and its material
condition), then the height of a projected zone with its P and the datum identifier; OK writes them as AutoCAD writes a
TOLERANCE's group 1, a row of nothing left out, a cell left empty kept between its neighbours: the position of a diameter
0.1 at MMC to the datums A, B and C is `{\Fgdt;j}%%v{\Fgdt;n}0.1{\Fgdt;m}%%v%%vA%%vB%%vC`. Cancel, or OK with every box
empty, makes no frame; with no window the command line says so. A frame is drawn as AutoCAD 2021 lays one out (measured
in its console): every row twice DIMTXT times DIMSCALE high whatever DIMGAP, the insertion point the middle of the left
side of the first row, each next row under the one before on that side with its own width, each cell as wide as its
ink and DIMTXT, a cell of nothing taking no room. The words are measured in the dimension style's text style and the
gdt symbols take the room AutoCAD's gdt font gives them, 2/21 of the height either side of most, 1.5/21 of the diameter
and 2.25/21 right of the runouts, drawn with the presenter's own strokes (board GdtGlyphs); words inked past their pen,
as Arial's A and f, set what follows on from their ink. `{\Fgdt;j}%%v0.1` at DIMTXT 0.18 in Arial is 0.92296 wide and
`{\Fgdt;n}0.1{\Fgdt;m}` 1.009563, as in AutoCAD. Lines are in DIMCLRD, words and symbols in DIMCLRT. The snaps End,
Mid, Nearest, Perpendicular, Intersection and Extension take the sides of each row's rectangle alone, none of the walls between
cells or of the symbols (a line through a frame meets the sides of its rows and no wall, and a wall meets no side), and Insertion
the frame's insertion point, as AutoCAD 2021 gives them. Selected, a frame shows one grip, at
its insertion point; MOVE, COPY, ROTATE and SCALE move it as AutoCAD does (SCALE writes DIMTXT and DIMGAP scaled as
overrides), and MIRROR keeps it readable under MIRRTEXT 0, its normal kept, and turns it over under MIRRTEXT 1. EXPLODE
refuses one with `Cannot explode TOLERANCE`, as AutoCAD 2021 does. TEXTEDIT (DDEDIT) and a double click open the
Geometric Tolerance dialog filled from the frame's words, its rows, height with its P and datum identifier read back
from group 1, and OK writes the words it ends with, one undo step. A row written by hand that leaves a box's cell out
is read by what its cells hold: a first cell that is no symbol is the first tolerance, and letters alone where a
tolerance would be are the first datum, so that `{\Fgdt;j}%%v0.1%%vA%%vB` opens as the position, 0.1, to A and B, and OK
writes it in the dialog's layout, `{\Fgdt;j}%%v0.1%%v%%vA%%vB`, drawn the same, a cell of nothing taking no room
(AutoCAD 2021 draws `{\Fgdt;j}%%v0.1%%vA` and `{\Fgdt;j}%%v0.1%%v%%vA` both 1.271051 wide in Arial). Properties shows a frame's Dim style (Misc), Dim
line color (Lines & Arrows), Text color and Text height (Text), each variable as the frame reads it, and writes a value
typed as an override of its style, as a dimension's rows are written. A frame on a leader to the left is set back the
width of its widest row, and the leader holds that width and the height of all its rows (groups 40 and 41), as AutoCAD
2021 writes them.

TEXTEDIT and MTEDIT refuse a TEXT, an MTEXT or a dimension's text on a locked layer before the editor opens, `The object is on a
locked layer.`, and ask for the next object, as AutoCAD 2021 does for a TEXT and an MTEXT (measured in accoreconsole; a dimension
is refused the same way, unmeasured). Nothing is written and no undo step is made.

TEXTEDIT (DDEDIT) picking an attribute definition, and a double click on one in the drawing, in the Block Editor or
through a viewport, open the Edit Attribute Definition dialog: Tag, Prompt and Default, with the % button that puts a
field in the default. OK writes what changed in one undo step, and none where nothing did; Cancel and Esc change
nothing; TEXTEDIT then goes on as after other text (TEXTEDITMODE). The tag is written in capitals and is one word (OK is
grey for one typed otherwise, "!" and other marks are taken; a definition read with no tag, or one with a space, keeps
it and its prompt and default can still be changed), and a tag the block already has is not refused here, as ATTDEF does
not refuse it. The place, style and modes stay, and a justified definition is laid out again for its new tag: a fitted
one gets another width factor and an aligned one another height. A definition that is constant or preset is edited the same way;
one on a locked layer is refused as a text is. A default
that holds a field shows the field's words, and keeps the field while the box is left as it was; codes such as `%%c`
show as typed. The default of a definition of several lines is one box with `\P` between the lines, its % button grey.
Where no dialog may show (a routine, a script, a program driving the app, FILEDIA 0, CMDDIA 0, no window) the command
line asks as AutoCAD 2021's accoreconsole does: `Enter attribute tag <GRID>:`, which refuses a space (`The tag cannot
contain spaces.`), `Enter attribute prompt <Grid letter>:` and `Enter attribute default value <A>:`, Enter keeping each;
a default of several lines typed again goes on with `Enter next line:` until Enter.

TEXTEDIT and MLEADERCONTENTEDIT (which AutoCAD 2021 runs as TEXTEDIT), with the multileader picked anywhere, and a
double click on its words edit the words of a multileader in the MTEXT editor, where they stand, with their height, rotation, width, text style, colour and justification;
closing writes them in one undo step, and the leader is landed for the new words. An annotative multileader opens as
the current annotation scale shows it, and every scale takes the new words, a width dragged in the editor in
proportion to each scale's height. A multileader keeps its words at the top on the left, middle or right, so only that
part of Justification is written; it has a width but no defined height, so the ruler's height handle does nothing, and
Set Mtext Height, Background Mask, Columns and Insert Field are greyed for it. A multileader of
a block or of nothing is passed over by TEXTEDIT, and a double click on it opens Quick Properties, as does one on a
leader line, arrowhead or landing of a multileader with words.

QSELECT and FIND show the window's Quick Select and Find and Replace dialogs, whose logic is
[`CadQuickSelect`](xref:OpenCAD2D.CadQuickSelect) and [`CadFind`](xref:OpenCAD2D.CadFind).
Quick Select compares the rows of the Properties panel over selectable objects (skipping hidden group 60 entities and frozen
or viewport-frozen layers; layers turned off remain in scope): of a plan of 312 lines on layer WALLS among others, Line, Layer,
`= Equals`, WALLS selects the 312, remembers the selection as `Previous` and says `312 item(s) selected.`; `Multiple` lists
Color, Layer, Linetype, Linetype scale, Plot style, Lineweight, Transparency and Hyperlink, and each type's property list is the
Properties-panel-ordered union across the distinct row shapes of that type in scope; numbers are compared within the tolerance of a point,
so Length `= 200` takes a line 200.0004 long. Its Select objects button, at the right of Apply to, hides the dialog
while `Select objects:` asks on the command line; the objects picked become the selection and the dialog comes back with
Apply to: Current selection, its types those of the objects picked, so a line of DOORS and a text picked offer Multiple,
Line and Text. The button is greyed while Exclude or Append to current selection set is chosen. With Append ticked, Apply to: Current
selection looks among every object of the space and not among the selection, as appended matches can only come from what the
selection does not hold already: with one line selected, Line, Layer, WALLS and Append select it and the lines of WALLS; the
types and values the dialog lists follow, and go back to those of the selection when Append is unticked. FIND searches TEXT, MTEXT by its words, attribute values, standalone ATTDEF tag/prompt/default (keeping replaced tags valid uppercase without spaces), dimension text (through plain MTEXT parsing, expanding empty overrides and `<>` placeholders to the formatted measured value as find-only),
multileader MTEXT and block attribute values (constant block attributes find-only), and table cells, skipping invisible (group 60) entities when hidden items are ignored and never searching or replacing inside XREF blocks; Replace writes the words of an annotative multileader at every annotation scale it is shown at, as MLEADERCONTENTEDIT does, and keeps their Text color; Replace steps past find-only matches and Replace All counts only actual replacements; it replaces in MTEXT and formatted dimension text its words alone: `{\fArial|b1;Bolts M20}` with M20 replaced by
M24 is `{\fArial|b1;Bolts M24}`. Replace changes one match at a time, the first one the last Replace did not pass in the text highlighted, and goes on from after the words it put in, so that XX replaced by XXY twice gives XXY, then the next object, not XXYY; Replace All changes every match, and with none it does nothing and makes no undo step. Everything done in the dialog, Replace after Replace All, is one undo step, FIND, as AutoCAD's U takes back all of a dialog command; an edit of it that fails is taken back alone. Find says what it found under its list in the singular of AutoCAD's own strings: `1 match in 1 object`, `2 matches in 1 object`, `6 matches in 6 objects`. Over 100 000 objects Quick Select by
layer takes 0.25 s and FIND 0.04 s.

DRAWORDER and TEXTTOFRONT write the sort table AutoCAD writes, a SORTENTSTABLE under ACAD_SORTENTS in the extension
dictionary of the space's block ([`DxfDrawOrderTable`](xref:GeometryHelper.Dxf.DxfDrawOrderTable)), and the display draws
in its order while `SORTENTS` has bit 16 set (bit 32 for plots): a line sent to the back with `DR`, Back is drawn under
every other object. DRAWORDER accepts objects on locked layers and re-asks `Select reference objects:` on empty input or
when only the moving object itself is picked (`Cannot use same object.`). TEXTTOFRONT acts only on the current space and
writes `No objects found.` when nothing matches. GROUP makes a GROUP of the
ACAD_GROUP dictionary, named with Name, unnamed (`*A1`) without; with PICKSTYLE bit 1 set (1 or 3; 1 is the default), a pick of one member
takes the whole of a selectable group (skipping frozen/viewport-frozen and other-space members), and with bit 2 set (2 or 3) selecting an associative hatch also selects its boundary objects; Ctrl+Shift+A switches bit 1 off and on (`<Group off>`). -PURGE never deletes
what AutoCAD keeps: layer 0, the linetypes ByLayer, ByBlock and Continuous, the styles Standard (but for the dimension style Standard, which -PURGE and PURGE delete where it is not current and no dimension, leader or tolerance is drawn in it, one that names no style counting as drawn in it, as AutoCAD 2021 does: `Deleting dimension style "Standard".` on a new metric drawing), a dimension style while one of those AutoCAD keeps for a kind of dimension of it is used (FOO while a dimension is drawn in FOO$0; a kind's style is a name ending in `$0`, `$2`, `$3`, `$4`, `$6` or `$7`, so that FOO$1 and X$0$FOO, bound from an external reference, are styles of their own; such a style is itself kept only while something is drawn in it, so that FOO$0 and FOO$2 go where dimensions are drawn in FOO alone) and the
current ones (the dimension style drawn by where `$DIMSTYLE` names none the drawing has: Standard, else the first, so that the last is never purged) (including `CMLSTYLE` for multiline styles), the blocks of the spaces and the block the Block Editor has open (the PURGE dialog lists it among the objects in use, `Block DOOR_900 is open in the Block Editor.`, so that BCLOSE does not find it gone), the plot style Normal and every visual style; unreferenced anonymous blocks (`*D0`, `*U1`) and unreferenced layer `Defpoints` are purged as AutoCAD 2021 purges them, and a group is deleted when the group
holds nothing, named or unnamed (`Deleting group "*A1".`), whether it was never given a member or its members were all
erased. `-PURGE Zero-length geometry` removes degenerate `LINE`, `ARC`, `CIRCLE`, `ELLIPSE`, `LWPOLYLINE`, heavy 2D `POLYLINE`, 3D `POLYLINE` and `SPLINE` curves on unlocked layers (skipping locked layers, silent when none are found, as `-PURGE Empty text objects` is), and `-PURGE All` runs zero-length geometry and empty text cleanup before asking for names and verification. With "Verify each name to be purged?" Yes (`[Yes/No] <Y>:`, refusing invalid answers with `Yes or No, please.`) it asks `Purge layer "EMPTY1"? <N>` (also refusing invalid answers with `Yes or No, please.`) in a single pass over objects unreferenced at the start, writing `No unreferenced ... found.` inline per kind and omitting `Deleting ...` and `N ... deleted.` lines, matching AutoCAD 2021. -PURGE says `Nested items = Off    Orphaned data = Off` first, as AutoCAD 2021 does, and in `Verify = No` purges pass after pass until nothing more is
unused, so that a block OUTER inserted nowhere, holding the only INSERT of INNER, takes INNER with it, and the layer only
INNER's circle was on, then prints deleted names in alphabetical order per kind (or `No unreferenced ... found.`) in AutoCAD's order: blocks, layers, linetypes, text styles, shape files, dimension styles, mlinestyles, plotstyles, table styles, materials, visual styles, multileader styles, groups, Detail view styles, Section view styles; `Regapps` (by its own option, left out of `All` as AutoCAD leaves it, and in the PURGE dialog's Registered Applications row) deletes registered applications whose names no extended data in the drawing uses and keeps `ACAD`, listed in AutoCAD 2021's `SORT_STRINGSORT` order across ASCII punctuation (`'`, `-`, spaces and other punctuation, `+<=>`, digits, letters) and non-ASCII letters (folding the accented letters of Latin-1, Latin Extended-A, Romanian `Ș`/`ș` and `Ț`/`ț`, Vietnamese such as `É`, `Ä`, `Ö`, `Đ` and `Ư`, decomposed combining accents such as `E` + U+0301, and fullwidth ASCII digits and Latin letters to their base characters with fixed diacritic and combining-mark tie-breaks (names that differ only in width keep code order; AutoCAD's own order among them follows no sort), and placing non-Latin scripts such as Greek (`Α..Ω`, folding tonos, dialytika, polytonic forms and final sigma `ς` to their base Greek letters with combining-mark tie-breaks, e.g. `ΑA < ΆA < ΑB < ΈA`, `ΑA < άa < ΑB < ΈA`, `Ι < Ί < Ϊ < ΐ`), Cyrillic and CJK after `Z`, while `-LAYER ?` and `VPLAYER` `?` keep their ordinal-class order); Orphaned data says `No orphaned data found.` The presenter purges none of the materials, Detail view styles and Section view styles, which it says it found none of. PURGE shows the Purge dialog where there is a window (the
typed form otherwise): the named objects nothing uses by kind (including `Multiline Styles`, while leaving anonymous `*...` blocks out of the dialog tree), with Confirm each item (which asks of each object in
AutoCAD 2021's task dialog `Purge - Confirm Purge`, `You are about to purge layer TMP. What do you want to do?`, with
Purge this item, Skip this item and Cancel), Purge nested items, the geometry
of no length and the empty texts, and a preview of the item chosen: a block, or a text, dimension or multileader style
drawn as its dialog draws it, white on black, or a table style drawn on white as the Table Style dialog draws it; and in
Find Non-Purgeable Items the objects in use with the reasons, `Layer WALLS is the
current layer.`, `Used by 2 objects in model space and 0 in layouts.`, `Referenced by block GB.`, including
`Registered Applications` (`ACAD` kept in every drawing, external-reference applications, and applications referenced by
entity, attribute, layer, block or named-object XDATA). Each purge is one undo
step. CLASSICGROUP shows AutoCAD's Object Grouping dialog (GROUP being the command-line form in AutoCAD 2021): New, Add,
Remove, Find Name and Highlight ask on the command line and bring the dialog back; Rename, Description, Explode,
Selectable and Re-Order change the group at once; OK keeps every change as one undo step and Cancel takes them back.
Re-Order… opens Order Group: the groups in a list, and Remove from position, Enter new position and Number of objects
labelled with the ranges the group allows, so a group of twelve moved from 3 to 0 reads (0-11), (0-11) and (1-9). Its
Highlight < hides both dialogs and steps through the members on the canvas one at a time, `Object 0 of 11
[Next/Previous/eXit]:`, Next and Previous going round; eXit or Enter brings Object Grouping back.
LAYERSTATE shows the Layer States Manager and -LAYER State asks the same on the command line: a state is an XRECORD of
ACAD_LAYERSTATES, written group for group as AutoCAD 2021 writes it (mask 2047 for every property, group 290 `0` in model space and `1` in paper space, the layers last first
by handle), restored in the properties its mask holds (creating layers present in the state that are missing from the drawing and applying the properties in the state's mask, such as after `-LAYER stAte Import`, while on an R2000 DXF, which has no true colours (an R2000 DWG has them), a state entry's true colour leaves the layer's existing colour untouched), and exported to a .las file AutoCAD 2021 writes to the byte; each
run is one undo step. `-LAYER stAte Save` rejects an existing state name (`Layer state "ST1" already exists.`) and asks again for a new name. Saving, renaming, editing or deleting a layer state changes no layer, so the model space is not drawn again (a layout still is); the same holds for a view or its layer snapshot saved, renamed or deleted. With "Apply properties as viewport overrides" ticked while a viewport of a layout is worked
through, or is the one selected on the paper, Restore leaves the layers alone and writes the state into that viewport:
a colour, linetype, lineweight, transparency or (in named-plot-style drawings) plot style of the state that is not the layer's own becomes its override there (one
that is the layer's own takes the override off), a layer the state has off or frozen is frozen in the viewport and one
it has on and thawed is thawed there, and with "Turn off layers not found in layer state" the layers the state does not
name are frozen there too. A state keeps the layers of external references too (`grid|GRID`, with a group 93 of the bits of what the drawing changed of it, 0 for nothing), and one saved while a viewport is worked
through keeps the layers as that viewport shows them, as AutoCAD 2021 saves it: a layer frozen in the viewport carries flag 32 of its group 90
and its colour, linetype, lineweight and transparency are the viewport's overrides where it has any (the plot style of a drawing of named plot styles is too, which was not measured; its group 1 in a drawing plotted by colour stays `Color_` and the layer's own colour index). Restored plain, such a layer is frozen in the drawing and takes
that colour (AutoCAD 2021 does so too); it is frozen whether or not the state's mask holds Frozen (flag 2, frozen in the drawing,
is restored under the mask only). Restored as viewport overrides it is frozen in that viewport. Locking, plotting, the freeze in new viewports and the current layer have no form of one
viewport and stay as they are. New… shows New Layer State to Save, its name (the drawing's states offered in its list)
and an optional Description, which the manager's Description column shows; a name the drawing has is asked about first,
and Yes replaces that state with the layers as they stand and the new description, the properties it restores kept.
Edit… shows Edit Layer State over the state chosen: the layers it saved, by name, each with On, Freeze, Lock, Plot, Color
(Select Color), Linetype (Select Linetype), Lineweight, Transparency (0 to 90), Plot Style (greyed) and New VP Freeze,
changed in the state only; a layer that differs from the drawing's, in a property the state restores, is marked ●, one the
drawing no longer has ○ (kept, passed over on restore); Add layers offers the drawing's layers the state does not name,
Remove layers takes out those chosen, and Layer properties to restore greys the column of a property unticked. OK writes
the state as an edit of LAYERSTATE's one undo step, the drawing's layers left as they are. VIEW shows the View Manager and its New View, -VIEW asks on the command line: a view is a record of
the VIEW table (`db.ViewTable`), its layer snapshot the hidden state ACAD_VIEWS_ and its name, restored with it; Edit
Boundaries and Define window ask two corners and bring the dialog back, Cancel takes the run back. UNITS shows Drawing Units
and its Direction Control, writing LUNITS, LUPREC, AUNITS, AUPREC, ANGDIR, INSUNITS and ANGBASE on OK as one step; typed as `'UNITS` while a command waits at a non-text prompt (or picked from Drawing Utilities › Units), it opens Drawing Units over the command and resumes it afterwards when a window is attached, and runs `-UNITS`'s typed prompts inside a script, in AutoLISP, in a program call (Remote, MCP, tools) or with no dialog host. `-UNITS` prints `Invalid choice.` on an invalid fraction denominator, formats its direction table in the chosen `AUNITS`/`AUPREC` and current `ANGDIR` and its `Enter direction for angle` prompt with `DIMZIN` as well, and converts typed directions clockwise when `ANGDIR` is 1 (`90` stores `270°` south, normalized into `[0, 2π)`). Typed
lengths and angles are read in those units, `1'3-1/2"` and `+1'2"` in engineering and architectural units, fractions (`1/2`, `1-1/2`, `+1/2`) in every LUNITS, leading `+` on DMS angles (`+45d30'`), `100` as grads where AUNITS is 2, and surveyor bearings taking bare numbers in AUNITS (`N45E` in grads is `49.5°`, in radians refused) and negative bearing offsets (`N-45dE` is `135°`); `CadUnits.Angle` wraps directions into `[0, 2π)` and matches `angtos` rounding (`359.99999°` is `0d0'0"`, `0` at surveyor precision 0 is `N 90d E`), while signed amounts turned (`LENGTHEN DE A` defaults and Recent Input at turning prompts such as `LENGTHEN`, `ROTATE` and polar `ARRAY` fill angle) keep their sign and magnitude (`-30`, `-390.00`, `360`). A distance
typed at OFFSET or XLINE Offset, a radius at POLYGON, a spacing at MINSERT, the reference and new lengths of SCALE and of a grip's
Scale (their `<...>` defaults shown in LUNITS/LUPREC, e.g. `<0'-1">` or `<0'-2">` in architectural units; zero, negative, base-point or
coinciding-point lengths refuse immediately with `Value must be positive and nonzero.` (except a negative number typed at the first ` Specify second point:`, which is a distance along the rubber band: `-5` gives 5, as AutoCAD 2021) and re-ask the prompt without overwriting the remembered default,
re-asking ` Specify second point:` with AutoCAD 2021's leading space (shared across `getdist`/`getangle` two-point prompts) and clearing the first point so a following point starts a new pair while a positive number or Enter answers directly; `Points`'s `Specify first point:` also accepts a typed positive length), and the reference and new angles of ROTATE and of a grip's Rotate (re-asking with `Requires valid numeric angle or two points.` on invalid text, accepting a typed angle at `Points`'s `Specify first point:`, and accepting coinciding points as 0° as AutoCAD 2021 does) are read the same way, with angle defaults formatted in AUNITS/AUPREC (e.g. `<0d0'0">`, `<0.00g>`, `<50.00g>`, `<0.0000r>` or `<E>`) across ROTATE (including its `ANGBASE=` header), grip-edit Rotate, TEXT/-TEXT/ATTDEF rotation, XLINE Angle, INSERT and CHANGE rotation, -HATCH angle, RECTANG `Rotation=` and PLINE arc chord direction (OFFSET `1'6"` in architectural units offsets by 18, and the distances Recent Input offers there,
`0'-7"`, can be chosen again); ROTATE Reference and SCALE Reference also remember both their last reference value and their last new value per drawing across commands (starting from 0 and 1, formatted in the current angle or length units, reused on Enter, kept for the reference value even if cancelled before the new value, and left untouched by non-Reference runs);
a number past the largest double, or `NaNg`, is not read as one.
A typed angle is counted as AutoCAD counts it. A direction (the angle of `@100<30`, a text's rotation, an xline's
angle, a hatch pattern's, the new angle of ROTATE's Reference, DIMEDIT's Rotate and Oblique) is from ANGBASE and, with
ANGDIR 1, clockwise: with ANGBASE 90 and ANGDIR 1, `@100<30` ends at 50, 86.6, and DIMEDIT Oblique 30 slants the
extension lines of a level dimension 60 degrees from the X axis. A turn (ROTATE's angle, an arc's included angle, a
block's rotation, CHAMFER's and LENGTHEN's angles, the angles of a polar array, UCS Z) follows ANGDIR only, so 30 at ROTATE
turns 30 degrees clockwise; a point picked there turns by its direction less ANGBASE. A point picked for an included angle (ARC, PLINE) is read from 0 up to 360 degrees, so ARC 100,0 C 0,0 A with 0,-100 makes the arc from 0 to 270 degrees, while a negative angle typed (-90) stays clockwise. The obliquing angle of a text style
(-STYLE) follows neither. `<<` before the angle reads it in degrees from the X axis counter-clockwise whatever the
settings (`@100<<30` ends at 86.6, 50), and `<<<` the same in the drawing's angle units. The angles DIST, LIST, the
Properties palette (with the text rotation of a dimension and the start and end angles of an ellipse, from its major
axis), the tip by the cursor and the coordinate readout write are counted the same way, east as 90 there; MEASUREGEOM's
Angle writes the angle it measures as AutoCAD 2021 does, as the direction of that many degrees is written, so 30 degrees
between two lines reads 60 with ANGBASE 90 and ANGDIR 1, appending `°` only when AUNITS is 0. All inquiry output (DIST,
ID, AREA, LIST, MEASUREGEOM, STATUS and MASSPROP) follows LUNITS, LUPREC, AUNITS, AUPREC and UNITMODE (ignoring DIMZIN):
Engineering and Architectural units write areas as square inches and square feet (`100.00 square in. (0.6944 square ft.)`)
and MASSPROP writes fixed decimals to LUPREC places with `in`, `sq in` and `sq in sq in` suffixes in Engineering and
Architectural units. LIST writes AutoCAD 2021's header (`Layout:` in Paper space, `Color:` and `Linetype:` when either is
not BYLAYER, and `Visual Style:` for viewports) and format for 2D/3D LINE (with `In Current UCS, Length =` and `3D Length`
when Delta Z is non-zero), CIRCLE, ARC, LWPOLYLINE (constant or per-vertex widths and bulge arc details), heavy 2D POLYLINE
(with `Open spline`/`Closed spline`, all `VERTEX` records labelled `(Spline control point)`, `(Inserted by spline fitting)` or `(Inserted by curve fitting)`, accurate bulge arc details, `Curve direction:` for user tangents, and `END SEQUENCE`), SPLINE, ELLIPSE, TEXT, MTEXT (keeping raw formatting codes in `Contents:` with `Line spacing`, `Attachment` and `Flow direction`), BLOCK REFERENCE (with InsUnits, conversion, scaling/exploding
flags, ATTRIBUTE records and END SEQUENCE), VIEWPORT, RAY, XLINE, REGION, HATCH and DIMENSION: an elliptical arc from 30 to 120 degrees "Start Angle: 60" and "End Angle: 330" with ANGBASE 90 and ANGDIR 1,
the obliquing and text angles of a dimension as directions (30 reads 60), and the rotation of a rotated dimension as an
amount turned, by ANGDIR alone (30 reads 330 clockwise, whatever ANGBASE is), using AutoCAD 2021's `1E-6` rad angle
tolerance to classify horizontal/vertical dimensions and omit zero obliquing or text angles. In a UCS turned 30 degrees a dimension's
points are the UCS's and its rotation and obliquing angle are counted from the UCS's X axis, so one turned 30 is
horizontal and one turned 90 rotated by 60, its text angle left as it is; a jogged radius writes its centre, chord point,
override centre and jog point. Each object's kind stands two places before its layer, as AutoCAD names it:
"MULTILEADER  Layer:", "LWPOLYLINE  Layer:", "BLOCK REFERENCE  Layer:" for an INSERT or a MINSERT, "ACAD_TABLE  Layer:".
What the drawing keeps stays counter-clockwise from the X axis. A dimension that overrides its style lists
"dimension style overrides:" after its style, then each variable overridden by name in alphabetical order, the name set
in twelve places after a space, as AutoCAD 2021 lists them for every type of dimension: " DIMASZ      5.0000",
" DIMBLK      Dot", " DIMCLRD     1 (red)", " DIMJOGANG   30", " DIMSE1      On", " DIMTXSTY    GHSTYLE". Distances
are written in the drawing's units, nought feet and nought inches after whole feet left out (5", 1', 1'-3 1/2" in
architectural units); DIMSCALE, DIMALTF, DIMLFAC, DIMTVP and DIMTFAC as plain numbers to LUPREC places; a number that would
be longer than twelve characters (the unit marks and the minus sign counted) is written in scientific form with six
places, five for a negative one, as AutoCAD 2021 writes it (DIMASZ 1 000.5 at LUPREC 8 is `1.000500E+03`, minus 100.5 is
`-1.00500E+02`; architectural and fractional units are never cut); DIMJOGANG in the
drawing's angle units; colours 1 to 7 with their names, others by number, BYBLOCK and BYLAYER; arrowheads by AutoCAD's
names (ArchTick, ClosedFilled for none) and a user arrow by its block's name; DIMFXLEN and its switch as DIMFXL and
DIMFXLON. A linetype override of none, or of the handle of an object that is no linetype, is BYBLOCK; an override whose
handle no object has, a text style of none and a block of the handle of a layer are not listed at all.
`CadUnits.ToDirection` and `FromDirection` are the two conversions, and `session.CountAngle(radians)` the second with
the drawing's settings.

A LIST listing longer than 20 lines (three lines of a drawing, say) opens the text window, where it is read as AutoCAD's is.

`<30` typed at a prompt for a point that has a base point, as LINE's next point, is AutoCAD's angle override: the
session writes "Specify next point or [Undo]: <30 Angle Override: 30", asks the same prompt again and keeps the direction
in `session.AngleOverride` until the point is given. The angle is read as that of `@100<30`, from ANGBASE and clockwise
with ANGDIR 1, and `<<30` from east, counter-clockwise, written back as the drawing counts it ("<<30 Angle Override: 60"
with ANGBASE 90 and ANGDIR 1). A distance typed then runs along the override, on the side of the base point the cursor
is: from (0, 200), `<30` and 100 end at (86.6, 250). The window holds the cursor on the line through the base point at that
angle through `ObjectSnap.AngleOverride`, over the grid, ortho and polar; as AutoCAD 2021's help has it, "coordinates and
object snaps take precedence over an angle override", so a point typed is taken as typed and an endpoint under the
aperture still wins. With no base point, as LINE's first point, `<30` is not a point.
With SELECTIONCYCLING 2, AutoCAD's default, a
click where two lines cross shows the list of both near the cursor, the one drawn on top first, `Line · 0` and
`Line · WALLS`, and the row chosen is taken as a click on that line alone; with 1 or 2, Shift+Space arms cycling, and each
click at the crossing then takes the other line in place of the one before. A plain click there takes the line on top, as
AutoCAD's does while SORTENTS holds its bit 1 (its default 127 does): of all the objects within the pickbox, the one last
in the draw order wins, however much nearer the others lie, so a line sent to the back with DRAWORDER is no longer the one
picked. Under SORTENTS without that bit the one drawn first wins. AutoCAD 2021's `(ssget pt)` on two level lines, one
through the point and one drawn later 0.9 of the pickbox above it, picks the later one; 1.1 of the pickbox above, outside
the box, the other; under SORTENTS 0, the one drawn first. Ctrl+W negates SELECTIONCYCLING (2 ↔ -2, 1 ↔ -1, and 0 → 2),
preserving the list-box choice as in AutoCAD 2021.

XATTACH and -XREF Attach or Overlay attach a DXF as an external reference: a block flagged 4 (12 overlaid) naming the
file, and an INSERT of it, one undo step (`XREFTYPE` 0/1 sets whether XATTACH defaults to Attach or Overlay, while `-XREF` always defaults to `<Attach>`; `XLOADCTL` 0/1/2 is registered with default 2 — OpenCAD2D keeps the value but does not act on it). The presenter reads the file and draws its model space under the INSERT, its
layers named after the reference (`grid|GRID`) and its layer 0 taking the INSERT's. Of the file, the drawing takes the
records AutoCAD 2021 writes for it, as its -XREF Attach of x.dwg wrote them: for each linetype but ByBlock, ByLayer and
Continuous, `x|DASHED` with its description and dashes; for each layer but 0, `x|WALL` with its colour, linetype
(`x|DASHED`), lineweight, on, frozen, locked, plotted, transparency and description, and `1001
AcXRefLayerPropertyOverride, 1071 0`; each flagged 48 (dependent, resolved), and its block 36. The same records are written for the
drawings the reference places in turn, at any depth, each named after the reference it is in (the console, attaching or overlaying
na.dwg that attaches nb.dwg, wrote `na|WALLA`, `nb|WALLB`, `nb|ROOFB` and `nb|DASHED`, not `na|nb|WALLB`); one nb overlaid in na, one
no INSERT of na places, one na has unloaded (BLOCK group 71) and one whose file is not found bring none, and the records of one the host
holds unloaded stay as they were; Reload of na reads again the nested files that changed, and takes out the layers `na|X` and
`nb|X` the new file no longer has (`nb|ROOFB` once nb.dwg lost ROOFB), as AutoCAD 2021 does (measured): a layer an object is on is
kept and flagged unresolved, and so is a linetype the file no longer has, which AutoCAD does not erase; the layers of the host
with their own overrides are kept (VISRETAIN 1), and one a viewport froze goes with its entry there, undone by `U`. The host also
holds a block record for each nested attach, `nb` flagged 36 with the path as na stores it (measured with the host in one folder and na in a
subfolder of it: `nb.dwg`, not a path made relative to the host), and, where na or a drawing nested in it overlays a reference, an
anonymous block `*U<depth>` with no path (`*U1` for na's overlays), one for each depth, written only when that number is
the next one the host has free, as AutoCAD writes it; a reference no INSERT of na places brings no record and no layer;
`-XREF Unload` of na marks nb's record flag 4 and Reload gives 36 back, Detach of na takes its records out. Its entities are not
written. Its own attachments are followed, its overlays not; a circular reference back to the host drawing is not drawn, and a nested attachment whose name conflicts with a normal block in the host drawing is refused with `** Error: Name conflict between nested Xref "<name>" and a normal block in the current drawing.`. Zero scales at `-XREF Attach` (typed `0` or a zero-width/zero-height `Corner` or opposite corner) are refused with `Value must be nonzero.` and asked again (negative scales are accepted, with Z defaulting to `|X|`); attaching an already-defined unloaded reference reloads it and its layers, and `U` puts it back as unloaded. The file is looked for as AutoCAD looks: the path saved, from
the folder of the drawing that names it, then the file's name there, in the drawing's folder and in the support folders.
A grid of 1 000 by 1 attached at (100, 200) from `D:\Plans\xref\grid.dxf` into `D:\Plans\plans\host.dxf` is saved as
`..\xref\grid.dxf` (Relative path; Full path until the drawing is saved, and for a file on another drive, server or share: from
`\\serverA\share\plans` a grid on `\\serverB\share` or on `\\serverA\other` keeps its full path, as AutoCAD writes it), draws its line from (100, 200) to (1 100, 200),
and picks as the INSERT. [`document.Xrefs`](xref:OpenCAD2D.CadXrefManager) lists each reference and image
with its status: Loaded, Unloaded, Not Found, Unresolved, Unreferenced, or Needs Reloading once its file changed on disk.
Each reference the drawing places is followed by those its drawing attaches, nested, its overlays left out as AutoCAD
leaves them: the External References palette lists a nested one once, of the type Nested, and its tree view shows it
under its parent, 16 pixels further in, of its own type. One whose parent is unloaded, not found or unresolved is
Orphaned. The record AutoCAD writes in the drawing for a nested reference is listed under its parent alone, not as
Unreferenced. A nested one is opened from the palette but not unloaded, reloaded, detached or given a path there (`Select New Path…` is enabled only for the drawing's own references); typed, -XREF
Unload and Reload name it as AutoCAD 2021's console does (below). The palette's
Unload, Reload, Detach and Change Path (`Make Absolute`, `Make Relative`, `Remove Path`) act on every own row selected (Ctrl or Shift), the references in one -XREF and the images and PDFs in one
undo group, so that grid and axes selected and unloaded, or changed to absolute, relative or no path together, are one undo step, and a selection of a reference and an image detached
is one too; `Reload All References` likewise groups its `-XREF`, `-IMAGE` and `-PDFUNDERLAY` reloads into one undo step so a single `U` undoes them all. A nested row in the selection is left out of Unload, Reload and Change Path, and Detach names it to -XREF, which refuses it
as AutoCAD 2021 does ("Xref column has multiple references. Not detached." and the reference that places it, `"plan"`,
quoted). A selection of nested rows alone leaves all three greyed. The palette gives -XREF and -IMAGE each name with a
back quote before every character AutoCAD reads as a wildcard (`# @ . * ? ~ [ ] -` and the back quote), as AutoCAD's own
palette must: `a#1` unloads only a#1 (typed as `a#1` it matches nothing, "No matching xref names found.", and `a.b` also
takes `a-b`), and `~t` is the name and not "anything but t". The same back quote works typed (``-XREF Unload a`#1,`~t``).
With Preview on, the palette shows the drawing a row refers to drawn in a picture of 420 by 240 pixels. In the app the drawing is read and drawn off the window's thread, so that selecting the row of a drawing of 100 000 lines returns at once (0.25 s on the window's thread before) and the picture appears when it is made; the picture of the last 16 files is kept by path, time written and size, so that selecting a row again shows it at once, and a file written since is read again.
DesignCenter (a drawing's tile and the preview pane) and the tool palettes (a block tool of a whole drawing file) take the same kept pictures: in the app the file is read and drawn on another thread, two files at a time, and the row, tool or the preview pane shows its picture when it is made (the pane is blank until then); a file read before shows at once.
-XREF Unload, Reload and Detach answer "No matching xref names found." for a name that matches no reference, and Unload
"No matching and loaded xref names found." where every reference it matches is unloaded already (one that is loaded among
unloaded ones is the only one unloaded and written); -XREF Path and pathType say it too, before asking a path. A reference
placed by another (plan places column, whether or not the host keeps a block record of column) is unloaded and reloaded by its own name: -XREF
Unload plan writes `Xref "plan": path`, `"plan" is unloaded.` and, for column, `Xref "column": path`, `"column" is orphaned.`
(`"column" is unloaded.` where column was unloaded already), and Unload * says each of the two once, plan first; a reference
orphaned counts as loaded for Unload. Reload of column while plan is unloaded writes only `Xref "column": path` and `"column"
is orphaned.` and changes nothing; Reload of plan writes `Reload Xref "plan": path`, `<full path> has not changed.` or, where the
file changed, `"plan" loaded: <full path>`, and `"plan" has been restored.` where it was unloaded or orphaned, then, for each
nested reference that is loaded, its file read again or not (AutoCAD's console says it at every reload), `Reload Xref "column": <path plan stores>` and `"column" loaded: <full path>`, then each reference
it places that is unloaded, `Xref "column": path` and `"column" is unloaded.`. A reference no INSERT places, here or in a drawing
it is nested in, is unloaded as any other; Reload says `Xref "x": path`, `"x" is unreferenced.` and clears its unloaded state,
and Bind refuses it as it refuses a nested one. A nested reference unloaded is no longer drawn. -IMAGE of a drawing with no image
definition answers `No images in current drawing.` at the option and asks no names (Attach excepted), and a name no image has
`No matching image names found.` (the list prints its table with 0 definitions and 0 instances). `-IMAGE` Unload and Reload write
group 280 of each IMAGEDEF in one undo step, so U restores the previous loaded state without undoing the attach and an unloaded
image stays unloaded after saving and reopening. A drawing with a reference
bound is saved as a DXF or a DWG that
AutoCAD 2021's AUDIT finds no error in (BINDTYPE 0 and 1, a reference nested in another bound with it, another left
attached): no record of the reference is dependent any more. The window
watches the folders of the files read; one changed on disk is said once on its drawing's command line, where AutoCAD
2021 shows a balloon over its status bar: "External Reference Files Have Changed: grid needs reloading. Reload it with
-XREF Reload or in the External References palette." It is said again only once the reference was reloaded and its file
changed anew.
Unload flags the reference's layers and linetypes 16 and its block 4 with DXF group 71 = 1, as AutoCAD 2021 writes them unloaded, and Reload
flags them 48 and 36 again, removes group 71, and writes those of layers and linetypes the file has gained, each an undo step where anything
changes; a record the drawing has keeps what it has. Detach takes them out with the block. The layers and linetypes of the references nested in it go
the same way, flagged 16 by Unload and taken out by Detach (AutoCAD 2021 flagged `nb|WALLB`, `nb|ROOFB` and `nb|DASHED` 16 with `na|WALLA`, and took all out
with it), except those a reference still loaded holds in use, as `nb` attached on its own. Unloaded external references stay unloaded across DXF and DWG save and reopen (via BLOCK group 71 = 1). One
not found shows its path at its insertion point. -XREF ? prints AutoCAD 2021's table. -XREF Bind binds the references
named, as AutoCAD 2021 binds them, by BINDTYPE (0 Bind, the default, 1 Insert, kept by the session): Bind brings the
drawing's layers, linetypes, text and dimension styles and blocks under the reference's name, `grid$0$GRID`, the number
raised past a name the drawing has; Insert merges them by name, the drawing's own kept, and says each block it has already
("Duplicate Block "TAG" ignored."). The reference's block becomes an ordinary block drawn where the reference was, and the
references its drawing places are bound with it under their own names (`column$0$GRID`), its overlays left out; an associative dimension of the drawing stays tied to the bound copy of the line it was snapped to, in Bind and in Insert (measured in accoreconsole); one undo
step. A reference unloaded is refused ("Cannot bind unloaded xref(s).  Reload them first:"), one whose file, or that of a
reference it places, is not found too ("xref "column" is currently not found. Reload or detach before binding."), and a
nested one alone "is nested and cannot be bound". The palette's Bind… shows Bind Xrefs/DGN Underlays for the drawings
selected, Ctrl or Shift selecting several: its Bind Type, Bind or Insert, starts from BINDTYPE, and OK writes the choice
back to BINDTYPE and binds them all as -XREF Bind binds them, in one undo step; Cancel changes nothing. Bind… is offered
where the selection holds a drawing loaded, or one that Needs Reloading, a nested one too, and greyed for a selection of
only drawings unloaded or not found, or of images. A bind refused binds none of the selection, and the lines -XREF Bind
writes are shown in a box as well as on the command line: grid-base and annex selected, annex unloaded, are answered
"Cannot bind unloaded xref(s).  Reload them first:" and "Xref "annex" is unloaded.", with "Reload annex, then bind
again."; a nested row selected alone is told to bind its parent. The "Duplicate Block" lines of Insert go to the command
line alone.
XOPEN asks
"Select Xref:" and opens the drawing of the reference picked in a tab of its own; a line picked is answered "Object is not
an Xref" and the question asked again, and Enter ends it, as AutoCAD 2021's console answers them. A layer of a
reference the drawing keeps a record of, as AutoCAD writes `grid|GRID` (flags 48), is changed in the drawing as AutoCAD
2021 changes it: on, frozen, locked, colour, linetype and lineweight, from the Layer manager, the layer box or -LAYER,
and transparency, plotting and description from -LAYER, each change marked in the 1071 of the record's
`AcXRefLayerPropertyOverride` as AutoCAD marks it (1 Off, 2 Freeze, 4 Lock, 8 Plot, 16 and 256 Color, 32 Ltype, 64
LWeight, 128 TRansparency, 1024 Description). `VISRETAIN` (`0..1`, default `1`, stored in `$VISRETAIN`) is registered on the command line, in `SETVAR`/`SYSVDLG` and in AutoLISP `getvar`/`setvar`. Under VISRETAIN 1 the record is drawn whole and kept on reload, as AutoCAD
2021 keeps it with VISRETAINMODE 0, its default, which syncs nothing: `x|WALL` green in the record stayed green when x.dwg
made WALL blue, reloaded and opened anew alike. Under VISRETAIN 0 what is marked is drawn as the drawing keeps it and the
rest as the file has it, and Reload writes the file's properties back with 1071 0, as AutoCAD 2021's reload wrote
`x|WALL` made red back as the file's blue; Unload takes the records out. The presenter takes VISRETAINMODE as 0; it does
not write the records again from the file when it opens a drawing of VISRETAIN 0, as AutoCAD does. The current layer, a new name with a | and deleting are refused in AutoCAD 2021's words:
"Cannot set CLAYER to that value." (the layer box, the Layer manager, CLAYER), "Invalid layer name." (-LAYER Set) and
`"grid|X" is an invalid layer name.` (-LAYER New). A linetype of a reference, `grid|DASHED`, is drawn but
not given to an object or a layer of the drawing, nor made current, as AutoCAD 2021 refuses it: `Invalid linetype name.`
(-LINETYPE Set, -LAYER Ltype, CHPROP and CHANGE), `Cannot set CELTYPE to that value.` (CELTYPE typed), and `setvar`, `entmod`
and `entmake` refuse it too. DIMLTYPE takes it, as AutoCAD's does. A drawing that holds such a name where AutoCAD does not take it is saved so that AutoCAD opens the file, the drawing
open unchanged: the file is written from a copy in which a current linetype `grid|DASHED` is ByLayer, the linetype of a layer
of the drawing is Continuous and that of an object ByLayer; a record `grid|NAME` not marked as a reference's, and in a DXF
every dimension style of such a name, is bound as `grid$0$NAME`; and a dimension or text in a style that has no record is in
Standard, or in the first style of the drawing where it has no Standard. -LAYER Make asks `Enter name for new layer (becomes the current layer) <0>:` and makes the layer where the drawing has none, as a routine's `(command "layer" "m" "T1" "c" "3" "" "")` types it; Color asks `New color [Truecolor/COlorbook] :` (a space before the colon, as AutoCAD 2021 writes it) (a number 1 to 255 or a name from red to white, else `A color number or standard color name is required.` or `Invalid color number.` and the question again), then `Enter name list of layer(s) for color 3 (green) <T1>:`; Ltype asks `Enter loaded linetype name or [?] <Continuous>:`, loads one the presenter's own set has (HIDDEN, CENTER and the rest of OpenCAD2D.lin, whose names AutoCAD users type have AutoCAD's dash lengths: HIDDEN is `6.35, -3.175` in a metric drawing and `0.25, -0.125` in one whose MEASUREMENT is 0) and asks `Enter name list of layer(s) for linetype "HIDDEN" <T1>:`, one no set has being `Linetype "zzz" not found.  Use LINETYPE command to load it.`; Set asks `Enter layer name to make current or <select object>:` and Enter picks an object whose layer it takes; Esc at any prompt after the option (the name or the object at Set, the selection after OFF and a corner of its Window, the value of Color) writes `*Cancel*` and goes back to `Enter an option [...]:`, as AutoCAD 2021 does, and Esc there ends -LAYER (a routine that waits at the prompt with PAUSE, or started the command with `command`, is cancelled by Esc instead); a name that is not valid at Set, Make or Rename (it holds a back quote, `*`, `?` or another character a layer name cannot) is `Invalid layer name.` and the same prompt again, and a valid name the drawing lacks is `Cannot find layer "nosuch".` and the prompt again. A name list (Freeze, Thaw, ON, OFF, LOck, Unlock, Color, Ltype, LWeight, TRansparency, Plot, PStyle and Description; not New, Make, Set or Rename, which take one name as typed) is a list of `wcmatch` patterns in any case, `*`, `?`, `#`, `@`, `.`, `~` and `[...]`, with a back quote before a character that makes it itself: `-LAYER Thaw *` thaws every layer and `Unlock *` unlocks them all, and a layer named `Pl#1.b@[2]~` is ``Pl`#1`.b`@`[2]`~`` in a list, as AutoCAD reads it (typed as it is, `Pl#1.b@[2]~` is a pattern that matches nothing). A name that matches no layer is passed over, and `No matching layer names found.` is said once where none of them matches; the layer a prompt offers, the current one, is taken by its name as it is. Freeze, OFF, LOck and Unlock offer `<select objects>` (`Enter name list of layer(s) to freeze or <select objects>:`): Enter there asks `Select objects:` and takes the layers of the objects selected, each by its name; Thaw and ON do not. OFF of the current layer, by name or by its objects, first asks `Really want layer "0" (the CURRENT layer) off? <N>`, and N or Enter leaves it on. Description accepts Enter for an empty description and, when any listed layer already has a description, asks `Replace existing description(s)? [Yes/No] <N>:` (No or Enter leaves every listed layer unchanged, Yes replaces or clears them). Rename asks `Enter old layer name:` and `Enter new layer name:`, each asked again for a name that is not valid or an old name the drawing lacks, LWeight `Enter lineweight (0.0mm - 2.11mm):` and `Enter name list of layers(s) for lineweight 0.30mm <T1>:`, with the "(s)" as AutoCAD spells it. The list offers all of AutoCAD 2021's words: `?` asks `Enter layer name(s) to list <*>:` and prints the matching layers in alphabetical order with AutoCAD 2021's five columns (`Layer name`, `State`, `Color`, `Linetype`, `Lineweight`) followed by `Current layer: "..."` (or `No matching layer names found.`), while MATerial, rEconcile and Xref say they are not available here (the Layer manager reconciles the layers). -STYLE asks as AutoCAD 2021's console words it: `Enter name of text style or [?] <Standard>:`, `New style.` or `Existing style.` (`Existing style. Full font name = Arial` for a style with a TrueType font), `Specify font name or font filename (for SHX) <txt>:` (the same words for a TrueType default), `Specify height of text or [Annotative] <0.0000>:`, `Specify width factor <1.0000>:`, `Specify obliquing angle <0>:`, the two Yes/No questions for backwards and upside down and, for an SHX font, `Vertical? [Yes/No] <No>:` (Annotative is described below). IMAGEATTACH
and -IMAGE Attach place a picture of any of AutoCAD 2021's raster types at its size (refusing zero or negative scale factors with `Value must be positive and nonzero.` and asking again): BMP, DIB, RLE, GIF, JPEG, PCX, PNG,
TGA and TIFF (see Raster types below). `-IMAGE Attach` remembers the last attached image definition as `<last>` (cleared when detached), accepts an existing definition name to place another instance, re-prompts on missing, unsupported (`Invalid or unsupported image file.`) or colliding names (`*Invalid*`), initializes `RASTERVARIABLES` group 72 from `$INSUNITS` on first attach (mapping AutoCAD 2021 raster units including microinches, mils and angstroms through parsecs, except that INSUNITS 22 to 24 write 0 where AutoCAD writes 68, 110 and 109; kept equal to `$INSUNITS` on open, `SETVAR`, `UNITS` and after `-INSERT` brings in an image definition), and offers `[Unit]` (`MM/Centimeter/Meter/Kilometer/Inch/Foot/Yard/MILe/Unitless`) at the scale prompt when the image has resolution, setting `$INSUNITS` (and group 72 with it) immediately (kept even if cancelled at the scale prompt) and recalculating the base size. `IMAGEATTACH`, `-IMAGE Attach`, the Attach Image dialog and Properties `Scale` all size raster images from `$INSUNITS`. 40 by 30 pixels saved at 3 779 pixels a metre are
10.584811 by 7.938608 mm, one of no resolution or in a unitless drawing (INSUNITS 0) one unit wide; the IMAGEDEF
records the file's pixel size in millimetres (groups 11 and 21) and resolution unit (group 281: 5 for inch-based JPEG,
TIFF and PCX headers, 2 for metric JPEG, TIFF, PNG and BMP/DIB/RLE headers, 0 with `1/width` pixel size when no
resolution is given), surviving DXF and DWG save and reopen so Properties `Scale` reads `1.0000` after a 1:1 attach (including after `[Unit]`). The picture is drawn by its pixels, decoded once off the
window's thread, clipped by IMAGECLIP (Rectangular, Polygonal, Select polyline, Invert clip; `Select image to clip:` and `Select polyline:` re-prompt on non-matching picks, `Select polyline` accepts open, arc-segment and heavy 2D polylines, stores an axis-aligned rectangle wholly inside the image as a 2-point rectangular clip, clips partly outside polylines to the image bounds in AutoCAD 2021's vertex order and winding, and refuses polylines whose boundary lies entirely outside the image extents with `New clip boundary entirely outside image extents.` and `Old boundary restored.` while keeping the old boundary, `Rectangular` and `Polygonal` clamp pixel vertices to the image bounds, `Polygonal` allows self-intersecting boundaries, and `Delete` / Remove Clipping writes group 280 = 0 while leaving group 290 as AutoCAD 2021 does, with display and `IMAGECLIP New` treating group 280 = 0 as unclipped so deleted inverted clips show the whole image and do not ask `Delete old boundary?`), its frame shown by
IMAGEFRAME 1 or 2 (2 kept as frames shown and not plotted, 70 of 3, as AutoCAD 2021 writes it, the frame left out of a plot; a drawing with no image yet given its RASTERVARIABLES when IMAGEFRAME is first changed, 72 the unit of the drawing, 1 for millimetres), its transparent pixels showing what is under it with TRANSPARENCY ON; one not found is its frame with
its file's name. A drawing of 100 000 entities shown as a reference is read and drawn in 0.90 s, where opening it alone
takes 0.87 s (.NET Framework 4.8). AutoCAD 2021 reads no DXF as an external reference ("Unable to load"): it keeps the
block and the INSERTs of a drawing the presenter saved, AUDIT finds no error, and its -XREF ? lists them.

**Raster types.** AutoCAD 2021 attached each of these in its console (a 40 by 30 picture of 254 dots an inch is 4 by 3 mm, a TGA,
which has no resolution, one unit wide), and so does the presenter, from the file's own head: PNG, JPEG and GIF (the platform
reads their pixels; a GIF is shown by its first frame), BMP (1, 2, 4, 8, 16, 24 and 32 bits, from the top or the bottom, with a
palette or bit masks), DIB (the same with no file header) and RLE (a bitmap of 4 or 8 bits run-length coded), PCX (1 to 8 bits in
one plane, 1 bit in three or four planes with the palette of the header, 8 bits in one plane with the palette at the end of the
file, 8 bits in three planes as true colour, its dots an inch as the resolution), TGA (colour-mapped, true colour and grey, plain
or run-length coded, 15, 16, 24 or 32 bits, from either corner), and TIFF, the first image of the file, in either byte order,
stored plain, as PackBits, LZW or Deflate, or coded for fax (modified Huffman, Group 3 in one dimension or two, Group 4), in
strips or in tiles, bilevel, 2 or 4 bits, 8 and 16 bits of grey, palette, RGB and CMYK with or without alpha, chunky or planar,
with the horizontal predictor, its resolution read from XResolution, YResolution and ResolutionUnit. The decoders are the
presenter's own (`CadTgaFile`, `CadPcxFile`, `CadTiffFile`, `CadCcitt`, `CadBmpFile`), with no package behind them; the
presenter's TIFF reader was checked against files Windows' own encoder wrote with LZW, Deflate, PackBits, Group 3 and Group 4,
and a bilevel one of 2 700 pixels across with every run length of both tables. A TIFF coded as JPEG, a BigTIFF, floating point
or signed integer samples, a TIFF whose orientation is not the top left, and the rest of what Raster Design's object enabler adds are not read: such
an image is attached but drawn as its frame alone. A picture of more than 16 million pixels is kept as the alpha-weighted mean of squares of
pixels within that pixel budget, so that the thin line of a scanned drawing stays a grey line. Select Image File (`IMAGEATTACH`, Browse, Select New Path)
lists All image files first, then BMP, RLE and DIB, GIF, JPEG, PCX, PNG, TGA and TIFF each by name. A file of another type is
refused, `Only BMP, DIB, GIF, JPEG, PCX, PNG, RLE, TGA and TIFF pictures are attached.`

A **bitonal** picture (one bit a pixel and one plane: a scanned drawing; a 1-bit BMP, PNG, PCX or TIFF) is drawn as AutoCAD
draws it: its dark pixels in the colour of the image object, which `CHPROP` or CECOLOR gives it, its light ones the background,
what is under the image showing through only where TRANSPARENCY is ON. The pixels are laid over each other by their luminance, so a
scan of 300 dots an inch shown smaller keeps its lines as greys, not as nothing. IMAGEQUALITY (`Enter image quality setting
[High/Draft] <High>:`, the drawing's own setting offered, Enter keeping it) sets how every image is drawn: High blends the pixels
where the picture is scaled, Draft draws each as a square, faster. AutoCAD 2021 keeps it in the drawing's RASTERVARIABLES (the
library's `DxfRasterVariables.ImageQuality`, group 71: 0 draft, 1 high) and has no system variable of that name (`getvar` of it is
nil); one undo step. A drawing of R12 has no object to keep it in, and says so. IMAGEFRAME 2 shows the frames and leaves them out of
a plot and of a PDF, where 1 plots them. TRANSPARENCY applies to any image selected, as AutoCAD 2021's does (defaulting to `<ON>` whenever two or more images are selected, even if all are OFF), though only a
bitonal one has a background to make transparent.

Whether a TIFF is bitonal is read from its header and its first directory only (the directory of a scan is often at the end of
the file), a page of 4 KiB at a time, so that a drawing with a few scans of 200 MB shows at once: the answer for a file of
200 MB took 87 ms from the whole file and takes under 1 ms.

Selecting images (and nothing else; a wipeout is no image) shows the contextual Image tab (green, as the Array tab is): Adjust
(Brightness, Contrast and Fade, each a slider and a box from 0 to 100, greyed where an image selected is bitonal), Clipping (Create
Clipping Boundary, which runs IMAGECLIP, New boundary, on the one image, and Remove Clipping, which gives the images their whole
pictures), Options (Show Image, Transparency and the Frame box with Hide Frames, Display and Plot Frames, Display but Not Plot
Frames: the drawing's IMAGEFRAME) and Close Image, which lets go of the selection. A value written in it is one undo step named
IMAGEADJUST, TRANSPARENCY, IMAGECLIP or Show image; an image on a locked layer is left as it is. The tab follows an undo.

PDF underlays (a page of a PDF placed in the drawing, `DxfPdfUnderlay`, R2010 and later) are attached, drawn and adjusted as AutoCAD
2021 does them, from the reader of the presenter itself: a PDF is read with no library (its cross-reference tables and streams, its object streams,
and the Flate, LZW, ASCII85, ASCIIHex and run-length filters), and the content of a page is run for its paths, rectangles, curves, strokes and fills, its
colours in DeviceGray, DeviceRGB, DeviceCMYK, CalGray, CalRGB, Lab, ICCBased, Indexed, Separation and DeviceN (tint functions of types 0, 2, 3 and 4), its
clips (rectangular and polygonal), its forms and their matrices, its pictures (a JPEG as it is, with the alpha of its soft or stencil mask laid on it when it is decoded, so that a logo on a transparent ground shows what is under it; other samples of 1 to 16 bits with their soft, stencil or color-key masks as PNGs), its optional
content (the layers) and its text, drawn as the outlines of an embedded TrueType font (the fonts Skia, Word's PDF printer and most CAD plots embed) or, for
a font of other kind, as the words in the font of that name on the machine. What it leaves out is said once in the log at Debug and not drawn: shadings
(`sh`), tiling patterns, Type 3 fonts, the outlines of fonts of CFF or Type 1 programs, a JPEG in CMYK, fax (CCITT), JBIG2 and JPEG 2000 pictures, and PDFs
with a password. A page is read once and kept (the last six PDFs are), and read again when its file changes.

PDFATTACH shows the Attach PDF Underlay dialog, after the file dialog (with FILEDIA 0, `Path to PDF file to attach:` on the command line): the file chosen, its pages
in a list of thumbnails with their sizes in inches (one or more chosen, the first as it opens), the path type, the insertion point, the scale (with the Unit
box) and the rotation, each given in the dialog or asked on the command line after OK, as for an image. -PDFATTACH asks `Path to PDF file to attach:`,
`Enter page number or [?] <1>:` (`?` lists the pages as `Page 1 - 2.777778 x 1.388889 inches`, `Enter page(s) to list <*>:` taking wildcards and commas,
`No matching pages found.`), `Specify insertion point <0,0>:`, `Base image size: Width: 2.777778, Height: 1.388889, Millimeters`, `Specify scale factor or [Unit] <1>:`
and `Specify rotation angle <0>:`. A zero or negative scale factor is refused (`Value must be positive and nonzero.`) and asked again. A page is 1/72 of an inch to the point, so the scale is what makes it a size of the drawing: the scale 1 puts a page of 8.27 inches at
8.27 units, and the Unit option (`Enter unit [MM/Centimeter/Meter/Kilometer/Inch/Foot/Yard/MILe/Unitless] <Unitless>:`) reads those inches as that unit in a drawing of any `INSUNITS`, the scale 25.4 in a
drawing of millimetres for Inch. Each page chosen is an underlay of its own at the one point, scale and rotation, under the definition of a file and a page the drawing has
already. A drawing of R2007 or older says it cannot hold one. The External References palette lists each page as a row of Type PDF (Loaded, Unloaded, Not Found,
Unresolved, Unreferenced), shows the page as its preview, and its Attach PDF… item runs PDFATTACH; Unload, Reload, Detach and Change Path run -PDFUNDERLAY
(`?`, Detach, Path, Reload, Unload, each asking the names of the definitions with wildcards and commas, as -IMAGE does), which is the library's own form for the
palette and not an AutoCAD command; Detach, Unload and Reload each record one undo step (U restores a detached, unloaded or
reloaded underlay), and Unload/Reload write AutoCAD 2021's `ACAD` / `NOLOAD` extended data on each `PDFDEFINITION` (stored in AutoCAD 2021's `ACAD_PDFDEFINITIONS` dictionary; when a drawing carrying legacy `ACAD_PDFUNDERLAYS` from older releases is opened, its definitions are moved into `ACAD_PDFDEFINITIONS` with clashing keys suffixed as `SuggestName` does, every underlay's reference is updated, and `ACAD_PDFUNDERLAYS` is dropped so saving writes only `ACAD_PDFDEFINITIONS`) so an
unloaded PDF underlay stays unloaded after saving and reopening in DXF and DWG. Inside an attached external reference, both unloaded raster images and unloaded PDF underlays stay hidden in the host drawing, matching AutoCAD 2021.

An underlay is drawn at its place with the colours the PDF has: its fade (0 to 100) and contrast (0 to 100, 100 as it is) take the colours towards the background, Monochrome makes
them grey, and "Adjust colors for background" (on for a new underlay) turns the lightness of every colour over on a dark background, black to white and white to
black, its hue kept, so that a page of black on white shows white on black. Inside a block reference, dashed strokes scale their dash lengths and phase by the block transform's overall scale (`√|det|`, the geometric mean of its X and Y scales under non-uniform scaling — for example, a `(4, 9)` block scales dashes by `6`), text drawn with a font the PDF does not embed in a mirrored block or flipped underlay (`Normal = (0, 0, -1)`) draws mirrored backwards along its baseline rather than upside down, and `PDFCLIP` or internal PDF clip paths (`W`/`W*`) compose within any outer `XCLIP` boundary on the enclosing block. PDFADJUST and -PDFADJUST ask `Select PDF underlay:`, `Enter PDF underlay option
[Fade/Contrast/Monochrome] <Fade>:`, `Enter fade value (0-100) <25>:`, `Enter contrast value (0-100) <75>:` or `Monochrome? [Yes/No] <No>:`, remembering the last option and value across runs; an out-of-range or non-integer Fade/Contrast prints `Requires an integer between 0 and 100.` and asks again, and underlays on locked layers are skipped (`1 was on a locked layer.`). PDFCLIP asks `Select PDF to clip:` (printing `Object selected was not a PDF underlay.` and asking again on a non-PDF pick), `Enter PDF clipping option [ON/OFF/Delete/New boundary] <New boundary>:`, then `Specify clipping boundary or select invert
option: [Select polyline/Polygonal/Rectangular/Invert clip] <Rectangular>:` with `Outside mode - Objects outside boundary will be hidden.` or `Inside mode ...` and `Delete
old boundary? [Yes/No] <Yes>:`, as IMAGECLIP; an underlay on a locked layer is refused (`The object is on a locked layer.`) and asked again, `Rectangular` transforms the two picked corners into page coordinates, clamps them to the PDF page rectangle `[0, width] x [0, height]` and stores a two-corner page-aligned boundary even on a rotated underlay, `Polygonal` clamps each picked vertex in page coordinates to `[0, width] x [0, height]` (refusing boundaries that collapse to zero area with `Invalid clipping boundary.`), `Select polyline` accepts open or closed lightweight and heavy 2D polylines (taking their vertices even when segments carry arc bulges) and trims the boundary to `[0, width] x [0, height]` in AutoCAD 2021's vertex order and winding (asking again with `Invalid clipping boundary.` if nothing lies inside the page), `Delete` clears the boundary and the clip flag (group 280 = 10), the
frame follows it, a polygon that crosses itself is refused (`Self-intersecting clip boundaries are not acceptable.`), and a zero-area boundary, a 2-vertex polyline or an underlay with a degenerate (non-invertible) transform is refused (`Invalid clipping boundary.`, asking again for a polyline on an invalid pick; at `Select polyline:`, a miss pick prints `Nothing Selected.` and asks again, a non-polyline prints `Selected object is not a polyline.` and asks again, and Enter ends the command). PDFLAYERS asks `Select PDF underlay:` (refusing one on a locked layer with `The object is on a locked layer.` and asking again) and
shows the PDF Layers dialog, the layers of the PDF (the optional content groups, in the PDF's own order) each On or Off, with All on and All off; with no window the
layers are listed and asked by name (`Enter layer name to switch or [All ON/All OFf] <done>:`, keeping spaces so `All off` and layer names such as `Layer 1` work as typed). A layer switched off leaves its lines out of the drawing. PDFFRAME (0 none, 1 shown and plotted, 2 shown and not plotted; 1 for a new document) draws the
frame, the boundary or the page's rectangle, in the layer's colour; an underlay not found, unloaded or off is drawn as its frame alone, with the file's name in the corner of one
not found. FRAME sets PDFFRAME, IMAGEFRAME, XCLIPFRAME and WIPEOUTFRAME together and reads 3 where any of the four differ (a new drawing, whose XCLIPFRAME is 2, reads 3, as AutoCAD's does; accoreconsole: `FRAME 0` makes all four 0 and U gives them back); changing FRAME, IMAGEFRAME, PDFFRAME, XCLIPFRAME, WIPEOUTFRAME or `WIPEOUT Frames` writes `Regenerating model.`. PDFFRAME, PDFOSNAP, UOSNAP and FRAME are each one undo step, which U takes back. PDFOSNAP (1 for a new document) lets the object snaps find the lines of a PDF, End, Mid
and Int of its strokes; its filled shapes and its letters give none, and with PDFOSNAP 0 only the frame (while PDFFRAME is 1
or 2) snaps. REFPATHTYPE (0 no path, 1 relative path by default, 2 full path; app-stored) sets the default path type for attaching references, images and PDF underlays; IMAGEHLT (0 frame only by default, 1 entire image; app-stored) and UOSNAP (0 to 2, default 1, refusing invalid values with `Requires 0 or 1 only`; app-stored) are kept as in AutoCAD 2021 without changing PDFOSNAP. On a clipped PDF underlay (PDFCLIP, rectangular or inverted), strokes wholly outside the clip never
snap; a crossing stroke whose visible part enters the aperture snaps to its true endpoints, midpoint and intersections
(even where those lie outside the boundary), and with PDFFRAME 1 or 2 the clip frame snaps to its own corners and edges and
intersects external drawing entities without producing a fake intersection where a PDF stroke crosses its own clip edge,
matching AutoCAD 2021. PDFFRAME and PDFOSNAP last as long as the document is open: a DXF has
no place for them.

Selecting PDF underlays (and nothing else) shows the contextual PDF Underlay tab, green as the Image tab is: Adjust (Fade and Contrast, each a slider and a box from 0 to 100,
Monochrome and Adjust colors for background), Clipping (Create Clipping Boundary, which runs PDFCLIP, New boundary, on the one underlay, and Remove Clipping), Options (Show
Underlay, the Frame box of PDFFRAME, and Underlay Layers, which runs PDFLAYERS) and Close PDF Underlay. A value written in it is one undo step named PDFADJUST, PDFCLIP or
Show underlay. The Reference panel of the Insert tab has Attach PDF, Clip (CLIP), Adjust (ADJUST), Underlay Layers (PDFLAYERS) and Snap to Underlays (PDFOSNAP). CLIP asks `Select Object to clip:` and hands the one object to the clip command of its kind with that prompt answered: a block or external reference to XCLIP, an image to IMAGECLIP, a PDF underlay to PDFCLIP, a viewport to VPCLIP; another object is `The object is ineligible for clipping.` ADJUST asks `Select image or underlay:` (objects selected before are taken) and hands the selection to IMAGEADJUST (its dialog) where it holds images, or to PDFADJUST where it holds PDF underlays; images with underlays are `Invalid selection set. Select underlay objects of the same file type only.`, objects of neither kind `Invalid selection`, none `Nothing selected.` (the words are those of AutoCAD 2021's AcUnderlay resources; the console has no CLIP or ADJUST to run).
PDFIMPORT turns a page of a PDF into objects of the drawing, as AutoCAD 2021 does, and -PDFIMPORT asks the same at the command line, which is what scripts, AutoLISP, Remote, MCP and Python run (no window opens for them). `Select PDF underlay or [File] <File>:` takes an underlay attached, or Enter for a file. The Insert tab has PDF Import, and so has the PDF Underlay tab for the underlay selected.

From a file, PDFIMPORT shows the file box and then Import PDF: the page drawn with its thumbnails, its size on paper with what it holds (`420 x 297 mm. 1204 lines, 86 texts, 1 image`), whether the insertion point is picked on screen, the scale (beside it what a millimetre of paper becomes), the rotation and the choices. -PDFIMPORT asks `Enter filename for PDF import:`, `Enter page number or [?] <1>:`, `Specify insertion point <0,0>:`, `Specify scale factor <1.0>:` and `Specify rotation <0>:`. At scale 1 an inch of the page is one unit of the drawing, whatever INSUNITS and MEASUREMENT say, as in AutoCAD 2021: a line of 72 points is 1 unit long. A scale of 25.4 gives a millimetre drawing the page at its size on paper.

On an underlay, `Specify first corner of area to import or [Polygonal/All/Settings] <All>:` asks what to take: every object that crosses the area or lies in it, whole, and a fill the area lies inside. The objects come where the underlay stands, with its scale and rotation, through its clip and with the layers PDFLAYERS shows. Settings opens PDF Import Settings, and then `Keep, Detach or Unload PDF underlay? [Keep/Detach/Unload] <Unload>:`.

What a page gives: a polyline for each path (a rectangle closed, with arcs as bulges), a circle or an arc for a curve within 0.01 mm of one, a spline for any other curve, and with Join line and arc segments one polyline of paths of one colour and width that meet end to end. Lineweights are the PDF's widths taken to the nearest of the list (0.25 point is 0.09 mm). Black is ByLayer; other colours are kept, white too. A fill is a SOLID where it is a convex triangle or quadrilateral and a solid hatch otherwise, 50 % see-through (a filled circle is a hatch of four arcs); a hatch takes the current lineweight, a SOLID and a picture the width of the page's line, as in AutoCAD. A ring of fewer than three distinct points has no area and is left out, and said; a fill of more than 4000 rings comes without its holes, which is said too. The dash pattern of a PDF's line is not read: such a line comes continuous, as in AutoCAD. Words are MTEXT, a line's words one text, in a text style named after the font (PDF Arial), standing where the page has them; a font Windows does not have is written in Arial, said once, and a font that does not say which characters its codes are gives no text, said once. What lies wholly outside the page's box is left out; what crosses its edge comes whole. A clip of the page cuts the lines and fills, and an arc that is cut stays an arc. Text that only clips (render mode 7) comes; invisible text does not. Layers are PDF_ and the name of the PDF's layer (characters a layer name cannot have become `$`), or PDF_Geometry, PDF_Solid Fills, PDF_Text and PDF_Images, or the current layer; a second import makes PDF2_ layers. Pictures (with Raster images, off at first) are written into PDFIMPORTIMAGEPATH, `PDF Images` beside the drawing, and attached from there; for a drawing never saved the command says which folder that is, and a dry run writes no file and says how many there would be. The whole import is one undo step; Esc while a large page is read leaves nothing behind. 200 000 lines come in about 5 s in the app.

| Variable | At first | Holds |
|---|---|---|
| PDFIMPORTMODE | 6 | Added up: 1 as a block, 2 lineweights, 4 join, 8 solid fills as hatches, 16 linetypes from collinear dashes (PDF_IMPORT) |
| PDFIMPORTFILTER | 8 | What is left out: 1 vector geometry and fills, 2 TrueType text, 4 solid fills, 8 raster images |
| PDFIMPORTLAYERS | 0 | 0 the PDF's layers, 1 a layer for each kind of object, 2 the current layer |
| PDFIMPORTIMAGEPATH | PDF Images | The folder of the pictures |

The dialogs and the variables are one choice, remembered for the next time. Not built: PDFSHXTEXT (letters drawn as lines made into text again), PDFs that need a password, the underlays of DWF and DGN files, and the layers of an underlay in AutoCAD's own form (the managed API has no way to write them, so they are kept in the underlay's extended data and AutoCAD does not see them).

BATTMAN shows the Block Attribute Manager of the block of an INSERT selected (resolving modified dynamic `*U*` inserts to their parent block), else of the first block with attributes:
its attribute definitions in the block's order, the modes as AutoCAD's letters (I invisible, C constant, V verify, P
preset, L lock position, M multiple lines), a tag given twice in red. Move Up, Move Down, Edit (tag, prompt, default,
modes, text options and properties) and Remove change the list; Apply and OK write it into the block, and what the manager did from its opening to its closing is one undo step, BATTMAN (Select block shows the next block in a step of its own); Apply followed by Cancel keeps what was applied, still as that one step,
and the INSERTs keep their attributes until Sync runs ATTSYNC's logic on every one of them, or at once with "Apply changes
to existing references" in its Settings. Found in drawing counts the INSERTs of the block everywhere (every space, layout and
other block); the second count is that of the current space, as AutoCAD's: Found in model space on the Model tab, Found in
current layout on a layout's, so that a block of 3 INSERTs with 2 in model space and 1 in Layout1 says 3 and 2 on the Model
tab and 3 and 1 on Layout1. A block GB of GRID, LEVEL and REV with LEVEL moved up and synced gives each INSERT
LEVEL then GRID, their values kept. A tag renamed and applied with the INSERTs left alone keeps its value on the Sync that
follows, in the same dialog or after Select block (GRID renamed AXIS, applied, then Sync: each INSERT's value of GRID is the value of
AXIS), the manager remembering the tags the INSERTs still carry until the block is synced. Move Up and Move Down are greyed on a constant attribute, as AutoCAD's are. Another
block chosen in the list, or Select block, with changes not yet written asks first, as AutoCAD's manager does:
`The attributes in the current block have been changed.` and `Do you want to save these changes?` (AutoCAD's Block
Attribute Manager Alert), Yes writing them and No dropping them. AutoCAD has no command-line form of BATTMAN, and with no window it says so. ATTDIA 1
makes INSERT and -INSERT ask the values of the attributes in the Edit Attributes dialog, eight a page in the block's
order, the constant ones left out and a value to be verified asked once; Cancel places the defaults.
The % button beside the Default of the Attribute Definition dialog (ATTDEF) and of the Edit Attribute Definition dialog (TEXTEDIT), the Value of the Enhanced Attribute Editor (EATTEDIT) and the Default of the Edit Attribute dialog of the Block Attribute Manager shows the Field dialog and puts the field it ends with, in its markers (`%<\AcVar Date \f "dd/MM/yyyy">%`), at the caret of the box; the attribute or definition written holds it as a field of its text (`CadFields`), showing what the field comes to, and where the window shows no Field dialog the button is grey. Typing over the words of a text that holds a field takes the field away.

BEDIT (BE) opens a block in the Block Editor, as AutoCAD 2021's (the Open in block editor box of the Block Definition dialog
opens it on the block once BLOCK has made it): the Edit Block Definition dialog lists
`<Current Drawing>` (model space itself) and the named blocks, no layout, external reference or anonymous block, and a
name not in it makes a new, empty block; -BEDIT asks `Enter block name or [?]:`. The block is shown alone in a space of
its own ([`CadDocument.BlockEditor`](xref:OpenCAD2D.CadBlockEditor), `CadSpace.IsBlockEditor`), where
every command draws into and modifies the block's own entities, each an undo step; undo stops where the block was opened
or last saved. BSAVE (BS) redefines the block and draws every INSERT anew (their attributes are not synchronised, as
ATTSYNC is not run), merging the session so far into one undo step, `BEDIT`. A dynamic block saved so has the anonymous
*U blocks its INSERTs place worked out anew from the new definition at each INSERT's values, as AutoCAD 2021's
`UpdateAnonymousBlocks` works them: a panel whose INSERTs of Width 150 and 200 placed *U1 and *U2, given a circle and
saved, has them place *U3 and *U4, each stretched to its width with the circle, INSERTs that shared *U1 sharing *U3, and
*U1 and *U2 left in the drawing placed by none, as AutoCAD leaves them. The INSERTs' attributes follow as AutoCAD 2021's
`UpdateAnonymousBlocks` left them (probed in its console): an ATTRIB whose ATTDEF is locked in the block and held by an action
is made anew from the ATTDEF as the new *U block holds it, its words kept and its place, height, rotation, colour and the rest
the definition's again, whatever the user gave it (a TAG ATTRIB made 4 high, turned 1 radian and moved to (1100, 510) by the
user is 5 high, turned 0.3 and at (1140, 515) once the TAG ATTDEF is made 5 high and 0.3 turned and moved to (90, 15)); the other
ATTRIBs keep what they have, an ATTDEF added makes none and one erased takes none away. The same goes for every other action:
a move, scale, rotate, flip, array, lookup, XY and polar stretch, and the visibility states, of a panel given a circle and saved,
worked out the same *U blocks as AutoCAD 2021's `UpdateAnonymousBlocks` of the same panels, line for line (ten kinds of action,
four INSERTs each, one of them turned and scaled by 2, a circle added and then lines moved: 80 of 80 pictures alike). A line an action holds that is erased in the
Block Editor drops out of the action, which goes on with the rest and keeps every value of the INSERTs: the bottom of a panel
whose Width moves it and the right edge, erased, leaves the right edge moved to 150 in the *U block of the INSERT set to 150
and no bottom; an action left holding nothing does nothing. An array that loses a line is not worked out: AutoCAD 2021 drew no
copies of the rest, and for a panel of that one action reset its Width to 100, and the *U blocks stay as they were. BSAVEAS copies the content (including dynamic block parameters, actions, visibility states and annotative flags) to a new block
and goes on with it, the one opened left as it was. BCLOSE (BC) asks `Save changes to DOOR? [Save/Discard/Cancel]
<Save>:` of a block with changes not saved; Discard reads the drawing back as it stood when the block was opened or last
saved, so a new block never saved is not made. A door of one line given a second and saved shows both in every INSERT,
and one undo after BCLOSE takes the session back. Commands that leave the block or work on another space (BEDIT, -BEDIT,
REFEDIT, -REFEDIT, REFSET, REFCLOSE, XREF, -XREF, XATTACH, IMAGEATTACH, PDFATTACH, -PDFATTACH, EXTERNALREFERENCES, LAYOUT,
PLOT, -PLOT, PREVIEW, PAGESETUP, -PAGESETUP, EXPORTPDF, PUBLISH, -PUBLISH, MSPACE, PSPACE, MVIEW, VPORTS, -VPORTS, QSAVE,
SAVEAS) say `Not allowed in the Block Editor.`.
The window's save paths (the Save button, Ctrl+S, Ctrl+Shift+S, menu Save, Save As Template, Save All and a close
answered Save) are refused with the same message while the Block Editor is open, and autosave skips a drawing while its
Block Editor is open (logging that it was skipped and leaving any earlier `.autosave` copy untouched, including on a crash
during BEDIT, without restarting the autosave clock so the next 1-minute check after `BCLOSE` writes the copy), so
uncommitted block edits are never written to disk and a close answered Save keeps the drawing open.
BEDIT opens in the World UCS, and UCS and UCSMAN are refused inside it (`** UCS command not allowed in block editor. **` and `** UCSMAN command not allowed in block editor. **`),
as in AutoCAD 2021. BCLOSE, by Save, Discard or with nothing changed, gives model space its UCS back as it was before
BEDIT, without its name; UCS Previous then gives the World UCS, and once more that UCS.
The Geometric and Dimensional panels of the Block Editor tab start the constraint commands on the block's objects: Auto Constrain (AUTOCONSTRAIN), Linear (DCLINEAR), Delete (DELCONSTRAINT) and the Parameter Manager (PARAMETERS); the constraints are kept in the block and saved with it by BSAVE. Parameter Constraint opens a menu of BCPARAMETER's seven kinds and Convert, which the Block Authoring Palettes list on their Constraints tab. Construction starts BCONSTRUCTION and Block Table starts BTABLE.
The Visibility State box of the Block Editor tab is live for a block of visibility states
([`CadBlockEditor.VisibilityStates`](xref:OpenCAD2D.CadBlockEditor.VisibilityStates)): the first is shown
when the block opens, and another chosen (`CadDocument.SetBlockEditorVisibilityState`) hides what another state lists and
it does not, which is then neither drawn nor picked; an object drawn in the editor joins every state. Choosing a state is a
view of the block, no undo step. RESETBLOCK puts the dynamic block references selected back to their blocks' own values,
their locked attributes back at their places in the block (those of a mirrored reference stay), one undo step, and says
`2 blocks reset.`, counting every block reference selected as AutoCAD 2021 counts them.

BCPARAMETER (and -BCPARAMETER, which asks the same) makes a constraint parameter in the Block Editor: a dimensional
constraint of the block with a name, grips and a value set, which is a property of every block reference. It asks
`Enter an option [Linear/Horizontal/Vertical/Aligned/ANgular/Radius/Diameter/Convert] <Linear>:`, then the points
(`Specify first constraint point or [Object] <Object>:`), the circle or the arc, or the two lines of an angle
(`[3Point]` takes its vertex and ends), the dimension line location, `Enter number of grips [0/1/2] <1>:` and
`Enter value or name and value <d1=100>:`. Linear takes horizontal or vertical from where the dimension line stands.
A point is an end of a line, an arc or a segment of a polyline, the middle of a line, an arc or a segment, or the centre
of an arc, a circle or an arc segment. A name or a value that is refused (`12cm`, a name in use) is told and asked again,
the points and the location kept; a refusal of the value offered ends the command, and so does one of the points (the
constraints fix their distance already).
`Convert` asks `Select dimensional constraints to convert:` and makes a parameter of one grip of each constraint picked,
with its name, value or expression and description, its dimension gone, all in one undo step: `Wide=100` and `rad1=10`
converted answer `2 dimensional constraints converted.`; one the library cannot convert is named and left as it is. In a
block with none it says `0 dimensional constraints converted.` and asks nothing.
A value typed other than the one measured moves the block's geometry, held by its geometric constraints: a plate of
100 by 50 whose sides are held level and upright, given `Width=150` on its lower side, is 150 wide. The name,
description, grips, expression and value set are set in Properties; the Parameters Manager lists them, and
-PARAMETERS changes and deletes them by name. ERASE and UNDO work on them; MOVE does not move one apart from its
geometry. On a block reference each is a property, set in Properties, by the grip of its end, or in the quick
properties, and Reset Block puts them back. An expression such as `Gap*12` is read only there.

Geometry edited after it was constrained takes its constraints with it: one side of the plate moved by 10,5 moves the
corners it is joined at, the sides stay level and upright, and Width stays 100. An edit the constraints cannot follow is
taken back and says why. A parameter whose measured object is erased or exploded goes with it: `Constraint parameter Width was erased with the geometry it measured.` The same holds for
an edit in place (REFEDIT) saved by REFCLOSE. -BLOCK over the name of a dynamic block makes a plain block, as in AutoCAD.

The geometric constraint commands (GCHORIZONTAL and the rest) and DELCONSTRAINT work in a block that has parameters too,
and move the objects that stand off a new constraint; Smooth cannot be added there. Once a block has parameters, the
dimensional constraint commands (DCLINEAR and the others) are refused in it: use BCPARAMETER. A dimensional constraint
made before the first parameter stays: -PARAMETERS and the Parameters Manager give it a new value or name (`Wide` set to
140 moves the side and draws `Wide=140`), the Parameters Manager's Delete, -PARAMETERS Delete, ERASE and DELCONSTRAINT
take it out, and it can be converted.
The library solves the block after each edit; one it cannot solve is taken back with one line that says why, as `The
constraints of the block PLATE hold an AcSymmetricConstraint, which OpenCAD2D does not work out.`
No user parameter takes the tag of an attribute of the block: `A parameter with that name already exists in the block.`
Not yet: an aligned parameter of a point and a line or of two lines, the middle of an arc and the points of a polyline
with arcs for the three points of an angle, and a grip at the base point (two grips are kept in the file).

BCONSTRUCTION makes construction geometry in the Block Editor: it asks `Select objects or [Show all/Hide all]:`, then
`Enter an option [Convert/Revert] <Convert>:`. A converted object is drawn grey and dashed in the editor, in every
visibility state, and is picked, moved, stretched by actions and erased there as any other; no block reference draws it.
It is kept as AutoCAD 2021 keeps it, invisible and with the extended data `ACAD_BCONSTRUCTION` (1070 = 1), in DXF and DWG.
A plate 100 long with a centre line converted and a Linear parameter stretching both draws 200 long at Distance1 200, its
centre line following to 210 and staying hidden, here and in AutoCAD. Revert gives the object back; Hide all and Show all
switch what the editor draws and change nothing in the block. EXPLODE of a block reference leaves no construction
geometry, and of a block with visibility states nothing that is hidden, as AutoCAD 2021's does; an object of another block
that is invisible comes out invisible. `-INSERT *name`, BURST and `vla-Explode` leave out the same, and a solid left out so
does not stop any of them.

BATTORDER, in the Block Editor, shows the Attribute Order dialog (Move Up, Move Down; Alt+Up, Alt+Down): the order of the
attribute definitions, which is the order INSERT asks their values in once the block is saved. With no window it asks
`Enter attribute tags in order <A,B,C>:`; the tags left out follow in the order they had. A screenshot draws the dialog
with `--dialog battorder`.

Ctrl tapped while INSERT drags a dynamic block takes the insertion point to the next of the block's grips that have
insertion cycling on, in the order the block keeps, and after the last back to the base point: the next point picked is
where that grip goes. An AutoCAD block's cycling points are read as it keeps them. BCYCLEORDER, below, edits the
order.

The Block Editor authors dynamic blocks as AutoCAD 2021's does, through the library's own writers
([Dynamic blocks](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/dynamic-blocks.md)), so the blocks it saves are the ones AutoCAD reads and sets. BPARAMETER asks
`Enter parameter type [Alignment/Base/pOint/Linear/Polar/Xy/Rotation/Flip/Visibility/looKup] <Linear>:` and then the prompts
of the kind: a Linear parameter asks `Specify start point or [Name/Label/Chain/Description/Palette/Value set]:`, the endpoint
and the label location; Polar asks the same, and XY asks `Specify base point or [Name/Label/Chain/Description/Palette/Value set]:`, the endpoint and the label location; Rotation the base point, the radius of the parameter and the default
rotation angle; Flip the base point and the endpoint of the reflection line; Point, Visibility and Base the one location;
Alignment the base point and the direction. Name, Label, Description, Chain and Palette set the element's name, the label
and description of its property, whether its actions chain and whether the property shows in an INSERT's Properties; Value
set asks `[None/List/Increment]` and then the list, or the increment, minimum and maximum (angles in degrees). A Linear
parameter from (0, 0) to (100, 0) with its label at (50, -20) is `Linear`, its property `Distance1` (the labels number as
AutoCAD's do: Distance1, Angle1, Position1), at 100. A Visibility parameter starts the block with one state,
`VisibilityState0`, showing every object. looKup asks the location and `Enter number of grips [0/1] <1>:`.

BACTION Lookup asks `Select parameter:` (a lookup parameter; one that has an action already is refused) and opens the new
action's Property Lookup Table, which BLOOKUPTABLE (`Select lookup action:`) opens again. Input Properties are on the
left, Lookup Properties on the right; Add Properties lists the properties of the block's other parameters. A cell of an
input takes a value (angles in the drawing's units) or a list such as `1200, 1300`, and that of a flip or of the
visibility state is chosen from a list; a range such as `[600,900]` is
refused, as AutoCAD 2021 cannot read such a table back. Audit says `No errors found.`, `Empty cell found.`,
`Invalid data for cell.` or `Duplicate row of input values found.`; it also names a visibility state the block does not
have, and says when the table has no lookup property. OK saves no table with such a fault. A visibility state renamed is
renamed in the table too. A row that names a state since deleted keeps the state an INSERT shows and sets its other inputs,
as AutoCAD 2021: a row of the state alone changes nothing. Tab goes across a row and on
to the next. Under a lookup column stand what it shows when no
row fits (`Custom`) and `Allow reverse lookup` or `Read only`. With no window the command asks the input properties of a
new table, separated by semicolons, and then a line for each row, `values = label`: with the inputs `Width; Height`,
`900; 2100 = 900 x 2100`.

BTABLE makes the Block Properties Table of the block, as AutoCAD 2021: it asks `Specify parameter location or
[Palette]:` and `Enter number of grips [0/1] <1>:`, then shows the window. Where the block has a table already, BTABLE,
a double click on its symbol or Block Table... of the right-click menu opens the window at once; MOVE and ERASE move and
erase the symbol. Add properties lists the parameter properties and the attribute definitions not yet in the table, and
each becomes a column, headed by the property's name; constraint parameters and user parameters are among them. The
`fx` button makes a new user parameter and its column: a name, a value or an expression, a type (Real, Distance, Area,
Volume, Angle, String) and `Display in Properties palette`. A refusal is said in AutoCAD's words
(`Parameter with the new name already exists.`). The parameter is made at once, its own undo step, and stays where the
table is cancelled; an angle and a parameter worked out from an expression get no column. A column's header sorts, moves, deletes or clears it; a cell's
right-click menu inserts, deletes, clears and moves rows, Alt+Up and Alt+Down move them, and text pasted from a
spreadsheet fills the cells from the one focused. A distance is in the drawing's units and an angle in the units of the
drawing; a cell not typed over keeps the value of the file to the last digit (33.333333333333336 stays so). `Default
value when properties do not match table` is what the column under the cursor takes where no row matches, `Last Value`
to keep what it had. Audit lists the faults, in AutoCAD's words and with the row and the column, such as
`Row 2, Width: a cell value is blank or invalid.`, and frames those cells; OK saves no table with a fault. A table whose
values a value set no longer takes opens with its faults listed, and saves once they are cured. With the rows
`Width, Height` = `100, 50` and `150, 60`, a block reference offers the two rows by its grip and as `Block Table1` in
Properties. With no window the command asks the properties, separated by semicolons, and then a line for each row, its
values separated by semicolons; `Palette` `No` keeps `Block Table1` out of Properties.

A drawing older than AutoCAD 2010 cannot hold the table, and BTABLE says so before it asks anything. A row is set by its
place from 0: a number with no row is refused with the number of rows the table has.

Not yet: an expression in a cell such as `d1*0.5` (the window says it is not taken), a column of an angular user
parameter, a table with no grip (answer 1), and a table with no rows.

BGRIPSET asks `Select parameter object:` and `Enter number of grip objects for parameter or reset position
[0/1/2/Reposition]:`, the numbers being those of the parameter's kind. BCYCLEORDER shows the Insertion Cycling Order
dialog: the grips Ctrl goes through while INSERT drags the block, each checked or not, in order; with no window, their
names typed in order (`Distance1 end, Distance1 start`), those left out not cycled through.

MOVE and COPY move and copy the parameters and actions selected: a parameter with its points, label and grips, an action
its bar. A parameter copied takes the next free name and label (`Distance2`). An action copied alone follows the same
parameter and works on the same objects; copied with its parameter and objects, it is tied to the copies, and so are the
parameters and actions a copied flip carries: a rectangle 100 x 50 with a distance and a flip, all copied, has four
properties that each move their own side. A lookup parameter copied has no lookup action until BACTION Lookup gives it
one. A lookup action
and a visibility, alignment, base point or block table parameter are not copied: the command copies the rest and names
what it left out (`Not copied: Lookup1, Visibility State.`).

BACTION asks `Enter action type [Array/Lookup/Flip/Move/Rotate/Scale/sTretch/Polar stretch] <Move>:`, `Select parameter:`
(a pick near the parameter's glyph; one the action cannot follow is refused in AutoCAD's words, `Invalid selection.  Action
requires a Rotation parameter.`), for a move, a stretch and an array `Specify parameter point to associate with action or
enter [sTart point/Second point] <Second point>:` (of an XY parameter `[Base point/Second point/Xcorner/Ycorner]`), then
the objects (a stretch asks `Specify first corner of stretch frame or [CPolygon]:` and the opposite corner first, or with
CPolygon the points of a crossing polygon, Enter ending it once there are three, a point whose side would cross another
refused with `Invalid point, polygon segments cannot intersect.`; a
polar stretch the objects to turn only as well; an array asks the distance between rows or a two-point unit cell for an
XY parameter and between columns) and, for Move, Stretch and Polar stretch,
`Specify action location or [Multiplier/Offset]:` (Scale, Rotate and Flip ask `Specify action location:` without
`[Multiplier/Offset]`, and Array asks no action location). A move and a stretch follow the point answered, by its
keyword or by a pick nearest it: the end, the start point, or a corner of an XY parameter (Xcorner is x of the second point
and y of the base point, Ycorner the other way), so that the top left corner of a panel given Ycorner follows the vertical
distance alone. A stretch of the start point moves when the start grip is dragged and stays when the distance is typed, as
AutoCAD's does. Objects with no point in the frame, as ALL takes, are left out of a stretch and counted on the command
line. An array follows the second point. A flip stands beside other parameters and actions: a panel 100 by 50 with
a stretch and a flip about x = 20, flipped and set to 150, has its right edge at -110. A flip may also mirror a part of what
another action works on where the order of the two does not tell: a move or a stretch along the reflection line, a scale
about a point on it. So a door whose Width stretches the frame and scales the leaf and its swing about the hinge takes a
flip of the leaf and the swing alone about the wall line through the hinge. Refused: a part where the order tells (a move
across the line, a rotate, an array), two flips of one object whose lines are neither the same nor at a right angle, an arc
a stretch holds by one end, an attribute definition a flip would turn over (a line not square to its baseline), and one a flip mirrors and another
action works on too. An Angle offset typed in Properties afterwards that would make the order tell is refused the same way. So is Chain actions
on a parameter a flip holds, at BACTION or in Properties: turn it off, or leave the parameter's objects out of the flip.
Each
BPARAMETER and BACTION is one undo step; the INSERTs of the block work when it is saved with BSAVE.

A parameter is drawn on the canvas in blue (its dimension line with an arrowhead at each end, its grip a small square, its label
by it, a rotation parameter a circle) and an action in yellow (a lightning bolt with its name), the ones selected in white.
They are picked by a click on the glyph, in a selection (ERASE takes them out, with the grips of a parameter and the actions
that follow it) and by Properties: the Misc group (Name, Show properties, Chain actions, Number of grips: 2 for a linear parameter, 4 for an XY one), the Geometry group
read only, Property labels (the name and description of each property), Value set (type None, List or Increment, its
minimum, maximum, increment or list, in degrees for an angle) and for an action its multiplier, angle offset, spacings and
number of objects. A row set is one undo step and the graph is written in place: AutoCAD 2021 read a Linear parameter's name
changed to `Length`, a list of 100, 150, 200 and 300, a description and a multiplier of 0.5 as set.

BVSTATE shows the Visibility States dialog (New with its options Hide all, Show all and Leave unchanged, Rename, Delete, Move
Up, Move Down, Set Current), and with no window asks `Enter an option [New/Set/Delete] <Set>:` as -BVSTATE does. BVHIDE asks `Select objects to hide:` and `Hide for current state or all visibility states [Current/All] <Current>:`,
and BVSHOW asks `Select objects to make visible:` and `Make visible for current state or all visibility states [Current/All] <Current>:`; an object the
parameter did not govern is governed by hiding it and stays shown in the other states, and one hidden in every state is kept
invisible. A new state is added last and the current state is not changed; the first state is the one an INSERT shows until
its property is set, and the block is kept in it. The current state cannot be deleted (`Cannot delete the current visibility
state.`), nor the last one. BAUTHORPALETTE shows the Block Authoring Palettes, a small window with Parameters, Constraints and
Actions tabs, each tool starting BPARAMETER, BCPARAMETER or BACTION with its kind answered (BAUTHORPALETTECLOSE closes it); the Parameter and Action
buttons of the Block Editor tab list the same kinds. BTESTBLOCK opens the block as it stands, saved or not, alone in a copy of
the drawing, as the drawing `Test Block Window - DOOR`, to try its grips and properties; the block open is not changed.

REFEDIT edits a block reference in place, as AutoCAD 2021's: the objects of the reference's block are copied into the
drawing where the reference draws them (the working set), every command works on them, and REFCLOSE writes them back into
the block or throws them away. REFEDIT and -REFEDIT ask alike, on the command line: `Select reference:` (a reference selected
before the command is taken instead; anything that is not a reference says Object is not a valid reference), and where the
point picked reaches a block nested in the reference, Reference: A and Select nesting level [Ok/Next] <Next>:, Next (or
Enter) stepping from A to A > B and round again; then Enter object selection method [All/Nested] <All>:. A block that
holds attribute definitions then asks Display attribute definitions [Yes/No] <No>:, the answer kept by
[CadDocument.RefEditAttributeDefinitions](xref:OpenCAD2D.CadDocument.RefEditAttributeDefinitions). All takes
every object of the block; a leader picked without its note brings the note into the working set, so that the link is
kept when the edit is saved; Nested asks Select nested objects or [All]: for points, one object a point (the one whose own
line lies nearest the point, within the pick aperture: a point in the middle of a circle or in the box of a slanting line but
far from it reaches neither; a text, a hatch or a reference by its box), 1 found or 0 found each, and ** At least one object
must be selected to edit a reference ** for none. A point that reaches no object is the first corner of a window, Specify
opposite corner: asking the other, which takes the objects whose box lies wholly inside when it is to the right and those
the box meets when it is to the left (`2 found`); Enter in place of the corner ends the selection. Whether
the objects outside the working set are locked is RefEditLocksObjects, and whether an external reference's layers
take names of their own is RefEditUniqueNames (both boxes of the Reference Edit dialog's Settings, which have no question on
the command line; see below). A block BOX of a line from (0, 0) to (100, 0) and a circle of 10 about (50, 30), placed at
(1 000, 0), opens as 2 Added to working set with the line at (1 000, 0)-(1 100, 0) and the circle about (1 050, 30); the
references of the block draw it without those two objects while the edit lasts. The attribute definitions of the block stay in
it unless they are displayed, and the attributes of the references are never touched (no ATTSYNC is run). A block placed
with scale factors that differ in size (2, 3, 1) is refused, ** Cannot REFEDIT a non-uniformly scaled block **, as AutoCAD
does (a mirror, -2, 2, 2, is not a difference); a reference of a dynamic block whose values are changed (it places an anonymous
`*U` block) opens the block's definition, and saving works the references out again, each with its own values; any other
anonymous block says ** Cannot REFEDIT anonymous block **, and a
dimension's or a table's ** Cannot REFEDIT dimension or table blocks **.

While the edit lasts the objects of the drawing that are not in the working set are locked: a command's selection leaves them
out and any other change of one is refused with `The line 2F is not in the working set.`; the window draws them faded, as
XFADECTL says (0 to 90 per cent, 70 as AutoCAD 2021 gives it, `Requires an integer between 0 and 90.` for 95). Objects drawn
after the edit opened (drawn, copied, offset, mirrored, exploded) are not locked and join the working set at once, as in AutoCAD 2021: REFCLOSE Save writes them into the block (or the file of an external reference) and Discard erases them, unless REFSET Remove took them out, when they stay in the drawing as its own and are locked like the rest of it outside the set (so that no command cuts them into pieces that would join the set); an INSERT of the edited block, or of a block that places it, made during the edit stays in the drawing, as it would make the block place itself; objects the drawing had before the edit are in the set only once REFSET adds them. REFSET says Transfer
objects between the RefEdit working set and host drawing..., asks Enter an option [Add/Remove] <Add>: and Select
objects: (the lock does not keep the selection from objects it holds): Add puts objects of the reference's space into the
set and takes back those Remove took out; Remove leaves them in the drawing as its own (locked) objects, and the objects of the block
they came from leave the block when the edit is saved and come back if it is discarded. It says 3 Added to working set (or
1 Removed from working set) for the objects it moved and ** 2 selected objects are already in the working set ** (or
** 1 selected object is not in the working set **) for those it had nothing to do with. REFCLOSE asks Enter option
[Save/Discard reference changes] <Save>:. Save writes each object of the working set into the block as a new object (with
a handle of its own), put through the reference's placing the other way, and erases the one it came from, so that an object
erased in the drawing leaves the block; every reference of the block is drawn anew. It says 1 object added to BOX for the
objects that came from the drawing, 1 object removed from BOX for the objects of the block that left it (each line only
where there is one) and 2 block instances updated for the references drawn anew. The circle of the example moved 50 up
in the drawing and saved is the circle about (50, 80) in the block. Discard erases the copies, says nothing and leaves the
block as it was. What was drawn in the drawing before the edit and never added stays in it either way; what was made during the edit goes with the working set (into the block on Save, erased on Discard). REFEDITNAME holds the name of the
block ("" with no edit, read only).
Undo steps through the commands of the session and stops where it opened; once REFCLOSE has run the whole session is one undo
step, `REFEDIT`, which one undo takes back (for a session resumed from a drawing saved mid-edit, undo stops at REFCLOSE so it
does not reopen the stale edit state; discarding a local reference edit also closes cleanly even if its host reference was
deleted while outside objects were unlocked). BEDIT says `** BEDIT command not allowed during reference editing **`, REFEDIT
again `** Command not allowed, BOX already checked out for editing **`, QSAVE and SAVEAS `** Drawing save not allowed during
reference editing **` (the window's Save button, Ctrl+S and the Save As dialog say the same and write nothing), REFSET and REFCLOSE with no edit open `** Command not allowed unless a reference is checked out with
REFEDIT command **`, and these commands say `Not allowed in the Block Editor.` inside it. An edit is kept in the drawing, in the XRECORD
`OPENCAD2D_REFEDIT` of the named object dictionary, so that a drawing saved in the middle of one opens with the edit still open. The
ribbon shows AutoCAD 2021's Edit Reference panel while an edit is open, at the right end of whichever tab is shown (Home, Insert or any other; the strip of the tab takes its steps in the width left): Save Changes and Discard Changes run REFCLOSE with Save or Discard, Add to Working Set and Remove from Working Set run REFSET with Add or Remove, and the panel goes at REFCLOSE (`MainViewModel.IsRefEditOpen`). AutoCAD's own menu-bar items for the working set (Tools, Xref and Block In-place Editing) and its Refedit toolbar are not built: the app has no menu bar and no toolbars, and the panel is the way in. A block array is refused (`A block array cannot be edited in place.`). The
object menu of a block reference starts REFEDIT as Edit Block In-place, and that of one external reference as Edit Xref
In-place. AutoCAD 2021's accoreconsole has no REFEDIT, REFSET or
REFCLOSE, fed by a script or by standard input (`Unknown command`; ARXLOAD of AcRefEd.arx fails there, and a long transaction,
which REFEDIT is made on, returns no transaction), so the prompts and messages are read from the string table of AcRefEdRes.dll,
AutoCAD 2021's own resource file for it, and the order they come in is the presenter's guess; XFADECTL and REFEDITNAME were probed
in the console.

The working set is tied as the block is. An associative array of the block is one in the working set: ARRAYEDIT edits it,
and moving its path writes its items along the path again. A dimension, hatch or leader follows the object of the set it
is tied to. REFCLOSE Save ties the block's objects the same way, with what was changed; Discard leaves the block as it
was. After REFCLOSE, Save or Discard, the unnamed `*U` blocks of the working set's arrays, and those of the block's arrays that the saved ones replaced, are gone unless something else names them: a block of one path array has the same 2 `*U` blocks after any number of sessions (it gained 2 each time). A `*U` block made while the edit was open that no object of the working set draws with, as a routine makes one to insert later, stays. A table in a reference placed at 2 has words twice as high in the working set, and the block gets them back at their own height on Save: a cell that had no height of its own has none after it, and a table drawn in the session is saved with the heights that look as they did (4.5 shown is 2.25 in a block placed at 2). A reference inserted scaled has its path arrays without their paths while it is edited, and the block keeps them tied
when it is saved; what ARRAYEDIT changed of one is saved too, its items along the path, and the same where the path was
left out of the working set. REFEDIT cannot run in AutoCAD 2021's console, so how AutoCAD ties its working set was not measured.

**An external reference edited in place.** REFEDIT on an INSERT of an external reference works as it does on a block, on
the objects of the model space of the drawing the reference names (the drawing is only read, and its file is not touched while
the edit lasts): they are copied into the drawing where the reference draws them, the references of that file draw it without
them, and REFCLOSE Save writes them back into the file itself, DWG or DXF, whole and in the version the file had (a DWG of
AutoCAD 2013 stays AC1027), the objects that were not in the working set, its layers and its blocks as they were. The
reference of a file with a reference of its own nested in it is edited through the one that names it: where the point picked
reaches the nested reference the dialog and the command line list `SITE` and `SITE > INNER`, and the edit of the second
writes the file of INNER. A block of the file is not edited that way (`Selected Xref Block is NOT editable.`), nor is a
reference whose file is not found, unloaded, saved with `$XEDIT = 0` (`XEDIT` `0..1`, default `1`), or cannot be read (`Selected Xref Block is NOT editable: .\site.dxf`).
With unique layer and symbol names on, as AutoCAD 2021's Reference Edit dialog has them by default (RefEditUniqueNames), the
layer WALL of the file is the layer `$0$WALL` in the drawing while the edit lasts, a copy of it with its colour, linetype and
switches (the number raised past a name the drawing has), and the drawing's own WALL is not touched; off, the objects keep
WALL and share the drawing's layer of that name. When the edit is saved the file's own names come back: `$0$WALL` and
`SITE|WALL`, the layers the reference brought into the drawing, are WALL in the file, a layer of the drawing the objects added
with REFSET stand on (FOO) is added to the file with its look, and AutoCAD's list is said first: `The following symbols will
be added to Xref file:` and `Layers: FOO`. After it come `1 object added to SITE`, `1 xref instance updated` and `SITE
redefined and reloaded.`; the layers made for the edit are gone from the drawing, and the layers the reference brought are
read from the file saved. A circle of 10 about (50, 30) in a file moved 50 up in the drawing and saved is the circle about
(50, 80) in the file, and AutoCAD 2021 opens the file saved (a DWG of AC1027 and of AC1032, AUDIT 0 errors) and shows the
circle there and the line added on its layer `SITE|FOO`. Where the file is of an older release than the drawing, REFEDIT says
`The Xref selected references a previous drawing file format.` and that the edits saved back are in the release of the file.
A file that changed on disk since it was read is reloaded first, `Xref may have changed and must be reloaded: path` and
`Reload the Xref [Ok/Cancel] <Ok>:`; one another AutoCAD holds open (a `.dwl` or `.dwl2` beside it) is not checked out
(`Xref cannot be checked out for editing:`, the path and `A file lock already exists on the drawing.`). A file that is gone
or read only, or that changed since the edit began, refuses the save, `** Failed to Saveback Xref file **`, the edit still
open to be saved again or discarded; a DWG the writer cannot write whole (it leaves out an object type it has none for) is
refused the same way rather than losing those objects. Discard writes nothing: the file is byte for byte as it was. The file is
written beside itself first and moved over the old one, so that a write that fails leaves the old file. Once a file is
written the step cannot be taken back, so undo stops where the edit closed. The text styles, dimension styles and blocks of
the file keep their own names in the drawing while the edit lasts, merged by name with the drawing's own, and go back
as they are; the names `$0$` and `|` of a text style, linetype, dimension style or block an object stands on are made the
file's own when saved.

**The Reference Edit dialog.** REFEDIT (not -REFEDIT) shows AutoCAD 2021's Reference Edit dialog where the window has one:
Identify Reference lists the references the point reaches (the name, `Xref` or `Block`, indented by how deep it is nested) with
the path of the one chosen (the file of an external reference, `Xref file not found`, or `Block definition`) and Automatically
select all nested objects or Prompt to select nested objects; Settings has Enable unique layer and symbol names (for an
external reference), Display attribute definitions for editing (for a block that has some) and Lock objects not in working set.
OK writes the settings to the document ([CadDocument.RefEditUniqueNames](xref:OpenCAD2D.CadDocument.RefEditUniqueNames),
RefEditAttributeDefinitions, RefEditLocksObjects) and opens the edit with no question on the command line; Cancel and Esc open
nothing. With no window, or as -REFEDIT, the command line asks as before. The request is
[CadRefEditRequest](xref:OpenCAD2D.CadRefEditRequest).

A prompt for a number refuses what it cannot take in the words AutoCAD 2021's console gives that prompt, probed with text,
2.5, nought, a negative number and one past the most, and asks it again: POLYGON's sides say `Requires an integer between 3
and 1024.` to all of them (the text and 2.5 too, where a prompt with no range of its own says `Requires an integer
value.` when it has no options and `Requires an integer value or option keyword.` when it does);
-ARRAY's rows, columns and items `Requires an integer between 1 and 32767.`; the counts of ARRAYRECT and ARRAYPOLAR, and its
levels, `Requires a positive nonzero integer or option keyword.` for text and 2.5, `Value must be positive and nonzero.` for
nought and below and `Requires an integer between 1 and 32767, or option keyword.` for 32768 and more; DIVIDE's segments `Requires an integer between 2
and 32767, or option keyword.` (without `, or option keyword` once a block is chosen); MEASURE's length `Requires numeric
distance, two points, or option keyword.` and `Value must be positive and nonzero.`; a chamfer distance or length, and a
fillet radius, `Requires numeric distance or two points.` and `Value must be positive.` and are asked again. A line from (0, 0) to (100, 0) divided asks `Enter the number of segments or [Block]:` and
a 1 there is refused the range, then 3 puts two points.

A circle's radius says `Requires numeric radius, point on circumference, or "D".` to text, and its diameter `Requires numeric
distance or second point.`; nought or below at either is `Value must be positive and nonzero.` and the prompt is asked
again, where the command ended with that line. DONUT's inside diameter takes nought (a filled ring) and says `Value must be
positive.` below it, its outside diameter `Value must be positive and nonzero.` at nought and below, each asked again, and
`Requires numeric distance or two points.` to text. UNDO writes `Current settings: Auto = On, Control = All, Combine = No,
Layer = No` (Yes once Combine and Layer were answered Yes; AutoCAD 2021 on the machine measured says No and No, UNDOCTL 5, and 13 inside a group) and asks `Enter the number of operations to undo or [Auto/Control/BEgin/End/Mark/Back] <1>:`, saying
`Requires an integer between 1 and 32767, or option keyword.` to text, 1.5, nought, a negative number and 32768 or more, and
asking again; Mark puts a mark in the history of steps (clearing pending redo), marks stacking (counted by `UNDOMARKS`), and Back takes the steps back down to the latest mark and
uses it up, `Mark encountered`, the next Back going to the mark before it; U and `UNDO <N>` also stop at a mark with `Mark encountered` (consuming one mark without undoing earlier steps, and REDO/MREDO restores marks taken back); a mark set between BEgin and End is gone with End; Back asks `This will undo everything. OK? <Y>` where no
mark is left (`Yes or No, please.` and asked again to anything other than Yes, No or Enter), as it does for a mark whose step an undo has taken back, which is gone. The names of the steps UNDO, U and Back take back stand
on one line, `LINE LINE` for `UNDO 2`, and `Everything has been undone` follows where it ran out of steps; it is said once, and
the next U says `Nothing to undo` until REDO puts a step again, and so does Back (it asks `This will undo everything. OK? <Y>` and says `Nothing to undo`). BEgin makes the
commands that follow, to End, one group: U takes it whole writing `GROUP` followed by its steps newest-first (`GROUP ARC CIRCLE LINE`), while REDO writes them oldest-first (`GROUP LINE CIRCLE ARC`); U inside an open group takes one step of it, and U, `UNDO <N>` and UNDO Back stop at the group's start: they
write `Start of Group encountered.` and `Must enter UNDO END to go back further.`, as AutoCAD 2021 does, so nothing made
before `BEgin` is lost (Ctrl+Z is U and says the same; `UNDO End` lets U go on). Under UNDO Control One, where UNDO offers
no End, a group a routine opened does not stop U. A routine that opens a group and ends,
fails or is cancelled without `End` leaves it open, a save too; the group is not kept in the file. After U took one `LINE`
of a group of one and then stopped, REDO says `REDO must immediately follow the U or UNDO command.`; in the group UNDO Back
goes to a mark set in it, or to its start, and asks nothing, and `UNDOMARKS` does not count the marks set in it. `BEgin` and
`End` with nothing left between them are still a step: U writes `GROUP`, and REDO after that U brings the group back as it
stood at `End`, without the steps U had taken from it. A program over the remote server, the Python package or the MCP server
that undoes is not stopped by an open group, and a group it begins and ends with nothing in it makes no step. A second
BEgin closes the group open and starts a new
one; End with no group open says nothing. Control asks `Enter an UNDO control option [All/None/One/Combine/Layer] <All>:`:
None turns U off (`U command disabled.  Use UNDO command to turn it on`), REDO off (`REDO command disabled. Use UNDO C to
turn it on.`) and MREDO off (`REDO and MREDO commands disabled. Use UNDO C to turn it on.`), and UNDO then asks that option alone, Enter being All; One keeps the last command alone, UNDO asking `Enter an
option [Control] <1>:` (`Requires an integer value 1, or option keyword.` to anything but 1 and Control), U writing
`Everything has been undone` after it and `Nothing to undo` for every U after that (setting One or None throws the list away, so the next U says it at once), and REDO putting a step just undone back (`Everything has been redone`), saying `Nothing to redo` for one undone before One was set, which setting One forgets; the steps
made before None or One was set, and while None was on, cannot be undone once All is back. Neither keeps a copy of the drawing
for each step: a session of 40 edits under None holds one drawing in memory, under One two, under All 41. None and One show `Auto = Off` and All `Auto = On`.
Auto asks `Enter UNDO Auto mode [ON/OFF] <On>:` (the current setting is the default) and is kept and shown; the presenter has
no menu macros that run several commands, which it groups. Combine and Layer ask `Combine zoom and pan operations?
[Yes/No] <Yes>:` and `Combine layer dialog operations? [Yes/No] <Yes>:` (`Yes or No, please.` to anything else); Combine Yes
combines consecutive real-time and command-line `ZOOM`/`PAN` steps into one undo/redo step (printing `ZOOM ZOOM`), Combine No
keeps each as a step of its own, and Layer Yes combines consecutive `LAYER`/`-LAYER` commands into one undo/redo step (printing `-LAYER -LAYER`). REDO restores the entire previous `U`, `UNDO <N>` or `UNDO Back` operation, refuses a second consecutive REDO when more steps remain with `REDO must immediately follow the U or UNDO command.`, says
`Nothing to redo` with none (but `REDO must immediately follow the U or UNDO command.` right after a U or UNDO that took nothing back, such as the U after `Everything has been undone`, as AutoCAD 2021 words it; any completed non-undo/redo command such as `ID`, `DIST` or `LAYERP` clears pending redo, but the implied window of the Command prompt, a selection and no command, does not), and `Everything has been redone` after the last step it brings back. MREDO asks `Enter number of actions or [All/Last]:` (`1`–`32767`, `All`, `Last`, Enter defaulting to `1`), refusing invalid input with `Requires an integer between 1 and 32767, or option keyword.` and reporting `The last UNDO operation has been already redone.` for `Last` once redone; `Ctrl+Y` and the Redo button run `MREDO 1`, matching AutoCAD 2021's `ID_Redo`.

A prompt for one object answered with text says `*Invalid selection*` and then what AutoCAD 2021 lists for that prompt:
`Expects a single object.` for most (DIVIDE, MEASURE, DIMRADIUS, DIMLINEAR's Select object, CENTERMARK), and `Expects a point or`
with its options for BREAK (`Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon`), OFFSET (`Exit`), FILLET and CHAMFER, LENGTHEN
(`Last/Fence/DElta/Percent/Total`), TRIM and EXTEND, PEDIT, SPLINEDIT, HATCHEDIT, TEXTEDIT, LAYOFF, LAYFRZ and LAYULK. The
corner of a window, a crossing or a BOX that is no point, or Enter there, says `Invalid window specification.` and asks the
first corner again (the opposite corner of the implied window asks itself again); a point of a fence or a polygon that is no
point says `Invalid response.`: both said `Point or option keyword required.` before. ARRAYRECT and ARRAYPOLAR ask `Enter the
number of columns or [Expression] <4>:` and `Enter the number of rows or [Expression] <3>:`, and `Select grip to edit array
or [...]<eXit>:` with the default straight after the brackets, as AutoCAD writes it; their `Type = Rectangular  Associative =
Yes` (or `No`) line follows `ARRAYASSOCIATIVITY` (1 at the start, so arrays are associative by default in drawings of R2010
or later, and `ASsociative` updates `ARRAYASSOCIATIVITY` when answered; see below). SCALE asks `Specify scale factor or [Copy/Reference]:` with no
default shown, and Enter takes the factor used last (1 at first).

DIVIDE and MEASURE put points, or a block with Block (refusing empty Enter and layout or anonymous block names such as `*Model_Space`
with `Invalid block name.` and asking again; turned along the curve unless `Align block with object? [Yes/No]
<Y>:` is answered No), at equal lengths along a line, arc, circle, ellipse, polyline or spline, as AutoCAD 2021 does (refusing objects on locked layers with `The object is on a locked layer.` / `*Invalid*` before checking entity type, refusing unsupported objects such as rays, xlines, texts or points with `Cannot divide that object.*Invalid*` / `Cannot measure that object.*Invalid*`, and re-prompting with the required integer/distance refusal message on empty Enter at segment count or length prompts):
DIVIDE asks for 2 to 32767 segments and puts one between each, and on a closed curve (polylines follow their `Closed` flag so an open polyline whose last vertex coincides with its first stays open and gets `N - 1` points, while splines with coincident endpoints stay closed even when parsed without the closed flag) one at its start too, so a circle
of 50 about (400, 0) divided in 4 has points at (450, 0), (400, 50), (350, 0) and (400, -50); MEASURE steps the length
given from the end nearest the pick along the curve's arc length (including the final endpoint when the step divides the curve length evenly), a closed curve from its start, says `Object isn't that long.` for a length past
the curve and `Object is too long.` when the curve would require more than 32 767 segments: a line from (0, 0) to (100, 0) measured by 30 from its far end has points at 70, 40 and 10, and a line of length 20 measured by 5 has 4 points at 5, 10, 15 and 20. Both DIVIDE and MEASURE place the newly created points or block references into the `Previous` selection set (`ssget "_P"`). DIMCENTER draws
the centre mark of DIMCEN on a circle or an arc as lines of the current layer, colour, linetype and lineweight (AutoCAD
2021 gave its lines those of the drawing, and none of DIMCLRD, DIMLTYPE or DIMLWD): a cross DIMCEN long each way, and below
nought centre lines from twice DIMCEN out to DIMCEN past the rim, only where the radius is over twice DIMCEN (a circle of
5.01 under -2.5 has them, one of 5 the cross alone; a radius dimension follows the same rule).
CENTERMARK asks `Select circle or arc to add center mark:` until Enter and draws the centre mark of each as AutoCAD 2021
does: an INSERT of an anonymous block (`*U`) at the centre, its cross CENTERCROSSSIZE long (0.1x, a tenth of the diameter:
4 on a circle of radius 20) in ByBlock colour and Continuous, and four lines in the linetype of CENTERLTYPE (Center2) from
CENTERCROSSGAP past the cross (0.05x, 2 more) to CENTEREXE (0.12) past the rim, so that a circle of radius 20 has lines
from 4 to 20.12 either way; a number alone (`6`) is that many drawing units. CENTERMARKEXE 0 hides those four lines (group
60), CENTERLTSCALE scales them, CENTERLAYER (`.`, the current layer, or a layer's name, made where the drawing has none)
sets their layer, and the INSERT takes the current colour and lineweight. Each is associative as AutoCAD writes it (an
`ACDBASSOCACTION` with its `AcDbCenterMarkActionBody`, a dependency on the INSERT and one on the circle, the action
listed in the network of the space): moving the circle moves the mark, scaling it draws the mark again for the new radius
with the sizes it was made with; a mark moved on its own is no longer tied (its action is taken out), and erasing it takes
the action and the networks out. A circle erased leaves its mark. What is no circle or arc says `Object selected is not a
circle or arc.`. CENTERLINE asks `Select first line:` and `Select second line:` (a line or a straight segment of a
polyline, using world coordinates on mirrored entities too; `Object selected is not a line.`, and `Invalid. Select another line.` for the same line twice) and draws the
centre line between them, an INSERT of an anonymous block holding one line in the linetype of CENTERLTYPE: along the
bisector of their directions, from where it meets the line through their two start points to where it meets the one
through their two end points, CENTEREXE longer at each end, so that lines of 100 and 120 starting 30 apart give a line of
110; where the two cross within that, it stops at the crossing. It follows its lines as a mark follows its circle. The
variables are kept in the drawing, as the library's `CenterExe`, `CenterMarkExe`, `CenterLtype`, `CenterLtScale`,
`CenterCrossSize`, `CenterCrossGap` and `CenterLayer`; a drawing of R2007 or older gets the picture without the action.
A drawing of R2010 holds the edges of these actions, and of associative arrays, in a form of its own, the only one AutoCAD
2021 reads there; a drawing of R2010 that was saved with the form of R2013 in it (which AutoCAD discards: `Premature end
of object`) is put right when it is opened. COLOR shows the window's
Select Color dialog for the colour of new objects, and -COLOR asks `Enter default object color [Truecolor/COlorbook]
<1 (red)>:`; -LWEIGHT asks `Enter default lineweight for new objects or [?]:` and rounds a width to the
nearest of AutoCAD's, `0.33` to 0.35 mm with a word saying so. LWEIGHT (`LW`, `LINEWEIGHT`) shows the window's Lineweight
Settings dialog, as AutoCAD 2021's: the Lineweights list (ByLayer, ByBlock, Default and the 24 widths, each with its
sample), whose line picked is the lineweight of new objects (CELWEIGHT, one undo step named LWEIGHT where it changed); Units
for Listing in millimetres (`0.25 mm`) or inches (`0.010"`), Display Lineweight (LWDISPLAY), Default (the width a lineweight
of Default is drawn with, AutoCAD's LWDEFAULT, 0.25 mm until set) and Adjust Display Scale (lines drawn from half to twice
their width on screen, a 0.50 mm line about 2 pixels at the middle); Units for Listing, Default and Adjust Display Scale are kept in the global settings
(`GlobalSettings.LineweightsInInches`, `DefaultLineweight`, `LineweightDisplayScale`) while Display Lineweight (`LWDISPLAY`) is kept in the drawing, and every drawing open is drawn again
with them. LWUNITS (0 inches, 1 millimetres) and LWDEFAULT (a width in hundredths of a millimetre, one of AutoCAD's 24;
`33` says `Cannot set LWDEFAULT to that value.`, as AutoCAD 2021 says it) are the dialog's two boxes as system variables: typed, they last for the drawing's
session (LWDEFAULT 35 draws a Default line 0.35 mm at once) and the dialog starts from them. With no window LWEIGHT asks
-LWEIGHT's question. REDRAW and REDRAWALL have nothing left to draw, and
REGENALL regenerates as REGEN does. ISOLATEOBJECTS hides every other object of the space, HIDEOBJECTS those selected,
as AutoCAD 2021 hides them (their Visible off). With OBJECTISOLATIONMODE 0, the default, they are hidden for the session
only: a save writes them shown. With 1 they are saved hidden, each with the extended data AEC_ISOLATEDOBJECTS_XDATA
(1070 of 100 and 1). Either way the drawing lists them in the record of `AEC_ISOLATED_OBJECTS`, and UNISOLATEOBJECTS shows
them again from that list (of a drawing reopened too), saying `1 object(s) unisolated.` or `No objects to unisolate.`,
empties the list and writes the record `ACAD_OBJECTISOLATION` (0 after an isolation, 1 after a hiding). Each is one undo
step.
CHANGE (`-CH`) asks `Select objects:` (dropping non-planar 3D splines with `N was/were not parallel to the UCS.`) and then
`Specify change point or [Properties]:`, as AutoCAD 2021 does. A point moves
the end of each line nearest it (moving the end point when both ends are equidistant, and giving the moved end the Z of the
typed point when ORTHOMODE is off), so a line from (0, 0) to (100, 0) given (110, 5) ends at (110, 5), and with ORTHOMODE on
keeps the line horizontal or vertical in the current UCS (the other end fixed, along its x where the point is further along x than y,
else along y: with the UCS turned 30 degrees, LINE (0, 0) to (10, 0) given the point (9, -4) of the UCS ends at (9, 0) of the UCS,
(7.794, 4.5) in the world, as AutoCAD 2021 gives it; with SNAPANG 20 the axes are turned by it, and the same line given (9, -4)
ends at (6.6616, 2.4246)). With an isometric snap (SNAPSTYL 1) the line is held along an axis of the isoplane (SNAPISOPAIR: Left
90 and 150 degrees, Top 30 and 150, Right 30 and 90, turned by SNAPANG), as AutoCAD 2021 holds it: the way to the point is split
along the two axes of the plane, the axis whose part weighs more is held (an upright axis counting 1 and a slanted one the cosine
of 30 degrees) and the point goes where the line along the other axis through it meets that axis, so the line (0, 0) to (10, 0)
given (9, -4) ends at (9, -5.1962) on the Left plane, (7.9641, -4.5981) on the Top and (0, -9.1962) on the Right; a lone circle takes the distance from its centre as its
radius, a circle from (200, 0) of 10 given (215, 0) becomes 15.
Among several objects the point is for the lines only, and each circle, text and block says `Change point ignored` and asks
its own questions. Enter asks them too: `Specify new circle radius <no change>:`, and for a text `Specify new text
insertion point <no change>:`, `Enter new text style <Standard>:`, `Specify new height <5.0000>:`, `Specify new rotation
angle <0>:` and `Enter new text <NOTE>:` (a lone text given a point takes it as the insertion point and skips the first; a
fixed-height style skips the height prompt and sets the style's height, and a new style gives a text all of it, as the Style row of Properties does, except that CHANGE leaves a text plain or annotative as it was: a plain text given an annotative style of height 3 is 3 high and plain, and an annotative text stays annotative whatever the style; its height is asked as the model has it at the current scale (a text 2.5 high on paper offers 5.0000 at 1:2, and 8 typed is 4 on paper), a new style of a fixed height 3 makes it 3 on the model, and a style it already has leaves its height; Aligned text skips both height and rotation; Fit text
skips rotation; giving an Aligned or Fit text a new point moves the nearer of its two baseline points—group 11 when closer
to the second point, group 10 otherwise—and refits height or width), for a block `Specify new block insertion point <no change>:` and `Specify new block rotation angle <0>:`,
and for an attribute definition the tag, the prompt and the default value after the rotation (a Constant attribute definition
skips `Enter new prompt` and asks `New value <...>:`). A height of 0 says `Value must be
positive and nonzero.` and asks again; a style the drawing lacks says `Style "NoSuch" not defined - use STYLE command.` and
goes on. An arc, a polyline or a point has no change point: `No changeable object selected`. Properties asks `Enter property
to change [Color/Elev/LAyer/LType/ltScale/LWeight/Thickness/TRansparency/Material/Annotative]:` until Enter: Color (`New
color [Truecolor/COlorbook] <BYLAYER>:`, with `Invalid color number.` for 0 or 256 or past 255 and `A color number or standard
color name is required.` for non-colour text), Elev (moves planar lines, circles, arcs, texts, mtexts, ellipses, points,
polylines, hatches, solids, flat 3d faces, rays, xlines, splines, leaders, dimensions and block references to the new Z while leaving block
attributes at their original Z; removes associativity from associative hatches with `Hatch boundary associativity removed.`;
refuses objects with differing Z coordinates with `Cannot change elevation of objects with differing Z coordinates.`; and
refuses unsupported kinds such as TOLERANCE and MLINE with `Cannot change elevation of <KIND>.`), LAyer and LType (a name the drawing lacks
is refused, `Cannot find layer "X".` asking again, `Linetype "X" not found.  Use LINETYPE command to load it.` going back to
the property), ltScale (nought is `Value must be nonzero.`, a negative one is taken as its size), LWeight (`0.33` rounds to
0.35 mm with a word), Thickness (prints one `Cannot change thickness for <KIND>.` line per unsupported kind using AutoCAD's
names such as `BLOCKs` and `MULTILEADER`), TRansparency (0 to 90 or ByLayer or ByBlock, `Requires an integer between 0 and 90.`)
and Material (`Enter new material name <ByLayer>:`, writing group 347 and creating `ACAD_MATERIAL` when absent, clearing
group 347 on `ByLayer`, and refusing unknown names with `Cannot find material "NAME".` and asking again).
Each prompt offers the value shared by the selected objects (or `<varies>`), and Enter leaves objects unchanged. Annotative
asks `Make Annotative? [Yes/No] <No>:` (or `<Yes>` when any selected object is already annotative) and sets or clears
annotative state (scale contexts, `AcadAnnotative` flag `1` or `0`, `DSTYLE` `DIMSCALE` `1.0` when turning a dimension
off, and `EnableAnnotationScale` on multileaders) on TEXT, MTEXT, ATTDEF, HATCH, DIMENSION and MLEADER without showing
AutoCAD's modal warning box on `No`. `LEADER` and `TOLERANCE` print `Annotative LEADER/TOLERANCE are not supported yet.`
without changing (their Properties `Annotative` row stays read-only), while other non-annotative kinds (such as LINE and
INSERT) are skipped silently as AutoCAD 2021 does. One undo step.

**CHPROP, REVERSE, SETBYLAYER, CHSPACE, BURST, TXTEXP and XLINE Offset.** CHPROP asks `Select objects:` and then `Enter
property to change [Color/LAyer/LType/ltScale/LWeight/Thickness/TRansparency/Material/Annotative]:` until Enter, as
AutoCAD 2021 does: the questions of CHANGE's Properties option less Elev, asked and applied by the same code, so a line
given colour 1 by one is the line the other gives. In a drawing of named plot styles (`$PSTYLEMODE` 0) both offer
`PLotstyle` before Annotative, `Enter Plot Style or [?] <ByLayer>:` (offering `<ByBlock>`, the shared style name or
`<varies>`): `?` prints `Plot Styles:`, `-----------------` and one style per line starting with `ByLayer` and `ByBlock`;
`ByBlock` writes DXF group `380 = 1` without `390`, `ByLayer` clears both, a named entry writes its group `390` handle
without `380` (matching AutoCAD 2021), and an unknown name prints `Unknown plot style.` and asks again. `ByBlock` plot
styles are kept in DXF and not yet in DWG.

REVERSE asks `Select line, polyline, spline or helix to reverse direction:` and `Select objects:`, passes over what is not
one of the four kinds without a word, and ends with `Object direction has been reversed.` once. A line runs from its end
to its start; a polyline has its vertices in the other order, each bulge turned over and each segment's widths swapped, a
closed one too: the square (0, 0), (10, 0), (10, 10) becomes (10, 10), (10, 0), (0, 0), as AutoCAD 2021's REVERSE and PEDIT
Reverse made it (PEDIT Reverse of a closed polyline kept its first vertex before, as the library's `ReverseCurve` does; it
does not now); a 3D polyline and a spline are turned the same way, and a linetype drawn along the object starts from its
other end. A helix is not read by the presenter, so one is passed over. One undo step.

SETBYLAYER asks as AutoCAD 2021 does, in the words of its own string table. It writes `Current active settings: Color
Linetype Lineweight Transparency Material` (PlotStyle too in a drawing of named plot styles), asks `Select objects or
[Settings]:`, then `Change ByBlock to ByLayer? [Yes/No] <Yes>:` and `Include blocks? [Yes/No] <Yes>:`, and ends with `1
object modified, 2 objects did not need to be changed.` (or `All object properties already set to ByLayer; no objects
modified.`, or `No properties selected to change.`). Each object has the properties that are on set to ByLayer; one that
is ByBlock is left alone where ByBlock is not to be changed. With blocks included, the objects of the block definition of
each reference selected, those of the blocks nested in it and the reference's attributes are changed too, so every other
reference of the block shows them changed. Settings is the typed form of AutoCAD's dialog: `Enter a property to toggle
[Color/LType/LWeight/Transparency/Material/PStyle] <done>:` switches one property on or off, again and again until Enter
(PStyle says `Plot style cannot be changed when PSTYLEMODE is 1.` in a drawing of colour-dependent plot styles, whose
objects have none). The variable SETBYLAYERMODE holds it: 1 colour, 2 linetype, 4 lineweight, 8 material, 16 plot style,
32 transparency, 64 change ByBlock, 128 include blocks, 255 at first; the answers to the two last questions are kept in it
as the dialog's boxes are. A material or a plot style is a handle of the drawing, taken out of the object. One undo step.

CHSPACE moves objects between the paper and the model space a viewport shows, scaled to look the same, as AutoCAD 2021's
does. On the Model tab it says `** Command not allowed in Model Tab **`; on a layout with no viewport to work through,
`There are no active Model space viewports`. Through a viewport (MSPACE) it asks `Select objects:` for objects of model
space, then (when the layout has two or more active viewports; skipped when only one exists) `Set the SOURCE viewport active and press ENTER to continue.:`; on the paper it asks for objects of the paper
(`Ignoring 3 selected viewport(s)` for the viewports among them) and (with two or more viewports) `Set the TARGET viewport active and press ENTER to
continue.:`. Enter takes the viewport worked through, the one last worked through, or the first of the layout; a point
picked inside another viewport takes that one. Objects are moved in place keeping their original handles. With a viewport 200 by 100 showing model space at 1:10 about (1 000, 500),
the paper circle of radius 10 about the middle of the frame becomes the model circle of radius 100 about (1 000, 500),
`1 object(s) changed from PAPER space to MODEL space.` and `Objects were scaled by a factor of 10 to maintain visual
appearance.`; the other way a model line from (100, 100) to (600, 300) is the paper line from (20, 20) to (70, 40). A
twisted viewport turns the objects with its view. The command ends where the objects went: on the paper after a move to
the paper, in the viewport after a move into model space, all in one undo step that also restores MSPACE/PSPACE on UNDO.
Associative arrays are scaled as SCALE scales them, their spacings and radius changed and their INSERT left at scale 1
(rows 10 apart moved to paper through a viewport of 1:2 are 5 apart). A dimension moved together with what it measures stays
tied to it; moved without it, or left behind, it is untied and CHSPACE writes `Dimension disassociated.`

BURST (Express Tools) asks `Select objects:` for block references and explodes each as EXPLODE does (associative arrays
into their item source objects, the block's constraints brought into the drawing), but its attributes come out as TEXTs of the values they show (an attribute of several
lines as an MTEXT), placed, styled and on the layer they were, an invisible one too (with single-line attribute TEXTs
getting `ByLayer` transparency and lineweight, as `burst.lsp` omits groups 440 and 370), and a constant attribute of the
block's definition becomes a TEXT of its value where a variable one is left out. What comes out on layer 0 goes to the
layer of the reference, and what is ByBlock takes the reference's colour and linetype (leaving ByBlock lineweight and
transparency unchanged, matching `burst.lsp`). External references (`1 was an
external reference.`), MINSERTs (`1 was minserted.`), non-uniformly or negatively scaled references under `EXPLMODE = 0`
(`1 was not uniformly and positively scaled.`) and blocks that may not be exploded (`1 could not be exploded.`) are passed
over without erasing them. One undo step.

TXTEXP (Express Tools) writes `Select text to be EXPLODED: `, asks `Select objects:` for TEXT and MTEXT (not the text of a
leader), replaces each with the lines of its letters and says `2 text object(s) have been exploded to lines.` and `The line
objects have been placed on layer 0.` AutoCAD sends the text through a metafile and takes it back in; the presenter makes
the letters as it draws them: a letter of an SHX font is an open polyline for each stroke, a letter of a TrueType font a
closed polyline for each outline of it (an O is its ring and its hole, an I the four corners of its stem), the curves cut
into six pieces each, read from the font's file (the `glyf` outlines of a .ttf, composite letters included; an OpenType
file of CFF outlines is not read), together with open polylines for TrueType underline (`%%U`, `\L`), overline (`%%O`, `\O`)
and strikethrough (`%%K`, `\K`) marks. An MTEXT is broken into the TEXTs EXPLODE makes of it first. The polylines are on layer
0, ByLayer, in the space of the text. Text whose font file is not found or not read is left as it is, `1 text object(s)
could not be exploded: their font has no outlines to read here.` One undo step.

XLINE has an Offset option, `Specify offset distance or [Through] <Through>:`, as AutoCAD 2021 asks it: a distance (typed
or by two points) or Through, then `Select a line object:` (a line, a ray, an xline, or the straight segment of a polyline
nearest the pick; any other object, an arc segment too, says `No usable object selected`) and `Specify side to offset:`
(or `Specify through point:`), an xline made at each, until Enter. A line from (0, 0) to (10, 5) offset 5 to its left gives
the xline based at (-2.236, 4.472) along (0.894, 0.447), as AutoCAD lists it; a point on the line makes none. The distance
(or Through) is the default of the next run. Ang has its Reference option, `Enter angle of xline (0) or [Reference]:`,
`Select a line object:` and `Enter angle of xline <0>:`: the angle is counted from the object's own, so 45 from a segment
running up is 135 degrees.
-RENAME asks `Enter object type to rename [Block/dEtailviewstyle/Dimstyle/LAyer/LType/Material/multileadeRstyle/seCtionviewstyle/Style/Tablestyle/Ucs/VIew/VPort]:`,
then `Enter old block name:` and `Enter new block name:` (`detail view style`, `dimension style`, `layer`, `linetype`, `material`, `multileader style`, `section view style`, `text style`, `table style`, `ucs`, `view` or `viewport configuration` in the
others' places). For table kinds an old name that is empty, has a wildcard or a character no name has says `Invalid block name.` and asks again,
as does one nothing has (`Cannot find block "Nope".`, with `UCS` in capitals for a UCS); a new name that is empty or has such a character is said and asked again too. For dictionary kinds (`Tablestyle`, `multileadeRstyle`, `Material`, `dEtailviewstyle`, `seCtionviewstyle`), entries are looked up and renamed in their drawing dictionary (`ACAD_TABLESTYLE`, `ACAD_MLEADERSTYLE`, `ACAD_MATERIAL`, `ACAD_DETAILVIEWSTYLE` and `ACAD_SECTIONVIEWSTYLE`; for detail and section view styles the group `3` description is preserved, the `AcDbModelDocViewStyle` group `300` name is updated, and `CVIEWDETAILSTYLE`/`CVIEWSECTIONSTYLE` follows a renamed current user style); empty Enter at either name prompt exits cleanly, protected names (`Standard` for table and multileader styles; `Global`, `ByLayer` and `ByBlock` for materials; `Imperial24` and `Metric50` when present for detail and section view styles) write `Cannot rename ... "...".` and ask again, missing names write `Cannot find ... "..."` without a trailing period, and invalid new names write `Cannot rename ... "..." to "...".` and ask again. A new name another
object has says `A block named "Crate" already exists.` and ends the command (followed by `*Invalid*` for symbol-table kinds as measured in AutoCAD 2021 and for `Tablestyle`/`multileadeRstyle` — unmeasured — and without `*Invalid*` for materials and detail/section view styles); the same name, or the old
one in other letters, is the rename itself. Renaming an external reference block prints `Caution! "<name>" is an externally referenced block.` / `Renaming it will also rename its dependent symbols.` and renames every dependent `Xref|*` layer, linetype, text style, dimension style and block alongside the block itself. Every reference follows the new name: the
INSERTs of a block, the entities, layers, multiline styles and the current linetype of a linetype, the texts, attributes and
tables of a text style, the dimensions of a dimension style, and the current multileader or table style. Layer 0 and Continuous
say `Cannot rename layer "0".` and `*Invalid*` and end the command; ByLayer and ByBlock are no linetype names. The Standard
text style and the Standard dimension style are renamed as any other (a dimension style's child styles keep their names, and
a new name may hold `$`), and so is Defpoints, as AutoCAD 2021's -RENAME
renames them. One undo step (a UCS rename is made on the UCS manager and is a step named UCS, as the UCS command's are). A viewport
configuration is renamed on the tiled viewports `CadDocument.TiledViewports` holds, so -VPORTS ? and the Viewports dialog show the new
name at once and the saved DXF carries the configuration under it, however the rename was made.
RENAME (`REN`) shows the window's Rename dialog, laid out as AutoCAD 2021's: the Named Objects list (Blocks, Dimension styles,
Layers, Linetypes, Multileader styles, Table styles, Text styles, UCSs, Viewports, Views), the Items of the kind picked
(those that can be renamed, sorted by their letters: no layer 0 or Xref layers, no Standard table or multileader style, no ByLayer, ByBlock or Continuous; Standard text and dimension styles are listed and can be renamed), Old
Name, and Rename To with the name typed. Rename To renames the item in the list at once and refuses an empty name, one with
any of `< > / \ " : ; ? * | , = `` ` in it, reserved linetype names (`ByLayer`, `ByBlock`), or an existing or protected name (`"0"`, `"Continuous"`, `"Standard"` for table/multileader styles, or another item's name: `"DOORS" already exists.`). Old Name may be typed with
the wildcards * and ?, as AutoCAD's Rename takes them: every item it matches is renamed, the letters each wildcard matched
put in the place of the new name's wildcards in turn, so that Old Name `S-*` and Rename To `A-*` rename S-BEAM and S-COLUMN to
A-BEAM and A-COLUMN, `*A*` to `*B*` renames WALLS to WBLLS, and chained wildcard renames such as `A*` to `AA*` on `A` and `AA` are ordered safely (`AA` -> `AAA` before `A` -> `AA`); none is renamed where one new name would be refused, and a
pattern that matches nothing says `No item matches X-*.`. OK hands the renames to
RENAME, which makes them in order as -RENAME would, all in one undo step, and writes any refusal on the command line; Cancel
renames nothing. With no window RENAME asks -RENAME's questions. The request is a public
[`CadRenameRequest`](xref:OpenCAD2D.CadRenameRequest) of [`CadRename`](xref:OpenCAD2D.CadRename)s.
The helpers behind it are public: `CadBlocks.Rename`, `CadLinetypes.Rename`, `CadMLeaderStyleEditor.Rename` and
`CadTableStyleEditor.Rename` join `CadLayerEditor.Rename`, `CadDimStyleEditor.Rename` and `CadTextStyleEditor.Rename`.
PROPERTIES and OPTIONS ask the window for their panel or dialog (`UiRequested`), and say "is shown by the window"
where none is listening; LAYER asks the window for its palette and falls back to `-LAYER`'s command-line prompts when none is listening. QSAVE (of a drawing with no file) asks the window for its file dialog when `FILEDIA` is 1, writes `The drawing has no file yet: save it with Save As.` where no window is listening, and asks the file on the command line when `FILEDIA` is 0; SAVEAS and DXFOUT ask the window for its file dialog and with none listening or `FILEDIA` 0 ask the file on the command line as AutoCAD does (see the application guide). The window adds CLOSE, CLOSEALL, QUIT, NEW, QNEW, OPEN, SAVEALL, DRAWINGRECOVERY, QVDRAWING, QVDRAWINGCLOSE, QVLAYOUT, QVLAYOUTCLOSE, FILETAB, FILETABCLOSE, PROPERTIESCLOSE, RIBBON, RIBBONCLOSE, COMMANDLINE, COMMANDLINEHIDE, HIDEPALETTES, SHOWPALETTES, CLEANSCREENON, CLEANSCREENOFF, INPUTSEARCHOPTIONS, -INPUTSEARCHOPTIONS, -OSNAP, GRID, SNAP, ORTHO, POLAR, DYN, OSNAP, ISOPLANE, DSETTINGS, CUI, ALIASEDIT, APPLOAD, LISPLOAD, SHAREDOWNLOAD, MCPCONFIG, PLUGINLOAD, PLUGINUNLOAD, PLUGINRELOAD, PYLOAD, PYRUN, and the plugin and Python tool commands. The inquiry commands print in AutoCAD's words: DIST from (0, 0) to (100, 100) says `Distance = 141.4214,  Angle in XY Plane = 45,  Angle from XY Plane = 0`, and from (0, 0, 0) to (300, 400, 1200) it measures in space, `Distance = 1300.0000,  Angle in XY Plane = 53,  Angle from XY Plane = 67` with a `Delta Z` of 1200 and the DISTANCE variable 1300; AREA by points or by an object (including regions and hatches, whose perimeter follows their island style) says `Area = 5000.0000, Perimeter = 300.0000`. Each command is a
[`CadCommand`](xref:OpenCAD2D.CadCommand): a name and an iterator that yields each
[`CadPrompt`](xref:OpenCAD2D.CadPrompt) and reads the answer from [`CadCommandContext`](xref:OpenCAD2D.CadCommandContext)`.Input`, so it reads top
to bottom as its prompts do, and a [command plugin](plugins.md) is written the same way.

### RECTANG, WIPEOUT and OOPS

These were checked against AutoCAD 2021's console, driven through its standard input (probe draw1, 16 November).

RECTANG asks `Specify first corner point or [Chamfer/Elevation/Fillet/Thickness/Width]:` and, after the first corner,
`Specify other corner point or [Area/Dimensions/Rotation]:`. The modes are the session's: they stay for the next RECTANG,
are listed when it starts where one is not nought (`Current rectangle modes:  Chamfer=1.0000 x 2.0000  Elevation=5.0000
Thickness=4.0000  Width=0.5000`, in alphabetical order, Rotation among them as `Rotation=30`), and the prompts offer them
(`Specify first chamfer distance for rectangles <0.0000>:`). A chamfer and a fillet shut each other out: setting one clears
the other, and the first distance of a chamfer offers the radius of the fillet in force, as the radius offers the first
distance of the chamfer. A chamfer of 1 and 2 on the rectangle from (10, 10) to (40, 30) is the eight vertices
(10, 11), (12, 10), (39, 10), (40, 12), (40, 29), (38, 30), (11, 30) and (10, 28): at each corner the first distance back
along the side that comes to it, the second forward along the side that leaves it. A fillet of 2 is the same points with
the arcs between them, a bulge of the tangent of an eighth of a turn, turned the other way where the rectangle winds
clockwise. Where the sides are too short (the two distances over the shorter side, twice the radius over it) the rectangle
is the plain one of eight vertices, two at each corner, as AutoCAD draws it. Corners that coincide or lie in a line are
drawn all the same, as AutoCAD 2021 draws them (probe ac3): `RECTANG 0,0 0,10` is the closed polyline of the vertices
(0, 0), (0, 0), (0, 10) and (0, 10), and with a fillet of 2 and both corners at one point, eight vertices at that point. A
width is the width of every vertex, an
elevation the LWPOLYLINE's elevation and a thickness its thickness; none of them is a setting of the drawing, so ELEVATION,
THICKNESS and the like are left alone.

Area asks `Enter area of rectangle in current units <100.0000>:` (a value that is not above nought says `Value must be
positive and nonzero.` and asks again), `Calculate rectangle dimensions based on [Length/Width] <Length>:` and the side,
and draws at once: the other side is the area over it, with the corners' share added back, 2 times the two distances of a
chamfer or the square on the radius less its quarter circle, four times, for a fillet (an area of 200 on a length of 20
gives a width of 10.6 with a chamfer of 2 and 3). The rectangle grows to the side of the first corner the cursor is on,
up and to the right where there is no cursor. Dimensions asks `Specify length for rectangles <10.0000>:` and `Specify width
for rectangles <10.0000>:` and then the other corner again, which gives the side the rectangle goes to and nothing else;
the length and width of either are the next ones offered. Rotation asks `Specify rotation angle or [Pick points] <0>:`,
Pick points by two points and their direction (counted from the UCS), and keeps the angle as a mode; a Rotation asked
after Dimensions gives the dimensions up, as AutoCAD does.

WIPEOUT asks `Specify first point or [Frames/Polyline] <Polyline>:`. Points are asked as `Specify next point:`, then
`Specify next point or [Undo]:` and from the fourth `Specify next point or [Close/Undo]:`; Close or Enter makes the wipeout
(Enter before the third point or on collinear points ends silently without creating a wipeout). Polyline asks `Select a closed polyline:` (a pick that is no polyline is asked
again) and takes a lightweight or an old-style 2D polyline of straight segments, as AutoCAD 2021 does; it refuses a polyline not
closed or of arcs with `The polyline must be closed and made up of only line segments.` and a 3D polyline, a polyface mesh or a polygon mesh with `Invalid polyline
type selected.`, each ending the command, and asks `Erase polyline? [Yes/No] <No>:`; the wipeout lies at the polyline's elevation
(an elevation of 10 gives a wipeout at Z 10), and Yes erases the polyline in the same undo step, except a polyline on a locked layer:
`Unable to erase polyline.` and the wipeout is made, as AutoCAD 2021 does (checked in its console). Frames asks `Enter mode [ON/OFF/Display but not
plot] <ON>:` and sets WIPEOUTFRAME 1, 0 or 2, which is the variable of the same name, one undo step (refusing R12
drawings that have no named object dictionary). The wipeout is
written as AutoCAD's command writes it: the frame the square on the box of the points at their lowest corner (the rectangle
from (10, 10) to (50, 40) has the frame of side 40 at (10, 10), where `DxfWipeout.SetFrom` lays it on the origin too), the
points in it from -0.5 to 0.5 as written, the first again at the end, and the variables of wipeouts made with the first
one (`DxfWipeoutVariables`, group 70 of 1). The frames of the wipeouts are drawn in the entity's colour over their mask while
WIPEOUTFRAME is 1 or 2 and left out at 0; "Display but not plot" (2) shows the frame on screen and omits it from plots.
WIPEOUTFRAME is read from `AcDbVariableDictionary` first (falling back to `ACAD_WIPEOUT_VARS` when absent), and writing keeps
both `AcDbVariableDictionary` and `ACAD_WIPEOUT_VARS` in step (matching AutoCAD 2021, restored across UNDO and REDO).

A wipeout is selected by its outline, as AutoCAD 2021 selects it at every value of WIPEOUTFRAME, 0 too: a click inside one
100 by 100 takes nothing of it (and takes the line it hides), a click within the pick box of its edge takes it, and so
do a window round it and a crossing box, lasso or fence that meets its edge; a crossing box wholly inside it takes nothing.

OOPS brings back the objects the last ERASE, BLOCK or WBLOCK took out, with no question and no message, in the space they
were erased from, one undo step. Only the last set comes back: a second OOPS does nothing, and neither does one after an
erase that UNDO took back. They come back as the same objects with their own handles, as AutoCAD brings them (a LINE 155 in a group of two, erased and
brought back, is the LINE 155 in that group of two, also after BLOCK): the groups that listed them list them again, and so do
an extension dictionary they had and what was tied to them, a dimension snapped to a line following it again after a MOVE and a
hatch whose boundary was erased associative again. Only where the drawing was read again since the erase (UNDO of a command
made after it did), or when any entity of the set cannot be brought back in place (a viewport of a layout, a layer, block or style it names that is gone), is the whole set put back as copies under new handles, with no tie to an object that stayed. An ERASE copies nothing for this (the erase of 1 000 objects of a plan of 309 000 takes 0.7 s): only where the drawing was read again, or an object cannot be put back in place (a viewport of a layout, a layer, block or style that is gone), does OOPS read the plan as it stood before the erase and copy the objects out of it then, 4.6 s on that plan. Inside a group of undo steps that has already written (a run of a program over Remote or the MCP server) the objects are copied into a small drawing at the erase, as the plan is no longer the one the undo list holds. OOPS in a space that is gone (a Block
Editor session that ended) does nothing, and so does one after a `-PURGE`, as in AutoCAD; a layout renamed since still gets the objects. The polyline WIPEOUT erases is not among them, as in AutoCAD.

### Prompts and messages checked against the console, round three

These were measured in AutoCAD 2021's console, driven through its standard input (probe ac3, 20 December).

-HATCH Properties with `?` asks `Enter pattern(s) to list <*>:` and lists the patterns that match, one to a line, the
name padded to 16 characters and then a dash and the description (`ANSI31          -  ANSI Iron, Brick, Stone
masonry`, `SOLID` first), and goes back to the main prompt with `Current hatch pattern:` written again; the answer is a
list of names with wildcards, `ANSI3*,BRICK`, in any case. The long prompts of TRIM and EXTEND are broken before their
options, with the space the line was wrapped at starting the next one (`Select object to trim or shift-select to extend
or` and ` [cuTting edges/Crossing/mOde/Project/eRase]:`), those of PEDIT Edit vertex and SPLINEDIT Fit data before the
bracket without it (`Enter a fit data option` and `[Add/Close/...] <eXit>:`); `PromptText` joins the two lines with a line
feed. SPLINEDIT says `Object selected is not a spline.` for a pick that is none and asks again; QDIM says `No objects
found to dimension.` for Enter, and for Esc after `*Cancel*`. A number typed at MEASURE's or DIVIDE's `Select object to
measure:` is `*Invalid*` and ends the command (other text is `*Invalid selection*` and asked again). FILLET Polyline
writes `1 was parallel` for a corner where an arc runs on into a line tangent, as it does for two lines in a row; a line
running into an arc tangent is not counted. LIST writes the Delta line with its values padded as AutoCAD does
(`Delta X =  30.0000, Delta Y =   40.0000, Delta Z =   0.0000`: widths 9, 10 and 9 after the equal sign). In AREA Add and
Subtract with Object, Enter after an object writes its Area line and the Total area again; with nothing picked it writes
nothing. MIRROR with the two points of its line at one place goes on to `Erase source objects?` and copies the objects in
place (the same objects again where Yes erases the source). XLINE Offset's `Select a line object:` refuses `L` with
`Expects a point or Group`. -INSERT of a name that is no block and no file says `"NOPE.dwg": Can't find file in search
path:`, the folders searched (the drawing's, then the support folders) and `*Invalid*`. PEDIT asks `Select polyline or
[Multiple]:` again with no word for a pick on nothing. The MTEXT of LEADER and QLEADER flows left to right (group 72 of
1).

### COPY's options, SELECTSIMILAR, ADDSELECTED and the text window

COPY asks as AutoCAD 2021 does: `Current settings:  Copy mode = Multiple`, then `Specify base point or [Displacement/mOde]
<Displacement>:`, then `Specify second point or [Array] <use first point as displacement>:`, and in Multiple mode, after
each copy, `Specify second point or [Array/Exit/Undo] <Exit>:`. `mOde` (`O` or `MO`) asks `Enter a copy mode option
[Single/Multiple]` and sets COPYMODE, 0 for Multiple, the default, and 1 for Single, where COPY makes one copy and ends; in
Single mode the base point prompt also offers `Multiple`, which makes this run a multiple one and leaves COPYMODE as it
was. COPYMODE is kept by the session, as ATTREQ is. `Array` asks `Enter number of items to array:` (2 to 32767, the
original counted; one outside is `Requires an integer between 2 and 32767.` and asked again; asked a second time in the
same run it offers the number last given), then `Specify second point or [Fit]:`: a plain point is the step from one copy to
the next, so 4 items with the point 30 along make copies at 30, 60 and 90; with `Fit` the point is the place of the last
copy and the others are spaced evenly between it and the base point (3 items to 7,10 from the origin put copies at 3.5,5
and 7,10), and `Array` goes back to the step. Enter at the number, with no default, or at the point, makes no copy and
goes back to COPY's prompt. The whole array is one entry for Undo. A circle 10 in radius about (200, 0) copied with
`Array`, 4 and the point (230, 0) has centres 200, 230, 260 and 290. A keyword that has lower-case letters before its
capitals, as `mOde` and `eXit`, is taken by those letters and the capitals together at every prompt: `MO`, `MOD`, `EX`.

SELECTSIMILAR (no alias) asks `Select objects or [SEttings]:` until Enter, or takes the objects selected before it, selects every object of the space shown that is like one of them (and updates the Previous selection set `_P`), by the properties
SELECTSIMILARMODE names. Its bits are 1 Color, 2 Layer, 4 Linetype, 8 Linetype scale, 16 Lineweight, 32 Plot style, 64
Object style (the text, dimension, multileader, table or multiline style) and 128 Name (the block of an insert, the pattern of a
hatch); the default is 130, Layer and Name, and 0 matches the kind alone. A colour is compared as the object holds it, so
an object BYLAYER is not like one of the layer's own colour, as in AutoCAD. Objects on a layer that is off or frozen, or
hidden, are left out. In a drawing of lines A1 and A2 on layer Steel and A8 on layer Locked, picking A1 selects A1 and A2
under 130 and all three under 0. `SEttings` shows the Select Similar Settings dialog, eight check boxes that set
SELECTSIMILARMODE; with no window the command says so. On named-plot-style drawings (`$PSTYLEMODE` 0), bit 32 compares each
object's plot style (`ByLayer`, `ByBlock` or named entry, from groups 380 and 390); on color-dependent drawings every
object is `ByColor`. Unknown DXF entities are keyed by their DXF type name (`MLINE`, `SHAPE`, etc.) so distinct unknown
kinds do not match each other even under mode 0. ADDSELECTED asks `Select object:` (an object selected alone before it is
taken), echoes the command that draws an object of that kind (`_.circle`) and runs it with the layer, colour, linetype,
linetype scale and lineweight of the object picked as the drawing's own, which come back when it ends or Esc ends it. It
draws LINE, CIRCLE, ARC, ELLIPSE, PLINE, POINT, XLINE, RAY, SOLID, HATCH, SPLINE (where the drawing has the command),
TOLERANCE, LEADER, MLEADER, MTEXT, TEXT, TABLE and the dimension types; a block reference, an attribute or any other
object gets `This kind of object cannot be added.` A colour of true colour is drawn as its nearest index. The Edit menu's
Select Similar and Add Selected run them on the selection. TEXTSCR (F2) shows the text window: the command history as
read-only text, as AutoCAD 2021's, in a resizable window that follows the command line while it is open. Any run of characters
is selected with the mouse or Shift and the arrow keys (Ctrl+A takes all of it), and Copy or Ctrl+C copies exactly what is
selected, or every line where nothing is. The window opens at the end of the history, and F2 pressed again while it is open
brings it forward and back to the end; a line written is added at the end and followed while you are at the end, and left
where it is if you have scrolled up to read. F2 or Esc inside it closes it. With no window TEXTSCR says `The text window is shown by the window.`

### HELP and F1

HELP opens the guide in the browser, at `https://nguyenthanguth.github.io/opencad2d/guides/presenter/index.html`, and F1 does
the same, as AutoCAD 2021's do. While a command runs, F1 and the transparent `'HELP` open the page that tells about that
command, and the command goes on: with LINE waiting at `Specify next point or [Undo]:`, F1 opens `editing.html#the-commands`
(LINE has no heading of its own) and the prompt is the same after it; with MATCHPROP running, F1 opens
`editing.html#matchprop`. F1 writes nothing on the command line; `'HELP` echoes itself and ends with `Resuming LINE
command.`, as any transparent command does. F1 works at a prompt for text too (TEXT's `Enter text:`), where `'HELP` cannot be
typed. HELP typed at the Command prompt, F1 there, and a command the guides have no page for (a plugin's, for one) open the index; F1 at
the Command prompt writes nothing and is not a command run, so Enter after it does not repeat HELP. With no drawing open, HELP and the ? button at the right of the title bar open the index too (the button's arrow also offers Check for Updates, see [Updates](app.md#updates)).

The page of each command is not written by hand. The file `help-pages.txt`, built into OpenCAD2D.Core, has a line for each
command with the page and heading of the guides that tell about it (`PUBLISH plot.html#publish-and--publish`): the first
heading of editing.md, plot.md, sheet-sets.md or sheet-sets-dialogs.md that names the command, else the table of
[the commands](#the-commands) above. Of the 400 commands, 40 have a heading of their own, 330 open the table of the
commands and 30 (HELP and 29 more) open the index. The anchor is the one docfx gives the heading: lower case, spaces as
hyphens, any mark but `-` and `_` dropped (a dot too: `The .NET names` is `the-net-names`). A test, `HelpPagesTests`,
runs the same rules over these guides and fails with the text the file should have when a heading is renamed or a
command moves, and when an anchor of the file is no heading. The window opens the address through
`MainViewModel.OpenGuide`, which hands it to the one rule every Help entry shares, the online page or the copy in the `help` folder beside the exe
(see [Help, online or on this machine](app.md#help-online-or-on-this-machine)), and starts the browser as the Help buttons of the plot dialogs do; with none, HELP writes
`The guide is at <address>.` on the command line.

### Associative arrays and ARRAYEDIT

These were checked against AutoCAD 2021 itself: its console ran the commands over a circle, a line and paths and the DXF it
wrote was read here, and the DXF written here was loaded into it (its `AssocArray` API gave back each array's kind, counts,
spacings and the origin and X axis of every item, and AUDIT found 0 errors in each of eight files).

ARRAYRECT, ARRAYPOLAR and ARRAYPATH (and the Rectangular, Polar and PAth types of ARRAY) follow `ARRAYASSOCIATIVITY` (1 at
the start, 0 or 1, kept in Global settings as `GlobalSettings.ArrayAssociativity` / `support.arrayAssociativity` across
open drawings and restarts, undone by U as in AutoCAD 2021) and update `ARRAYTYPE` (`0` Rectangular, `1` Path, `2` Polar, default `0`, session-scoped), which `ARRAY` uses as its default `<Rectangular>`/`<Path>`/`<Polar>` prompt: at 1 they write
`Type = ...  Associative = Yes`, offer `Create associative array [Yes/No] <Yes>:` at `ASsociative` and make one associative
array, as AutoCAD 2021 stores it; at 0 they write `Associative = No`, offer `<No>:` and make separate objects. Answering
`ASsociative` `Yes` or `No` inside any of the three commands updates `ARRAYASSOCIATIVITY` immediately for subsequent arrays
and open drawings. Counts that would push the total number of items past 100 000 (for instance 320 columns by 320 rows, or
100 columns by 1 001 rows in ARRAYEDIT) are
refused at the count prompt by asking the prompt again with no message, for both associative and non-associative arrays, as
AutoCAD 2021 does. The classic `-ARRAY` command is unaffected by `ARRAYASSOCIATIVITY` and `ARRAYTYPE`, remembers its own
last type (`<R>` or `<P>`), and always makes separate objects; for Polar arrays with `Rotate = No` and no `Base` point it uses the last selected object's reference point (line start, circle/arc/ellipse centre, polyline first vertex, text/block/point position, spline start), prompts `Specify the base point of objects:` (re-asking with `Invalid point.` on Enter) then `Specify center point of array:` after `Base`, omits the trailing colon on `Enter the number of columns (|||) <1>`,
rejects rectangular or polar requests that would create more than `100 000` copies with AutoCAD's four-line `MaxArray`
message (`Request rejected.` / `This would create approximately N objects,` / `exceeding the limit of 100000 objects imposed` /
`by the MaxArray setting.`), asks `Angle between items (+=ccw, -=cw):` when a polar array has an item count and a fill angle
of `0`, refuses Enter (`Requires valid numeric angle or second point.`) or a non-positive step after `ANGDIR`
(`Value must be positive and nonzero.`) at `Angle between items:` by asking again (while picked points read `0–360°`
counter-clockwise), and stops with `One-element array, nothing to do.` when a polar angle step implies more than
`32 767` items. The
objects selected are taken into it: model space holds one INSERT of an anonymous block (`*U2`) that holds an INSERT of the source
block (`*U1`) for each item, and the source block holds the objects as they lie from the base point. A rectangular array of a
circle of radius 5 at (10, 10), 3 columns 20 apart and 4 rows 30 apart, is one INSERT at (10, 10) over 12 item INSERTs, the second
at (0, 30) and the last at (40, 90), and the circle in `*U1` at (0, 0). The base point is the middle of the box of the objects (the
INSERT of a rectangular array stands on it, while polar and path arrays place the INSERT at the drawing origin with a polar array's centre kept in its `Origin` vertex parameter, and a polar array's insertion grip and `INS` snap stand at that centre);
the Base point option of ARRAYRECT, ARRAYPOLAR and ARRAYPATH (`Specify base point or [Key point] <centroid>:`) names
another, and `Key point` picks the nearest constraint point (end, middle or centre) on one of the source objects
(`Specify a key point on a source object as the base point:`, refusing picks on another object with
`A key point on the source object of the array must be specified.` and picks on nothing with
`No valid constraint point found.`). `ARRAYRECT` `Spacing` `Unit cell` prompts `Specify first corner point of unit cell:` and
`Specify opposite corner:`, and `ARRAYPATH` re-prompts `Select path curve:` on Enter, remembers its `Z direction` default (`<Yes>`/`<No>`),
and updates `ItemSpacing` in `Divide` mode (`length / (items - 1)` on open paths, `length / items` on closed paths, and `length` for 1 item). Every count, spacing, angle and elevation prompt of ARRAYRECT, ARRAYPOLAR, ARRAYPATH
and ARRAYEDIT offering `[Expression]`, `[EXpression]` or `[Expresson]` (spelt `[Expresson]` by AutoCAD 2021 at row elevation
in all four commands, with `Expression` typed in full also accepted, and offering the current numeric row elevation as
default on re-entry) asks `Enter expression<default>:` (or `Enter expression:` for column spacing in ARRAYRECT and
ARRAYEDIT) and evaluates arithmetic expressions and drawing parameters, refusing invalid syntax, out-of-range counts or
disallowed zero and negative values with AutoCAD 2021's messages. Under `ANGDIR 1`, `ARRAYPOLAR` and `ARRAYEDIT` `Angle between`
refuse a positive typed angle (such as `30`, which turns clockwise) with `Value must be positive and nonzero.` and accept a
negative typed angle (such as `-30`, placing items counter-clockwise), while `Fill angle` accepts both signs and `EXpression`
angles stay counter-clockwise, matching AutoCAD 2021; entering `Angle between` on a clockwise polar array preserves its CW direction, and a 1-item polar array keeps its fill angle in `FillAngle` and `LIST`. The parameters live in the drawing's associative network, in an
`ACDBASSOCACTION` with an `ACDBASSOCARRAYACTIONBODY` (using R2013+ version 2 on `AC1027`+ and R2010 version 1 with `AcDbAssocParamBasedActionBody` on `AC1024`, reading both layouts; the parameters' class, each item's index, flags, matrix and INSERT, and the INSERT's
own matrix), the values of the parameters by name (`Items`, `ItemSpacing`, `Rows`, `RowSpacing`, `RowElevation`, `Levels`,
`LevelSpacing`; `AxesAngle` for a rectangular array, `FillAngle`, `Radius`, `StartAngle`, explicit `Direction` (`1` CCW / `0` CW) and `AlignItems` when non-default for a polar one; `AlignItems`, `FillPath`, `MaintainZ`, `Orientation`, `TangentOrientationAngle`,
`PathDirection` and `Method` for a path), dependencies on the two blocks, the INSERT and, for a linked path array, the path curve, and
the vertex parameters `BaseNormal`, `Origin` and `basePoint` and the edge `RowProfile` (the path curve as a line, an arc, a circle,
an ellipse, a spline or a chain of lines and arcs for a polyline; for a rectangular array whose rows are turned, the line along its column axis). A path that is
no line, arc, circle, ellipse, planar polyline or valid spline says so and makes separate objects; so does a
drawing older than R2010, which holds no associations (`Associative arrays need a drawing of R2010 or later: the items are made as
separate objects.`). Levels and the elevation between rows, which the separate copies leave out, are built in an associative
array: two levels 7 apart and rows 4 higher put the item (0, 1, 1) of a rectangular array 25 along at (0, 25, 11).

An associative array AutoCAD wrote is read back (both R2010 `AC1024` and R2013+/R2018 layouts, including arrays with individually replaced or erased items): kind, parameters, items and their matrices (the arrays of 34 DXF files of AutoCAD 2021's own
rectangular, polar and path arrays, with the row axis angle, clockwise and unrotated polar arrays with rows and levels, a path
from its end, Divide, Align items off, the Vector and Normal tangents, and circle, arc and polyline paths, were read, and the
items made again from the parameters were equal to AutoCAD's to a millionth). `LIST` and `DBLIST` report associative arrays as `ARRAY` with AutoCAD 2021's Rectangular, Polar and Path property tables rather than `BLOCK REFERENCE`. EXPLODE of an array breaks it into the source (or per-item replacement) objects
of each non-erased item, put where the item stands, and takes the objects (including any `ACDBASSOCARRAYMODIFYACTIONBODY` actions) out of the network; ERASE does the same; MOVE, ROTATE and SCALE of
the INSERT keep the array (the matrix of the INSERT that the body keeps follows it). A path array and its path stay tied when both are moved
(the items move with it and the INSERT stays), scaled, turned or mirrored (the INSERT keeps the turn, and a later change of the path or an
ARRAYEDIT writes the items on the path where it is); one moved, turned or scaled without its path stays an array that
keeps the curve it had and no path, editable with ARRAYEDIT. ERASE of the path alone, or a command that takes it away (EXPLODE, -BLOCK, LAYDEL), leaves such an array too, its items where they were, as AutoCAD 2021 does (it was a plain block reference before): a line 200 long erased from under 7 items leaves them on the same line, and ItemSpacing 40 then makes 6; OOPS brings the line back and does not tie the array to it again, UNDO does. SCALE of an array scales its spacings, radius and source objects, and its INSERT
keeps a scale of 1, as AutoCAD 2021 leaves it: items 30 apart scaled by 2 are 60 apart. An array whose items another INSERT draws too, or scaled
unevenly, is not scaled so. The path curve moved or stretched writes the array again along it (updating `Divide` `ItemSpacing` and growing or shrinking `FillPath` Measure item counts as the curve length changes); COPY and MIRROR make an associative array
of their own, with blocks of their own, so that a change of the one leaves the other (a copy of a path array alone stores its curve inline in `RowProfile` without a path dependency, staying associative and editable with `ARRAYEDIT`). A path array copied together with its path by COPY, ROTATE with Copy, MIRROR or -ARRAY,
taken with it into a block by BLOCK, or copied with it by LAYOUT Copy, is
tied to the copy of the path, as AutoCAD 2021 ties it, a copy made by SCALE with Copy too; BSAVEAS does the same.
An array with an item moved on its own is copied with the item where it was moved to, and stays an array; ARRAYEDIT and a
change of its path still leave such an array as it is.

Arrays stay associative arrays between drawings: PASTECLIP, PASTEBLOCK and PASTEORIG, INSERT of a file, XREF Bind, WBLOCK and REFEDIT of an external reference bring the array with its parameters, and UNDO and REDO give the
drawing back as it was. A pasted or written array keeps its new place as a moved one does, and a path array pasted with its path is written again on the pasted path; pasted into a drawing of other units both are scaled, and it keeps the curve and no path. REFEDIT of a block saves an array of the block back tied to
its path, its items written along the path where the edit left it, or without a path where the array alone was moved; while the edit is open the copy of it is a plain block reference, and a COPY of that copy goes into the block as one. An array made during the edit goes into the block as an array. Where an array cannot come associative (a drawing older than R2010, or a
DWG with associative surfaces), the command says so: `Associative arrays copied as plain blocks, beside associative records of a DWG that are not read: 1.`
An array with an item AutoCAD moved on its own is not read as one: copied within its drawing it becomes a plain block reference, while a paste into another drawing keeps it.

ARRAYEDIT asks `Select array:` (objects on locked layers say `1 was on a locked layer.`, any other non-array object says `Object selected is not an associative array.` and `1 was filtered out`,
and it asks again), then offers the options of the array's kind until eXit or Enter, each change made at once (one undo step, the
items made again, the INSERT keeping its handle): `Enter an option [Source/REPlace/Base point/Rows/Columns/Levels/RESet/eXit]
<eXit>:` for a rectangular array, `[Source/REPlace/Base point/Items/Angle between/Fill angle/Rows/Levels/ROTate items/RESet/eXit]`
for a polar one and `[Source/REPlace/Method/Base point/Items/Rows/Levels/Align items/Z direction/RESet/eXit]` for a path array.
Columns asks `Enter the number of columns or [Expression] <3>:` and `Specify the distance between columns or [Total/Expression]
<20.0000>:`; Rows adds `Specify the incrementing elevation between rows or [Expresson] <0.0000>:` (spelt so by AutoCAD,
accepting `Expression` typed in full as well and evaluating arithmetic expressions and drawing parameters, as ARRAYRECT
does); Items, Angle between, Fill angle, ROTate items, Method (`Enter path method [Divide/Measure] <Measure>:`), Align
items and Z direction ask as the grip prompts of ARRAYPOLAR and ARRAYPATH do (refusing Columns, Rows, Levels and
Items counts that would exceed 100 000 total items with no message — re-asking `Enter expression<n>:` for Rows, Levels and
polar Items expressions and the count prompt for Columns and path Items — keeping the current count when switching Method to
Divide, preserving the stored `FillPath` state across DXF save/reopen and keeping it when a Measure `Expression`
evaluates to a whole count above the path fit (such as 7 or 32767 on `Maximum items = 6`, while 6 and 6.5 clear it) on
an already-filled array in both ARRAYPATH and ARRAYEDIT, and applying ARRAYPATH's Measure clamping and limit rules;
intentionally differing from AutoCAD 2021 on Measure `Expression` edge cases by clamping an `Expression` above the fit
on a non-filled array instead of squeezing the spacing, applying every subsequent `Expression` rather than freezing at
the first, and refusing negative or sub-1 expressions with the zero-parameter message rather than accepting negative
item counts). 3 columns 20 apart edited to 5 columns 40 apart have their columns at 0, 40, 80, 120 and 160; 6 items of
a polar array edited to 8 filling 120 degrees are
17.142857 apart. Base point (`Specify base point or [Key point] :`) re-anchors the array on the point (or with
`Key point`, the nearest constraint point on an unreplaced, non-erased item's source objects, refusing picks on another
object or on a replaced item's visible geometry with `A key point on the source object of the array must be specified.`
— returning to `Specify base point or [Key point] :` for a replaced item — and picks on nothing or an erased item's
former position with `No valid constraint point found.`) and leaves the items where they are (a rectangular array's INSERT moves to the point
and the circle in `*U1` to (-40, -40) for the point (50, 50); a polar array's radius and start angle become the point's;
a path array's source objects are held from the point, which the first item then puts on the path). REPlace asks `Select replacement objects:`, `Select base point
of replacement objects or [Key Point] <centroid>:` and `Select an item in the array to replace or [Source objects]:`: picking individual array items replaces those items with a dedicated block recorded via `ACDBASSOCARRAYMODIFYACTIONBODY` (flags `24`/`28`), while `Source objects` puts the replacement in every unreplaced item, held from the array's base point as the sources were, with the replacement objects taken
into the array. `RESet` restores all items to the main source block, clears per-item overrides and purges unreferenced replacement anonymous blocks. `Source` asks `Select item in array:`, checks out that item's source block into the drawing for in-place editing (`Enter ARRAYCLOSE to exit array editing state.`), and `ARRAYCLOSE` (saving immediately), `-ARRAYCLOSE` (`Save changes to array [Yes/No] <Yes>:`), or the Edit Reference panel's Save/Discard buttons write or discard the edits back into the source block (`Regenerating model.`). Multi-grip editing of an array is not built.

Selecting one associative array shows the contextual Array tab (green, as the Table Cell tab is): Type, Columns (Items), Rows,
Levels and Properties, with the count, the distance between and the total of each, the elevation between rows, Base Point (it
starts ARRAYEDIT), Reset Array, Rotate Items and Clockwise for a polar array, Align Items and Divide for a path array; Edit Source
and Replace Item are greyed. A value written in a box is one undo step named ARRAYEDIT; editing a path array's Items,
Between or Total box clears its stored `FillPath` flag so a later ARRAYEDIT offers the current count rather than the path fit.

Written to DWG (`DwgWriter`), an array keeps its picture, the INSERT and its two blocks with every item, and loses its
association, as a center mark does: the objects of the network (`ACDBASSOCACTION`, `ACDBASSOCARRAYACTIONBODY`,
`ACDBASSOCVERTEXACTIONPARAM`, `ACDBASSOCEDGEACTIONPARAM`) have no DWG layout written yet, so AutoCAD opens the file (AUDIT 0
errors) with a plain block reference where the DXF has an array.

### Parametric constraints

The Parametric tab of AutoCAD 2021, for the objects a small solver can move: lines, circles, arcs, straight segments of light
polylines, ellipses, texts, mtexts and splines, drawn in the plane of the world's XY. A constraint is applied by moving the objects
to meet it, the one picked first held and the others moved to it, and is one undo step; where no place meets it with the
constraints already there nothing changes and the history says `Constraints cannot be satisfied.`, and a constraint the others
already imply is refused as over-constraining (AutoCAD's console says nothing for these). The prompts were read from AutoCAD's
console, and the files written here were loaded into it.

**Geometric constraints.** GCCOINCIDENT (`Select first point or [Object/Autoconstrain] <Object>:`, a point and a point, or a point
and an object, with `Object` offering `Select point or [Multiple]:` and `Select Point:` in multiple mode), GCCOLLINEAR
(`Select object to make collinear to first:` in `Multiple`) and GCEQUAL (`Select object to make equal to first:` in `Multiple`,
ending with `Length of objects made equal` for lines), GCCONCENTRIC (circles, arcs and ellipses), GCPARALLEL, GCPERPENDICULAR,
GCTANGENT (`Select first object:`, `Select second object:`), GCFIX (`Select point or [Object] <Object>:`; an object fixes the
infinite line of a line or polyline segment, or the centre and radius of a circle or arc, as one constraint and one undo step),
GCHORIZONTAL and GCVERTICAL (`Select an object or [2Points] <2Points>:`, accepting lines, polyline segments, ellipses, `TEXT` and
`MTEXT`), GCSYMMETRIC (`Select first object or [2Points] <2Points>:`, then `Select symmetry line:`, which stays where it is; two
lines are constrained as symmetric infinite lines rather than endpoint pairs, preserving segment length and allowing a following
GCEQUAL), GCSMOOTH (joining two splines or a spline and an arc, line or polyline segment with G2
position, tangent and curvature continuity) and GEOMCONSTRAINT, which asks `Enter constraint type [Horizontal/Vertical/Perpendicular/PArallel/Tangent/SMooth/
Coincident/CONcentric/COLlinear/Symmetric/Equal/Fix] <Coincident>:`. A point is the end, the middle or the centre of the object
picked nearest where it was picked. GCHORIZONTAL, GCVERTICAL, GCPARALLEL, GCPERPENDICULAR and GCCOLLINEAR turn the moved line
rigidly while preserving its length (a line of 10 by 1 made horizontal becomes 10.0499 along x, pivoting about the end nearer the
pick point on Horizontal, Vertical, Parallel and Perpendicular, with Start breaking ties).

**Constraint bars.** A bar of small icons stands by each object whose bar is shown, one icon for each geometric constraint on it
(CONSTRAINTBARDISPLAY: 1 the objects selected, 2 those a constraint was just made on, 3 both; CONSTRAINTBARMODE the types shown,
4095 for all twelve). CONSTRAINTBAR (`Enter an option [Show/Hide/Reset]<Show>:`, and hidden `Showall`/`Hideall` at `Select objects:`) shows or hides the bars of objects for good, as
the ribbon's Show All, Hide All and Show/Hide do; a right click on an icon opens Delete, Hide and Hide All. What is hidden is kept
with the document for the session, as AutoCAD keeps it; no file holds it. DELCONSTRAINT (`All constraints will be removed from
selected objects…`) takes every constraint of the objects selected away and prints `n constraint(s) removed` (or `No constraints to
delete` when none exist); a constraint's dimension goes with it.

**Dimensional constraints.** DCLINEAR (a horizontal or vertical distance using unfixed DIMLINEAR's span rule: vertical when the two points are plumb within 1e-6 or the location lies outside or on the X span and strictly inside the Y span, horizontal otherwise — e.g. (0, 0) to (100, 50) gives horizontal 100 at (200, 60) and vertical 50 at (150, 25) and (100, 25)), DCHORIZONTAL, DCVERTICAL,
DCALIGNED (including `Point & line` and `2Lines`), DCANGULAR (two lines, a single `ARC` or `3Point`), DCRADIUS and DCDIAMETER ask `Specify first constraint
point or [Object] <Object>:` and the rest as AutoCAD does, then `Specify dimension line location:`, write `Dimension text = <value>`, then ask `Enter value or name and value <d1=10>:` (Enter keeps it; `50` makes the value 50, `width=2*d2` names it and gives it an expression). The parameter is named d1,
d2 ... for a distance, ang1, rad1 and dia1; the dimension that shows it carries `d1=10.0000` (or `d2=d1*2` when an expression is set under `CONSTRAINTNAMEFORMAT = 2`, and `(d1=10.0000)` for reference constraints read from DXF), on the hidden non-plottable layer
`*ADSK_CONSTRAINTS` in the dynamic form and on the current layer in the annotational form (CCONSTRAINTFORM 0 and 1, DCFORM), and
is drawn by the style's variables; a value typed moves the objects at once. DIMCONSTRAINT shows `Current settings:  Constraint
form = Dynamic` and asks which; `DCFORM` (and `DIMCONSTRAINT` -> `Form`) loops back to the `DIMCONSTRAINT` prompt after updating the form. DCCONVERT filters non-associative selections (`N was/were filtered out`, exiting silently on empty selection) and turns associative dimensions (linear, aligned, angular, radius, diameter) into constraints
(`1 associative dimensions converted`, followed by `0 associative dimension(s) could not be converted`). DCDISPLAY (`Enter an option [Show/Hide]<Show>:`, and hidden `Showall`/`Hideall` at both `Select objects:` and `Enter an option [Show/Hide]<Show>:`) shows or hides the dynamic ones of the objects selected, or — for `Showall`/`Hideall` — all dynamic constraints of the drawing.

**Parameters.** `-PARAMETERS` is AutoCAD's: `Enter a parameter option [New/Edit/Rename/Delete/?]:`, validating names immediately with looping prompts (`Enter name for new user parameter:`, `Enter old parameter name:`, `Enter new parameter name:`, `Enter parameter name to delete:`, `Only alphanumeric names, starting with alpha characters, are allowed.`, `Parameter with this name already exists.`, `Parameter with this name does not exist.`), and `?` listing
`Parameter: d1           Expression: 10                    Value: 10.0000`. Deleting a referenced user parameter collapses dependent expressions to their current constant values while preserving their values. An expression may name other parameters
(`d1*2+3`, `Height/2`) and use + - * / ^ (left-to-right, unary tighter than `^`) %, brackets, comma or semicolon argument separators, `pi`, `e`, and `sin`, `cos`, `tan`, `asin`, `acos`, `atan` (in degrees), `sinh`, `cosh`, `tanh`, `asinh`, `acosh`, `atanh`, `sqrt`, `abs`, `sign`, `exp`, `exp10`, `ln`, `log`, `d2r`, `r2d`, `floor`, `ceil`, `trunc`, `round` (halves toward +∞), `min`, `max` and `pow`; changing one moves everything its constraints hold (d1 from 10 to 20 stretches the
line from (0, 0) to (10, 0) to (20, 0), as AutoCAD 2021 does), and parameters that name one another in a ring are refused. As there, a distance of 0 makes a line a
point (given a length again, one measured aligned lies along X) and a radius or diameter below 0 is its size (-5 is a radius of 5;
the constraint keeps `rad1=-5`). PARAMETERS
shows the Parameters Manager palette (name, expression and value of each parameter, edited in the row, New User Parameter and
Delete; PARAMETERSCLOSE closes it); each edit is one undo step through `CadParameters`.

A user parameter changed or renamed in BEDIT moves what it drives and rewrites the constraint dimensions, with or without a
constraint parameter in the block: a line of 56 given `wide=64` is 64 long and reads `64`. A constraint's value is written
as AutoCAD 2021 writes it in EXPLODE, in model space and when the value changes: a length by LUNITS, LUPREC and DIMZIN
(`56.0000`, `56` at DIMZIN 8, `.75` at 4, `4'-8"` in architectural units), whatever DIMDEC says, and an angle by AUNITS,
AUPREC and DIMZIN: 30 degrees at AUPREC 2 is `30.00` at DIMZIN 0 and `30` at DIMZIN 8. A change of LUNITS, LUPREC, AUNITS
or AUPREC writes every constraint dimension's words again with the DIMZIN of that moment (`d1=50.5000` becomes `d1=50.50`);
DIMZIN alone rewrites nothing until then, as AutoCAD 2021.

**Editing.** A constrained object edited by a grip, MOVE, STRETCH or Properties carries the others with it in the same undo step:
the points or radius that the edit actually moved are pinned, the rest moves the least way that keeps the constraints, so that
stretching one end of a horizontal line given a distance of 10 from x = 10 to x = 18 translates the other end to x = 8 rather than
snapping the dragged end back. Where the constraints cannot be kept the edit is taken back with `Constraints cannot be satisfied.`;
an object erased takes its constraints and their dimensions with it.

**AUTOCONSTRAIN** (`Select objects or [Settings]:`) applies the constraints the objects nearly meet: Horizontal, Vertical,
Perpendicular, Parallel, Tangent (honouring `TangentAtIntersection`), Coincident, Concentric, Collinear and Equal, in the order of the AutoConstrain tab and as
the boxes there allow (Fix is listed unchecked in the AutoConstrain tab but is not applied by AUTOCONSTRAIN), within a distance of 0.01 and an angle of 1 degree (the tolerances of the tab), the ones that conflict with
the others left out; `3 constraint(s) applied to 2 object(s)`. CONSTRAINTSETTINGS shows the dialog (Geometric, Dimensional, AutoConstrain tabs).
`CONSTRAINTINFER` is kept as AutoCAD keeps it (typed command-line points leave no constraints); `DYNCONSTRAINTMODE` is kept without hiding shown dynamic constraints (`DCDISPLAY` hides them, and `*ADSK_CONSTRAINTS` never plots); `PARAMETERCOPYMODE` controls whether `COPY`/`MIRROR` skips (`0`) or copies (`1`–`4`) dimensional constraints with AutoCAD's fresh parameter naming and remapped references; `CONSTRAINTNAMEFORMAT` (`0` name, `1` value, `2` name and expression) updates all existing dimensional constraints in one undo step when changed; `CONSTRAINTSOLVEMODE` is kept as AutoCAD keeps it; `PARAMETERSSTATUS` is read-only; and `CONSTRAINTRELAX` is read-only at `SETVAR` while writable (`0` or `1`) via AutoLISP `(setvar)`. **Left:** interactive viewport constraint inference under `CONSTRAINTINFER` and selection-time display of hidden dynamic constraints under `DYNCONSTRAINTMODE` are not implemented yet, and constraints refuse the arc segments of polylines (`GCSMOOTH` included).

**Copies.** The constraints of the objects copied go with them, cut to what is copied, with their constraint dimensions: by
COPY and MIRROR (see `PARAMETERCOPYMODE`), BLOCK, PASTECLIP, PASTEBLOCK, PASTEORIG, WBLOCK, INSERT of a file, BSAVEAS, a
block taken from another drawing and REFEDIT of an external reference. A line with a horizontal
constraint and a length d1, pasted beside itself, has both, the length named d2. WBLOCK, of objects or of a block, also
writes the parameters the expressions read, as AutoCAD 2021's command does: a line of d1 = Deep*4, Deep = Wide*2, is
written with Deep and Wide, so that Wide set to 9 in the file moves it. OOPS, NCOPY and a layout made from a
template bring none, as AutoCAD 2021. BLOCK and `-INSERT name=file` over a block there is give it the constraints of the new
objects under their own names, d1 staying d1. A constraint dimension picked for BLOCK without the geometry it measures stays
in the drawing with its constraint, as AutoCAD 2021 leaves it.

REFEDIT of an external reference saves the constraints under the names and expressions the file had (d1 = Wide*8), whatever
names the drawing holds. Of two parallel lines with one taken into the edit, both constraints and lengths stay in the file, and
the line left there moves to meet them; where no place does, the save is refused. The drawing's own constraints stay as they
are. A reference inserted scaled shows no lengths while it is edited, and the file keeps them. REFEDIT of a block of the
drawing itself takes its constraints out when it is saved: change such a block with BEDIT.

EXPLODE of a block, and INSERT with `*`, bring the block's constraints into the drawing, as AutoCAD 2021. A block holding a
length d1 = wide*8, exploded twice beside a parameter wide of 100, gives d1 = wide1*8 and d2 = wide2*8. Fix constraints are
left out. A reference scaled evenly keeps the geometric constraints; its lengths and their dimensions go, and the names stay
as user parameters. A reference scaled unevenly brings none. Turned by 90 degrees, Horizontal becomes Vertical. Turned by any
other angle that is not a multiple of 90, horizontal and vertical constraints and lengths are not brought (AutoCAD keeps them
along the turned axis, which the presenter cannot hold), and their dimensions stay plain. A block with constraint parameters
(a dynamic block) brings its geometric constraints only. Several references exploded at once are named in the order they
stand in the drawing.

AutoCAD keeps a constraint in the axes of the work plane of its group: one made under a turned UCS, or brought by exploding a
turned block. The presenter reads those into the drawing's axes: a line made horizontal under a UCS turned 90 degrees is a
Vertical. A drawing where one of them slants in the drawing's axes has its constraints kept and not worked out.

`entmod` of the space of one object (67 and 410) moves that object alone, as AutoCAD 2021: its constraints and their dimensions
stay in the first space. They still hold it where it went, as there: of two lines made parallel, turning the one left behind
turns the one on the layout.

A drawing of AutoCAD 2010 is read and written with the constraint groups of that version.

**What is written.** The constraints of a space live in the associative network of its block record, as AutoCAD 2021 keeps them
(`ACAD_ASSOCNETWORK` of the block record's extension dictionary): an `ACDBASSOC2DCONSTRAINTGROUP` listing the nodes (the geometry,
`AcConstrainedBoundedLine`, `AcConstrainedCircle`, `AcConstrainedArc`, `AcConstrainedEllipse`, `AcConstrainedSpline` and `AcConstrainedPoint`, each with the `AcConstrainedImplicitPoint` of its ends and
centre and the `AcPointCurveConstraint` or `AcCenterPointConstraint` that holds the point to it, then each constraint:
`AcHorizontalConstraint` with its datum line, `AcParallelConstraint`, `AcPointCoincidenceConstraint`, `AcDistanceConstraint`, `Ac3PointAngleConstraint`, `AcG2SmoothConstraint` and
the rest), an `ACDBASSOCGEOMDEPENDENCY` on each object or polyline edge (a persistent reactor of the object; an edge is named by
the ids of its two vertices, group 91, which the presenter gives a polyline that has none), and for each dimensional constraint an
`ACDBASSOCVARIABLE`, the `ACDBASSOCVALUEDEPENDENCY` that reads (or writes, for reference constraints) it and the `ASSOCDIMDEPENDENCYBODY` on its DIMENSION. A polyline's
joints are held by coincident constraints AutoCAD marks as its own. AutoCAD 2021 loaded the files written for lines, circles, arcs,
a polyline segment and every constraint above in DXF and in DWG (AUDIT 0), each listed with its constraints and a status of
well defined, and re-solved a parameter set to 20 as the presenter does;
a constraint of direction on an ellipse (horizontal, vertical, parallel, perpendicular, collinear) is written as AutoCAD 2021
writes it, on a helper line along the major axis that two `AcHelpParameter` nodes hold to the ellipse, and one AutoCAD made on
the minor axis leaves the space's constraints unread, as they are; it drops a group whose constraints the geometry does not
meet to the last digits, so the solver brings every number to 1E-13 and puts back exactly what it did not move. A group the
presenter does not work out (for instance a layout older than AutoCAD 2018's)
is read as far as it goes and left untouched: nothing writes the space's constraints again.

### ARRAYPATH and OVERKILL

These were checked against AutoCAD 2021's console, driven through its standard input (probe modify2, 17 November).

ARRAYPATH (and the PAth type of ARRAY) asks for the objects, writes `Type = Path  Associative = Yes` (or `No`
when `ARRAYASSOCIATIVITY` is 0 or the drawing is older than R2010), then asks `Select path curve:` (a line, arc, circle, ellipse,
polyline or spline; a pick that is none of them says `1 was filtered out` and asks again, and one of the objects to array
says `Objects selected to be arrayed may not be selected as path curve.`) and
offers `Select grip to edit array or [ASsociative/Method/Base point/Tangent direction/Items/Rows/Levels/Align items/Z
direction/eXit]<eXit>:`, the array drawn as a preview, until eXit or Enter makes it, one undo step. When associative (the
default, `ARRAYASSOCIATIVITY` 1, see Associative arrays above) it creates one associative array along a line, arc, circle, ellipse,
2D polyline or spline path (rebuilding items on `ARRAYEDIT` and when the path is moved or grip-stretched, including growing or
shrinking `FillPath` Measure counts); any other unsupported path writes `The path is not a line, arc, circle, ellipse, polyline or
spline: the items are made as separate objects.` and makes separate objects. When `ARRAYASSOCIATIVITY` is 0
or `ASsociative` is answered `No` every item is a separate object, and the objects themselves stay the first item. The items follow the path from the end
nearest the pick (a closed path from its start, a circle from angle nought, counter-clockwise when picked in the first half of its length and clockwise when picked past half its length). Measure, the default,
asks `Specify the distance between items along path or [Expression] <15.0000>:` (one and a half times the width of the
objects), says `Maximum items = 4` (the count that fits along the path at that spacing) and asks `Specify number of items or
[Fill entire path/Expression] <4>:`: a path of 100 measured by 30 holds 4 items, at 0, 30, 60 and 90, and a circle of radius
50 measured by 100 holds 3. Typing a count larger than fits along the path (up to 32 767) clamps silently to the path fit when
the resulting total items stay within 100 000 (for instance typing `10` on `Maximum items = 6` makes 6 items, and `600` with
200 rows makes 6 x 200 = 1 200); counts `<= 0` or `> 32 767` re-ask with AutoCAD 2021's messages (in `Expression`, values
`< 1` or `> 32 767` print `The parameter cannot be set to 0.  Enter a non-zero number or expression.` — refusing negative
expressions rather than AutoCAD's accepting `-1` as 1 — and fractional values `>= 1` truncate to whole items, such as `2.5`
to 2), counts whose clamped total
exceeds 100 000 (for instance `600` or `15000` on `Maximum items = 10001` with 200 rows) re-ask with no message, and `Fill
entire path` (or shrinking spacing in fill mode) keeps the current count or spacing rather than exceeding 100 000. Switching
`Method` to `Divide` keeps the current item count (for instance 3 Measure items switched to Divide still offer `<3>:` at
`Items`). Divide asks `Enter
number of items along path or [Expression] <7>:` and spreads them evenly, the last at the end of an open path: 7 items on a
path of 100 are 16.6667 apart (on open elliptical arcs, OpenCAD2D always places the last Divide item at the arc's end, whereas AutoCAD 2021 puts the last Divide item back at the arc's start on some arcs — such as `300°..60°` at ratio `0.5` — and at the end on others, such as ratio `0.6` or `0.5..2.5` rad). Each item carries the place of the objects relative to the start of the path with it, so
objects 100 below the path stay 100 below it all along; Base point (`Specify base point or [Key point] <end of path
curve>:`) names the point of the objects that goes on the start of the path, which moves them there as the first item (a
line from (0, 0) to (10, 0) with its middle (5, 0) as the base point lies from (-5, 100) to (5, 100) on a path that starts
at (0, 100)). Align items (`Align arrayed items to path? [Yes/No] <Yes>:`, Yes until changed) turns each item by the angle
the path has turned since its start: the same line on a path that runs along Y = 100 and then up X = 100, measured by 60,
has its third item from (200, 120) to (200, 130), upright. Tangent direction (`Specify first point of tangent direction
vector or [Normal]:`, then `Specify second point of tangent direction vector:`) says in which direction the objects face
the path, so that a direction of 90 degrees turns the first item minus 90 degrees about the start; Normal stands the items
up with the path along their Z axis. Rows (`Enter the number of rows or [Expression] <1>:`, the distance between them, `Total`
and the incrementing elevation) lie to the left of the way the path runs, turned or not, and Levels above along Z; two rows
8 apart 5 higher and two levels 10 apart give copies at Z 0, 10, 5 and 15. Z direction asks `Maintain Z direction for all
items in the array? [Yes/No] <Yes>:`; a path in the plane turns no item about its own direction, so the answer changes
nothing. ASsociative toggles associativity and updates `ARRAYASSOCIATIVITY` (see above); the grips of an array are not built.

OVERKILL asks for the objects and then shows the Delete Duplicate Objects dialog, -OVERKILL asks the same on the
command line: `Current settings: Tolerance=0.000001, Ignore=None, Optimize polylines=Yes, Combine partial overlap=Yes,
Combine end-to-end=Yes` and `Enter an option to change [Done/Ignore/tOlerance/optimize Plines/combine parTial
overlap/combine Endtoend/Associativity] <done>:`, each option asking its question (`Specify tolerance for object
comparison precision <0.000001>:`, where a negative number writes `The tolerance value must be numeric and
non-negative.` and non-numeric input writes `Requires numeric value.` followed by `The tolerance value must be numeric
and non-negative.` before asking again; `Optimize segments within plines [segment wiDth/Break polyline/Yes/No] <Yes>:`,
where `segment wiDth` asks `Ignore segment widths [Yes/No] <No>:`) and showing the settings again. The settings stay
with the session ([`CadCommandSession.Overkill`](xref:OpenCAD2D.CadCommandSession.Overkill)) from one run to the next.
The run writes `1 duplicate(s) deleted` and, where overlaps or ends that meet are combined, `2 overlapping object(s) or
segment(s) deleted`. Exact duplicate deletion covers lines, arcs, circles, points, lightweight and heavy 2D polylines,
3D polylines, `TEXT`, `ATTDEF`, `MTEXT`, `ELLIPSE`, `SPLINE` (including reversed), `INSERT` (matching attributes),
`SOLID`, `3DFACE`, `TRACE`, `MLINE`, dimensions, `LEADER`, `MLEADER`, `HATCH` and `TOLERANCE` (while `RAY` and `XLINE`
are left untouched, matching AutoCAD 2021), keeping the later object in drawing order (or the associative one when one
of a duplicate pair is associative). On one straight line or one circle, a line or arc within another is deleted, those
that overlap in part or meet end to end become one, the later of them stretched over the whole (lines from 0 to 100, 50
to 150 and 200 to 250 and 250 to 300 become 0 to 150 and 200 to 300, and arcs of 300 to 40 degrees and 20 to 100 one of
300 to 100); arcs that make a whole circle become a circle, and a circle holds the arcs of its own circle. Straight and
bulged arc segments of lightweight and simple heavy 2D polylines take part like lines and arcs: one deleted or combined
with another is cut out of its polyline, which then is two (a polyline that doubles back on itself from (100, 0) to
(50, 0) or along a bulged arc loses that segment and is two), and where a line or arc lies on a segment the loose
object goes and the polyline stays whole; two polylines overlapping on a straight or arc segment lose it and a line or
arc of the whole takes its place. Repeated vertices go and consecutive same-direction collinear or co-circular segments
of a polyline join up in place (`(0, 0), (100, 0), (100, 0), (200, 0)` becomes `(0, 0), (200, 0)`, and two 90° arcs of
bulge `0.414214` join into one 180° arc of bulge `1.0`). On a closed polyline circle made of four 90° arcs, OpenCAD2D
deliberately departs from AutoCAD 2021 to avoid losing geometry: AutoCAD 2021 writes `3 overlapping object(s) or
segment(s) deleted` and leaves an open 2-vertex 270° arc (`70=0`, dropping a quarter of the circle), whereas OpenCAD2D
writes `2 overlapping object(s) or segment(s) deleted` and keeps the closed 2-vertex circle (270° + 90°,
`Closed = true`). The tolerance is the distance within which two points are one, and is half of it in each direction:
of two parallel lines of one length 0.04 apart a tolerance of 0.1 deletes one and 0.05 apart it does not. Non-position
scalar properties (such as `TEXT` width factor, `MTEXT` height/width/line spacing, spline weights, `MLINE`/`MLEADER`/
`HATCH` scales, and `INSERT` scale factors when the `INSERT` has attributes or the block is empty or contains `TEXT`,
`MTEXT`, `ATTDEF`, nested `INSERT`s, dimensions, `MLEADER`, `TOLERANCE` or `POINT`) are compared with a tight relative epsilon rather than the position tolerance, while `ELLIPSE` axes, `TEXT`
height and rendered length (when width factors match), and non-text `INSERT` extents are compared in millimetres
against half the tolerance. Ignore leaves the colour, layer, linetype, linetype scale, lineweight, thickness,
transparency, plot style or material out of the comparison (`All` all of them), and the later object keeps its own.
With partial overlaps off only exact duplicates go; with Optimize off polylines are compared whole; Break polylines off
keeps a polyline whole (repeated vertices still go). When `Associativity` (`Maintain associative objects`) is Yes (the
default), associative dimensions, associative hatches, associative arrays, center marks/lines and objects tied to them
(or to viewport clips) are never deleted or altered, while plain duplicates of them still go; when No, they participate
in combining and deduplication (preferring to keep the associative entity where one of a pair is plain), writing
`Dimension disassociated.` (or `Dimension extension disassociated.` when one extension tie stays) and `Hatch boundary
associativity removed.` after the counts when associativity is broken. The dialog has the same settings as boxes (the
tolerance, the nine properties and the six options) and OK runs the command with them.

### Drawing properties, hyperlinks, GROUPEDIT, ATTREDEF and MEASUREGEOM Quick

**DWGPROPS** shows AutoCAD 2021's Drawing Properties dialog (the window's `DrawingPropertiesWindow`; with none listening the command
says `DWGPROPS is shown by the window.`, as AutoCAD has no typed form of it). Its tabs are General (the file: type, location, size
as `12.50KB (12 800 bytes)`, created, modified and accessed, and the Read-only and Hidden boxes, greyed), Summary (Title, Subject,
Author, Keywords, Comments, Hyperlink base; Comments takes several lines, Enter starting a new one), Statistics (Created and Modified from `$TDCREATE` and `$TDUPDATE`, Last saved by, Revision
number, Total editing time from `$TDINDWG` written as `1 hour, 30 minutes`) and Custom (name and value rows, Add and Delete). OK writes
the Summary tab and the custom properties through `DxfDatabase.SummaryInfo`, one undo step named DWGPROPS: into the header of a drawing
of R2004 or later (`$TITLE`, `$SUBJECT`, `$AUTHOR`, `$KEYWORDS`, `$COMMENTS`, `$REVISIONNUMBER`, a `$CUSTOMPROPERTYTAG` and a
`$CUSTOMPROPERTY` for each pair, `$HYPERLINKBASE`), into the DWGPROPS record of an older one; properties the same as the drawing's are
no step. A custom property with a value and no name, or a name used twice (letters of either case the same), is refused in the
dialog's footer and the dialog stays open; a row with no name and no value is left out. The dialog's data is a public
[`CadDrawingPropertiesRequest`](xref:OpenCAD2D.CadDrawingPropertiesRequest); the custom properties are what a FIELD
of the drawing reads (`DxfDatabase.SummaryInfo.CustomProperties`). A save stamps `$TDUPDATE` and `$TDUUPDATE` with the time and
`$LASTSAVEDBY` with the login name, each where the header has the variable, as AutoCAD does, so that Statistics shows when and by whom
it was saved. A DWG of R2004 or later keeps the properties in its `AcDb:SummaryInfo` section, which the writer writes and the reader reads
as AutoCAD 2021 lays it out (the bytes are checked against files it saved; see [DWG files](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/dwg.md)): they survive a save as DXF
and as DWG.

**HYPERLINK** asks `Select objects:` (those selected before it are taken; empty selection writes `No object selected.`) and shows Insert Hyperlink; where an object selected has a
link it is Edit Hyperlink, which starts from the first link found, OK replaces the links of every object selected with the one made,
and Remove Link takes all of them out (`1 hyperlink deleted.`). Link to offers Existing File or Web Page (the address, Browse… for a
file, and the named location in it), View of This Drawing (a view of the drawing, stored as a link with no address and the view as its
place) and E-mail Address (the address and a subject, stored as `mailto:address?subject=...`); Text to display is what the tooltip
shows. An address, text or place over 255 characters is refused in AutoCAD's words. The links are the extended data of the application
PE_URL, as AutoCAD writes them ([`DxfEntity.Hyperlinks`](xref:GeometryHelper.Dxf.DxfEntity.Hyperlinks)). **-HYPERLINK** asks, in the words
of AutoCAD's own string table, `Enter an option [Remove/Insert] <Insert>:`; Insert asks `Enter hyperlink insert option [Area/Object]
<Object>:`, then for Object `Select objects:` (empty selection writes `No object selected.`), `Overwrite existing hyperlinks? [Yes/No] <Yes>:` where an object has one, `Enter hyperlink
<current drawing>:`, `Enter named location <none>:` and `Enter description <none>:` (all three accept spaces); Area asks `First corner:` and `Other corner:` and draws the
rectangle as a closed polyline on the layer URLLAYER (made where there is none; `URLLAYER is frozen.  Thaw URLLAYER to use Insert by
Area.` or locked) carrying the link. Remove takes every link out of the objects, or, for one object with several, asks `Enter number,
hyperlink, or * for all:` (accepting spaces and listing view-only links by their named view). **HYPERLINKBASE** (system variable and command, kept in `$HYPERLINKBASE`, undoable) asks `Enter new value for HYPERLINKBASE, or . for none <"...">:` (accepting spaces; `.` clears it to `""` via both the command and AutoLISP `setvar`; `(setvar "HYPERLINKBASE" nil)` returns `nil` with no error and clears to `""` (that clearing is OpenCAD2D's choice: AutoCAD 2021 leaves an undefined value behind); values containing line breaks are refused because of `GeometryHelper`'s header-text limit). With the cursor over an object with a link, no command running, a tooltip shows the link's text (falling back to the address, then the named view for a view-only link) and
`CTRL + click to follow link`; Ctrl+click follows it (`MainViewModel.FollowHyperlink`): a web or mail address, or a file other than a
drawing, opens with the system's program (`OpenLink`), a DXF or DWG opens in the presenter, a link to a view restores it (-VIEW Restore),
a file not there says `Hyperlink destination cannot be found.`. A relative path starts from the drawing's hyperlink base (`HYPERLINKBASE`), or from its
folder where that is empty. The Edit shortcut menu of such an object has Hyperlink: Open "text", Copy Hyperlink and Edit Hyperlink…. (The
hyperlink cursor and HYPERLINKOPTIONS, which turn the tooltip and menu off, are not built, and Add to Favorites is left out.)

**GROUPEDIT** asks `Select group or [Name]:` (an object of the group, Name and the group by name, or hidden `Previous`, which inspects only the first object of the previous selection and writes `No previous selection set.` when empty or `Object is not a member of a group.` when that object is in no group, refusing other text with `Expects a point or Previous`; an object in no group is told `Object is not a member of a group.` and asked again), then `Enter an option [Add objects/Remove objects/REName]:` and exits after that option finishes. Add keeps `PICKSTYLE` bit 1 group expansion, counts existing group members as duplicates immediately (`N found (M duplicate)`), and reports the updated member count from the second pick onward (`, K total`); Remove picks objects individually, filtering non-members (`1 found, unable to remove` / `Nothing selected.`) and reporting remaining members from the second pick onward (`, K total`); REName asks `Enter a new name for group or [?] <current>:` (or `Enter a new name for group or [?] :` for anonymous `*A` groups) and refuses existing names with `Group <name> already exists.` (while `-GROUP` `REName` exits silently on existing names, `-GROUP` `Create` offers `Redefine it? <N>` on existing names and creates silently, `-GROUP` `Order` refuses fewer than 2 members with `Less than 2 members, nothing to order.`, supports `Reverse order`, and cancels without reordering when Enter is pressed at `Enter number of objects to reorder (1 - N):`, `-GROUP` `?` and `?` at any group-name prompt ask `Enter group name(s) to list <*>:`, listing only named groups with `Selectable` and `Description:` columns in runtime-independent lowercase-folded ordinal order with an ordinal tie-break, `-GROUP` `Selectable` asks `This group is selectable, do you want to change it [Yes/No]? <Y>`, `-GROUP` `Explode` is silent, `GROUP` prints `Unnamed group has been created.` for unnamed groups, `Nothing selected, no group created.` on empty selection, and asks `A group with same objects already exists.  Create a new group anyway? [Yes/No]: <N>:` when an existing group holds the same objects, and `UNGROUP` reports `Group <name> exploded.` or `Group exploded.` for unnamed groups; group names hold 1 to 31 characters—letters, digits, `$`, `-` and `_`—enforced by both `-GROUP` and the `GROUP` dialog). Copying every member of a selectable group together (via `COPY` including `Array`, `COPYTOLAYER`/`-COPYTOLAYER`, `MIRROR`, `ROTATE` Copy, `SCALE` Copy, grip copies, `CadEditor.Copy` and Remote copy) creates a new selectable anonymous group (`*A1`, `*A2`, ...) with an empty description preserving member order. An object in more than one group asks `Object is a member of more than one group [Accept/Next] <Accept>` (with no trailing colon) as UNGROUP does (checked in AutoCAD 2021's console: with the line in A and B, Accept went on with A, Next with B), the groups
offered newest first (the group made last first, whatever the names, as AutoCAD 2021 offers them; UNGROUP of a selection made before the command goes through its objects newest first), round again; the one reached is edited. At UNGROUP's `Select group or [Name]:`, picking a non-member writes `Object is not a member of a group.` and loops (refusing invalid text with `Expects a point or ALL/Previous`), the hidden option `Previous` (`_P`/`P`) inspects only the first object of the previous selection (writing `No previous selection set.` when empty or `Object is not a member of a group.` and looping when that first object is not in a group), and the hidden option `All` (`A`, `All`, `_ALL`) reports any objects on locked layers (`N was/were on a locked layer.` followed by `The object is on a locked layer.` per locked object), gathers the selectable unlocked groups in the current space (skipping empty, unselectable, locked-layer-only and other-space groups), writes `No groups found.` when none are found, and otherwise asks `Explode N groups? [Yes/No] <N>:` (default `No` keeps them; `Yes` explodes all `N` in one undo step and writes `N groups exploded.`). Each edit is one undo step named GROUPEDIT. The Home tab's Group Edit button and the Group submenu's Add
to Group and Remove from Group of the Edit shortcut menu start it (the last two with the option ready).

**ATTREDEF**, the Express Tools command, as AutoCAD 2021's own ATTREDEF.LSP does it (run in its console to check): `Enter name of the block
you wish to redefine:` (`Block "X" is not defined. Please try again.`), `Select objects for new Block...`, `Specify insertion base point of new
Block:`. The block is defined again from the objects, which are used up as -BLOCK uses them, and each reference of it in the space shown is put
anew at its point, scale, rotation and normal (keeping `MINSERT` array rows, columns and spacings as well as the block's annotative and paper-orientation flags): an attribute whose tag the new block has keeps its value, a new one is given the default
of its definition, one the new block lacks is dropped. As AutoCAD's does, the new references are drawn on the current layer, not that of
the old ones, and what an old reference carried (ATTEDIT's formats, extended data) is left behind; a reference on a locked layer is left
as it is, and a new block with no attribute that is not constant is refused (`New block has no attributes.`). The block is defined in the
axes of the current UCS, as -BLOCK defines it, and its base point is (0, 0, 0) with the objects moved by minus the point chosen, as
-BLOCK stores it: each new reference stands at the point of the old one, at the rotation of the old one, as AutoCAD's routine puts
it. One undo step.

**MEASUREGEOM Quick** is the option the prompt now offers beside Mode: `Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit]
<Distance>:`; Quick asks `Move cursor or [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <eXit>:` and draws, as the prompt's preview under
the cursor, the dimensions of what it is over: a line's length (beside it) with the angle it makes where another line meets it and the
distance across to a parallel line near on the cursor's side, a circle's or arc's radius, and, over nothing but inside a closed boundary (a
closed polyline of straight sides or a circle), the width and height through the cursor and the area. A click writes the reading on the
command line (`Length = 100.0000`, `Angle in XY Plane = 0°`, `Distance = 50.0000`, `Area = 6000.0000`, `Perimeter = 320.0000`);
another option goes on with that measure, Enter ends. Mode asks `Always default to quick measure behavior? [Yes/No] <No>:`, and Yes makes
MEASUREGEOM start at Quick. After each measure, MEASUREGEOM remembers the last option used as its default (`<Distance>`, `<Radius>`, `<Angle>`, `<ARea>`, `<Volume>`), `ARea` offers `eXit`, `Radius` re-prompts `Select arc or circle:` with `Object selected is not a circle or arc.` on wrong picks, `Angle` offers `<Specify vertex>`, and `Volume` measures picked points (with `Arc`/`Length`/`Undo`/`Total`) or area-bearing objects multiplied by `Specify height:` (with `Add volume`, `Subtract volume`, and `eXit`), writing fixed decimals to LUPREC places (appending `cu in` in Engineering and Architectural units). Quick is a simple version: lines, circles, arcs and the straight sides of lightweight polylines, nothing in a block or a viewport.

**CLEANSCREENON** and **CLEANSCREENOFF**, and Ctrl+0 (which switches between them), hide the ribbon, the Drawings list and the docked
[palettes](app.md#palettes-that-float-or-dock), each remembered as it was, and show them again; floating palettes, the command line and the
status bar stay. A second CLEANSCREENON keeps what the first
remembered.

### LIMITS, TIME, STATUS, FILL, QTEXT, MULTIPLE, TRACE, SKETCH, MASSPROP, MINSERT and DIMINSPECT

Each of these asks in the words AutoCAD 2021's console used for the same input (probed), and each change is one undo step.

**LIMITS** writes `Reset Model space limits:` and asks `Specify lower left corner or [ON/OFF] <0.0000,0.0000>:`, then `Specify upper
right corner <12.0000,9.0000>:`; an upper right corner not above and to the right of the lower left says `Invalid limits.` and asks
again, and Enter at either keeps the limits as they are. ON and OFF switch LIMCHECK. With LIMCHECK on, a point given to a command that
draws, inserts, moves or copies (LINE, PLINE, RECTANG, CIRCLE, ARC, ELLIPSE, POINT, POLYGON, DONUT, SPLINE, XLINE, RAY, TEXT, MTEXT,
TRACE, MLINE, REVCLOUD, INSERT, MINSERT, MOVE, COPY) outside the limits is refused with `**Outside limits` and the prompt is asked again,
whether it was clicked or typed; a point on the limit is inside, and a point that only measures or views (DIST, ZOOM, a window of a
selection) is never refused. In a layout the limits are those of its sheet, which PAGESETUP sets, so only ON and OFF work there.

**TIME** shows `Current time:`, the times of the drawing (Created and Last updated from `$TDCREATE` and `$TDUPDATE`, Total editing time
from `$TDINDWG` and the time since the drawing was opened, the user's Elapsed timer, and Next automatic save in, which is
`<disabled>` when `SAVETIME = 0`, `<no modifications yet>` until the drawing has a change not saved, and otherwise counts SAVETIME minutes down from it) in AutoCAD's columns,
a time as `Tuesday, November 17, 2026  8:34:00:000 AM` and a span as `0 days 00:09:59:999`, then asks `Enter option
[Display/ON/OFF/Reset]:` until Enter or Esc: Display shows it again, OFF and ON stop and start the elapsed timer (`Timer off.`,
`Timer on.`), Reset sets it to nought (`Timer reset to zero.`). The variables DATE, TDCREATE, TDUCREATE, TDUPDATE, TDUUPDATE, TDINDWG and
TDUSRTIMER read the current and drawing times as AutoCAD's midnight-based Julian dates (for example, `2026-01-01 00:00:00` is
`2461042.00000000`) or days to eight places (`TDCREATE = 2461362.36004630 (read only)`). A save writes the editing time and the timer into the file (`$TDINDWG`, `$TDUSRTIMER`, `$USRTIMER`) and counts on from
there, so that a drawing with 2 hours of editing in its file, worked on for 1 hour and saved, has 3 hours in it and shows them again when
it is opened.

**STATUS** writes the report: `115 objects in <file>`, the limits of the space worked in with `  (Off)` where LIMCHECK is off, what the
space uses with `**Over` on the corner outside the limits (`*Nothing*` for an empty space), what the display shows, the insertion base,
the snap resolution and the grid spacing (those of the window's SNAPUNIT and GRIDUNIT where it has them), the current space, layout,
layer, colour (`BYLAYER -- 7 (white)`), linetype, material, lineweight, elevation and thickness, `Fill on  Grid off  Ortho off  Qtext off
Snap off  Tablet off`, the object snap modes in alphabetical order (including `Gcenter` for bit 1024, and following AutoCAD 2021's formatting when bit 16384 turns running osnap off), and the free space of the disk of the drawing. The undo file size and
the memory lines of AutoCAD's report are not written: the presenter keeps no undo file and a report of the machine's memory is not part of
a drawing.

**FILL** and **QTEXT** ask `Enter mode [ON/OFF] <ON>:` and set FILLMODE and QTEXTMODE; each draws every space again. FILL off draws a
SOLID, a trace and a wide polyline by its outline, and draws nothing for hatches (solid, gradient or patterned), as in AutoCAD 2021; ours keep their extents for ZOOM Extents and ZOOM
Object, where AutoCAD 2021 is not consistent. QTEXT on draws each text, MTEXT and attribute as the box that
holds its lines, in the colour of its line, turned with it, the words and the grips kept.

A text too small to read is not left out, as AutoCAD draws it: the canvas draws a text under 5 pixels high as a solid bar of its colour,
the size of its box and never under a pixel each way, so that the lines of a sheet zoomed out to its extents still show where the words
are. The bar is the text's frame (its height from the foot of the letters that reach below the baseline to the top of the capitals, its width as the drawing's fonts measure the words, or 0.6 of the height a letter where they do not), so it is what QTEXT draws as a box, filled; a text of several lines is a bar for each line, each as wide as its own line, ragged on the right, with a gap between the lines. One of 0.2 pixels is still a pixel of its colour. A selected one is a bar
in the selection colour. Global settings keep the choice (`GlobalSettings.SmallTextAsBars`, on by default; Options › Display › Display performance, "Draw text too small to read, as bars"); the variable `SMALLTEXTBARS`
(`ON` or `OFF`, OpenCAD2D's own, with no AutoCAD counterpart) sets it, and off, a text under 3 pixels high is left out and one of 3 to 5
pixels is drawn in its letters, as before. The pictures of PNG and SVG and the masks of Python follow the canvas; a plot and a PDF are not affected, drawing every text in its letters.

**MULTIPLE** asks `Enter command name to repeat:` and starts that command again each time it ends, with the command's own prompts, until
Esc. Pressing Enter with no input at `Enter command name to repeat:` echoes `MULTIPLE` and asks the prompt again, matching AutoCAD 2021. A name that is no command (or is currently undefined via `UNDEFINE` without a leading dot) strips leading `_`/`.` prefixes and says `Unknown command "FOO".  Press F1 for help.`; a command that ends having asked nothing (REGEN), or by an
error, ends the repetition.

**SCRIPT, RSCRIPT, DELAY, RESUME, UNDEFINE, REDEFINE and REINIT.** `SCRIPT` opens the Select Script File dialog (`GETFILED`) when `FILEDIA = 1` interactively and a window is attached, falling back to `Enter script file name:` when `FILEDIA = 0`, inside a script/AutoLISP/program call, or headless (a `.scr` file dropped on the window runs at once, with no dialog); a missing file appends `.scr` unless already ending in `.scr` and writes `"<name>": Can't find file.`. When a script encounters an error or refusal, it pauses silently (preserving remaining inline tokens and lines) so `RESUME` — or transparent `'RESUME` inside an interrupted command — continues from that point (`RESUME` is silent when no script is paused). `RSCRIPT` restarts the current or most recently run script from line 1 (writing `*Invalid*` if no script has run yet), and `DELAY` prompts `Enter delay time (in milliseconds):` accepting `0` to `32767` (refusing other values with `Requires an integer between 0 and 32767.` and exiting on empty Enter). `UNDEFINE` and `REDEFINE` prompt `Enter command name:` to disable or restore a built-in command or system variable by exact name (refusing aliases and unknown names with `Unknown command name.`); once undefined, plain or `_`-prefixed invocations yield to any `(defun c:...)` command or fail as `Unknown command`, whereas a leading `.` (`.LINE`, `._LINE`, `_.LINE`) bypasses `UNDEFINE` and preserves `.` in `LastCommandName` so pressing Enter repeats `.LINE`. Commands refused on startup (such as `MSPACE`, `PSPACE`, `VPSCALE`, `MVIEW` or `VPCLIP` in the Model tab) leave the previous `LastCommandName` intact. `REINIT` and the `RE-INIT` system variable (`0` to `31`, always reading back as `0`) reload command aliases from `acad.pgp` when bit 16 is set. The app reads the file at start, for every drawing it opens, and `REINIT` reads it again into every drawing open, as AutoCAD's does for the session. The files are the first `acad.pgp` of the support folders (Options › Files › Support File Search Path; the drawing's own folder is not looked in) and `%AppData%\OpenCAD2D\acad.pgp` beside the settings, read over it; an alias they hold wins over the same alias in the Shortcuts window, stays when the settings are applied again, and is taken back by the next `REINIT` where the files no longer hold it (an alias it replaced is as it was). The Shortcuts window, which ALIASEDIT opens, writes the aliases changed there back into `%AppData%\OpenCAD2D\acad.pgp`, the only file the app writes, when Apply or OK is pressed (see [Command Aliases and Keys](app.md#the-categories)). `REINIT` is silent when no `acad.pgp` is found or the file cannot be read, and no Re-initialization dialog is shown. A session with no window (a script, the MCP server) reads only the file of a support folder it was given. An alias of acad.pgp for a command a plugin adds later is not set until the next `REINIT`.

**TRACE** asks `Specify trace width <0.0500>:` (nought is a line; below nought is `Value must be positive.`; the width is kept as
`$TRACEWID` and offered next time), `Specify start point:` and `Specify next point:` until Enter. Each segment is a filled
four-cornered area of the width given and two segments meet in a mitre, as AutoCAD's: a trace of width 3 from (0, 0) to (100, 0) to
(100, 50) is two solids, the first with corners (0, 1.5), (0, -1.5), (98.5, 1.5) and (101.5, -1.5), the second with (98.5, 1.5), (101.5, -1.5),
(98.5, 50) and (101.5, 50); the ends of the path are cut square, and two segments that double back are cut square too, there being no
mitre. AutoCAD writes TRACE entities; the presenter writes SOLIDs with the same four corners, which the library reads, draws and
keeps as that shape.

**SKETCH** writes `Type = Lines  Increment = 0.1000  Tolerance = 0.5000` and asks `Specify sketch or [Type/Increment/toLerance]:`. Type
asks `Enter sketch type [Lines/Polyline/Spline] <Lines>:` (SKPOLY 0, 1 or 2), Increment `Specify sketch increment <0.1000>:` (the least length
of a piece, SKETCHINC; nought or less is `Value must be positive.`), toLerance `Specify spline fit tolerance <0.5000>:` (SKTOLERANCE, 0 to 1;
others `Requires a value between 0 and 1.`). A point given puts the pen down at the current elevation (or snapped Z): the cursor then records a point each time it has moved the
increment from the last one, and Enter lifts the pen, making the stroke as a LINE for each piece, as one polyline or as one spline through
the points; Enter with the pen up before sketching asks `Specify sketch:` and a second Enter exits with `Nothing recorded.` (ending after lifting the pen with nothing recorded also writes `Nothing recorded.`). When invoked from AutoLISP `(command "_.SKETCH" ...)`, SKETCH uses AutoCAD's classic `Record increment <...>` and `Sketch.  Pen eXit Quit Record Erase Connect .` prompts. AutoCAD lifts the pen with a click; here a click feeds a point like a move, so Enter lifts it. The
tolerance (`SKTOLERANCE`, 0.5 by default) is kept for the session and passed as the spline fit tolerance when fitting the points;
if a spline cannot be fitted through the recorded points, SKETCH writes `*Invalid* The spline cannot be made through those points.`
and leaves no entity for that stroke. The command's strokes are one undo step.

**MASSPROP** asks `Select objects:` and writes AutoCAD's report for the selected regions coplanar with the first selected region, ignoring regions on other planes with `N region(s) ignored.`. For regions flat on the XY plane (`Z = 0`), it writes the area and
perimeter (holes taken away from the area, added to the perimeter), the 2D bounding box, the 2D centroid, the moments of inertia and the
product of inertia about the origin (AutoCAD's product is the integral of x times y with its sign changed: -6 250 000.0000 for a rectangle
100 by 50 from the origin), the radii of gyration, and the principal moments I and J about the centroid with the directions of their axes
(I along the axis between -45 and 45 degrees, J a quarter turn after it); for coplanar regions on any other plane (`Z != 0` or tilted), it writes area, perimeter, 3D bounding box (`X`, `Y`, `Z`) and 3D centroid (`X`, `Y`, `Z`) without 2D moments, matching AutoCAD 2021. A rectangle 100 by 50 gives area 5 000, perimeter 300, moments
4 166 666.6667 and 16 666 666.6667, I 1 041 666.6667 along [1.0000 0.0000] and J 4 166 666.6667 along [0.0000 1.0000]. The integrals
are taken round the boundary by Gauss-Legendre quadrature in pieces of 30 degrees, so a disc is exact to about 1E-12. `Nothing selected.`
and `No solids or regions selected.` are AutoCAD's words. Then `Write analysis to a file? [Yes/No] <N>:`; Yes asks `Enter file name
<plan.mpr>:` (the drawing's folder and name) and writes the .mpr text as AutoCAD writes it, with its trailing spaces and line ends. The 3D
solids MASSPROP also takes are not part of the presenter.

**MINSERT** asks `Enter block name or [?]:` (`?` prompting `Enter block(s) to list <*>:`, listing user blocks and ending the command as `-INSERT ?` does), the insertion point, scale factors and rotation as INSERT asks them, then `Enter number of
rows (---) <1>:`, `Enter number of columns (|||) <1>:`, `Enter distance between rows or specify unit cell (---):` and `Specify distance between
columns (|||):`. A unit cell given by two corners gives both distances at once, with one row or one column its distance is not asked, and
a negative distance lays the array the other way. It makes one MINSERT entity (`DxfMInsertBlock`) that draws, picks and plots as the block at
each cell, saved and read in DXF and DWG. A block with attributes is placed too: its values are asked once, after the distances
(`Enter attribute values`), and belong to the whole array, as AutoCAD 2021's MINSERT asks them. The corners of a unit cell, like the
opposite corner INSERT takes for its scale, are measured along the UCS axes. EXPLODE rejects a MINSERT (`1 was minserted.`) and, when `EXPLMODE` is `0`, non-uniformly or negatively scaled block references (`1 was not uniformly and positively scaled.`, while allowing equal absolute factors with positive product such as `(-2, -2, 2)`) during selection (writing `None found.` on Enter if nothing else remains), accepts non-explodable blocks (`280 = 0`, reporting `N could not be exploded.` after Enter) and `ELLIPSE`, `SPLINE`, `RAY`, `XLINE` and `TOLERANCE` (`Cannot explode <TYPE>` after Enter), refuses solid or gradient hatches with `Cannot explode HATCH`, writes `Exploding this polyline has lost width information.` and `The UNDO command will restore it.` for each exploded wide polyline, and writes `Hatch boundary associativity removed.` when exploding an associative hatch. **XPLODE** (`Select objects to XPlode.`, reporting `N objects found.` / `N objects found. M invalid.`) asks `XPlode Individually/<Globally>:` when more than one valid object is chosen and `Enter an option [All/Color/LAyer/LType/LWeight/Inherit from parent block/Explode] <Explode>:`, supporting `All`, `Color` (ACI `1`–`255`, standard names, `BYLAYER`, `BYBLOCK`; `Truecolor` asks `Red,Green,Blue:` while direct `R,G,B` at `New Color` is refused with `A color number or standard color name is required.`; `COlorbook` asks `Enter Color Book name:` and reports `Color book not found.`, with Enter returning to `New Color` rather than looping forever), `LAyer`, `LType` (`Enter new linetype name for exploded objects <...> :`), `LWeight` (showing `<ByLayer>`/`<ByBlock>` for `CELWEIGHT` `-1`/`-2` and `<>` for numeric or `Default` `CELWEIGHT`, with Enter keeping `CELWEIGHT`), `Inherit from parent block` (inheriting parent layer for layer-`0` pieces and parent colour for `BYBLOCK` pieces), and `Explode`, while honouring `280 = 0` (`Cannot explode that block.`) and `EXPLMODE = 0` (writing `The object is not uniformly and positively scaled.`, `None found.`, and looping at `Select object:` once per blocked insert until Enter without exploding picks; when more than one non-uniform insert is selected with nothing exploded, OpenCAD2D omits AutoCAD 2021's `Objects exploded.` line between the retry loops—a known parked difference), all in one undo step.

`BREAKATPOINT` (and `BREAK` with `@` at the second point) splits a closed `LWPOLYLINE` or 2D heavy `POLYLINE` at the break point and its
start vertex into two open polylines (leaving it unchanged quietly at vertex 0, and refusing a closed periodic `SPLINE` with
`Cannot break a closed, periodic curve at only one point.`). `JOIN` asks `Select source object or multiple objects to join at once:` and, once something is picked, `Select objects to join:`, as AutoCAD 2021 does. `JOIN` supports both multi-object selection and single-source mode after picking one object + Enter: unsupported sources re-prompt `Line, open polyline, arc, elliptical arc, or open spline expected.  Select a supported object:`, `ARC` and open `ELLIPSE` prompt `Select arcs / elliptical arcs to join to source or [cLose]:` (`cLose` converts an arc to a circle with `Arc converted to a circle.` or closes an ellipse while preserving its start parameter with `Ellipse successfully closed.`), `LINE` prompts `Select lines to join to source:` (collinear only), polylines prompt `Select objects to join to source:` (`N segments added to polyline`), and splines prompt `Select any open curves to join to source:`. `JOIN` prompts `Combined arc segments form a circle.  Convert to circle? [Yes/No] <Yes>:`
when concentric coplanar circular arcs cover 360 degrees (`N arcs joined and converted to circle` on Yes, untouched on No), exits quietly when Enter ends the single-source prompt with nothing selected, combines joined and discarded counts on one line (`..., N object(s) discarded from the operation`), reports `0 objects joined, N object(s) discarded from the operation` when
nothing joins in multi-object mode, and reports `N elliptical arcs joined into 1 arc` when joining elliptical arcs.

**DIMINSPECT** picks the dimensions (`Select dimensions:`; those selected before are taken) and shows the Inspection Dimension dialog (the
window's `DimInspectWindow`; with none listening it says to use -DIMINSPECT): Shape (Round, Angular, None), Label and Inspection rate, OK
and, where a dimension has an inspection, Remove Inspection. **-DIMINSPECT** asks `Add inspection data or [Remove] <Add>:`, `Select
dimensions:`, `Enter shape option [Round/Angular/None] <Round>:`, `Enter label data or <None>:` and `Enter inspection rate <100%>:`; Remove
takes the inspection out and says `1 of inspection removed`. The data is kept as AutoCAD keeps it, in the extended data of the application
`ACAD_DSTYLE_DIMINSPECT` (1070 396 and the rate as typed, 1070 395 and the label, 1070 394 and the flags, 1070 393 and 1; the flags are 1, 2
or 4 for round, angular or none, plus 32, and 16 where a label was typed; Enter at the label keeps the label a dimension had and shows none,
as AutoCAD does), and the dimension is drawn again with it: the label, the words and the rate side by side with a gap (DIMGAP) either side,
in a frame the height of the words and two gaps whose ends are semicircles or points, with a dividing line after the label and before the
rate, the whole centred where the words stood and the dimension line cut where the frame ends. The rate is any words (`50`, `100%`); AutoCAD
takes any.

### Annotation commands

DIMOVERRIDE (DOV, DIMOVER) asks as AutoCAD 2021's does (probed in its console): "Enter dimension variable name to override
or [Clear overrides]:", then "Enter new value for dimension variable <current>:" for each name, "Enter dimension variable name
to override:" after the first, Enter, and "Select objects:". The current value is the drawing's own, to four places: DIMSCALE
`<1.0000>`, a flag `<On>` or `<Off>`, a whole number `<0>`, a colour `<BYBLOCK>`, an arrowhead `<ClosedFilled>`. A name AutoCAD
does not know says `Variable "XYZ" not found.`, and so do the variables of R2007 and after (DIMJOGANG, DIMLTYPE, DIMLTEX1,
DIMLTEX2, DIMFXL, DIMFXLON, DIMTFILL, DIMTFILLCLR, DIMARCSYM); a whole number out of its range says `Requires an integer
between 0 and 4.` (DIMTAD 7), a strictly positive size (`DIMTXT`, `DIMTFAC`, `DIMALTF`) at or below nought `Value must be positive and nonzero.`, `DIMLFAC` at nought `Value must be nonzero.`, a non-negative size (`DIMSCALE`, `DIMASZ`, `DIMEXO`, `DIMEXE`, `DIMDLE`, `DIMDLI`, `DIMTSZ`, `DIMRND`, `DIMALTRND`) below nought `Value must be positive.`, a flag that is neither On nor Off `Invalid option
keyword.`, and each asks again (while typing those real dimension variables at `SETVAR` or directly refuses out-of-range values with `Cannot set <NAME> to that value.`, and setting `DIMADEC` to `-1` resolves immediately to the drawing's current `DIMDEC` so both `getvar` and styles saved afterwards via `-DIMSTYLE Save` store that resolved precision). The values are written one at a time in the order of their groups as overrides of the dimension
style on the dimensions, leaders and feature control frames selected, each dimension drawn anew, one undo step: DIMTAD 0 and
DIMSCALE 2 typed in that order give a linear dimension of the overrides `40 77`, and its words 5 high where they were 2.5.
Clear overrides takes every override of the objects selected away, as `SetFromStyle` does; objects of another kind are left
alone. Enter at a value accepts the value shown and writes it as the override on the selected objects (recording a DIMOVERRIDE undo step, as AutoCAD 2021 does).

-DIMSTYLE writes the current style and its overrides, as AutoCAD 2021 does (probed in its console): `Current dimension style:
ISO-25   Annotative: No`, then, where the dimension variables of the drawing differ from the style's own, `Current dimension
overrides:` and one line for each, ` DIMTXT      5.0000` (the name set in twelve places, the value as LIST writes it). It then
asks `Enter a dimension style option [ANnotative/Save/Restore/STatus/Variables/Apply/?] <Restore>:`. Save asks `Enter name for
new dimension style or [?]:` and keeps the variables, overrides and all, as a style that becomes the current one, with no
override left; a name the drawing has asks `That name is already in use, redefine it? <N>:` (Y redefines it, the dimensions drawn
in it drawn again) and a name with a character a style cannot hold says `Invalid style name.`. A name may hold `$`: the name of a
child style (below) saves that style and leaves its parent current. ANnotative asks `Create annotative
dimension style [Yes/No] <Yes>:` and then the name, as Save, and asks the option again. Restore asks `Enter a dimension style
name, [?] or <select dimension>:`: a name makes that style current (a child style makes its parent current, with the child's
values as overrides) (`Unknown dimension style.` for one the drawing has not),
`~<style>` prints a two-column comparison between that style and the current settings in DIMSTYLE DXF group-code order (or ` No Differences.` when identical, `Unknown dimension style.` when missing, `Invalid style name.` when malformed) and re-prompts, an invalid style name writes `Invalid style name.` and re-prompts, and
Enter asks `Select dimension:`, whose style (the parent of a child style: `MyStyle` of `MyStyle$0` where the drawing has
`MyStyle`; `MyStyle$1` and `A$B` are styles of their own) and overrides become the current ones. STatus lists DIMASO, DIMSTYLE and every
variable with its value and what it is (`DIMASZ      2.5000               Arrow size`); Variables lists those of a style the same
way (also supporting `~<style>` comparison and invalid-name re-prompting before exiting on an unknown style name), or, with Enter and a dimension picked, `Dimension style: ISO-25` and the overrides the dimension holds. Apply, and
DIMUPDATE (the Update of the Annotate tab), ask `Select objects:` and give the current style and the overrides to the
dimensions, leaders and feature control frames selected, each drawn anew, one undo step: with DIMTXT 6 set over a style of 2.5, a
dimension selected has its words 6 high, and the overrides it holds are the variables that differ from the style. ? asks `Enter
dimension style(s) to list <*>:` and lists every style that matches, child styles included, an annotative one marked. DIMALTMZF, DIMALTMZS, DIMMZF and
DIMMZS, which AutoCAD lists, are not kept by the library and are not listed.

Child styles work as in AutoCAD 2021 (measured in its console). A style whose name is the current style's with `$0`, `$2`,
`$3`, `$4`, `$6` or `$7` after it is used for one kind of new dimension: `$0` linear, aligned, rotated and arc length (QDIM,
DIM, DIMBASELINE and DIMCONTINUE too), `$2` angular, `$3` diameter, `$4` radius and jogged radius, `$6` ordinate and `$7`
LEADER and QLEADER. With ABC current, its text 2.5 high, and ABC$0 of 7, DIMLINEAR writes a dimension of ABC$0 with text 7
high, while the current style stays ABC; a kind with no child takes ABC. A dimension variable set over ABC (DIMASZ 4) is
set over the child too and written as the dimension's override; one left as ABC has it takes the child's value, DIMSCALE
included. The preview shows the child's values, and `-DIMSTYLE Apply` and DIMUPDATE give each object the child of its kind.
A tolerance, a dimensional constraint and DIMCENTER take the current style. An entity made by entmake, or one naming a
style outright, keeps the name given.

The style a dimension is drawn in decides whether it is annotative: with ABC annotative and ABC$0 not, DIMLINEAR at 1:50
draws text 7 high (ABC$0's) at full size; with ABC$0 annotative and ABC not, text of 2.5 is drawn 125 high. The lists of
styles to choose from (the dimension style boxes, Properties) leave child styles out; a
dimension, leader or tolerance drawn in one shows its name in them. `A$B`, `ABC$1` and `ABC$0` with no ABC are styles of
their own and are listed. `-DIMSTYLE ?` lists every name, the children too, as AutoCAD 2021 does.

The Dimension Style Manager lists a child style indented beneath its parent, named by its kind: Linear ($0), Angular ($2),
Diameter ($3), Radial ($4), Ordinate ($6) and Leader ($7). Modify, Delete and Rename act on the child itself; a child can
be renamed only into a style of its own (names with `$` are refused), and renaming a parent leaves its children behind, as
`-RENAME` does in AutoCAD. Set Current
makes the parent current with the child's values as overrides, as `-DIMSTYLE Restore` of the child does; New starts from
the parent. Styles in use lists a child only where something is drawn in it.

A DXF of R12 is brought to AutoCAD 2018 as it is opened (see [Drawings of R12](app.md#drawings-of-r12)), so that
DIMARC, DIMJOGGED, LEADER and multileaders work in it. A drawing still of R12, one that could not be converted or one a
host gives to `CadDocument.From`, is dimensioned as any other (DIMLINEAR under a restored style draws in it). It has no
dictionary, so its dimensions are tied to no object (DIMREASSOCIATE says so), and DIMARC, DIMJOGGED, LEADER and
multileaders are refused, the format having none of them. A drawing older than R2000 that leaves MEASUREMENT out, or a file with no header, reads it
as 0, as AutoCAD 2021 reads it: CENTER loaded into one has dashes of 1.25, not 31.75, and a hatch pattern is the inch one.
MEASUREMENT is not written into its header. The dimension variables the header of a drawing older than R2000 leaves out
are AutoCAD 2021's own (measured): an R12 file of LINEs alone reads DIMTXT and DIMASZ 0.18, DIMZIN 0 and the style
Standard, and those that differ from the metric ones are written into its header. A DXF of R12, or one with no version,
written without the HEADER or BLOCKS section, the LTYPE, LAYER, STYLE, APPID or DIMSTYLE table, or the dimension style
Standard is given them when it is opened, recovered or taken as a template.

The Override of the Dimension Style Manager sets overrides of the current style, as AutoCAD's does: with no dimension selected, OK writes
the variables that were changed into the drawing's dimension variables (what typing DIMTXT 7 does), and the dimensions drawn next take
them; the style itself is kept (the current style's DIMTXT 2.5 stays 2.5 while the header's is 7). The variables of the header that
differ from the current style's are the overrides in force: the Manager lists `<style overrides>` under the current style while there
are any, selecting it describes them ("DIMTXT 7 (style 2.5)"), and making another style current in the Manager while they are in force says "Setting another style current will discard your style overrides."
first, OK discarding them with the change and Cancel keeping them. Picking another style from the ribbon's Dimension Style box discards active overrides and switches directly without asking, matching AutoCAD 2021's `-DIMSTYLE Restore` (the console cannot measure AutoCAD's ribbon UI directly). With dimensions selected, picking a style in the ribbon restyles only the selected dimensions and leaves `$DIMSTYLE` and
its overrides untouched. With dimensions
selected, OK still writes the overrides into each of them, as DIMOVERRIDE does.

On the `<style overrides>` row itself, **Modify...** opens the Override dialog of the current style (its OK changes the overrides in
force and no dimension of the drawing), **Delete** of the row's menu takes the overrides away, the dimension variables given the
current style's values again, and **Rename** saves them to a new style, "Copy of ISO-25" offered: the current style's values with
the overrides over them, made current, as one undo step. **Save to current style** of the row's menu writes the overrides into
the current style: the dimensions drawn in it are drawn again and no override is left (DIMTXT 7 over ISO-25 makes ISO-25's
text height 7).

**Apply** of the Text Style dialog keeps a style's "Match text orientation to layout" mark, which the dialog does not show (`-STYLE` asks it).

While a style dialog, BATTMAN or FIND is open, work sent from another program (Remote, MCP, a Python tool) is refused as it is during a DCL dialog, "OpenCAD2D is busy: a dialog is open in the app. Close it and try again.", so that it cannot join the dialog's step. The Override of the Dimension Style Manager opens on the values in force, the overrides set before included, and counts only the dimensions among the objects selected.

The Text Style dialog, the Dimension Style Manager, the Multileader Style Manager and the Table Style dialog are each one undo step,
as AutoCAD's U takes back all a style dialog did: New, Apply, Set current and Apply again in the Text Style dialog are one U, named
STYLE, and Apply followed by Cancel keeps what was applied as that one step. A failed edit in the dialog (a name the drawing refuses)
is taken back alone and the dialog goes on. The New of the Multileader Style Manager starts from the style chosen under Start with; with none, from the current style,
and in a drawing with no multileader style from the Standard AutoCAD 2021 gives such a drawing (text and arrowheads 4 in
millimetres, 0.18 in inches). The New of the Multileader Style Manager and of the Table Style dialog adds its style when
the Modify dialog over it is closed with OK, one step with the settings made there; Cancel there adds no style. A name a style dialog
refuses is said in a sentence, with no .NET "Parameter name" under it. The Width factor of a text style is from 0.01 to 100 ("Invalid
Width Factor, please enter a new value." otherwise; a style that has a width outside that keeps it). A text height of nought or less in the
Enhanced Attribute Editor is refused in the dialog's foot, "Text height must be set to a positive value.", and so is it in the Edit
Attribute of the Block Attribute Manager.

The sample dimensions of the Dimension Style Manager's preview (and of the New and Modify dialogs and the Purge
dialog's preview of a style) are drawn as many times bigger as the style's overall scale says, as AutoCAD's are, DIMSCALE 0
taken for 1: the part is 32 by 20 at DIMSCALE 1 and 800 by 500 at DIMSCALE 25, its words reading `800` and `R300`, so that a
style of scale 25 with words and arrowheads 2.5 looks as it does at scale 1, not as huge words over a small part.

Each tab of the dimension style dialogs has a sample of its own for the preview (`CadDimStyleEditor.Sample` with a
`CadDimSampleKind`), and each sample is made of entities, not of dimensions: its dimensions are drawn by the builders the DIM
commands use, the entities of each dimension's block are copied into model space with a handle of their own, and the dimension is
erased, so that the display list names the part an item belongs to (`CadStyleSample.PartOf`). The Overview (the Manager's and
Purge's) is the picture `Samples` draws, item for item. Lines shows a baseline pair across the part, 20 and 32 long, the second
line DIMDLI above the first (3.75 at DIMSCALE 1, 93.75 at 25); Symbols and arrows a linear 32, a circle of 10 with its radius and
centre mark, an arc of 90 degrees with its arc length dimension, a jogged radius and a leader drawn with DIMLDRBLK's arrowhead
(the radius is drawn without DIMTOFL's line through the circle, so that the centre mark of DIMCEN shows); Text a linear 32 and a
vertical 20 on the left of the part; Fit a wide dimension, a narrow one (5, over a slot, its arrowheads outside) and a 32 whose words
were put by hand to the right of its line; the units tabs 28.375 and an angle of 37.5 degrees. The dimension line of a dimension is
drawn as two parts, the half from the first extension line to the middle and the half from the middle to the second, and a line that
runs whole across the middle is both. The extension line a style leaves out is not in the sample (it is given by `Measures` as the
ghost of where it would be), and the words of a style that fills behind them are the parts `Text` and `TextFill`, one entity.
`CadDimStyleEditor.PartsOf(key)` names the parts a field sets by the variable the dialog shows beside it (`DIMEXE` sets both
extension lines, `DIMASZ` the arrowheads, `DIMSCALE`, Annotative and `DIMUPT` none), `KeysOf(part)` the keys that set a part, in the
order of the dialog, and `Measures(sample, values, key)` the distance a field sets as a callout on the sample's own points: DIMEXE
is 1.25 from the dimension line along the first extension line (31.25 at DIMSCALE 25), DIMEXO 0.625 from the origin, DIMASZ 2.5
along the second arrowhead from its tip, DIMGAP 0.625 from the dimension line to the words (Text tab), the label `DIMEXE = 1.25`
being the value as the field shows it. The multileader's preview is made the same way (`CadMLeaderStyleEditor.PreviewSample`): the
multileader is broken into the entities it draws as, in the order the library gives them (the words or the block, the landing, each
leader line and its arrowhead), and `PartsOf`, `KeysOf` and `Measures` say what each setting sets: ArrowSize 2.5, LandingDistance 8
and LandingGap 2 at the default style, the words from x 25 past a landing from (15, 10) to (23, 10).

The previews of the dimension style dialogs (New, Modify and Override, one window), of the Dimension Style Manager and of the
multileader style dialogs are drawn at the real size of their frame and the real scale of the display, so that they stay sharp at
150 %: the canvas's own renderer draws the sample into a picture of as many device pixels as the frame has, every line at least
1.5 device-independent pixels wide, and draws it again as the dialog is resized or the screen's scale changes. The New, Modify and
Override dialog is 860 by 660 and the Modify Multileader Style dialog 960 by 660 (they were 800 by 640); both can be resized from
the grip at the corner and never get smaller. The multileader dialog's preview is 432 wide and about 300 high at that size and grows
with the window; the dimension style dialog's is 300 wide and about 190 high, at the top right, and stays that size (see below). A toolbar in the preview's title row has Fit (a double click on the preview does the same), the zoom in percent of Fit
and two swatches for the ground, black or white (kept until the app closes); the wheel zooms about the pointer by 1.2 a notch, and
a change of a value keeps the zoom you chose unless what the sample draws grows or shrinks by more than a fifth, or the tab changes.

The New, Modify and Override dimension style dialog sets each tab in group boxes as AutoCAD 2021 does, each a 1 px bordered box with
its title in the top line: the left column's boxes beside the preview, the right column's boxes under it (Arc length symbol, Radius jog
dimension, Text alignment, Scale for dimension features, Fine tuning, Angular dimensions, Placement), and on the Lines tab the
Extension lines across the width in two columns of their own. The two Suppress pairs sit on one row each ("Suppress: [ ] Dim line 1
[ ] Dim line 2", "Suppress: [ ] Ext line 1 [ ] Ext line 2"), the variables of both beside the caption. A list of the right column,
and the two long lists of the Fit tab, sit under their labels at the width of their box, where the width beside the label would cut
their words. The Description spans the width under the boxes, and a tab too tall for the window scrolls. The groups come from
`DimStyleEditViewModel.GroupsOf`, `LeftGroups`, `RightGroups` and `WideGroups`; `Fields` still lists a tab's fields flat, a group's
title before its fields.

The preview is linked to the fields. The field under the pointer, else the one with the keyboard focus, is the field active: the
parts it sets are drawn in the accent (#3D9BFF on black, #0A6BD6 on white) and the rest faded to a third, and a distance it sets
is measured on the sample as a callout 18 pixels off the part: DIMEXE reads DIMEXE = 1.25 along the first extension line, and
where the callout is under 16 pixels long a magnifier (x4, x8 under 6 pixels) shows the region drawn again at that zoom in the
corner with least drawn under it. A field that sets no part (DIMSCALE, Annotative, DIMUPT, the break size) says so in a chip, as
Every part · DIMSCALE = 1; a formatting field of the units and tolerance tabs puts a chip over the words it sets with the value
and the result (DIMDEC = 0.00 · 28,38); a part the style leaves out (DIMSE1 on, no fill, no landing) is drawn as a dashed ghost
of where it would be with the chip Suppressed. The multileader's callouts are labelled in the field's own words (Landing gap = 2).
It works the other way too: the part under the pointer (within 6 pixels) lights with a halo and a tooltip names it and the
variables that set it (Arrowhead 2 · DIMBLK2, DIMASZ, DIMCLRD, DIMLWD, DIMATFIT · click to edit, those of the tab shown first),
the rows of the tab that set it get an accent bar and a ground, and a tab that holds others shows a dot on its chip; a click goes
to the first of them on the tab shown, else the first in tab order, switching the tab, focusing the box and scrolling it into
view. In the Managers the tooltip names the part and nothing else.

The Modify Table Style dialog (940 by 660, resizable) has the same links, in its own two previews, both WPF vectors on white
paper and drawn to scale (`TableStylePreview` in `OpenCAD2D.Wpf`): the table, five columns of 25 mm, a title, a
header and three rows of data as tall as their text with the margins (4.5 high words and margins of 1.5 make a row 9 high, the
table 125 by 47, 2.5 pixels to a millimetre in 330 by 240), and, under the Cell styles box, one row of the cell style picked in
three columns (7.2 pixels to a millimetre in 560 by 120). The words are drawn at their text height times that scale, 11 pixels
for 4.5 in the table and 32 in the cell style preview, not clamped. The setting under the pointer, else the one with the focus,
lights what it sets in the rows of the cell style picked and fades the rest: the words for Alignment (with a dot in each cell at
its point), Format, the margins and the text settings, the fill for Fill color (a dashed ghost and the chip Suppressed where there
is none), the lines for the lineweight and colour (those of the border button pressed last, else all) and, while the pointer rests
on a border button, the lines it would give (dashed for No Border), and every row for the table direction with a chip naming it.
The two margins and the text height are measured in place, `Horizontal margin = 1.5` from the cell's left edge (its right edge
for words set right, with the chip "words centred" for centred ones), `Vertical margin = 1.5` from its top (bottom) edge and `Text
height = 4.5` beside the words, the label in a chip under the table; a margin under 16 pixels long in the table preview also gets
the magnifier (x4, x8 under 6 pixels). The pointer works the other way: over a row of the table it lights the row and a tooltip
names its cell style (`Header · cell style`), and a click picks it in the Cell styles box; over the words, a line or the fill in
the cell style preview it lights that part, the rows of the settings that set it get an accent bar and ground, and a click goes to
the first of the tab shown, else the first in tab order (Alignment on General, Text style on Text, Lineweight on Borders),
switching the tab and focusing the box. The table preview is always white, as paper prints, with no ground to switch. The boxes of
the margins and the height are committed when they lose the focus, so their previews follow a value once it is entered.
TEXTALIGN (TA) keeps AutoCAD's settings: "Current settings: Align = Left, Spacing Mode = Current Vertical" and "Select text
objects to align [alIgnment/Options]:". alIgnment asks "Select alignment direction [Left/Center/Right/TL/TC/TR/ML/MC/MR/BL/BC/BR]
<Left>:", Options "Enter an option [Distribute/Set spacing/current Vertical/current Horizontal] <current Vertical>:" (Set spacing
asks "Set spacing <0.000000>:"). After the TEXT and MTEXT are selected (others are filtered out, `1 was filtered out.`),
"Select text object to align to [Point]:" takes the text they line up with, or Point two points that give a line ("Pick first
point", "Pick second point or [Options]:"). The texts move by the boxes they are drawn in: Left, Center and Right line up an
edge or the middle across, the two-letter ones a corner or the middle of a side. Current Vertical keeps each text's height and
moves it across, so that its edge lies on the text picked or on the line; Current Horizontal keeps its place along and moves it
up or down; Set spacing stacks them a gap apart above and below the text picked, which stays; Distribute spaces them evenly
between the top one and the bottom one. A line within a degree of the way the texts cannot reach (a level one with Current
Vertical) says `The base line is near horizontal or vertical, aligned texts may be out of available area, alignment is
discarded.` and moves nothing. Three texts 5 high at (0, 0), (10, 20) and (30, 50) lined up on the left edge of the first have
that edge in common. The settings stay for the next run in the same window; the Left, Center and Right alignments stand at
the middle of the box when the texts move up or down. Along a line of two points (Point), AutoCAD 2021 puts Left on the top
left corner of each box and Right on its top right corner, as TL and TR, and Center on its middle, as MC: three texts 2.5
high at (10, 10), (60, 25) and (30, 50) taken to a line of slope 1/2 through (30, 50) under Left have their left edges at
-45, -15 and 35, where it stands at 12.5, 27.5 and 52.5. Set spacing and Distribute along a line, whatever way it runs (a
level or an upright one too: they are not discarded), put the texts in the order their corners stand along it from its first
point, the first corner on that point. Each next corner stands far enough on along the line that the two boxes are the spacing
apart measured along it, across (the width of the box before it, or of the one after under TR and the other right-hand corners,
over the line's cosine) or up (the height over its sine), whichever is the less; Distribute puts the last corner on the second
point and gives every two boxes the one gap that takes it there. Texts 2.5 high, AA, CCCCCC, DDDD and BBB (1.67, 14.17, 9.17
and 6.67 wide), taken along the line from (30, 50) to (130, 100) under TL with a spacing of 3, come in the order AA, CCCCCC,
DDDD, BBB with their corners 4.863, 8.59 and 8.59 apart along it, and under Distribute with a gap of 32.92 between each two.

MLEADEREDIT (MLE), AIMLEADEREDITADD and AIMLEADEREDITREMOVE take "Select a multileader:" (looping with `Object selected
was not a multileader.` or `1 was on a locked layer.` until an unlocked multileader is picked or Enter ends). MLEADEREDIT
and AIMLEADEREDITADD then ask "Specify leader arrowhead location or [Remove leaders]:", each point adding a leader line whose
arrowhead stands on the multileader's plane (`DxfMLeader.AddLeaderLine`), Enter ending; AIMLEADEREDITREMOVE and Remove
leaders ask "Specify leaders to remove or [Add leaders]:" and take the leader line nearest the point within the pick aperture
away (`Object selected was not a multileader.` where none is), keeping the last line of a multileader (`A multileader keeps at least one leader
line.`). Each change is a step
of the one undo step; on an annotative multileader the line is added or taken out in the context of every scale it is shown at, as
AutoCAD 2021 does it, not in the record alone. An arrowhead on the far side of one line of words (right of them, where the leaders
meet them on their left) makes a leader of its own, measured in the fonts the presenter reads: its dogleg runs against x and ends a
gap past the right end of their ink, the landing a dogleg further on, 234.6589 at 1:50 and 319.3179 at 1:100 for "HELLO" of arial.ttf
0.18 high with a landing of 150 (the words 0.79318 wide for 0.18); where the font is not read the line goes to the first leader.
MLEADERALIGN (MLA) takes "Select multileaders:" (accepting MText, Block and Content=None multileaders, and reporting filtered
objects as `1 was filtered out` / `2 were filtered out` without a trailing period), writes "Current mode: Use current spacing"
once after selection and asks "Select multileader to align to or [Options]:" (re-prompting silently on invalid picks) and
"Specify direction:": the content of each moves with its landing, the
arrowheads staying, so that the left middle of its box (the words' box widened by the landing gap each side, the middle of
its first line; a block's extents, their middle; or a zero-size box at the dogleg end for Content=None) lies on the line through
that of the one picked along the direction, which
is taken from there, whichever side the leaders are on. The words are measured in the drawing's fonts. Options asks "Enter an option [Distribute/make leader segments Parallel/specify
Spacing/Use current spacing] <Use current spacing>:" (the default shows as `make segments Parallel` or `specify Spacing`
once chosen); the mode is kept for the next run and written at the start of the next run as `Current mode: Distribute`,
`Make leader lines parallel`, `Spacing: 20.000000` or `Use current spacing`. Use current spacing keeps each content's place
along the line. specify Spacing ("Specify spacing <0.000000>:", refusing points, entities and non-numeric input with `Requires numeric value or
option keyword.`) puts the contents a gap apart along it: the one picked stays, the others follow it in the
order they stand along the direction, and the gap is measured between their boxes, each the width and height of the words
with the landing gap before and after them: words 1.14, 0.06 and 2.34 wide with a landing gap of 0.09 and a spacing of 20 put
the landings 21.32 and 20.24 apart, up the page 0.18 and 0.18 for words 0.18 high. On a slanting line the gap is measured
along the line, from where the second box just clears the first: slid along the line from the first it is clear once it is
past the first's right edge (past its own right edge where the line runs to the left) or past the first's top or bottom,
whichever comes first, not by the sum of their reaches. Boxes 16 by 2.5 and 4 by 1 clear each other 3.5355 along a line at
45 degrees (the height decides) and 16 along a level one, and three block contents 16 by 2.5, 4 by 1 and 10 by 5 with a
spacing of 5 along a line at 58.9 degrees through the 4 by 1 one picked have the 16 by 2.5 one 7.04 along it from the
picked one (2.04 to clear it and 5) and the 10 by 5 one 16.42 (4.38 and 5 further), as AutoCAD 2021 stands them.
Distribute asks two points ("Specify
first point or [Options]:", "Specify second point:") and puts the left middle of the first content's box on the first point
and that of the last one on the second, in the order their left edges stand along the line, the gaps between the boxes in
between all the same, measured as for Spacing: those three blocks distributed from (0, 0) to (100, 100) have their left
middles at (0, 0), (49.375, 49.375) and (100, 100), from (0, 0) to (200, 0) at 0, 106 and 200. make leader segments
Parallel asks only for the
multileader to align to and turns each other multileader's leader line about its arrowhead to run the way that one's runs,
its length kept, the content and landing moving with its end (arrowheads at (70, 30) and (130, 10), leaders of 58.31 and
31.62, follow a leader at 45 degrees to (111.2311, 71.2311) and (152.3607, 32.3607)). Of several lines to one landing it is
the line that lies most nearly along the dogleg's axis that counts, in the one picked and in the others, whichever side of the
landing its arrowhead is on (a leader whose dogleg runs along x and whose arrowheads are at 150, 170 and 210 degrees from the
landing turns the one at 170), the first of lines alike; the others only follow the landing. Where a content ends up with its
arrowhead past the middle of its box the leader is turned to meet it on the other side, the words or the block staying where
they are, as AutoCAD 2021 does: TWO from an arrowhead at (30, 0) aligned to a box starting at 10.36 is held at its top right
at 10.99 (its ink from 10.45), its dogleg runs against x ending 0.09 past the words, its landing a dogleg further; one that
lands to the left of an arrowhead before the middle of its box is held at its top left. Each line of a leader goes to the side
of the words its arrowhead is on: a leader of two lines with arrowheads at -30 and 40 and the middle of its box at 17 keeps
the line of -30 on the left and sends the line of 40 to a new leader on the right (the next index, its dogleg against x, the
landing a dogleg past the words' ink and a landing gap), the words held as they were; with both arrowheads on the other side
the leader is turned whole. Only a multileader of one leader is turned or split, its words held at their top left or top
right, or a block.

MLEADERCOLLECT (MLC) takes "Select multileaders:" (multileaders of words, other objects and multileaders on a locked layer are
not collected: `2 were filtered out`, `1 was on a locked layer.`; with none left it asks again) and then "Specify collected
multileader location or [Vertical/Horizontal/Wrap] <Horizontal>:", the point the top left of the group, the option the last
chosen kept for the next run. The multileaders stay what they are, each block moved by its extents (attribute definitions not
counted) so that the blocks stand in the order they were selected, left to right under Horizontal, top to bottom under Vertical
with their lefts on the point, their boxes touching and, in a row, their tops level: three circles of radius 5 collected at
(150, 150) have their middles at (155, 145), (165, 145) and (175, 145), a box 20 by 10, a square 8 by 8 and a circle of radius
5 with their tops at 150 and their lefts at 150, 170 and 178. Wrap asks "Specify wrap width or [Number]: <0.000000>" (clamping negative widths to `0.000000`) and breaks
the row where the next block would not stay short of the width (two blocks 10 wide stand in a row at a width of 20.0001, one to
a row at 20, and a width of nought or less puts one to a row), or under Number "Specify number per row <1>:" (a whole number above
nought) after that many; the next row's tops are as far down as the tallest block of the row above is high. Only one leader is
kept, and every other taken away: the leader lines of the last multileader selected, each leader of it landed as AutoCAD lands
a leader on a block, the dogleg's length from the first block's left edge, or from the right edge of the last block of the
first row (under Vertical, of the last block, whichever side), as the arrowhead of the leader is nearer that landing or the other
(the arrowhead of the last of three circles at x = 163 keeps the leader on the left at 142, at 167 on the right at 188 where the
row ends at 180). A last multileader with a leader on each side keeps each at its end; the lines of one leader stay one leader.
Typed in AutoCAD's console the point is read shifted by the first multileader's arrowhead; here it is the top left as typed. A
block multileader of a different MLEADERSCALE stands by its scaled extents and lands by its scaled dogleg. The whole run is
one undo step.

ATTIPEDIT (ATI) asks "Select an attribute:" and edits the one clicked (that of the block drawn nearest the click, as -ATTEDIT
takes it; the first of a block given by its handle) in place, in the box over it on the canvas, writing its value as one undo
step; a click on the block's own lines says `Selected object is not an attribute.` An attribute of several lines is edited as INSERT offers it,
its lines apart by `\P` (`Alpha\PBeta`), and keeps them; the Enhanced Attribute Editor, ATTSYNC and ATTREDEF keep the lines of such an attribute
too. SPELL (SP) shows the window's Check Spelling dialog, as AutoCAD 2021's: Where to check (Entire drawing, every space;
Current space/layout; Selected objects, whose button closes the dialog for `Select objects:` and shows it again), Start, Not in
dictionary, Suggestions with the replacement typed above them, Ignore, Ignore All, Change, Change All (the word changed
wherever it comes again), Add to Dictionary, the main dictionary (the built-in English dictionary) and a custom dictionary file.
Change with nothing typed takes the first suggestion and with none says `No suggestions.`. Undo takes back the last answer
since Start, its word asked again and its change, Ignore All or Add to Dictionary forgotten. Settings... shows Check
Spelling Settings ([`CadSpellSettings`](xref:OpenCAD2D.CadSpellSettings), counted from the next Start):
Include Block Attributes (Dimension Text and External References greyed, the presenter checking neither), and Ignore
capitalized words, words with mixed cases, words in uppercase and words with numbers (these two on, as before) and words
containing punctuation. Nothing is written while the
dialog is open: Close writes the words changed, each text one edit of SPELL's one undo step, and appends the words added to
the custom dictionary file. The check is a public [`CadSpellCheck`](xref:OpenCAD2D.CadSpellCheck). With no
window SPELL is the command line form of Check Spelling: "Select objects or [All/Dictionary]:" takes objects, or Enter or
All every TEXT, MTEXT and attribute of the space, and Dictionary "Enter custom dictionary file <none>:", a text file of words one
to a line (`Cannot read custom dictionary.` where it cannot be read; in the window it starts as `sample.cus` of the settings folder, made by the first Add, and its prompt then reads that file). Each word not in the built-in dictionary (about 90 000 English words of the SCOWL lists in American and British spelling and the drafting terms, see the MTEXT editor's Spell Check in [display](display.md); the endings -s, -es, -ed, -ing, -ly, -er, -est and 's tried; words in capitals, with a digit or of
one letter are passed over, as AutoCAD's settings pass uppercase words and words with numbers) is written with the words
nearest it, `Not in dictionary: "wrold". Suggestions: world`, and "Enter replacement or [Ignore/ignore aLl/Add/Change/Stop]
<Ignore>:" takes a replacement typed, Change (the first suggestion), Add (to the custom dictionary and its file), Ignore, ignore
all, or Stop. The words changed of a text are written together, the format codes of an MTEXT kept in it, and the whole
check is one undo step; `Spelling check complete.` ends it.

SCALETEXT scales each TEXT, MTEXT and attribute selected about a base point of its own, as AutoCAD 2021's does (its prompts
and results probed in the console). "Enter a base point option for scaling [Existing/Left/Center/Middle/Right/TL/TC/TR/ML/MC/MR/BL/BC/BR]
<Existing>:" names it: Existing is the point the text is held by (an MTEXT's attachment point), the others a point of the box
the text is drawn in: Left, Center and Right on its baseline, Middle at the middle of its height, TL to BR on its corners
(BL, BC and BR the foot of the letters, a third of the height below the baseline in txt.shx). "Specify new model height or [Paper
height/Match object/Scale factor] <2.5000>:" then takes a height for every text, the height of a text picked (Match
object, "Select a text object with the desired height:", printing `Height=<h>` on a text or `*Invalid selection*` and ending on a non-text object), or a factor (Scale factor, "Specify scale factor or [Reference]
<2.0000>:", Reference asking "Specify reference length <1>:" and "Specify new length:" with no default); Paper height asks the height on the sheet of annotative text, shares its default with model height, and
says `1 non-annotative objects ignored` of the rest. The base point and the height are the defaults of the next run. A
"HELLO" 5 high and 23.33 wide from (10, 10) taken to a height of 10 about Center starts at (-1.67, 10), its centre still on
(21.67, 10); about Middle at (10, 7.5); an MTEXT scales its height, width, box height and location while keeping inline `\H` codes unchanged. It ends with `1 objects changed`, one undo step.
JUSTIFYTEXT asks "Enter a justification option [Left/Align/Fit/Center/Middle/Right/TL/TC/TR/ML/MC/MR/BL/BC/BR] <Left>:" and
gives every text that justification without moving it on the page: the text keeps its first point, and is held by the point
the option names of the words as the fonts measure them, Right by the end of its baseline ("Plate 10" 5 high in arial.ttf
from (0, 100) is held by (25.631, 100)), TL by its top left; Align and Fit by the end of the baseline too. For Align and
Fit, as AutoCAD 2021, the two points are apart by how far the ink of the words reaches and the text is scaled into that,
the middle of the ink staying put: "Hgpx " of arial.ttf 10 high becomes 8.908 high from (101.835, 100.385) to
(134.346, 100.385), or with Fit takes a width factor of 0.891. An SHX font goes the same way: "  ab  " of txt.shx 10 high
is fitted from (111.019, 100) to (147.685, 100) with a width factor of 0.611. Words written backwards, and SHX words with
`%%u`, `%%o` or `%%k`, keep their advance. With the fonts off the box drawn is measured instead. An MTEXT is attached by the matching corner of its words (Left, Align and Fit the
bottom left, Center the bottom middle, Middle the centre, Right the bottom right), its location moved to that corner. A text
justified Middle (BaseMid) is drawn about the middle of its height, as AutoCAD draws it. For a vertical SHX text, SCALETEXT,
and JUSTIFYTEXT set the point along the vertical column axis (for `txt.shx` `"AB1"` height `10` at
the origin, `C` and `MC` place the alignment point at `(0, -20)`, `TL` at `(0, 0)`, `R` and `BR` at `(0, -40)`), keeping the
requested vertical alignment mode stored while the vertical part changes nothing on the page and the letters stay in place.
The Properties Justify row holds a text by its point instead (see [Properties](#properties)).

TXT2MTXT combines the TEXT and MTEXT selected ("Select objects or [Settings]:") into one MTEXT at the top left of the top
text, as high, in the style, on the layer and turned as the first, each text a paragraph of its own from the top down (a
text level with another, the left one first, the handle breaking a tie), keeping the fields of the source texts, a backslash and a brace of a TEXT written as their
codes, `3 text objects combined into 1 MTEXT.`; the originals are erased, all one undo step. Settings asks the four choices in
turn, each the default of the next run (re-prompting on negative widths): "Specify the width of the MTEXT, 0 for no limit <0.0000>:", "Keep each text as a paragraph of its own?
[Yes/No] <Yes>:" (No runs them together by spaces, wrapped at the width), "Erase the original texts? [Yes/No] <Yes>:" and
"Order the texts by position or as selected? [Position/Selection] <Position>:". AutoCAD's console has no TXT2MTXT, so the
question here is the presenter's own.

FIELD, UPDATEFIELD and the variables FIELDEVAL and FIELDDISPLAY make and keep fields as AutoCAD 2021 does (what a field gives for
each format and the FIELD objects written were probed through its console; the console has no FIELD or UPDATEFIELD, so their prompts
are the presenter's). A field is evaluated code in the words of a TEXT, an MTEXT, a block attribute, a table cell or a dimension text override, `%<\AcVar Date \f "dd/MM/yyyy">%`: the date
and time (Date, CreateDate, SaveDate, and PlotDate which shows `----` until evaluated on Plot and keeps that plot date across later non-plot updates), the properties of the drawing (Author, Title, Subject, Keywords, Comments, HyperlinkBase,
LastSavedBy, CustomDP.<name> custom drawing properties, Filename, Filesize, Login; empty summary and custom properties show `----`), the owning layout's page setup (DeviceName, PageSetupName, PaperSize, PlotOrientation, PlotStyleTable,
PlotScale; `DeviceName` shows `None` until a plotter is set), a system variable (`\AcVar CTAB`, with numeric formats such as `\AcVar DIMSCALE \f "%lu2%pr2"`, point coordinate filters such as `\AcVar INSBASE \f "%pt3%lu2%pr1"` and boolean formats such as `\AcVar ORTHOMODE \f "%bl3"`), a property of an object (`\AcObjProp` or AutoCAD's `\AcObjProp.16.2` `Object(%<\_ObjId 122>%).Area`, the object by its
handle in decimal: common properties including Layer, Color with lowercase `red`–`white` for ACI 1–7, Transparency, PlotStyleName and ObjectName, plus entity properties of a line, circle, arc including `StartPoint`/`EndPoint`, ellipse, polyline, spline, viewport,
text, MTEXT including `Contents`, block reference, hatch, region or dimension — Measurement, StyleName, TextOverride and TextRotation — with empty text properties showing `----`), a formula (`\AcExpr 2*3+1`, 7, with `/` always producing a real such as `8/2` -> `4.000000`, left-associative `^`, functions including `round`, `trunc`, `asin`, `acos`, `d2r`, `r2d`, `exp10` and `sqr`, and nested fields such as `%<\AcExpr (%<\AcObjProp ...>% * 2)>%`, preserved when reopened in the Field dialog and depth-bounded) and a DIESEL expression (`\AcDiesel
$(if,$(>,2,1),yes,no)`, yes — empty DIESEL expressions show `####` while expressions that evaluate to empty text show `----` — including quoted strings, `$(nth,...)`, `$(edtime,0,...)` for the current time and 12-hour `AM/PM`/`A/P`/`MSEC` in `$(edtime,...)`, and drawing `AUNITS`/`AUPREC`/`DIMZIN` in `$(angtos,...)`). The format after `\f` is AutoCAD's: `%lu2%pr2` an area of 314.159265 as 314.16, `%lu6` current drawing `LUNITS` (`%au5` current `AUNITS`), an omitted `%pr` following `LUPREC`/`AUPREC`, `%lu1%pr3` 3.142E+02,
`%lu4%pr0` of 50 inches 4'-2", `%lu5%pr2` 314 1/4, `%ps[A=,mm2]` A=314.16mm2, `%ct8[0.0001]` the value times 0.0001, `%th44`
600,000.00 of 600000 (`%th` is suppressed when it equals `%ds`, e.g. `%th1%ds44` -> `1234567,89`), `%zs1`/`%zs2`/`%zs4`/`%zs8` zero suppression (feet, inches, leading, trailing), `%pt1`/`%pt2`/`%pt4` point coordinate filters, `%bl0`–`%bl4` boolean formats, `%au1%pr2` 53.13 degrees as 53d8' (including on numeric formula and variable fields), `%au4%pr2` N 36d52' E, `%tc1`
upper case (`%tc2` lower, `%tc3` first capital, `%tc4` each whitespace-delimited word), `%fn6` the name of the file and its extension (`%fn2` the name, `%fn4` the
extension, `%fn1` the path with drive); a date by its letters, `M/d/yyyy h:mm tt` as 11/17/2026 3:21 AM. A field that cannot be worked out shows
`####` and one with nothing to show `----` (the date a drawing was made where it was never saved). FIELD shows the Field dialog (the
categories All, Date & Time, Document, Linked, Objects, Other, Plot and SheetSet, the names in each, a preview and the field expression;
Select object asks "Select an object:" and shows it again; BlockPlaceholder, NamedObject, LispVariable and Hyperlink are
not built; the sheet set fields are described below); OK asks "Specify start point of multiline text or [Height/Justify]:" (re-prompting on non-positive heights and honouring fixed style heights, annotative styles, `TEXTLAYER` and `ELEVATION`) and makes an MTEXT of the field there, one undo step.
In the MTEXT editor the Field button of the Insert panel and Ctrl+F show the same dialog and put the field at the caret as one place,
shown as the words it came to on a grey ground and written as its code; a double click on a field is Edit Field and puts the new field
in its place. Select object in the dialog of the editor, with nothing selected, takes the dialog away, writes
"Select object:" and takes the next object clicked, the editor staying open and the dialog coming back with that object; Esc
ends the pick (the attribute dialogs, which are modal, still take the object selected before them). A TEXT or dimension edited in place shows its fields as their codes, and Ctrl+F puts a code at the caret. Words with a field in them
that a TEXTEDIT, `DIMEDIT New`, dimension creation or the editor ends with make the fields, evaluate them and write the FIELD objects (the ACAD_FIELD dictionary of the
extension dictionary, and the drawing's ACAD_FIELDLIST), so that AutoCAD 2021 opens the file with live fields; its console read and
saved the fields of a DXF and a DWG of R2004, R2007 and R2018 as the same groups. UPDATEFIELD takes any pre-selected objects or asks "Select objects:" and evaluates the
fields of the TEXTs, MTEXTs, block attributes, dimensions and tables selected again (reporting every table field cell found, excluding error cells from the updated count, and skipping tables without fields so no empty undo step is recorded), `2 field(s) found. 2 field(s) updated.`, one undo step: an area changes after the
circle does only then, or where FIELDEVAL says (each parent and child field checked against its own evaluation bits). FIELDEVAL (31 at the start, kept in the drawing as a variable of its dictionary) is the
bits that update fields on their own: 1 when the drawing is opened, 2 when it is saved, 4 when it is plotted, 8 for eTransmit, 16 on
REGEN; `\AcVar Date` is written with evaluation option 32 (on demand, updated only by `UPDATEFIELD`), while other fields are written with option 63 (automatic). When a drawing is opened or saved without a
command line, system-variable fields still resolve variables the drawing does not store (such as `CDATE` and `EXPERT`) and variables
omitted from the drawing's header, returning `ACADVER` (`24.0`), `DIMDSEP` (the separator character, e.g. `,`), and six-place
precision for real values (such as `DIMALTF` and `LTSCALE`), while unknown variable names still show `####` and saves from an open
session use that session's live values. Field evaluation updates existing `FIELD` records in place, preserving their handles and
avoiding rewriting `ACAD_FIELDLIST` per text, so opening a drawing with 4 000 mixed fields takes about 0.3 s instead of more than
half a minute. The fields and formulas of the cells of tables
are evaluated with the others, whether or not the drawing's list of fields names them (a drawing written before they were listed,
or one AutoCAD saved, where a cell's field is owned by a text of the table's block): the tables of the spaces are looked through.
A save works the fields out under the name it writes, as AutoCAD 2021 does: after SAVEAS from `first.dwg` to `second.dwg` a
Filename field and `$(getvar,dwgname)` say `second`, in the drawing and in the file, in model space, layouts, block definitions,
attributes and tables; a copy (SAVE to another name) and a WBLOCK name their own file, the drawing keeping its words (AutoCAD
2021 leaves the copy's name in the drawing until its next save, without marking it changed). A Filesize
field shows the size of the file the drawing had before the save, as AutoCAD's does in the drawing (AutoCAD also puts the new
file's own size into the file it writes; OpenCAD2D writes the size it shows, and both read the file's size when it is opened).

A field travels with the text or attribute it belongs to when that is copied, pasted, or brought in with a layout (LAYOUT Template,
New Sheet of a sheet set): the title block's `\AcVar` and `\AcSm` attributes of a layout that is not the first of its template keep
their fields and update with the others. FIELDDISPLAY (1) draws the box of a text with a
field on a light grey ground that is never plotted; 0 draws none. The Contents of Properties are plain words: set there, they take
the field out. Convert Field To Text is [`CadMTextEditor.ConvertFieldToText(int index)`](xref:OpenCAD2D.CadMTextEditor). A drawing older than AutoCAD 2004 holds no field: the
words the field comes to are written.

The sheet set fields, `\AcSm`, read a sheet set data file (A12) as AutoCAD 2021 does; every result below was read from AutoCAD's own
FIELD objects for a sheet A-101 "Ground floor" in the subset Plans of a set named Tower. A field in a title block is written unbound,
`%<\AcSm Sheet.Number>%`, and means the sheet of the layout it is on, found through the link the drawing keeps to its set (the
dictionary `AcSheetSetData`: the set's file, the drawing's file, the layout's name and handle) and then in the set by the layout's
handle, else its name. `Sheet` has Number (A-101), Title (Ground floor), NumberAndTitle (`A-101 - Ground floor`; the title alone with no
number, `T-1 - ` with a number and no title), Description, Category, RevisionNumber, RevisionDate, IssuePurpose and Name, then the sheet's
custom properties (`%<\AcSm Sheet.Drawn By>%`: the sheet's own value, else the default of the set's definition); `Subset` has Name
(Plans, and `####` for a sheet in the set itself) and Description; `SheetSet` has Name, Description, ProjectNumber, ProjectName,
ProjectPhase, ProjectMilestone, then the set's custom properties (`%<\AcSm SheetSet.Client>%`). The component and the property are
read in any letter case. A property with no value shows `----`; a name the component does not have, a field on model space and a
field in a drawing that is no sheet show `####`; and `\AcVar CurrentSheetNumber` is no variable, which is why the dialog's
CurrentSheetNumber writes `\AcSm Sheet.Number`. The bound form AutoCAD writes into a sheet once it is made,
`\AcSm Database("..."Tower.dst").SheetSet("g...").Component("g...").Number`, names the set's file, the set and the component by
their IDs, so it reads the same sheet from any drawing (`.SheetSet("g...").Client` reads the set, `.Component("g...").Name` a
subset). A placeholder, `\AcSm ?Sheet.Number` or `?View.Title`, shows its own name, SheetNumber or ViewTitle, until a block that holds it
is bound. The format `\f "%tc1"` changes the case of the words (`Ground floor` as GROUND FLOOR). Where the set or the sheet cannot be
reached (the file is gone or moved away from its sheets) a field keeps the words it showed, and one never evaluated shows `####`. The
set is looked for where the code and the link say, then as far from the drawing as the link says it was when it was written, so a set
moved with its sheets is found. An unbound field in an attribute is evaluated again with the other fields of the drawing (on open, save,
regen and plot, as FIELDEVAL says), so that a sheet renumbered in the set shows its new number. Making or importing a sheet binds the
unbound fields of its layout to it (`CadSheetSetFields.Bind`), so that AutoCAD shows the right words in a sheet made here. In the Field
dialog the SheetSet category has SheetSet (a tree of the set, its subsets, sheets and views, the properties of the one chosen, and a case;
it writes the bound form), SheetSetPlaceholder (its nine types: SheetNumberAndTitle, SheetTitle, SheetNumber, SheetDescription,
SheetCustom, ViewNumberAndTitle, ViewTitle, ViewNumber and ViewportScale) and the 17 CurrentSheet names (CurrentSheetNumber, CurrentSheetTitle,
CurrentSheetNumberAndTitle, CurrentSheetDescription, CurrentSheetCategory, CurrentSheetRevisionNumber, CurrentSheetRevisionDate,
CurrentSheetIssuePurpose, CurrentSheetSubSet, CurrentSheetCustom, CurrentSheetSet, CurrentSheetSetDescription, CurrentSheetSetCustom and
the four CurrentSheetSetProject names), each the unbound code of the layout shown, with the case of the words and, for the custom ones,
the property named from a list. The options area of the dialog scrolls, so the dialog keeps its size.

ATTDISP asks "Enter attribute visibility setting [Normal/ON/OFF] <Normal>:": Normal shows the attributes that are not
invisible, ON all of them and OFF none; a change says `Regenerating model.`, draws every
space again and is one undo step. -ATTEDIT answered Yes edits attributes one at a time with `Enter an option [Value/Position/Height/Angle/Style/Layer/Color/Next] <N>:` and `Enter type of value modification [Change/Replace] <R>:`: Height re-asks with `Value must be positive and nonzero.` on non-positive values, and Color asks `Enter new color [Truecolor/COlorbook] <...>:`, accepting standard color names, ACI 1–255, `BYLAYER`, `BYBLOCK` and `Truecolor` (`Red,Green,Blue:`, re-asking with `Invalid color.  Type three comma separated values from 0 to 255.` on invalid or empty input), while `COlorbook` writes `Color books are not available here.`. Answered No to "Edit attributes one at a time?" it edits values together:
"Performing global editing of attribute values.", "Edit only attributes visible on screen? [Yes/No] <Y>:" (No says `Drawing
must be regenerated afterwards.`), then the block, tag and value specifications (`*` and `?`); Yes then asks "Select Attributes:" and takes the matching attributes shown on screen, while No takes every matching attribute across model space and layouts (invisible ones too), printing
`6 attributes selected.` (or `0 attributes selected.*Invalid*` in either single or global mode when none match), "Enter string to change:" and "Enter new string:". Every occurrence of the string, upper and lower
case kept apart, is replaced in the value of each attribute selected: `ABC` taken to `xyz` makes "HELLO ABC abc ABC" "HELLO xyz
abc xyz"; an empty string to change puts the new one at the front of every value, an empty new string takes the old one out.
Each INSERT changed is one edit of the command's one undo step.

IMAGEADJUST (IAD) and -IMAGEADJUST set the brightness, contrast and fade of images (groups 281, 282 and 283 of the IMAGE), -IMAGEADJUST on the
command line as AutoCAD 2021's -IMAGEADJUST asks it, IMAGEADJUST too where no window shows its dialog. "Select image(s):" takes the images (a
line picked with them is not counted, and with no image the command ends), "Enter image option [Contrast/Fade/Brightness]
<Brightness>:" the option and "Enter brightness value (0-100) <50>:" its value, a whole number from 0 to 100; 150, -5, 30.5 and
`abc` are each refused with `Value must be an integer between 0 and 100.` and asked again. Enter takes the value offered, which is
the image's own where one is selected and the factory's (50 for brightness and contrast, 0 for fade) where several are, so that
Enter then gives them all the factory's: two images of brightness 70 and 50 selected together offer 50 and both become 50. An
image on a locked layer is left as it is, `The image is on a locked layer.` The change is one undo step, and the canvas draws the
picture lighter or darker as it was already drawn. A bitonal picture (one bit a pixel, read from the picture's file where that is found) is
refused, `Bitonal images cannot be adjusted.`, said once for all of them as AutoCAD 2021's console says it: where only bitonal
images are selected the command ends there, and where others are selected with them the option and the value are asked and given
to the others alone. A picture not found cannot be told bitonal, and is adjusted. ATTEXT (DDATTEXT) and -ATTEXT write the attributes of the blocks to a file, on the command line as AutoCAD 2021's console
asks it (-ATTEXT, and ATTEXT where no window shows its dialog): "Enter extraction type or enable object selection [Cdf/Sdf/Dxf/Objects] <C>:",
for Objects "Select objects:" and "Enter attribute extraction type [Cdf/Sdf/Dxf] <C>:", then for a comma-delimited (CDF) or
space-delimited (SDF) file "Enter template file name:" (the last one named is offered; `.txt` is added to a name with no
extension; `"names.txt": Can't find file.` asks again) and for every kind "Enter extract file name <plan>:" (`.txt`, or `.dxx` for a
DXF extract, added to a name with no extension, the folder of the drawing the home of one with no folder, a file there already
written over, and the template refused as the extract file, `The template and extract files cannot be the same.`). The template
has a line for each field, its name and its format, C or N then three figures of width and three of decimals: `NAME C012000` is the
text of the attribute NAME in up to 12 characters, `PRICE N008002` its number in up to 8 with 2 decimals, and the block fields
`BL:LEVEL` (1, as only the blocks of a space are read), `BL:NAME`, `BL:X`, `BL:Y`, `BL:Z`, `BL:NUMBER` (the place of the block among
the block references read, those with no attribute counted), `BL:HANDLE`, `BL:LAYER`, `BL:ORIENT` (in degrees), `BL:XSCALE`,
`BL:YSCALE`, `BL:ZSCALE` and `BL:XEXTRUDE`, `BL:YEXTRUDE`, `BL:ZEXTRUDE` (the normal); letters of either case are the same, and
`C:DELIM` and `C:QUOTE` lines (`C:DELIM ;`) give a CDF file its own delimiter and quote, comma and apostrophe where it gives none.
A line that is no field, a field twice or no field at all is told, `** Invalid field specification:` and the line,
`** Duplicate field specification:` and the line, or `** No Attribute fields specified.`, and nothing is written. A tag the block
has not gives blank text or nought. The blocks that have attributes (including blocks with only Constant attribute definitions, whose constant values are extracted alongside variable attributes) are written in the order of the drawing, model space and then
each layout (or the objects selected), one record each: with the fields of drawing `parts`, a block ITEM at (10, 20) with NAME
`Bolt M8` and PRICE `1.5` and a template of `BL:NAME C008000`, `BL:X N007002`, `NAME C012000`, `PRICE N008002` is
`'ITEM', 10.00,'Bolt M8', 1.50` in a CDF file, where a number keeps a place for its sign, and `ITEM      10.00Bolt M8         1.50` in an
SDF file, text to the left and numbers to the right of their widths. A value too long for its field is cut to it and told once a
record, `** Field overflow in record 1`; a value of a numeric field that is no number is told, `** Bad numeric value for field
PRICE, record 3`, and written as nought; `5 records in extract file.` ends it. A DXF extract holds each block as an INSERT with
its layer, name, insertion point, and the scales, turn and normal that are not 1, 0 and Z, its ATTRIBs (including constant definitions written as `AcDbAttributeDefinition` ATTRIB records with value, tag and flags) and a
SEQEND, then EOF, `20 objects in extract file.` for 5 blocks of 2 attributes. Compared with AutoCAD 2021's console the
files are the same record for record, the handles apart (including CDF values that contain the `C:QUOTE` character: formatted from the fixed-width quoted field by trimming spaces before each quote, failing with `** Error writing extract file.`, `Extract file deleted.` and `*Invalid*` and deleting the file when `C:DELIM` stands two characters after a quote, collapsing spaces or keeping padding and dropping the closing quote when a quote sits one character before the field width, matching AutoCAD 2021 byte for byte); the file is UTF-8 without a mark where AutoCAD writes the system's code
page, the SEQEND carries no handle, and a block nested in another is not read, as
AutoCAD does not. CTABLESTYLE (CT) is the table style new tables take: "Enter new value for CTABLESTYLE <"Standard">:" makes the style
of that name current, one undo step, and a name of no style says `Cannot set CTABLESTYLE to that value.` followed by `*Invalid*`, as CMLEADERSTYLE does.

In the window, IMAGEADJUST shows the Image Adjust dialog once the images are selected: Brightness, Contrast and Fade, each a
slider and a box from 0 to 100 (150 is kept as 100), a preview of the first image's picture adjusted as the canvas draws it
(contrast about the middle, brightness, then fade towards black; "No picture found" where its file is not found), and Reset to
50, 50 and 0. It starts at the image's own values where one is selected and at 50, 50 and 0 where several are; OK gives every
image not on a locked layer the three values, one undo step named IMAGEADJUST. ATTEXT shows the classic Attribute Extraction
dialog: File Format (CDF, SDF or DXX, the output file's extension following), Select Objects (the dialog closes, `Select
objects:` is asked and it comes back with `Number found: 2`; none selected is the whole drawing), Template File (greyed for
DXX) and Output File, the drawing's name with `.txt` to start with. OK refuses a CDF or SDF extract with no template, then
writes the extract as -ATTEXT does, a template not there said `"missing.txt": Can't find file.` and nothing written.

`ANNORESET` (Model space only; prints `** Command only valid in Model space **` in Paper space) prints `Reset alternate scale representations to current position`, asks `Select objects:` (skipping locked layers silently and exiting silently on an empty selection), resets alternate scale representations of selected annotative `TEXT`, `ATTDEF`, `MTEXT`, `INSERT`, `DIMENSION` and `MULTILEADER` objects to match the current annotation scale's position and orientation (syncing justified `TEXT`/`ATTDEF` alignment points `11/21/31` and horizontal mode `72` when the default scale is not current; excluding `HATCH` as AutoCAD 2021 does), and reports `<N> found` or `<N> found, <M> was/were not annotative`. `ANNOUPDATE` (Model space only) asks `Select objects:` (skipping locked layers silently and exiting silently on an empty selection), updates selected `TEXT`, `ATTDEF`, `MTEXT`, `DIMENSION` and `MULTILEADER` objects to match their styles' annotative flag, fixed paper text height and `Match orientation to layout` (`AcadAnnoPO`), and reports `<N> found <M> was/were updated` (see also [Annotative objects](#annotative-objects)).

### The frame of a text before R2018

Before R2018 AutoCAD writes the frame of an MTEXT into the file as a LWPOLYLINE named in the text's extended data, and has
no such object once the drawing is open. The presenter keeps the file's polyline but treats it as part of the text: it is not
drawn, picked, snapped to or selected, NCOPY and REFEDIT leave it out, DBLIST, ISOLATEOBJECTS and the count of objects do not
list it, and the text draws the frame. The first edit of the text (moved, turned, scaled, a grip, its words or size, erased,
exploded) takes the polyline out in the same undo step; U brings both back. Every text that names the polyline forgets it
then, and they do so too when the polyline goes on its own (`entdel`, `vla-delete`, ERASE of its handle, -LAYDEL of its
layer). `entnext` and `entlast` still walk over the polyline, as do the tools that read every object of a space (TRIM's all
edges, data extraction, the JSON export). NCOPY picks nothing on the frame itself.

### Annotative objects

A TEXT, an MTEXT, an attribute definition, a hatch and a multileader are made annotative as AutoCAD 2021 makes them
([`DxfDBObject.Annotative`](xref:GeometryHelper.Dxf.DxfDBObject.Annotative)); the palette's Annotative row (Yes or
No) sets it for those kinds and for a linear, aligned, radius, jogged radius, diameter, angular, arc length or ordinate
dimension (its words where they were put or turned or not), with Annotative scale, read only, listing the scales the
object is shown at (`1:1, 1:50`), in the Text group for a TEXT, an ATTDEF and an MTEXT and in Misc for the rest; an
INSERT, a leader, a tolerance and a dimension of another kind show the row read only.
-OBJECTSCALE is valid in Model space only (`** Command only valid in Model space **` in Paper space); it asks `Select annotative objects:` (exiting silently on an empty selection, while a selection of non-annotative objects still asks the option and reports 0 objects updated or removed), `Enter an option [Add/Delete/?] <Add>:` and `Enter named scale to add or [?]
<1:50>:` (the annotation scale of the space is offered; `?` prints the four-column scale table and a scale name longer than 64 characters on Add prints `Scale name too long.` before `Scale ... not found.`), answers `1 object updated to support annotation scale <1:100>.` or
`1 object scale removed.`, and asks the next scale, with no default, until Enter; a scale the drawing's list has not says
`Scale 1:7 not found.`; Delete of a scale an object is not shown at, or of its last (whether all or only some selected objects fail), says
`1 object doesn't support annotation scale <1:50>.` and `1 objects cannot remove scale.`, as AutoCAD 2021 does; the whole
command is one undo step. AIOBJECTSCALEADD (Model space only) and AIOBJECTSCALEREMOVE take the objects and add the current scale to them or take
it from them, answering as -OBJECTSCALE does. OBJECTSCALE (Model space only) takes the annotative objects (exiting silently
where none is) and shows the window's Annotation Object Scale dialog, as AutoCAD 2021's: the Object Scale List in the order of
the drawing's list, with the paper and drawing units of the scale picked, and List all scales for selected objects or List
scales common to all selected objects only. Three texts at 1:1 and 1:50, at 1:50, and at 1:50 and 1:100 list 1:1 (on 1 of 3),
1:50 and 1:100 (on 1 of 3), or 1:50 alone. Delete takes the scale picked from the objects shown at it, greyed where an object
would be left with none (1:50 here, the second text's only scale); Add… shows Add Scales to Object, the drawing's scales the
list does not show, several picked at once. OK gives every object each scale added and takes each scale deleted, one undo
step named OBJECTSCALE; Cancel changes nothing. The request is a public
[`CadObjectScaleRequest`](xref:OpenCAD2D.CadObjectScaleRequest); with no window OBJECTSCALE asks -OBJECTSCALE's
option once the objects are taken. ANNOALLVISIBLE (0 or 1, also toggled by the status bar's Annotation Visibility icon button) is kept per space and layout as in AutoCAD 2021: Model Space stores it in `AcDbVariableDictionary` (`DICTIONARYVAR ANNOALLVISIBLE`, default `1`), each Paper Space layout stores it in `AcadAnnoAV` XDATA (`1070 = 1` when on, omitted and defaulting to `0` when off), and R12 drawings without `AcDbVariableDictionary` keep an in-memory Model Space value (default `1`) with undo. TEXT and
MTEXT/-MTEXT drawn in an annotative text style are annotative: the header shows the model height (`height / scale`), the height prompt asks `Specify paper height <...>:`, and the text is created at paper height over the
annotation scale (2.5 at 1:50 is 125). When the text style also sets Match text orientation to layout (`AcadAnnoPO`), creating or making a TEXT, MTEXT or ATTDEF annotative copies `AcadAnnoPO (1070 . 1)` onto the entity. `LIST` prints the active `Annotative scale:` (the space's current scale when supported, else the default context scale) on annotative TEXT, ATTDEF, ATTRIB, MTEXT, DIMENSION, INSERT, LEADER and MULTILEADER, splits `paper text height` and `model text height` (`Paper text height:` / `Model text height:` for MTEXT), reports unscaled paper `X/Y/Z scale factor` on annotative INSERTs, and formats ATTDEF, LEADER and MULTILEADER in AutoCAD 2021's layout. The Annotative box of the Text Style dialog (`CadTextStyleSettings.Annotative`, the style's extended data AcadAnnotative, live in a drawing of AutoCAD 2007 or later) makes the style so, and the Annotative button of the Style panel of the MTEXT editor makes an MTEXT being made annotative or not, over what its style says, ticked at first for an annotative style; an MTEXT already made keeps its state, its button grey saying that Properties, AIOBJECTSCALEADD and OBJECTSCALE change it. The Edit Drawing Scales list is given the scale an object is first made
annotative at where it has none.

-STYLE asks `Enter name of text style or [?] <Standard>:`, `Specify font name or font filename (for SHX) <txt>:`, then
`Specify height of text or [Annotative] <0.0000>:`, the width factor, the obliquing angle, backwards, upside-down and, for an
SHX font, `Vertical? [Yes/No] <No>:`. A new style starts from the defaults, txt with a height of 0 and a width of 1, whatever
the current style is; an existing one offers its own font file (or `<txt.shx,bigfont.shx>` when a big font is set) and says
`Existing style.` (and `Full font name = Arial Bold Italic` for a TrueType font, including `Bold` / `Italic`). Comma
syntax (`txt.shx,bigfont.shx` or `txt,bigfont`) sets both `FileName` (group 3) and `BigFontFileName` (group 4), refusing
a non-bigfont second half with `<name> is a normal font, not a bigfont.`; typing a standalone big font (measured for
`bigfont` typed alone) keeps the style's primary SHX font (`txt.shx`) and sets group 4. A font typed without a `.shx`,
`.ttf`, `.ttc` or `.otf` extension matches AutoCAD's own SHX names (`romans` is `romans.shx`, `txt` is `txt.shx`; the TrueType files of the same names that Windows
may hold are not taken), the built-in `opencad2d` font, or an SHX file located in the drawing's font folders, else an installed
TrueType family (including `Bold`, `Italic` and `Bold Italic` suffixes and every face of a `.ttc` collection such as `MS PGothic`
or `Cambria Math`, written as `<family>.ttf` for faces after the first as AutoCAD 2021 does). Typing an installed or located
TrueType file name (such as `arialbd.ttf` or `arialbi.ttf`) records its family (`Arial`) and bold/italic flags; missing `.ttf`/`.ttc`/`.otf`
files write `Font file doesn't exist.`, and unknown font names or missing `.shx` files write `Font not available.` and end the
command without creating a style. Annotative at the height asks `Create annotative text style [Yes/No] <Yes>:`, for Yes
`Match text orientation to layout? [Yes/No] <No>:` (defaulting to `<Yes>` when already matched, storing `AcadAnnoPO` extended
data `(1070 . 1)` via `CadTextStyleSettings.MatchOrientation` and removing it when set to No or when Annotative is turned off),
and then the height again; the style has the extended data `AcadAnnotative`, and No adds nothing. `-STYLE ?` (and `-TEXT`/`-MTEXT`
`Style` `?`) prints `Text styles:`, lists matching styles in `SORT_STRINGSORT` order (`S_*` before `Standard`) with the quoted name
padded to 12 columns plus two spaces, `Font typeface: <full name>` for TrueType or `Font files: <shx>[,<bigfont>]` for SHX,
space-separated `Generation:` flags (`Backwards Upside-down Vertical`), `  No matching text styles found.` when none match, and
`Current text style: "<name>"`; invalid style names, shape-file styles, width factors or obliquing angles are refused before
adding or changing the style.

A dimension drawn by an annotative dimension style (the Annotative box of the Fit tab in the Dimension Style Manager, which is the
style's extended data AcadAnnotative, written by Modify and New and copied by Start With) is annotative at the annotation scale of
its space, as AutoCAD 2021 draws it: its DIMSCALE is that of the scale (50 at 1:50, 1 in a layout), whatever the header says, written
as no override, and its arrowheads, text and gaps are the style's paper sizes times it (0.18 is 9 at 1:50). Its record holds the
picture of its default scale and a context of its own for each scale it is shown at, which names a block (*D1, *D2) laid out at that
scale again by the builders that draw a dimension afresh and the middle of its words there: a DIMLINEAR of 100 at 1:50 has its
arrows 9 long inside its extension lines and the words between them, and at 1:100 arrows 18 long, the dimension line running on 18
past the extension line and the words out beyond it. A dimension whose style is not annotative is made annotative by the palette's
row as AutoCAD 2021 does: DIMSCALE written as an override of 0 and the gap, the centre mark, the extension offset and extension,
the arrowhead and the text as overrides of what they were drawn at over the scale (0.18 at 1:50 becomes 0.0036), so that its picture
stays. Turning Annotative off (`Yes` to `No`) on a dimension via Properties or `CHPROP`/`CHANGE` keeps the picture block of the active annotation scale (the space's current annotation scale when supported by the dimension, else its default context) and writes its reciprocal (`1 / scale`, such as `50.0` at `1:50` or `100.0` at `1:100`) to `DSTYLE` `DIMSCALE` (group 40), matching AutoCAD 2021. Annotative `LEADER` and `TOLERANCE` entities read from a file honour `ANNOALLVISIBLE = 0` and are hidden when the space's current annotation scale is not among their contexts. See `ANNORESET` and `ANNOUPDATE` in [Annotation commands](#annotation-commands).
-OBJECTSCALE adds a picture to a dimension, drawing it again from its variables after a style change (every picture, each at
its own scale), and deleting the default scale makes the next the default, the record taking its block and the middle of its words
and the block of the deleted scale going. A multileader drawn in an annotative multileader style is annotative at the annotation
scale too (its scale 50 at 1:50), and at a second scale its context data is laid out again (text 0.2 high at 1:50 is 0.4 at 1:100,
the dogleg and the gap doubled; a multileader of any number of leaders, or one holding a block, is laid out
as AutoCAD 2021 lays it out too, see the DXF guide). An arc length dimension's context is an angular one with the point of its
arc, a jogged radius's holds the chord point, the centre it is measured from and the jog (294 of 0, its words being put), and a
dimension whose words DIMTEDIT moved or turned writes 294 (0 where moved) and 140 (the angle, in radians) in each context, the
words at the place they were put at every scale: a DIMLINEAR of 100 whose words stand at (70, 350) has them there at 1:100, the
arrowheads, 18 long, outside the extension lines. The points of every context follow the record when its dimension line or words
are edited. Breaks (DIMBREAK) are kept in each picture: a break between two points at the same two points, one at an object as
wide as the break size over the scale makes it (0.125 is 6.25 at 1:50 and 12.5 at 1:100); an angular dimension of an annotative
style carries DSTYLE {40 0.0}; the arc point of an angular dimension (two lines or three points) is written in each context as AutoCAD 2021 writes it, a
third of the way round the angle where the words fit between the extension lines and two thirds where they stand outside, so an angle of
45 degrees with its arc 80 out has it at 15 degrees at 1:50 and at 30 degrees at 1:100 (the arc put elsewhere by a grip stays as it is). An INSERT of an annotative block made by -INSERT is shown at CANNOSCALE from the start, as
AutoCAD 2021 does: its factors 50 for 1 at 1:50, a context of 1:50, and each attribute a context at its point. A HATCH made by the Hatch dialog or HATCHEDIT with its Annotative box ticked is annotative as
-HATCH ANnotative makes it; HATCHEDIT laying the pattern again of an annotative hatch gives it back the scales it had. ANNOAUTOSCALE
(-4 to 4, kept by the presenter, -4 by default; its sign is also toggled by the status bar's AutoScale icon button) adds the scale CANNOSCALE is set to to the annotative objects of model space, as
AutoCAD 2021 does when it is positive: 1 to those on layers that are on, thawed and not locked, 2 to those on layers that are on and thawed
(locked ones too), 3 to those on layers that are not locked (off or frozen ones too) and 4 to all of them. Delete takes a scale from an object and the next context becomes its default; the
next context added is named one more than the highest number the object has held (after `*A2` was deleted, `*A3`).

The display draws an annotative TEXT, MTEXT, attribute, INSERT or hatch of a space at the annotation scale of the space:
CANNOSCALE in model space, 1:1 in paper space, and in a layout viewport the viewport's own annotation scale stored in its
extension dictionary under `ASDK_XREC_ANNOTATION_SCALE_INFO` (XRECORD group 340 pointing to a `SCALE` in `ACAD_SCALELIST`,
falling back to matching `CustomScale` on legacy drawings without that record). Each scale representation reads its per-scale
position, alignment point (including Align and Fit `TEXT` baseline span, angle, height and width factor when present in DXF
contexts), rotation, direction, reference width, XYZ scale factors and hatch pattern definition lines directly from its
`ACDB_*OBJECTCONTEXTDATA_CLASS` / `ACDB_HATCHSCALECONTEXTDATA_CLASS` context (resolving detached cross-database clones by scale
name, and drawing grip/loose previews at the active drawing or viewport annotation scale). Setting `CANNOSCALE`
inside `MSPACE` of a viewport updates `ASDK_XREC_ANNOTATION_SCALE_INFO` without changing `CustomScale` or Model Space's
`CANNOSCALE` (even when `Display locked` is `Yes`) and applies `ANNOAUTOSCALE` when positive; Properties `Annotation scale`
follows the same locked-viewport rule (inferred from `CANNOSCALE`; AutoCAD's Properties UI was not measured interactively),
while the status bar viewport scale list sets `CustomScale` without overwriting `ASDK_XREC_ANNOTATION_SCALE_INFO`. In Paper
Space (`CVPORT = 1`), `CANNOSCALE` is fixed at `"1:1"` and rejects any value with `Cannot set CANNOSCALE to that value.` /
`*Invalid*`; read-only `CANNOSCALEVALUE` reports the current scale's `PaperUnits / DrawingUnits` ratio. An object that is not
shown at the active scale is hidden when the space or layout's `ANNOALLVISIBLE` is `0`, and drawn at its default context when
`1`. When `SELECTIONANNODISPLAY` is `1` (the default; `0` or `1`, persisted in app settings with undo), selecting a multi-scale
annotative object also draws its other supported scale representations faded on the canvas (cached across repaints and
skipping the already-drawn default representation when `ANNOALLVISIBLE` is `1` and the active scale is unsupported). An
annotative dimension is drawn by the picture of the scale of the space, and a multileader by the context data of it.

### Aliases and keys

[`CadShortcuts`](xref:OpenCAD2D.CadShortcuts) holds the aliases and the keys as data. The defaults are
AutoCAD's: the 278 aliases of AutoCAD 2021's acad.pgp for the commands the presenter has (DXFOUT is a command of its own; `LO` maps to `-LAYOUT`, alongside `3DMIRROR`, `3P`, `AC`, `BVS`, `CBAR`, `CL`, `CM`, `CONTENT`, `CSETTINGS`, `DCON`, `DELCON`, `DL`, `DLU`, `DX`, `GCON`, `PAR`, `-PAR`, `PARAM`, `SAVEURL` and `SSM`) and the four digits of the maintainer's (`1` LAYISO, `2` LAYERP, `22` LAYON, `3` LAYOFF), 282 in all, old names as `DDMODIFY` PROPERTIES among them (`DTEXT` is a command of its own that runs TEXT without writing its name, as AutoCAD 2021's does) (`M` MOVE, `CO` COPY, `E` ERASE, `L` LINE, `PL` PLINE, `C` CIRCLE, `Z` ZOOM, `LA` LAYER, `DLI`
DIMLINEAR, `MV` MVIEW, `MS` MSPACE, `PS` PSPACE, `BE` BEDIT, `BS` BSAVE, `BC` BCLOSE, and the rest) and 35 keys (F1 HELP, F2 TEXTSCR, F3 OSNAP, F7 GRID, F8 ORTHO, F9 SNAP, F10 POLAR, F11 OTRACK, F12 DYN, Delete ERASE,
Ctrl+Z U, Ctrl+Y MREDO 1, Ctrl+S QSAVE, Ctrl+1 PROPERTIES (shows or hides Properties), Ctrl+2 ADCENTER (shows or hides DesignCenter), Ctrl+3 TOOLPALETTES (shows or hides the tool palettes), Ctrl+4 SHEETSET (the Sheet Set Manager), Ctrl+8 QUICKCALC, Ctrl+B SNAP, Ctrl+F OSNAP, Ctrl+G GRID, Ctrl+L ORTHO, Ctrl+U POLAR, Ctrl+K HYPERLINK, Ctrl+Q QUIT, Ctrl+A SELECTALL, Ctrl+C COPYCLIP, Ctrl+X CUTCLIP, Ctrl+V PASTECLIP, Ctrl+Shift+C COPYBASE, Ctrl+Shift+V PASTEBLOCK, Ctrl+P PLOT, Ctrl+Shift+A PICKSTYLE, Ctrl+W SELECTIONCYCLING, Ctrl+Shift+P QPMODE (switches the Quick Properties panel)). A registry's `Shortcuts` is replaced, from
[global settings](app.md#global-settings), by another set; letters of either case are the same, and a name wins over an
alias of the same letters. In an acad.pgp a command may carry the prefixes of a menu macro, which are taken off: `A, *_ARC`
and `A, *.ARC` are `A, *ARC`. A settings file written before an alias joined the defaults gets it once: the file lists the
default aliases it has seen (`knownDefaultAliases`, beside `knownDefaultKeys`), and one that is not on the list is added
when the file has no alias of that name, so that an old file read now also has `1`, `2`, `22` and `3`, and an alias of the
user's own with such a name, or one he cleared, is never overwritten or put back.

### System variables

SETVAR asks as AutoCAD 2021 does, `Enter variable name or [?] <FILLETRAD>:` offering the variable named last, then `Enter
new value for FILLETRAD <0.0000>:`; a variable's name typed alone, or an alias of it (`LTS`), asks the same where no
command has the name. `?` lists those a pattern of wildcards matches, `CHAMFER?` giving CHAMFERA, CHAMFERB, CHAMFERC and CHAMFERD with their
values. Enter keeps a value; a whole number out of range is refused in AutoCAD's words and asked again, `SORTENTS` 200
saying `Requires an integer between 0 and 127.`, and a real nought where it must be above nought says `Value must be
positive and nonzero.`; a variable read only says its value, `EXTMIN = 0.0000,0.0000,0.0000 (read only)`. Each one is read
and set where the presenter keeps it, listed in [`CadCommandRegistry.Variables`](xref:OpenCAD2D.CadCommandRegistry):

| Kept in | Variables | A change |
|---|---|---|
| the header of the drawing, written as AutoCAD writes it | CLAYER, CECOLOR, CELTYPE, CELWEIGHT, CETRANSPARENCY, CELTSCALE, LTSCALE (re-prompts on non-positive or non-numeric input), PSLTSCALE (stored per layout in bit 1 of `AcDbLayout` group 70, falling back to `$PSLTSCALE` on R12; scales model-space linetypes inside layout viewports to paper units when 1 and leaves them in model units when 0 on screen and PDF; AutoLISP `setvar` coerces whole numbers outside 0..1 to 0 while command-line prompts require 0 or 1), MSLTSCALE (scales model-space linetypes by `1 / CANNOSCALEVALUE` when 1 without affecting paper space or viewports, redrawing on change; AutoLISP `setvar` coerces whole numbers outside 0..1 to 0 while command-line prompts require 0 or 1), MAXACTVP, DIMSCALE, DIMASO, DIMASSOC, CMLEADERSTYLE, CTABLESTYLE, MLEADERSCALE, TEXTSIZE, TEXTSTYLE (setting the current style to itself is skipped, including headerless `STANDARD` drawings, while a dangling `$TEXTSTYLE` naming a style absent from the table is rewritten), FILLETRAD, CHAMFERA, CHAMFERB, CHAMFERC, CHAMFERD, PDMODE, PDSIZE, MIRRTEXT, SORTENTS, XCLIPFRAME, CANNOSCALE, HYPERLINKBASE (`$HYPERLINKBASE`, `.` clears to `""`, AutoLISP `setvar` accepts `nil` without error and clears to `""` (OpenCAD2D's choice: AutoCAD 2021 leaves an undefined value), line breaks refused by `GeometryHelper`'s header-text limit), INSBASE, LIMMIN, LIMMAX (read-only in a layout: read the layout's limits and refuse writes with AutoCAD's paper-margins message) | one undo step |
| the drawing's named objects dictionary (`ACAD_IMAGE_VARS`, `ACAD_WIPEOUT_VARS`; refused on R12 DXF) | IMAGEFRAME, WIPEOUTFRAME | one undo step |
| the document or the session | NOMUTT (0 or 1; AutoCAD's 1 mutes the prompts of a routine's `command`, which the presenter does not: the value is kept, and TE's `(setvar 'nomutt 1)` runs), LAYOUTREGENCTL (0 to 2), CVPORT (1 on paper space, 2+ for the active tiled or floating viewport), INSUNITSDEFSOURCE (0 to 24, default 1 inches), INSUNITSDEFTARGET (0 to 24, default 1 inches), PICKSTYLE, SELECTIONANNODISPLAY (0 or 1, default 1; draws faded alternate scale representations when multi-scale annotative objects are selected), SELECTIONCYCLING, SELECTSIMILARMODE, COPYMODE, SHOWPAGESETUPFORNEWLAYOUTS, PSTYLEPOLICY (0 or 1, default 1; a drawing started with no template plots by named styles at 0), LAYOUTCREATEVIEWPORT (0 or 1, default 1; 1 makes `LAYOUT New` give the layout a viewport over its printable area, 0 leaves it empty), PAPERUPDATE (0 or 1, default 0; 1 makes the Plot dialog take the first sheet of a printer chosen), XDWGFADECTL (-90 to 90, default 50 as AutoCAD 2021; above 0 fades all the content of external references that far, a negative value keeping the fade off), DBLCLKEDIT (0 or 1, default 1; 0 turns the double click that edits an object off), HYPERLINKOPTIONS (0 or 1, default 1; 0 shows no hyperlink tip, Ctrl+click or Hyperlink menu), APBOX (0 or 1, default 0; 1 draws the aperture box), AUTOSNAPSIZE (1 to 20, default 5; the AutoSnap marker size), TRACKPATH (0 to 3, default 0; 1 keeps an object snap tracking path between the point acquired and the cursor, 2 leaves out the polar tracking path), PROPOBJLIMIT (0 to 32767, default 25000; a selection of more objects shows no properties, 0 sets no limit), SHORTCUTMENUDURATION (100 to 10000, default 250; how many milliseconds a right click is held for the shortcut menu), TOOLTIPS (0 or 1, default 1; 0 hides every tool tip), CURSORSIZE (1 to 100, default 5; the crosshair size as a share of the canvas), DEFLPLSTYLE (text, default Normal) and DEFPLSTYLE (text, default ByLayer), the default plot styles of layer 0 and of a new object in a drawing plotted by named styles (kept; a new drawing does not take them yet), PLOTOFFSET (0 or 1, default 0; OpenCAD2D keeps the value but does not act on it), PLOTROTMODE (0 to 2 in SETVAR, default 2; AutoLISP `setvar` accepts any signed 16-bit integer including 3; unlike the rest of this row it marks the drawing modified, with undo, but it is not persisted in DXF, reopening as 2 as in AutoCAD 2021; OpenCAD2D keeps the value but does not act on it), BACKGROUNDPLOT (0 to 3, default 2; OpenCAD2D keeps the value but does not act on it), PUBLISHALLSHEETS (0 or 1, default 1; OpenCAD2D keeps the value but does not act on it), PICKFIRST, PICKADD, GRIPS (0 hides grips, 1 hides polyline and hatch boundary segment midpoints — hiding hatch boundary midpoints is the presenter's reading, not measured — 2 default shows all), GRIPBLOCK (0 or 1, default 0; 1 shows grips of objects inside block references), GRIPOBJLIMIT (0 to 32767, default 100; suppresses all grips when selection count exceeds the limit, 0 always shows grips), GRIPSUBOBJMODE (0 to 3, default 1), GRIPCOLOR (1 to 255, default 150), GRIPHOT (1 to 255, default 12), GRIPHOVER (1 to 255, default 11), GRIPCONTOUR (1 to 255, default 251), GRIPTIPS (0 or 1, default 1; 0 hides hover grip tips), CENTERMT (0 or 1, default 0), ATTREQ, ATTDIA, ATTMULTI, BINDTYPE, FILEDIA, CMDDIA, PDFSHX, PEDITACCEPT, PLINECONVERTMODE, PLINETYPE, DIMCONTINUEMODE, REVCLOUDARCVARIANCE, REVCLOUDCREATEMODE, OFFSETDIST, TRIMMODE, CHAMMODE, OLEHIDE, OLEQUALITY, LISPINIT, TEXTFILL (0 or 1, default 1; OpenCAD2D keeps the value but does not act on it), TEXTEVAL (0 or 1, default 0; 1 evaluates `(` or `!` input as AutoLISP at command-line text prompts such as `-TEXT` and `-MTEXT`, while the lines of `TEXT` typed on the screen and the in-place editors of MTEXT, MLEADER, the dimension Mtext option, table cells and TEXTEDIT take the text as typed; `-TEXT`, and `TEXT` run by a script, by AutoLISP or fed by a program's answers (Remote, `FeedForProgram`), are not changed; a whole line sent through `FeedLine` (MCP's `run_command`) or `FeedTyped` (Remote) keeps its text as typed at a prompt that takes spaces), TSPACEFAC (0.25 to 4.0, default 1.0, synced with `-MTEXT` Line spacing), TSPACETYPE (1 At least or 2 Exactly, default 1, synced with `-MTEXT` Line spacing), MTEXTCOLUMN (0 to 2, default 2; OpenCAD2D keeps the value but does not act on it), MTEXTFIXED (0 to 2, default 2; OpenCAD2D keeps the value but does not act on it), TEXTEDITMODE (0 Multiple or 1 Single, default 0, synced with `TEXTEDIT` Mode) | one lightweight undo step (no drawing copy, leaves `IsModified` unchanged), as AutoCAD 2021 undoes them; registry-stored variables persist in settings |
| the window: the status bar, the snaps and Options | OSMODE, POLARANG (angle in radians in AutoLISP), POLARMODE, POLARADDANG, POLARDIST, SNAPTYPE, GRIDSTYLE, SNAPGRIDLEGACY, AUTOSNAP, DYNMODE, DYNPROMPT, PICKBOX, GRIPSIZE, GRIPMULTIFUNCTIONAL, SELECTIONPREVIEW, PREVIEWFILTER, APERTURE, ZOOMWHEEL, TABLEINDICATOR, GRIPDYNCOLOR, CLIPROMPTLINES, SMALLTEXTBARS (OpenCAD2D's own, ON or OFF) | one lightweight undo step (no drawing copy, leaves `IsModified` unchanged) except POLARADDANG (not undone in AutoCAD 2021) and SMALLTEXTBARS (OpenCAD2D's own); kept in the settings file |
| the window's [workspaces](app.md#workspaces) | WSCURRENT (a name; switches the arrangement), WSAUTOSAVE (0 or 1), RIBBONSTATE (read only), WORKSPACELABEL (0 or 1), MENUBAR (0 or 1) | kept in the settings file, the drawing not changed; SETVAR typed is a step U names, as any command is |
| the window's toggles and snap of the drawing shown | ORTHOMODE, SNAPMODE, GRIDMODE, SNAPUNIT, GRIDUNIT, GRIDDISPLAY, SNAPBASE, SNAPANG, GRIDMAJOR, SNAPSTYL, SNAPISOPAIR | written into the drawing, as AutoCAD saves them there, and one undo step that keeps no copy of the drawing (see below) |
| the window's lineweight toggle (`LWT` on the status bar, right-click for `Lineweight Settings…`) | LWDISPLAY | one lightweight undo step (no drawing copy, marks the drawing modified); written into the drawing |
| read only | CANNOSCALEVALUE (numeric paper-to-drawing ratio of the current `CANNOSCALE`), DIMSTYLE, EXTMIN, EXTMAX, PSTYLEMODE (1 colour-dependent CTB or 0 named STB, from `$PSTYLEMODE`), TEXTJUSTIFY (kept in the drawing's `AcDbVariableDictionary`, `"."` until set by `TEXT`/`-TEXT` `Justify`, writable as a string via AutoLISP `setvar`, undone by `U`), UCSNAME, UCSORG, DWGNAME, DWGPREFIX, DATE, CDATE, MILLISECS (milliseconds since Windows started), TDCREATE, TDUCREATE, TDUPDATE, TDUUPDATE, TDINDWG, TDUSRTIMER, CLISTATE | |
| the header or drawing dictionary, too | LUNITS, LUPREC, AUNITS, AUPREC, ANGBASE, ANGDIR, INSUNITS, MEASUREMENT, UNITMODE, PLINEWID, PLINEGEN, PELLIPSE, FILLMODE, ELEVATION, THICKNESS, LIMCHECK, SPLFRAME, QTEXTMODE, ATTMODE, SPLINETYPE, SPLINESEGS, USERI1 to USERI5, USERR1 to USERR5, TRACEWID (the width TRACE starts with; 0 or above, 0.05 in an imperial drawing and 1 in a metric one), SKETCHINC, SKPOLY (2 survives DXF only; DWG keeps one bit), SKTOLERANCE, MIRRHATCH, REVCLOUDAPPROXARCLEN, DIMLAYER, HPLAYER, TEXTLAYER, OLEFRAME, PDFFRAME | one undo step |
| the document or the session, too | HPNAME, HPSCALE, HPANG, HPSPACE, HPORIGIN, HPASSOC, HPDOUBLE, HPGAPTOL, HPISLANDDETECTION, HPISLANDDETECTIONMODE, HPORIGINMODE, HPDLGMODE, HPBOUND, HPBOUNDRETAIN, HPSEPARATE, HPDRAWORDER, HPTRANSPARENCY, HPBACKGROUNDCOLOR, HPANNOTATIVE, HPCOLOR, GFANG, GFCLR1, GFCLR2, GFCLRLUM, GFCLRSTATE, GFNAME, GFSHIFT (the hatch, boundary and gradient settings), HPMAXLINES (a whole number from 100 to 10000000, default 100000; kept by the app), HPOBJWARNING (1 or more, default 10000), HPINHERIT (0 or 1, default 0: the origin HATCH's Inherit Properties takes, the origin set or the origin of the hatch picked) and BLOCKEDITLOCK (0 or 1, default 0), ATTIPE (0 or 1 or OFF and ON, default OFF; kept by the app), MAXSORT (0 to 32767, default 1000; kept by the app), INSNAME (the block -INSERT offers, which an insert sets; a period is none, a name with a less-than or greater-than sign, slash, backslash, quote, colon, semicolon, question mark, star (but one at its start), bar, comma, equals sign or backquote is refused with `Cannot set INSNAME to that value.` and `*Invalid*`; of the six before it (HPMAXLINES to MAXSORT) HPINHERIT is read by HATCH's Inherit Properties and the other five are values kept as AutoCAD 2021 keeps them, with no command acting on them), CIRCLERAD, POLYSIDES, DONUTID, DONUTOD, TRIMEXTENDMODE, DELOBJ, EDGEMODE, PROJMODE, EXPLMODE (0 or 1, default 1; 0 blocks exploding non-uniformly or negatively scaled block references in EXPLODE and XPLODE), CMDECHO, RE-INIT (0 to 31, reads back as 0; bit 16 reloads `acad.pgp`), EXPERT, HIGHLIGHT, PICKAUTO, PICKDRAG, OSNAPZ, LASTPOINT, ERRNO, ANNOAUTOSCALE, CONSTRAINTSOLVEMODE | one lightweight undo step (no drawing copy, leaves `IsModified` unchanged) except ERRNO, ANNOAUTOSCALE, CONSTRAINTSOLVEMODE (not undone in AutoCAD 2021) |
| the window's Options, too | ARRAYASSOCIATIVITY, SAVETIME, ZOOMFACTOR, ISAVEBAK (1, the start, keeps the file QSAVE, SAVEAS and SAVE replace as `plan.bak`; 0 keeps none) | one lightweight undo step (no drawing copy, leaves `IsModified` unchanged); kept in the settings file |
| the session and the settings file, as AutoCAD keeps them in the registry | DRAGMODE (0 to 2, 2 at the start; 0 draws no ghost of the objects MOVE, COPY, ROTATE, SCALE, MIRROR, a grip edit and the block INSERT carry, and 1, AutoCAD's "only when DRAG is typed", draws none either, as OpenCAD2D has no DRAG keyword), COMMANDPREVIEW (0 or 1, 1; 0 draws no preview of the result of TRIM and EXTEND (a fence, a crossing box and a dragged path included), BREAK, LENGTHEN DElta, Percent and Total, OFFSET, FILLET, CHAMFER and BLEND), DRAGP1 (0 to 32767, 5000), DRAGP2 (0 to 32767, 10), SELECTIONEFFECT (0 or 1, 1), SELECTIONAREA (0 or 1, 1), SELECTIONAREAOPACITY (0 to 100, 25), PREVIEWCREATIONTRANSPARENCY (0 to 90, 60), DYNPIFORMAT (0 or 1, 0), DYNPICOORDS (0 or 1, 0), DYNPIVIS (0 to 2, 1), DYNDIVIS (0 to 2, 1), DYNDIGRIP (0 to 31, 31), DYNTOOLTIPS (0 or 1, 1), DYNINFOTIPS (0 or 1, 1); the start and the range of each are AutoCAD 2021's, measured in its console, and a value outside is refused in its words, `Requires an integer between 0 and 2.` or `Requires 0 or 1 only.`. DRAGMODE and COMMANDPREVIEW change what is drawn, and DYNDIGRIP and DYNDIVIS what dynamic input shows while a grip is stretched (see [Dynamic input](app.md)); the others keep their value for a routine that reads or sets them. PREVIEWEFFECT is not a variable: AutoCAD 2021 gives nil for `(getvar "PREVIEWEFFECT")` and "Unknown variable name." for SETVAR | one lightweight undo step (no drawing copy, leaves `IsModified` unchanged); kept in the settings file |
| the `*Active` VPORT and each layout or floating viewport's VIEWPORT entity | UCSICON (group 74 in `*Active` / group 90 bits 0x20/0x40 in VIEWPORT; 0 to 3 per space and per layout viewport; 3 at first in model space, 1 in paper space, inherited from model space on new layout viewports), UCSVP (group 65 per `*Active` model tile / group 71 per layout sheet and floating VIEWPORT; 1 by default and on new `MVIEW` viewports), UCSFOLLOW (group 71 bit 8 per `*Active` model tile / group 90 bit 8 per layout sheet and floating VIEWPORT; 0 by default, copied from the active model-space tile on new `MVIEW` viewports); read on open and written on save, creating `*Active` when a minimal DXF had none | one undo step (`UCSICON` shares the UCSICON command's record and marks the drawing modified; `UCSFOLLOW` marks the drawing modified, while `UCSVP` set alone leaves a clean drawing unmodified except on a layout that has no paper-space viewport 1 yet (where creating viewport 1 modifies the drawing) — model-space undo, `UCSFOLLOW` giving `DBMOD = 4` and `UCSVP` alone leaving `DBMOD = 0` are measured in AutoCAD 2021, while undo inside a layout viewport is the presenter's reading as the 2021 console did not take it back); any transparent command that records a variable change, edit or view move (`'SETVAR`, `'VARNAME`, `'ZOOM`, `'PAN`, `'-LAYER`, etc.) lazily opens and joins the running command's single undo step as AutoCAD 2021 does (read-only transparent commands open no group, `UNDO` count/`Back` and `TEXTEDIT`'s `Undo` cancel any transparent change recorded at their own prompt while `UNDO` `Mark`/`BEgin`/`End`/`Control` keep it, and a save typed after a transparent change at one of its prompts writes the file and keeps the change) |
| read only, too | DISTANCE, AREA, PERIMETER, VIEWCTR, VIEWSIZE | |

The units variables are the header's and what UNITS sets, so that LUPREC 2 writes the points of Recent Input to two places;
LUNITS takes 1 to 5, LUPREC and AUPREC 0 to 8, AUNITS 0 to 4, INSUNITS 0 to 24 (a drawing of R12 has no `$INSUNITS` or
`$MEASUREMENT`, reads MEASUREMENT 0, and says so when either is set), INSUNITSDEFSOURCE and INSUNITSDEFTARGET 0 to 24 (1 inches by default, persisted in app settings, substituting for unitless source blocks/external references or a unitless target drawing during `INSERT`, `-INSERT`, `MINSERT`, `XATTACH`, `-XREF` and sheet-set `Place on Sheet`; API/MCP `insert_block_with_attributes` and `CadAttachRequest` without a command session do not apply them), and ANGBASE any angle, kept from 0 up to a turn and taken as typed, `-5` being `355`, whatever
ANGBASE and ANGDIR are. PLINEWID is the width PLINE starts at (`Current line-width is 5.0000`), a negative one refused with
`Cannot set PLINEWID to that value.` and not asked again (and PLINE's Undo restores `PLINEWID` and the active width to the initial `PLINEWID` when all remaining segments keep the initial uniform width or to `0` once any remaining segment carries a custom width, while PLINE Arc Radius refuses `0` with `Value must be nonzero.` and re-prompts); PLINEGEN 1 gives the polylines PLINE, RECTANG, POLYGON and DONUT make the
linetype generation of the whole polyline. PDMODE accepts only AutoCAD's valid point-display bitmasks (`0`–`4`, `32`–`36`, `64`–`68`, `96`–`100`), refusing intermediate values like `5` or `10` with `Cannot set PDMODE to that value.`. FILLMODE 0 draws a SOLID and a wide polyline by its outline and draws nothing for
hatches (solid, gradient or patterned, keeping their extents), every space drawn again; 1 fills and draws them. HPNAME takes SOLID, `_USER`, `_U` or `U`, and any pattern
of the presenter's set or a custom `.pat` file on the support path (each with an optional `,N`, `,O` or `,I` island-style suffix that updates HPISLANDDETECTION), `xyz` being `Cannot set HPNAME to that value.`; HPSCALE above nought, HPANG, HPLAYER (`.` for the
current layer, any valid name taken, creating a new default layer when a hatch is made if the drawing does not yet have it), HPASSOC, HPDOUBLE,
HPGAPTOL 0 to 5000, HPISLANDDETECTION 0 to 2 (the island style, 1 Outer at the start) and HPORIGINMODE 0 to 5 are the settings the next HATCH makes its hatch with, which the hatch dialog and
-HATCH hold too. DIMLAYER is the layer new dimensions go on (`.` for the current layer), the same DIM's LAyer sets. TEXTLAYER is the layer new text goes on (`.` for the current layer): TEXT and MTEXT put the text on it where the drawing has that layer, whatever layer is current, and the Text Layer box of Annotate sets it. CETRANSPARENCY, the transparency of new objects, takes ByLayer, ByBlock or a whole number from 0, solid, to 90 per cent, one undo step, and says `Requires ByLayer, ByBlock or an integer between 0 and 90.` and asks again for anything else; in a drawing of R2004 or later each new object carries it.
CIRCLERAD is the radius CIRCLE offers (`Specify radius of circle or [Diameter] <12.5000>:`; CIRCLE Ttr also accepts typed `_TAN`/`TAN` prefixes headless), POLYSIDES the number of sides POLYGON offers, 3 to 1024 (a typed radius places vertex 0 at `+90°` for odd sides and `+90° + step/2` for even sides, matching AutoCAD 2021), DONUTID (default `0.5`, `>= 0`) and DONUTOD (default `1.0`, `> 0`) the inside and outside diameters DONUT offers (automatically swapped when inside exceeds outside), TRIMEXTENDMODE 1 Quick or 0 Standard the mode TRIM and EXTEND start in, EDGEMODE 0 None or 1 Extend their implied edge extension mode, PROJMODE 0 None, 1 UCS or 2 View their projection mode (1 and 2 shift the edge along world Z when both objects lie at constant world Z), and ARRAYASSOCIATIVITY
1 associative or 0 separate objects whether ARRAYRECT, ARRAYPOLAR and ARRAYPATH (and ARRAY) make associative arrays by
default (kept in Global settings as `GlobalSettings.ArrayAssociativity` across open drawings and restarts, undone by U as in AutoCAD 2021;
`ASsociative` inside those commands updates it; `-ARRAY` is unaffected; drawings older than R2010 still make separate
objects, and an associative path array needs a line, arc, circle, ellipse, planar polyline or valid spline path). SAVETIME is the
autosave interval in minutes, 0 to 600, as Options › Open and Save keeps it, and ZOOMFACTOR, 3 to 100, the step of a notch of
the wheel, 1 + ZOOMFACTOR / 120: 60 is the 1.5 Options › OpenCAD2D › Zoom and pan starts at. DISTANCE, AREA and PERIMETER give the last measure
DIST and AREA made (AREA and DIST are commands too, so SETVAR AREA reads the variable), and LASTPOINT the last point in the UCS (preserving Z), which `LASTPOINT` typed sets. `WORLDUCS` (read-only, 1 in WCS else 0), `UCSVIEW` (0 or 1, default 1, app-stored: saves the current UCS with `-VIEW Save`), `VIEWTWIST` (read-only view twist angle in radians), `VIEWDIR` (read-only view direction in the current UCS), `SCREENSIZE` (read-only 2D viewport pixel size), and `VSMIN`/`VSMAX` (read-only corners of the visible area of the current view in the current UCS; the presenter has no separate virtual screen) are also registered alongside VIEWCTR and VIEWSIZE. VIEWCTR is the centre of the view in the UCS and VIEWSIZE is the height of the view in drawing units (for a session with no window, kept separately per space: model space starts from the drawing's saved `*Active` VPORT centre and height or 10 units high about the origin, each layout using the same first-view helper in both the window and headless sessions (a paper-space viewport 1 present when the layout was opened — preserved across `-LAYOUT Rename`, `-LAYOUT Delete` and their undo — else for a layout unconfigured at load or configured in the session before its first visit, initializing default Letter/A4 page setup, `PaperBounds`, paper `LIMMIN`/`LIMMAX` and paper-space viewport 1 when needed — undone in-place by `U` with the space switch and preserved across save/reopen — and fitting the full sheet with AutoCAD 2021's 1.058 factor on `(W - 1) / (H - 1)` aspect, giving 8.993 at (5.25, 4.0, 0.0) when imperial and 222.18 at (128.5, 97.5, 0.0) when metric, which OpenCAD2D also applies on first visit to layouts created via `-LAYOUT N` or `CadLayouts.Add`, and for a layout already carrying a page setup at load with no saved viewport 1, fitting its paper limits with lower-left pinned to `LIMMIN`, giving 9.0 at (7.94465, 4.5, 0.0) on 12 by 9 limits or 297.0 at (257.174, 143.5, 0.0) on (-5, -5) to (415, 292)) and each Block Editor space from its extents, with cross-space `-VIEW Restore` applied immediately as one undo step that also records `ZOOM Previous` on the space landed in; inside an active layout viewport in MSPACE, VIEWCTR and VIEWSIZE read that viewport's view centre in the UCS and view height, with `MVIEW` on an empty model space fitting `LIMMIN`–`LIMMAX` at 0% margin — 9.0 at (6.0, 4.5, 0.0) on 12 by 9 limits where AutoCAD 2021 adds a 3-pixel margin for 10.0385), UNDOCTL the bits of UNDO's state as AutoCAD adds them (1 on, 2 One, 4 Auto, 8 a group open, 16 Combine, 32 Layer; under Control None bits 16 and 32 are preserved), UNDOMARKS the number of active marks placed by UNDO Mark, PROGRAM `"acad"` and PLATFORM `"Microsoft Windows NT Version 6.2 (x64)"`, as AutoCAD 2021's console gives them, all read-only, and ERRNO a whole number of -32768 to 32767 that a routine may set, 0 at the start. CMDECHO 0 suppresses the command-line echo and prompts of AutoLISP `command` calls; OSNAPZ 1 projects object-snapped points onto the current construction plane (`UCS.Origin.Z + ELEVATION`, with `ELEVATION` stored separately for model space and paper space); `MEASUREMENT` selects metric (`1`) or imperial (`0`) default scale lists, built-in hatch patterns (non-ISO built-in patterns scale to inches by `1/25.4` under `MEASUREMENT = 0`, matching AutoCAD 2021's `acad.pat` vs `acadiso.pat`) and linetypes; LIMCHECK 1 rejects draw-command points outside `LIMITS` with `**Outside limits`; QTEXTMODE 1 draws texts as boxes alone; ATTMODE controls attribute visibility (0 none, 1 normal, 2 all); and SPLINETYPE (5 quadratic or 6 cubic; AutoCAD takes 0 to 32767) and SPLINESEGS (any integer except 0) govern PEDIT Spline and 2D polyline grip refitting. `EXPERT` (`0` to `5`, default `0`) suppresses confirmation prompts progressively as in AutoCAD 2021: `1` suppresses turning off the current layer in `-LAYER OFF`; `2` also suppresses block redefinition in `-BLOCK` and `-INSERT B=file` and existing-file replacement in `SAVEAS`, `SAVE`, `DXFOUT` and `-WBLOCK` (the PDF export still asks); `3` also suppresses `-LINETYPE Load` reload prompts and `-LINETYPE Create` overwrite prompts (printing `Overwriting existing definition.`); `4` also suppresses replace prompts in `UCS NAmed Save`, `-VPORTS Save` and `-VIEW Save`; and `5` also suppresses redefine prompts in `-DIMSTYLE Save`. HIGHLIGHT, THICKNESS (shown by STATUS; individual entities still keep their own Thickness), UNITMODE, SPLFRAME and the USERI and USERR variables keep their value, in the header for the drawing's and for the session for the rest, without changing how the presenter draws or picks (there is no selection-highlight toggle to turn off). PICKAUTO and PICKDRAG act: PICKDRAG chooses how a selection box is made (0 two clicks, 1 a press and drag, 2 either, with a lasso on a press and drag on nothing) and PICKAUTO's 1, 2 and 4 the implied window, a window that starts on an object and the lasso, as Options' Selection tab sets them. `'` before a variable's name (`'PDMODE`) at a prompt asks it inside the
command; see [the app](app.md).

FILLETRAD 5 writes `$FILLETRAD` 40 `5` into the header and U takes it back to 0. OSMODE 4133 ticks Endpoint, Center,
Intersection and Extension, and 16391 ticks Endpoint, Midpoint and Center with OSNAP off. With no window, ORTHOMODE and
LWDISPLAY are the drawing's `$ORTHOMODE` and `$LWDISPLAY`; the window answers them, and SNAPMODE and GRIDMODE, with the
toggles of the drawing shown, and writes each switched into that drawing: ORTHO into `$ORTHOMODE`, the lineweights into
`$LWDISPLAY`, SNAP and GRID into its `*Active` viewport, as AutoCAD saves them with the drawing (see the status bar in
[the app](app.md)); in a layout's paper space the snap and grid variables are the layout's own, kept in the viewport 1 of
its sheet, and through a viewport that viewport's, as AutoCAD 2021 keeps them. A point typed at SETVAR leaves the last
point (LASTPOINT) where it was.

A snap or grid variable changed is an undo step that keeps no copy of the drawing: it holds the viewport's snap and grid
as they were and as they became, and U and REDO write those back, reading the drawing again no more than ZOOM does (an
F7 pressed and undone in a drawing of 100 000 lines takes 0.3 ms and 0.2 ms and keeps a few kilobytes, where a step that
keeps the drawing keeps 20 MB and takes 205 ms to undo). AutoCAD 2021's console, probed,
undoes them so: GRID, SNAP, SETVAR and a variable typed alone (GRIDMODE, SNAPUNIT, GRIDUNIT) are a step each, named by the
command, so that after a line, GRID 50 and SNAP 25 the first U takes SNAP 25 back, the second GRID 50 and the third the
line; F7, F9, F8 and F5 pressed at the prompt, and the status bar's SNAP, GRID and ORTHO buttons, join the step of the
command before them, one U for both under that command's name (F7 after a LINE is taken back with the line, and a second
line drawn after it leaves the grid as F7 left it when U takes that line back), and are a step of their own where no
command came before them. A drawing counts as changed after one, as AutoCAD's does (DBMOD 4). The Drafting Settings dialog's OK is one step, DSETTINGS.
PICKFIRST 0 makes a command that works on objects ask `Select objects:` whatever is selected before it: with a line
selected, MOVE asks for objects rather than its base point. PICKADD 0 makes what is picked last the selection, Shift
adding to it, at `Select objects:` and on the canvas: a click on line A, then on line B, leaves B alone; 2 (the default)
and 1 add, Shift taking out, with 2 also leaving typed `SELECT` objects selected after the command. ATTREQ 0 makes INSERT give each attribute its default without asking; ATTDIA 1, 0 by
default, makes it ask them in the Edit Attributes dialog where there is a window, except while a `.scr` script is running where `-INSERT` and `MINSERT` prompt for attribute values on the command line as AutoCAD 2021 does (both accept any signed 16-bit integer in AutoLISP `setvar`, normalizing non-zero values to 1, while refusing values other than 0 or 1 on the command line); ATTMULTI (ON/1 by default, 0/1 or ON/OFF) enables or hides the Multiple lines attribute mode. DYNMODE keeps -3 to
3, negative while DYN is off, so that F12 brings the same value back: bit 1 enables Pointer Input (X, Y coordinate
fields at the cursor), bit 2 enables Dimension Input where possible (length and angle fields beside the rubber band), 3
enables both, and 0 turns both off. DYNPROMPT takes 0 or 1 (1 by default, `Requires 0 or 1 only.` for anything else,
saved as `canvas.dynamicPrompt`): 1 shows command prompting and command input near the crosshairs while dynamic input is
on, 0 hides them. SELECTIONCYCLING takes -2 to 2 (`Requires an integer between -2 and 2.` for anything else): 2 (the
default) shows the selection cycling list box placed by `GlobalSettings.SelectionCyclingQuadrant`,
`SelectionCyclingDistance`, `SelectionCyclingStatic` (reusing the position of its first static open for the session) and
`SelectionCyclingTitleBar`, 1 cycles with Shift+Space without the list box, and 0 or negative values turn cycling off
(negative values preserving the 1/2 list-box choice, and Ctrl+W toggling the sign). GRIPDYNCOLOR, the colour of a
dynamic block's custom grips, takes an
index of AutoCAD's colours from 1 to 255, 140 (#00BFFF) by default as AutoCAD 2021 starts; AutoCAD keeps it in the
registry and writes none into a drawing (probe GhDb1), and the window keeps it in the settings file
(`"gripDynamicColor": 140`). GRIPSIZE, 1 to 255 and 5 by default, is the size of the grips (`"gripSize": 5`): a plain grip is a
square 2 × size + 5 pixels across, 15 at 5 and 25 at 10 (see [Hover menus](#hover-menus)).
GRIPMULTIFUNCTIONAL, 0 to 3 and 3 by default (`"gripMultifunctional": 3`), turns the hover menu of a multi-functional
grip on with its bit 2, and its bit 1 turns on Ctrl cycling (see [Hover menus](#hover-menus)): 3 has both, 2 the menu alone, 1 Ctrl alone, 0 neither.
SELECTIONPREVIEW, 0 to 3 and 3 by default (`"selectionPreview": 3`), controls live selection preview on the canvas as
AutoCAD 2021 does: bit 1 previews when no command is active, bit 2 when a command asks for objects (`Select objects:` or
a single-object prompt), 3 both and 0 off; prompts that do not ask for objects (such as point prompts) show no preview
whatever its value. Both bits are also exposed as the two ticks under Options › Selection › Selection Preview
("When a command is active" and "When no command is active"). While a window or
crossing selection box (or a closed lasso) is dragged on the canvas, each render tick runs the same window/crossing
query as final selection, excludes the objects PREVIEWFILTER names (those on locked layers, by default) and objects filtered out by the active prompt, highlights all of them up to 100 000
(a window over 3 000 lines highlights all 3 000; over more than 100 000 objects it highlights the first 100 000 by the value of the handle, not by its text, so "FF" comes before "100"; a frame over 100 000 lines costs 88 ms, over 300 000 189 ms), and draws previewed and hovered items in their colour mixed
halfway to the selection colour and one device pixel thicker on the canvas only (never in plots or PDF output).
PREVIEWFILTER, 0 to 63 and 3 by default as AutoCAD 2021 starts it (read in accoreconsole and in the AutoCAD 2021 window; AutoCAD keeps it in the registry
and writes none into a drawing, and the window keeps it in the settings file), leaves objects out of both: of the highlight
under the cursor and of the preview of a window, crossing or lasso box. It is a sum of bits: 1 objects on locked layers, 2
objects in external references (a reference to one), 4 tables, 8 multiline text, 16 hatches, 32 objects in groups. With 3 a
line on a locked layer and a reference to an attached drawing show no preview, and a hatch, an MTEXT or a block do; 0
previews every one, and 35 leaves out the objects in a group too. Setting it clears the preview shown. It is set from the command line
(`PREVIEWFILTER`, AutoLISP `setvar`); Options' Visual Effect Settings, which has its Exclude boxes, is not built yet. Blocks inserted
as a block are not external references: a plan whose sheets were bound or inserted as blocks highlights them as before. Bit 2 looks at the reference under the cursor only: an external reference nested inside a plain block is highlighted with its block.
The window keeps PICKBOX, GRIPSIZE, APERTURE and POLARANG in the settings file as it keeps DYN and the snaps
(`LWDISPLAY` is kept in the drawing's `$LWDISPLAY` while a drawing is open, and in the settings file only with no
drawing open or from Global settings), POLARANG 30 written `"polarAngle": 30`, and POLARMODE too: its 2 runs
the lines of object snap tracking on every polar angle (0, AutoCAD's default, runs them level and upright alone), and its 8
acquires a point only with Shift held; its 1 counts the polar angles from the last segment drawn, a line or the end of
an arc (from the X axis while none is drawn), and its 4 holds the additional angles of POLARADDANG as they are, not their
multiples. POLARADDANG takes up to ten angles parted by semicolons, read in the drawing's angle units and kept from 0 up
to 360 as the drawing writes angles: `33.5;-10` is kept as `33.50;350.00` at AUPREC 2, `.` empties it, and `10;;20`
gets "Cannot set POLARADDANG to that value."; the settings file keeps it as `"polarAddedAngles"`. The Polar Tracking tab
of Drafting Settings sets them too: Additional angles with its list, New opening a row at its end that Enter or a click
elsewhere keeps where it reads as an angle ("Not an angle." otherwise, the row kept open) and Esc drops, Delete, ten at
most; Track orthogonally only or using all polar angle settings; Absolute or Relative to last segment; Apply writes
POLARMODE with its 8 kept. While polar tracking holds the cursor, with DYN off, a dotted path runs from the base point
through it to the edge of the view and the tip by the cursor says `Polar: 183.8478 < 45°`, the distance in LUNITS and
LUPREC and the angle in AUNITS and AUPREC from the X axis of the UCS, or `Relative Polar: 100.0000 < 90°`, counted from
the last segment, where POLARMODE 1 counts from one. AUTOSNAP's bits are AutoCAD's: 1 the marker, 2 the snap's name by the cursor, 4 the magnet (off, the rubber
band stays at the cursor while the marker shows the snap, which a click still takes), 8 POLAR, 16 OTRACK, 32 the tip
of ortho, polar and tracking, accepting `-32768` to `32767` and preserving any higher or sign bits on readback; the marker, tips and magnet are kept for the session of the window. OSNAPCOORD (`0` to `2`, `2` by default) controls whether running object snaps override typed or scripted coordinates (`0` snaps all entered coordinates, `1` never snaps entered coordinates, `2` snaps coordinates entered by scripts and AutoLISP `command` calls while typed keyboard input wins), and OSOPTIONS (`0` to `7`, `3` by default) suppresses object snaps on hatch pattern lines when bit `1` is set (`SOLID` hatches never snap). Both are undone by `U`, as in AutoCAD 2021. FILEDIA 0 makes PNGOUT,
JPGOUT, BMPOUT and the window's SAVEAS ask for the file on the command line, as in a script; CMDDIA 0 makes PLOT ask
-PLOT's prompts, and either 0 makes TEXTEDIT ask an attribute definition's tag, prompt and default. Both are kept by the session, as ATTREQ. ATTDIA 1 makes INSERT ask the attribute values in
the Edit Attributes dialog, as ATTREQ 1 asks them.
CECOLOR, CELTYPE and LTSCALE typed alone ask their own prompts, as before (`Enter new object color [Truecolor/COlorbook]
<BYLAYER>:`); SETVAR asks them in its words, a text in quotes, `<"ByLayer">`. A window adds its own with
`registry.AddVariable(CadSystemVariable.Integer(...))` or `CadSystemVariable.Real(...)`. Each variable also carries what the
System Variables window (SYSVDLG, see [the window](app.md#the-system-variables-window)) shows of it: one line on what it is for,
in OpenCAD2D's own words; the rule it takes, drawn from the limits it was made with (`A whole number from 0 to 32767.`); its
kind, with On/off for a switch; and where its value is kept, in the drawing, in the app's settings file or for the session
only. SYSVDLG asks the window to show the window; where none does, it writes
`The System Variables window needs the app; SETVAR works at the command line.`

### NCOPY, FLATTEN, TCOUNT, TORIENT, BLOCKREPLACE, COPYM and BCOUNT

NCOPY is AutoCAD's command and the others are its Express Tools. Each is one undo step, runs from AutoLISP's `(command ...)`
and works in the Block Editor. A command that opens a dialog in AutoCAD asks on the command line here.

- **NCOPY** copies the objects picked inside a block reference or an external reference, where they stand, and then asks for
  `Specify base point or [Displacement/Multiple]` as COPY does (after Multiple, `[Displacement]`; AutoCAD 2021 offers no
  mOde here). A pick takes the object nearest to the point: a circle of radius 100 picked on it is taken over a line 4
  away, a polyline 20 wide is picked on its border, 10 from its centre line, and the empty corner of a triangle's box picks
  nothing. A fill counts as nearest anywhere inside it. What a frozen or off layer or an XCLIP hides is not taken. A line 10 long held by a block inserted at scale 2 is
  copied 20 long, a circle of radius 5 in a block scaled (2, 1, 1) comes as an ellipse of radii 10 and 5, and an object
  picked in any cell of a MINSERT is copied where the first cell has it, a layer 0 object keeping layer 0 there. An attribute of
  an insert that is inside a block or a reference comes as an attribute definition of its tag, its value the default and the
  prompt; one of an insert of the space itself is not copied: `1 objects were invalid for COPY`. A table and a multiline are
  picked on their lines and copied whole. A table comes out of an insert at the image of its point, along the image of its
  direction and never mirrored, its columns and rows scaled as the insert scales them, its words scaled as its rows are and
  its margins left as they are, a row its words no longer fit raised (out of an insert at 1 by 3 a title of 6 is 18; at a
  fifth, a title row of margins 1.5 comes to 4.6). Out of a sheared insert it comes square, along the image of its
  direction, its columns and rows as long as the images of the ways along and across them. A PDF underlay is copied out of an external reference and not out of a block
  (`No valid objects selected for NCOPY.`), as AutoCAD 2021 does. `Settings` chooses Insert or Bind, kept for the session: from a reference `ref`, the
  layer `XL` is `XL` with Insert and `ref$0$XL` with Bind, the dimension style `DS` then `ref$0$DS` and its arrowhead
  block `NB` `$0$NB`; a multileader style keeps its name. NCOPY takes no object of the space itself and no selection made
  before, and it copies from a block on a locked layer.
- **FLATTEN** puts the objects selected on the XY plane with a normal of +Z and no thickness. A circle tilted by the normal
  (0, 0.6, 0.8) becomes the ellipse of ratio 0.8 that it shows from above, a vertical XLINE or RAY a point, a tilted arc of a
  polyline eight arcs that follow it. A block that is not flat is replaced by a flat copy `NAME-flat-1`, where the copy is
  flatter in something; where nothing in the block can be flattened the block stays. A tilted reference to a block with
  depth, or one seen edge on or sheared from above, is taken apart. A second FLATTEN of the same objects changes nothing
  (AutoCAD 2021 makes `NAME-flat-1-flat-1`). `Remove hidden lines?` is asked as AutoCAD asks it; a flat drawing has none to
  remove. What it cannot put flat stays as it was and is counted (`2 object(s) could not be flattened.`): a tilted table,
  dimension, multileader, hatch or external reference, a tilted MINSERT, a text seen
  from behind, a SOLID or 3DFACE standing on edge, a mesh or 3D solid, and an unnamed block drawn off the plane. A level external reference is moved to Z 0; what it holds is not changed or
  counted.
- **TCOUNT** numbers TEXT and MTEXT sorted by X, by Y or in the order selected, from `start,increment` (`05,5` gives 5, 10,
  15), as Overwrite, Prefix, Suffix or Find&replace. Each paragraph of an MTEXT takes a number of its own, and its formatting
  stays.
- **TORIENT** turns texts and the attributes of block references about the middle of their words: to one angle, or with
  `Most Readable` by half a turn where they read upside down (above 90 degrees up to and including 270). A text not parallel
  to the current UCS, one seen from behind too, is left out.
- **BLOCKREPLACE** and **-BLOCKREPLACE** make every reference of one block, nested and changed dynamic ones too, a reference
  of another, where it stands and as it is scaled, turned and layered; references on locked layers stay. A block is typed,
  listed with `?` or taken from an object with `=`, and `Purge unused blocks?` can remove the old one, saying so where it is still referenced and stays. The prompts after the
  first are our own: they are not measured in AutoCAD.
- **COPYM** copies with `Repeat` (the last step again), `Divide` (30 into 3 puts copies at 10, 20 and 30), `Measure` (every
  15 along 40 puts them at 15 and 30) and `Undo`. AutoCAD's dynamic `Array` option is not there.
- **BCOUNT** lists how many references of each block the objects selected hold, or the whole space on Enter:
  `OLD.....2`. The layout of the list is our own: it is not measured in AutoCAD.

### Hatches: what bounds them, what moves them, origin and turned axes

As AutoCAD 2021 does, measured in its console:

- **What bounds an area.** Besides lines, arcs, circles, ellipses, splines, polylines, texts and blocks, a pick or Select
  objects takes a REGION (every loop of it, holes too), a WIPEOUT, a level 3DPOLY (at any height; one that climbs bounds
  nothing) and, for a pick, XLINEs and RAYs, in blocks too: four XLINEs round a square of 100 hatch the square. An XLINE or a
  RAY has no far end for HPGAPTOL to close: two XLINEs 1 apart with a tolerance of 5 bound nothing. The words of a
  dimension and of a multileader are a text island, as any text. A SOLID bounds nothing. BOUNDARY finds areas with the same finder and, as for
  texts, leaves the words of a dimension out.
- **The same area twice.** A point in an area already picked says `This area has already been specified.`; an object selected
  twice makes one loop.
- **ADd boundaries** (-HATCHEDIT) flags its loops by where they lie: a circle selected inside the square hatched is outermost
  (16), one outside it external (1); a square round it is external and the old outer loop outermost. Moving an island out of
  its hatch, or back, changes the flags in the same way.
- **STRETCH** moves a hatch whole where the window holds the centre of the box round the hatch; a corner or a side of the
  window that stays clear of the centre leaves it. An associative hatch follows its boundary where STRETCH moved any of it,
  and stays associative; where the window holds the centre and no boundary point moved, the hatch moves alone and lets its
  boundary go.
- **Walls moved along a longer line** keep their hatch associative: an alcove of three lines MOVEd along the wall it closes
  against still bounds it.
- **UCS.** A new hatch turns its pattern to the current UCS, on top of the angle asked (ANSI31 at 0 under a UCS turned 45
  runs its lines at 90 degrees of the world), and takes the UCS origin as its origin; HPORIGIN holds a point of the UCS.
  Gradients are not turned.
- **Lines laid anew** take the UCS of that moment: a pattern, scale or angle changed in Properties or by a grip, a new
  origin, MATCHPROP, -HATCHEDIT Properties, ADd and Remove boundaries. A hatch made under a UCS turned 45 and given another
  scale in the world runs at 45 degrees again. A change of layer, colour or island style, MOVE and ROTATE keep the lines.
- **Origin.** HATCHSETORIGIN and -HATCHEDIT Origin move the lines of every annotation scale of an annotative hatch, and a
  change of scale or angle in Properties keeps the origin of a pattern whose first line starts off it (AR-CONC).

## Solids, surfaces and regions

A 3DSOLID, a BODY, a REGION and a plane or NURBS surface go with the editing commands as in AutoCAD 2021: MOVE, COPY, ROTATE,
SCALE, MIRROR, MIRROR3D, ALIGN, the arrays, STRETCH, BLOCK, WBLOCK, REFEDIT, EXPLODE and BURST of a reference scaled alike,
`-INSERT *name`, PASTECLIP, PASTEBLOCK, PASTEORIG, CHSPACE and NCOPY. A solid 60 by 40 by 30 scaled by 2 is 120 by 80 by 60.
They are drawn by their wires, as [display](display.md#solids-and-surfaces) says, and are picked, snapped and measured by them.
STRETCH moves the whole of one with any of its grip points in the window (one corner of a box is enough; a window over an edge
alone, with no point in it, moves nothing), and one selected without a window. A solid has the grips AutoCAD 2021 gives it: the
ends of its edges, the centres of its whole circles and ellipses, the apex of a cone and the centre of a whole sphere or torus
(a box its eight corners, a cylinder its two centres, a cone the centre of its base and its apex, two spheres in one solid two
centres), each moving the whole solid; a REGION and a plane surface have their corners the same way, and any other surface one
grip, at the centre of its box.

An extruded, revolved, lofted or swept surface cannot be moved yet, nor can a solid whose drawing holds no data of its shape.
A command does the other objects and says which it left: `2 objects cannot be moved (EXTRUDEDSURFACE 1, SWEPTSURFACE 1):
they are left as they are.` CUTCLIP copies such an object and leaves it in the drawing, as no paste could put it at another
point; WBLOCK with Delete keeps in the drawing what the DWG does not hold (`1 object is kept in the drawing: the file does not
hold it whole.`), a surface or a reference of a block that holds one. A block holding one keeps its objects as they stand (BLOCK, above), and EXPLODE leaves whole a
reference it would take such an object from, as it does one scaled unlike along its axes that holds a solid, which AutoCAD
2021 explodes without the solid (`3 were not able to be exploded.`).

## User coordinate systems

UCS sets the system points are typed in: give an origin (or `O`/`Origin`, `M`/`Move`, `3`/`3point`, preserving the Z coordinate of typed 3D origins and points), then a point on the X axis, or type Z and an angle to turn it. A point typed as `10,20` or `10,20,5` is then measured from that origin along its axes (keeping `Origin.Z` and explicit Z), and `*10,20` is the world point; `ID` and `LIST` (including `TEXT`, `MTEXT`, `INSERT`, `XLINE`, `RAY`, `SPLINE` and heavy polylines) report coordinates and planar angles in the current UCS. `UCS OBject` aligns to a picked `LWPOLYLINE` vertex/arc segment or a `DIMENSION` (`TextPosition` and `-HorizontalRotation`), refusing unsupported objects with `This object does not define a coordinate system`. `UCS 3point` re-prompts on coincident/colinear points (`Coincident with first point`, `Points are colinear`), `UCS NAmed ?` loops with 5-space indented axes, `UCS NAmed Restore` re-prompts on unknown names (`Cannot find UCS "<name>".`), `UCS NAmed Delete` reports `Deleted N UCS name(s).`, and `UCSICON All` offers `Selectable` and `Properties`. The grid, ortho and polar tracking run along its axes, the crosshair and the icon turn with it, and the status bar and dynamic input show its coordinates. In a UCS turned a quarter turn, `@100<0` draws a line 100 long up the world's Y. Objects are still saved in world coordinates. UCS NAmed Save keeps a system under a name in the drawing's UCS table, and Restore makes it current again; UCS Previous goes back through the last ten, every UCS option keeping the system it leaves, UCS World in the World UCS and Save and Restore of the current system included (UCS World twice and Previous gives World, as in AutoCAD), and with none left says `No previous coordinate system saved.`. A UCS change is an undo step, as in AutoCAD 2021: U (and UNDO 1) takes the last UCS command back, the current system and the ten kept for Previous together, and REDO puts both again; after a 3point UCS, then World, then U, REDO and U, UCS Previous gives World. UCS NAmed Save, Delete and the rename of a UCS undo too, the name leaving the UCS table or coming back; inside a command or a routine's step the change goes with that step. Once a UCS or drawing edit has been made, the drawing stays modified even if U steps back to the saved point, until saved again, matching AutoCAD 2021's DBMOD. A word UCS does not know is `Point or option keyword required.` and the origin is asked again, and `E`, AutoCAD 2021's hidden Entity, is OBject. UCSICON turns the icon on or off and puts it at the origin or at the lower left per space and per layout viewport (saved in group 74 of the `*Active` VPORT for model space and in group 90 bits 0x20/0x40 of each layout's paper-space viewport id 1 and each floating layout viewport across DXF and DWG as AutoCAD 2021 does: switching tabs or entering/leaving a layout viewport with MSPACE/PSPACE shows that space's or viewport's own icon, while with tiled model viewports it turns in every tile where AutoCAD's does for the current viewport, and All (as well as Apply to all active viewports in UCSMAN) sets every active viewport on the current layout in one undo step), each change one undo step as AutoCAD's (U gives the icon back, and where a layout had no paper-space viewport 1 yet, adding viewport 1 joins that step and notifies the display so U removes it again), PLAN zooms to extents (in both windowed and headless sessions, writing `Regenerating model.` and re-prompting on unknown UCS names), and when `UCSFOLLOW` is 1, changing the UCS automatically runs the same plan-extents update and regeneration notice. UCSMAN (UC, DDUCS) opens the UCS dialog as AutoCAD 2021's, 424 by 361 pixels, on the tab used last. Named UCSs lists Unnamed (only while the current system has no name and is not the world), World, Previous, then the named systems A to Z, letters of either case alike, with a black triangle on the current one and "Current UCS:" above; Set Current (or a double click) moves both at once, and a system not parallel to the view is refused with the line UCS gives, as is Previous with none before it (`No previous coordinate system saved.`). Rename edits the name in place (F2, a second click on the selected row, or the menu); renaming Unnamed saves the current system under the name. A name that is empty, has a control character or one of \ < > / ? " : ; * | , = `, or is taken (World, Previous and Unnamed too, letters of either case alike) is refused with AutoCAD's message ("UCS - Text Length", "UCS - Unsupported Characters", "UCS - Name Already Exists") and the row goes back to editing. Delete takes a row out with no question, and a current system of that name goes on as Unnamed. Details shows the name, origin and three axes to four decimals relative to World, Unnamed or a named system: Org100 (turned 45 degrees at the world's (35.3553, 106.0660)) is origin 35.3553, 106.0660, 0 and X axis 0.7071, 0.7071, 0 relative to World, and 100, 50, 0 and 1, 0, 0 relative to Rot45. Orthographic UCSs lists Top, Bottom, Front, Back, Left and Right with a depth of 0.0000, relative to World or a named system; the depth is the distance of the face's plane from the origin of that system along its normal (Front relative to World with depth 5 has its origin at (0, -5, 0)), set by a double click or Depth, picked in the drawing with Select new origin, or put back to 0 by Reset, and only a face whose Z axis is the world's (Top) can be made current, as the presenter shows the drawing from above. Settings holds On and Display at UCS origin point (UCSICON), Allow Selecting UCS icon (UCSSELECTMODE), Save UCS with viewport (UCSVP), Update view to Plan when UCS is changed (UCSFOLLOW) and Apply to all active viewports, which opens off every time and acts once; the icon's two are those UCSICON ON and ORigin set, `UCSSELECTMODE` is kept for the session (`Not saved`), and `UCSVP` (VPORT `*Active` group 65 / VIEWPORT group 71; always `1` on new `MVIEW` viewports) and `UCSFOLLOW` (VPORT `*Active` group 71 bit 8 / VIEWPORT group 90 bit 8; copied from the active model-space tile on new `MVIEW` viewports) are kept per viewport in the drawing (each undoable as `SETVAR`, `'SETVAR`, AutoLISP `(setvar ...)`, or `UCSMAN`, with `UCSFOLLOW` marking the drawing modified and `UCSVP` set alone leaving a clean drawing unmodified except on a layout with no paper-space viewport 1 yet (where creating viewport 1 modifies the drawing) — model-space undo, `UCSFOLLOW` giving `DBMOD = 4` and `UCSVP` alone leaving `DBMOD = 0` are measured in AutoCAD 2021, while undo inside a layout viewport is the presenter's reading as the 2021 console did not take it back — and joining the single `UCSMAN` undo step on OK so U puts all five boxes back,
as AutoCAD 2021 does, while changing nothing visually in a 2D view). Nothing reaches the drawing until OK, and OK is one undo step named UCSMAN whatever the dialog changed (nothing changed, no step); Cancel, Esc and the close button change nothing. AutoCAD has no typed UCSMAN, so with no window it says `UCSMAN is shown by the window` and points to UCS NAmed, and in the Block Editor it is refused. A UCS read from a file that is not in the plane of the drawing is listed but not made current: the presenter shows the drawing from above. The 3D options (X, Y, Face) say they are not available in a 2D view.

## Object snaps

[`ObjectSnap`](xref:OpenCAD2D.ObjectSnap) turns the cursor into the point a click takes: an object snap, or the
snap grid, or ortho, or polar. It works from the display items under the aperture, through a space's [`PickIndex`](xref:OpenCAD2D.PickIndex), so the
lines and arcs of an INSERT snap where the INSERT places them.

```csharp
var snap = new ObjectSnap(Tolerance.Default);
snap.Snap(document.GetPickIndex(document.ModelSpace), new GeoPoint2(99, 1.5), 5);    // Endpoint (100, 0)
snap.Snap(document.GetPickIndex(document.ModelSpace), new GeoPoint2(50.3, 0.4), 5);  // Midpoint (50, 0)
```

| Property | Default | |
|---|---|---|
| `Modes` | Endpoint, Midpoint, Center, Quadrant, Intersection | a [`CadSnapModes`](xref:OpenCAD2D.CadSnapModes) set with AutoCAD's OSMODE values (Endpoint 1 to Parallel 8192); Node, Insertion, Perpendicular, Tangent, Nearest, GeometricCenter, ApparentIntersection, Extension and Parallel can be added |
| `IsOn` | true | F3 |
| `Tracking` | off | F11, object snap tracking |
| `Ortho`, `Polar`, `PolarAngle` | off, off, a quarter turn | F8, F10 |
| `GridSnap`, `GridX`, `GridY`, `GridOrigin` | off, 10, 10, the origin | F9 |

AutoCAD's order is kept. A snap to a point near the cursor (endpoint, midpoint, centre, quadrant, intersection, apparent
intersection, insertion, the crossing of two tracking lines) wins, the nearest of them first; then a snap the object under
the cursor gives wherever its point lies (perpendicular, tangent, the centre of a circle whose rim is under the cursor, the
insertion point of a block or a text under it); then a point on an extension, a parallel or a tracking line; then nearest.
Where none is found the cursor is put on the grid, then held level or upright from the base point (ortho) or on a polar
angle. So an object snap under the aperture beats grid snap, ortho and polar tracking, as AutoCAD 2021's help has it:
"Ortho is ignored when you enter coordinates or specify an object snap" (About Orthogonal Locking), and "coordinates
and object snaps take precedence over an angle override", which itself overrides Grid Snap, Ortho mode and PolarSnap
(About Specifying Distances, Lengths, and Angles). A point typed at the prompt is taken as typed, never snapped. With
SNAP and OSNAP on and a grid of 10, LINE's next point from (1 000, 500) with the cursor at (3 987, 2 988) takes the
endpoint (4 000, 3 000), 3 905.12 long, not the grid point (3 990, 2 990). The entities of a file with no handles, as
one of R12 written by hand, snap as those of any other: the document gives each a handle on opening it (see [The document](display.md#the-document)). The result is a
[`CadSnapResult`](xref:OpenCAD2D.CadSnapResult): the point, which
[`CadSnapKind`](xref:OpenCAD2D.CadSnapKind) gave it, the handle of the object, and the dotted `Tracks` drawn
to it.

Extension, Parallel and tracking work from points acquired by resting the cursor, as AutoCAD's do: `Acquire` is called
when the cursor pauses (the window waits half a second), and lets go a point rested on again; seven are kept at most, and
`ClearAcquired` lets them all go once a point is taken. A line from (0, 0) to (100, 0), its end rested on with Extension
on, gives (150, 0) to a cursor at (150, 0.4); with tracking on instead, it gives (100, 30) to a cursor at (100.4, 30), and
with a second end acquired at (200, 50), the crossing (100, 50) of the two tracking lines. Parallel acquires the line
under the cursor and holds the rubber band along the line through the base point parallel to it. Apparent Intersection
gives where two objects under the cursor would cross run on, lines as endless lines and arcs as whole circles: two lines
(0, 0) to (98, 0) and (100, 2) to (100, 50) give (100, 0). With one object under the cursor it offers it as the first of
an Extended Apparent Intersection; a click picks it (`TakeFirstObject`) and takes no point, and the object under the
cursor after gives where the two would cross. Insertion gives the insertion point of an INSERT from anywhere on its lines,
the point a TEXT, an MTEXT or an attribute is placed by, and the single text position (group `11`) of a DIMENSION.
Ellipses and splines carry parametric curve metadata for snaps without altering their display vertices: an ELLIPSE gives
its centre (`CEN`), axis quadrants (`QUA`, staying on the ellipse axes even in a rotated UCS), arc-length midpoint
(`MID`), closed-form `TAN`, and sampled-bisection `PER` and `NEA` (plus `END` on an elliptical arc), and a SPLINE gives
its chord-length-refined `MID` and sampled-bisection `PER`, `TAN` and `NEA` (plus `END` on an open spline); neither gives
`GCE`. Closed polylines with bulge arcs (including two-vertex circular polylines) compute their exact analytical area
centroid for `GCE`. Pattern HATCH lines snap for `END`, `MID`, `NEA`, `INT` and `PER` (never `GCE`) when `OSOPTIONS` bit
`1` is clear and are ignored when bit `1` is set; `SOLID` hatches never snap. In 3D, `INT` requires both objects
(including transformed sub-entities inside `INSERT` blocks) to meet at the same world Z, skew `APP` returns the Z of the
later-drawn object, and `ID` and AutoLISP `(osnap)` report the snapped entity's Z unless `OSNAPZ` is `1`. `-OSNAP` works
in Core as well as the window (a session with no window has an `OSMODE` that starts at 0, so that typed points stay exact, and `'-OSNAP` runs inside another command), accepting `OFF` or empty Enter to clear `OSMODE` to `0` and clearing bit `16384` whenever
a mode list is entered; `STATUS` prints bit `1024` as `Gcenter` and matches AutoCAD 2021's formatting when bit `16384`
is set.

TAN and PER taken on an object before the point they are measured from is known are deferred, as AutoCAD 2021's: at LINE's
first point, and at every point of CIRCLE 2P and 3P, clicked or typed after the override or given by a running snap.
LINE TAN then TAN on circles of 10 about (0, 0) and of 20 about (50, 0), picked at their tops, is the common tangent from
(-2, 9.798) to (46, 19.596). CIRCLE 2P ends its diameter square on each object taken (TAN and PER alike): the two circles
picked at (10, 0) and (30, 0) give the circle of 10 about (20, 0). CIRCLE 3P takes TAN as touching the object and PER on a
line as the circle that has its centre on it. PLINE defers nothing, as AutoCAD 2021 defers nothing there: TAN and PER at its
start are measured from the last point.

A second point that gives no answer is refused and asked again, the object still held: a point inside the circle of a
deferred TAN, or a second TAN on a circle within the first, writes `No tangent possible`. CIRCLE 2P with TAN at both ends
on two lines writes `Diameter can't be tangent to two lines.` A deferred TAN or PER is taken on an object of the current
space only: on a layout, an object seen through a viewport is not deferred on (AutoCAD 2021 defers on it); a later point
with TAN or PER is measured through a viewport.

A raster image is selected by its frame, as AutoCAD 2021 selects it: a click, a crossing box, a fence or a crossing polygon
wholly inside a picture takes nothing of it, a window round it and a box or fence meeting an edge take it. An OLE object
is taken anywhere on it.

A typed INT answered by one object, and then another after ` and`, takes their crossing run on, at one height only: the line
(0, 0) to (10, 0) and the line along x = 20 from y 5 to 15 give (20, 0), and where there are two crossings the one nearest
the second point. With OSOPTIONS 4, END takes no end of a dimension's extension line at its origin, the point DIMEXO from the
point dimensioned; the far end, the middle and the nearest point of the line are taken still.

An XLINE and a RAY snap along their whole length, as AutoCAD's do: Nearest, Perpendicular and Intersection (with lines,
arcs, circles and other xlines and rays) however far from their base points, and none behind the base point of a ray. The
base point of a RAY is its endpoint, and the root point of an XLINE its midpoint, as AutoCAD gives MID for an xline.
Extension runs on back from the base point of a ray, Parallel follows either, and Apparent Intersection runs both on as
lines. An xline along (1, 1) through the origin and the line from (100, 0) to (100, 500) give the intersection (100, 100);
a ray along +X from (100, -500) gives the perpendicular from (500, 80) at (500, -500), and none from (0, 80).

### Point modifiers

Any prompt for a point, and "Select objects:" and a prompt for one object, takes AutoCAD's point modifiers, typed or chosen from the top of the Shift+right-click menu
(Temporary track point, From, Mid Between 2 Points, Point Filters), through
[`CadCommandSession`](xref:OpenCAD2D.CadCommandSession)`.StartPointModifier`:

| Typed | Asks | Gives |
|---|---|---|
| FROM | `Base point:`, then `<Offset>:` | the offset point: `@dx,dy`, `@dx,dy,dz`, `@distance<angle` and direct distances at `<Offset>:` are measured from the base point in 3D (preserving Z from the base point, direct-distance ray or typed Z; plain absolute `x,y` takes `ELEVATION`), matching AutoCAD 2021 |
| M2P, MTP | `First point of mid:`, `Second point of mid:` | the point midway |
| TT | `Specify temporary OTRACK point:` | no point: the prompt is asked again, `LASTPOINT` stays unchanged (so direct distances and `@dx,dy` offsets still measure from the prior base point or `LASTPOINT`, as in AutoCAD 2021), and while OTRACK is on tracking lines run from the point (even when running OSNAP is off) |
| TK, TRACK, TRACKING | `First tracking point:`, then `Next point  (Press ENTER to end tracking):` until Enter | the point tracked: each next point taken square from the one before, along the axis it lies farther along, upright where it lies as far along both |
| .X .Y .Z .XY .XZ .YZ | `of`, then `(need YZ):` and so on | the coordinates named from the first point, the rest from the second |

LINE with FROM, the base point 100,50 and the offset `@30,20` starts at (130, 70); M2P between (0, 0) and (100, 40) gives
(50, 20), and M2P at the radius of a circle centred at (0, 0) between (0, 0) and (60, 80) gives a radius of 50. CIRCLE
with TK from 100,0 and a click at (130, 50) centres the circle at (100, 50), the middle of a plate 200 by 100; a distance
typed at `Next point` runs along the axis nearest the cursor, so 60 with the cursor at (80, 10) reaches (60, 0). `.X` of (30, 999) with (888, 40) gives (30, 40). Chained filters accumulate into one active filter as AutoCAD 2021 does: `.X` of `10,20`, then `.Y` of `30,40` prompts `(need Z):` and accepts a single number (`50`) or `.Z` directly, and `.X` followed by `.YZ` finishes immediately. At `(need YZ):` the answer is a point whose Y is taken,
`40,3` giving Y 3 as AutoCAD 2021 gives it; where one coordinate is asked, a number alone is that coordinate. Z, which a
plan has none of, is asked as AutoCAD asks it and kept: `.XY` of `100,200` with `50` at `(need Z):` gives (100, 200, 50), a Z taken
from a point is its own (typed, or that of the object it was snapped to), and M2P between (0, 0, 10) and (100, 0, 30) gives
(50, 0, 20). Coordinates are those of the UCS. Each point a modifier asks
may be snapped (END typed, or the menu). A modifier may be given by another at its prompt, as FROM with M2P for its base
point; AutoCAD 2021 takes TT and TK only at the command's own prompt or inside M2P, inside TT and TK only M2P, FROM and
the filters inside FROM, M2P and a filter, and M2P not inside M2P. One it does not take is text that is no point: typed,
or chosen from the Shift+right-click menu, the command line says the prompt and the word (`Base point: _tt`) and then the
refusal below, and asks again; M2P chosen inside M2P says "Point or option keyword required.", and the text goes to the
prompt it was typed at as text, never as a modifier. Enter or text at TT's or a filter's prompt, and Enter at FROM's, go to the prompt they were typed at, so Enter at FROM's `Base point:` at LINE's
next point ends the LINE; FROM asks again for text, M2P for text and Enter, saying "Point or option keyword required."
where the command's prompt has options and "Invalid point." where it has none; TK says "Invalid 2D point.", at
`First tracking point:` going back to the command's prompt, and Enter at its `Next point` ends tracking. Esc cancels
the command.

At "Select objects:" (and at a prompt for one object, and at the corner of a window or the point of a fence) AutoCAD 2021
takes them all, typed with or without the underscore or chosen from the menu, which is shown there as at any prompt for a
point: the point a modifier gives picks as a click does, `Select objects: _from`, `Base point: 0,-10`, `<Offset>: @50,10`
then `1 found` for a line from (0, 0) to (100, 0), M2P from (0, 0) and (100, 0) and TK ended by Enter the same; a point on
no object is the first corner of the window, `Specify opposite corner:`, which takes a modifier too (FROM with an offset
of @110,60 from (0, 0) ends a window from (-10, -10) over two lines, `2 found`); at a prompt for one object a point on none
asks again. TT gives no point: `Specify temporary OTRACK point:` and `Select objects:` is asked again, the
object snaps taken as typed, `END`, or chosen (the click is snapped to the endpoint found near it, and the object is picked
there). A word of the selection typed at FROM's `Base point:` leaves FROM and is that option (`ALL` takes all, `W` asks its
corners, `A` at `(ssget ":S")` asks `ALL or AUto?`), as AutoCAD 2021 does; M2P takes no words. Text no modifier takes is refused as that prompt refuses text, `*Invalid selection*` with `Expects a point or` and
the options, FROM, M2P and TK's `Next point` asking their own prompt again, and the others handing the text to `Select
objects:` and asking it again; Enter at TT's or a filter's prompt or at FROM's ends the selection as Enter does. A point
typed at "Select objects:" that lies on no object starts the window as well, `Select objects: 150,150` then `Specify opposite
corner:`.

A point typed after an object snap override, `END` or any of the others typed or chosen from the menu, is snapped as AutoCAD
2021's console snaps it; a word takes AutoCAD's international underscore, `_END` and `_mid` being END and mid, and is taken
wherever it is typed or fed: the command line, a plugin's macro, a routine's `(command "_LINE" "_END" '(60 1))`, a script
line, `-OSNAP`'s list (`_END,_MID`) and Remote; `'_END` is the transparent form and no snap, as in AutoCAD, at a point,
distance or angle prompt (for example, `_END` at `CIRCLE`'s radius prompt), at "Select objects:" and at a prompt for
one object (`CadCommandSession.SnapOverride` and `SnapAperture`, which the window sets with the snap's own and the
cursor's aperture): the objects within the aperture of the point are looked at, and the snap point of any of them
nearest the point is the answer, wherever it lies on the object,
so with END, an aperture of 1.3 and a line from (0, 0) to (100, 0), 60,1 is (100, 0); with no object within the aperture
the line `No Endpoint found for specified point.` is written (`Midpoint`, `Center`, `Quadrant`, `Node`, `Insert`, `Perpendicular`,
`Intersection`, and no name for NEArest, TANgent, GCEnter, APParent, EXTension and PARallel: `No found for specified point.`),
then the words of the prompt, `Invalid point.` or `Point or option keyword required.`, or `*Invalid selection*` and the options
at "Select objects:" and at a prompt for one object, and the prompt is asked again, the override spent. The corner of a window
and the point of a fence or a polygon are snapped the same way, typed or clicked (a click that starts or ends the implied
window takes the snap `END` or the menu chose); where nothing is found there the words are `Invalid window specification.`
(the first corner asked again, the opposite corner of the implied window asked as it was) or `Invalid response.` (the same
prompt asked again). INTersection and APParent over two objects give their crossing, the one nearest the point; over one
object the command line asks ` and` for a second, answered by a point on it (typed or clicked), and gives the crossing of the
two, a line over a circle that cross twice giving the crossing nearer the second point; with no crossing it says `No
Intersection found for specified point.` (`No found for specified point.` for APParent) and the words of the prompt INT was
typed at, and text at ` and` is refused as that prompt refuses it, Enter answered by it; so is an object snap there, END or
`_end` typed or chosen from the Shift+right-click menu, written ` and END` and then the prompt's refusal, and the prompt INT
was typed at asked again. A click over one object does the same on the canvas, ` and` asked at `Select objects:` too, and
the click that answers ` and` is taken as it lies, with no snap of the ones that are on. A box dragged at `Select objects:`
with `END` waiting takes it at the corner the drag began at and spends it. EXTension and PARallel, which need
the cursor to rest on an object, find nothing at a point typed, and GCEnter finds the centroid of a closed polyline the
point lies on and nothing elsewhere. The command line writes the snap chosen as `_per to`, `_nea to`, `_tan to` and `_par to`,
`_non` with no trailing word, and the others as `_end of`. A number alone at a corner of a window, a point of a fence or `Select objects:` (`W`, then `1`)
is that far from the last point along the rubber band, as at any prompt for a point. NONe leaves the point as typed;
PERpendicular and TANgent defer on `LINE`'s first point until the second point is given (solving `_TAN` to `_TAN`, `_TAN` to `_PER`, `_PER` to `_TAN` and `_PER` to `_PER` across circles, arcs and lines) and fall back to `LASTPOINT` in single-point commands such as `ID`.

BREAK says `No object found` to a point on nothing, where LAYOFF, LAYFRZ, LAYLCK and LAYULK say `Nothing Selected.`, each
asking again. LAYOFF and LAYFRZ write `Current settings: Viewports=Vpfreeze, Block nesting level=Block` and ask `Select an
object on the layer to be turned off or [Settings/Undo]:` (`frozen` at LAYFRZ); Settings asks `Enter setting type for
[Viewports/Block selection]:` and then `In paper space viewport use [Vpfreeze/Off] <Vpfreeze>:` (`[Freeze/Vpfreeze]` at
LAYFRZ) or `Enter Block Selection nesting level [Block/Entity/None] <Block>:`, text that is none being `Invalid option
keyword.`; the settings are each command's own and kept for the session. Block selection decides which layer a pick on a block
reference takes, as AutoCAD 2021's console does over blocks three deep (a reference BO on LB holding a reference BI on LN
that holds a line on LI): Block takes the reference the object picked is in, the innermost (LN), Entity the object itself
(LI; a line on layer 0 is layer 0, and layer 0 being current is asked about), None the reference picked (LB); a pick on a line
BO holds directly is LB at Block and None and its own layer at Entity. The nested object is the one whose box, put where the
blocks draw it, holds the point within the pick aperture, the smallest where several do, the way REFEDIT picks a nested
object; the objects of an external reference are gone into as those of a block are, and their layers are those of the drawing
the reference names under its name (`grid|WALL`, layer 0 staying layer 0; an xref inside it is gone into too and its layers
are named after it, `column|WALL`, as AutoCAD 2021 names them, not `grid|column|WALL`; where the drawing has no record of
the layer (a file a program that keeps no xref-dependent layers wrote), the layer of the reference the object is in, the nested one for an
object of an xref inside an xref, is turned off and the command says `Layer "grid|WALL" is not in the drawing: the layer
of the external reference is used.`): in an xref `grid` holding a line on WALL, a circle
on FURN and a block B on FURN with a line on WALL, a line on layer 0 inside a block of an xref (B on FURN) takes the layer of that block, `grid|FURN`, at Block, as one inside a block of the
drawing does, and "0" at Entity; where that block is itself on layer 0, inside one on FURN, a pick on its circle turns off layer 0, as
AutoCAD 2021's console does (the layer of the innermost reference); a text of an xref is picked anywhere on its box (a TEXT 400 mm long picked at its middle or its far end, an
MTEXT, a text inside a block), not only by its insertion point. A block that holds a text is reached by the box of what it holds, the text by its words, moved to where the reference places it: for a
block turned at an angle that is the box of the turned box, a little larger than the text itself, and a pick in the corner it adds still takes the block. LAYOFF at Block turns off `grid|WALL` for a pick on the line of the xref,
`grid|FURN` for one on its circle, and for one on the line inside B the layer of B, `grid|FURN`; Entity gives `grid|WALL` for
that last pick; None gives the layer the xref's INSERT is on, as AutoCAD 2021's console does. Viewports decides what a pick in a viewport worked through
does: at Vpfreeze the layer is frozen in that viewport alone (`Layer "WALLS" has been frozen in this viewport.`, the layer
still on and thawed in the others, U thawing it there) and at Off (Freeze at LAYFRZ) it is turned off (frozen) everywhere;
on the Model tab and on the paper of a layout the layer is changed everywhere whatever the setting. The current layer is
asked about with `Layer "WALLS" is current, do you want to turn it off? [Yes/No] <No>:` (`Vpfreeze it` for a viewport), and
LAYFRZ says `Cannot freeze layer "WALLS". It is the CURRENT layer.` of it with one space after the full stop, where -LAYER
has two. U says nothing while a layer is turned back and `Everything has been undone.` with none left. Enter at LAYLCK and LAYULK says `Nothing selected.` and asks again. ARRAYRECT and ARRAYPOLAR ask for the levels as for
the rows, `Specify the distance between levels or [Total/Expression] <1.0000>:` after the number, Total being `Enter total
distance between start and end levels <...>:` (columns and rows the same), and a distance of nought at either is `Value must
be nonzero.` and asked again.

## Grips

[`CadGrips.Of(entity)`](xref:OpenCAD2D.CadGrips) lists the grips of an entity, each a
[`CadGrip`](xref:OpenCAD2D.CadGrip) with its index, its [`CadGripKind`](xref:OpenCAD2D.CadGripKind)
and its place; `document.GripDrag(handle, index, point)` drags one, as one undo step.
[`CadGrips.Shown(document, entity)`](xref:OpenCAD2D.CadGrips) honours `GRIPS` (`0` hides all grips, `1` hides polyline
segment midpoint grips, `2` shows all) and hides grips on locked-layer objects; on the canvas and model tiles,
`GRIPOBJLIMIT` (`0`–`32767`, default `100`) suppresses all grips whenever the selection exceeds the limit (`0` always
shows grips), `GRIPCOLOR`, `GRIPHOT`, `GRIPHOVER` and `GRIPCONTOUR` control grip colours, and `GRIPTIPS` (`0`/`1`)
toggles hover grip tips.

| Entity | Grips | Dragging |
|---|---|---|
| LINE | two ends, the middle | an end moves it; the middle moves the line |
| CIRCLE | the centre, four quadrants | the centre moves it; a quadrant changes the radius |
| ARC | two ends, the middle, the centre | the middle bends the arc through the point |
| polylines | each vertex (a square), the middle of each segment (a bar along the segment, including the closing segment of a closed two-vertex polyline such as a `DONUT`) | a vertex moves; the middle of a straight segment moves it, of an arc segment bends it; the cursor resting on either opens a menu (see below) |
| 3DPOLY | each vertex (control-frame vertices only when spline-fitted) | moves the vertex while keeping its Z coordinate, refitting a spline-fitted 3D polyline |
| TEXT, ATTDEF | one grip at `Position` for Left-Baseline; two grips (`Position` and `AlignmentPoint`) for Aligned, Fit and all other justifications | Left-Baseline and justified text translate whole; Aligned and Fit reshape between the two endpoints, updating rotation and height or width factor |
| INSERT | the insertion point, any `XCLIP` invert arrow and boundary corners, parameter grips for associative arrays (`ARRAYRECT`, `ARRAYPOLAR`, `ARRAYPATH`), and grips for visible position-unlocked attributes (`ATTRIB`, honouring `ATTMODE`); when `GRIPBLOCK` is `1`, grips of objects inside the block too | the insertion grip and `GRIPBLOCK 1` sub-entity grips move the whole block reference; an attribute grip moves or reshapes that attribute alone; associative array grips adjust counts, spacings, radius and angles; a clip corner reshapes the boundary and clicking the invert arrow toggles inside/outside |
| MTEXT | the location and the corners of its box (top left, top right, bottom left, bottom right; the location first where it is at none of them); the location alone for an MTEXT of no width; for columns, the location and the column width, gutter, corner and height grips (see below) | the location moves it; a corner takes its two sides of the box to the point, which sets the defined width and height, the location staying at the point of the new box the attachment names |
| VIEWPORT | four corners, the middle (the middle alone when clipped by a non-rectangular entity) | a corner resizes the frame, the opposite corner, the scale and the centre of the view kept (including when Display Locked is on); the middle moves the viewport (and its clip boundary, refused when the boundary lies on a locked layer) |
| linear and aligned DIMENSION | the two extension line origins, the two ends of the dimension line, the words (plan dimensions with `Normal.Z < 0` included) | an origin measures anew, the dimension line kept where it is; an end of the line moves the line through the point; the words move as DIMTEDIT moves them |
| radius, diameter and jogged DIMENSION | the chord point (a diameter's two), the centre on `DIMRADIUS` (override centre and jog point on `DIMJOGGED`), and the words | a chord point goes round the circle towards the point; a radius centre moves keeping the radius and aiming the chord point toward the text; override centre and jog point reshape the jogged radius |
| angular and arc-length DIMENSION | the vertex/centre and the two line/arc points (an angle between two lines: the ends of both lines), the arc point, the words | a point measures anew; the arc runs through the point |
| ordinate DIMENSION | the feature, the leader's end, the datum origin, the words | moves that point (dragging the origin re-measures the ordinate; dragging the words moves the leader end with them when `DIMTMOVE` is not `2`) |
| dynamic INSERT | its custom grips, then the insertion point (and clip boundary grips when clipped with `XCLIP`) | a linear arrow sets the distance along its parameter, a rotation circle the angle about its base, a point, polar or XY square its values (an XY corner the one of its axes the end gives); a flip arrow clicked flips; a visibility, lookup or block table triangle clicked lists its values |
| SPLINE | each fit point where it has fit data, else each control point, plus a method-switch triangle at 4 grip sizes right of and below the first point | moves the point and refits or bends the spline (hover menu stretches, adds, removes, sets start/end fit tangent direction, or refines control vertices; clicking or hovering the method triangle switches between fit points and control vertices) |
| HATCH | the centre of its loops' box, plus the vertices and segment midpoint bars (`SegmentMiddle`) (or circle/ellipse quadrants or spline control points) of non-associative boundaries | the centre moves the hatch (hover menu changes scale/spacing, angle or origin); a boundary grip reshapes the loop (polyline/edge boundaries offer polyline hover menus) |
| TOLERANCE | its location | moves it |
| TABLE | the move grip at the top left, column boundary grips on the top edge, stretch grips at top right (width), bottom left (height) and bottom right (both), and the table-breaking grip at bottom middle | moves the table, adjusts a column width or stretches the table width, height or both |
| OLE2FRAME | its four corners (lower left, upper left, upper right, lower right) and its centre | a corner scales the frame about the opposite corner (keeping aspect ratio when Lock aspect is on); the centre moves it |
| MLINE | each vertex of its centerline | moves the vertex and rebuilds the multiline |
| ELLIPSE | the centre, then the ends of the major axis, the minor axis, the major axis opposite and the minor axis opposite (a circle's quadrants in turn); an elliptical arc also its start and its end | the centre moves it; an axis end sets that axis's length to the distance of the point from the centre, its way and the other axis kept, as a circle's quadrant sets its radius (one stretched past the other becomes the major axis, an arc keeping its ends' eccentric angles); an end of an arc takes the angle of the point from the centre |
| POINT | its place | moves it |
| XLINE | the base point, then one grip each side of it along the line, 60 pixels from it | the base point moves the line; either other turns it about the base point to run through the point |
| RAY | the start, then one grip along it, 60 pixels from it | the start moves it; the other turns it about the start |
| 2D SOLID, 3DFACE | each corner (three for a triangle) | a corner moves, its height kept; a triangle's third corner takes the fourth with it |
| LEADER | each vertex | a vertex moves, the others and the annotation staying |
| MULTILEADER | for each leader the own vertices of its lines (the arrowhead first), the landing (where its lines end), the far end of the landing where a straight dogleg with horizontal landing is drawn; then the words' location (plus a text-width triangle when MText has a defined width) or the block's position | a vertex or the landing moves, the library carrying the lines' ends, the words and the other landings as AutoCAD 2021 does (`DxfMLeader.SetVertex`); the far end of a landing and the words move the content and the landings by the way dragged, the leader lines' own vertices staying; the text-width triangle sets MText wrapping width |
| WIPEOUT | each corner of its polygon | a corner moves, the polygon written anew in the frame; a rectangular boundary becomes a polygon of four corners |
| IMAGE, PDFUNDERLAY | four frame corners when unclipped, or the clip boundary's invert arrow and corners/vertices when clipped | an unclipped corner scales uniformly about the opposite corner; a clip corner/vertex reshapes the boundary and clicking the invert arrow toggles inside/outside |
| anything else | none | |

The grips of the xline and the ray stand 60 pixels from the base point as the canvas shows the line (100 drawing units
where a caller has no view, as `CadGrips.Of(entity)` gives them), since the line has no end to put them at; zooming moves
them, and where grips are under the cursor together the nearest is the one it is on. The grips of the multileader are those AutoCAD 2021 shows (the arrowhead, intermediate leader vertices, the landing's two ends, the words);
the order of the grips is the presenter's, and their hover menus are described in the hover-menu section below.
For associative arrays (`ARRAYRECT`, `ARRAYPOLAR`, `ARRAYPATH`), the grip positions and visibility are OpenCAD2D's own
parameter-grip layout and were not measured against AutoCAD 2021's GUI.

The plate's line has `End 0 (0, 0)`, `End 1 (100, 0)` and `Middle 2 (50, 0)`; dragging grip 1 to (120, 0) leaves its end at
(120, 0, 0). A dimension's grips are AutoCAD 2021's, and dragging one rewrites its points of definition and draws its
picture anew, as DIMEDIT does. A dimension of 100 from (0, 0) to (100, 0), its line 30 below, dragged by its second origin
to (150, 10) measures 150 with its line still 30 below; dragged by an end of its line to (20, -60), its line runs 60 below,
and words placed by DIMTEDIT go down with it. Its words dragged to (60, -50) stand there, the line moved to run under them
where DIMTMOVE is 0 and a leader drawn to them where it is 1. A drag that would measure nothing, an origin onto the other,
is refused.

An MTEXT's grips are AutoCAD 2021's too. Its box is its defined width across and its defined height down, or with no
defined height the height of its lines. "II" over "II" in letters 10 high, 240 wide and attached top left at the origin,
has its grips at (0, 0), (240, 0), (0, -26.67) and (240, -26.67). The top right one dragged to (260, -12) leaves the
MTEXT 260 wide with a defined height of 14.67, located at (0, -12); the bottom left one dragged by the same leaves it 220
wide and 38.67 high at (20, 0). The words wrap anew at the new width. The box is never lower than one text height, the
side dragged staying at the point, and a box dragged to no width is refused. In a drawing before R2007, whose MTEXT
holds no defined height, a corner changes the width alone. The canvas draws them as AutoCAD 2021 shows them: the
location a square, the top right a triangle pointing along the MTEXT, the bottom left one pointing down, the bottom right
one pointing into its corner, and the top left a square where the location is elsewhere; the triangles turn with the
MTEXT. Each triangle is as large as a plain grip's square, 15 pixels across at the default GRIPSIZE of 5 and 25 at 10, and
is pink under the cursor and red once clicked, as the squares are.

An MTEXT in columns has the grips AutoCAD 2021's GetGripPoints gives it, each doing what its MoveGripPointsAt does, the
location kept. Two static columns 120 wide with a gutter of 20 and 100 high, attached top left at the origin, have the
location at (0, 0), the column width at (120, 0), the corner at (260, -100), the height at (0, -100) and the gutter at
(260, 0), the last column's top right. Dragged 50 to the right, the column width grip makes the columns 130 wide with no
gutter, as static columns keep their total of 260, and dragged 30 to the left 90 wide with a gutter of 80; the gutter
grip keeps the columns 120 wide and makes the gutter 70, the total 310, and dragged left it stops at no gutter; the
corner does that and sets the height; the height grip sets the height of the columns. Dynamic columns have the same
grips, the corner and the gutter grip at the last column the words fill, but the column width grip keeps the gutter, the
total following, and so does the corner. Dynamic columns of their own heights have no corner and no height grip: a
triangle under the middle of each column sets that column's height. The column past those set, which holds the lines they do not, has its own triangle at the height of its lines, and dragging it sets that column's height (heights 50 and 90, the third column 94.18 high, dragged 10 further down: 104.18). Attached at the right or the bottom, the grips stand
at the other side and grow the other way: attached bottom right the column width grip is at (-120, 0), and 50 to the
right makes the columns 70 wide. A width or a height stops at the text height and a gutter at nought.

EXPLODE breaks an MTEXT into a TEXT for each run of each line, where the picture draws it and of its height, width
factor and slant, with `%%U`, `%%O` or `%%K` before the words of a run lined under, over or through, and a LINE for
the bar of each stack, all in the MTEXT's layer. The runs keep their colours and SHX fonts, as AutoCAD 2021's Explode
keeps them: in an MTEXT of blue, `{\C1;CD}` is a red TEXT, `\C256;` ByLayer, `\C0;` ByBlock and `\c16711680;` the true
colour 0,0,255, and the rest blue; `{\Ftxt.shx;CD}` is a TEXT in a text style `MtXpl_txt_shx` of txt.shx, which the
drawing is given if it has none, in the same undo step. A run in a TrueType font of its own (`\fArial|b1;`) is a TEXT
in the MTEXT's style, as in AutoCAD. Each `%` of the shown words is written as `%%%` so TEXT decoding keeps the words
unchanged: MTEXT `%%c %%% %%65` becomes TEXT `∅ %%%%%%%%% %%%%%%65`.

A dynamic block's custom grips are those AutoCAD 2021 shows, where the INSERT's values put them
([`DxfBlockReference.GetDynamicGrips`](xref:GeometryHelper.Dxf.DxfBlockReference.GetDynamicGrips)), each a `CadGrip` of a
custom kind (`CustomLinear`, `CustomPoint`, `CustomRotation`, `CustomFlip`, `CustomList`) carrying the core grip in
`Custom`; the window draws them in the dynamic grip colour, GRIPDYNCOLOR, of AutoCAD's shapes. A grip dragged, by
`GripDrag` or by the STRETCH of a grip edit, asks a value worked out in the block's own coordinates, which the library
takes to the parameter's value set and works the block out with, into an anonymous block still named by the dynamic block:
the panel of a Width of 100, 150 or 200 at (1 000, 500) dragged by its arrow to (1 180, 530) is 200 wide, one undo step
`GRIP`. While one custom grip is dragged, the STRETCH prompt previews the block worked out at the cursor, as AutoCAD
2021 redraws it: a copy of the INSERT in a drawing of its own, the drawing itself left as it is until the point is picked.
The insertion point's grip comes after the custom grips, as AutoCAD 2021's GetGripPoints gives them (a rectangle of an XY
parameter at (1 000, 500): (1 100, 550), (1 000, 550), (1 100, 500) and the insertion point (1 000, 500)).
An XY parameter shows three grips, as AutoCAD does: its end sets Width and Height; the corner of base x and end y sets the
Height and moves the parameter's base point along x, and the corner of end x and base y sets the Width and moves it along
y, as AutoCAD does: the first corner of a rectangle 100 by 50 dragged by (20, 10) reads Width 80 and Height 60 with the
base point at (20, 0) and the right edge staying at x 100, the second Width 120 and Height 40 with the base point at (0,
10) (probes GhDb1 and GhDy2a). Where an action follows the base point (a stretch or a move of BaseXDelta and BaseYDelta, an
array) the parameter has a base grip too, after the end grip, a linear one on a fresh INSERT as well, and a polar parameter
always has one (the pointer of one polar parameter lists its end and its base grip, and the insertion grip is left out where a
custom grip stands on it, as AutoCAD 2021 left it out for a point parameter at the block's origin): dragged, it moves the
base point, the end point staying (`MoveBasePoint` of the core), the distances it leaves taken to the value set (Width 50
to 300 by 10 dragged by 33 reads 70, the base point at 30), and what follows the base
point follows the drag alone, the bottom and left edges of a plate whose bottom left corner a stretch of the base point
holds starting at (20, 10) after a base grip drag by (20, 10); the INSERT keeps the base point, and the edges stay there at a value
set later (Width 150 typed after a base grip drag by 30 keeps the left edge at x 30, as AutoCAD 2021 did in memory and after DXF and DWG, probe GhDb4a). A drag that would take
a distance to nought or below is refused, the drawing as it was. The end grip of a polar parameter drags the end point
(`MoveEndPoint`), the distance and the angle from the base point taken to their value sets, and the INSERT's history keeps
the GRIPLOC AutoCAD wrote; so do the end grip of a linear parameter, the end corner of an XY parameter, the other two corners of an XY parameter (`MoveCornerPoint`: one `GRIPLOC` of the corner, the base point along the other axis moved in the same drag), the grip of a point parameter and the end grip of a rotation parameter (`MoveEndPoint`, which the presenter uses for each), and a base grip dragged after an end grip is worked out from the edits one after the other (the end grip to (0, 50), the base grip by 30 and the end grip to (35, 0) leave the first line at (45.43, 25.72), probe GhDb4a); the Origin of each parameter is a hidden property and is not listed in the Custom group. A flip grip clicked
flips the block ([`CadDynamicBlocks.Click`](xref:OpenCAD2D.CadDynamicBlocks)); a visibility, lookup or
block table grip lists its values, the one shown ticked (`ValuesOf`), and one chosen is set (`Choose`): a block table
lists its rows, each its cells parted by commas, "100.0000" and "200.0000" for a table of Width, an angle written in the
drawing's angular units (`90`, `100g`, `1.5708r`), and the row chosen, by its place in the list though another reads
alike, sets Block Table1 to its index and Width with it. The right-click menu of a
selection holding a dynamic block offers Reset Block, which runs RESETBLOCK. AutoCAD 2021 read every value the presenter set
so on the library's dynamic samples as the library reads it (96 values, 61 grip edits and 6 resets), and AUDIT found no
error.

A flip that carries the block's base point moves the INSERT, as AutoCAD 2021 moves it: its Door at x 0 flipped about the
middle of an opening 750 wide stands at x 750, its attributes where they were. Of such an INSERT a flip grip works, and a
drag of another custom grip is refused on the command line ("set it back first"), nothing changed. An associative
hatch of the INSERT is not moved with it: its loops are read anew from what the block now draws, as AutoCAD's are, after a
flip and after a stretch or another value alike. Of a hatch made by picking a point, each loop is the area its point lies
in then, or the one nearest it, so a hatch in the smaller of two rooms stays there though it becomes the larger. A
reference selected that closes nothing for a while, as in a visibility state of one line, leaves that line as an open loop
where the hatch has other loops, and is filled again once it closes; where it is all the hatch had, the hatch is no longer
associative.

A block properties table set to match, whose column holds a value twice, shows that property read only in Properties, as
AutoCAD 2021 does; a row of Block Table1 sets it, and so does ActiveX.

## Model space through a viewport

In a layout, model space is worked in through a viewport as in AutoCAD: MSPACE (`MS`), a double click inside a viewport's
frame or the status bar's PAPER button enters it (entering the viewport last worked through, or the layout's newest viewport on first entry), and PSPACE (`PS`), a double click off every frame or the MODEL button
goes back to the paper. [`CadDocument`](xref:OpenCAD2D.CadDocument)`.EnterViewport(handle)` and
`LeaveViewport()` do the same in code, and `ActiveViewport` is the viewport worked through, null on the paper. While one
is, `WorkingSpace` is model space: the commands draw there, picks and snaps work in model units as the viewport shows them,
and the canvas draws the viewport's frame thick, the crosshair inside it alone. A line drawn through a viewport of
Layout1 goes into model space. What reads the objects or the view of the current space reads model space there too, as
AutoCAD 2021's current space is model space: QSELECT, Find and Replace's "Current space/layout", the "Found in model
space" count of the Block Attribute Manager, a click or a double click in a cell of a table of model space, STATUS ("Model
space limits are", "Current space: Model space", the layout still named), Find's Zoom to such a hit, which zooms the
viewport, and -VIEW Save, which saves the viewport's own
view of model space (a viewport 80 by 40 showing model space 60 high saves a model view 120 by 60), not a view of the
paper. PLOT and the sheet's own commands still work on the layout. Ctrl+R goes on to the next viewport (`NextViewport`). MSPACE and PSPACE typed are one undo step
each, named for the command, that U takes back to the viewport worked through before or the paper, as AutoCAD 2021's console
undoes them; so is one that only says "Already in model space.", "Already in paper space." or "There are no active Model space
viewports.", an empty step (the console undid six commands, those three included, one U each). On the Model tab both say
"** Command not allowed in Model Tab **" and make no step. CTAB, the layout shown, is read as `Enter new value for CTAB <"Model">:`
and set by a name in letters of either case, spelled as the layout spells it: one undo step named CTAB, where TILEMODE's is named
TILEMODE and LAYOUT Set's LAYOUT (`TILEMODE 0` and the default layout offered by `LAYOUT` from the Model tab return to the last active paper layout rather than always `Layout1`, switching tabs keeps `$TILEMODE` in sync, and reopening a drawing saved with `$TILEMODE = 0` opens on its paper-space layout); a name that is no layout's, a pattern (`Lay*`), `.` and `?` too, is refused as AutoCAD refuses it,
`Cannot set CTAB to that value.` Find and Replace's Zoom to objects shows the layout of the objects as a tab clicked does, one undo
step. -VIEW Restore in the same space records a view undo step as ZOOM does (one U gives back the view before it, together with its layer snapshot and associated UCS when saved; `-VIEW Save` with `UCSVIEW = 1` writes `UCSVIEW = 1  UCS will be saved with view` and DXF groups 72/110/111/112/79/146/345, while `-VIEW sEttings Ucs` toggles `UCSVIEW`, `-VIEW sEttings` loops back to its menu and then the outer `-VIEW` prompt, `-VIEW Restore` re-prompts on unknown names, `-VIEW Save` prompts `View "<name>" already exists.  Replace it? <N>`, and `-VIEW Orthographic` accepts `Top`); -VIEW Restore of a paper view from the Model tab shows the layout as part of the command's one undo step: one U takes back to the
Model tab, as AutoCAD 2021's console does. A view saved in a layout remembers it (the group 330 of its XRECORD
ADSK_XREC_VTRVIEWINFO, `DxfViewTableRecord.Layout`), and -VIEW Restore shows that layout: a view saved in Sheet 2 and restored from
the Model tab or from Layout1 shows Sheet 2; a view of a file that names no layout is shown in the layout on screen, else the first.
A view of model space restored in a layout says `Restoring Model space view.` and asks `Select Viewport for view:` (the sheet's own
viewport, and a pick that is no viewport, ask again); the viewport shows the whole view, its centre the view's and its height the
view's or the view's width over the viewport's shape where that is more (a view 600 by 400 into a viewport 200 by 100 is shown 400
high, one 900 by 300 450 high), and is the one worked through afterwards, so a second restore goes into it with no question. It is
one undo step, which takes the view and the viewport worked through back.

A double click works through a viewport wherever it lands inside the frame, or inside the outline of a clipped one (VPCLIP),
whether or not the first click of the two had opened the box of `Select objects:` there: that first click, on empty paper,
starts the implied window, and the second ends it (`CadCommandSession.IsImpliedWindow` says that nothing but the window runs)
and works through the viewport, nothing selected. A paper object under the cursor still takes the double click first
(a text opens its editor), and a command that runs takes the clicks as points. A viewport on a layer switched off or frozen is
not drawn and is not worked through (`EnterableViewports`, `EnterViewport`); a layer set not to plot changes nothing.

Object snaps follow what the viewport shows. On the paper the corners, midpoints and sides of a viewport's frame are snapped
to (a clipped viewport is bordered by its boundary object, snapped to as any other), and so is the model geometry seen
through it: a paper LINE or a dimension takes an endpoint, midpoint, centre, quadrant, intersection or nearest point of model
space where the viewport shows it, the aperture in the viewport's scale and the point taken by its view, twist and scale; a
viewport whose view shows the room at 1:20 about (2 000, 1 500) gives the end (3 000, 2 500) of a model line at (200, 150) on
a frame 200 by 150 about (150, 100). Nothing is snapped to model space outside the frame or the clip outline, nor on a layer
frozen in that viewport, and the nearer of a paper object's snap and a model one is taken, except that a Nearest snap, which AutoCAD takes only where no
other lies within the aperture, loses to any other: the end of a model line 2.508 from the cursor is taken over the nearest point of
a paper line under it. The snap names the object of model space and the
viewport (`CadSnapResult.Handle` is the model object's, `Point` the paper's). Worked through the viewport, the snaps are those
of model space in model units, the layers frozen in the viewport left out.

A snap typed (END, MID, INT ... at "Specify first point:") takes the same objects: a point typed on the paper snaps to the
snap point of the model objects the viewport shows within the aperture of the point (in the viewport's scale), however far
the point lies, taken to the paper; a point of the paper's own objects nearer the typed point is taken in its place, and
outside the frame, on a layer frozen in the viewport or beyond the aperture it says "No Endpoint found for specified
point." as it does for the paper. With the viewport shown at 1:2 about (50, 25) in a frame about (120, 70), END typed and
95.4,57.1 gives (95, 57.5), the end shown of a model line from (0, 0). INT typed needs two model objects under the point; one
alone is not asked for its second, as it is on the paper. Object snap tracking acquires through a viewport as it does on the
paper: the cursor rested on a model endpoint shown in the viewport acquires it, the cross drawn where the viewport shows it
and the tracking lines run on the paper from it (Extension and Parallel are not acquired through a viewport).

A dimension (`DIMLINEAR`, `DIMALIGNED`, `DIMCONTINUE`, `DIMORDINATE`, `DIMRADIUS`, `DIMDIAMETER`, `DIMJOGGED`,
`DIMARC`, `DIMANGULAR`) on a layout whose points were snapped or whose model objects were picked through a viewport, at
DIMASSOC 2, is tied to the model objects as AutoCAD 2021 ties it, a trans-spatial association:
a DIMASSOC of group 70 = 1 whose references name the viewport (a group 331 before the object's, a 332 before an
intersection's second object, and point 0 tied to the viewport itself for `DIMORDINATE` so the ordinate origin tracks the
viewport's model UCS origin on paper), the viewport and the objects having it among their reactors, and every non-angular
dimension showing the size of the model, its DIMLFAC the negative of the viewport's scale over one (-2 at 1:2: 50 on the
paper is 100), as the extended data ACAD_DIMASSOC_OVERRIDDEN_DIMLFAC, ACAD_DIMASSOC_CALC_DIMLFAC and ACAD_DIMASSOC_DIMLFAC
and the DIMLFAC override AutoCAD writes. It follows an edit of the model objects at once, in the same step, as a dimension
follows its objects in one space: the points go where the viewport shows the objects, radial/diametric/jogged radii scale by
the viewport's paper-to-model scale, and linear/aligned lines keep their distance on the paper (a line from (0, 0) moved 10
up, its dimension's first origin goes from (95, 57.5) to (95, 62.5) and its line from 40 to 45). The view of the viewport
(ZOOM, PAN, the wheel) changes nothing until DIMREGEN, which takes each such dimension of the drawing to where its viewport
shows its objects now, its line at the same distance on the paper and its DIMLFAC the viewport's scale now (the viewport
shown 1:1 about (0, 0): the origin at (0, 10) goes to (120, 80) and the DIMLFAC to -1); one step of undo, and nothing said.
Property edits on the dimension itself (such as `CHPROP`) keep trans-spatial associativity and the prior `DIMLFAC` until
`DIMREGEN`, while `-DIMSTYLE Apply`, `DIMUPDATE` and `DIMOVERRIDE Clear` update `DIMLFAC` from the viewport's current scale
and re-place the dimension against the viewport's current view. The viewport erased unties the dimension, which
keeps its points and its size. A dimension of one point of the paper and one through a viewport is tied to nothing, as
AutoCAD 2021 leaves it (and measures it on the paper); so is a perpendicular or a tangent through a viewport. AutoCAD 2021
read the DXF of a trans-spatial linear dimension this presenter wrote, AUDIT found 0 errors and a model line moved, the
viewport zoomed and DIMREGEN put the dimensions where this presenter puts them.

The wheel, the middle button and ZOOM and PAN change the viewport's view, not the paper. ZOOM and PAN typed are one undo
step each, as AutoCAD 2021's console undoes ZOOM 2X, ZOOM 2X and -PAN one U each. The wheel's rolls and the middle
button's drags made one after another are one step together, however often the view is drawn again between them, as
AutoCAD combines consecutive real-time zooms and pans where UNDO Control Combine is Yes (UNDOCTL holding its 16; a drawing starts with No, as AutoCAD 2021 reads it on the machine measured, so each is a step until Combine is set to Yes);
`SetViewportView(handle, center, height, name, realTime: true)` joins such a change to the one before. ZOOM Previous goes
back through views of the viewport worked through alone, as AutoCAD keeps a list for each viewport, for the paper of each
layout and for model space: a viewport never zoomed answers "No previous view saved." while another has views to go back
to. Each list keeps the last 20 views ZOOM, PAN, the wheel and the middle button left, as AutoCAD 2021's console, zoomed
30 times, gives 20 back; the wheel's rolls and the middle button's drags made before the view is still are one view of
the list, a viewport's view set by `SetViewportView` another. ZOOM Extents by a double click of the middle button
counts as typed.

Model space and the paper are zoomed and panned the same way: ZOOM, PAN, PLAN, the wheel and the middle button on the
paper, in model space and through a viewport whose display is locked are undo steps too, one each for what is typed (as
AutoCAD 2021's console undoes ZOOM 2X, ZOOM 2X, -PAN and ZOOM Extents one U each, in model space and on the paper), and
ZOOM Previous is a step of its own. A step of the view alone keeps no copy of the drawing: U moves the view back to the
part of the space it showed, and the drawing is not read again, so a wheel gesture in a drawing of a million entities
costs nothing. U and REDO move the ZOOM Previous lists with the views while staying in the same space, as AutoCAD 2021's do: after ZOOM 2X three times, ZOOM Previous and U the last zoom is back and the next ZOOM Previous goes where the first one went; after ZOOM 2X three times and U, ZOOM Previous goes to the view before the second zoom, not to the one U left. Switching spaces (between Model and a layout or between layouts via `TILEMODE`, `CTAB`, `-LAYOUT Set`, tab clicks, or `U`/`REDO` landing in a layout) clears paper-space and floating-viewport ZOOM Previous lists, and switching forward into Model space (`TILEMODE 1`, `CTAB Model`, tab click) clears Model's list (so `ZOOM P` prints `No previous view saved.`), while `U` landing back in Model, no-op switches to the current space, `MSPACE`/`PSPACE` on the same layout, `-LAYOUT Rename` (and `U`/`REDO` of `-LAYOUT Rename`) of the current layout (also keeping an active `MSPACE` viewport), and `BEDIT`/`BCLOSE` keep their saved lists, matching AutoCAD 2021. Showing another space (a tab clicked, LAYOUT Set, TILEMODE; `CadDocument.ShowSpace(space)` in code) is a step too, named LAYOUT, which U and REDO take back and forward without reading the drawing again, the selection let go each time. `CadDocument.RecordSpaceView(space, view, before, name, realTime)` makes such a step and the list entry;
the canvas calls it once the view is still. A drawing so zoomed counts as changed, as AutoCAD's does (DBMOD 16).
ZOOM through an unlocked viewport offers the same options as in model space (All, Center, Dynamic, Extents, Previous, Scale, Window, Object), with `nXP` setting its scale, n paper units to the model unit: `1/50XP` in a viewport 100 high shows 5 000 of model space,
1:50 (at the first prompt, Scale or Center). Outside an unlocked viewport (in model space, in paper space, or through a locked viewport), `nXP` at the main prompt, Scale or Center scales relative to the current view like `nX`, as AutoCAD 2021 does. A viewport whose display is locked keeps its view: ZOOM writes `Viewport is view-locked. Switching to Paper space.`, zooms the paper instead, and writes `Switching back to Model space.` when it ends (but not while VPMAX has it maximized: there ZOOM, PAN and the wheel move its view in model space, as AutoCAD 2021's console does). The status bar's scale list and Properties' Standard scale (1:1 to 100:1) and Custom scale (0.02) set the
view's height to the frame's over the scale, about the same centre; Display locked is a row of Properties too. The list
opens on a click of the scale, as AutoCAD 2021's: Scale to fit, which fits model space's extents to the frame, the scales
of the drawing's list (ACAD_SCALELIST; the standard ones where it has none), and Custom..., which runs SCALELISTEDIT.
SCALELISTEDIT shows AutoCAD 2021's Edit Drawing Scales: the drawing's list in its order, Add… and Edit… (Add Scale and
Edit Scale: Name appearing in scale list, Paper units = Drawing units), Move Up, Move Down, Delete and Reset, and the
scale chosen under the list, `1 paper unit = 50 drawing units`. Delete is greyed for a scale the drawing keeps (the unit
scale, the current annotation scale, one an object points at); Edit Scale greys the units of a scale an object points at,
as AutoCAD's help says. Their messages are AutoCAD 2021's, read from its resources: an empty name says `No name
specified for this scale.  Please enter a name.`, units that are not numbers `Invalid scale number.`, and Edit Scale
given a name another scale has `1:25 already exists.`. Add Scale given a name of the list asks `1:25 already exists.
Would you like to redefine this scale?` (two spaces after the full stop) and, on Yes, gives that scale the units; where an
object points at the scale, or it is the unit scale, it says `1:50 already exists and is a referenced scale. Please
enter a different scale name.`. Reset asks in AutoCAD's task dialog, `Scale List - Reset`, `Resetting will restore a
default list of scales for the drawing. Which default scale list do you want to restore?`, with the detail
`Unreferenced scales will be purged from the drawing and the default scales will be added. Any changes you made to the
scale list will be lost.` and the buttons Metric scales, Imperial scales, Metric and Imperial scales and Cancel; the list
chosen is the metric 1:1 to 100:1 (17 scales), the imperial 1:1 and `1/128" = 1'-0"` to `1'-0" = 1'-0"` (17), or the metric
ones then the 16 imperial ones that are not 1:1 (33, `CadScaleListRequest.MetricAndImperialDefaults`). Reset then deletes
every scale the drawing does not keep and adds the ones of that list it lacks. The list takes several scales chosen at
once (Ctrl and Shift), as AutoCAD's does: Delete is live while the choice holds a scale the drawing does not keep, Edit…,
Move Up and Move Down for one scale only, and the line under the list says `Varies: multiple scales selected.`. Delete
over a choice that holds a scale the drawing keeps asks `Scales in use cannot be deleted. Delete selected scales not in
use?` and, on Yes, deletes the others, the scale that stands where the first of them stood chosen then; over a choice that
would leave the list empty it says `The scale list must contain at least one scale.`. OK writes the list as it stands as one undo step: the scales taken out
deleted, the ones renamed or given other units changed, the new ones added, each in its place (Move Up and Move Down
move the entry of ACAD_SCALELIST, the SCALE and its handle kept); Cancel writes nothing. With no window to show the
dialog, SCALELISTEDIT asks -SCALELISTEDIT's prompts. VPSCALE writes `PS:MS == 1:20` and `Viewport Scale Factor = 0.0500` and ends without prompting for a new scale. -SCALELISTEDIT asks as AutoCAD 2021's console does, word for word: `Enter option
[?/Add/Delete/Reset/Exit] <Add>:`; ? lists each scale with its paper and drawing units and the scale they give; Add asks
`Enter name for new scale:` (an empty name says `Must enter a valid name.` and one of more than 64 characters `Scale name
too long.`, and the name is asked again) and `Enter scale ratio:` (1:3 or 2.5:1; empty Enter or anything else answers `Invalid entry. Expects a ratio
entered in the following format: "1:1"` and asks again), and for a name the list has asks `GH already exists.  Redefine scale?`; Delete
takes one scale (`GH scale deleted.`, `Scale NOSUCH not found.`) or `*` every one in no use, and keeps the unit scale, the
current annotation scale and one an object points at (`Scale 1:1 is referenced so it cannot be deleted.`), and the last
scale of the list (`Scale list must contain at least one scale. 1:1 not deleted.`); Reset, after
`Reset scale list to defaults? [Yes/No] <No>:`, takes out every scale in no use and adds back the default list after the
ones kept: the metric 1:1 to 100:1, or, where the header's MEASUREMENT is 0 (imperial), 1:1 and the 16 imperial scales
`1/128" = 1'-0"` (0.0078125 to 12) to `1'-0" = 1'-0"`, as AutoCAD 2021's console resets them. A drawing with no
MEASUREMENT in its header takes the imperial list, as AutoCAD 2021 reads such a header as MEASUREMENT 0, unless its header has an
INSUNITS that is a metric unit (millimetres, centimetres, metres, kilometres, microns and the other SI ones), which takes the metric list: a
drawing in millimetres from a program that writes no MEASUREMENT gets the scales it works in. Such a drawing keeps MEASUREMENT 0 (the imperial
hatch pattern and linetype files) while it carries the metric list, and Reset gives it the metric list again; a file that says MEASUREMENT 0
itself, in millimetres or not, has the imperial list, as AutoCAD gives it, and a header with no INSUNITS is unitless and imperial. A drawing of
R2007 or later always has a list: NEW (the built-in metric and imperial templates and the sample `OpenCAD2D-mm.dwt`) starts with the default
list, and a DWG or DXF opened (by the window, the MCP server, CadRender and a plugin's DocumentOpened alike, a recovered drawing too), or a
template started from, that has none is given it, the metric one where its header says MEASUREMENT 1 or leaves it out with a metric INSUNITS and
the imperial one otherwise, so that CANNOSCALE 1:50 is taken in a metric drawing and the Model tab's scale list holds the 17 scales; a list the
file has is kept as it is. A drawing of R2000 or R2004 (AC1015, AC1018) has no place for a list in its file: it is not given one, its annotation
scale stays 1:1, and CANNOSCALE takes only the scales it has (none but the unit scale), as before. A scale
CANNOSCALE is given that the list does not hold is written off as AutoCAD writes it, `Cannot set CANNOSCALE to that value.` and `*Invalid*`. The command is one undo step. AutoCAD's console accepts a ratio of 0:1, which the presenter refuses, and its Reset leaves 1:1
alone there, having no profile's default list. Beside it the padlock locks and unlocks the viewport's display, one undo step; a locked viewport's scale is grey and
its list greyed. On the paper with no viewport selected neither shows; on the Model tab the place shows the annotation
scale (CANNOSCALE), its list the drawing's scales, and MODEL is a label rather than a button.
The windows ask in AutoCAD 2021's own words, read from its task dialogs and messages. A block of another drawing, or one
typed in Block, whose name the drawing uses asks `Block - Redefine Block`, `"GB" is already defined as a block in this
drawing, would you like to redefine this block reference?` with Redefine block and Don't redefine "GB". New View over a name
used asks `View - Already Exists`, `Stair core already exists.  Do you want to replace it?` with Replace and Cancel. New
Layer State to Save over a name used asks `Layer - Overwrite Layer State`, `Do you want to overwrite Plan with the drawing's
current layer state?`. The Layer manager refuses to rename layer 0 or a layer of an xref with `Layer - Rename`, `The
selected layer cannot be renamed.` and the layers that cannot be: `Layer 0`, `Xref-dependent layers`. Write Block over a
file asks `C:\blocks\gb.dwg already exists.  Do you want to replace it?`, and the Text Style dialog, with a change not
applied, `The current style has been modified.` and `Do you want to save your changes?`. The question of the plugin outside
the trusted folders, and the one over a file that cannot be read, are the presenter's own.
[`CadViewports`](xref:OpenCAD2D.CadViewports) has the arithmetic: the canvas's view in model units
(`ModelView`) and the view a viewport takes back from it (`ViewOf`), a box fitted to the frame (`Fit`), and the scales'
names. A viewport whose view is not a plan from above is drawn projected and not entered (the paragraph below). One whose view is twisted, as DVIEW TWist leaves it (group 51),
is shown and worked through turned, as AutoCAD 2021 shows it: the view's centre is kept about its target and turned by
the twist (`ToView` and `FromView`, AutoCAD's TRANS from the world to the view), so through a viewport 120 by 80 about
(100, 100) at 1:5, its view about (100, 50) twisted 30 degrees, the point (100, 0) of model space is at (97.320, 100) on
the paper, where AutoCAD's console puts it. Entered, the canvas's view in model units turns with it (`CadView.Twist`):
picks, snaps and boxes (taken as turned polygons), the crosshair and the UCS icon follow the turn, PAN moves the view by
the model distance given, and ZOOM Window fits the box as the view turns it.

A viewport whose view is not a plan from above (its view direction, group 16, is not the world's Z: a viewport set up in
AutoCAD to a south-east isometric, a front or a view from below) is drawn and plotted projected, and is not entered. Model
space is taken through it along the direction as AutoCAD's display coordinates take it (TRANS from the world to the view,
`CadViewports.ToView(viewport, point3)`): the point from the view's target, then its X axis across the direction and level
with the world's XY plane (the arbitrary axis algorithm), its Y up the screen, the depth dropped, and last the twist. Seen from
(1, -1, 1) the point (100, 0, 0) is at (70.711, -40.825) and (0, 0, 100) at (0, 81.650) in the view; from the front, along
(0, -1, 0), (100, 60, 40) is at (100, 40). The projection is parallel, as AutoCAD's with perspective off, whatever the viewport's
perspective flag says, and it is a wire frame: nothing is hidden or shaded. Lines, arcs, circles, polylines, ellipses, splines,
points and faces of model space are projected with their heights (an arc or a circle standing off the plan is drawn as the
ellipse it is, sampled); text, hatches, dimensions, blocks and the other annotation are placed as the plan of the world lies in
the view, at no height, which is where they are when the drawing is flat. Layers frozen in the viewport, overrides, clips and
the scale are as for a plan viewport, and the PDF, the printer and the raster plots draw the same list. MSPACE, CHSPACE and a
double click do not enter it (`MSPACE` says `Cannot work in model space through a viewport whose view is not a plan from above
(the presenter is 2D).`), and nothing is snapped to model space through it.

### Maximizing a viewport

VPMAX and VPMIN, the Maximize Viewport of a viewport's right-click menu, work as AutoCAD 2021's console runs them. In a
layout with no viewports VPMAX says `No viewports available to maximize.` and ends; with a single turned-on enterable layout
viewport (or with a viewport already worked through in MSPACE) it maximizes that viewport directly without asking; otherwise
(including when the layout's only viewport is off) VPMAX asks `Select a viewport to maximize:` (anything but a viewport that
can be worked through says `Invalid selection, please select a single viewport.` and asks again, Enter too); a second VPMAX
says `A viewport is currently maximized.`. The viewport takes the
canvas, ten pixels in from its edges, at the scale it had, and shows the part of model space it showed under the middle of
that area; the other viewports of the layout that were on go off, and model space is worked through the viewport, so ZOOM
and PAN change the view of the maximized one. A viewport 200 by 100 at 1:10 over a sheet shown 400 by 240 becomes about 392
by 232 at 1:10. A viewport whose display is locked is maximized too, and while it is maximized its view is zoomed and panned in model space with no switch to Paper space (in AutoCAD 2021's console a locked viewport of VIEWSIZE 100.3 went to 80.9 at ZOOM Extents and to 50 at ZOOM Window, CVPORT 3 throughout; VPMIN gives the view it had back and the lock stays), and so is one clipped by VPCLIP: it takes the whole area,
as AutoCAD 2021 shows it (a disc whose upper right part an L clip cuts away was seen whole in the maximized viewport): while it is maximized the clip is
kept but not used, so the display, the cursor, the snaps and the clicks all treat the viewport as its whole frame. A zoom or a pan in it
leaves it maximized, a double click off its frame (the ten pixels of margin) does nothing since VPMIN is the way back, a viewport
that VPMAX turned off is not entered by a click in its old frame, and VPMIN gives back its frame, its view and the other
viewports with the clip untouched, or, where the clip boundary was edited while the viewport was maximized, with the frame fitted to the
moved boundary. VPMIN puts the viewport back as it was, its frame and
its view (a zoom or a pan made while it was maximized is given up, as in AutoCAD), turns the others on and goes back to the
paper; with none maximized it says `No viewport is currently maximized.`. On the Model tab both are `-VPORTS Toggle`: with
several tiles it keeps the current one alone and the tiles as `*Multiple`; with one tile and none kept it makes four equal tiles
(numbered 2 to 5 from the lower right, going up and then left; the current tile keeps its number) and keeps them as `*Multiple`,
saying `Regenerating model.` four times where the others say it once; with one tile and some kept it brings them back, the first
under the number of the tile that was alone. The tile left alone is numbered 3 where the current one was 2 and 2 where it was any
other (CVPORT), as AutoCAD 2021's console numbers it.
Each is one undo step: undoing VPMAX puts the viewport back, and undoing VPMIN restores the maximized state again (`CadDocument.IsViewportMaximized` and
`MaximizedViewportHandle` say whether one is maximized). The sheet's other objects stay drawn behind the viewport, and a
drawing saved, copied with DXFOUT, autosaved, plotted, printed, published, previewed or handed out by Remote while a viewport is maximized is written as the layout
was before VPMAX (the frame and view of the viewport, the others on), the maximizing being a view and not saved; the drawing in
the window stays maximized after the write, and VPMIN still takes it back. AutoCAD takes the maximizing back when the layout is changed,
which the presenter does not.

### Clipping a viewport

VPCLIP clips a viewport of the layout shown as AutoCAD 2021's does, word for word as its console prints them: `Select viewport
to clip:` (a line or a circle picked says `Object selected was not a viewport.` and asks again; a click on the border of a clipped viewport is a click on the viewport, as AutoCAD 2021 takes it for VPCLIP, VPMAX and VPLAYER ? (and the Express VPSCALE follows), and a clipped viewport selected with its border is the one viewport the Layer manager's VP columns and the status bar's Viewport Scale work on), then `Select clipping
object or [Polygonal] <Polygonal>:` on an unclipped viewport or `Select clipping object or [Polygonal/Delete] <Polygonal>:` on a clipped one. A closed polyline, circle, ellipse, closed spline or region picked becomes the border of the
viewport and the frame its box, the view kept in place (a viewport 200 by 100 about (110, 60) at 1:10, clipped to a circle
of radius 30 about (110, 60), is 60 by 60 there with its view height 600; a region of a ring, a circle of radius 40 less one of 15, makes
it 80 by 80 and shows nothing in the hole, and one of two faces shows two windows, as AutoCAD 2021 plotted them); an open polyline says `Clip object must be
closed.`, a viewport `Invalid: Clip entity not currently regen'ed.`, and the command asks `Select object to clip viewport:`
again. Polygonal asks `Specify start point:` and `Specify next point or [Arc/Length/Undo]:` (with Close from the second
segment on) as PLINE and `-HATCH draW boundary` do (following the last drawn segment's leaving direction at the first point; Length
accepts zero and negative lengths and updates LASTPOINT), the arcs by their end point or Angle, CEnter, Direction, Radius and Second pt
(`Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:`; Undo removes a
segment and returns to line mode), and Enter closes the polygon (with a straight edge in line mode, or the tangent closing arc in arc
mode, writing `*Invalid*` and closing straight when the closing chord runs straight back); one point and Enter exit quietly, two points
with Enter or Close say `Clip polyline must have at least 3 vertices.` and change nothing, and an arc end at the last point, straight
ahead or straight back along the way the polygon came says `*Invalid*` and asks again. Two points, Arc and then Enter, or Arc and CLose on a chord running straight back, differ from AutoCAD 2021: Enter writes only the 3-vertex refusal where AutoCAD also writes `*Invalid*`, and CLose writes `*Invalid*` and asks again where AutoCAD writes the refusal and `*Invalid*` and ends the command. A viewport on a locked layer is not clipped: `The object is on a locked layer.` and `No object found.`, and the viewport is asked again. The polygon is a LWPOLYLINE on the current layer, which stays an entity of the layout; Delete,
for a viewport that is clipped (`Viewport does not have clip boundary associated.` for one that is not), erases the boundary
and leaves the frame as it was. Each run is one undo step, VPCLIP, and clipping a viewport again leaves the boundary it had
before in the layout. Worked through a viewport (MSPACE), VPCLIP, MVIEW, VPORTS and -VPORTS write
`Switching to Paper space.`, ask on the paper and go back into the viewport, writing `Switching to Model space.`, as
AutoCAD 2021's console does. The viewport and its boundary are one object to a pick and to every command that takes objects, as
AutoCAD 2021 counts them (`2 found`): picking either selects both, ERASE of either erases both, MOVE, SCALE and COPY take
both (the copy of the viewport tied to the copy of its boundary), and the viewport follows its boundary whenever an edit
changes it, a corner dragged by its grip too: the frame is the box of the boundary again, its view keeping its scale and
its place. A clipped viewport has its middle as its only grip, which moves the boundary with it. The view is left as AutoCAD
2021 leaves it (probed in its console on a viewport 60 by 60 about (110, 60) showing (1 000, 500) at 1:10): MOVE and MIRROR
keep the view's centre, the frame going with its boundary, so that a pair moved by (20, 5) is about (130, 65) and shows what it
showed; SCALE by 2 about the origin scales the frame (120 by 120 about (220, 120)) and the height of its view (1 200) alike
and moves the view's centre to (2 100, 1 100); ROTATE turns the view by the angle (its twist, group 51, taken from 0 up to
360 degrees) and writes the view's centre as the turn of `2 V - C' - T` by the new twist, V the view's centre before, C' the
frame's centre carried by the rotation and T the view's target, whatever the scale of the view: turned 45 degrees about the
origin, the viewport above is about (35.355, 120.208), twisted 45 degrees, with its view centre at (767.107, 2 011.320), and
turned 90 degrees about its own middle it stays where it is, twisted 90 degrees, its view centre at (-940, 1 890). A copy
made by COPY, ROTATE Copy or MIRROR is tied to the copy of its boundary and fitted the same way, with one difference for a
mirror: a copy whose frame changes size (a triangle with the box 80 by 60, mirrored about a line that is not horizontal or
vertical, has a box 60 by 80) has the view's centre moved by the step of the frame's centre from where the copy stands over the
scale of the view, as a stretch moves it, where one that keeps its size keeps the view (a circle, or any boundary mirrored about
a horizontal or vertical line; a line 3E-7 degrees off horizontal still keeps it, one 1E-6 degrees off moves it, which is the
size AutoCAD 2021 tells apart). A mirror that erases the original moves the view only by the step from where the frame's centre
went with the mirror to the box of the mirrored boundary, which is nothing where the box is the mirror of the old one.
A viewport that is not clipped is turned and mirrored too, as AutoCAD 2021's ROTATE and MIRROR do: a mirror puts the centre of
the frame at its mirror image and keeps its size and its view; a turn by a multiple of a quarter turn (within a millionth of a
radian, so 90.00001 degrees is one) turns the frame about the base point, its width and height swapped for 90 and 270 degrees,
and the view by the angle; any other turn makes the viewport clipped, to a new closed 2D polyline of the four corners of its
frame turned (lower left first, counter-clockwise) on the viewport's layer, the frame the box of that polyline. The twist grows
by the angle, the view height by the frame's, and the view's centre becomes the turn by the new twist of the centre less the
target. A viewport 200 by 100 about (110, 60) showing (1 000, 500) at 1:10, turned 45 degrees about the origin, is clipped to
the corners (0, 14.142), (141.421, 155.564), (70.711, 226.274) and (-70.711, 84.853), 212.132 square about (35.355, 120.208),
twisted 45 degrees, its view centre at (353.553, 1 060.660), 2 121.32 high; turned 90 degrees about the origin it is 100 by 200
about (-60, 110), twisted 90 degrees, its view centre at (-500, 1 000). A viewport that is not clipped is resized as AutoCAD
2021 does it (probed in its console on a viewport 200 by 100 about (150, 100) at 1:50 showing (1 000, 500), the view twisted 0
and 30 degrees alike): the model stands still on the sheet and only the window onto it changes, the scale kept. A corner grip
dragged, STRETCH of a window about one corner (the frame is the box of its four corners as moved; a window holding all four
moves it whole, as a MOVE does, the view going with the frame) or about the two corners of one side, and SCALE all give the frame
a new box and move the view's centre by the step of the frame's centre over the scale, in the view's own coordinates, which
run with the frame's sides, so a twist leaves the step as it is. The lower right corner dragged to (280, 20) gives 230 by 130
about (165, 85), the view's centre (1 750, -250), 6 500 high; the right side stretched 20 gives 220 by 100 about (160, 100), the
view's centre (1 500, 500); SCALE by 2 about the corner (50, 50) gives 400 by 200 about (250, 150), the view's centre (6 000, 3 000),
10 000 high, and about the frame's own centre it leaves the view's centre where it was; a corner dragged past the opposite one
gives the frame between the two, the model still where it was. The Width and Height of the Properties keep the centre, so the
model stays too. A MOVE keeps the view's centre, the frame taking its view along. STRETCH of a viewport clipped by an
entity never works on the viewport's own corners (probed in AutoCAD 2021 on a viewport 100 by 60 about (70, 50) clipped by the
pentagon (20, 20), (120, 20), (120, 60), (80, 80), (20, 80), every window displaced by (10, 5)): a window about some points of the
boundary stretches the boundary, and the viewport is fitted to its box as a stretch of a plain viewport does it (the corner
(120, 20) taken gives 110 by 60 about (75, 50), the view's centre moved by 5 over the scale); a window about the whole pair moves
both as a MOVE does, the view's centre kept; a window that crosses the frame and no point of the boundary changes nothing, and
a viewport selected before the command without its boundary stays where it is. A boundary moved (MOVE, a STRETCH about
the whole of it, a grip in Move mode, ALIGN with one pair or `vla-move`) without its viewport in the selection takes the
viewport along, its view kept, as a click on either of the pair would. While the second point of one of these edits
waits, the preview draws the viewport as the edit will leave it, the frame and the model shown through it, in the model's own
colours and cut to the frame (or to the outline of a clipped viewport): MOVE and COPY by the displacement (a viewport moved by
(30, 20) is drawn 30 right and 20 up, the model with it), ROTATE and MIRROR as the edit turns or mirrors the frame (a mirror
puts the frame's centre at its mirror image and the model is carried with it, not itself mirrored), SCALE with the frame scaled
about the base point and the model standing where it stands on the sheet, and STRETCH and the corner grip with the frame between
the corner kept and the cursor, the model still (the middle grip moves it whole, as a MOVE does). A viewport clipped by an
entity is drawn only together with its boundary, selected with it or moved by its middle grip; moved alone it stays where it
is, as the edit leaves it, and the preview draws nothing for it. The outlines of the model are made once for a drag and kept,
and drawn moved or turned as the cursor goes, so that a drag costs the drawing of the outlines, not their making (1.0 ms of
recording a cursor move for 20 000 lines in view, 4.2 ms for 100 000); a drawing with more than 50 000 outlines in view shows
the frame alone. The preview is worked out by the rules the edit itself follows (the turn of a viewport, clipped or not,
included), and tests compare it with what each edit then leaves. PASTECLIP of a viewport copied from a layout previews it at the cursor
the same way, the model being that of the drawing it goes into. A viewport has no place in model space: PASTECLIP there leaves the
viewports of the copy out, says so, and pastes the rest. MVIEW (and VPORTS/-VPORTS on a layout) prompts `Specify corner of viewport or [ON/OFF/Fit/Shadeplot/Lock/NEw/NAmed/Object/Polygonal/Restore/LAyer/2/3/4] <Fit>:`: two corners make a rectangular viewport; `Fit` (the default on Enter) sizes the new viewport to the layout's printable area inside its plot margins rather than the whole paper sheet (10.5 by 8.0 on Letter with 0.25 in margins, 405 by 257 on A3 with 7.5/20 mm margins, matching AutoCAD 2021 for both zero and non-zero plot origins); `ON` and `OFF` switch selected viewports on or off; `Lock` sets `Viewport View Locking [ON/OFF]:`; `Shadeplot` sets `As Displayed`, `Wireframe`, `Hidden` (also setting hidden-lines-removed), `Visual styles` (creating missing built-in `ACAD_VISUALSTYLE` objects in AutoCAD 2021's full form so they survive DXF and DWG saves, and supporting `Other` with `?` listing and AutoCAD's missing-style refusal) or `Rendered`; `LAyer` resets viewport layer property overrides on `Yes` (or returns to MVIEW's main prompt on `No`); `2`, `3` and `4` create multiple viewports across `Fit` or two corners; `Restore` places a saved or `*Active` model viewport configuration; `NEw` (refusing non-point input at accept with `Invalid window specification.`) and `NAmed` (`?` listing saved views as `-VIEW ?` does) place a viewport from a model window or named model view, choosing the largest scale `<= 1:1` in the drawing's scale list whose scaled view fits within `0.45 * sheet width` and `0.95 * sheet height` (within floating-point tolerance). MVIEW's Object option makes a viewport of a closed
polyline, circle, ellipse, spline or region picked (`Select object to clip viewport:`): its frame the box of the object, the
object its border; an open polyline says `Clip object must be closed.` and any other entity `Invalid viewport clip object.`,
and the command asks again. Its Polygonal option asks `Specify start point:` and `Specify next point or [Arc/Close/Length/Undo]:` as
PLINE and VPCLIP's Polygonal do (Enter closes it; fewer than three points say `Clip polyline must have at least 3 vertices.` and
make nothing) and makes a closed polyline on the current layer, then the viewport clipped to it, its frame the box of the polygon (a
triangle (30, 30), (190, 30), (30, 90) gives 160 by 60 about (110, 60)), in one undo step. The region outline of a clipped viewport
is kept between paints and read again once the drawing has been edited (80 microseconds a call before, 0.4 after). Copied (COPYCLIP) and pasted
(PASTECLIP) into another drawing the pair comes along whole, the copy of the viewport naming the copy of its boundary (group
340) and listed as its reactor, as AutoCAD 2021's `WblockCloneObjects` brings it, into a layout never shown after the viewport
1 of its sheet, which AutoCAD's AUDIT asks for (the drawing without it said `Invalid linetype eNullObjectId changed to ByLayer`);
PASTEBLOCK does not take viewports (its refusal is the library's own wording: no string of AutoCAD 2021's resources says it),
and a paste into model space is refused. A click on the boundary of a clipped viewport picks the pair as one object, not a list of the
boundary and the viewport under it (SELECTIONCYCLING 2). An image of the layout (IMAGEOUT, PNGOUT) and its plot to a PNG show the model only
inside the outline of the boundary, as the canvas does (no pixel of the model lies outside a circle clip, where an unclipped
viewport shows walls beyond it); a plot to a PDF is drawn by the same renderer. Through the viewport (MSPACE) the cursor, the picks and the snaps work inside the outline alone, the thick frame follows it,
and the viewport's grid is drawn inside it. [`CadViewportClips`](xref:OpenCAD2D.CadViewportClips) gives
`WithPartners`, `WithoutPartners`, `WhyNotClip` and `WhyNotMakeViewport`.

### Clipping a block or an external reference

XCLIP (alias XC) clips the block references and external references of the selection as AutoCAD 2021's does, word for word as
its console prints them. `Select objects:` keeps the references, a MINSERT among them; any other object is reported immediately as `1 was ineligible
for clipping.`, and a selection of none says `None found.` and ends. Then `Enter clipping option` and, on the next line,
`[ON/OFF/Clipdepth/Delete/generate Polyline/New boundary] <New>:`. ON and OFF switch the clip of each reference that has one, Delete takes it off
(the extension dictionary stays, as AutoCAD leaves it), and generate Polyline draws a closed polyline on the current layer
along it (uninverting keyhole boundaries to the clean polygon), in the plane the boundary stands in (a boundary made in a system lifted 15 gives a polyline of elevation 15, one made
in a system at (100, 50, 20) turned 30 degrees about X a polyline of the normal (0, -0.5, 0.866) and elevation -7.68, as AutoCAD
2021 writes them); each says `No clip boundary found.` and asks again where none of the references has a clip. Clipdepth, with no
clip, says `Xref must contain a clip boundary before specifying a clipdepth.`; else it asks `Specify front clip point or
[Distance/Remove]:` and `Specify back clip point or [Distance/Remove]:`, a distance from the boundary (a point on the
screen is on the plane of the current user coordinate system, so that it is 0 from a boundary made in that system and 15 from
one made in the world's when the system stands 15 higher) or Remove, Enter keeping the plane, and a front plane that is not
above the back one by more than a millionth (equal planes included) says `Error: Front clipping plane behind back clipping plane.
Clipdepth not applied.`, as AutoCAD 2021 does (front 10 with back 9.999999 refused, with 9.999998 taken). The planes are
written and kept, and they cut what the block holds in height, in the units of the clip system whatever the reference's scale:
the block is shown from the back plane to the front plane, planes included, and an entity that lies wholly above or below
is left out. A block of a line rising from (0, 0, 0) to (100, 0, 100) and flat lines at heights -30, 10 and 30, with front 20
and back -10, shows the rising line from x 0 to 20 and the flat line at 10 (AutoCAD 2021's PNGOUT of it draws the same). A
line, circle, arc, ellipse, spline or polyline (lightweight, 2D or 3D) that crosses a plane is cut at it (a circle standing on
its edge, radius 30 about (50, 20, 0), with front 10 and back -10 is left as the two arcs at the ends of its width, x 20 to
21.72 and 78.28 to 80; an ellipse of semi-axes 30 and 15 standing so, the two arcs x 20 to 27.64 and 72.36 to 80; a polyline is
cut in each of its line and arc segments, and at a vertex that stands on a plane; a spline where its height meets a plane, found
to the millionth of its parameter), and one with dashes goes on with the pattern of the whole, as AutoCAD draws it, the pieces
of a dashed line or polyline starting their dashes where those of the whole stood (the pattern of a closed curve begins at its
start, so that a circle cut across its start is two pieces there); a text, an MTEXT, a hatch, a solid or a 3D face in a plane
tilted out of the plan is cut where the planes meet its plane, glyph by glyph as AutoCAD cuts it: with front 20 and back 5 the
strip of the plan from y 5 to 20 of a plane tilted 45 degrees about X (an upright one is seen edge-on, and drawn whole).
The lines and curves of a dimension's picture, and its words, are cut like those of a block. What an INSERT in the block holds is cut
by the same planes carried through its placing (a block inserted in another scaled by 2 and lifted 5, the outer one given
front 20 and back -10, shows its rising line from x 0 to 15), and an external reference by the planes measured from its base
point, which stands at the insertion point: the drawing whose base point is (0, 0, 10) stands 10 lower. The boundary of an external
reference is kept in the drawing's own coordinates and moves with the content when the drawing's base point changes (a boundary of
20 to 80 of a drawing whose base point was 0 and is 70 now stands from -50 to 10; New boundary makes one picked at x 130 to 190 of a
drawing attached at (100, 0, 0) with the base point (70, 0, 0) stand there, as the drawing's 100 to 160, as AutoCAD 2021 keeps it);
the grips of the boundary place it by the origin the host's block records, which is the base point where the host was saved
with the drawing as it stands. The planes are measured from the plane of the boundary, which goes with the block as the boundary does: the same
block standing 15 high when it is clipped in the world's plane shows the rising line from x 0 to 5. A clip that is off shows
the whole block.

New boundary asks `Delete old boundary(s)? [Yes/No] <Yes>:` where a reference has a boundary (No ends the command and
changes nothing), writes `Outside mode - Objects outside boundary will be hidden.`, and asks `Specify clipping boundary or
select invert option: [Select polyline/Polygonal/Rectangular/Invert clip] <Rectangular>:`. Rectangular asks `Specify first
corner:` and `Specify opposite corner:`, the sides along the axes of the current UCS. Polygonal asks `Specify first
point:` and `Specify next point or [Undo]:` until Enter (repeating the first point after three corners also closes the
boundary, as AutoCAD 2021 accepts), refusing a point that makes a side of no length (`Invalid point,
polygon segment is zero length.`) or strictly crosses another (`Invalid point, polygon segments cannot intersect.`).
On Enter, fewer than three points or a boundary whose width or height along either UCS axis is below about `1e-6` says
`Boundaries with zero area are not acceptable.` That accepts `1e-6` right triangles, `1e-6` squares, `1e-5` squares and
`1e6 x 5e-4` or `1e8 x 1e-6` slivers, while refusing `9.9e-7` squares and `100 x 6e-7` rectangles. A tilted sliver whose
thickness perpendicular to its longest side (for a triangle, its height over that side: twice the area divided by it) is
below about `1e-6` is refused the same way, such as a 45-degree `100 x 5e-7` triangle. For Select polyline, walking forward from the first vertex keeps `p0` and advances past vertices that stay
nearly collinear with it (sine `<= 9e-7`); if the vertices run out before leaving that line, the boundary is refused with
`Boundaries with zero area are not acceptable.` That accepts rectangles with an extra vertex on their first edge,
`1e6 x 0.1` or `1e6 x 2e-6` rectangles, and a `1e6 x 0.5` triangle started at its other corners, while refusing a
`1e6 x 0.8` triangle or a `1e6 x 0.5` triangle with a mid-edge vertex on its long side. Touching T-junctions or
collinear fold-backs (within `1e-11`, refusing `1e-11` and `1e-12` gaps while accepting `1e-10`) say `Self-intersecting
clip boundaries are not acceptable.`, matching AutoCAD 2021. Select polyline takes the vertices of a polyline or a
2D polyline, open or closed, its arcs left out, a rectangle of four corners square to the UCS kept as its two corners,
refuses self-intersecting boundaries with `Self-intersecting clip boundaries are not acceptable.`, and
says `Selected object is not a polyline.` for another object. Invert clip says `Inside mode - Objects inside boundary will be
hidden.` (and the first words again when chosen twice) and keeps the part cut away, as AutoCAD does: a polygon that goes out
along a slit from the vertex nearest the edge of the block's 3D box (or the boundary's own box for an empty block), 5 per cent beyond its extents, round it against the turn of
the polygon, and back in, 4E-5 wide. A rectangle inverted on a block 100 by 100 at (1000, 500), scaled by 2 and turned by 30
degrees, is the eleven points AutoCAD wrote. The boundary is kept in the UCS that is current, with its matrices, so that
it goes with the reference when that is moved, turned, scaled or copied, as AutoCAD keeps it. Each run is one undo step,
XCLIP. The context menu of an external reference offers Clip Xref.

A clipped reference is drawn inside its boundary alone, on screen, in a plot and in the images the presenter writes:
every item the reference draws carries the region it is shown in ([`DisplayItem2.BlockClip`](xref:OpenCAD2D.DisplayItem2),
a [`DisplayClipRegion`](xref:OpenCAD2D.DisplayClipRegion)), within the region of a clipped block it stands
in, and the canvas clips to it. Of a clipped reference a pick, a window and a crossing meet only what is shown: a click on a
line of the block outside the boundary picks nothing, and a window round the boundary alone takes the reference. Each cell of
a MINSERT is clipped by its own place, and the attributes of the reference are clipped too. The frame of the boundary is drawn
over the reference in its colour while XCLIPFRAME (kept in the drawing, 0 to 2: AutoCAD's drawings write 2, a header that gives none reads 1) is not 0; at 2 it
is not plotted. It is picked as the reference. [`CadXClips`](xref:OpenCAD2D.CadXClips) gives `WorldToClip`, `AsRectangle`, `Inverted` and `TryUninvert`. The
boundary of a clip made in a system tilted out of the plan (the presenter makes none, AutoCAD does) is drawn as its projection
on the plan, where it stands in AutoCAD's own plan view, while the block is shown where the boundary's prism, its lines along
the boundary's normal, cuts the plane of the block: a block at height 0 clipped to the rectangle (10, 10) to (90, 60) of a
system at (100, 50, 20) turned 30 degrees about X shows from y 73.09 to 130.83 (AutoCAD 2021's PNGOUT of a grid of it), the
frame from y 58.66 to 101.96; an entity of the block at another height is shown where the prism meets the plane at that height (a
grid at height 50 shows from y 44.23 to 101.96), a line or a curve that does not lie flat where its path leaves the prism (a line from (50, -100, 0) to
(50, 100, 60) under a boundary tilted 30 degrees about X, y from -40 to 40, shows from y -54.13 to 24.61, AutoCAD 2021's PNGOUT of it giving -54.2 to 24.5), and any other
entity that does not lie flat where the prism meets the block's own plane. A clip whose plane is parallel to the block's is shown as before, however far apart the two are.

EXPLODE of a clipped reference breaks the whole block, as AutoCAD 2021's does (probed on a rectangle, a polygon, a clip
turned inside out and a clip switched off): a block of a square 100 by 100 and a circle, clipped to a rectangle 40 by 50, gives
the whole square and the whole circle, the clip applied to neither and kept by no piece.

A selected reference that is clipped has, besides its insertion grip, the grips AutoCAD 2021's `GetGripPoints` gives it
(probed in accoreconsole, whatever the clip's state and XCLIPFRAME): an arrow at the middle of the boundary's first side
and a grip at each corner of the rectangle, from its lower left counter-clockwise, or at each vertex of the polygon, in
order. A corner dragged takes the two sides it is on and keeps the opposite corner, the rectangle staying a rectangle (the
corner (1020, 520) of the rectangle (1020, 520) to (1080, 570) dragged to (1010, 510) leaves (1010, 510) to (1080, 570); one
dragged past the opposite corner leaves the rectangle in order; one dragged onto a side of it, "Boundaries with zero area are
not acceptable."); a vertex of a polygon moves alone. The grip's point is put into the boundary's own system through the
matrices the clip keeps, so that a reference moved, turned or scaled after the clip is dragged where the cursor is. In a clip
made in a system tilted out of the plan the cursor is taken on the level plane through the grip, and the vertex moves by the
parts of that offset along the boundary's own X and Y axes, as AutoCAD 2021's `MoveGripPointsAt` moves it (the corner (10, 10)
of such a boundary dragged by (5, 3, 0) is (15, 10 + 3 cos 30); a reference scaled by 2, turned 30 degrees, lifted and then
moved gives the same steps). A clip
turned inside out is dragged the same way, its keyhole made anew about the box that holds the reference. Each drag is one
undo step, GRIP, and any of the grip modes works on a corner. The arrow, a blue triangle across the first side, points to
what the clip hides (down on the bottom side of a rectangle in Outside mode, up in Inside mode); a click on it turns the clip
inside out, or back, at once, one undo step, with no grip edit started: a rectangle of two corners becomes the eleven points
of its keyhole and returns to two corners. [`CadGrips.ClickClipFlip`](xref:OpenCAD2D.CadGrips) does it, and
the grips are the kinds `ClipVertex` and `ClipFlip` of [`CadGripKind`](xref:OpenCAD2D.CadGripKind). What
the console shows of AutoCAD's own arrow (a plugin on `GetGripPoints`): the one grip of a clip with its gizmos off, no trigger
grip, no tooltip, and `MoveGripPointsAt` on it, by 0 or by 15 across the side, changes nothing, so that the flip is made by the
click and by nothing the console can send; how the click and the arrow look on screen is the one thing not checked in AutoCAD's
window.

### Grip modes

A click on a grip makes it hot and starts AutoCAD 2021's grip modes
([`session.StartGripEdit(hotGrips)`](xref:OpenCAD2D.CadCommandSession)): the command line says
`** STRETCH **` and asks `Specify stretch point or [Base point/Copy/Undo/eXit]:`, the hot grip the base point. Enter or Space
goes on to `** MOVE **` (`Specify move point`), `** ROTATE **` (`Specify rotation angle`, with Reference), `** SCALE **`
(`Specify scale factor`, with Reference) and `** MIRROR **` (`Specify second point`), and back to STRETCH; STRETCH, MOVE,
ROTATE, SCALE and MIRROR typed, or ST, MO, RO, SC and MI, go to that mode; the command table also registers
`GRIP_STRETCH`, `GRIP_MOVE`, `GRIP_ROTATE`, `GRIP_SCALE` and `GRIP_MIRROR` (returning `_GRIP_*` from `getcname`;
invoked on the command line they do nothing — measured in AutoCAD 2021 only without hot grips). STRETCH stretches all
hot grips of each entity in one step (a circle's centre and quadrant keep its radius regardless of Shift+click order,
a polyline's vertex and segment midpoint move each affected vertex once, and an arc with both ends hot computes its
3-point arc once from its original grips) and previews the deformed shapes live at the cursor through the same drag
code, except that the insertion grip of a block reference, and a grip of an object inside it with GRIPBLOCK 1, preview the
reference moved whole as MOVE previews it, its objects drawn where the cursor puts them, so that a reference of 22 000 objects
follows the cursor at once; in that preview the fills in it (hatches, solids, wipeouts) show as outlines, and past the budget of
letters the canvas outlines, texts show as boxes. The other modes take the objects selected, drawn as a ghost as MOVE draws them. Base point gives another base,
Copy leaves the originals and asks again until eXit, Enter or Esc (`** MOVE (multiple) **`), Undo reverses Base point,
Copy and placed copies cleanly via group rollback without leaving an empty undo step or dirtying `DBMOD`, and a first
point picked with Ctrl held turns Copy on. Shift+click makes several grips hot, and they stretch together: a line's two
ends move it whole, and a circle's centre and a quadrant move it keeping its radius. A grip pressed and let go
elsewhere is stretched there, as before. The whole grip edit is one undo step, named GRIP, and Enter after it runs the
command run last. Of two lines from (0, 0), the grip at (0, 0) and MO to (10, 20) moves both; RO 90 then turns them a
quarter turn about (10, 20).

### Hover menus

A grip that is not shown has no menu and starts no item (`CadGripMenus.Of` is empty, `StartGripAction` false): none is shown with `GRIPS` 0 or on a
locked layer. With `GRIPS` 1 a revision cloud's corners keep their menu under their own numbers (0, 2, 4 and 6 for the cloud of a
rectangle 60 by 40), the grips of its sides being left out.

A polyline's grips (a light one's and a 2D POLYLINE's of straight and arc segments) are AutoCAD 2021's multi-functional ones. A vertex is a square, `2 × GRIPSIZE + 5` pixels across (15 at
the default of 5); the middle of a segment is a bar along it, 22 by 6 at 5 (37 by 10 at 10, 10 by 3 at 1), lying along the
chord of an arc segment, which is the tangent at the arc's middle; a rotated view turns the bar with its segment. A grip under the cursor uses `GRIPHOVER` (default `#FF7F7F`, ACI 11) and a clicked one uses `GRIPHOT` (default `#F85149`, ACI 12), both unedged; unselected grips use `GRIPCOLOR` (default `#3D9BFF`, ACI 150) with a 1 pixel `GRIPCONTOUR` edge (default `#5A5A5A`, ACI 251). The grip is hit within its own square, the bar within its length by the square's side. While the cursor is inside that box, with
no command running and no box or pan under way, the crosshair is drawn with its centre on the grip's point, as AutoCAD pulls it, the
status bar shows that point, and a click starts the grip edit at exactly it; leaving the box, the crosshair is under the pointer
again. The pointer of the operating system is not moved.
The other grips follow the same size and the same colours: the triangles of an MTEXT and of a table's width, height and
size are 15 across at the default and 25 at GRIPSIZE 10, the table's breaking triangle and the autofill diamond of a
selected cell (14 across at the default) grow with it too, and a dynamic block's custom grips and a table cell's grips
turn pink under the cursor, a custom grip red once clicked.

Once the cursor has rested 400 milliseconds on a grip, with GRIPMULTIFUNCTIONAL's bit 2 set, no command running and no
second grip hot, its menu opens 19 pixels right of the grip and 24 below it (left and above where it would leave the
canvas): a light popup, rows of 22 pixels, the row under the cursor highlighted, an item that cannot be chosen grey.

| Grip | Items |
|---|---|
| vertex | Stretch Vertex, Add Vertex, Remove Vertex |
| middle of a straight segment | Stretch, Add Vertex, Convert to Arc |
| middle of an arc segment | Stretch, Add Vertex, Convert to Line |
| end of a line or an arc | Stretch, Lengthen |
| middle of an arc | Stretch, Radius |
| point of a spline | Stretch Fit Point, Add Fit Point, Remove Fit Point, plus Tangent Direction on the start and end fit points (fit data); or Stretch Vertex, Add Vertex, Refine Vertices, Remove Vertex (control points) |
| method-switch triangle of a spline | Show Fit Points, Show Control Vertices (clicking the triangle also opens this menu) |
| grip of a hatch | Stretch, Hatch Scale (or Hatch Spacing for user-defined), Hatch Angle (also on gradients), Origin Point; non-associative polyline/edge boundary grips and polygonal `REVCLOUD` (`REVCLOUDGRIPS` 1) grips offer the polyline vertex and segment items |
| extension line origin of a linear or ordinate dimension | Stretch, Continue Dimension, Baseline Dimension |
| arrowhead / arc grip of a dimension | Stretch, Continue Dimension, Baseline Dimension (linear, angular, arc), Flip Arrow (linear, radial, diametric, jogged, angular, arc) |
| words of a dimension | Stretch, Move Text Only, Move with Leader, Move with Dim Line, Above Dim Line, Center Vertically, Reset Text Position |
| landing grip of a multileader | Stretch, Lengthen Landing, Add Leader, Remove Leader |
| arrowhead (leader end) of a multileader | Stretch, Add Vertex, Remove Vertex, Add Leader, Remove Leader |
| intermediate leader vertex of a multileader | Stretch, Add Vertex, Remove Vertex |

The words, the command line texts and the prompts are those of AutoCAD 2021's grip table, read from the string tables of
`acdb24res.dll` and `acadres.dll` (the console cannot show a menu: its `MultiModesGripPE` is not loaded, so the table was read
as strings, and `GetGripPoints` gave the grips themselves). The middle of a line, the centre of an arc and the quadrants of a
circle have no menu.

The menu closes when the cursor leaves both the grip and the menu, on Esc, on a click elsewhere, and when the selection
or the command changes. A click on the grip itself is the grip edit as before, `** STRETCH **`. Choosing a row calls
[`session.StartGripAction(handle, gripIndex, action)`](xref:OpenCAD2D.CadCommandSession); the items of a
grip are [`CadGripMenus.Of(document, handle, gripIndex)`](xref:OpenCAD2D.CadGripMenus). Each item is one
undo step named GRIP, and Esc at its prompt changes nothing:

- Stretch Vertex is the grip edit, the command line saying `** STRETCH **` as a click does: AutoCAD 2021's table of the
  polyline's grip modes (probed in `acdb24res.dll`) gives Stretch Vertex that line, `** STRETCH VERTEX **` being the
  section line vertex's. Stretch moves a straight segment by the offset, both ends, or bends an arc segment through the
  point.
- Add Vertex says `** ADD VERTEX **` and asks `Specify new vertex point or [Base point/Copy/Undo/eXit]:` with the polyline
  drawn with the vertex at the cursor. The vertex goes after the vertex of the grip (after the last vertex of an open
  polyline it extends the end); a segment split keeps its widths, the width at the point being where the point falls along
  it. A straight segment splits in two straight ones; an arc segment in two arcs of the arc through its start, the new
  point and its end: a half circle from (0, 0) to (20, 0), given (10, -10), becomes two quarter circles of bulge 0.4142.
  Copy on keeps asking, each vertex after the one just made, until eXit, Enter or Esc, and Undo takes the last vertex
  made back while it runs: the polyline is read back as it was before that vertex, the segment it split with its bulge and
  widths, and the next vertex is asked after the one before. Undo with no vertex made yet changes nothing. The whole run
  stays one undo step.
- Remove Vertex asks nothing, as in AutoCAD 2021: choosing it takes the vertex of the grip out at once (one undo step), and
  the polyline stays selected with its grips redrawn. AutoCAD words it "Remove vertex, and replace neighboring
  segments with line": the segment that now joins its neighbours is straight, whether the segment either side of the vertex
  was an arc or not. It is grey on a polyline of two vertices, and a closed polyline of three keeps two. A spline's
  fit point or control vertex goes out at once the same way.
- Convert to Arc says `** CONVERT TO ARC **` and asks `Specify midpoint of arc segment:`, accepting `Base point`, `Copy`,
  `Undo`, `eXit` and the mode words (`STretch`/`MOve`/`ROtate`/`SCale`/`MIrror`) as hidden keywords without brackets,
  the polyline drawn bent through the cursor; a chord of 100 with the point 20 off its middle gets a bulge of 0.4 (the
  sagitta over half the chord), above nought where the point is to the right of the way the segment runs. A point on the
  line of the segment is refused.
- Convert to Line asks nothing, as in AutoCAD 2021: choosing it makes the arc segment straight at once, the bulge 0 and
  the vertices where they were (one undo step), and the polyline stays selected. (Convert to Arc, Add Vertex and Stretch
  do ask for a point.)
- Lengthen says `** LENGTHEN **` and asks `Specify end point or [Base point/Copy/Undo/eXit]:` (`Specify end point of arc` for an arc),
  the entity drawn with the end at the cursor. A line's end goes to where the point falls along the line's own way, the other
  end and the way kept: a line from (0, 0) to (100, 0) lengthened at its end by (150, 40) runs to (150, 0), and dragging
  past the kept end flips the line direction; only a point landing on the kept end (zero length) is refused. An arc's
  end goes round the arc to the angle the point has from the centre,
  the radius and the other end kept: an arc of radius 20 from 0 to 90 degrees lengthened at its end by a point at (-10, 30)
  from its centre ends at 108.4 degrees; the other end, or the centre, is refused. Base point takes the point as far from the
  base as the grip is from where it stands. With Copy on (the header then says `** LENGTHEN (multiple) **`) each point makes a
  copy of the entity lengthened that way and asks again, the original staying as it was; Undo takes the last copy back, and
  does nothing before one is made. The whole run is one undo step.
- Radius says `** RADIUS **` and asks `Specify radius or [Base point/Copy/Undo/eXit]:`, with Copy and Undo as Lengthen has them: the radius is the distance of the point from the
  centre, or the number typed, which is the radius itself wherever the cursor is (an arc of radius 20 given 50 has radius 50),
  the centre and the two angles kept, so that the ends move along their rays (an arc of radius 20 given a point 35
  from its centre has radius 35). AutoCAD's own words for what it keeps are not in its table; the centre and the angles are
  this presenter's reading, not checked in the GUI.
- A spline's menu works on its fit points where it has fit data, else on its control points. Stretch moves the point (a fit
  point moved makes the spline fit through it, a control point moved bends the curve); Add puts a fit point after the grip's
  (after the last it extends the end), or a control vertex relative to the grip's control point, saying `** ADD FIT POINT **`
  and `Specify new fit point` or `** ADD CONTROL VERTEX **` and `Specify new vertex point`; Remove takes the point out at once,
  grey on a spline of two fit points or of a degree and one control points. The start and end fit points also offer Tangent
  Direction (`** TANGENT DIRECTION **`, `Specify tangent direction:`), and control vertices offer Refine Vertices (inserting a
  knot at once from the hover menu, or `** REFINE CONTROL VERTICES **` / `Pick to refine vertices:` when Ctrl-cycled). The
  method-switch triangle beside the first point (at 4 grip sizes right of and below it, probed) lists Show Fit Points and Show
  Control Vertices when hovered or clicked; refitting a CV spline into fit points is the presenter's reading, not checked in
  AutoCAD's console.
- A hatch has a grip at the middle of the box its loops fill; a hatch that follows no objects (not associative) has the grips
  of its boundary after it, as AutoCAD 2021's `GetGripPoints` gives them (probed on a rectangle 100 by 60, with an arc
  segment, with edges and with a circle): for each loop a vertex and a `SegmentMiddle` bar along the chord at the middle of
  the segment leaving it, so that the rectangle has (50, 30), then (0, 0), (50, 0), (100, 0), (100, 30), (100, 60), (50, 60),
  (0, 60) and (0, 30); a loop that is one circle has its east, west, north and south quadrants. Dragging a boundary grip is
  the stretch of a polyline of the same loop: a vertex moves alone, the middle of a straight segment takes both its ends along,
  that of an arc segment bends the arc through the point (the arc of bulge 0.5 from (100, 0) to (100, 60) dragged to (122, 35)
  has its middle at (122.4, 30), as AutoCAD gives it), a quadrant sets the radius to the point's distance from the centre; the
  loop stays a loop of a polyline or of edges. Polyline and edge boundary grips (and polygonal `REVCLOUD` grips when
  `REVCLOUDGRIPS` is 1) also offer Stretch, Add Vertex, Remove Vertex (refusing to leave fewer than three vertices), Convert to
  Arc and Convert to Line. Hatches with `Normal.Z < 0` and single-ellipse or single-spline loops also show boundary grips
  (the ellipse quadrant and spline control-point grip order is the presenter's reading, not measured in AutoCAD's console);
  associative hatches and non-plan hatches still have no boundary grips. Stretch moves the hatch; Hatch Scale says
  `** HATCH SCALE **` and asks `Specify hatch scale:` (a number, or a point whose distance from the base is the scale), Hatch
  Spacing for user-defined patterns says `** HATCH SPACING **` and asks `Specify hatch spacing:` (the header and prompt wording
  are the presenter's reading, not in AutoCAD's string tables), Hatch Angle (also offered on
  gradients) says `** HATCH ANGLE **` and asks `Specify hatch angle:` (an angle, or a point whose direction from the base is
  the angle), Origin Point says `** HATCH ORIGIN **` and asks `Specify origin point:`, which lays the pattern from the point as
  HATCHSETORIGIN does. Each accepts `Base point`, `Copy`, `Undo`, `eXit` and the mode words
  (`STretch`/`MOve`/`ROtate`/`SCale`/`MIrror`) as hidden keywords without brackets (the hatch `Base point`/`Copy`/`Undo`
  behaviour is not measured against AutoCAD). With `GRIPS` set to `1`, hatch boundary segment-middle grips are hidden like
  polyline segment midpoints (the presenter's reading, not measured). Scale, spacing and angle keep the origin. A solid fill
  has Stretch alone, so no menu. How AutoCAD turns the cursor into a scale, spacing or angle is not in its strings: this is the
  presenter's reading, not checked in the GUI.

- A dimension's origins and arrowheads (linear, aligned, angular, arc and ordinate) offer Continue Dimension and Baseline Dimension (`** CONTINUE DIMENSION **` or
  `** BASELINE DIMENSION **`, then `Specify endpoint of dimension line:`): the row DIMCONTINUE or DIMBASELINE makes, from the
  extension line origin beside the grip (the first for the first origin and the first arrowhead), in the style and overrides of
  the dimension; each point picked makes the next dimension, Undo takes the last back, Enter or Esc ends, and the whole run is
  one undo step. A level dimension of 100 from (0, 0) to (100, 0) with its line 30 below, continued from the second origin to
  (300, 0), gets a dimension of 200 from (100, 0) on the same line; based on its first origin, one of 300 from (0, 0) a DIMDLI
  further out. Flip Arrow (also on radial, diametric, jogged, angular and arc dimensions; diametric flips group 75 on both
  chord grips, as probed in `accoreconsole`) flips that arrowhead at once when chosen from the hover menu (or says
  `** FLIP ARROW**` and asks `Pick to flip arrowhead:` when Ctrl-cycled; a second time puts it back), writing the flag AutoCAD
  2021 keeps in groups 74 and 75 of the dimension, and the dimension is drawn as AutoCAD draws it (probed in its console by
  reading a DXF with the flags set): an arrowhead inside the extension lines stands outside, with a line an arrowhead long
  beyond it and the dimension line drawn from its tip to where it began; one outside (a dimension of 3 with arrowheads of 2.5)
  stands inside, with a line an arrowhead long on inward from its back and the short line it stood on taken away. Ticks, and
  the arrowheads that take no room, do not move.
- The words of a dimension (linear, aligned, radial, diametric, jogged, angular, arc and ordinate) offer Move Text Only, Move with Leader and Move with Dim Line (`** MOVE TEXT ONLY **`, `** MOVE WITH
  LEADER **`, `** MOVE WITH DIM LINE **`, each asking `Specify destination point:`), which put the words at the point as
  DIMTEDIT does under DIMTMOVE 2, 1 and 0 (the dimension line staying, a leader drawn to them, the line moving with them),
  keeping the DIMTMOVE as an override on the dimension where the style's is another; Above Dim Line
  (`** ABOVE DIMENSION LINE **`, `Pick to place text above dimension line:` on Ctrl cycling) and Center Vertically (`** CENTER VERTICALLY **`,
  `Pick to center text vertically with dimension line:` on Ctrl cycling), which write DIMTAD 1 or 0 as an override and bring words put by hand
  along a linear dimension back onto its line; and Reset Text Position (`** RESET TEXT POSITION **`, `Pick to reset text to
  default location:` on Ctrl cycling), which puts them where the style does. Executing Flip Arrow, Above Dim Line, Center
  Vertically and Reset Text Position at once from the hover menu (while keeping pick prompts on Ctrl cycling) is the
  presenter's reading, as AutoCAD's `MultiModesGripPE` is not loaded in the console.
- A multileader's landing grips (dogleg start and end) offer Stretch, Lengthen Landing (`** LENGTHEN LEADER LANDING **`, `Specify leader landing endpoint or [Base point/eXit]:`), Add Leader (`** ADD LEADER **`, `Specify leader arrowhead location:`) and Remove Leader (`** REMOVE LEADER **`, `Pick to remove leader:`); its leader arrowhead grips offer Stretch, Add Vertex (`** ADD VERTEX **`, `Specify new vertex point or [Base point/eXit]:`), Remove Vertex (`** REMOVE VERTEX **`, `Pick to remove vertex:` on Ctrl cycling, immediate removal from the hover menu, grey on a two-vertex leader line), Add Leader and Remove Leader (removing that leader at once from an arrowhead hover menu, or prompting `Pick to remove leader:` on Ctrl cycling and landing grips — the presenter's reading); and intermediate leader vertex grips offer Stretch, Add Vertex and Remove Vertex. Lengthen Landing projects the picked point along the dogleg direction (keeping the words in place from the landing start and keeping the landing start in place from the landing end) and is grey when the multileader has no dogleg or uses splined leaders; Add Vertex inserts a vertex after the grip's vertex (with live preview, leaving the landing untouched) and Remove Vertex takes that vertex out (grey when the line has only two vertices); Add Leader adds leader lines until Enter or Esc and Remove Leader removes a picked leader line (reusing `MLEADEREDIT`'s helpers, grey when only one leader line remains). Multileaders whose MText content has a defined width (> 0) also show a directional text-width triangle grip (`MLeaderTextWidth`) to adjust wrapping width. All support Ctrl cycling and commit as one undo step named GRIP. AutoCAD's grip menu is not in the console, so the order of Add Vertex and Remove Vertex and where the new vertex goes are the presenter's reading, not checked in the GUI.
- A 2D POLYLINE fitted with a curve or a spline has a grip on each vertex of its frame alone, as AutoCAD 2021's `GetGripPoints`
  gives them (four for the frame (0, 0), (100, 0), (100, 60), (0, 60), whatever the curve has added), and no menu. Dragging
  one straightens the polyline, moves the vertex and fits it again as AutoCAD does (a curve as before, a spline by SPLINETYPE
  and SPLINESEGS, so that a quadratic one is refitted as a cubic where SPLINETYPE is 6): the second vertex of that frame
  dragged to (107, 5) fits the curve through it, the first arc of its biarc bulging 0.2976 as AutoCAD's does.

**Ctrl cycling.** With GRIPMULTIFUNCTIONAL's bit 1 set (1 or 3), a grip clicked and hot, and the grip edit still waiting for its
first point, each tap of Ctrl (pressed and let go with no other key and no mouse button pressed between, the cycle made at the key up) goes on to the next item of the grip's menu and back to the first after the last, as AutoCAD
2021's help says of a multi-functional grip: the command line names the option and asks its own question, the grip stays hot, and nothing
is written to the drawing until a point is given. A vertex of a polyline cycles Stretch (`** STRETCH **`), Add Vertex
(`** ADD VERTEX **`), Remove Vertex (`** REMOVE VERTEX **`, `Pick to remove vertex:`) and Stretch again; the middle of a
straight segment Stretch, Add Vertex, Convert to Arc (`** CONVERT TO ARC **`, `Specify midpoint of arc segment:`), and that of an
arc segment Stretch, Add Vertex, Convert to Line (`** CONVERT TO LINE **`, `Pick to convert to line segment:`). The other
grips with a menu cycle their own items the same way (a line's end Stretch and Lengthen, a spline's point its fit point or
vertex words), and a grey item is skipped: a polyline of two vertices cycles Stretch and Add Vertex. Remove Vertex and Convert to Line
wait for a pick when reached with Ctrl, so that the next press can leave them (the hover menu does them at once); any point
picked does the edit, and Esc leaves the drawing as it was. A grip with a menu of one item, a grip edit of several hot grips, and
a grip edit that has made a vertex already (Add Vertex with Copy on) do not cycle. Space still goes on to MOVE, ROTATE, SCALE and
MIRROR, and a first point picked with Ctrl held still turns Copy on: Ctrl held for the click is no tap, and Ctrl+Z or any other
shortcut never cycles. The window gives each tap of Ctrl to
[`session.CycleGripOption()`](xref:OpenCAD2D.CadCommandSession), once, a key held down not repeating it. The order of the options,
the command line texts and the pick prompts of Remove Vertex and Convert to Line are those of AutoCAD 2021's help and string table
(the same table the hover menu is read from); what a tap of Ctrl does at a prompt other than the first, and whether AutoCAD
cycles Remove Vertex as a pick, are not checked in its window.

The static members are `CadGrips.AddVertex`, `RemoveVertex`, `ConvertToArc`, `ConvertToLine`, `Lengthen`, `ChangeRadius`,
`ChangeHatchScale`, `ChangeHatchSpacing`, `ChangeHatchAngle` and `SetHatchOrigin`, each one undo step.

## Properties

[`CadProperties.Describe(document, space, handles)`](xref:OpenCAD2D.CadProperties) gives what the Properties panel shows for a selection, a
[`CadSelectionInfo`](xref:OpenCAD2D.CadSelectionInfo) with the text of the selection box ("Circle (1)") and
[`CadPropertyGroup`](xref:OpenCAD2D.CadPropertyGroup)s of [`CadPropertyRow`](xref:OpenCAD2D.CadPropertyRow)s.
For the circle: General (Color ByLayer, Layer Steel, Linetype ByLayer, Linetype scale 1.0000, Plot style ByColor, Lineweight ByLayer, Transparency ByLayer, Hyperlink, Thickness 0.0000) and Geometry
(Center X 50.0000, Center Y 30.0000, Center Z 0.0000, Radius 10.0000, Diameter 20.0000, Circumference 62.8319, Area 314.1593, read only). Entities that differ in a row
show `*VARIES*`; with nothing selected the panel shows the drawing's current colour, layer, linetype, linetype scale,
lineweight and transparency, the plot style and the view.

**Objects on a locked layer.** In the window, a value typed into a row of the palette, or chosen in a box of the ribbon, reaches
every object selected that is not on a locked layer; the ones that are keep what they had, and the command line says how many
(`1 was on a locked layer.`, `3 were on a locked layer.`), the change itself one undo step. Only a selection locked whole is
refused (`The line 2F is on a locked layer.`), nothing written. Whether AutoCAD 2021's palette says the count is not measured; the
words are the ones its selection says. The API ([`CadPropertyEditor.Set`](xref:OpenCAD2D.CadPropertyEditor),
MCP and Remote) refuses the whole as soon as one object is on a locked layer, as AutoCAD's API does.

**The selection box.** With objects of several kinds selected the box reads `All (7)` and shows only the General rows, the
values that differ as `*VARIES*`. It is a list, as AutoCAD 2021's is: `All (7)` first, then one row for each kind with its
count, in the order of the kinds' names, so that five MTEXTs and two OLE frames give `All (7)`, `MText (5)` and `OLE Object (2)`
([`CadProperties.Kinds(document, handles)`](xref:OpenCAD2D.CadProperties) gives the rows, each a
[`CadSelectionKind`](xref:OpenCAD2D.CadSelectionKind) with the handles of its objects). Choosing `MText (5)`
shows what five MTEXTs alone would show, the Text and Geometry groups with the General one, and every value typed there
reaches those five and no other of the seven, as one undo step; the drawing's selection stays all seven, grips and highlight
unchanged. `All (7)` returns to the common rows. Another selection (an object added or taken away, a new pick) returns the box
to All; an edit leaves the kind chosen where it is. A selection of one
kind has the one row, `Line (3)`, which is the whole selection. The Quick Properties panel has the same list in its title and
works on the kind chosen in it. Beside the box are the buttons of AutoCAD's palette: Toggle value of PICKADD (switches PICKADD between 2 and 0,
shown pressed while PICKADD is not 0, i.e. 1 or 2), Select Objects (the new SELECT command, which asks `Select objects:` and makes the objects picked
the selection, with no undo step) and Quick Select (QSELECT). AutoCAD 2021's order of the kinds in the list is taken to be
alphabetical; it could not be seen in the console.

[`CadPropertyEditor.Set(document, handles, label, value)`](xref:OpenCAD2D.CadPropertyEditor) types a value back into a row, as AutoCAD's palette does, one undo
step:

```csharp
CadPropertyEditor.Set(document, new[] { handle }, "Radius", "12.5");     // Done (1); the step is 'Properties (1)'
```

The rows that can be set are Color (ByLayer, ByBlock, Red to White, an index 1 to 255, or `255,128,0`), Layer, Linetype,
Linetype scale, Plot style (in named-plot-style drawings; read-only `ByColor` in color-dependent drawings), Lineweight, Transparency (ByLayer, ByBlock, or 0 to 90 per cent), Hyperlink, and Thickness (for lines, circles, arcs, texts, points, 2D solids and 2D/light polylines) of every entity; the ends of a line; the centre, radius, diameter and circumference of a
circle; the centre, radius and start and end angles of an arc; the contents, style, annotative flag, justify (AutoCAD 2021's 15 justifications, the text held by the point it was held by and its words moved about it), height (or, when annotative, `Paper text height` and `Model text height`, where `Model text height` is paper height divided by the active annotation scale — the current space's scale when supported by the text, else its default scale, and 1:1 in paper space — and editing either updates every scale representation in one undo step), rotation, width factor, obliquing
(degrees, -85 to 85), Text alignment X, Y and Z, Upside down, Backward and position of a text (Position is read only for a justified text). A line also reads Delta X, Y and Z, Length and Angle, a circle its Area and an arc its Total angle, Arc length and
Area (between the arc and its chord: 28.5398 for radius 10 over 90 degrees), each read only. A value
that cannot be taken, a row that cannot be set and an entity on a locked layer are refused with the reason: with Steel
locked, setting the radius gives `Refused: The circle 105 is on a locked layer.` With nothing selected the first six rows, and Plot style in a drawing of named plot styles (ByLayer, ByBlock, Normal and the
styles of the layout's plot style table: CPLOTSTYLE), set the drawing's current settings, which new entities take. Annotation scale is a list of the drawing's
scales and sets CANNOSCALE as the status bar does, one undo step. UCS icon On and UCS icon at origin are Yes or No and set the icon
as UCSICON does, one undo step through the same record (U restores the icon without undoing earlier edits), and read what the canvas draws, in a layout too. Plot style table, the View rows and
Visual style are read only.

**Picking a point on the drawing.** The coordinate rows of a point show a pick-point button at their right while the row is
edited, as AutoCAD 2021's palette does: Start and End X, Y and Z of a line, Center X, Y and Z of a circle, an arc, an ellipse
and a viewport, Position X, Y and Z of a point, a text, an attribute definition, an MTEXT, a block reference, a raster image and a PDF underlay, Position X and Y of an OLE object, Vertex X and Y of a
polyline or a 2D polyline, Vertex X, Y and Z of a 3D polyline, a 2D solid or a 3D face. A click asks `Pick a point in the drawing:` on the command line, with a rubber band from the point, and writes no
line of history for the point picked; Esc leaves the point. The pick sets X and Y together as one undo step, the Z each object
has kept: a circle about (50, 30, 0) picked at (120.5, 80.25) has its centre there, and one undo puts it back. With several
objects selected, whatever their `*VARIES*` rows say, all of them are set to the point picked. The button is grey while a command
runs, and an object on a locked layer is refused on the command line as a typed value is. Radius, Scale X, Origin X of a hatch,
Text position X of a dimension and the read-only rows have no button.
The internal helper `CadPropertyEditor.SetPoint` does the setting for the window.

The row "Text override" of a dimension is set as in AutoCAD: `<>` stands for the measurement, so `<> TYP` on a dimension of
3 000 shows `3000 TYP`, and an empty text shows the measurement. The text of the dimension's own picture is written again
and one undo takes it back. On a model drawing the edit goes through its owner as a hand edit (see
[Owners](owners.md#what-a-model-drawing-makes-of-each)).

These kinds have AutoCAD 2021's rows too, each set the same way. A 3D solid, a body or a surface shows also the lower and upper
corners of its box and, a 3D solid, its Solid History; a kind not in the list above or below (a mesh) shows the General group
alone:

| Kind | Rows that can be set | Read only |
|---|---|---|
| Polyline | Current vertex, Vertex X and Y, Start and End segment width, Global width, Elevation, Closed, Linetype generation | Vertices, Length, Area |
| 2D polyline | Current vertex, Vertex X and Y, Start and End segment width, Global width, Elevation, Closed, Fit/Smooth (None, Curve fit, Quadratic or Cubic), Linetype generation | Vertices, Length, Area |
| 3D polyline | Current vertex, Vertex X, Y and Z, Closed, Fit/Smooth (None, Quadratic or Cubic) | Vertices, Length |
| Ellipse | Center X, Y and Z, Major radius, Minor radius, Radius ratio, Start and End angle | Area |
| Hatch | Type, Pattern name, Angle, Scale, Spacing, Double, Origin X and Y, Elevation, Island detection, Background color, Associative (to No only, on a hatch that is not annotative) | Area |
| Dimension | Dim style; the Lines & Arrows, Text, Fit, Primary Units, Alternate Units and Tolerances rows of the Dimension Style dialog's variables (see below); Text override; Ext line fixed and Ext line fixed length (DIMFXLON, DIMFXL), Fill color, Fractional type, Text position X and Y, Text view direction | Associative, Measurement |
| MTEXT | Contents, Style, Annotative, Justify, Direction, Text height (or `Paper text height` when annotative), Rotation, Line space factor, distance and style, Background mask, Defined width, Defined height (or `Paper defined height` when annotative and in no columns), Columns, Text frame, Position | Annotative scale, Model text height and Model defined height (when annotative) |
| Block reference | Position, Scale X, Y and Z, Rotation, each attribute by its tag, the Custom rows of a dynamic block | Name (a dynamic block's own for its anonymous copy) |
| Viewport | Center, Height, Width, On, Display locked, Annotation scale, Standard scale, Custom scale, UCS per viewport, Shade plot | Clipped, Visual style |
| Multileader | Multileader style, Overall scale, Content type, Leader type, Leader color, Leader lineweight, Arrowhead, Arrowhead Size, Horizontal landing, Landing distance, Extend leader to text; Text: Contents, Text style, Justify, Text height, Rotation, Defined width, Text color, Text frame, Landing gap, Attachment type, Left/Right or Top/Bottom Attachment; Block: Source block, Attachment (Center Extents or Insertion point), Block color, Block scale, Block rotation | Leader linetype |
| Point | Position X, Y and Z | |
| Spline | Closed, Method (to Control vertices only); of a spline of fit points, Knot parameterization (Chord, Square root or Uniform) and Start and End X, Y and Z tangent vector | Control points, Fit points, Degree, Length, Fit tolerance |
| Multiline | Mline justification (Top, Zero or Bottom), Mline scale | Mline style |
| Xline, Ray | Basepoint, Second point and Direction vector, each X, Y and Z | |
| 2D solid | Current vertex, Vertex X, Y and Z, Elevation | |
| 3D face | Current vertex, Vertex X, Y and Z, Edge 1 to Edge 4 (Visible or Hidden) | |
| Wipeout | Position X, Y and Z, Width, Height | Vertices, Frame (WIPEOUTFRAME), Show clipped |
| Raster image | Brightness, Contrast, Fade (Image Adjust); Position X, Y and Z, Rotation, Width, Height, Scale (Geometry); Show image, Show clipped, Background transparency (Misc) | Name, Path |
| PDF underlay | Contrast, Fade, Monochrome, Adjust colors for background (Underlay Adjust); Position X, Y and Z, Rotation, Scale (Geometry); Show underlay, Show clipped (Misc) | Width, Height, Name, Path, Page number |
| Leader | Dim style, Type (Straight or Spline), Arrow, Arrow size | |
| Table | Table style, Table width, Table height, Insertion point X, Y and Z | Direction, Rows, Columns |
| Attribute definition | Tag, Prompt, Invisible, Constant, and the rows of a text (its Contents is the default value; when annotative, `Paper text height` and `Model text height` replace `Height`) | Annotative scale (when annotative) |
| OLE Object | Position X and Y, Width, Height, Scale width, Scale height, Lock aspect, Plot quality (OLE) | Type, Source application |
| Tolerance | Dim style (Misc), Dim line color (Lines & Arrows), Text color, Text height, Text override (Text), Position X, Y and Z (Geometry) | |
| Region | | Area, Perimeter (Geometry) |

The rows of a dimension are those of AutoCAD 2021, each written as an override of the dimension:

- A radius, a diameter and a jogged radius have **Center mark** (Mark, Line, None) and **Center mark size**, and **Show Ext
  line**; a radius and a jogged radius have **Dim line**.
- A length has **Dim units**, **Suppress zero feet** and **Suppress zero inches**, and the **Alternate Units** group. An
  angle has **Angle format** (Decimal degrees, Degrees minutes seconds, Gradians, Radians) in place of them.
- **Tolerances**: **Tolerance display** (None, Symmetrical, Deviation, Limits, Basic) decides what else can be set. The
  rows of the alternate tolerances need **Alt enabled** and a tolerance shown; a suppress row of feet and inches needs
  units that have them.
- A row that cannot be set as the dimension stands is read only: **Alt precision** while **Alt enabled** is Off, **Center
  mark size** of a mark that is None.

Giving a dimension a **Dim style**, the one it has too, takes its overrides away (an arrow size of 5 or a red dimension line
is that of the style again); its words, their place and their rotation stay. Picking the style it has in the list of
Properties or Quick Properties (a click on it, or Enter) does this too.

The rows of a TEXT and an attribute definition are those of AutoCAD 2021:

- **Style** takes the style's width factor, obliquing angle, Backward and Upside down, and its height where the style fixes
  one. A text 0.5 wide and 5 high given a style 0.8 wide with a height of 7 is 0.8 wide and 7 high. An annotative style
  makes the text annotative and its height a paper height (3 is 150 in the model at 1:50).
- **Justify** keeps the point the text is held by and moves the words about it: "Plate 10" 5 high in arial.ttf, left at
  (0, 100) and justified Right, ends at (0, 100) and starts at (-25.631, 100). An aligned or fitted text keeps its baseline,
  and a text made Aligned or Fit runs level from that point as far as its words are wide, a turned one losing its turn. A
  text that leaves Fit gets a width factor of 1; made Aligned it takes the height its baseline asks for ("Plate 10" in
  `txt.shx`, fitted 5 high and 1.8 wide over 60, is 9 high and 1 wide). (JUSTIFYTEXT keeps the words and the turn.)
- **Position** (under Geometry) is read only for a justified text, which **Text alignment X, Y and Z** move. For a text
  justified Left, Text alignment is read only. Aligned and Fit have both: Position moves the first end of the baseline,
  Text alignment the second.
- **Upside down** and **Backward** (under Misc) mirror the words about the point the text is held by.

A leader's **Arrow size** also moves the vertex where its hook line starts, one arrow size from the end (with an arrow of
2.5, the leader from (0, 0) to (20, 20) has a vertex at (17.5, 20); with 5, at (15, 20)). **Type** set to Spline takes that
vertex out, and Straight puts it back.

On an annotative multileader, Contents, Text style, Text color and Defined width are written at every annotation scale it
is shown at, the width by its grip too. Rotation is each scale's own: the palette shows and changes that of the current
scale, so words turned 30 degrees at 1:100 stay level at 1:50. Each change is one undo step.

The other rows of an annotative object are written to the scales AutoCAD 2021 writes them to, and read what the current
scale shows. Here the object is shown at 1:1, its default, and at 1:2:

| Object | Rows | What changes |
|---|---|---|
| Multileader | Justify, Left, Right, Top and Bottom Attachment, Attachment type | The current scale alone. Justify leaves the words where they are and moves the point they are held by |
| Multileader | Text height, Arrowhead Size, Landing distance, Landing gap | Every scale, each at its own size: a Text height of 5 is 5 in the drawing at 1:1 and 10 at 1:2 |
| Hatch | Type, Pattern name, Angle, Scale, Spacing, Double | Every scale, the lines of each at its size: a Spacing of 1.5 is 1.5 at 1:1 and 3 at 1:2 |
| Hatch | Origin X and Y | Every scale, at the same place |
| TEXT | Position X and Y, Text alignment X and Y, Rotation, Justify (and the JUSTIFYTEXT command) | The current scale alone |
| Dimension | Text position X and Y | The current scale alone |
| Dimension | Text rotation | The current scale, and the value the dimension keeps for itself; other scales are unchanged |

Contents, the text height, Upside down, Backward, Width factor, Obliquing and Style belong to a TEXT itself, not to one scale: after such a change
the words of the current scale are held by their point again, and those of the other scales stay where they were. An
annotative text is not made Aligned or Fit (`vla-put-Alignment` leaves it as it is), and an Aligned or Fit text is not made
annotative (CHPROP and Annotative Yes leave it plain, and TEXT draws one plain in an annotative style), as AutoCAD 2021
has no annotative text of those two. With its Annotative mode on, -ATTDEF makes a definition asked to be Fit or Aligned a
Left one, level at the first point, as AutoCAD 2021. Where a new Justify changes the way up (baseline,
bottom, middle or top), which the text also keeps itself, each other scale is held by its own point (JUSTIFYTEXT leaves
its words where they are), where AutoCAD 2021 moves some of them away.

A TEXT or an MTEXT given a Style that is not annotative, a dimension given such a Dim style, or a TEXT, MTEXT or
multileader given Annotative No, stops being annotative and is left as the current scale shows it (a text 2.5 high at 1:1
is 5 high at 1:2); a multileader given a Multileader style that is not annotative is left as its default scale shows it. A
dimension takes the overall scale of its new style, its overrides taken away.

Some rows of the table write as AutoCAD 2021 writes them (measured):

- An MTEXT's **Background mask** is the one its editor sets; nothing else in the presenter sets its **Text frame**.
  **Defined height** 30 is the height of the box, and 0 takes it off. On an annotative MTEXT the row is `Paper defined height`: 10 typed at 1:2 writes 20 for that
  scale alone, and `Model defined height` reads 20.
- A multiline given an **Mline scale** or **Mline justification** is drawn anew about its vertices, as MLEDIT draws it. A
  closed one keeps its first vertex where AutoCAD 2021 moves it a little when the justification changes, and a cut
  (MLEDIT) is measured from the start of each element, so it can move by a few units where the elements start elsewhere. AutoCAD 2021 lists
  Mline style as a row that can be typed and refuses every value, so it is read only here.
- A spline's **Closed** is SPLINEDIT's Close and Open. **Closed** Yes on a spline of control points makes it periodic, so
  that its curve changes, where AutoCAD 2021 adds one span and leaves the open curve as it is. **Method** set to Control vertices drops the fit
  points. A spline of control points is not made a spline of fit points, and **Fit tolerance** is read only, as are the
  knots and tangents of a spline that has a tolerance.
- An annotative feature control frame is moved by **Position** at the current scale alone.
- A wipeout's **Width** and **Height** each stretch their own side from its lower left corner.
- A hatch's **Associative** No on several hatches switches off those that are associative.

A Pattern name takes the presenter's own patterns, those of a .pat file of the same name in a support folder, and those of
the acadiso.pat or acad.pat there; the hatch has the lines of the pattern at its angle and scale. MATCHPROP gives a hatch
the lines of the source where its pattern is custom or in no file. An annotative hatch has the new pattern at every scale,
each at its size. The Overall scale of an annotative multileader and the Dim scale overall of an annotative dimension are those
of their annotation scales, so the rows are read only.

The words of a multileader whose Text color is ByBlock or ByLayer are drawn, plotted and exploded in the multileader's
own colour: on a red multileader they are red, on one of colour ByLayer they take its layer's.

A multileader with Frame text on has a frame round the ink of its words, the landing gap off it on every side: "Hello"
of txt.shx 0.18 high with a gap of 0.09 has a frame 0.84 by 0.36. It is drawn and plotted in the colour of the leader
lines, in the multileader's own where that is ByBlock or ByLayer, with its linetype and the lineweight of its leader
lines. It goes round the words as they are drawn, in a replacement font too, and the Multileader Style Manager's preview
shows it. Lines under or over words count in its height and not in its width. Stacked fractions are set a little
differently from AutoCAD, so that their frame is narrower: 0.63 for 0.66 round "A1/2B" 0.18 high. For a face whose
file is not read, as of a .ttc collection, the frame goes round the letters' advances. EXPLODE gives the frame as a
polyline of the colour ByBlock.

A spline's Degree, a table's rows and columns, and a wipeout's boundary are read here and changed by their own commands
(SPLINEDIT, TABLE and TABLEDIT, WIPEOUT). A second point set to the base point of an xline or a ray, a direction vector of no length,
a tag with a space in it (a tag is kept in upper case, as AutoCAD keeps it: `id` becomes `ID`), a width factor of nought and an obliquing past 85 are refused with the reason, nothing written. Table width
and Table height scale the columns and the rows alike and draw the table again, a row never lower than its words ask. Style of a text
takes the style it has as shown, though a drawing written with no record of it, and refuses a name the drawing has not.

Current vertex steps through a polyline's (light, 2D or 3D) vertices, or through the four corners of a 2D solid or a 3D face, and is no step of undo
([`CadSelection.CurrentVertex`](xref:OpenCAD2D.CadSelection.CurrentVertex)): on the rectangle (0, 0)
(30, 0) (30, 20) (0, 20), vertex 3 shows Vertex X 30.0000 and Vertex Y 20.0000, and Vertex Y typed as 25 moves that corner
alone. A row of a dimension is written as an override of its variable, the style left as it is, and the dimension drawn
again: Precision 0.000 with Suppress trailing zeros No and Dim suffix " TYP" turns a dimension of 300 under ISO-25 into
"300.000 TYP". Arrow 1 makes the arrows separate (DIMSAH), the other end keeping the arrow it showed. Ext line fixed On
with a length of 10 draws, for points 30 from the dimension line, extension lines that start 10 short of it, as AutoCAD
2021 draws them. Text position X and Y move the words as DIMTEDIT moves them: under DIMTMOVE 0 a linear dimension's line
moves to run through the point, as AutoCAD 2021 moves it, so words of DIMTAD 1 at 50, 21.875 above a line at 20 set to X
30 keep the Y, the line moves up to 21.875 and the words stand above it again; under 1 and 2 the line stays. Angle, Scale
or Pattern name of a hatch keeps its origin, as AutoCAD keeps it: ANSI31 at (2, 0) turned
to 30 degrees still starts at (2, 0). A Pattern name that no
pattern file holds is refused (`Unknown pattern name.`). A Major radius keeps the minor radius and the angles of the start
and the end: 30 given to an ellipse of radii 20 and 10 makes it 30 by 10, and one below the minor radius is refused, as is a
Minor radius above the major. Closed set to No on a polyline that bounds an associative hatch leaves a hatch made by
selecting the polyline associative, its boundary open; a hatch made by picking a point inside is disassociated.
Horizontal landing No takes a multileader's dogleg off and leaves its landing on. Attachment type Vertical puts the landing
under the middle of the words, and Horizontal puts it back beside them. A Height or Width of a
viewport keeps its scale, the view growing with it. A row of a list ([`CadPropertyRow.Choices`](xref:OpenCAD2D.CadPropertyRow.Choices))
is a drop-down in the window, and the Contents row of one MTEXT offers its MTEXT editor.

A dynamic block reference has the Custom group between Geometry and Misc
([`CadProperties.CustomGroup`](xref:OpenCAD2D.CadProperties.CustomGroup)), as AutoCAD's palette: each
property it shows and the visibility state shown holds, by its name. A visibility state, a lookup's row and a flip's state
(by the names its parameter gives them, Not flipped and Flipped) are drop-downs; a distance is typed to 4 places, an angle in
the drawing's AUNITS, from ANGBASE and the way of ANGDIR, or with a mark of its own (`100g`, `45d30'`, `1.57r`); outside
decimal degrees a full turn shows as `360d0'` or `400g`, not nought. `CadDynamicBlocks.SetProperty` called from a program takes
degrees from the X axis. The distances a grip lists follow LUNITS. Its rows are set by the property's name through
[`CadDynamicBlocks.SetProperty`](xref:OpenCAD2D.CadDynamicBlocks),
one undo step `Properties`, a value taken to the value set: the panel's Width typed 170 is 150. Misc's Name reads
the dynamic block's name, not that of the anonymous block the INSERT places.

## MATCHPROP

MATCHPROP (MA, PAINTER) takes a single pre-selected object as its source object (or writes `Only one entity can be selected as source object.` when two or more objects are pre-selected and asks `Select source object:`), prints the active settings from the `MATCHMODE` system variable (default `262143`, `0x3FFFF`, kept in app settings) with two spaces after the colon (`Current active settings:  Color Layer Ltype Ltscale Lineweight Transparency Thickness PlotStyle Dim Text Hatch Polyline Viewport Table Material Multileader Center object`, listing `PlotStyle` on CTB drawings too as AutoCAD 2021 does), and asks `Select destination object(s) or [Settings]:`, applying each pick immediately so `Settings` can be changed between destination picks while keeping the whole run as one undo step. Each destination object on a locked layer is skipped with `Destination object on a locked layer. Cannot be updated.`. Settings shows the Property Settings dialog, whose check boxes stay synchronised with `MATCHMODE` and
[`CadCommandSession.MatchProperties`](xref:OpenCAD2D.CadCommandSession.MatchProperties), every one until
changed: with Layer alone checked (`MATCHMODE = 2`), a red line matched to a line on Steel goes to Steel and stays red. The special
properties are copied between compatible kinds: a dimension's, leader's or feature control frame's (`TOLERANCE`) dimension style and `DSTYLE` overrides (clearing old overrides and redrawing dimension targets), a `TEXT`'s, `ATTDEF`'s or `MTEXT`'s text style, height and rotation (plus oblique angle, width factor and group `71` backwards/upside-down mirror flags between `TEXT`/`ATTDEF`, and width, attachment, line spacing style/factor and background mask between `MTEXT` objects; in a drawing opened from a DXF of AutoCAD 2000 the mask goes only to a text that has one), a hatch's pattern, angle and scale
or spacing and double, or its gradient (name, angle, shift, tint and colours), the destination keeping its origin, a lightweight or heavy 2D polyline's linetype generation, thickness and constant width (written to the header and every `VERTEX` on heavy 2D polylines, leaving target widths unchanged when the source has varying widths), a
viewport's scale, display on/off state, shade plot mode and frozen layers (without copying display lock), a table's table style and a multileader's style. Material, Shadow display
and Center object are greyed in the dialog; Plot style is copied (groups 380 and 390, including `ByLayer`, `ByBlock` and named entries) in a drawing of named plot styles and greyed where plot styles follow
the colour. MATCHPROP, STYLE (`-STYLE`), DIMSTYLE, PTYPE and BASE can also run transparently (`'MATCHPROP`, `'STYLE`,
`'DIMSTYLE`, `'PTYPE`, `'BASE`) while another command waits at a non-text prompt; every transparent command (and any AutoLISP
form typed at a prompt) saves and restores any selection the outer command had gathered and its selection undo steps (and an AutoLISP form that returns a selection set or entity name at `"Select objects:"`, such as `(ssget)`, adds those objects to the restored gathering, as AutoCAD 2021 does; at a prompt that takes one object, such as OFFSET's `Select object to offset`, it takes the last object of the set), and `'ZOOM`
`Object` lets the selection run then answers `** Requires a regen, cannot be transparent.` without zooming before resuming the
outer command, as AutoCAD 2021 does.

## Layers

CECOLOR, or the colour box of the Properties panel, sets the colour new objects take: ByLayer, ByBlock, a name or an index 1 to 255. A line drawn after CECOLOR red is red; a true colour is refused, because the header holds an index.

Click a layer's colour in the Layer manager to choose it in Select Color: a colour of the index (1 to 255) or a true colour. A true colour is kept in the file as red, green and blue (group 420), with the nearest colour of the index beside it (group 62) for programs that read only the index. AREA after Add area keeps a total: a rectangle 100 by 50 added and a circle of radius 10 taken away leave `Total area = 4685.8407`. SCRIPT reads a .scr file as AutoCAD 2021 does: a space, a tab and the end of a line are each Enter, so `LINE 0,0 10,0 ` is LINE, two points and an Enter that ends it, two spaces in a row are two Enters, and a blank line is Enter. Where the prompt takes a line of text (the text of TEXT, -TEXT, -MTEXT, MLEADER and LEADER, dimension text, a description, an attribute's value, a scale's name, a parameter's name and expression, a text variable such as DIMPOST or POLARADDANG) or reads keys for `grread`, the rest of the line is taken whole with its spaces; a prompt for a name (including the block-name prompt of `-INSERT`, `-BLOCK`, `-BEDIT`, `MINSERT` and `LEADER`'s `Block` option), a file name, a list of names or `(getstring)` without `T` ends at a space in a `.scr` script as in AutoCAD, so `-LAYER N A B` makes the layer A and takes B as the next option, `-RENAME LA A B` renames A to B, `-INSERT B1 5,5 1 1 0` inserts `B1` at `(5, 5)`, and AutoLISP forms such as `-INSERT (strcat "A" "B") 5,5 1 1 0` and `-INSERT !blk 7,7 1 1 0` still evaluate at block-name prompts in a `.scr` script — whereas when typed on the command line (or supplied by the app, Remote or MCP), name prompts (`-LAYER`, `-RENAME`, `SETVAR CLAYER`, `-VIEW`, `LAYOUT`, and `-INSERT`/`-BLOCK`/`-BEDIT`/`MINSERT`/`LEADER` `Block`) take the rest of the line whole with spaces without evaluating AutoLISP (`-INSERT My Block` asks for `My Block`, app-fed block names starting with `(` or `!` such as `(A)` or `!A` are taken literally, while typed `-INSERT B1 5,5 1 1 0` looks for `"B1 5,5 1 1 0"`). A double-quoted token keeps its spaces and strips its surrounding quotes at non-space name and string prompts (`-LAYER N "My Layer"` creates layer `My Layer`, `-BLOCK "Spaced Scr" 0,0 L ` and `-INSERT "Spaced Scr" 15,15 1 1 0` create and insert `Spaced Scr`, and `(getstring "Q: ")` given `"ab cd"` returns `"ab cd"`); an empty pair of quotes `""` acts as an empty answer like Enter (keeping the current default in `SETVAR`, `-INSERT <last>`, `MINSERT <last>` and `LEADER` `Block`, writing `Invalid block name.` and ending in `-INSERT`/`MINSERT` or re-asking in `-BLOCK` when no default exists, and returning `""` in `(getstring)` without `T` while `(getstring T)` keeps `"\"\""`). A form of AutoLISP in parentheses (including `!(...)`) keeps its spaces and may run over lines; a parenthesised form at a waiting `getstring` also stays whole and writes `Can't reenter LISP.` before returning the form text (`(list 1 2)` gives `"(list 1 2)"`). A line whose first character is a semicolon is a comment, and a semicolon after a space is a word. It stops at the first word refused.

[`CadLayerEditor`](xref:OpenCAD2D.CadLayerEditor) makes the edits of the layer table that the layer box, the
Layer manager and the LAYER command make, each one undo step, refused where AutoCAD refuses:

| Call | Does | Refused when |
|---|---|---|
| `Add(document, name)` | a layer of colour White and linetype Continuous | the drawing has a layer of the name, either case: `Layer "notes" already exists.` |
| `SetCurrent`, `SetOn`, `SetFrozen`, `SetLocked` | the flags | a frozen layer is set current: `Layer "L2" is frozen.  Cannot be current layer until thawed.` (`SETVAR`/`CLAYER` says `Cannot set CLAYER to that value.` then `*Invalid*`) |
| `SetColor`, `SetLinetype`, `SetLineWeight` | the look | |
| `SetTransparency`, `SetPlottable`, `SetDescription` | the transparency (0 to 90 per cent; 50 is written as the alpha 127), whether the layer is plotted, its description | a transparency outside 0 to 90: `Transparency is from 0 to 90.`; a description of several lines |
| `SetPlotStyle(document, name, plotStyle)` | the layer's plot style, a name of the drawing's plot style names (`Normal`), letters of either case the same | a drawing plotted by colour: `The drawing plots by colour: a layer has no plot style of its own to set.`; a name the drawing has not: `The drawing has no plot style named "Style 9".`; a layer of an xref |
| `Delete` | the layer | objects are on it: `Layer "Steel" cannot be deleted: objects are on it.` |
| `Rename(document, name, newName)` | the name, with every object on the layer; the spaces around it taken off, letters of another case taken | layer 0: `Cannot rename layer "0".`; a name used, either case: `A layer named "DIM" already exists.`; an empty name, a character a name cannot hold (&lt; &gt; / \ " : ; ? * \| , = and the backquote) or a layer of an xref: `Invalid layer name.` |

LAYERP (alias `2`, the Previous button of Home › Layers) puts back the last change or set of changes made to the settings of
layers, and nothing else: on or off, frozen, locked, plot, colour, linetype, lineweight, transparency and the current layer.
Repeated, it goes back one set at a time. A set is what one command does (LAYISO turning off nine layers and moving the
current one is one set), one edit made in the modeless Layer Properties Manager palette (or one change applied to several
selected rows at once), or one change made on its own, as the layer box makes one. A layer added, renamed or deleted is not a setting: it stays, and a layer renamed or
deleted since is left out. A previously current layer frozen while LAYERPMODE was off is thawed so it can become current again (leaving its other properties as they are), as AutoCAD 2021 does. The words are AutoCAD 2021's: `Restored previous layer status.`, then where they apply `*Warning*
The current layer is turned off.`, `*Note* The previously current layer was not set because it no longer exists.` and `*Note*
The linetype of one or more layers could not be restored because the linetype is no longer loaded.`; with nothing kept
`*No previous layer status*`. LAYERP is one undo step, so U after it brings the change back, and the next LAYERP takes it
again; a layer edit undone with U is taken out of the sets with it. LAYERPMODE asks `Enter LAYERP mode [ON/OFF] <ON>:`: with
OFF changes are no longer kept and LAYERP says `Layer-Previous is disabled. Use LAYERPMODE to turn it on.`; the mode is
`CadDocument.LayerPreviousMode`, and `BeginLayerSet` and `EndLayerSet` make everything between them one set, as a multi-row
edit in the Layer manager does. At most 100 sets are kept. LAYERPMODE is a command in AutoCAD 2021 and not a system variable (SETVAR says
`Unknown variable name.`), and here too. The viewport overrides of a layer (VP Freeze and the rest) are not kept.

With several rows chosen, the Layer manager acts as AutoCAD 2021's Layer Properties Manager does: a click on the bulb, the sun, the
lock or the printer of a chosen row, and a change of its colour, linetype, lineweight, transparency or plot style, reaches every
chosen layer, as one undo step; a row that is not among the chosen is changed alone, and so is a single chosen row. Delete Layer
deletes every chosen layer it can, as one undo step, and says on the command line why it kept each of the others (the current
layer, layer 0, a layer with objects on it).

#### Turning the current layer off

Turning the current layer off by the On bulb of the Layer manager or by the bulb of the ribbon's layer box asks
**Layer - Current Layer Off** first, as AutoCAD 2021 does, and so does the manager's "Isolate Selected Layers": "The current
layer will be turned off. What do you want to do?", **Turn the current layer off** or **Keep the current layer on** (the default;
Esc and the close button do the same). With several layers chosen, keeping the current one on still turns off the others.
**Always perform my current choice** keeps the answer in Global settings (`currentLayerOff`) and it is not asked again until
it is set back to Ask in Options > System > Hidden Messages Settings; closing the question is never kept. -LAYER Off and
LAYOFF ask on the command line in their own way, and AutoLISP, the Remote channel, Python and MCP never see the window.

The Layer manager renames a layer in place: F2, a slow second click on the chosen name, a double click on it, or Rename
Layer (F2) of its right-click menu opens the name cell with the whole name chosen; Enter or a click elsewhere keeps the
name typed, as one undo step, Esc keeps the old one. Layer 0 and a layer of an xref are refused at once, the cell left
shut and the message shown (Rename Layer is greyed for them); a name used or one with a character a name cannot hold is
refused on Enter, the message shown and the cell left open with the name typed. The messages are AutoCAD 2021's -RENAME
ones, checked in its console; Defpoints is renamed, as -RENAME and entmod rename it there.

A layer turned off or frozen takes its entities out of the display lists; a locked layer keeps them drawn but out of any
selection a command gathers. `IsLocked(database, name)` asks.

LAYMRG and LAYDEL (and -LAYMRG and -LAYDEL, which are the same here) ask as AutoCAD 2021's command line forms do (probed in
its console): `Select object on layer to merge or [Name]:`, which takes an object on each layer or a name, until Enter; after
the first layer `[Name/Undo]`, and each answer is followed by `Selected layers: DOOR,TRIM.`; Undo takes the last one out
(writing `Everything has been undone.` and returning to `[Name]:` when the list empties). Name
asks `Enter layer name or [?]:` (? lists the layers that match, one on a line); a name the drawing has not says `Invalid Layer
name.` and asks again. Locked layers are refused (`Layer "DOOR" is locked and cannot be merged.`, `Layer "DOOR" is locked
and cannot be deleted.`), and so are the current layer (`Cannot merge current layer.`, `Cannot delete current layer.`) and
layer 0 (`Cannot delete layer "0".`). LAYMRG then asks `Select object on target layer or [Name]:` (locked and frozen target
layers are allowed; the layer itself again says
`Cannot merge a layer with itself. Layer DOOR is already selected.`), both write a warning, `You are about to merge layer "DOOR"
into layer "WALL".` or `You are about to delete layer "B" from this drawing.` (several: `You are about to merge 2 layers into
layer "E".`, or `the following layers` with each name on a line), and ask `Do you wish to continue? [Yes/No] <No>:`; with No,
`Operation aborted.`. With Yes, LAYMRG puts every object of the layers merged on the target (model space, the layouts, every
block's definition and the attributes of block references), LAYDEL erases every object on them, and both delete the layers
(`Deleting layer "DOOR".`, `1 layer deleted.`), one undo step. A layer a viewport of a layout freezes is thawed there first. The
dialogs the plain names open in AutoCAD are not built: LAYMRG and LAYDEL ask on the command line. A drawing with a line on
WALL, a line and a circle on DOOR and a block holding a line on DOOR has all four on WALL after DOOR is merged into it.
[`CadLayerEditor.Merge(document, names, target)`](xref:OpenCAD2D.CadLayerEditor.Merge*)
and
[`DeleteWithObjects(document, names)`](xref:OpenCAD2D.CadLayerEditor.DeleteWithObjects*)
do the same without the questions; they allow `Defpoints` (refusing locked layers, layer 0, the current layer and a layer of an xref), and both `LAYDEL` and `LAYMRG` warn when block definitions reference the deleted or merged layer(s).

`LAYMCUR`, `LAYMCH` and `-LAYMCH` run in the core command session as well as the window (`LAYMCH`/`-LAYMCH` prompt `Select objects to be changed:` and `Select object on destination layer or [Name]:`, offering to create a missing layer and reporting `One object changed to layer "L2"` / `2 objects changed to layer "L3"`). `LAYISO` supports `Settings` (`Off [Vpfreeze/Off]` with default `Viewports=Vpfreeze`, the setting AutoCAD 2021 shows on a profile that never set it, and `Lock and fade` with fade `0–90` updating `LAYLOCKFADECTL`; the setting is kept between drawings and sessions in the settings file as `layerIsolate`, AutoCAD's `ISO_Vpfreeze`: 0 Off with Viewports Off, 1 Off with Vpfreeze, 2 Lock and fade), `LAYUNISO` restores `CLAYER` and only layers isolated by `LAYISO`, and `LAYLOCKFADECTL` (`-90` to `90`, default `50`; negative turns fading off while keeping the value) fades locked layers on the interactive app canvas only (never in `CadRender`, MCP `render_png`, output jobs or plots). `-LAYER` supports `MATerial` (`?` listing, unknown-material reprompt, creating `ACAD_MATERIAL` with `ByBlock`/`ByLayer`/`Global` when absent on R2007+ drawings and writing group `347`), `rEconcile` (`?` listing, selection/name reconciliation via `ADSK_XREC_LAYER_RECONCILED` with `(280 . 1) (290 . 1)`, matching the `Unreconciled New Layers` filter), `Description` (`<select objects>:  <*>:` defaulting Enter to `*`), frozen-layer `Set`/`Make` wording (`Layer "L2" is frozen.  Cannot be current layer until thawed.`) and `Ltype ?` no-match reporting (`No matching linetype names found.`), while `CHPROP`/`CHANGE` `LAyer` refuse xref-dependent layers with `Invalid layer name.`.

LAYCUR asks `Select objects to be changed to the current layer:` and puts them on the current layer, saying `2 objects changed
to layer "B" (the current layer).` (for one, as AutoCAD words it, `One object changed to layer B (the current layer).`);
objects on a locked layer are left, with `1 was on a locked layer.`. COPYTOLAYER (and -COPYTOLAYER) asks `Select objects to
copy:`, then `Specify the destination layer name or [?/= (select object)] <0>:` with the current layer as Enter: a name, ? for
the list, or = to take the layer of an object picked. A name the drawing has not asks `The layer 'Cable' does not exist. Do you
want to create it? [Yes/No]:`. The copies are made on the layer at once (`1 object(s) copied and placed on layer "Steel".`) and
`Specify base point or [Displacement/eXit] <eXit>:` moves them (preserving 3D `Z` elevation): two points (the second, or
Enter, `use first point as displacement`), or Displacement and a 3D vector; eXit leaves them where the originals stand.
The copy and the move are one undo step. A name with a character a layer name cannot hold says `Invalid characters in
layer name.` and asks again.

### LAYWALK and LAYTRANS

LAYWALK shows AutoCAD 2021's **LayerWalk** dialog, and the layers selected in its list are the only ones shown in the
drawing while it is open: every other layer is turned off, and a layer selected that was frozen is thawed. A drawing of the
layers WALL, DOOR and TRIM, walked on DOOR, shows the objects on DOOR alone; with nothing selected every layer is as it was.
The filter box takes wild cards as the layer filters do (`W*,T?IM` lists WALL and TRIM), **Select Objects** hides the dialog
for `Select objects on the layers to walk:` on the canvas and shows it again with the layers of the objects selected,
and **Purge Layers** (a button and an item of the list's menu) deletes the unused layers among those selected, saying `2
layers purged.`; the layers are deleted in one edit, which one Undo takes back whole as one U takes back `-PURGE` Layers in AutoCAD 2021; a layer in use, the current layer, 0 and Defpoints are kept, and a layer nothing is on is written in italics.
**Restore on exit**, ticked at first, puts every layer back as it was when the dialog closes; cleared, the walk stays in the
drawing. The walk is edits of LAYWALK's one undo step, so Undo after a walk that stayed takes it back whole. AutoCAD has no
command line form of LAYWALK, and with no window the command says so. The same is done from code with
[`CadLayerWalkRequest`](xref:OpenCAD2D.CadLayerWalkRequest) (`Walk`, `WalkLayersOf`, `Purge`, `Restore`,
`Filter`).

LAYTRANS shows the **Layer Translator**: Translate From lists the layers of the drawing (a layer of an external reference
is left out, and a layer something is on says "In use"), Translate To starts with the same layers, and **Load…** adds those
of a standards file, a `.dws`, `.dwg`, `.dwt` or `.dxf` read by the library's own readers, a layer of a name the list has
taking the file's colour, linetype, lineweight, transparency and plot style. **Map** maps the layers selected on the left to
the layer selected on the right, **Map same** maps every layer to the layer of its name, **New…** adds a layer to Translate
To, and each mapping shows the layer it goes to with its settings in the Layer Translation Mappings list, where **Edit…**
changes the colour, linetype (Select Linetype), lineweight, transparency (0 to 90) and plot style one mapping gives without
touching the file's layer, and **Remove** drops a mapping. The selection filter box and **Select** pick the layers of the
left list that match a pattern. **Save…** writes the Translate To list as a `.dws` (a DWG, the extension AutoCAD gives its
standards files) with the mappings kept in it, and Load reads them back for the layers of the drawing that are not mapped
yet; the mappings are kept as an XRECORD `OPENCAD2D_LAYTRANS_MAP` of the file's named objects dictionary, which AutoCAD does not
read (a `.dws` that AutoCAD writes loads as layers alone). **Settings…** has six switches, all on at first: Force object
color, linetype and transparency to ByLayer (for the objects of the layers translated), Translate objects in blocks (off,
the definitions of blocks are left as they are and a layer an object in a block is on is kept), Write transaction log and Show
layer contents when selected (a layer selected on the left shows its objects alone, the others turned off, until the
selection changes or the dialog closes). **Translate** makes the layers translated to where the drawing has none (the linetype
copied from the standards file where the drawing has none, Continuous where the file has none either), gives the one the
drawing has the settings of the mapping, puts every object of each layer translated, in model space, the layouts and the
blocks and the attributes of the references, on the layer it is mapped to, and deletes the layers translated from but layer 0,
Defpoints and any layer another mapping goes to; the current layer translated away is replaced by the layer it went to (or by layer 0 when that layer is frozen, thawing layer 0 first if needed and logging `Layer 0 thawed.`). A
drawing with 40 lines on OLD-WALL and 12 on OLD-DOOR, mapped to WALL (colour 3) and DOOR of a standards file, has the 52 lines
on WALL and DOOR, WALL green, and neither old layer (with any layout viewport freeze on deleted layers thawed together), in one undo step named LAYTRANS. The log, `plan.log` beside `plan.dxf`,
says `Layer OLD-WALL translated to layer WALL: 40 objects.`, `Layer WALL created.` and `Layer OLD-WALL deleted.`. A drawing of
R2000 or older has no transparency, and no true colours unless it is an R2000 DWG; those of a mapping are left out. The Manage tab's CAD Standards panel
has Layer Translator (Configure and Check stay parked). Without a window LAYTRANS says it is the window's dialog.
[`CadLayerTranslatorRequest`](xref:OpenCAD2D.CadLayerTranslatorRequest) (`Load`, `Map`, `MapSame`,
`NewLayer`, `Edit`, `Remove`, `Save`, `Translate`, `Settings`) and
[`CadLayerEditor.Translate`](xref:OpenCAD2D.CadLayerEditor.Translate*) do it from code.

### Layer manager columns and filters

`LAYER` opens (or brings to the front) the Layer Properties Manager as a modeless palette that floats over the canvas or docks left or right of it; `LAYERCLOSE` closes it, and both `'LAYER` and `'LAYERCLOSE` run transparently while another command waits (interactive `'LAYER` shows the palette, in which layers change at once while the command waits as AutoCAD's palette lets them, each change one undo step with the command, as a transparent `'-LAYER` is; Delete, Rename and Layer states wait until the command ends, while in scripts, AutoLISP, program calls or headless sessions `'LAYER` continues to run `-LAYER`'s prompts). Every edit applies immediately as one undo step, so the palette has no OK/Cancel/Close footer buttons; switching drawings rebuilds the view model for the new drawing while carrying over the chosen filter name (when present), sort column and direction, and Name column width.

Besides Name, On, Freeze, Lock, Colour, Linetype and Weight, the Layer manager lists the columns of AutoCAD 2021's Layer
Properties Manager that follow them: Transparency (0 to 90 per cent, typed or chosen in the cell, set when the cell is left
or Enter is pressed; 50 is kept as the alpha 127 in the layer's AcCmTransparency data), Plot Style, Plot (the printer
icon: the layer is printed; flag 290 of the layer) and Description (one line, the second text of the layer's
AcAecLayerStandard data, set when the cell is left or Enter is pressed). Each is one undo step, refused as -LAYER refuses it,
the refusal said on the command line. Plot Style reads `Color_7` for a layer of colour 7 and is grey while the drawing plots
by colour (`$PSTYLEMODE` 1, a CTB table), as AutoCAD greys it; in a drawing of named plot styles it is a list of the names the
drawing's plot style dictionary (ACAD_PLOTSTYLENAME) holds and sets the layer's group 390. The plot style tables themselves
(.ctb and .stb files) are not read for this list: the names are those of the dictionary. -LAYER offers PStyle (after Plot) only in a
drawing of named plot styles, as AutoCAD 2021 does: `Enter Plot Style Name or [?] <Normal>:` (? lists the styles of the
layout's plot style table, as VPLAYER PStyle does; a name of the table or of the dictionary is taken, with spaces and in
letters of either case, and one only the table has is added to the dictionary; another is `Unknown plot style.` and asked
again; Enter goes back to the options), then
`Enter name list of layer(s) for plot style name Style 1 <0>:`.

The Name column is one fixed width, 140 to begin with, for the header and every row, so scrolling a long list never moves
a column: a drawing of 367 layers whose names run to 130 letters keeps its columns where they are from the top of the list to
the bottom. A name longer than the column is cut with an ellipsis and shown in full as a tooltip. Drag the right edge of the
Name head to resize the column (80 to 600); the table scrolls sideways where the columns do not fit the palette.

The tree on the left of the table is AutoCAD's filter tree. Under All come the filters the drawing keeps, by name, each
nested filter under its own, then the three AutoCAD makes: All Used Layers, Unreconciled New Layers (always empty: the
library does not reconcile layers) and Viewport Overrides. Choosing a node lists the layers it lets through, and the
status line under the tree says how many: `Walls: displaying 1 of 3 layers`. A nested filter lists the layers that pass it
and every filter above it. Invert filter lists the layers the filter lets through not (`Walls (inverted): ...`). Apply to
layers toolbar makes the layer box of the ribbon list only the layers of the filter (the current layer is always in it). The
filter chosen when the palette closes is kept in the drawing as the current one, as AutoCAD keeps it (group 290 of its
XRECORD), one undo step when it changed; Invert filter and Apply to layers toolbar are kept per open drawing, where AutoCAD keeps
them in its profile. While the palette stays open, undoing an unrelated edit (even after renaming a saved filter and switching to
All) leaves the chosen filter as it is, undoing a change to the drawing's marked current filter follows the restored mark, and
undoing an edit that removes the chosen filter falls back to All.

A property filter is made with New Property Filter (the Property button above the tree, or its right-click menu), which opens
Layer Filter Properties: the filter name (Properties Filter1 or the first free), the definition as rows of cells, one cell
for each column of the Layer manager (Name, On, Freeze, Lock, Colour, Linetype, Lineweight, Transparency, Plot Style, Plot,
New VP Freeze, Description, VP Freeze) and a preview of the layers that pass, kept up to date as a cell is edited. A layer
passes a row when it passes every cell of it, and the filter when it passes one row; Add row adds another way to pass. A text
cell takes AutoCAD's wild cards (`*`, `?`, `[AB]`, a leading `~` for not; a comma is not "or"), letters of either case the
same: `1_Arch*` in Name, `1*` in Colour (an index, `10,20,30` for a true colour, or a name of Red to White), `50` in
Transparency. The definition is kept as AutoCAD keeps it, in the filter's XRECORD: `NAME=="1_Arch*" AND OFF=="False" OR
NAME=="*dim"`. A definition the rows cannot show (a property twice in a row, `!=`) is shown as text and edited as text. A group
filter (New Group Filter, named Group Filter1 or the first free, its name open for a new one) is given layers by dragging
them from the table onto it, by "Add to Group Filter" of a layer's right-click menu, or by Select Layers, Add or Replace,
of its own menu, which takes the layers of the objects selected in the drawing before the Layer manager was opened (AutoCAD
hides the palette and asks for objects). A new filter is nested in the filter chosen where it is one of the drawing's, else at
the top. Rename (F2), Properties (a double click on a property filter), Convert to Group Filter (a property filter becomes a
group of the layers it shows) and Delete (Del; the filters nested in it go with it) are in its right-click menu; the filters AutoCAD
makes are not renamed or deleted.

[`CadLayerFilters`](xref:OpenCAD2D.CadLayerFilters) reads and edits the filters (`Read`, `AddProperty`,
`AddGroup`, `SetExpression`, `Rename`, `Delete`, `SetLayers`, `ConvertToGroup`, `SetCurrent`, `Visible`); each edit is one
undo step. A filter is an XRECORD of ACLYDICTIONARY in the layer table's extension dictionary, written as AutoCAD 2021 writes
it (`1 AcLyLayerFilter, 90 1, 300 name, 301 expression`; a group `1 AcLyLayerGroup, 90 1, 300 name` and a 330 for each layer;
`290 1` on the current one; a nested filter in an ACLYDICTIONARY of its own XRECORD's extension dictionary, the keys `*A1`, `*A2`).
AutoCAD 2021 read a drawing of ours back with the same tree, in DXF and in DWG of R2010, R2013 and R2018, and read the filters of
a drawing it wrote and ours changed. A filter only ACAD_LAYERFILTERS keeps (AutoCAD 2004 and earlier) is listed and, when changed or given a nested filter,
moves to ACLYDICTIONARY with its old record taken out; a drawing older than AutoCAD 2000 keeps no filters.
[`CadLayerExpression`](xref:OpenCAD2D.CadLayerExpression) reads and tests the expressions: it passes the layers
AutoCAD 2021's `LayerFilter.Filter` passed in its probe (`NAME=="A*"`, `COLOR=="30"`, `LINEWEIGHT=="0.50"`, `TRANSPARENCY=="50"`,
`PLOTTABLE=="False"`, `OFF=="True"` and the rest).
### Layers in the viewports of a layout

While a layout is current the Layer manager shows AutoCAD 2021's VP columns: VP Freeze, New VP Freeze, VP Color, VP
Linetype, VP Lineweight, VP Transparency and VP Plot Style. VP Freeze and the five override columns act on the viewport
worked through, else on the one viewport selected on the paper, and are grey with neither; New VP Freeze needs no viewport
and stays enabled on a layout with neither; on the Model tab the VP columns are hidden. With several rows chosen, changing
any of the seven VP columns changes every chosen layer as one undo step. A value that differs from the
layer's own in that viewport alone is marked blue. VP Plot Style reads `Color_7` and is grey in a drawing plotted by colour
(a CTB table), as AutoCAD's. Its right-click menu has "VP Freeze Layer in All Viewports", "VP Thaw Layer in All Viewports",
"New Layer VP Frozen in All Viewports" and "Remove Viewport Overrides for", on the layers chosen or all, in the current
viewport or all; and "Isolate Selected Layers", which turns off every layer but those chosen, the current one too where it
is not chosen, one undo step, as AutoCAD's help describes the item. The items that act on the chosen layers are disabled
when nothing is chosen, and "Current Viewport Only" under "Remove Viewport Overrides for" is disabled when no viewport is
current or selected. [`CadViewportLayerEditor`](xref:OpenCAD2D.CadViewportLayerEditor) makes these edits, each
one undo step:

| Call | Does |
|---|---|
| `TargetViewport(document)` | the viewport the columns act on: the one worked through, else the one selected alone |
| `SetFrozen(document, viewports, layers, frozen)`, `SetFrozenInAllViewports` | the layers frozen or thawed in viewports, the viewport's own list (group 331) |
| `SetFrozenInNewViewports(document, layer, frozen)` | the layer frozen in each viewport made from now on (flag 2 of its group 70); MVIEW freezes it in the new one |
| `AddFrozenInAllViewports(document, name)` | a new layer frozen in every viewport of every layout |
| `SetColor`, `SetLinetype`, `SetLineWeight`, `SetTransparency`, `SetPlotStyle` | an override of the layer in one viewport |
| `RemoveOverrides(document, layers, viewport)` | the overrides taken out, in one viewport or, given null, in all |

The display draws a viewport without the layers frozen in it and with its overrides: the layer TEXT, cyan, overridden red
in the plan viewport is drawn red there and cyan in the detail viewport. Transparency is not drawn, the layer's own nor an
override.

On a layout tab VPLAYER asks `Enter an option [?/Color/Ltype/LWeight/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]:` until Enter (in a drawing of
named plot styles `PStyle` follows `LWeight`), and on the Model tab
only `Enter an option [Newfrz/Vpvisdflt]:` (refusing layout-only options with `Invalid option keyword.`), all one undo
step. `Color` (`New color [Truecolor/COlorbook] :` for ACI 1–255, standard color names, or `Truecolor` `Red,Green,Blue:`),
`Ltype` (`Enter loaded linetype name or [?] <Continuous>:`, loading a linetype from the built-in set when the drawing lacks it and listing loaded linetypes on `?`), `LWeight` (`Enter lineweight (0.0mm - 2.11mm):`, accepting `Default`, standard widths, or rounding non-standard positive widths to the nearest valid width),
`TRansparency` (`Enter transparency value (0-90):`), and `reMoveoverrides` (`Enter an option [Color/Ltype/LWeight/PStyle/TRansparency/All]:`, clearing one override property or all without thawing frozen layers) ask `Enter layer name(s) to receive VP property override or <specify layers by object selection>:` and write or clear the same `ADSK_XREC_LAYER_*_OVR` viewport overrides through `CadViewportLayerEditor` (saved and reopened in DXF and DWG). Freeze, Reset, and all five override options take layer names, with commas and wild cards (`D*,TEXT`), or on Enter the layers of objects
selected (while Thaw prompts `Enter layer name(s) to thaw:` without object selection), then `Specify viewport(s) [All/Select/Current/eXcept current] <Current>:`, where All and eXcept current span every layout in the drawing and Select (as well as `?`) temporarily switches to paper space (`Switching to Paper space.` / `Switching to Model space.`) when called in MSPACE so viewport borders can be picked.
In a drawing of named plot styles (`$PSTYLEMODE` 0) `PStyle` (`P`) asks `Enter Plot Style Name or [?] <Normal>:` (`?` lists the
styles of the layout's plot style table; a name is taken with letters of either case; `Unknown plot style.` asks again) and then
the layers and viewports as `Color` does. The override is the layer's `ADSK_XREC_LAYER_PLOTSTYLE_OVR`, and PLOT, plot preview and
the drawing rendered to PDF or an image plot what the viewport shows with it. In a drawing plotted by colour `PStyle` is not
offered, and typing it only repeats the prompt.
Reset sets each layer as its New VP Freeze says; Newfrz adds layers frozen in all viewports and sets their New VP Freeze flag (`ViewportVisibilityDefault`) so future viewports also freeze them and Reset keeps them frozen (a name with a character a layer cannot hold says `Invalid layer name.` and the command goes on with the next);
Vpvisdflt asks `Enter layer name(s) to change viewport visibility or <specify layers by object selection>:` (as Freeze and Reset also ask `or <specify layers by object selection>:`) and sets New VP Freeze; `?` lists the layers frozen in a viewport after a blank line (`  *NONE*` when none are frozen, else `"<name>"` per line). LAYVPI, through a viewport, freezes the layer of
each object picked in every other viewport, of all layouts or of the current one (Settings), and Undo thaws the last again.

## See also

- [Opening, drawing and picking](display.md): the document, the display lists and the index the snaps and grips use.
- [Owners](owners.md): why an edit is sometimes refused with "belongs to the model".
- [Command plugins](plugins.md): a command written outside the presenter.
- [Entities and curves](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/entities.md) and [Editing rules](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/rules.md): what each entity's `TransformBy` accepts.
