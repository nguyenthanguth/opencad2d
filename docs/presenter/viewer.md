# Showing a drawing in your own window

`OpenCAD2D.Viewer` shows a DXF or DWG drawing in a window of another program, to look at only: a control with pan, zoom
and zoom to extents, and nothing else. It is a WPF control, usable in Windows Forms through `ElementHost`. It builds on
`OpenCAD2D.Core` and draws with WPF: no SkiaSharp, no ribbon, no command line. It runs on .NET Framework 4.8 and on
.NET 8 for Windows, x64.

```bash
dotnet add package OpenCAD2D.Viewer
```

It brings `OpenCAD2D.Core` of its own version, whose default font, linetypes and hatch patterns are copied beside your
program.

## In a WPF window

Call `CadTrueTypeFonts.WarmUp()` when your program or plugin starts: it reads the fonts of the machine ahead, on a
thread of its own (the viewer never starts it by itself). `Open`, `Prepare` and `GetDisplay` may run on any thread, as
long as no other thread edits that drawing meanwhile; only setting `viewer.Drawing` belongs to the window's thread.

```csharp
using System;
using System.Threading.Tasks;
using System.Windows;
using OpenCAD2D;
using OpenCAD2D.Viewer;

CadTrueTypeFonts.WarmUp(); // once, when the plugin starts
var viewer = new CadViewer();
var window = new Window { Title = "Plan", Width = 800, Height = 600, Content = viewer };
window.Loaded += async (sender, e) =>
{
    try
    {
        viewer.Drawing = await Task.Run(() => // read off the window's thread, shown on it
        {
            CadDocument document = CadDocument.Open(@"C:\drawings\plan.dxf");
            CadDrawing.Prepare(document); // words are measured with the fonts they are drawn in
            return document.GetDisplay(document.ModelSpace);
        });
    }
    catch (Exception exception) // a file not there or not read must not end the program
    {
        MessageBox.Show(window, exception.Message);
    }
};
window.ShowDialog();
```

## In a Windows Forms window

The host is `ElementHost`, of the assembly `WindowsFormsIntegration`. A project for .NET 8 sets
`<UseWPF>true</UseWPF>` and `<UseWindowsForms>true</UseWindowsForms>`. A project for .NET Framework 4.8 references
`PresentationCore`, `PresentationFramework`, `WindowsBase`, `System.Xaml`, `WindowsFormsIntegration` and
`System.Windows.Forms` (and `System.Drawing` for a bitmap).

```csharp
using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using OpenCAD2D;
using OpenCAD2D.Viewer;

CadTrueTypeFonts.WarmUp(); // once, when the plugin starts
var viewer = new CadViewer();
var form = new Form { Text = "Plan", Width = 800, Height = 600 };
form.Controls.Add(new ElementHost { Dock = DockStyle.Fill, Child = viewer });
form.Shown += async (sender, e) =>
{
    try
    {
        viewer.Drawing = await Task.Run(() =>
        {
            CadDocument document = CadDocument.Open(@"C:\drawings\plan.dxf");
            CadDrawing.Prepare(document);
            return document.GetDisplay(document.ModelSpace);
        });
    }
    catch (Exception exception)
    {
        MessageBox.Show(form, exception.Message);
    }
};
form.ShowDialog();
```

## A still picture, for a PictureBox

Lay the control out at the size of the picture, with no window, and render it. This runs on a single-threaded apartment
(STA) thread, as the main thread of a Windows Forms program is. Keep the stream as long as the bitmap lives.

```csharp
var viewer = new CadViewer { Drawing = document.GetDisplay(document.ModelSpace), BackgroundColor = Colors.White };
viewer.Measure(new System.Windows.Size(800, 600));
viewer.Arrange(new System.Windows.Rect(0, 0, 800, 600));
var bitmap = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);
bitmap.Render(viewer);
var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
var stream = new MemoryStream();
encoder.Save(stream);
pictureBox.Image = new System.Drawing.Bitmap(stream);
```

(`Colors` and `PixelFormats` are of `System.Windows.Media`, `RenderTargetBitmap` and the encoder of
`System.Windows.Media.Imaging`, `MemoryStream` of `System.IO`.)

## The control

`CadViewer` has three properties:

| Property | What it is |
|---|---|
| `Drawing` | the display list shown, of model space or a layout; setting it zooms to its extents |
| `BackgroundColor` | the ground, AutoCAD's dark model space (33, 40, 48) by default; white for a layout's sheet |
| `ShowLineWeights` | whether lines are as wide as their lineweights, true by default; `document.Database.LineWeightDisplay` is what the drawing says |

`ZoomExtents()` shows the whole drawing again. The left or the middle button drags the drawing, the wheel zooms 1.2
times a notch about the cursor, and a double click of the middle button zooms to the extents.

The control keeps what it drew of the list, so the drawing may be edited, or let go, while it is shown; set `Drawing`
again to show what changed. Each control belongs to the thread it was made on, and several threads may show drawings at
once.

## The drawing as a WPF `DrawingGroup`

