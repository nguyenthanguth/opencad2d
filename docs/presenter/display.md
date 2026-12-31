# Opening, drawing and picking

A drawing opened as a [`CadDocument`](xref:OpenCAD2D.CadDocument), turned into what the canvas draws, and
asked what lies under a point or inside a box. Nothing on this page needs a window: the document, its display lists and
its index are plain objects, which is how the presenter's own tests drive them.

The examples use a file of six entities, a rectangle of four lines 100 by 60 on a layer Steel, a circle of 20 across at
its middle on the same layer, and a TEXT "PLATE" 5 high above it at (10, 70).

## The document

```csharp
CadDocument document = CadDocument.Open("plate.dxf");             // or Open(stream, name), or From(database, name)
document.Title;                                                   // "plate.dxf"
document.EntityCount;                                             // 6, the entities of model space
document.Spaces;                                                  // Model, Layout1
document.Layers;                                                  // 0 (white) and Steel (red, #FF0000)
```

| Member | What it gives |
|---|---|
| `Open(path)`, `Open(stream, name)` | the drawing read by [`DxfDatabase.Open`](xref:GeometryHelper.Dxf.DxfDatabase); a stream has no file of its own, so `HasFile` is false and `Save()` refuses where `SaveAs(path)` does not |
| `From(database, name)` | a drawing already in memory, as a model drawing's is |
| a drawing with no handles | one of R12 written by hand, with neither header nor tables, is read anew with a handle for each entity, as AutoCAD gives them on opening it: the next above every handle of the file, in its order, with `$HANDSEED` above them and `$HANDLING` 1, a header made where it has none. The document picks, snaps and edits by handle and an undo reads the drawing back from its saved bytes, so the handles are written, and saved with it, as AutoCAD saves it. Three walls and a column read as LINEs 1 to 3 and the CIRCLE 4, and `Database` is the copy read anew |
| `Database` | the [`DxfDatabase`](xref:GeometryHelper.Dxf.DxfDatabase); a new object after an undo or a redo, so hold the handle of an entity, not the entity |
| `FindEntity(handle)`, `FindSpace(handle)` | the entity of a handle, or null where there is none or it is erased; the space that holds it (safe to call from another thread while edits, REGEN or undo/redo run) |
| `Layers` | a [`CadLayerInfo`](xref:OpenCAD2D.CadLayerInfo) for each layer: name, colour as 0xRRGGBB, on, frozen, locked, linetype, line weight in millimetres |
| `Selection` | the [`CadSelection`](xref:OpenCAD2D.CadSelection) of the document (see [Selecting](#selecting)) |

## Spaces

A [`CadSpace`](xref:OpenCAD2D.CadSpace) is model space or one layout. `Spaces` lists model space first, then
the layouts in the order of their tabs, a tie going by name; the layout "Model" of the file is not listed twice.
`CurrentSpace` is the one the canvas shows. Setting it to another space lets go of the selection, as every way of showing a space from the tabs does.

A layout is a sheet of paper, and `PaperBounds` says where the paper lies in the layout's units, as AutoCAD shows it behind
the layout: the paper size of its plot settings about its plotted area, the lower left corner of the printable area at the
origin. A layout of A3 on its side with margins of 7.5 at the sides and 20 above and below lies from (-7.5, -20) to
(412.5, 277). Where a layout has no paper size its limits are taken, and where it has neither, what it draws with a margin
of 2 per cent of its larger side. Model space has no paper and its `PaperBounds` is empty.

## What is drawn

`GetDisplay(space)` gives the [`DisplayList2`](xref:OpenCAD2D.DisplayList2) of a space, made the first time
and kept. It holds [`DisplayItem2`](xref:OpenCAD2D.DisplayItem2) objects in drawing order, the first at the
back, and the box that holds them all. Each item carries the handle of the entity it came from, its layer, and a
[`DisplayStyle`](xref:OpenCAD2D.DisplayStyle): colour, line weight and dashes, already worked out. The
items of a drawing share the strings of its layer names and give back the room the list made by doubling left empty: a
drawing of 100 000 entities (178 000 items, one in five a text) keeps 35.5 MB of display list where it kept 41.1 MB.

The first call of a program costs more than the next. A drawing with any text needs the machine's TrueType fonts listed by
their family, which opens every font file of the Fonts folder of Windows and of the user's, once a program; the rest is the
.NET runtime compiling the code and the letters' own files being read. On a machine with 2 447 font files, a drawing of
11 500 lines with Korean words in its title block took 0.28 s the first time on .NET Framework 4.8 (0.12 s of it the fonts)
and 0.01 s again. The first time on a machine can take far longer: 13 s was reported once, not measured by us; most likely
each file then waits on the disk and the virus scanner. A program that shows drawings calls
[`CadTrueTypeFonts.WarmUp`](xref:OpenCAD2D.CadTrueTypeFonts.WarmUp) as it starts: the fonts are then read on a thread of
their own, and a `GetDisplay` made before they are done waits for the same reading and does not start another.

A LINE of zero length, a polyline whose vertices are one point and a circle or arc of no radius to speak of are each one
item, a dot, as AutoCAD 2021 shows them: one pixel on the screen, as wide as the lineweight in a plot, taken by a window
and counted in the extents.

An attribute definition of a space (model space, paper space, the Block Editor, and REFEDIT where its definitions are
displayed) is drawn by its **tag**, as AutoCAD 2021 draws it, a constant, an invisible and one with an empty default too:
the definition tagged `WWWWWWWW` with the default `i`, 10 high in `txt`, is 103.33 wide, and is picked, snapped to and
measured by that. The text codes of the tag are read (`%%cAB` shows `∅AB`), a definition of several lines shows its tag on
one line, and one that holds a field shows its tag too, not what the field comes to. AutoCAD draws the tag of such a one
only where its FIELD has the mark `ACFD_FIELDTEXT_ATTDEF`, which -ATTDEF, the dialog and an edit of the default write; a
definition whose field has none, as `entmake` can make it, is drawn by its value (`12346` of `12345+1`). Justified, aligned
and fitted definitions of a space, annotative ones too, are placed by the tag. A definition inside a block is placed by its default
value, so it is placed again when it goes from a space into a block or back (BLOCK, EXPLODE, INSERT of a file, WBLOCK,
REFEDIT): held by its middle at (20, 40), 5 high in `txt`, tagged `MIDDLETAG` with the default `M1`, it starts at
x = -0.8333 in model space and at 16.6667 in a block. Through a mirrored INSERT it is placed for where it goes first and
mirrored after: held by the right at -20 and inserted at a scale of -1, 1, it comes out of EXPLODE held at 20.
Inside an INSERT, an external reference included, the rule is the other one: a constant definition shows its value and the
others are not drawn. The default value stays what Properties, LIST, FIND, `entget` and the attributes of an INSERT read.

The items themselves are small. An item holds its handle and one object, shared by every item of its style and layer, that
also holds the clip of a block and the few flags an item may have, so that an item without them pays for neither; a chain of
two points (a LINE) is its box and two flags saying which corner each end is at, with no array of vertices, and `Xy` makes the
list of four when asked, so ask it once; a text keeps its SHX strokes, its parts, its measure, its slant and a width factor other
than 1 in one object made when it has any of them; the insertion point of an entity is kept in its entry, and what an entity
read, for the edits that draw it again, apart from the runs that read nothing. A LINE takes 80 bytes where it took 96 and an array
of 56, an arc or a circle 104 where it took 128, a text 128 where it took 192, an insertion point 40 where it took 100 and a run
24 where it took 32. A drawing of 1 000 000 entities (1 780 000 items: lines, arcs, circles, polylines with a bulge, texts and one
INSERT in fifty) keeps 237 MB of display list where it kept 335, and of 100 000 entities 23.6 MB where it kept 33.4. An arc keeps
its box: worked out at each ask, from four sines and cosines, it made the frame of 1 000 000 entities shown whole 10 per cent
slower, for the box of each arc drawn as a dot is asked for at every frame.

The entities the list is made from keep what they have read, and that is small too: a DXF of 1 000 000 entities (77 MB), once
displayed, holds 364 MB in the objects of its database, 73 MB of them its bytes, where it held 737 MB. The entities of a drawing
share the object of each look, a polyline asked for its width keeps none of its vertices, and an entity as it was read from the file
takes 104 bytes. Opened, displayed and its pick index made, the drawing grows the heap by 650 MB (the display list 237 MB of it).

The styles a hatch or an MTEXT makes of its own, the lines of a pattern, the middle colour of a gradient and the runs of an MTEXT in a
colour, are one object for each colour and weight, as the style of a LINE is. A drawing of 100 000 entities, half of them hatches (solid, or
ANSI31 and AR-BRSTD) and half MTEXTs of three to four lines, 250 000 texts among the items, held 75 000 styles with their looks, one for
each hatch and MTEXT, and holds three: 343.6 MB of heap where it held 351.0.

What else a displayed drawing keeps is kept for the next time it is drawn, and was weighed before it was let go. The shapes an entity has
read (128 bytes of each of 1 000 000 entities, 128 MB) take 2 to 5 µs and 3 KB of garbage to read again for a LINE, an ARC, a CIRCLE or a
TEXT, and 10 µs and 6 KB for a polyline. A layer switched on at 1 000 000 entities, which draws its entities again, took 1.1 s with the
shapes kept, 1.5 s with those of the polylines read afresh (578 MB of heap in place of 651) and 2.4 s with all of them (523 MB). The
strings of a hatch's loops, 45 MB of the 351 MB of the hatch and MTEXT drawing above (900 bytes of a hatch of four vertices), cost 10 µs a
hatch to read again: a layer switched on in that drawing took 590 ms with them and 710 ms without (300 MB of heap in place of 351). They
stay. The handle of an entity is one string, shared by its database item, its display items and its run: 32 bytes of each entity, 31 MB at
1 000 000. An arc's box is 32 bytes of the 104 of its item, 25 MB at 1 000 000 entities; the frame of a drawing shown whole asks for it at
each arc it draws as a dot, so it is kept.

The shapes of a LINE, an ARC, a CIRCLE and a LWPOLYLINE are read from the bytes of their records (see "Numbers" in the reader guide), with
no string made of a group and no reader made for the entity: 0.2 to 0.5 µs and 64 to 88 bytes of garbage for the first three, where they
took 1.1 to 1.6 µs and 3.2 KB, and 2.0 µs and 3.0 KB for a polyline of four vertices with a bulge, where it took 4.0 µs and 6.6 KB (1.4 µs
and 2.3 KB of it the closed polyline with an arc that it is). The shapes of the 78 000 of them in a drawing of 100 000 entities take 86 ms (123 under .NET Framework 4.8)
where they took 170 (270), and its cold display (open not counted) 350 ms where it took 400 under .NET 8 and 550 where it took 650
under .NET Framework 4.8; a drawing of 1 000 000 entities displays in 3.1 to 3.9 s where it took 3.5 to 4.0 under .NET 8 and in 5.0 to 5.5 s
where it took 6.1 to 7.0 under .NET Framework 4.8. The 4 377 of them in an AutoCAD sample whose coordinates have 17 digits (070-PBBASE) take
14 ms where they took 37 under .NET 8, and 4 ms where they took 21 under .NET Framework. The display list, the heap (650.9 MB at 1 000 000
entities) and a layer switched on (1.0 s) are as they were, since the shapes are kept. They are kept still, the faster read
notwithstanding: a layer switched on at 1 000 000 entities with the polylines' shapes read afresh took 1.3 to 1.5 s where it takes 1.0 s, for
578 MB of heap in place of 651, as it did before the faster read, since a polyline's own making is most of its cost.

The shapes of a TEXT and an MTEXT are read from the bytes too, and the number reader every group goes through reads a number of up to 19
digits from its characters (see "Numbers" in the reader guide), but a cold display is hardly faster for them. A LINE, an ARC, a CIRCLE and
a polyline are drawn from their shapes, which are 20 % of the 300 ms of the drawing of 100 000 entities (.NET 8) already; a TEXT is drawn
from the groups of the entity itself, whose numbers are what the faster reader helps: the 20 000 TEXTs of the drawing alone display in
41 ms where they took 49 (.NET 8); and an INSERT is drawn from the entities of its block, not from the shapes it places, which only what
picks, snaps and measures from the shapes of the file asks for, with the layers of the entities round it. The cold display of the whole
drawing is the same within the noise of a machine other processes take cores of (medians of 9 runs, three alternated rounds: 311, 318 and
318 ms where it took 296, 321 and 311 under .NET 8; 510, 496 and 506 where 506, 509 and 495 under .NET Framework 4.8), and so is that of
the same drawing with 17 digits in every coordinate (about 350 ms under .NET 8, 560 under .NET Framework 4.8, both ways).

What the display itself reads of an entity was found in a sampled profile of that drawing before anything in it was changed, and it was
not the shapes. A LWPOLYLINE asked whether it has a width (`HasWidth`, asked of every polyline before it is drawn) made the typed value
of every group of its record, a string for each coordinate, to look at the widths among them: 31 % of the cold display of the drawing
and 58 % of one of polylines alone, 0.74 µs and 2.4 KB of garbage a polyline. Whether an entity is visible made the list of every group
of its record to read the one (60), 0.34 to 0.39 µs and 0.5 to 1.1 KB, and the look of an entity (layer, colour, line weight, linetype,
thickness and handle) a dictionary for each entity to hold the first group of eight codes, 0.44 µs and 344 bytes. Each now walks the
bytes of the record where its groups stand, with no list, no dictionary and no group made a string but the widths and the words: a
polyline's width 0.21 µs and 24 bytes, visibility 0.07 to 0.09 µs and 24 bytes, a look 0.28 µs and 128 bytes. A TEXT is drawn from one
pass over its groups (`DxfDBText.ReadForDisplay`) where each of the twelve properties the display reads, the words, height, place, turn,
slant, width factor, justification, mirrors and style, found its own among them again (about 2 µs and 2 KB for them); an attribute,
a text with an extension dictionary, whose contexts may put it elsewhere, and a copy that carries contexts are read property by
property as before. The pass keeps nothing, for the groups of a record never change once written and a text read afresh each time is
one an edit cannot leave stale; the 48-byte tuple the properties keep for the contexts of a text that has none is not made for a text the
display draws, 4.7 MB less heap at 100 000 TEXTs. A block with no handle, as in a file of R12 or one written by hand, was listed anew
for each INSERT of it (100 000 times in a drawing of INSERTs of one block); it is listed once a build, by its name.

The cold display of the drawing of 100 000 entities (open not counted) takes 255 ms under .NET 8 where it took 330, and 431 ms under
.NET Framework 4.8 where it took 519, with 154 MB of garbage in place of 277; a layer switched on 75 ms where it took 123 (.NET 8) and
124 where 175 (.NET Framework), and a REGEN 219 ms where it took 267. The 100 000 texts of the file of texts alone (18 groups each, a
second point, a turn and a style) take 245 ms where they took 360, the 100 000 polylines 439 where they took 492 (.NET 8: most of what is
left of a polyline is the loop it is made, 1.7 µs and 2.9 KB, which the shapes of an entity keep, a test holding that they are the same
objects each time they are asked for), and 100 000 INSERTs of a block of 20 entities 1 175 ms where they took 1 591, with 634 MB of
garbage in place of 1 619. The drawing of 1 000 000 entities displays in 2.8 s where it took 3.4 (.NET 8) and in 4.3 s where it took 5.0
(.NET Framework), 1 583 MB of garbage in place of 2 715 and the same 552 MB of heap. The display lists and the bytes a drawing
saves are those they were: 167 samples of AutoCAD and five generated drawings give the same list, item for item and field for field, and the same
pixels in three views, plain, selected, highlighted and with a hover, as they did (under .NET 8 the pixels of eight of the 172 drawings differ
between two runs of the unchanged code, and are judged by the lists alone).

What is left in a sampled profile of an INSERT's own part, after the above, was the INSERT itself and the loop of a closed polyline. An INSERT
was asked for its block (`BlockTableRecord`), its point (`Position`) and its placing (`BlockTransform`) one after another, each finding the
normal, the scale factors and the angle again among the groups of its record, and the placing making two matrices of sixteen numbers: 1.7 µs
and 2.5 KB of garbage an INSERT, 16 % of a drawing of INSERTs alone. They are now read in one pass over the bytes
(`DxfBlockReference.TryReadForDisplay`), 0.6 µs, for an INSERT whose record holds no extension dictionary: such an INSERT has no annotative
context and no clip, so neither is looked for (the dictionary of a record, its handle, and a clip's boundary in it, were each a walk over its
groups). An INSERT with a dictionary, a copy that carries contexts or one in no drawing, and one given its block by code, are read property by
property as before. The arithmetic is that of the properties, step for step, and a test holds the point, the entries of the matrix and the block
the same to the bit over generated records. Whether an INSERT is an array (a MINSERT, told when its object is made, for every INSERT of a
drawing) is found by a walk of the bytes, as is a polyline's width, where it was told from the list of all its groups. An INSERT that
no ATTRIB follows no longer makes the frame its attributes are drawn in. The block a run of INSERTs places and the layer a run of entities
are on are found again by the very object asked for last, where a dictionary was asked each time. The loop of a closed polyline with a bulge
(`GeoPolygonArc3`, and its area, which the display asks for to tell a loop from a line) was made of three lists, copies of the lists
given, a chain of its vertices to find the plane and an edge for each side, then laid out through four more lists: it is built in the
arrays it keeps, with the same plane and the same edges, and laid out into the arrays of the loop it makes, 0.61 µs and 2.2 KB for the loop
and its area where it is 0.37 µs and 0.6 KB (.NET 8; every vertex, bulge, normal, plane and area is the same to the bit, as are the words of
every exception, over 300 000 generated loops). The end of a line of a record is looked for in its first 24 bytes by a plain loop, before
the vectorised search of the rest, which a line of three bytes pays more to start than to finish.

The cold display of the drawing of 100 000 entities (open not counted) takes 217 ms under .NET 8 where it took 247, and 345 ms under .NET
Framework 4.8 where it took 449 (medians of three alternated rounds of seven), with 121 MB of garbage where there were 155; a layer
switched on takes 45 ms where it took 52 and 78 where 89, and a REGEN 109 ms where 124 and 173 where 221. 100 000 INSERTs of a block of 20
entities take 858 ms where they took 1 115 (.NET 8), and 1 494 where 2 057 (.NET Framework), with 424 MB of garbage in place of 640, and a
layer switched on in them 316 ms where 441 and 550 where 758. The drawing of 1 000 000 entities displays in 2.1 s where it took 2.3
(.NET 8) and in 3.8 s where it took 4.4 (.NET Framework), with 1 155 MB of garbage in place of 1 492 and a REGEN 1.2 s where 1.3 and 1.8 where 2.2; a MOVE
and its display at 1 000 000 entities, 250 to 300 ms, is as it was within the noise of the machine. The display lists, the bytes a drawing
saves and the pixels are those they were: 167 samples of AutoCAD and nine generated drawings (INSERTs plain, scaled alike and unalike, mirrored,
with a normal, in arrays and with attributes) give the same list, item for item and field for field, and the same bytes saved, under
.NET 8 and .NET Framework 4.8, and 171 of them the same pixels in three views, plain, selected, highlighted and with a hover.

The note of that round said a MOVE and its display at 1 000 000 entities was no slower and not told from the noise of the machine. It
was slower: with the machine quiet and the read-aheads of the undo steps given time to finish between the moves, the display after a
MOVE of one line (the move itself is 10 ms) took 232 and 239 ms before the INSERTs were read in one pass and 296 and 292 after (.NET 8,
medians of eight moves, alternated). The display after an edit makes the list again from the older one: it walks every entity and
copies the items of those the edit left alone, and for each it asked the older list's table of insertion points for the entity's
handle (a hash of a string that ignores case and a probe among 220 000 entries, a million times), 180 ms of the 300. The run of an
entity now says whether the entity kept a point when it was drawn (a bit in the count of its items, so that a run is still 24 bytes),
and only those 220 000 are looked for. The patched list then shares the table of the older list and copies it only when it has a point
to take out or put in (those of an entity drawn again, erased or hidden since, taken out as the patch comes to it, a run of the older
list that no entity met being found by one pass over a bit for each run where the count of the entities met is short), so that moving
a line copies nothing and moving a text copies it once. The display after a MOVE of one line
at 1 000 000 entities takes 165 ms where it took 295 (.NET 8) and 375 where it took 540 (.NET Framework), the MOVE with its display 125
ms where 336 and 307 where 399; the rest is the walk over the entities and the copy of their 1 780 000 items.

What a display asks of the record of an entity was still two walks over its bytes, one for its look (layer, linetype, thickness,
colour, lineweight, true colour and handle) and one for whether it is hidden. It is one: the walk over the groups of the head record
finds the first of each code of the look, as before, the places where they stand are hashed and compared with those of the looks the
file has shared (64 are remembered by their bytes), so that an entity of a look met already makes no string of them and no `Look`,
and whether the entity is hidden is settled in the same walk by the rules of the group 60 and kept with the look, to be read again when
the record is written anew. A group 102 that opens a group of an application is told from its bytes, a brace or not as `Trim` reads
the value (the first byte that is not a space or a control white space, read as text only where it is beyond ASCII), and no longer made
a string. The origin of a block (`DxfBlockTableRecord.Origin`, 0.25 µs and three reads for each INSERT) is read once until the records
of the file next change, as the contexts of an INSERT are, and the style of the last colour and weight is answered as it was, as the
layer already was. A layer switched on at 100 000 entities takes 48 ms where it took 60, at 1 000 000 entities 492 where 696, and a
REGEN of 1 000 000 entities 1.2 s where 2.0.

The greatest handle of a drawing, which opening it asks for (a pass over every group of every record, a quarter of the time it takes to
open 1 000 000 entities), is found as the walk that lists the records goes by their groups: the first 5 of each record outside the
header (105 for a DIMSTYLE, whose 5 is the name of its arrow block in a file of R12) and the greatest value of a pointer (320 to 369,
390 to 399, 480, 481 and 1005). 1 000 000 entities open in 0.50 s where they took 0.90 (.NET 8), 100 000 in 45 ms where 86, and under
.NET Framework 1.8 s where 3.1 on a loaded machine (0.87 s where 1.30 on a quiet one). A new handle is the one it was: tests over
generated files hold it, with the seed, the pointers, the header's own 390 and a DIMSTYLE.

An INSERT whose scale factors are not alike (2 and 0.5, for one) or whose block is turned out of the drawing's plane draws the arcs and
circles of its block as the chains of points they become, 180 for a circle and up to 91 for an arc, each found by the shape's own
arithmetic: 0.16 ms an INSERT of a block of 20 entities with five circles and five arcs, 3.5 s for 20 000 of them. The points of a shape
of a block, before the matrix of the INSERT, are found once a build for all the INSERTs that place it (the shape is a value that never
changes, so a sample is never out of date), and each INSERT puts them through its own matrix into its array at once. 20 000 INSERTs
display in 0.41 s where they took 3.5 (.NET 8; 0.72 s where 4.5 under .NET Framework), a layer switched on in them in 0.19 s where 1.2, with
451 MB of garbage where there were 1 479; every point and chain is the same to the bit. The cold display of 100 000 mixed entities is as it
was within the noise (222 ms where 233; the first touch of every record and its shapes is what it does), 98 MB of garbage where 107.
The display lists and the bytes a drawing saves are those they were: 167 samples of AutoCAD and twelve generated drawings (INSERTs plain,
scaled alike and unalike, mirrored, with a normal, tilted, in arrays; 100 000 mixed entities and 100 000 INSERTs) give the same list,
item for item and field for field, the same bytes saved and after a MOVE and an added entity, and the same new handle, under .NET 8 and
.NET Framework 4.8, and 179 of them the same pixels in three views, plain, selected, highlighted and with a hover.

What was left of the display after a MOVE of one line at 1 000 000 entities, the walk over every entity and the copy of its 1 780 000
items one by one, is gone. A display list keeps the list of entities it was drawn from, and its version, which the space of a drawing
counts up for each entity added to it or erased from it (an entity added stands last), and its runs, its items and its box are arrays
that a patch copies in stretches: where the entities are those the older list was made from, but for those erased and those added, the
patch does not walk them. The entities an edit names are found by their places among the entities of the space (a few, up to twelve,
by a walk of their records, and by the handle index the editing already keeps), the runs of those erased by one walk over the handles
of the runs, the runs that read a layer the edit changed or something a named entity drew from their masks, and each is drawn again,
or dropped; the runs between are copied by one `Array.Copy` of their items and one of their records, and the entities added are drawn
last. In a space with a draw order table the runs stand in the order of the table, not at the places of the entities: the list keeps a token of the table as it was drawn from, which stays the same through the cleaning that takes an erased entity out of the table and changes with any other write of it, and while the table has not been reordered since, the entities an edit names are found by the handles of their runs (one walk), and an entity added stands last when the table gives it no sort handle and its own handle is not below any sort handle there is, where a REGEN draws it last too. A table written since (DRAWORDER, TEXTTOFRONT, an undo or a redo), an entity put back in the middle of its block by OOPS or ENTDEL, and a list in which two runs share a handle, are drawn by the walk below. A MOVE of one line on a plan of 309 134 objects with a draw order table costs 0.01 to 0.03 s, where it cost 0.17 to 0.39 s. Where that cannot be known (an undo or a redo, which read the drawing back as other records; more entities named than a walk
finds by place; an entity added or erased that no handle names; an entity with no handle; a draw order table written since, or the Block Editor hiding
entities; an MTEXT that lists linked columns, which the walk of its block leaves out) the patch walks the entities as before, but by
their records and not by an object made for each, finds the older run of each by the run that follows the last (and by one of the
sixteen after it where an entity was erased), copies the runs it takes in stretches, and looks the runs up by handle only where an
entity is many runs from its place. The box of the patched list is the older list's grown by the items drawn again where no item
dropped or drawn has a side level with a side of the older box (the items kept then still reach every side, so it is the box a fold of
every item gives, to the bit), and is found again from every item where one has, or more than 64 runs were dropped, as a layer switched
drops them. At 1 000 000 entities (best of seven, alternated with the older build, .NET 8 and .NET Framework 4.8) the display after a
MOVE of one line takes 18 ms where it took 93 and 22 where 198, after an ERASE of one 26 ms where 196 and 25 where 278, after a COPY of
one 25 ms where 192 and 30 where 283, with 76 MB of garbage where 115 under .NET 8; at 100 000 entities 1.4 ms where 7.8 and 1.5 where
17.5 for the MOVE, 1.9 where 13.8 and 1.5 where 24.8 for the ERASE, 2.3 where 13.7 and 2.2 where 23.7 for the COPY, 3.9 MB of garbage
where 6.5 (.NET 8). The cold display, a layer switched on or off and a REGEN are as they were within the noise of the machine (the
1 000 000 entities displayed in 2.4 s and regenerated in 0.76 s under .NET 8 as before), because they draw every entity or a third of
them again, and the display list keeps its 627 MB. The shapes an entity keeps stay: not keeping those of a LINE, an ARC and a CIRCLE
would take 55 MB off the heap (572 MB where 627) and put 27 per cent on a REGEN and on a layer switched on (1.6 s where 1.26, 0.73 s
where 0.57), the shapes being read afresh for each. The display lists, the bytes a drawing saves and the pixels are those they were: 167
samples of AutoCAD (cold, after a MOVE, an ERASE, a layer off and on, a REGEN and the layouts; the bytes saved but for the four with an
ACIS body, whose bytes are not the same from one run to the next in any build) and a generated drawing of 20 000 entities after eight
MOVEs and ERASEs, a COPY, a layer off and on and a REGEN, item for item and field for field, under .NET 8 and .NET Framework 4.8, and
the pixels of the 167 samples and of a generated drawing of 100 000 entities in three views, plain, selected, highlighted and with a hover.

A layer switched off at 1 000 000 entities is patched in 36 ms where it took 96 (.NET 8; 78 where 177 under .NET Framework 4.8). The
runs of the entities that read the layer, a third of the drawing, were each drawn again, an entity made of its record, its layer read and
found off, and nothing drawn. The runs that read the layer and no other (the bit of a layer in the masks of the runs stands for one layer,
or for all of the layers beyond the 63rd, which share the last bit, and then counts only where every one of them is off) are no longer among
the runs drawn again: the pass that copies the runs between those that are takes each of them as an empty run of the same layer, as `Draw`
would leave it, its insertion points dropped, and reads nothing of its record. A run that read another layer besides (an INSERT on the
layer switched off whose block holds entities on others is drawn again, and ends as one that read the one layer), a run an edit names, and a
run that read what another drew are drawn again as before. The pass reads no handle, whose string is a read of memory for each of the
million runs: the count of runs without a handle is asked of the older list, which has none, and a run's handle is read only where it
kept an insertion point. The box a patch that dropped more than 64 runs finds again from every item is folded in pieces on up to eight
threads for a list of more than 131 072 items (the box of a few items is found by one thread): the least of some numbers is the same in
whatever order it is found, so the box is the one a single fold gives, to the bit, with zeros of either sign. The layer switched on draws
the third of the entities again and takes what it took (0.5 s), as does a REGEN (0.76 s) and the cold display (2.2 s). Of the cold display
the collector's pauses are 0.7 to 0.9 s: it makes 840 MB of objects, 426 MB of which stay, in 49 collections, one for each 17 MB of new
objects, and every collection carries the survivors a generation on. With a first generation of 256 MB (the environment variable
`DOTNET_GCgen0size=0x10000000`, which a host process sets and a library does not) the pauses are 0.36 s and the display 1.8 s.

The heap of a displayed drawing of 1 000 000 entities is 610 MB where 627 (.NET Framework 4.8: 618 where 635), 17 MB less in the objects
of a drawing as it was read: a `DxfItem` takes 96 bytes where it took 104 (its removed, hidden and in-paper-space flags are bits of the
word that holds its count of records, set by a compare and swap), and a `DxfPolyline` holds one reference to what it was read by (its
vertices, where each begins, its count, its normal), made when a vertex is asked for, where its eight fields took 56 bytes of each of the
200 000 polylines (8 MB). A `DisplayText2` stays at 128 bytes: its fields take 109 and the object rounds up to 8, so that only a whole
field (8 bytes) moved to the `Extra` that few texts have, the rotation say, would take 8 bytes off every text and put 72 on every text
that has one. The index of handles of a drawing read ahead for an undo (up to three are held beside the one shown) holds the record
of each entity and not the object made for it, the object being made where the handle is asked for, as the index of the shown drawing
does: a heap of 1 235 MB where 1 357 after a MOVE of one line with the drawings of the undo and the redo read ahead, and three moves with
their undos and redos allocate 6.1 GB where 6.5. The reader of a closed polyline from its bytes keeps the lists of vertices it made where
none lies on the one before, not copied, and makes the normals of the edges by a loop and not a closure and a converted list: 1 040 bytes
a read where 1 408 (.NET Framework 4.8), 839 MB of garbage where 915 for the cold display of 1 000 000 entities (.NET 8). Display lists,
their boxes, insertion points, the bytes a drawing saves and the pixels are those they were: 167 samples of AutoCAD (cold, after a MOVE, an
ERASE, a layer off and on, a REGEN and the layouts; the bytes saved but for the one with an ACIS body that differs on every run, as before),
item for item and field for field under .NET 8 and .NET Framework 4.8, and the pixels of the 167 samples in two views, plain, selected and
highlighted, under .NET 8. (Of two passes with the older build the first differed from the second in the pixels of 11 files, every
display list the same; the new build equals the second, as two more runs of the older build over those 11 do. The first pass is not explained.)

The cold display of 1 000 000 entities makes 532 MB of objects where it made 837, and is collected 31 times where 47: 1.52 s where 1.82
(best of 15 runs alternated with the older build in three passes, .NET 8; median 1.74 s where 2.15), the collector's pauses 0.5 s where
0.9. Under .NET Framework 4.8 it makes 540 MB where 860, 82 collections of the youngest generation where 123, and takes 2.80 s where 3.10
(median 2.88 where 3.19), and under .NET 10 515 MB where 764 and 1.52 s where 2.43 (median 1.97 where 2.79; two passes). A REGEN takes 0.58 s where 0.80 (median 0.73 where 1.06; .NET Framework 4.8 1.27 s where 1.37), a layer
switched off 22 ms where 35 (median 30 where 47; .NET Framework 4.8 42 where 63), a layer switched on 314 ms where 342; a MOVE of one line
is 16 ms as it was. What changed, each a part of the garbage or of the walk of the records that the profile of the cold display showed:

- An entity of one shape keeps the shape itself where it kept a list of that one shape (24 bytes of each of 780 000 entities), which made
  an enumerator of 48 bytes for every walk of it. `DxfItem.Shapes` still gives the list, made when it is asked for and kept, so that it is
  the same list each time; the drawing takes the shape bare (`DxfEntity.GeometryOrOne`) and walks a list by place.
- The width of a LWPOLYLINE and the groups of a TEXT are found in the walk of the record that finds its look, by the same code fed the
  groups that walk reads anyway (`WidthScan`, `TextScan`), where each was a walk of its own over the same bytes. A polyline found to have
  no width is marked so on its item (the one bit left in the word that holds the count of its records), so that a REGEN does not walk each
  of 200 000 polylines to be told it again (`HasWidthOf` was 11.6 per cent of a REGEN); a polyline with a width is walked each time, and the
  mark goes where the record is written anew. The groups of a text are read into a thread's slots that the look's walk filled, found by a
  switch where each group was looked up in a list of eighteen codes. The look is read in this walk only for the drawing (`LookOf` is asked
  for it, `DxfItem.HandleForDisplay`); every other reader of a look walks as before.
- The box of a text is found with no array made (five of them, 190 bytes of each of 200 000 texts), and the width of its words by a walk of
  the letters where a split of them made a string for each line. The numbers of the run of a polyline are kept in a list of the builder's,
  emptied for each polyline, where a list grown from nothing made three arrays for each. The vertices, bulges and normals the reader makes
  of a closed polyline of four vertices are in lists of a thread's own, emptied for each, as the shapes made of them copy what they keep.
- The room a list needs is made after the first 4 096 entities (`DisplayList2.Reserve`): a run for each entity, the items and the
  insertion points in the proportion those drawn showed, where the arrays and the table were made again by doubling twenty times, some
  70 MB of arrays on the large object heap. A list that holds more than the room made grows as before; one that holds less is cut to its
  size, and the table of points, made with room to within a tenth of what it holds, is not made over.
- A layer switched off at 1 000 000 entities is patched in pieces on up to eight threads where more than 131 072 runs are taken: each
  piece counts the items it keeps, so that the next knows where its own go, and moves its records and, by one copy for each stretch of
  runs that stood together (a call to `Array.Copy` for each of 667 000 runs took more than the copying), its items. The insertion points of
  the runs dropped are taken out of the table, copied for it, by another thread at the same time, and the box of the older list is told of
  the first of the runs dropped, in their order, after. The taking out was the part left once the rest was in pieces: 12.5 of the 33 ms
  (a copy of 267 000 points and 67 000 removals; the list asked its table for the handle twice for each of them, and does so once now),
  where it had been 2.5 of 36 beside the 17 ms of the records and items moved by one thread. What the profile of a layer switched off still
  shows is the box of the list, found again from every item for the runs dropped (7 ms), and the records and items (4.5 ms).

Not kept: the shapes of a LWPOLYLINE, as those of a LINE, an ARC and a CIRCLE were not (see above). Dropping them takes 68 MB off the heap
(526 MB where 594) and costs nothing in the cold display, but a REGEN reads each of 200 000 polylines again and takes 0.84 s where 0.60
(median 1.03 where 0.74): 39 per cent more, so they stay. The display lists, their boxes, runs and insertion points, the bytes a drawing
saves and the pixels are those they were: 167 samples of AutoCAD (cold, after a MOVE, an ERASE, three layers switched off and on, a REGEN
and the layouts; the bytes saved but for the one with an ACIS body that differs from run to run, in the older build too) item for item
and field for field under .NET 8 and .NET Framework 4.8, and the pixels of the samples in two views, plain, selected and hovered, under
.NET 8; and the generated drawings of 100 000, 200 000 and 1 000 000 entities the same way, the last two being those whose layer switched off is taken in pieces.

What the profile of the cold display of 1 000 000 entities showed after that was the loop of a closed polyline with a bulge, the layers of the
entities, the cases of `Draw` and the words of a TEXT. The loop (`GeoPolygonArc3`, which a closed LWPOLYLINE with an arc is read as) walked the vertices
it was given as a sequence, which made an enumerator for a list, and `GeoPlane3.ContainsAll` made another for the array of the
vertices when the loop asked whether they lie in one plane (88 bytes of the two). Both read by place now, a list or an array being what the shapes hold,
and a sequence is copied once as the bulges and normals were; the loop takes 360 bytes where it took 448. Its `Area`, which the display asks for to tell a
loop from a line, laid the loop out as a polygon of the plane, a `GeoPolygonArc2` of 40 bytes and two arrays of 130, 176 bytes of each call; it lays the
edges out into two arrays of the thread's own (64 edges and fewer) and measures them there, by the same sum (`GeoPolygonArc2.SignedAreaOf`, which the
polygon's own `SignedArea` calls too), and makes no garbage. The polygon laid out drops an edge whose ends land on one point, which only a point
tolerance finer than the planar one lets a loop keep (two corners 0.005 apart along the normal under 1E-6 and 1E-2): that loop, and one of more
than 64 edges, is laid out whole as before. Every vertex, bulge, normal, plane normal and area, and the words of every exception, are the same to the bit
over 540 000 generated loops, built from a list, an array and a sequence, in every plane and turn, with arcs facing both ways, corners repeated and
loops of up to 125 edges, under .NET 8 and .NET Framework 4.8. 200 000 polylines of four vertices with a bulge are displayed in 0.26 s where
they took 0.34 and with 169 MB where 219 (.NET 8; 0.88 s where 1.03 and 170 MB where 221 under .NET Framework 4.8), the REGEN
being as it was (the shapes are kept).

The layer of an entity was asked of three tables for each entity drawn: its name made one shared string (`LayerOf`, a table by exact spelling),
whether it is on and the colour, weight and linetype it gives (`LayerNamed`, a table that ignores case) and its bit in the masks of the runs
(`DisplayList2.LayerBit`, the same), each with a cache of the last hit by the very string, which missed whenever two layers took turns, as the
entities of a drawing do. `Draw` finds the three in one of eight slots (`LayerSlot`) by the string the entity's record gave for its layer, the one
string the entities of one look share: the shared name, the layer's state and, for the list being built, its bit. A slot is written over, the
oldest first, where a ninth layer takes a turn, and the slots are cleared with a build; a layer 0 in a block, which takes the layer of the INSERT, is
a slot by that layer too. The bits are given in the order the layers are first drawn, as before. 200 000 lines on three layers in turn are redrawn in
18 ms where they took 25, those on one layer in 17 where 20 (.NET 8; REGEN 80 ms where 103 under .NET Framework 4.8, on one layer 77 where 89), and the
cold display of 1 000 000 entities takes 80 to 100 ms less (an ablation of the slots alone, .NET 8).

The cases of `Draw`, a pattern switch of seventeen classes, were tried in turn for every entity: a LINE, an ARC and a CIRCLE meet them all, four of them
unsealed classes (a block reference, a text, an image and the dimensions), whose cast walks the bases of the entity. A LINE, an ARC, a CIRCLE and a
LWPOLYLINE (whose width is asked first, as the last case did, and which is drawn as a band where it has one) go to their shapes before the switch.
It takes some 10 ns an entity: 18 ms where 20 for a REGEN of 200 000 lines, and no more than the noise of a machine at 1 000 000 entities
(an ablation of the switch alone, .NET 8).

The words of a TEXT, cleaned (the codes of a degree, a plus-minus and a diameter sign, the carriage returns) and trimmed, were made through a builder
of the words' length (some 100 bytes), the words again from it, and for each `Trim` an array of the characters to
cut (`Trim('\n')` in a library that targets netstandard2.0 makes one): 150 bytes of each text. The words are looked at once, and made again only where
they hold a carriage return or one of the codes; the ends are cut by the same rule by a walk of the words, which makes a string only where it cuts; and
a text of nothing but spaces is told by `IsNullOrWhiteSpace`. 200 000 texts are displayed with 65 MB of garbage where 95 and redrawn with 50 where 80,
in 0.10 s where 0.11 and 0.085 where 0.10 (.NET 8; 0.29 s where 0.38 and 0.21 where 0.28 under .NET Framework 4.8). The words of the texts of the samples
and of the generated drawings, with the codes in every case and place, are the same, as is every item.

The REGEN of a drawing of texts still reads the groups of each text again (`DxfFile.TryTextGroups`: 28 per cent of a REGEN of 200 000 texts, 13 of them
the walk over the groups): the cold display finds them in the same walk that finds the look, which a REGEN, the look being kept on the item, does not make.
Reading the code line of each group in one pass (`TryPlainCode`, as the walk of the whole file reads it) gave a REGEN of 87 ms with and without it,
and was not kept. The groups cannot be skipped but by keeping their places for each text, 144 bytes and 29 MB for 200 000, which the heap of a
drawing does not take.

At 1 000 000 entities (best of 15 runs alternated with the older build in three passes) the cold display takes 0.86 s where it took 1.04 under .NET 8
(median 0.88 where 1.09), 0.75 where 0.90 under .NET 10 and 2.48 where 2.65 under .NET Framework 4.8, with 452 MB of objects where 533 (460 where 541
under .NET Framework 4.8); a REGEN 0.39 s where 0.45, 0.36 where 0.41 and 1.08 where 1.24, with 276 MB where 306. Display lists, boxes, runs,
insertion points, the bytes a drawing saves and the pixels are those they were: 167 samples of AutoCAD and three generated drawings (60 000 entities on twelve
layers, one off, with INSERTs of blocks of layer 0 and of a layer of their own, and texts with codes; 100 000 and 1 000 000 mixed entities) item for item and
field for field under .NET 8 and .NET Framework 4.8 (the 1 000 000 under .NET 8), the bytes saved of the 169, and the pixels of the 169 in two views, plain and
selected, under both.

Of the 454 MB the cold display of 1 000 000 entities made, 410 were kept and 44 were garbage: the objects and arrays the display and the shapes
of the entities are made of, which are what the next REGEN, pick and snap read. The garbage was nearly all one thing, the array of four numbers a
chain of two vertices was given for its constructor to drop (a LINE, and the first run of a closed polyline with an arc: 56 bytes of each, 31 MB),
and a chain of two is now made of its four numbers. What was kept and could be smaller was the array of normals of each loop of arcs in space, 112 bytes
in a loop of four edges, which a closed polyline with a bulge is read as: a loop whose arcs share one normal holds the one and reads each edge's
from it (`GetNormalAt`), and makes the array only when `Normals` is asked for, and keeps it (a loop of four edges with one arc is 264 bytes where it was
360, and the display never asks). The cold display makes 404 MB where it made 454, and a REGEN 244 where 276; the objects kept are 392 MB where 410. A
text in the style Standard made a string of 40 bytes for its style, and an INSERT one for its block: they are read as the string the record before
gave where it spells the same (printable ASCII of 64 letters or fewer, among the last four of the thread), 7.6 MB of the 75 of 200 000 texts. What is left
is the display list itself (the arcs 79 MB, the chains 56, the texts 25), the shapes of the entities (64 to 88 bytes a LINE, ARC or CIRCLE, a
loop's arrays), the objects of the entities (36 MB) and the handles (32 MB). Not keeping the shapes, which the display alone reads, makes the heap 92 MB
lighter (300 MB where 392) and a REGEN 0.8 to 1.0 s where it takes 0.4 to 0.55 under .NET 8, for their numbers are read again from the bytes each time, so they
are kept. The entity objects bind themselves to their records as they are made, so dropping the ones the display made could drop one that
another thread asked for meanwhile; they stay. Display lists, boxes, runs and insertion points, the bytes saved and the pixels in three views are those
they were (167 samples and six generated drawings), as is the display of the 1 000 000 entities.

An open polyline with a bulge in a tilted plane, which is read as a chain of arcs in space (`GeoPolylineArc3`), is held as a loop is: its arcs share
one normal, which the chain keeps once, and the display reads each edge's from it (`GetNormalAt`); the array of normals is made, and kept, only when `Normals` is
asked for, or where the last vertex was given a bulge or a normal, or two arcs face different ways. Twenty thousand such polylines are displayed with 812 bytes
a polyline where they took 1 636 (.NET Framework 4.8), and the list is item for item what it was.

Four more things the display of 1 000 000 entities kept or made are gone (kept 358 MB where 391, garbage 363 MB where 404; .NET 8, `d1m.dxf`). A chain
is an object of 72 bytes where it was 80: its four flags (closed, sampled, and for a chain of two which corner of its box each end is at) were four bools, which
fill a word, so that folding them into one flags field would have left it at 80 (measured: 80 bytes with four bools, 80 with one byte, 72 with none); they
are kept in the look the chain shares with the others of its style and layer (`DisplayLook.Chain`), which has one shared look for each of the
at most 16 flags a chain of that style and layer has, so that the chain still holds the one reference. The extended data of an object in no file,
which only a table record made in code has, is kept outside the object (a `ConditionalWeakTable`, asked only where an object made in code is bound to a
record), and an object of a record is 8 bytes smaller, a LINE's 24 where 32. A LINE, an ARC, a CIRCLE and an LWPOLYLINE are drawn through one object of each class aimed at each
record in turn (`DxfEntity.Glance`, one for each display builder), held by no record, where the display made an object for each and kept it, 20 MB: what the display
reads of these (their layer, look and shapes, and for a polyline its width, which reads none of its vertices) it reads through the record, so the object
holds nothing the next record needs; the object a reader that keeps one is given later (`FindEntity`, a walk of the block, an edit) is made then, as before, so
there is still one for one record. An object made for each record and let go of was the first form: a REGEN of 1 000 000 entities 7 to 10 per cent slower, where one aimed at
each is within the noise; a TEXT, whose object keeps the contexts it read, was tried the same way and left as it was (a REGEN 6 per cent slower for 8 MB). The records of
the space are walked as the list of the space itself where the block has no linked columns, where each display and REGEN copied it (8 MB). The cold display takes 1.25 s where
1.29 and a REGEN 0.57 s where 0.58 (medians of 9 runs alternated with the older build; .NET Framework 4.8 2.27 s where 2.33 and 1.00 s where 1.01; .NET 10 within its noise,
1.30 s where 1.28 and 0.55 s as before). Display lists (every space, field for field), a REGEN of the first, the bytes a drawing saves and the pixels of two views, plain and with
everything selected, are those they were on 953 drawings (812 DXF and 141 DWG of AutoCAD) under .NET 8 and .NET Framework 4.8, and on drawings of 100 000 and 1 000 000 entities.

The opening of a DWG, the first 0.6 s of which was the reading of its objects, is lighter in what it makes and keeps (a DWG of 300 000 entities with fractional coordinates, 9.1 MB, 54 MB
as the DXF it is turned into: 596 MB of garbage where 794, .NET 8; 617 where 924, .NET Framework 4.8). The DXF is written into one array that is made at once for the length a DXF of that DWG
has (seven times the file, 1.2 to 11.9 times in 182 drawings) and doubles only where that was short, where it went through a `MemoryStream`, a byte at a time, with a string made for each
group code, each whole number, each handle and each double, and each double's text tried back through `double.Parse`; the array is given to the reader of the DXF as it is, with its length, and cut to its
length first only where a quarter of it or more is unused (the drawing holds it for as long as it is open), where a copy of 54 MB was made and the array it was written in let go of. The
groups an object of the DWG holds keep a double or an int in the group itself (`DwgGroup.Real`, `DwgGroup.Whole`), 24 bytes in the list where it took 16 there and a boxed 24 apart, two objects for the collector to walk; a LINE keeps six of its
seven groups so. What only some objects carry (the owned entities and the ends of a polyline, the name and the entries of a table record, the block's own groups and the rest, some 110 bytes of fields) is
kept in an object of its own made when the first is set (an object of the DWG is 120 bytes where it was 392, its five lists made empty included), and the lists an object has none in (reactors, extended data, the groups every entity carries) are not made for it. An entity is given room for the groups it
adds, 7 for a LINE, 5 for a CIRCLE, a polyline's by its vertices, where a list grown by adding took 4, 8, 16 and kept what it did not use. An object of a LINE or a CIRCLE kept 731 bytes with the list
that holds it and the table of handles, and keeps 432. The bits of a DWG are taken from the bytes they lie in at once where all of them are there (a handle, a bit double, a raw double), and one at a time only where the end of the data is in the way,
so that a broken object is refused with the same message at the same bit. A DWG of 300 000 entities opened the first time in a process takes 1.26 s where 1.63 under .NET 8 (its objects 0.42 s where
0.61, the DXF 0.62 s where 0.74) and the next time 0.74 s where 1.12; under .NET Framework 4.8 1.53 s where 2.18 and 1.42 s where 2.05 (medians of 7 runs, the two builds alternated; .NET 10 1.29 s where 1.73 and 0.58 s where 0.96 in 5). Under .NET Core a double that is
neither whole nor very large or small (from 0.0001 up to 1E14) is formatted once, as the shortest text that brings it back, where the older code formatted it with 15 digits and tried that text back: the text is the same, to the byte,
for the 60 000 000 doubles it was tried on, and a number outside those bounds goes the way it did (under .NET Framework too since, see the DWG guide: its text is no longer the Framework's own). The DXF the reader makes of each of 182 DWGs (95 of AutoCAD's own
samples, 71 of the test files and 16 written by AutoCAD for the harness) is byte for byte what it was, under .NET 8 and .NET Framework 4.8, as is that of the two drawings of 300 000 entities.
Of what remains in the 1.26 s, the reading of the objects is a third, much of it the collector walking the 300 000 objects it keeps while they are made; level with the DXF written,
and the read of that DXF by `DxfDatabase` (0.12 s) comes after.

The same opening takes about half the time the first time in a process since the objects of a DWG of 4 096 or more are decoded on up to eight threads (a reader of its own for each, 512 objects
at a time, put back in the order of the file, so the DXF the DWG is made into is the same bytes whatever the threads), the numbers of that DXF are written as bytes in whole-number arithmetic under
every runtime (the text of the older code under .NET Core to the byte: 900 000 000 doubles tried, 300 000 000 under each of .NET 8, .NET 10 and .NET Framework 4.8, where the numbers whose 15 digits came within a
sixteenth of half the distance to its neighbour of being read back were left to the Framework's own `double.Parse`, which is not exact: they are not any more, the text is that of .NET Core on every runtime, see the DWG guide), the handles written are kept in a table made once, which takes
away the full collection the `HashSet` that grew made, and some sixty methods of the readers and writers are compiled fully at their first call (`AggressiveOptimization`, .NET Core only). A DWG of 300 000 lines
and circles with coordinates of three decimals (11.2 MB, 41 MB as DXF) opens in 0.65 s where 1.28 under .NET 8 (.NET 10 0.71 s where 1.27; .NET Framework 4.8 0.88 s where 1.35) and the next time in 0.56 s where
0.64 (.NET Framework 0.72 s where 1.15), medians of 9 runs alternated with the older build; display lists are those of the DXF, which is byte for byte the one it was for each of 274 DWGs, 1 001 written by the library
and three generated, under the three runtimes. The next opening gains little under .NET 8: the collector, one thread, takes half of the time the objects take once they are warm. Left as they were: the one full
collection that the read of the DXF makes in a first opening (26 to 29 ms, from the copy of an array that is more than a quarter unused), the tuple of 48 bytes that an MTEXT or an INSERT keeps of its contexts the first
time they are asked for, and the walk for linked columns.

A block's `Count` no longer makes a copy of its entities (7.8 MB at 1 000 000, 9.7 ms where 7.1), and the copy a walk makes (`GetEnumerator`, `AllItems`, `AllEntities`, `EntityByHandle`, which must be a copy, for the block is
changed while it is walked) is made once for walks that follow one another with no entity added or removed between them, and held only until the collector wants it: the lookups by handle that a hatch, a leader and a viewport
make each took 7.8 MB of garbage at 1 000 000 entities and take none. A walk that erases the entities as it meets them still passes over each of them once. Three more things were measured and left: the box of an arc (`DisplayArc2` is
104 bytes of 9 numbers and 2 references) could be made when asked for, saving 32 bytes of each arc, but it takes 50 to 68 ms to make a million where reading one kept takes 5.5, a price on each pass of the canvas over
the items that is paid for 2 per cent of the heap; the contexts a TEXT keeps (a 48-byte tuple) are not reached by the display of a plain TEXT, so that taking them out changed no byte of its heap; and the walk over the records for linked
columns, 6 ms in a display of 1 000 000 entities, is not kept between displays, for an edit of the extended data of an MTEXT does not change the list it is kept against.

`PrepareDisplay(space, progress, cancellationToken)` makes the list and the pick index of a space ahead, item for item the
list `GetDisplay` makes, telling `progress` the share of the space's entities drawn every 4 096 of them and stopping, with
an `OperationCanceledException`, when the token is cancelled; a list stopped is not kept, and is made whole when next
asked for. The window calls it on a worker thread for a drawing it opens, after `CadDocument.Open(path, progress,
cancellationToken)`, which is stopped the same way (see "Opening a drawing" in the app guide). A document is not safe to use
from two threads at once, so nothing else may use it until it returns.

| Item | What it is |
|---|---|
| [`DisplayPolyline2`](xref:OpenCAD2D.DisplayPolyline2) | a chain of points, open or closed: a line is one of two points; an ellipse and a spline are sampled into one |
| [`DisplaySegments2`](xref:OpenCAD2D.DisplaySegments2) | many separate segments in one item: the lines of a hatch's pattern. Those of a large hatch (more than 4 096 lines) are worked out when read and held only while someone uses them |
| [`DisplayRay2`](xref:OpenCAD2D.DisplayRay2) | a line without end from its base point: both ways for an XLINE, on from it for a RAY; the canvas draws the part the view shows (`TryClip`) |
| [`DisplayArc2`](xref:OpenCAD2D.DisplayArc2) | an arc or a whole circle, kept as an arc and flattened by the canvas to the tolerance of the screen |
| [`DisplayFill2`](xref:OpenCAD2D.DisplayFill2) | a filled outline with its holes: a solid hatch, a SOLID, and a WIPEOUT, which masks what is under it |
| [`DisplayGradient2`](xref:OpenCAD2D.DisplayGradient2) | a gradient-filled outline with its holes: a gradient hatch with its AutoCAD gradient shape, angle, shift and TrueColor stops |
| [`DisplayText2`](xref:OpenCAD2D.DisplayText2) | a text with its place, height, turn, width factor, justification and font name; the canvas sets the letters, a TEXT's spaces before and after its words kept, as AutoCAD justifies by them: "ABC " on the right of its baseline a space further left than "ABC"; in a block inserted with X and Y scales that differ the height is the stretch across the baseline and the width factor takes the stretch along it, as the block draws the letters (X 2, Y 1: height 2.5, width factor 2; X 1, Y 2: height 5, width factor 0.5, as AutoCAD's EXPLODE writes them; EXPLODE of an oblique text keeps a cosine factor in them that is not reproduced, and of a block turned over by X 3, Y -2 writes an oblique angle of 0) |
| [`DisplayImage2`](xref:OpenCAD2D.DisplayImage2) | a raster image with its origin, u/v vectors, file path, optional clip polygon, brightness, contrast, fade, transparency and bitonal colour |
| [`DisplayViewport2`](xref:OpenCAD2D.DisplayViewport2) | a viewport of a layout: its frame, and the model-space items it shows |

The six entities of the file give six items: four `DisplayPolyline2`, one `DisplayArc2` and one `DisplayText2`, in a box
from (0, 0) to (100, 75). A polyline of a LWPOLYLINE with an arc segment gives a `DisplayPolyline2` and a `DisplayArc2`.

How each entity is drawn:

| Entity | Drawn as |
|---|---|
| LINE, ARC, CIRCLE, LWPOLYLINE, POLYLINE | lines and arcs; a bulge stays an arc; a wide LWPOLYLINE fills each joined straight run as one polygon ring and joins corners as AutoCAD 2021 does (mitering straight corners at or above about 29 degrees, leaving sharper turns square-cut, and trimming straight segments against an adjacent non-tangent arc's radial cap) |
| ELLIPSE, SPLINE | sampled: a spline into 128 segments |
| POINT | a polyline of one point, one pixel on the screen (see [the dot of a point](#the-dot-of-a-point)), when `PDMODE` is 0 or the point's own layer is Defpoints (see [the point style](#where-the-point-style-reaches)), else nothing when `PDMODE` is 1; otherwise the marker shape for `PDMODE` and `PDSIZE` as AutoCAD 2021 sizes it: for `PDSIZE > 0`, `+` and `×` arms have length `PDSIZE` (`±PDSIZE/√2` in X/Y for `×`), while circle radius, square half-side and tick height are `0.5 × PDSIZE`; for `PDSIZE <= 0`, `+` spans `|PDSIZE|%` (`5%` at `0`) of the view height (`PointViewHeight`, else extents/limits height), circle and square span half that, and the tick is a quarter of the plus |
| 3DFACE | its edges |
| SOLID, WIPEOUT | a fill; a wipeout is a mask |
| HATCH | a solid fill, a real gradient (`DisplayGradient2` in all nine AutoCAD shapes with angle, shift, one-colour/two-colour stops, keeping TrueColors under `.ctb` plot styles), or the lines of its pattern cut by its loops (with its background fill underneath when a background colour is set); when FILLMODE is 0 any hatch (solid, gradient or patterned) draws nothing, as in AutoCAD 2021, and still counts in ZOOM Extents and ZOOM Object (AutoCAD 2021 is not consistent there); a pattern the drawing holds no lines of, with zero spacing or dash period, or whose lines miss every loop likewise draws nothing (a spacing within 1e-12 of the offset length counts as zero and draws nothing, where AutoCAD 2021 fills a DXF hatch of such a tiny or rounded spacing solid), and one that would draw more than OpenCAD2D's 250 000-line limit is filled solid when FILLMODE is 1 and draws nothing when FILLMODE is 0, as in AutoCAD 2021 |
| TEXT | a text item; SHX styles are stroked and boxed from the font's glyphs (using the bundled `opencad2d.shx` or any loaded SHX file), TrueType CJK text is measured from its font's glyphs, and other TrueType text falls back to a height-based estimate (`0.6 × height`) when no canvas measurer is attached. Vertical SHX styles (`IsVertical`) apply opcode 14 and stack letters top to bottom (each line stepping right by the vertical LF advance or `1.5 × height × widthFactor`), scale only X by `WidthFactor`, slant points by `y × tan(oblique)`, justify along local Y by `HorizontalMode` while ignoring `VerticalMode`, omit `%%U`/`%%K`/`%%O` bars, and carry that vertical frame for display bounds, `TextInk`, extents and picking (for example `txt.shx` `"AB1"` at height `10` spans `(-3.333, -40)` to `(3.333, 0)`). In a horizontal SHX font, `%%U`, `%%K` and `%%O` draw a line under, through or over the letters after them, as AutoCAD 2021 draws it: 0.2 of the height below the baseline, half the height or 1.2 heights above it, along the letters' pens but 0.15 of the height left of them, slanted as the letters, and a justified text is boxed with its lines ("%%uAB" of simplex 10 high is lined from -1.5 to 18.98); in a TrueType font the codes are likewise stripped from the displayed text and from width/ink measurements, and underline, strikethrough and overline strokes are drawn at the same -0.2, 0.5 and 1.2 height levels |
| MTEXT | a text item whose `Parts` are its picture, laid out as AutoCAD 2021 lays it out: the mask and the frame, then a text for each run of each line and a polyline for each line under, over or through a run and for the bar of a stack; see below |
| INSERT, MINSERT | the block's entities under the INSERT's matrix, to a depth of 12 blocks; every item is picked as the INSERT; the values of its ATTRIBs are drawn where the file puts them, an invisible one left out. A MINSERT is drawn in 2,000,000 cells or until it has given 2,000,000 pieces, then in the cells at the far corners of its array alone, which keep its extents: 1,000 columns by 1,000 rows of a block of two lines are drawn whole (8 s), 32,767 by 32,767 in part (2 s) |
| DIMENSION, TABLE | the block AutoCAD drew it with |
| LEADER, MLEADER | exploded, as AutoCAD breaks them: the arrowhead, then the line or spline |
| VIEWPORT | a `DisplayViewport2` |
| IMAGE | a `DisplayImage2` (drawing the raster pixels with clipping, transparency, bitonal tint, brightness, contrast and fade), plus its frame when `IMAGEFRAME` is non-zero; falls back to the frame outline alone when unloaded, missing (with its file name in the corner) or `ShowImage` is off — leaving that fallback frame and missing-file label marked `IsNotPlotted` when `IMAGEFRAME` is 0 or 2 — and hides the frame of a loaded image when `IMAGEFRAME` is 0 |
| RAY, XLINE | a `DisplayRay2`, across every view it crosses; its box reaches without end the ways it runs, so a pick anywhere along it finds it, while `DisplayList2.Bounds` and AutoCAD 2021's `ZOOM Extents` leave out `XLINE` and `RAY` completely (a line 100 by 50 from the origin and an `XLINE` through (200, 300) zoom to (0, 0)..(100, 50), and a drawing with only `XLINE`/`RAY` falls back to `LIMITS`). A crossing box or lasso it runs through takes it; a window never does |

A TrueType font is set by its own capital A, as AutoCAD 2021 sets it: the text height is the top of that letter, whatever
the font, so that the A of a TEXT 10 high is 10 high in Arial, Times New Roman and Courier New alike (an em of 13.97,
14.77 and about 17.5). A font the machine has not is drawn in the canvas's own font (the drawing font, Arial unless
changed), at that font's size. A font with no TrueType outlines, or with no letter A, is set as if its capital were 0.72
of the em. PSOUT writes its text in Helvetica, Times or Courier, and sizes it by the capital of that font.

A TEXT held by its bottom has the font's descent below the baseline down to its point (2.96 of a height of 10 in
arial.ttf, 3.33 in txt.shx), and one held by Middle has the middle of the ink of its own words there ("Hgpx" of arial.ttf
10 high has its baseline 3.53 below the point, "HHH" 5). The snap Insertion takes the point the text is held by, not the
start of its baseline. A TEXT on a tilted plane is drawn as the plane is seen in plan; on a plane seen edge on, as a line
as long as the text. An MTEXT on a tilted plane is projected the same way.

A centred or right justified TrueType TEXT starts where AutoCAD 2021 stores its first point, which counts the overhang
of its first and last letters: "jf" 10 high in arial.ttf centred at x = 100 starts at 96.59 and right justified at 92.53. A
TrueType TEXT of spaces alone takes part in the extents; one in an SHX font does not. Where a style is bold and its font
has no bold face, the letters are made bold and keep the spacing of the regular face, as in AutoCAD 2021; bold italic of
a family with neither a bold nor an italic face (Impact) keeps that spacing too, slanted by 20 degrees.

A TCVN font (`.VnTimeH`, `.VnArialH`, Hatien) holds its letters at the TCVN codes, so a Vietnamese word typed in it is
stored as other letters: "Mã" is M and the middle dot U+00B7. These fonts have no U+00B7 and keep the glyph of that code
at U+2219, the bullet operator. The canvas, PDF and image plots, SVG and the two text editors in place draw U+00B7 by
U+2219 where the font has that and no U+00B7; a metafile keeps the code and Windows draws it. A font that has U+00B7, as
Arial, is drawn as it is. A later face of a TrueType collection (MS PGothic, the third face of msgothic.ttc) is measured,
boxed and picked by its own glyphs.

An entity that is not visible, or lies on a layer that is off or frozen, is left out. A frozen layer hides all of a block
reference that stands on it; a layer that is off hides only what lies on it, as AutoCAD 2021 draws it. An INSERT on layer
HOST switched off still shows what its block holds on a layer C, nested references, attributes, the content of an external
reference and the block of a multileader among it, and hides what it holds on layer 0, which takes HOST; the frame of its
clip (XCLIP) goes, the clip holds. A dimension and a table are the same by their blocks: of a dimension on HOST switched off
whose arrowhead block holds a line on layer C, that line stays, while its lines, words and definition points (Defpoints) go.
What stays is picked, snapped to and plotted, an INSERT's insertion point too; a HOST that is not plotted plots nothing of
it. ByLayer and ByBlock colour, line weight and linetype are resolved here, a line weight left at the default being 0.25 mm, and dashes are the linetype's pattern
(adjacent on-segments and adjacent gaps merged so complex linetypes such as `GAS_LINE` keep their on/off polarity)
times LTSCALE, the entity's own scale, the enclosing block's scale, and in Model Space `1 / CANNOSCALEVALUE` when `MSLTSCALE` is 1
(without affecting Paper Space entities or layout viewports, which follow `PSLTSCALE` alone). The LTSCALE is that of the drawing
shown: the dashes of an external reference are scaled by the LTSCALE of the drawing that attaches it, not by the one the
referenced drawing was saved with (an xref saved with LTSCALE 100 in a drawing at 1 has its DASHED line drawn with 12.7 mm
dashes, as the drawing's own are). A line, polyline, arc, circle, ellipse or spline drawn in a complex linetype that carries a text has the text set along it, as texts of the display list, so that the canvas and every plot, PDF, SVG and metafile draw them: `GAS_LINE` in a metric drawing is a dash of 12.7, a gap of 5.08 that carries `GAS` (2.54 high, offset -2.54 along the line and -1.27 across it) and a gap of 6.35, so a line from (0, 0) to (100, 0) gets four `GAS` texts at x = 10.63, 34.76, 58.89 and 83.02 (the pattern is laid out as AutoCAD lays it out, below), and one up the Y axis has them turned with it; a text whose rotation is absolute (`A` in the LIN file) keeps its own angle, and one that is upright (`U`, as AutoCAD 2021's `GAS_LINE` and `HOT_WATER_SUPPLY` have it: group 74 of 10) is turned half round about the middle of its letters where its direction points to the left, so that a line that runs right to left reads from left to right (a text turned by 211 degrees on an arc is turned by 31; straight up and straight down are not turned). The texts are set along the pattern where its dashes fall (below): AutoCAD 2021's plot of the 0-to-100 line has its `GAS` at x = 10.62, 34.75, 58.88 and 83.01, a hundredth less than ours (a plot is 0.01 short at its start), and a `GAS_LINE` of 20, shorter than its pattern of 24.13, is drawn continuous with no text. The words follow the entity as its own: picking the line picks them, and they take its layer, colour and transparency. The shapes of a complex linetype (those of an SHX file, as TRACKS and BATTING have) are not drawn: only the dashes of those show. One entity that cannot be drawn never stops the others: it is passed over.

**Where the dashes start.** A line, an arc, a circle, an ellipse, a spline and a polyline in a dashed linetype have their pattern laid out as AutoCAD 2021 lays it out (read off PDF plots of accoreconsole, DWG To PDF, of DASHED, CENTER, HIDDEN, DASHDOT, DIVIDE, PHANTOM, BORDER and `GAS_LINE`, at LTSCALE 1 and 2): not from the start of the line, but so that its first dash and its last are alike. On the canvas and in every plot (PDF, PNG, SVG, EPS and the display list's own dashes), the lengths below being those of the pattern after LTSCALE and the scale of the entity:

- A line, an arc, an open ellipse, a spline (a closed one too, whose pattern is not squeezed to fit), a polyline with PLINEGEN on (all of it as one line, its arc segments too), and each segment of a polyline with PLINEGEN off (an arc segment and the closing segment of a closed one too): with P the length of the pattern, D its first dash and r what is left of the length of the stretch after the whole patterns (the length modulo P), the pattern starts (r - D) / 2 along the stretch (kept to 1/4096 of P, 0.005 on a DASHED line, so that lines of nearly one length share their layout), so that a dash at its start and one at its end are cut alike. Where r is more than D the pattern starts after the stretch has, and the gap that would be left at each end is drawn on: the first dash and the last are made longer. A DASHED line (a dash of 12.7 and a gap of 6.35, P = 19.05) from (0, 0) to (100, 0) is five patterns and 4.75, so its pattern starts 3.975 before the line and its dashes run 0 to 8.73, 15.08 to 27.78, 34.13 to 46.83, 53.18 to 65.88, 72.23 to 84.93 and 91.28 to 100 (AutoCAD's plot: 8.71, 15.06, 27.76 and the rest, 0.02 less); one 60 long has dashes 0 to 7.78, 14.13 to 26.83, 33.18 to 45.88 and 52.23 to 60; one 150 long is seven patterns and 16.65, so its pattern starts 1.975 after the line and the first dash runs 0 to 14.68 and the last 135.33 to 150 (1.975 of gap drawn on at each end, in the canvas, a plot's PDF and an SVG alike). A CENTER line (31.75, 6.35, 6.35, 6.35) 200 long starts its pattern 7.925 after the line and begins with a dash of 39.68. An arc is laid out along its length the same way (a DASHED arc of radius 30 from 100 to 220 degrees, 62.83 long, has dashes 0 to 9.19, 15.54 to 28.24, 34.59 to 47.29 and 53.64 to 62.83); a polyline of 70, 50 and 70 with PLINEGEN off has each segment so (the 70 as 0 to 12.78, 19.13 to 31.83, 38.18 to 50.88 and 57.23 to 70), and with it on is one line of 190.
- A line shorter than one pattern is drawn continuous, with no dashes and no linetype text: a DASHED line 19.0 long, or 15, has none, one 19.1 long has two dashes, and each segment of a polyline with PLINEGEN off that is shorter than 19.05 is whole (a closed square of 15 is drawn as a plain square).
- A circle, a closed ellipse and a closed polyline with PLINEGEN on go round as a ring: the pattern is stretched or squeezed to go round a whole number of times, the length over P rounded (a half goes up) and at least 2, and starts at the start of the curve (a circle at its angle 0, an ellipse at the end of its major axis, a polyline at its second vertex, the end of its first segment, whichever corner that is). A DASHED circle of radius 20 is 125.66 round, 6.6 patterns, and goes round 7 times: dashes of 11.97 and gaps of 5.98, from the point at angle 0; one of radius 10 (62.83, 3.3) goes round 3 times, one 19.05 round (1.0) twice, one of 2.49 patterns twice and of 2.51 three times; a circle shorter than a pattern (radius 3, 18.85 round) is drawn continuous; a DASHED rectangle 70 by 50 with PLINEGEN on is 240 round, 12.6 patterns, taken as 13 of 18.46, with its first dash starting 70 along it, at its second corner. The `GAS` texts of a pattern so squeezed go with it, in size too (the size is not measured).
- A pattern whose first dash is a dot (DOT, a dash of 0) has its dots shifted the same way, the first at r / 2 along the stretch and one each period after, and the first and the last of them are then moved onto the two ends, as AutoCAD 2021 plots it: on a line 50 long (P = 6.35, r = 5.55) the dots are at 0, 9.13, 15.48, 21.83, 28.18, 34.53, 40.88 and 50 (AutoCAD: 9.99, 19.09, 25.44 and on to 50.84 and 59.99 on the line from 10 to 60). A line or a segment shorter than one pattern of dots alone has a dot at each end, and a polyline with PLINEGEN on that is so short has one at every vertex. An arc is drawn with both its end dots, where AutoCAD 2021's plot leaves out the last, and an arc or a circle shorter than the pattern is not drawn as AutoCAD draws it (which puts a dot at each step of its own tessellation). A PDF or an image plot keeps the dots a pattern's length apart however small a dot is drawn. A pattern of an odd number of dashes and gaps (a dash of 10, a gap of 5 and a dash of 3) takes its first dash as the two ends joined, 13, where AutoCAD takes 10.
- Inside a viewport of a layout, AutoCAD lays the pattern out along each line and curve at the length the pattern has in the viewport (read off PDF plots of accoreconsole of an A3 layout with a viewport at 1:2 and one at 2:1, PSLTSCALE 0 and 1, MSLTSCALE 0 and 1, LTSCALE 1 and 10, of DASHED lines 30 to 195 long, circles and `GAS_LINE`). With PSLTSCALE 1 the pattern is as long on the sheet whatever the scale of the viewport, so on the model it is 1 / scale as long (the dash factor of the viewport: 0.5 at 2:1, 2 at 1:2); with PSLTSCALE 0 it is as long as in model space; MSLTSCALE has no say (a viewport at 2:1 with MSLTSCALE 1 and an annotation scale of 1:4 is drawn as with 0). The layout is the one above worked at that length: a DASHED line 100 long in a 2:1 viewport with PSLTSCALE 1 (P = 9.525, D = 6.35) is ten patterns and 4.75, so its pattern starts 0.8 before the line and its dashes run 0 to 5.54, 8.72 to 15.07, 18.24 to 24.59, and so on to 94.44 to 100; one 30 long has 0 to 3.87, 7.04 to 13.39, 16.57 to 22.92 and 26.09 to 30. In a 1:2 viewport (P = 38.1) a line 30 long is shorter than a pattern and is drawn continuous, and one 47.6 long has dashes 0 to 17.4 and 30.1 to 47.6. A circle of radius 15 (94.25 round) goes round 10 times at 2:1 (dashes of 6.28 and gaps of 3.14) and twice at 1:2 (31.42 and 15.71). At LTSCALE 10 and 2:1 (P = 95.25) a line 195 long has dashes 0 to 33.99, 65.74 to 129.24 and 160.99 to 195, and at PSLTSCALE 0 (P = 190.5) 0 to 65.74 and 129.24 to 195, where one of 150 is continuous. The `GAS` texts are set again at the places of the viewport's layout and as high as its pattern is long (a `GAS_LINE` 150 long at 2:1 has them 1.27 high at x = 7.04, 19.11, 31.17 and so on, 12.065 apart; at 1:2 5.08 high at 20.36 and 68.62, 48.26 apart), and each drawn right after the line it belongs to, so that what is drawn later, a wipeout among it, covers it, as on the canvas, in a PDF and in the vector pictures. A viewport keeps the words it was given, so a layout with six viewports over 10,000 `GAS_LINE` lines draws a frame in 2 ms where it took 76 ms. Where the factor is 1 (PSLTSCALE 1 at scale 1, or PSLTSCALE 0) the pattern is drawn as laid out and the texts where they were set. The canvas does it for each item at the time it draws, from what the item's style keeps of the stretch its pattern was laid out along (a line or arc alone, a closed curve, or a part of a polyline), so a viewport costs a length and some arithmetic for each dashed item and no second display list: 5 000 DASHED lines in a 2:1 viewport draw in 1.2 to 1.4 times the time they draw as model space. A line or curve that is a piece cut from a longer one by the Clipdepth planes goes on with the pattern of the whole, which starts at the start of the whole there, as below.

A drawing plotted to a file with a DASHED linetype changed by the plot style (a plot style table that gives the object a linetype of its own) is drawn with the plot style's pattern, from the start, as before.

### MTEXT

The words of an MTEXT are set in the fonts of the document (`document.Fonts`), measured letter by letter, by the rules
AutoCAD 2021 was found to follow on 155 MTEXTs of 536 lines:

- **Wrapping.** The words wrap at the defined width (group 41) at their spaces alone: never after a hyphen, a word too
  long stands whole past the width, and `\~` holds two words together. A width of 0 wraps nothing. The attachment (71)
  hangs the lines by a corner, a side or the middle of the box the width and the lines make; a defined height (46)
  taller than the lines moves no line.
- **Tracking.** `\T` spreads the letters. With an SHX font every advance is multiplied by the factor; with a TrueType
  font each letter, the last too, takes (factor - 1) of the font's average character width more, as in AutoCAD 2021. So does each half of a stack:
  `\S1/2;` gains it once, `\S1#2;`, whose halves stand side by side, twice.
- **Ink.** A line starts at the ink of its first letter, but ink left of the pen is not counted: italic.shx's f, whose
  tail runs left of where the pen stands, is 0.809524 of the height wide and stands out of the box, as in AutoCAD. An
  SHX letter's ink is measured as AutoCAD measures it: an arc of less than a half circle reaches the rectangle of its
  chord and of the line along it touching the arc, a longer one the square about its circle (isocp.shx's 3 is 0.441421
  of the height wide, its strokes 0.4), and where the pen is put down counts though it moves no further (monotxt.shx's
  1 is half the height wide).
- **Line spacing.** From one baseline to the next is 5/3 of the text height times the factor (44). Under `Exactly`
  (73 = 2) it is that whatever the runs. Under `AtLeast` (73 = 1) each line has a top, the height of its tallest run or
  of its stack, its first baseline that far below the top of the MTEXT; the next line's top lies the factor times
  (the top of this line + a third of its tallest run's height + a third of the text height) below this line's top. For
  lines of the text height alone that is the same 5/3; in an MTEXT 2.5 high, the line after one with a run 5 high has
  its top 5 + 5/3 + 2.5/3 = 7.5 below that line's top. An empty paragraph is a line of 5/3 of the height.
- **Stacks.** `\S1/2;` sets its parts one over the other with a bar, `\S1^2;` with none, and `\S1#2;` along a diagonal,
  each part as high as its ink; `\A0;`, `\A1;` and `\A2;` set the words beside a stack at its bottom, middle or top.
- **Paragraphs.** With a right indent and a first-line indent the lines after the first are broken as AutoCAD 2021
  breaks them: the words go in chunks of what a line at the left indent holds, each chunk set as a first line is, at the
  first-line indent, its rest at the left indent. No line starts left of the box (`\pxi-3,l2;` puts the first line at 0,
  not left of it), and a right indent below 0 is 0. An MTEXT of width 0 takes no indents. A right justified or centred
  line that the indents start past the right edge ends where it starts: 20 wide and 2 high, `\pxi6,l3,r3,qr;` ends its
  word at 18. A value after `x` is a number of text heights, one without is a distance, and after one code with an `x` the
  later codes of the MTEXT are in heights too, as AutoCAD 2021 reads them. In a `\p` code, `i`, `l` and `r` indent the first line, the left and the right; `ql`, `qc`, `qr`,
  `qj` and `qd` align left, centre, right, justified and distributed; `t` sets tab stops (left, centre, right, decimal;
  with none a stop every 4 heights; an MTEXT of width 0 takes none of them, as AutoCAD 2021); `b` and `a` give space before and after the paragraph, and `sm`, `se` and `sa` a
  line spacing of the paragraph's own (a multiple, exactly, at least), which the MTEXT's own factor (44) and style (73) do
  not scale. In letters 10 high a line's box is 4/3 of its tallest letters and its cell 5/4 of its box: `\pxsm2;` sets the cell
  at twice that (the lines of "A", "B" and "C" 33.33 apart, 43.33 and 57.30 where the middle one is 20 high); `\pxsa2;` makes
  the box at least 2 x 4/3 x 10 high and puts the first baseline 23.33 down (`\pxsa3;` 36.67) with the leading a quarter of the
  box; the last line of a multiple under 0.8 ends at its cell (25.39 high for three lines at 0.5), and the last of exactly at
  the box and a third of the height for each of its factor, or its cell where that is less.
- **Columns.** Static and dynamic columns take the lines that fit their height, each column its width and the gutter
  on from the last; `\N` starts the next column. Dynamic columns of their own heights (manual) take the lines that fit each, and
  what is left goes in one column more with no height, as AutoCAD sets it (two columns 50 and 90 high and 14 lines of letters 10
  high make three columns, the last of six lines); they are as many as the lines fill. Each column is hung at the attachment by
  its own lines, so at the middle or the bottom the shorter columns stand on the location's line, not under the tallest.
- **Mask and frame.** The background mask reaches the scale factor (45) less 1 of a text height beyond the box, and
  the frame (R2018) stands where a mask of its scale would, 1.5 for a frame with no mask. The box is as high as the defined
  height or the lines, whichever is more (a mask 5 beyond a box 60 high over lines 27.93 high is 70 high; with a defined height
  of 15 it is 37.93 high), and as wide as the width given or the widest line. In columns the mask is a box for each column,
  as high as the column is set or its lines are, hung at the attachment by its own height; the frame is still one box (AutoCAD
  draws a stepped outline round the columns, not built).

"II II II" 20 wide in letters 10 high, whose I is inked 1 in and moves the pen 4, is set as "II II" and, 16.67 below it,
"II": an item whose box is 20 wide and 26.67 high. The box of an MTEXT's item is that of its parts, so picking, window
selection and the highlight follow the lines as they are drawn. Not as AutoCAD: a flow direction (72) of top to bottom,
right to left or bottom to top is set left to right as 1 (AutoCAD, in a font that is not vertical, sets all three alike: each paragraph
a column, the columns side by side on one baseline row, their ink 2/3 of the height apart, the runs of a column stepping down by
their ink heights, and a line breaking where the words, each counted as one height, reach the width; not built), the wrap at a
width a line reaches exactly is kept where AutoCAD breaks it, and `\M+` codes are shown as written.

The MTEXT editor (TEXTEDIT, MTEXT) sets the words being typed by this same layout, as AutoCAD's in-place editor shows
them as they will look:
[`CadMTextEditorLayout`](xref:OpenCAD2D.CadMTextEditorLayout) lays out the editor's words with the
MTEXT's width, attachment, spacing, columns, mask and frame, and gives the parts the canvas would draw and where each
place of the editor stands. The editor's frame draws those parts at the canvas's zoom, so a line breaks, a baseline lies
and a stack stands in the editor where it will be drawn. In "II II II" 20 wide the caret after the last letter is on the
second line, 7 along it, and the space the first line breaks at stays at that line's end, at 20. A word typed past the
width takes the caret down with it; Home, End and the arrows up and down follow the lines as they wrap; an Enter at the
end makes an empty line for the caret, which the drawn MTEXT does not have. Typing in an MTEXT of 2 000 letters lays it
out again in about 0.5 ms a key and draws it in about 1 ms. A width code in times is times the style's width, as AutoCAD
2021 draws it: `{\W1.2x;ABC}` in a style 0.8 wide is 0.96 wide in the editor as in the drawing, and written back as
`\W0.9600;`. A tracking code, `\T0.75;` to `\T4;`, is as AutoCAD 2021 sets it: in an SHX font each letter moves the
pen by its advance times the tracking, and in a TrueType font by its advance and the rest of the tracking times the font's
average width ("BBBB" of Arial 9 high is 31.95 wide, 26.40 at `\T0.75;` and 43.05 at `\T1.5;`). Where a line breaks between two letters with no space, as between two ideographs, End puts the caret at
the end of that line, though its place is the first of the next line, and Home, Up and Down go on from the line it is
drawn on; a click past the end of such a line does the same.

The MTEXT command's Columns option opens the editor with those columns: Static with its defaults, in an MTEXT 2.5 high,
gives two columns 93.75 wide with a gutter of 12.5 and 25 high, which the ruler and the Columns menu then change, and
the MTEXT is written with the columns the editor ends with, No Columns too.

`CadMTextEditor.SetNumbering` sets the selected paragraphs as a list, as AutoCAD 2021's Bullets and Numbering writes
one (checked against its TextEditor): each paragraph hangs 3 heights in with a tab stop there and opens with its label
and a tab, "Plate" and "Beam" numbered `\pxi-3,l3,t3;1.\tPlate\P2.\tBeam`, lettered `a.\t` or `A.\t`, bulleted
`{\fSymbol|b0|i0|c2|p18;·\t}`; a label already there is replaced, and Off takes the labels, the indent and the stop
away. The Text Editor tab's Bullets and Numbering menu offers it as AutoCAD 2021's does: Off, Numbered, Lettered
(Lowercase, Uppercase) and Bulleted, the one every selected paragraph has ticked (`CadMTextEditor.NumberingOf` reads a
paragraph's), none where they differ, then Start and Continue (`CadMTextEditor.RenumberList`: Start numbers the list the first paragraph selected is in again from 1 or a, Continue numbers it on from the paragraph before, one undo step each, grey where the paragraph is in no numbered or lettered list), and Allow Auto Bullets and Numbering and Allow Bullets and
Lists, grey with their reasons as the editor does not turn "1." typed into a list, the last ticked as lists are always allowed. The editor's right-click
menu has the same items under Bullets and Lists, with no list ticked, as AutoCAD's.

The layout an MTEXT is drawn with is kept by the document from one drawing to the next, REGEN too, and taken again only
where the words, the sizes, the spacing, the columns, the style's width and slant and the faces of the fonts are the same
to the bit, so a drawing drawn again shows the same picture, faster: 10 000 MTEXTs drawn again after a REGEN in 128 ms
under .NET Framework 4.8, where a new document lays them all out in 233 ms (196 ms before the layouts were kept).

The ruler on the editor's frame works as AutoCAD 2021's. The box at its left end gives the kind of the next tab stop,
Left, Centre, Right or Decimal, each click the next; a click on the ruler adds a stop of that kind at the nearest minor
tick to the selected paragraphs, or the caret's. A stop dragged along the ruler moves, snapping to the minor ticks; one
dragged more than 12 pixels off it is removed. The upper triangle drags the first line's indent, the lower one the
later lines', and the arrows at the right end the width. With columns the ruler spans every column, the gutters shaded:
the arrows at the end of the first column drag the width of every column, the edge of the first gutter the gutter, the
arrows at the end of static columns the total, and the grips under the frame the height (one grip, or one under each
dynamic column of its own height). Each release is one step of the editor's undo, and Esc during a drag puts it back.
A right-click on the ruler gives Set Mtext Width and Set Mtext Height. Ticks stand every 1, 2 or 5 × 10ⁿ units, the
smallest at least 30 pixels apart, with four minor ticks between: at 6 pixels to a unit, a major tick every 5.

The Paragraph dialog (the launcher of the Paragraph panel, Line Spacing › More…, the editor's right-click) sets the tab
stops, the first-line, hanging and right indents, and, each ticked to be the paragraph's own, the alignment, the
paragraph spacing and the line spacing. Everything is written as AutoCAD 2021's own text editor writes it, checked
against it: in an MTEXT 2.5 high a left stop at 10, a centre one at 20, a right one at 30 and a decimal one at 40 write
`\pxt4,c8,r12,d16;`, a decimal one on a comma `D,16`; a first line at 2 and the later lines at 10 write `\pxi-3.2,l4;`;
2 before and 3 after `\pxb0.8,a1.2;`; 1.5x `\pxsm1.5;`. Only what differs from the paragraph before is written, and the
paragraph after those changed is put back as AutoCAD puts it back: a stop set on the first of "A" and "B" writes
`\pxt4;A\P\ptz;B`. Exactly and at least are distances as AutoCAD's paragraph spacing reads them, 2.5 spacing an MTEXT
2.5 high as 1x does; it takes a multiple from 0.25x to 4x, those distances from 0.25 to 4 times
the text height, and a space before or after of nought or from 0.25 to 4. Line Spacing on the ribbon sets the paragraphs' own multiple, as
AutoCAD's does, and Clear Paragraph Spacing takes it off. The Columns menu (No Columns, Dynamic Columns › Auto or Manual
Height, Static Columns › 2 to 6, Insert Column Break, Alt+Enter, and Column Settings) and the Column Settings dialog set
the columns; the box and the columns are written with the words when the editor closes, one undo step of the drawing.
A column break typed is written `\N`, and one already there is kept as one.

Mask on the Style panel and Background mask… under the colour show the Background Mask dialog, as AutoCAD 2021's: Use
background mask, the border offset factor (from 1.0 to 5.0, 1.5 to start with, a multiple of the text height the mask
reaches past the words) and the Fill Color, Use drawing background color or a colour picked in Select Color. The factor
and the colour are greyed while the mask is off, the colour while the drawing's background is used; a factor outside 1.0 to
5.0 is refused and its box marked. OK shows the mask in the editor at once and writes it with the words when the editor
closes (group 90 flags 1 and 2, 45 the factor, 63 and 421 the colour), one undo step of the drawing; a mask left off takes
the flags out and keeps the rest of the record. A drawing opened from a DXF of AutoCAD 2000 changes and takes off the mask
a text has and gives one to a text without, as AutoCAD 2021; a drawing older than AutoCAD 2000 has none. The mask is public as
[`CadMTextMask`](xref:OpenCAD2D.CadMTextMask).

The Symbol menu of the Insert panel has AutoCAD 2021's twenty-one items in its order: Degrees `%%d`, Plus/Minus `%%p`,
Diameter `%%c`, Almost Equal `\U+2248`, Angle `\U+2220`, Boundary Line `\U+E100`, Centerline `\U+2104`, Delta `\U+0394`,
Electrical Phase `\U+0278`, Flow Line `\U+E101`, Identity `\U+2261`, Initial Length `\U+E200`, Monument Line `\U+E102`,
Not Equal `\U+2260`, Ohm `\U+2126`, Omega `\U+03A9`, Plate/Property Line `\U+214A`, Subscript 2 `\U+2082`, Squared
`\U+00B2`, Cubed `\U+00B3` and Non-breaking Space (a hard space, typed as Ctrl+Shift+Space too). A symbol is one place of
the words, shown as its letter and written as its code, so "A" and "B" with Ohm between write `A\U+2126B`. The four
symbols of AutoCAD's own fonts (Boundary Line, Flow Line, Monument Line, Initial Length, in the private-use area) are
written as AutoCAD writes them and drawn as the font has them; the presenter's fonts have none of them. Other… opens a
character map of the font of the letters at the caret (the style's, an SHX style taking Arial): the characters the font
has a glyph for, listed by character set (Basic Latin is 95 characters in Arial), Select, or a double click, adds the one
picked to Characters to copy, and Copy puts those on the clipboard, to be pasted into the words with Ctrl+V, as the
Windows character map AutoCAD 2021 hands over to does. The map is public as
`CharacterMapViewModel` of the window project.

Match on the Formatting panel is AutoCAD 2021's Match Text Formatting: it takes up the look of the letters selected, or of
the letters typed next where none are, and the next letters selected (by the mouse, or a double click on a word) are given
all of it, the font, bold, italic, the lines, the colour, the height, the slant, the tracking and the width, as one step of
the editor's undo; with the brush up the pointer is a pen, and Esc puts it down before it asks about the changes
([`CadMTextEditor.BeginMatch`](xref:OpenCAD2D.CadMTextEditor.BeginMatch*),
[`ApplyMatch`](xref:OpenCAD2D.CadMTextEditor.ApplyMatch*)). The paragraph's own codes (alignment, indents,
spacing) are not matched. AutoCAPS on the Tools panel turns the letters typed, pasted or imported into capitals while it
is on, `abc` with "def" typed after it becoming `abcDEF`, and leaves the words already there to Change Case. Import Text
asks for a `.txt` or `.rtf` file (32 KB at most, as AutoCAD 2021 asks: a larger file is refused with "Import Text: The
file is over 32 KB" in the command line's history) and puts its words in at the caret, over the selection, as one step of
the editor's undo ([`CadMTextImport`](xref:OpenCAD2D.CadMTextImport)). A text file is read by its byte
order mark, else as UTF-8 where it is valid UTF-8, else in the system's ANSI code page (1252 on a Western system, 1258 on a
Vietnamese one, as AutoCAD reads it), each line a paragraph, in the look of the letters typed there. An RTF (told by its start, whatever its name) keeps the font where it is not the document's default, bold, italic,
underline, strikethrough, the colour (as a true colour) and the size (the MTEXT's height times its ratio to the size of
the first letters, 24 half-points and 48 making 2.5 and 5), the paragraphs of `\par` and `\line`, tabs, the quotes,
dashes and bullet, and the letters of `\uN` and of `\'hh`, the second read in the code page of the font they are written in (its
`\fcharsetN`, so Cyrillic, Greek, Vietnamese and Central European letters come out right) or the document's `\ansicpgN`. It drops the paragraph formatting (alignment, indents, tab stops,
spacing, lists), tables, pictures and objects, headers, footers and footnotes, hyperlinks (their words stay) and every
other character effect (small capitals, superscripts, highlight, spacing).

Find & Replace on the Tools panel, and Ctrl+H in the words, opens the editor's own Find and Replace dialog, which stays
open beside the words (the match is shown selected in them) and closes with the editor: Find what, Replace with, the
options Match case, Whole words only, Use wildcards (`*`, `?`, `#`, `@`, `[AB]` and the back quote of FIND), Match diacritics
and Match half/full width forms, and Find Next, Replace and Replace All. Find Next selects the next match after the
selection and goes round to the start; Replace puts the replacement in place of the match selected, in the look of its
first letter, and selects the next, or, where the selection is no match, only selects one; Replace All is one step of the
editor's undo and does not search what it put in, so "a" replaced by "aa" in "aaa" gives six. With no option set a
search ignores capitals, finds "cafe" in "café" and "ABC" in "ＡＢＣ", and finds "bolt" inside "bolted"; a symbol or a stack
counts as one place that no words match ([`CadMTextFindOptions`](xref:OpenCAD2D.CadMTextFindOptions)).

Spell Check on the Text Editor tab underlines in red, wavy, each word not in the dictionary as the words are typed,
checked as Check Spelling checks them (a word of one letter, in capitals or with a digit is passed over); a right-click
on one gives the words nearest it (a swap of two letters first, then letters missing, then letters added, then the more
common word: "wrold" gives world, "Helo" Hello, "recieve" receive), Add Word and Ignore All, before the editor's own
menu, a suggestion put in place of the word as one step of the editor's undo. The toggle on the panel turns the underline
off. Edit Dictionaries shows the main dictionary (the built-in English one) and the custom dictionary file, with Add and
Delete for its words, each written to the file at once; Add Word and Check Spelling's Add to Dictionary write to the same
file, `sample.cus` in the settings folder (`%AppData%\OpenCAD2D`), a text file of words one to a line, as
AutoCAD's `sample.cus`; a line that starts with # is a comment, and Delete leaves the other lines as they are. The
built-in dictionary is the SCOWL word lists of Kevin Atkinson in American and British spelling, 92 465 words in a
file of 270 KB inside the library (its notice is in `THIRD-PARTY-NOTICES.md`), with the drafting terms the library had
before, and the endings -s, -es, -ed, -ing, -ly, -er, -est and 's tried; it is read when the first word is checked, in
about 25 ms (.NET Framework 4.8), and the words nearest one take 6 to 30 ms to find (a text of 7 600 places is checked in 2.4 ms). The check is public as
[`CadSpellDictionary`](xref:OpenCAD2D.CadSpellDictionary), and SPELL, which has the same dictionary,
starts with the same custom file where the window sets one (`CadCommandSession.SpellDictionaryPath`).

Esc ends an edit in place as AutoCAD 2021 ends it. In the edit box of a single-line text it drops what was typed: a
TEXT that read "ROOM 1" and was typed over as "ROOM 2" still reads "ROOM 1", and nothing is added to the undo list. In
the MTEXT editor with nothing changed it closes the editor; with changes it asks Multiline Text - Unsaved Changes, "Do
you want to save your text changes?": Yes (Enter) writes them and closes, No drops them and closes, and Cancel (Esc)
goes back to the editor. A Yes or No given with Always perform my current choice ticked is kept in the settings file
(`MTextUnsavedChanges`, `"hiddenMessages"` in the JSON), as AutoCAD keeps it in its Hidden Message Settings, and Esc then
does it with no question; Cancel is never kept. Options › System › Hidden Messages Settings with the box of Multiline Text › Unsaved Changes ticked again, or Options › Profiles › Reset,
shows the question again. A host that sets no `AskKeepMTextChanges` keeps the changes, as Close Text Editor does.
Leaving the editor open is not a way to lose its words: switching to another drawing or to a layout tab, Ctrl+S, closing the
drawing and closing the app all close the MTEXT editor keeping what was typed, as a click outside it does, with no question
(Multiline Text - Unsaved Changes is for Esc only). The drawing then counts as changed: Ctrl+S writes the words into the file,
and closing the drawing or the app asks "Save changes?" as it does for any change.

An input method (Japanese, Chinese, Vietnamese) composes in the MTEXT editor and in a table cell: the letters being
composed stand at the caret in the text's own font, height and colour, the words after them moved along, and are
underlined, 2 pixels under the clause being converted, 1 pixel under converted letters, dashed under those not converted
yet. They are no part of the text, its undo or its spelling check until finished. Esc drops them and leaves the editor
open; Enter or Tab finishes them and stays in the cell; a click elsewhere finishes them first. In a cell they may widen
past it until finished. Where the text's SHX font has no shapes for the letters composed, they are shown in Arial until
finished; the text keeps its own font, which then draws them as `?` as before. An input method of Windows' Text Services
Framework (the Japanese, Chinese and Telex keyboards Windows installs) tells no clause, so its letters are all dashed and
the caret stands after them. The candidate list is Windows' own, put 4 pixels below the line at the first letter composed. A
Vietnamese keyboard that sends finished letters and backspaces works as before. Over the canvas no input method
composes, so commands are typed as letters.

### Solids and surfaces

A 3DSOLID, a BODY and a surface are drawn as AutoCAD 2021 draws them in 2D Wireframe: every edge of their faces and `ISOLINES`
lines on each curved face, from the top view, in model space, in blocks, in layouts through viewports and in every plot and
picture. Colour, layer, linetype, lineweight and transparency are the entity's. `ISOLINES` is a whole number from 0 to 2047,
8 where a drawing gives none (a new one, and any DXF: AutoCAD 2021 writes no `ISOLINES` in a DXF and reads one at 8), and
`REGEN` draws the drawing by it again. The `ISOLINES` of a DWG is read and saved: 12 set in AutoCAD opens as 12. `DISPSILH` is
kept, but silhouettes are not drawn: a sphere or a cylinder shows its isolines and edges alone.

A solid in a reference that is turned out of the plane, and one seen through a viewport with a 3D view, in a block too, are
drawn as they are seen from there. A dashed linetype is laid out along each wire as along a line or a circle of its own.

A wire is picked, windowed, crossed and highlighted as a line is; the face between the wires is not: a click or a crossing
window wholly inside a face takes nothing. END, MID, CEN, QUA, INT, NEA, PER and TAN take the edges, not
the isolines; two things that are no edge give a point, as in AutoCAD: the apex of a cone gives END and NEA, whatever
`ISOLINES` is, and an isoline of a sphere or a torus gives its centre to CEN, so none does at `ISOLINES` 0. The
extents (ZOOM Extents, `EXTMIN` and `EXTMAX`, plot Extents) take in the box of a solid even where no line of it reaches, as of a
sphere with `ISOLINES` 0.

A face of a kind the reader does not know is left out: the file is opened, the entity kept as it is, and the drawing says at
opening `1 solid or surface of this drawing cannot be drawn whole (... 1). The drawing keeps it as it is.`

The wires of a solid are read once and kept with it while its data and `ISOLINES` do not change, so a zoom or a pan reads
nothing and a move or a uniform scale carries them along. A drawing opened has them read on every processor: 5 000 boxes with
a hole open in 1.0 s, where one processor took 2.2 s.

### Viewports

A layout shows model space through its viewports. A `DisplayViewport2` has the frame in paper units (`CenterX`, `CenterY`,
`Width`, `Height`), the point of model space at the middle of the frame (`ViewCenterX`, `ViewCenterY`), `Scale`, the paper
length of one unit of model space (a viewport at 1:20 has 0.05), the `Twist` in radians, counter-clockwise as AutoCAD
turns the view, the layers frozen in that viewport only, and the model-space display list it draws, clipped to the frame.
A block reference or an external reference on a layer frozen in the viewport is not drawn there, nor is anything it holds, on
whatever layers (an INSERT on `BLK` whose block holds a line on `GEOM` shows nothing in a viewport that freezes `BLK`, and
still shows the line in the others), on the screen, in a plot and in a PDF; a reference inside a block counts the same, by its
own layer. Each item knows the layers of the references it stands in, so the writers and the canvas leave it out together.
`ModelToPaper` is the matrix from one to the other. The viewport's own view centre, which AutoCAD keeps about the view's
target and turned by the twist, is taken back to the point of model space it stands for.
Because a viewport draws model space, an edit in model space drops the display lists of every layout too. When a viewport is zoomed in on screen or rendered offscreen (`CadRender.Draw`, `WritePng`, `WriteSvg`), `DrawViewport` narrows its model-space query to the canvas's clip bounds (preserving TrueType text reach across the edge) so off-screen geometry inside the viewport is skipped (a 20x zoomed viewport corner over 200 000 model lines renders in 1.0 ms instead of 174 ms). For `WriteSvg` on a layout, model paths hidden outside a viewport clip are therefore omitted while the visible picture remains identical.

A viewport clipped by an entity (VPCLIP) has its `Clip`, a [`DisplayClip2`](xref:OpenCAD2D.DisplayClip2): the
boundary as a closed ring of paper units, a circle as two vertices with the bulge 1 and the arcs of a polyline kept as
arcs, an ellipse or a spline sampled finely, `Flatten(tolerance)` cutting the arcs to a chord that lies no farther than the
tolerance and `Contains` and `DistanceToEdge` answering for a point. A REGION boundary with a hole, or of several faces, adds its other
rings (`Others`, `FlattenAll(tolerance)` giving every ring): a point is inside where it is inside an odd number of them, so that a
ring inside the first is a hole, as AutoCAD 2021 plotted one with nothing of model space in it. The canvas draws model space through that outline in
place of the frame (arcs kept to a tenth of a pixel), draws no frame of its own, since the boundary entity is the border and
is drawn as itself, and a pick or crossing box finds the viewport only along its border or clip outline (never inside the empty interior or outside a clipped corner), matching AutoCAD 2021. [`CadViewportClips.OutlineOf(viewport)`](xref:OpenCAD2D.CadViewportClips)
makes the outline from the viewport. A viewport that is not clipped is drawn as it was, its frame a rectangle. Likewise, crossing selection tests exact arc-box intersections for [`DisplayArc2`](xref:OpenCAD2D.DisplayArc2) and the rotated frame or individual `Parts` for [`DisplayText2`](xref:OpenCAD2D.DisplayText2).

A block reference or external reference clipped by XCLIP is drawn inside its boundary alone. Each item it keeps has a
`BlockClip`, a [`DisplayClipRegion`](xref:OpenCAD2D.DisplayClipRegion): the boundary as a ring in drawing
units (`Ring`, `Outline`), within the region of the clipped block the reference stands in (`Parent`), with the box of
what is shown (`Bounds`) and `Contains`, `Reaches` (inside, or within a distance, as a pick asks) and `Meets` (a box, as a
crossing asks) answering for a point or a box. Items whose bounds do not meet their final `BlockClip` (including PDF underlays clipped by `PDFCLIP` or internal PDF clips) are dropped at
`DisplayList2.Add` rather than stored, keeping clipped extents tight, and clipped items of the same style, layer and chain flags share one look per clip
region rather than owning one each. During a build, `DisplayBuilder` also caches each block's and entity's conservative
local 2D box (cleared with the per-build caches) so nested blocks, MINSERT cells and entities whose transformed world box
does not meet the active clip are skipped before drawing: on a 7.9 MB drawing of ten clipped XREF sheets, kept items drop
from 2 451 117 to 270 241, first `GetDisplay` drops from 5 661 ms / 4 130 MB allocated (+1 120 MB heap) to 3 302 ms /
856 MB (+186 MB heap), `REGEN` `GetDisplay` drops from 3 638 ms to 787 ms, and `GetPickIndex` drops from 150 ms to 20 ms.
Rendered pixels are identical for rectangular clips; concave or inverted clips can differ along the clip edge, one pixel
wide, because items the clip hides entirely no longer leak antialiasing across the edge (measured: 9 pixels on an inverted
four-sided clip at 400 x 300). Because wholly clipped-away items are not
kept, picks within a pickbox of a cut edge and object snaps whose aperture overlaps the clip box no longer reach hidden
geometry outside the boundary (on that drawing, snapping near clipped XREF item `16164F` no longer returns the hidden
endpoint `(26887409.79, -4422652.42)` outside its clip box starting at `x = 26887517.52`, returning the visible endpoint
`(26887944.61, -4422456.76)` instead). The box of the display list is the box of what is shown, and the canvas, a
plot and the images written clip every item to its region, an item too small to see (under half a pixel, drawn as one dot) as
the others: its dot is left out where its middle is outside the region, and an item whose region's box lies off the view is not
visited. A highlight (a hover or a selection laid over the scene) follows the same rule: it visits only the items whose part inside the clip is in the view, and draws one under half a pixel as one pixel of the highlight's colour (a wipeout or a text that small draws nothing). The canvas, the highlight, faded overlays and their threads put a block's clip on once for each run of consecutive items that share it, drawing the same pixels as a clip put on item by item. The boundary is read from the block's own coordinates, the origin of the block included, as AutoCAD 2021 keeps it: a
block of origin (1000, 500) inserted at (5000, 2000) and clipped to the world (5020, 2020) to (5080, 2080) has the region
(5020, 2020) to (5080, 2080), whatever the origin. The frame of the boundary is a closed chain of its own
(`IsClipFrame`, left out of a plot where XCLIPFRAME is 2, `IsNotPlotted`) that no clip touches; where XCLIPFRAME is 0, the
frame is left out of `Items` (not drawn and not plotted) but kept aside for [`PickIndex`](xref:OpenCAD2D.PickIndex) so a
pick, window, crossing, polygon or fence still selects the clipped reference by its boundary even when the clip hides all of
its content, matching AutoCAD 2021. A [`PickIndex`](xref:OpenCAD2D.PickIndex)
finds a clipped item only where its region does, a window takes the reference by the box of what is shown, and a crossing and
the aperture of a snap meet only the part inside. Object snaps leave the boundary frame out (regardless of `XCLIPFRAME`) and
require a segment, arc, ray or point's visible part inside the clip to meet the aperture, then yield the entity's true
geometric snap points (never a point on the clip edge); `Insertion` (`INS`) still comes from a hidden line when the
aperture also meets the clip, and from the frame when `XCLIPFRAME` is 1 or 2, as AutoCAD 2021 does. Each cell of a MINSERT is clipped by its own place, and a clip that is
switched off draws the block whole. A clip made in a system tilted out of the plan has the region where its prism cuts the plane
of the block, and the frame where its boundary stands in the plan, each entity of the block in the region of the height it lies
flat at (a grid at height 50 shows from y 44.23 to 101.96 under the boundary that shows a grid at height 0 from y 73.09 to
130.83). A line, a circle, an arc, an ellipse, a spline or a polyline that does not lie flat is cut by the prism itself, where its
path leaves the boundary seen along the clip's normal, and stands in no region (a line from (50, -100, 0) to (50, 100, 60) under a
boundary tilted 30 degrees about X, y from -40 to 40, shows from y -54.13 to 24.61, AutoCAD 2021's PNGOUT of it giving -54.2 to 24.5, where the
region of the plane at 0 would give -46.19 to 46.19); any other entity that does not lie flat is shown in the region of the block's
own plane, since the display keeps no height to cut it by. The front and back planes of Clipdepth leave out the entities of
the block that lie wholly outside them, in height, and cut a line, a circle, an arc, an ellipse, a spline and a polyline (a
lightweight one, a 2D one and a 3D one, arc segments included) that crosses one, as AutoCAD draws it: a circle standing on its
edge (radius 30, about (50, 20, 0), in the plane of X and Z) with front 10 and back -10 is the two arcs at its ends, x 20 to
21.72 and 78.28 to 80, and an ellipse of semi-axes 30 and 15 standing so, the two arcs x 20 to 27.64 and 72.36 to 80. A line or a
curve of a dashed linetype that is cut goes on with the pattern of the whole, as AutoCAD draws it (a polyline with PLINEGEN on
or off alike): the pieces of a dashed zigzag start their dashes where those of the whole zigzag stood, and none restarts at the
cut (`DisplayStyle.DashPhase`, which the canvas gives its dashes): AutoCAD 2021's PNGOUT of a dashed circle and of a dashed
closed polyline tilted 45 degrees about X, cut by the planes, has every pixel of every piece on a dash of the whole (156 of 156
and 512 of 512), and the pattern of a closed curve begins at its start, so that the piece that holds the start is two, one each
side of it, the pattern beginning again there (a circle standing on its edge, radius 30, with front 10 and back -10 is three
arcs: from the start at x 20 to 21.72 with no phase, the one at x 78.28 to 80 starting 58.28 along and the one that ends at
the start 118.28 along). The lines and curves of a dimension's picture are cut so. An INSERT in the block is cut by the same planes through its own
placing, its scale, turn and tilt (each cell of an array through its own shift, which for a plane tilted out of the plan has a
height: the rows of a MINSERT of a plane tilted 45 degrees about X, 40 apart, stand 28.28 apart in the plan and 28.28 higher
each, as AutoCAD 2021 draws them), and an external reference with its base point at the insertion point. A text, an MTEXT, a
hatch, a solid or a 3D face (a dimension's words, arrowheads and a table's text among them) that a plane crosses is cut where
the planes meet its own plane, glyph by glyph as AutoCAD 2021 cuts it (PNGOUT in plan of a text, an MTEXT, a hatch and a solid in a
plane tilted 45 degrees about X, with front 20 and back 5: what is left is the strip of the plan where the plane's height lies
between them, here y from 5 to 20, and in a block nested in another one placed at y 10, y 15 to 30): the height along the plane is a
straight function of the plan, so the part kept is a strip held by the entity's box grown, drawn in a region of its own inside
the clip's (a flat entity under a clip made in a tilted system is cut the same way, by where the tilted planes meet its plan). A
plane standing upright is seen edge-on in the plan, where its height does not change along the plan, and is drawn whole; so is
any other entity that crosses a plane and has no plane of its own (an image, an OLE frame). The display draws a text or a
hatch of a tilted plane upright in the plan as it does anywhere, not squeezed as AutoCAD's plan is, so that the strip of the plan
is AutoCAD's and the glyphs in it are the display's. A text whose font the drawing does not find has no extents: it is judged by its
position and the reach of its words, and cut by the same strip.

An external reference's clip boundary is in its drawing's own coordinates and goes with the drawing's content when its base point
($INSBASE) changes: the boundary of 20 to 80 of a drawing whose base point was 0 and is 70 now stands from -50 to 10, as AutoCAD 2021
draws it (PNGOUT).

### Keeping the lists

A display list and its index are kept until an edit touches the space, when its own are dropped and made again the next time
they are asked for; `Changed` says which spaces and which handles. `Regen()` drops every list, as REGEN does. A change
to the layer table, a layer switched off or given a colour, makes the builder read the table again. A layer the drawing gets with no layer command, as the Defpoints of a first dimension or the layers of objects pasted, is read by the builder before it draws what stands on it, so that a red layer pasted is red at once and a frozen one is not shown. GROUP, UNGROUP, GROUPEDIT, the Group Manager and data link edits change a table (`TablesChanged` is true) but drop no list and no index (`Spaces` is empty), and leave the builder as it is: nothing drawn reads a group or a data link. DRAWORDER and TEXTTOFRONT change a table (`TablesChanged` is true) but keep the builder and the handle index, and touch only their own space (`Spaces` holds it; for model space, model space and every layout, as a viewport draws it): its list is kept and put in its new order by one walk of its runs, no entity drawn again. A block made under a name no block had changes a table and drops no list (`Spaces` is empty), unless an INSERT, a DIMENSION or a table already names the block, which then draws it and touches every space; the handle index is dropped, as for any change of a table. DIMSTYLE Modify (a dimension style written, also through `-DIMSTYLE` Save of a style the drawing has, and so from a LISP, MCP or Python command) changes a table (`TablesChanged` is true) but keeps the builder and the handle index, and touches only the spaces of what reads the style: the dimensions drawn in it or in one of its child styles (`ISO-25$0`), the leaders and tolerances that name it, and the INSERTs and dimensions that draw a block that holds such a dimension, through the blocks that hold an INSERT of that block or a dimension whose picture holds one, however deep, and in the Block Editor's block too. `Spaces` holds those spaces and `Handles` those entities; those entities are drawn again and every other keeps its items, so that a style no entity reads drops no list (`Spaces` is empty). An `entmod` of a dimension style's record, and a rename of a style (RENAME, the Dimension Style Manager's Rename, the ActiveX `Name`), do the same for the leaders and tolerances that name the style or a child style of it, and the INSERTs that draw a block that holds one (the Block Editor's block too): no dimension is drawn again, since AutoCAD leaves the picture of a dimension as it was after an `entmod`, a REGEN and a DIMREGEN. A dimension style added (DIMSTYLE New, `-DIMSTYLE` Save of a new name, an `entmake` of a DIMSTYLE, the ActiveX `DimStyles.Add`, the MCP tool add_dim_style, a Remote commit that adds one) or deleted (the Manager's Delete, PURGE and -PURGE of an unused style) draws again only a leader or a tolerance that names it (a leader of a style the drawing had none of is drawn from the new one), so that a style nothing names drops no list (a new style that makes an arrowhead block, Dimblk Dot, which an INSERT of the drawing already names draws every space again, as a Modify does; a purge of a style leaves the entities of its child styles `ISO-25$0` alone); making a style current changes no list either. Where a table names a block that holds such a dimension, an item belongs to no file, or the style written makes an arrowhead block that an INSERT already names, every space is drawn again, as before. REFEDIT and REFCLOSE (ARRAYEDIT Source and ARRAYCLOSE too) of a block of this drawing change a table (`TablesChanged` is true) but keep the builder and the handle index, and touch only the spaces that hold an INSERT, a DIMENSION, a table, a leader or a multileader that draws the block (a leader draws the blocks of its arrowheads and content), directly or through the blocks that place it, and the space of the copies of the working set (`Spaces` holds them, and every layout where model space is among them): only those entities, the copies made or erased and the entities of the layouts' viewports are drawn again, not the other objects of the space; the external reference's edit still draws every space again. REFSET changes a table (`TablesChanged` is true) but drops no list (`Spaces` is empty), as nothing drawn reads the working set's pairs, for the edit of an external reference too. The draw order of a hatch sent to the back (HATCHTOBACK) or set in the hatch editor still drops every list.

## Where the point style reaches

A POINT follows PDMODE and PDSIZE wherever it stands, except on the layer Defpoints: a point whose own layer is named
Defpoints (any case, a referenced drawing's `GRID|Defpoints` too, not the `GRID$0$Defpoints` a bound reference leaves)
is always the dot of PDMODE 0, as AutoCAD 2021 draws it. The definition
points of a dimension are such points, so that a drawing at PDMODE 35 marks its points and keeps its dimensions clean.
It is picked at the dot alone, snaps with Node, adds only its place to ZOOM Extents, and, as everything on Defpoints, does
not plot.

| Where the POINT is (PDMODE 35) | Drawn as |
|---|---|
| in model or paper space, on any layer but Defpoints, a layer that does not plot among them | the mark |
| in model or paper space on Defpoints | a dot, at PDMODE 1 too |
| in a block, a nested block, an array or a referenced drawing, on its own layer 0, also in a block inserted on Defpoints | the mark of the drawing that shows it |
| in a block, a multileader's or a table cell's block or a referenced drawing, its own layer Defpoints | a dot |
| a definition point of a linear, aligned, angular, radius, diameter, ordinate, arc length, jogged or annotative dimension | a dot, also in the preview of a dimension moved |
| a definition point moved to another layer, or after Defpoints is renamed | the mark, and it plots |
| in the custom arrow block of a dimension or a leader, on layer 0 | the mark, scaled with the arrow |
| after EXPLODE of a dimension | no point is left |

### The dot of a point

The dot of a POINT at PDMODE 0, of a point on Defpoints and in the middle of the marks of PDMODE 32, 64 and 96 is one
pixel on the screen, in the colour of the point or its layer, at any zoom and any display scale (at 150 % one pixel of the
screen), as AutoCAD 2021 draws it; its lineweight does not widen it. Selected or under the cursor it is a disc 3 pixels
across, with the halo round it where rollover highlighting is on. The Viewer package draws it as one pixel too, and so
does a picture of [`CadRender`](xref:OpenCAD2D.CadRender) in pixels, which is what the canvas shows. Its SVG and a preview
of a plot show a disc 3 pixels across, and a plot a dot as wide as the pen.

A dot of a hatch pattern (DOTS, AR-SAND) is one pixel on the screen in the same way: DOTS in a view that shows 112 of its
dots lights 112 pixels, as AutoCAD 2021 does. With its lineweight shown wider than a pixel, or selected or under the
cursor, it is as wide as the lines. Where the dots come closer than 2 pixels the loops are filled with the share their
pixels would cover, 39 per cent at 1.6 pixels apart. The Viewer package does the same; an SVG and plots keep their wider
dots.

## Where things are drawn

A program that lays a drawing out, or scores a layout, asks where things are on the sheet, not where they were put: the insertion
point of a TEXT is a corner of its word, the word runs on from it for as long as its letters take, and a dimension or an INSERT is
one entity whose lines and words are elsewhere. [`CadSpatial`](xref:OpenCAD2D.CadSpatial) answers from the display list of the space,
so what it says is what the canvas draws, with no second path to keep equal to it.

```csharp
CadBoundsTable boxes = CadSpatial.Bounds(document, document.ModelSpace);
boxes.Handles;                                     // the entities model space draws, in the order it draws them
boxes.Boxes;                                       // four numbers each: least X, least Y, greatest X, greatest Y
boxes.BoxOf(0);                                    // a DisplayBox: the line from (0, 0) to (100, 40) is (0, 0) to (100, 40)
CadSpatial.Bounds(document, new[] { "2F", "30" }); // by handle, each in the space that holds it (a layout's too)
```

The box of an entity is the union of the boxes of its display items, the same that `DisplayList2.Bounds` unites for the whole
space: the letters of an SHX word and the frame they stand in, the picture of a dimension, a block however deep and however it is
scaled and turned, the columns of an MTEXT, the width of a wide polyline, the lines of a hatch. An entity that draws nothing (a
layer off, no words) has no row; a hatch that draws nothing (its pattern puts no line inside its loops, or FILLMODE is 0) keeps the row of its
loops' box, as it keeps its place in ZOOM Extents: a 30 by 20 loop hatched with lines 698.5 mm apart has the box 30 by 20. One box is not the
list's: a TEXT in a TrueType font is drawn with a width the display only guesses
(0.6 of the height a letter), and its box is measured by the letters of the font file instead, as an MTEXT run is: "iiiiiiiiii"
10 high in Arial is 31 wide and "WWWWWWWWWW" 132, where the guess is 60 for both. The guess is dropped for a TEXT of Korean,
Chinese or Japanese letters (Hangul, Han, kana and full-width forms, the Han past the first plane included), a full em wide, an
em being 1 / 0.72 of the height: the display takes the advances of the font file, brought to the canvas's as an MTEXT run's are, or
the canvas's measure where the file is not read, so that such a TEXT, and an MTEXT of them, is picked, hovered and crossed across
the whole of a line. The same width is that of the QTEXT box, the grey ground of a field, the frame TEXTALIGN sets texts by, the
extents of the space, the width MIRROR turns a centred TEXT about with MIRRTEXT 0, and the box of the Remote and JSON export; an
MTEXT run in a face whose file is not read has its width from the canvas's measure in all of them.

The `box` of an entity in the [JSON export](remote.md#the-drawing-as-json-and-as-a-graph) is this box, in millimetres, for an entity
that stands in a space; a piece of a block reference, which the display list holds no box of apart from its reference's, and an entity
the space draws nothing of keep the library's extents.

```csharp
var options = new CadOverlapOptions
{
    Words = new[] { "TEXT", "MTEXT", "DIMENSION" },   // null: TEXT, MTEXT, DIMENSION, ARC_DIMENSION, LARGE_RADIAL_DIMENSION and MULTILEADER
    Over = new[] { "LINE", "ARC", "CIRCLE" },        // null: every kind, the words included
    Handles = null,                                   // or the handles the answer is about
};
CadOverlapTable hits = CadSpatial.Overlaps(document, document.ModelSpace, options, new Tolerance(1E-3, 1E-5));
hits.Words;                                        // the entity whose words meet the other, a row a pair
hits.Others;                                       // the entity they meet
hits.BoxOf(0);                                     // the box of the places they meet
```

A word is the frame of a text, the rectangle its height and the width of its letters make, turned as the text is; an MTEXT is
framed run by run, so that the gap between two columns is no word, and a dimension's words are those of its picture. A word
overlaps a line, an arc, a polyline or the edge of a hatch that runs through its frame, a filled area its frame lies in, and the
frame of another word it shares an area with. What only touches the frame, or comes within the tolerance of its edge, does not
(the frame is drawn in by the tolerance on every side, `Tolerance.EqualPoint`: pass the tolerance, never the global one), and two
parts of one entity never overlap, so a dimension's text is not over its own lines. A pair is one row however many of its parts
meet, with the box of all the places. A frame from (0, 0) to (20, 5) and a line from (10, -10) to (10, 10) are one row whose box runs
from (10, 0.001) to (10, 4.999) at a tolerance of 0.001. The words of an INSERT, its attributes and the text
of its block, are of the kind `INSERT`: the display list gives an attribute the handle of its INSERT.

The rows come in the order the space draws the entities, the word's first; where two entities of words meet each other, the one
drawn first is the word when both match `Words` and `Over` (a symmetric filter), whereas with an asymmetric filter (such as
`Words` `["TEXT"]` and `Over` `["MTEXT"]`), the entity matching `Words` always stands in `Word` even if drawn later. Nothing in the answer follows the order of a table: it is the same on every run.

The answers are made from an index kept for each display list (an STR-packed R-tree over the boxes of its pieces, the pieces
being the words, the chains, the segments, the arcs and the fills), and an edit makes a new list, so a program that asks again after
each change pays for the entities the edit drew again. A drawing of 100 000 objects (25 000 texts, 50 000 lines, 15 000 circles and
10 000 inserts at random over 3 000 by 3 000) is drawn in 0.2 to 0.3 s, gives its boxes in 0.05 to 0.35 s, the 95 000 pairs of its
overlaps in 0.3 to 0.6 s on .NET Framework 4.8 and 0.25 to 0.35 s on .NET 10, and the pairs one entity stands in in a millisecond;
`handles` makes the question of one entity cheap, since its answer is not cut from the whole one.

## Measuring before placing

A program that lays a drawing out wants to know what a label would take before it adds it, and where a label would fit.
[`CadMeasure`](xref:OpenCAD2D.CadMeasure) draws a thing that is not in the drawing by the code that draws it once it is, and measures
it by the code of [`CadSpatial.Bounds`](xref:OpenCAD2D.CadSpatial), so the box is the one the thing has after it is added, to the last
digit, and nothing is added: no handle taken, no undo step, no display list made stale.

```csharp
CadMeasurement word = CadMeasure.Of(document, new DxfDBText { TextString = "Plate A-12", Position = at, Height = 5.0 });
word.Box;                                          // a DisplayBox: the letters and the frame they stand in; empty for no words
word.Frames;                                       // a CadFrame for each word: first corner, width, height, rotation in radians
CadMeasurement leader = CadMeasure.Leader(document, null, arrow, landing, "B-12", null);   // as MLEADER makes it
```

`Of` takes any entity (a copy is drawn; the entity is not changed). A TEXT or an MTEXT is drawn by the document's own builder in its
own text styles and fonts (`CadDocument.BuildLoose`, the builder the command previews use), a TrueType word measured by its font's
letters and an MTEXT by its lines. A dimension's picture is made as DIM makes it, by `CadDimensionPicture.Redraw`, which needs the
dimension in a drawing that has its dimension style, so it is drawn in a scratch drawing that holds the text style, the dimension
style (every variable, its arrow blocks and linetypes) and the layer the entity names, and the document's fonts. A multileader is
made in a scratch that holds its style as `MLEADER` makes it (`Make`, `SetFromStyle`, `LandWords`). A style the document has not
is an `ArgumentException`, as the commit refuses it; so is a multileader style of a block, of no content or annotative.

```csharp
CadFreeSpace places = CadSpatial.FreeSpace(
    document, document.ModelSpace, new DisplayBox(0, 0, 420, 297),
    new CadFreeSpaceOptions { Kinds = null, Margin = 2.0, MinWidth = 30.0, MinHeight = 6.0 }, new Tolerance(1E-3, 1E-5));
places.BoxOf(0);                                   // the largest empty rectangle; the rest follow, smaller
bool free = CadSpatial.Fits(document, document.ModelSpace, word.Frames[0], options, tolerance);
```

`FreeSpace` gives the maximal empty rectangles of a frame: every rectangle, not turned, that no line or word of the kinds runs
through or comes within the margin of, and that cannot be made larger, the largest first. They overlap; a box fits in the frame
exactly when it lies in one of them, which a partition into pieces would not give. The list is the free-rectangle list of the
MaxRects bin packer (Jukka Jylanki, *A Thousand Ways to Pack the Bin*, 2010), made from the leaves of the display list's index: each
obstacle, taken in the order of its box, cuts every rectangle it enters into the pieces on its sides, and a piece in another
rectangle is dropped, so the answer is the same whatever the order the entities were added in. A word is the box of its turned frame
(cut along its length into pieces when it is turned off the axes), a segment its own box, a slanted one cut into pieces at most a
thirty-second of the frame's shorter side across so that a diagonal does not take the square it spans, an arc the chain it is
drawn as, a fill its box; the margin grows each by that much along the axes. `MinWidth` and `MinHeight` drop the rectangles that are
too small as the list is made (a piece only shrinks, so the rest are the same), which is what makes a crowded frame answerable: a frame so
crowded that listing every rectangle would take some seconds is an `InvalidOperationException`.

`Fits` tests one candidate, a `CadFrame` (`CadFrame.FromBox` for a box that is not turned), on the real shapes as `Overlaps` tests a
word: a line, an arc or the edge of a fill that enters the frame, the frame of another word it shares an area with, a corner of the
frame in a fill. The frame is drawn out by the margin and in by the tolerance, so a thing touching it fits and one inside the
margin does not; a diagonal that passes a corner at a distance fits, where its box would not.

On a drawing of 100 000 objects (25 000 texts, 50 000 lines, 15 000 circles and 10 000 inserts at random over 3 000 by 3 000), on
.NET Framework 4.8: `Fits` 0.2 ms a call, `Of` a TEXT 0.6 ms and a dimension 2.3 ms, `FreeSpace` of a 300 by 300 frame 0.4 s (4 900
rectangles), and of the whole drawing with a least size of 20 by 20 1.0 s (34 rectangles).

## Checking a drawing against a standard

A company's drawing standard is a JSON file, [`CadStandard`](xref:OpenCAD2D.CadStandard) (schema
`docs/schemas/opencad2d-standard-v1.schema.json`, `CadStandard.Schema`), and [`CadStandards.Check`](xref:OpenCAD2D.CadStandards)
scores a drawing against it: the layers allowed with their colour, linetype and lineweight, the text and dimension styles with their
fonts, the heights words may have on paper, the least gap on paper between words and lines and between words, how a chain of
dimensions lines up, and whether an object may be on layer 0 or set its own colour or linetype. Every member but `schema` and `version`
is optional and a rule whose member is absent is not run; a member the schema does not know is an `ArgumentException` naming it.

```csharp
CadStandard standard = CadStandard.Parse(File.ReadAllText("company.json"));
CadStandardResult result = CadStandards.Check(document, standard, 0.0, new Tolerance(1E-3, 1E-5));
result.Total;                                      // 0.906: the weighted mean of the scores of the rules run
result.Rules[0];                                   // a CadRuleScore: Rule "layer-name", Score 0.75, Subjects 4, Offenders 1, Weight 1
CadViolation first = result.Violations[0];         // Rule, Handle, Other, Space, Through, Box, Measured, Allowed, Value, Limit
result.Boxes;                                      // four numbers a violation (NaN for one with no place), the order of Violations
```

The rules are the ids of `CadStandards.RuleIds`: `layer-name`, `layer-properties`, `layer-zero`, `by-layer-color`,
`by-layer-linetype`, `by-layer-lineweight`, `text-style`, `text-font`, `dim-style`, `dim-font`, `text-height`, `gap-word-line`,
`gap-word-word`, `dim-chain`. A rule scores `1 - offenders / subjects`, where the subjects are the objects it looked at (the
layers or styles for a rule about a table) and an offender is one with a violation, counted once however many it has; a rule that
looked at nothing scores 1. The total is `sum(weight * score) / sum(weight)` over the rules run, the weights from the standard's
`weights` (1 where not given), and 1 where no rule ran.

The words are measured on paper, from the display lists the canvas draws. The paper height of a word is the height its display item
has times the paper length of a unit of the list: 1 (times the plot paper units) in a layout, a viewport's scale for model space seen
through it (a word the viewport does not show, by its frame and its frozen layers, is not looked at; a word two viewports show is
checked in both and reported at the worse), and where no layout has a viewport, or a model scale is given (`modelScale`, the paper
millimetres of one model unit: 0.01 for 1:100 in millimetres), model space on its own at that scale, or at 1:1 with none. The display
list of an annotative object is drawn at the annotation scale of its viewport (CANNOSCALE in model space), so its paper height is the
size it was made at; inside a twisted Paper Space viewport (`TwistAngle != 0`), when the model contains any annotative `TEXT`, `MTEXT`, `ATTDEF`, `ATTRIB` or block reference with Match orientation to layout (`PaperOrientation` / `AcadAnnoPO`), those objects are counter-rotated by the viewport twist so their orientation matches the layout (and drawings without `PaperOrientation` objects keep sharing the untwisted model display list, as long as the layout's ANNOALLVISIBLE equals model space's: when the model has annotative objects, a layout that differs draws model space again for its viewport). A gap is the exact distance between the frame of a word and a line, an arc, the edge of a hatch or another
frame, found through the same R-tree as `CadSpatial.Overlaps` with each frame's box stretched by the gap, and a distance under the
gap by more than the tolerance (`Tolerance.EqualPoint`, in millimetres on paper) is a violation — and when the configured gap is at
most the tolerance (for example `wordLine: 0`), a line or word cutting through the interior of a word's frame is still reported as a
violation while one merely touching its edge is not; two parts of one entity are never
compared. Dimensions in a chain are rotated and aligned dimensions of one direction (within 0.1 degrees) whose extension-line
origins meet end to end, within the tolerance of the standard, and whose dimension lines are less than `reach` apart sideways: the
chain's line is the lower median of their offsets and one further from it than the tolerance is a violation, naming the dimension
that holds the line as `Other`.

The violations are sorted by rule, then by handle read as a hexadecimal number, then by the other handle, the space, the viewport, the
value and the sentence, a total order, so the result is the same on every run and does not follow the order of a table. A drawing of
10 000 objects (2 500 texts, 5 000 lines, 1 500 circles and 1 000 inserts at random over 1 000 by 1 000, a third of them on layers the
standard does not list) is checked against every rule in 0.2 to 0.4 s on .NET Framework 4.8 and 0.1 s on .NET 8 (27 000 violations are found; the index of the display list is made on the first call), and
again in the same time. Python's `drawing.check()` ([the guide](../python.md#checking-a-drawing-against-a-company-standard)) and
`CadRemoteDocument.CheckStandard` give the same result on a file, in the app and from outside it.

## The view

[`CadView`](xref:OpenCAD2D.CadView) is what part of a space the canvas shows and at what zoom: the point of
the drawing at the middle of the canvas, and the pixels one drawing unit takes. Panning and zooming are arithmetic on those
three numbers, so they are tested here. Y runs up in the drawing and down on the screen.

```csharp
var view = new CadView(800, 600);
view.ZoomTo(display.Bounds);                       // 7.2 pixels to the unit: the plate's 100 by 75 plus 5 per cent each side
view.DrawingToPixel(50, 30, out double px, out double py);   // (400, 354)
view.ZoomAt(100, 100, 1.2);                        // one wheel notch in, about the pixel (100, 100): 8.64 pixels to the unit
view.Pan(40, 0);                                   // the drawing moves 40 pixels to the right
```

| Member | What it does |
|---|---|
| `ZoomTo(box, margin)` | shows a box wholly with a margin of 5 per cent of the canvas on each side, as ZOOM Extents; an empty box shows the origin at 1 pixel to the unit |
| `ZoomAt(px, py, factor)` | zooms about a pixel, the point of the drawing under it staying under it |
| `Pan(dx, dy)` | moves the drawing under the canvas by pixels |
| `ScreenToDrawing`, `DrawingToPixel` | the two ways between a pixel and a point |
| `VisibleBox`, `DrawingToScreen` | the box of the drawing on the canvas, and the matrix from the drawing to the pixels |
| `Resize(w, h)` | a new canvas size, the centre kept |

The zoom is held between 1E-9 and 1E9 pixels to the unit.

## Picking

[`PickIndex`](xref:OpenCAD2D.PickIndex) is a grid over the items of one display list that answers which of
them lie near a point or in a box without looking at every item. It works in the drawing's coordinates, never in pixels, so
a caller working in pixels divides by the zoom first. `GetPickIndex(space)` gives the index of a space, made once and kept
with its display list.

| Call | Gives |
|---|---|
| `Pick(x, y, tolerance)` | the handles of the entities drawn within `tolerance` of the point, in the order AutoCAD picks them: the one drawn on top first while the drawing's SORTENTS holds its bit 1 (object selection, in AutoCAD's default 127), else the one drawn first, however near the others lie. Two lines crossing at the point come back the one drawn later first; with a tolerance of 3, a line drawn on top 2.7 away comes before one under the point |
| `IndicesIn(box)` | the places of the items whose box meets the box, in drawing order: what the canvas draws of a view |
| `Window(box)` | the entities drawn wholly inside the box, as a window selection takes them |
| `Crossing(box)` | the entities that cross or lie in the box, as a crossing selection takes them |
| `ItemsNear(box)` | the items whose box meets the box, in drawing order, as object snaps ask for what lies under the aperture |

An entity is picked as a whole: all the items it was drawn as answer with its one handle, and the entities that make up an
INSERT answer as the INSERT. On the plate:

```csharp
index.Pick(50, 40.5, 2);                           // the circle: 0.5 off its rim
index.Window(new DisplayBox(-1, -1, 101, 61));     // the four lines and the circle; the text, above y = 70, is out
index.Window(new DisplayBox(-1, -1, 60, 61));      // the circle and the left edge, the only two wholly inside
index.Crossing(new DisplayBox(-1, -1, 60, 61));    // those two and the bottom and top edges, which it cuts
```

The grid has up to 512 cells a side, the square root of the number of items. An item whose box covers more than a quarter
of the grid is kept in a list of its own, so one large hatch does not slow every cell. On 99 856 lines a pick takes 0.002 ms
and a window of 100 by 100 that takes 100 of them 0.56 ms.

## Selecting

[`CadSelection`](xref:OpenCAD2D.CadSelection) holds the handles of the selected entities, ignoring case.

```csharp
document.Selection.Set(index.Pick(50, 40.5, 2));   // the circle
document.Selection.Add(index.Window(box));         // more
document.Selection.Toggle(handle);                 // as Shift+click does
document.Selection.Changed += (s, e) => { /* Properties and grips follow */ };
```

`Add`, `Remove`, `Toggle`, `Set` and `Clear` raise `Changed` only when the set changes. On the canvas a click picks within the
pickbox, Shift+click toggles, and a click on nothing starts a box that the next click ends: left to right a window, right to left
a crossing, Esc dropping it (Window selection method, in Options › Selection, set to Press and drag, lets it be dragged too) (see [Settings, autosave and the window](app.md#the-keys-and-the-mouse)).

## What an attribute, a referenced drawing and a fitted TEXT are drawn by

An attribute of several lines (`ATTDEF` Multiple lines) is drawn as the MTEXT it holds: its lines one under the other, wrapped by its width and held by its attachment, as `BURST` gives it. `ATTDISP` hides and shows it as any attribute.

A referenced drawing is drawn as the drawing that shows it says, as AutoCAD 2021 draws it. Its annotative objects take
that drawing's annotation scale: with CANNOSCALE 1:2 a TEXT of the reference 5 high at 1:1, shown at 1:2 too, is drawn
10 high, and one shown at 1:1 alone is not drawn while ANNOALLVISIBLE is off. Its points, fills, words and frames follow
that drawing's PDMODE, PDSIZE, FILLMODE, QTEXTMODE, IMAGEFRAME and WIPEOUTFRAME, as its linetypes follow its LTSCALE.

An object marked annotative whose context data holds no annotation scale is drawn nowhere, whatever ANNOALLVISIBLE and
CANNOSCALE say, in a space or in a block, as AutoCAD 2021 draws it: it is not plotted, not picked by a click or a window
and not counted by ZOOM Extents, and it stays in the drawing as it was (ALL and `ssget "X"` take it, as AutoCAD's do).
Such an object has `AcadAnnotative` data that says annotative and, in its extension dictionary, a context data manager
(`AcDbContextDataManager`) with no entry under `ACDB_ANNOTATIONSCALES`: no list, an empty one, or the view contexts of a
hatch alone. The rule is for a HATCH, TEXT, MTEXT, leader, multileader, tolerance, attribute definition and dimension; an
INSERT of an annotative block that holds no scale is shown at 1:1.

Two kinds of object are drawn though AutoCAD 2021 may not draw them, since an object too many is a smaller fault than one
lost from sight:

- One flagged annotative with no context data manager at all, which AutoCAD does not draw. A copy into a drawing of R2000
  or R2004 leaves this, for such a copy cannot take the scales along, and so did copies made by earlier versions of
  OpenCAD2D. Saving writes it without the flag, so that AutoCAD draws it too.
- A dimension whose list of scales is there and empty. Of 1,589 such dimensions of one drawing AutoCAD 2021 draws 1,003,
  taking the flag off them as it opens the file, and leaves 586 out.

To bring back an object that is not drawn, set Annotative to No (`CHPROP`, or the Properties palette), or give a TEXT,
MTEXT, attribute definition, hatch or multileader a scale with `-OBJECTSCALE` Add: what it holds is taken for its size at
1:1, so a text 200 high is 400 high once 1:2 is added. ANNORESET does not bring one back, in AutoCAD either.

A DXF of R12 says that its annotative texts and attributes are not annotative, as AutoCAD 2021 writes one.

A TEXT set to Fit or Aligned of a DXF is drawn from its first point to its second, its width factor or its height worked
out by the drawing's fonts, whatever numbers the file gives, as AutoCAD 2021 computes them on opening it. Where the
letters of its font are read, opening the DXF writes what was computed into the entity (the width factor of Fit, the height
of Aligned), and the next save keeps it, as AutoCAD 2021 does: "Steel column" in txt.shx, 5 high from (0, 0) to (100, 0),
goes from a width factor of 1 to 1.875. A font that is not found leaves the numbers of the file, and a DWG is drawn as
stored. The drawing is not marked as changed, and there is nothing to undo.

A TEXT takes a symbol, or a letter of Chinese or Japanese, that its TrueType font lacks from the font Windows links to
it, as AutoCAD 2021 does (other letters, Thai, Hebrew and Korean among them, come from a font that has them, and an
MTEXT keeps to its own rules): the diameter sign of `%%c` in tahoma.ttf is MS UI Gothic's, so that `%%c%%c%%c40` 10 high
ends its ink 35.09 past its point, on the canvas, in a PDF and in a picture, and `%%c25` aligned over 100 opens 45.67
high. The families whose list of linked fonts opens with a scaled entry (Ebrima, Gadugi, Leelawadee UI, Segoe UI Light
and Semibold) are not measured: a fitted or aligned text with `%%c` in one keeps the numbers of the file.

A text typed decomposed (a letter followed by its combining marks) in the presenter's own font `opencad2d.shx` is drawn as
the composed letter the font has: an e followed by U+0323 and U+0302 is drawn as ệ, not as an e with a
question mark. Other SHX fonts draw mark by
mark, as AutoCAD does.

A line, an arc or a circle that stands at a height in a block inserted tilted out of the plan, or in a block seen through a
viewport with a 3D view, is drawn where EXPLODE puts it: a line 10 up in a block turned 45 degrees about X is 7.07 off the
line at height 0. The boundary of an XCLIP stands at the height of what it cuts there too. Texts, hatches and solids in a
tilted block are placed by the block's plan.

## See also

- [Editing as AutoCAD does](editing.md): the selection is what MOVE, ERASE and Properties work on.
- [Owners](owners.md): an entity whose owner keeps it read-only is still drawn, picked and selected.
- [Reading DXF](https://github.com/nguyenthanguth/GeometryHelper/blob/main/src/GeometryHelper/docs/dxf/reader.md#reading-dxf): the shapes the display is made from.
