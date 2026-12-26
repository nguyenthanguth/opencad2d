# OpenCAD2D.Viewer

A control for WPF, usable in Windows Forms through `ElementHost`, that shows a DXF or DWG drawing to look at only:
pan, zoom and zoom to extents. No ribbon, no command line, no SkiaSharp. It builds on
[OpenCAD2D.Core](https://www.nuget.org/packages/OpenCAD2D.Core), for .NET Framework 4.8 and .NET 8 on Windows, x64.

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

Drag with the left or middle button, turn the wheel to zoom about the cursor, double-click the middle button for the
extents. `CadDrawing.ToWpf` gives the drawing as a frozen `DrawingGroup` to draw yourself; given a `DisplayBox` it gives
that part of the drawing with its upper left corner at (0, 0), and given a function only the items it takes.

Where you change the `DxfDatabase` after `CadDocument.From`, call `document.Regen()` before `GetDisplay`: an object on a
layer added since is drawn in white without it.

MIT licence. [Guide](https://nguyenthanguth.github.io/opencad2d/guides/presenter/viewer.html)