`CadDrawing.ToWpf(list, pixelsPerUnit, background)` gives the drawing as a frozen `DrawingGroup` to draw yourself. Its
units are drawing units with y down, the upper left corner of the drawing's extents at (0, 0). Lines keep the width they
have on a screen, so the group is made for one scale: 2 for a drawing 400 wide shown 800 wide.

To lay the picture where you know its coordinates, under buttons of your own for example, say which part of the drawing
you want. The upper left corner of that box is (0, 0) then, whatever the drawing holds; the group is cut to the box and
its bounds are the box's. A point (x, y) of the drawing lies at (x - `view.MinX`, `view.MaxY` - y). Where the drawing
reaches past some two million pixels, its lines and areas are cut to the box in double precision, so that they lie where
they are at any zoom (a line 200 000 long shown at 1 000 pixels a unit, say):

```csharp
// 300 by 200 pixels at 20 mm a pixel, the point (-1000, 5000) of the drawing in the upper left corner.
const double unit = 20.0;
var view = new DisplayBox(-1000, 5000 - 200 * unit, -1000 + 300 * unit, 5000);
DrawingGroup group = CadDrawing.ToWpf(list, 1 / unit, background, view);
```

A function after the box picks the items to draw, by `Handle` or `Layer`. Two groups of one view lie exactly over each
other, so some objects are faded like this:

```csharp
DrawingGroup faint = CadDrawing.ToWpf(list, 1 / unit, background, view, item => isOff(item.Handle));
DrawingGroup rest = CadDrawing.ToWpf(list, 1 / unit, background, view, item => !isOff(item.Handle));
var picture = new DrawingGroup();
picture.Children.Add(new DrawingGroup { Opacity = 0.25, Children = { faint } });
picture.Children.Add(rest);
picture.Transform = new ScaleTransform(1 / unit, 1 / unit);   // drawing units to pixels
```

## A drawing made in memory

A document reads the layers and styles of its database once. Where you add layers, styles, blocks or objects to the
`DxfDatabase` after `CadDocument.From`, call `Regen()` before `GetDisplay`: without it an object on a layer added since
is drawn in white, and nothing says so. Two things `Regen()` does not do:

- A dimension added since has no picture yet and is not shown. Give it a block of its own before you add it
  (`var block = new DxfBlockTableRecord { Name = "*D" };`, added to `database.BlockTable`, then
  `dimension.DimBlock = block`), and draw it with `CadDimensionPicture.Redraw(dimension)` before `Regen()`.
- A layout added since is not among `document.Spaces`: make the layouts first, then the document.
 `Prepare` may come first, while the drawing is empty, so that dimensions are
measured with the fonts of Windows as they are made:

```csharp
CadDocument document = CadDocument.From(database);
CadDrawing.Prepare(document);
// ... add layers, styles, lines and dimensions to the database ...
foreach (DxfDimension dimension in dimensions) // those added above, each with its own block
{
    CadDimensionPicture.Redraw(dimension);
}

document.Regen();
DisplayList2 list = document.GetDisplay(document.ModelSpace);
```

Edits made through the document, by its commands or its editor, are seen without it.

## What it shows

Lines, arcs, circles, polylines, points, rays, hatches (pattern, solid and gradient), wipeouts, text (TrueType and SHX),
images, viewports of a layout, lineweights and linetypes, in the order of the drawing, with colour 7 black on a light
ground and white on a dark one. A layout's list shows its objects and viewports, not the sheet of paper round them:
give it a white `BackgroundColor`.

It does not show what only an editor needs (selection, grips, the fading of locked layers), nor plot styles. Text too
small to read is drawn as letters, where the app draws bars. In a viewport whose scale changes the linetype pattern
(PSLTSCALE 1), the words and shapes of a complex linetype are left out. Entity transparency is not shown on the screen,
as the app does not show it.

WPF draws in single precision, which the control makes up for: where the extents times the scale pass some two million
pixels (a drawing 10 000 units wide at 200 pixels a unit, or one stray object 10 000 000 units away at 0.2), it draws
what lies round the view from the view's own place, in double precision. Lines stay within half a pixel of their
coordinates at every zoom. That part is made again as the view leaves it or the scale doubles or halves, and at every
zoom where it holds dots or dashes of about a pixel; images are read once. A `DrawingGroup` of `ToWpf` given no box has
no view to go by: in it a line may be off by about the drawing's size in units times `pixelsPerUnit`, divided by ten million, pixels.
Past some 400 pixels a unit the group is drawn in finer units and cut to the drawing's extents, 16 pixels round them,
since WPF finds the bounds of thin lines through such a scale too large.

The fonts of Windows are read once in a process, as the app reads them: a font installed while your program runs is used
from its next start.

To draw a picture of a drawing with no window at all, on a server for example, use the renderer of the app instead (the
Python package's `render_png`).

## The first display list takes longer

The first `GetDisplay` of a process lists the TrueType fonts of the machine and fills caches, so it costs more than the
next (see [the display list](display.md), with its measured times). `CadTrueTypeFonts.WarmUp()` reads the fonts ahead;
read the drawing on a thread of its own, as above, where the rest still matters.
