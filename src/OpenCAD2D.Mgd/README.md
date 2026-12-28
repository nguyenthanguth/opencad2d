# OpenCAD2D.Mgd: for who works on it

The library runs a C# tool written for AutoCAD 2021 in OpenCAD2D once its namespaces are changed. It wraps the `Dxf*` types
of GeometryHelper and the commands of OpenCAD2D.Core; a tool references this one DLL. What it does not have yet, and what
is otherwise, is in [DIFFERENCES.md](DIFFERENCES.md).

## Names

- Names, namespaces, parameter names, enum numbers and base classes are AutoCAD's, read from its own libraries by
  reflection of metadata, never from memory. `Autodesk.AutoCAD.X` is `OpenCAD2D.X`, and `Autodesk.Windows` is `OpenCAD2D.UI`.
- No body of Autodesk's is decompiled, and no text or file of theirs goes into the repository. The XML documentation is in
  our own words.
- A type made is made whole, or has a row in DIFFERENCES.md. A member that is not made is not there, so the tool's build
  says so: no member that does nothing.
- No public member names a type of OpenCAD2D.Core or GeometryHelper (`PublicSurfaceTests`).

## Where the code is

| Folder | What | Written by |
|---|---|---|
| `Tables/Enums/<namespace>.tsv` | every enum: name, number, words | hand |
| `Tables/Wrappers.tsv` | the plain members of the wrappers | hand |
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
`Curves/ChainOffset.cs` (GeometryHelper's offset of chains).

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
| `get` | read only (`Hatch.PatternName`) |
| `method` of type `void` | a write, through `Change` |
| `method` with a type | a read; one that writes and answers is written by hand |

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

A new wrapper is found again in a drawing through `GeneratedWrappers.Of`, which `Database.Wrap` asks. What follows from
how the table is written:

- A `class` line makes the constructor `Database.Wrap` calls, so it is for a class that can be made: the members of an
  abstract one (`Entity`, `Curve`, `Dimension`) are written by hand.
- A class written by hand takes lines of the table once it is `partial` and has given up that constructor.
- Where one `Dxf*` class derives from another (`DxfAttributeDefinition` from `DxfDBText`), the line of the derived one
  comes first; the other way the compiler says the second is never reached.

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
corrupt a drawing. A command that waits for an answer may run on a thread of its own (see DIFFERENCES.md): a tool must
not assume the window's thread.

## The names against AutoCAD's

The catalogue of AutoCAD's names is not in the repository: it is made of Autodesk's names in bulk. On a machine with
AutoCAD 2021 the program in `.claude/tmp/mgd/catalog` writes `catalog.json`, and then:

```
dotnet tools/OpenCAD2D.MgdNames/bin/Release/net8.0/OpenCAD2D.MgdNames.dll compare catalog.json OpenCAD2D.Mgd.dll src/OpenCAD2D.Mgd/DIFFERENCES.md report.txt
```

It says per type whether it is whole, begun (what is missing, what differs) or not begun, and per namespace the count. What
is missing from a begun type, what differs, and a row that names nothing are faults (exit code 1). Run it in every bundle,
review and merge. Members that take a 3D or native type are not counted.

CI has no AutoCAD. There `PublicApiTests` holds the public surface to `tests/OpenCAD2D.Mgd.UnitTest/PublicApi.txt`: after a
change that is meant, write it again and read the difference.

```
dotnet tools/OpenCAD2D.MgdNames/bin/Release/net8.0/OpenCAD2D.MgdNames.dll api src/OpenCAD2D.Mgd/bin/Release/net8.0-windows/OpenCAD2D.Mgd.dll tests/OpenCAD2D.Mgd.UnitTest/PublicApi.txt
```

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

- Name of the project, DLL and NuGet package: `OpenCAD2D.Mgd`. Packed only once the whole 2D interface is there.
- No "Autodesk" or "AutoCAD" in the package's name or namespaces.
- Description: "Runs C# tools written for AutoCAD in OpenCAD2D. Not affiliated with Autodesk." Tags: `autocad`,
  `migration`, `cad`, `dwg`.
- No DLL, documentation or sample of Autodesk's in the repository or the package; CI builds without them.
