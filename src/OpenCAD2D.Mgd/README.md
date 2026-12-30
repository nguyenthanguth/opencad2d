# OpenCAD2D.Mgd: for who works on it

The library runs a C# tool written for AutoCAD 2021 in OpenCAD2D once its namespaces are changed. It wraps the `Dxf*` types
of GeometryHelper and the commands of OpenCAD2D.Core; a tool references this one DLL. What it does not have yet, and what
is otherwise, is in the files of [Differences](Differences), one a namespace.

## Names

- Names, namespaces, parameter names, enum numbers and base classes are AutoCAD's, read from its own libraries by
  reflection of metadata, never from memory. `Autodesk.AutoCAD.X` is `OpenCAD2D.X`, and `Autodesk.Windows` is `OpenCAD2D.UI`.
- No body of Autodesk's is decompiled, and no text or file of theirs goes into the repository. The XML documentation is in
  our own words.
- A type made is made whole, or has a row in Differences. A member that is not made is not there, so the tool's build
  says so: no member that does nothing. The exception is a member that asks for what is true already:
  `QueueForGraphicsFlush`, `FlushGraphics` and `EnableGraphicsFlush` do nothing, since OpenCAD2D draws a change once it
  is made, and a tool that calls them means nothing more. Each has its row under Differs.
- No public member names a type of OpenCAD2D.Core or GeometryHelper (`PublicSurfaceTests`).

## Where the code is

| Folder | What | Written by |
|---|---|---|
| `Tables/Enums/<namespace>.tsv` | every enum: name, number, words | hand |
| `Tables/Wrappers.tsv` | the plain members of the wrappers | hand |
| `Tables/Classes.tsv` | one row per RXClass: the library's type, our wrapper, name, DXF name, parent, version, application, flags | hand |
| `Differences/<namespace>.md` | what is not there yet and what is otherwise | hand |
| `Tables/Collections.tsv` | the lists of Geometry that are alike but for what they hold | hand |
| `Generated/*.g.cs` | the C# of the tables | `OpenCAD2D.MgdNames generate` |
| the folders named after the namespaces | what is not plain | hand |

After a change to a table:

```
dotnet build tools/OpenCAD2D.MgdNames -c Release
dotnet tools/OpenCAD2D.MgdNames/bin/Release/net8.0/OpenCAD2D.MgdNames.dll generate src/OpenCAD2D.Mgd
```

`GeneratedTests` makes the files again and compares, so a file changed by hand, or a table not made again, is red in CI.

### Curves

A curve is a `Path` (`Geometry/Curves`): a point and its derivatives for each parameter between two bounds. `Curve3d` holds
one and writes each behaviour once; `Curve2d` holds the `Curve3d` of the same curve at z = 0 and converts what goes in and
out. Meetings are `Curves/Meet.cs`, nearest pairs `Curves/Nearest.cs`, offsets of polylines and composite curves
`Curves/ChainOffset.cs` (GeometryHelper's offset of chains), or `Curves/ChainJoin.cs` where an ellipse or a spline is in
the chain; `Curves/OffsetLoops.cs` cuts the loops off an offset that folds, and `Curves/Touching.cs` finds the tangent
segments, fillets and circles of the `Set` methods.

### Enums

A value without words gets its name as a sentence (`TopLeft`: "Top left."). Write words where the name does not say what
the value means. A nested enum of a type nobody has written yet stands on a `holder` line, which makes an empty partial
class; delete the line when you write the type, and keep your class `partial`.

### Partial classes: what is plain

A line of `Wrappers.tsv` is one member of ours that reads or writes one member of the `Dxf*` object, with at most the
conversion of a point, a vector or an enum and one check of what is given (a method of `Wrapping`):

| Kind | What is made |
|---|---|
| `property` | read, and written through `Change`, which refuses an object open for read |
| `virtual` | as `property`, for a member AutoCAD declares virtual (`Dimension.Dimasz`) |
| `get` | read only (`Hatch.PatternName`) |
| `method` of type `void` | a write, through `Change` |
| `method` with a type | a read; one that writes and answers is written by hand |
| `variable` | a variable of `Database`: read, and written as a step U takes back. The check cell is the expression of what is stored (`Stored.Range(value, 0, 8, ErrorStatus.MustBe0to8)`), measured in AutoCAD 2021 |
| `reading` | a variable of `Database` that is only read |

A type written `HatchStyle=DxfHatchStyle` is cast both ways: the numbers of the two enums have to agree, which the
compiler does not say. A wrong line is refused with its number; a member the `Dxf*` class does not have is an error of
the compiler in `Generated`.

Everything else is written by hand in another part of the same `partial` class:

- what needs the drawing: names and ids of layers, styles and blocks (`Entity.LayerId`);
- what depends on whether the object is in a drawing yet (`DBText.Height`, the current values it takes);
- a check against the object itself (`Ray.SecondPoint` refuses the base point);
- where AutoCAD keeps the data otherwise than the library (`Solid.SetPointAt`: one elevation for all corners);
- collections, events, and members that make new objects.

The bundles of the entities (M07 to M15) begin with the table and end by hand: put a member in the table only where the
library and AutoCAD answer alike, measured (below), bit for bit of the refusals.

A new wrapper is found again in a drawing by its line of `Classes.tsv`: put its name in the second cell, in brackets
where it cannot be made of a handle (an abstract one, `(Entity)`). The line of the
object's own type is used, else that of the nearest type it derives from that names a wrapper (a kind with no wrapper of its own is
read as what it derives from), so the order of the lines does not matter. What follows from how `Wrappers.tsv` is written:

