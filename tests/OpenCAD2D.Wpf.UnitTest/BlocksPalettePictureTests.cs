using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The pictures of the Blocks palette left open: after the drawing's blocks change, with the copy of the drawing the first
    /// pictures were drawn from still held, each tile shows the pixels a fresh copy of the drawing draws.
    /// </summary>
    public sealed class BlocksPalettePictureTests
    {
        private static DxfBlockTableRecord Block(DxfDatabase database, string name, double slope)
        {
            var record = new DxfBlockTableRecord { Name = name, Units = DxfUnits.Millimeters };
            database.BlockTable.Add(record);
            record.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10));
            record.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, slope, 0)));
            return record;
        }

        [Theory]
        [InlineData("-BLOCK")]
        [InlineData("-INSERT of a file")]
        [InlineData("RENAME")]
        [InlineData("names swapped")]
        [InlineData("purged and inserted under the name")]
        [InlineData("FIND in a block")]
        [InlineData("a file inserted over a block")]
        [InlineData("a file inserted over a block, undone")]
        [InlineData("a file inserted over a block, redone")]
        [InlineData("entmod in a block")]
        [InlineData("a rename undone")]
        [InlineData("a rename undone, then -BLOCK")]
        public void TheTilesShowTheDrawingAsItIs(string how) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    DxfDatabase database = CadTemplate.CreateMetric();
                    Block(database, "AA", 1);
                    Block(database, "BB", 9);
                    DxfBlockTableRecord text = Block(database, "TT", -4);
                    text.AppendEntity(new DxfDBText { TextString = "abc", Height = 6 });
                    database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(50, 0, 0), text));
                    DxfDatabase other = CadTemplate.CreateMetric();
                    other.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(3, 7, 0)));
                    string file = folder.Write("f.dxf", other).Replace('\\', '/');

                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    BlocksPaletteWindow window = null;
                    model.ShowBlocksPalette = palette =>
                    {
                        window = BlocksPaletteWindow.Open(null, model, palette, w =>
                            new WindowInteropHelper(w).EnsureHandle()
                        );
                        return true;
                    };
                    Assert.True(model.Open(folder.Write("plan.dxf", database)));

                    try
                    {
                        Type(model, "I");
                        Shown(window);
                        BlockTileViewModel kept = window.Model.Tiles.Single(t => t.Name == "BB");
                        Change(model, window, how, file);
                        model.Session.EscapeAll();
                        AssertRight(model, window);

                        // A block that did not change keeps its tile, and its picture is not drawn again.
                        if (how == "-BLOCK" || how == "-INSERT of a file")
                        {
                            Assert.Same(kept, window.Model.Tiles.Single(t => t.Name == "BB"));
                        }
                    }
                    finally
                    {
                        BlocksPaletteWindow.ClosePalette();
                    }
                }
            });

        private static void Change(MainViewModel model, BlocksPaletteWindow window, string how, string file)
        {
            switch (how)
            {
                case "-BLOCK":
                    Type(model, "LINE", "0,0", "4,1", "", "-BLOCK", "NEW", "0,0", "L", "");
                    break;
                case "-INSERT of a file":
                    Type(model, "-INSERT", "NEW=" + file);
                    break;
                case "RENAME":
                    Type(model, "-RENAME", "B", "BB", "NEW");
                    break;
                case "names swapped":
                    Type(
                        model,
                        "(progn (command \"_.-RENAME\" \"_B\" \"AA\" \"CC\") (command \"_.-RENAME\" \"_B\" \"BB\" \"AA\"))"
                    );
                    break;
                case "purged and inserted under the name":
                    Type(
                        model,
                        "(progn (command \"_.-PURGE\" \"_B\" \"AA\" \"_N\") (command \"_.-INSERT\" \"AA="
                            + file
                            + "\" \"0,0\" 1 1 0))"
                    );
                    break;
                case "FIND in a block":
                    var options = new CadFindOptions();
                    var found = CadFind.Find(model.Document, "abc", options, CadFindScope.EntireDrawing);
                    Assert.True(CadFind.ReplaceAll(model.Document, found, "abc", "WWWWWWW", options).Succeeded);
                    Pump();
                    break;
                case "entmod in a block":
                    Type(
                        model,
                        "(progn (setq e (cdr (assoc -2 (tblsearch \"BLOCK\" \"AA\")))) (setq d (entget (entnext e))) (entmod (subst (list 11 9.0 -9.0 0.0) (assoc 11 d) d)))"
                    );
                    break;
                case "a rename undone":
                case "a rename undone, then -BLOCK":
                    // The undo of a table edit gives the document another database, which the tiles made next are drawn from.
                    Type(model, "-RENAME", "B", "BB", "NEW");
                    Shown(window);
                    Type(model, "U");

                    if (how.EndsWith("-BLOCK", StringComparison.Ordinal))
                    {
                        Shown(window);
                        Type(model, "LINE", "0,0", "4,1", "", "-BLOCK", "NEW", "0,0", "L", "");
                    }

                    break;
                default:
                    Type(model, "-INSERT", "AA=" + file, "Yes");
                    model.Session.EscapeAll();

                    if (how.EndsWith("undone", StringComparison.Ordinal))
                    {
                        Shown(window);
                        Type(model, "U");
                    }
                    else if (how.EndsWith("redone", StringComparison.Ordinal))
                    {
                        Shown(window);
                        Type(model, "U");
                        Shown(window);
                        Type(model, "REDO");
                    }

                    break;
            }
        }

        private static void Type(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Execute(line);
            }

            Pump();
        }

        private static void Pump() =>
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        // The tiles' pictures as the palette shows them, drawn off the window's thread.
        private static Dictionary<string, string> Shown(BlocksPaletteWindow window)
        {
            Pump();
            var wait = Stopwatch.StartNew();

            while (window.Model.Tiles.Any(t => t.LoadedPicture == null) && wait.Elapsed.TotalSeconds < 20)
            {
                Thread.Sleep(20);
                Pump();
            }

            return window.Model.Tiles.ToDictionary(t => t.Name, t => Pixels(t.LoadedPicture));
        }

        private static string Pixels(ImageSource picture)
        {
            if (picture == null)
            {
                return "none";
            }

            var visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawImage(picture, new Rect(0, 0, 72, 56));
            }

            var bitmap = new RenderTargetBitmap(72, 56, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var bytes = new byte[72 * 56 * 4];
            bitmap.CopyPixels(bytes, 72 * 4, 0);

            using (var hash = System.Security.Cryptography.MD5.Create())
            {
                return BitConverter.ToString(hash.ComputeHash(bytes));
            }
        }

        private static void AssertRight(MainViewModel model, BlocksPaletteWindow window)
        {
            Dictionary<string, string> shown = Shown(window);
            DxfDatabase live = model.Document.Database;
            var truth = new BlockPictures(DxfDatabase.Parse(live.ToText()), model.Document.Fonts, 72, 56);
            string[] names = CadBlocks.Named(live).Select(b => b.Name).ToArray();

            Assert.Equal(names, window.Model.Tiles.Select(t => t.Name).ToArray());
            string wrong = string.Join(",", names.Where(n => shown[n] != Pixels(truth.Draw(n))));
            Assert.Equal(string.Empty, wrong);
        }
    }
}