- A `class` line makes the constructor `Classes.tsv` calls, so it is for a class that can be made: the members of an
  abstract one (`Entity`, `Curve`, `Dimension`) are written by hand.
- A class written by hand takes lines of the table once it is `partial` and has given up that constructor.

## Classes and disposing

Every class is a row of `Tables/Classes.tsv`, with its name, DXF name, parent, version, application and flags as AutoCAD
2021's class dictionary has them (`Measured/Classes.txt` of the tests): the generator makes one `RXClass` of each, which
`RXObject.GetClass`, `ObjectId.ObjectClass`, `GetRXClass` and the class dictionary all give. A new wrapper of a drawing's
object is named in its row's second cell, and `RuntimeTests` is red for a `DBObject` of ours that has none. A class the
library has no type for (`3DSOLID`, a proxy) is a row with `-` as its type, told by its DXF name. A type AutoCAD derives from `DisposableWrapper` derives from
ours; it has no `DeleteUnmanagedObject` to write, as there is no native object.

## The object behind a wrapper

A wrapper keeps the drawing's cell of its handle (`Database.Met`, `DBObject.Keep`), with how often the cell had changed,
the class the object had and the thread that asked. It reads the object in the cell while all of this holds
(`Database.Still`), and looks the handle up where it does not:

- the cells are of the drawing as it is: U, REDO, an abort, a savepoint and a read give another `DxfDatabase`;
- the object still stands for its record there (`CadDocument.Stands`): not handed over (`HandOverTo`, `SwapIdWith`, a
  command such as FILLET), not written anew (AUDIT);
- the cell holds the object the wrapper saw, and the thread is the one that asked, or runs a command.

Nothing has to be told of a change, so there is nothing to forget: keep no `Dxf*` object in a field of a wrapper
beside this, read it through `Dxf`. A wrapper a tool holds keeps no `DxfDatabase` of its own alive: after `Dispose`, and
after U as soon as the drawing is next asked anything, the drawing before is let go. Where the kind under the handle is
another, the wrapper is eNotThatKindOfClass.

## Errors

- A call AutoCAD refuses throws `Runtime.Exception` with AutoCAD's `ErrorStatus`, measured. Where AutoCAD throws a .NET
  exception (`Ray.SecondPoint`: `ArgumentException`), so do we.
- What the library refuses with `ArgumentException` or `InvalidOperationException` is eInvalidInput (`Refusals.Run`).
- Where AutoCAD stops with a fatal error (a write to an object open for read), we throw.

## Coordinates, units and angles

Points of the database are world coordinates, points of `Editor` are of the current UCS, as AutoCAD's. Lengths are drawing
units, angles radians. `==` of points and vectors compares the numbers exactly; comparisons with a tolerance go through
`Tolerance`.

## Threads

The library is used from the thread the tool's command runs on; a call from another is refused with words, never let to
corrupt a drawing. A command that waits for an answer may run on a thread of its own (see Differences): a tool must
not assume the window's thread.

The transactions a command's code starts are kept with that run (`ToolRun`, on `CadCodeRun`): code of a window run while
the command waits at a question is no part of it, and ending the command aborts its own transactions and those started
inside them only.

Commands are ended from outside in one place, `CadCommandSession.EndCommands(CadEndReason)`: no other code presses Esc in a
loop. Only `NextCommand` hands a tool Cancel and lets it go on; after every other reason its open transactions are aborted
and it writes no more.

## Events

AutoCAD 2021 raises an object's events on the thread of the code that made the change, inside its call: `OpenedForModify`
inside the first write, `ObjectAppended`, `Modified` and `Erased` inside the call that closes the object (`Commit`), not
inside `AppendEntity`. So do we (M18, M29):

- a handler runs on the thread that made the call and before the call returns, so that it may read, ask and write as the
  code around it;
- where a command runs on a thread of its own, a change is made on the drawing's thread while the tool's thread waits.
  Nothing is raised there: `Database.Tell` keeps it and raises it on the tool's thread once the change is back;
- a change no tool made (the user's own commands) is raised on the window's thread;
- a change that is refused raises nothing.

Every event of an object goes through `Database.Tell`, and through nothing else.

## The names against AutoCAD's

The catalogue of AutoCAD's names is not in the repository: it is made of Autodesk's names in bulk. On a machine with
AutoCAD 2021 the program in `.claude/tmp/mgd/catalog` writes `catalog.json`, and then:

```
dotnet tools/OpenCAD2D.MgdNames/bin/Release/net8.0/OpenCAD2D.MgdNames.dll compare catalog.json src/OpenCAD2D.Mgd/bin/Release/net8.0-windows/OpenCAD2D.Mgd.dll src/OpenCAD2D.Mgd/Differences report.txt
```

It says per type whether it is whole, begun (what is missing, what differs) or not begun, and per namespace the count. What
is missing from a begun type, what differs, and a row that names nothing are faults (exit code 1). Run it in every bundle,
review and merge. Members that take a 3D or native type are not counted.

### Differences

One file a namespace, named after the first part of its names (`Differences/Geometry.md` holds `Geometry.*`,
`ApplicationServices.md` also `ApplicationServices.Core.*`), each with the tables `## To come` and `## Differs`. A row is
three cells: the names, what, and the bundle. A name stands in backticks, as written after `OpenCAD2D.`: a type
(`EditorInput.Editor`), one of its members (`EditorInput.Editor.GetCorner`) or all of them (`EditorInput.Editor.*`). Under
**To come** a type's row covers everything it does not have yet. Under **Differs** a type's row covers its kind, base,
interfaces and attributes alone, and a member is named for itself; a pipe in a cell is written `\|`.

### PublicApi

CI has no AutoCAD. There `PublicApiTests` holds the public surface to `tests/OpenCAD2D.Mgd.UnitTest/PublicApi`, a file a
namespace: after a change that is meant, write it again and read the difference.

```
dotnet tools/OpenCAD2D.MgdNames/bin/Release/net8.0/OpenCAD2D.MgdNames.dll api src/OpenCAD2D.Mgd/bin/Release/net8.0-windows/OpenCAD2D.Mgd.dll tests/OpenCAD2D.Mgd.UnitTest/PublicApi
```

### After the first release

From the first release of the package on, the files of `PublicApi` are a promise to the tools built against it. A member
may be added. A member is not taken out, renamed, or given another parameter, type or enum number: a tool built before
stops with `MissingMethodException` or `MissingFieldException` where it used it, and the app cannot tell the user before.
Where a member is to be otherwise, add the new one beside the old one. Take one out only in a major version, when
AutoCAD 2021 is shown to do otherwise, and write it in `CHANGELOG.md` as **BREAKING.** with what to write in its place.
`HeadlessDrawing` is held the same way: the tests of tools are built against it.

### Who writes what, where bundles run beside one another

A bundle writes the files of its own namespaces in `Differences` and `Tables/Enums`, its lines of `Wrappers.tsv` and
`Classes.tsv`, and its folders. `Generated` and `PublicApi` are never merged by hand: after a merge the lead makes them
again (`generate`, `api`), runs `compare`, and reads what `PublicApi` changed.

## Tests by one source built twice

What a call does is measured in AutoCAD 2021, not remembered. Write one source with
`public static class Tool { public static void Run(Database db, Action<string> log) }` for AutoCAD, asking its questions
through `log` and leaving what it draws in the drawing, and run

```
bash .claude/tmp/mgd/twice/twice.sh Source.cs <repository> <out folder>
```

It builds the source for AutoCAD and, the namespaces changed, over this library, runs both on a blank drawing in
accoreconsole and in a program without a window, audits both drawings, and writes what differs: `log.diff` (the answers)
and `entget.diff` (the drawings as AutoCAD reads them, handles and owners left out). The unit tests then hold the numbers.

## The package

- Name of the project, DLL and NuGet package: `OpenCAD2D.Mgd`, on nuget.org from 7.0.0. It is packed by `dotnet pack`
  (`PackageTests`), and published by `publish-nuget.yml` while the repository variable `PUBLISH_MGD` is `true`. Its
  readme, `PACKAGE.md`,
  names its version, which `tools/check-release.ps1` holds to the release's.
- No "Autodesk" or "AutoCAD" in the package's name or namespaces.
- Description: "Runs C# tools written for AutoCAD in OpenCAD2D. Not affiliated with Autodesk." Tags: `autocad`,
  `migration`, `cad`, `dwg`.
- No DLL, documentation or sample of Autodesk's in the repository or the package; CI builds without them.
