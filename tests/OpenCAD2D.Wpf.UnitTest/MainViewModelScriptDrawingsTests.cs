using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A script that opens, makes or closes a drawing goes on in the drawing then shown, as AutoCAD 2021's SCRIPT does.</summary>
    public sealed class MainViewModelScriptDrawingsTests
    {
        private static DxfDatabase Plan()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return database;
        }

        private static int Lines(CadDocument document) => document.Database.ModelSpace.OfType<DxfLine>().Count();

        private static void Run(MainViewModel model, TestFolder folder, params string[] lines)
        {
            string script = Path.Combine(folder.FullPath, "run.scr");
            File.WriteAllText(script, string.Join("\n", lines) + "\n");
            model.Execute("FILEDIA");
            model.Execute("0");
            model.Execute("SCRIPT");
            model.Execute(script);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void TheLinesAfterOpenRunInTheDrawingOpened(bool onOneLine, bool opensInBackground)
        {
            using (var folder = new TestFolder())
            {
                string other = folder.Write("b.dxf", Plan());
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("a.dxf", Plan())));
                CadDocument first = model.Document;
                // As the app is, where OPEN reads a drawing on another thread: a script waits for it, as AutoCAD's does.
                model.OpensInBackground = opensInBackground;

                if (onOneLine)
                {
                    Run(model, folder, "OPEN " + other + " LINE 0,5 10,5 ");
                }
                else
                {
                    Run(model, folder, "OPEN", other, "LINE 0,5 10,5 ", "LINE 0,6 10,6 ");
                }

                Assert.Equal(other, model.Document.FileName);
                Assert.Equal(onOneLine ? 2 : 3, Lines(model.Document));
                Assert.Equal(1, Lines(first));
                Assert.False(first.IsModified);
                Assert.False(model.Session.IsRunning);
                Assert.True(model.Document.Undo());
                Assert.Equal(onOneLine ? 1 : 2, Lines(model.Document));
            }
        }

        [Fact]
        public void TheLinesAfterQnewRunInTheNewDrawing()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("a.dxf", Plan())));
                CadDocument first = model.Document;

                Run(model, folder, "QNEW", "LINE 0,5 10,5 ");

                Assert.NotSame(first, model.Document);
                Assert.Equal(1, Lines(model.Document));
                Assert.Equal(1, Lines(first));
            }
        }

        [Fact]
        public void TheLinesAfterCloseRunInTheDrawingThenShown()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                model.CloseRequested += (s, e) => { };
                Assert.True(model.Open(folder.Write("b.dxf", Plan())));
                CadDocument left = model.Document;
                Assert.True(model.Open(folder.Write("a.dxf", Plan())));
                CadDocument closed = model.Document;

                Run(model, folder, "CLOSE", "LINE 0,5 10,5 ");

                Assert.Same(left, model.Document);
                Assert.Equal(2, Lines(left));
                Assert.Equal(1, Lines(closed));
                Assert.Null(model.SessionOfDocument(closed));
            }
        }

        /// <summary>With no drawing left a script has nowhere to go on: its lines are not run in the drawing closed.</summary>
        [Theory]
        [InlineData("CLOSE")]
        [InlineData("CLOSEALL")]
        public void TheScriptStops_WhenItClosesTheLastDrawing(string close)
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                model.CloseRequested += (s, e) => { };
                Assert.True(model.Open(folder.Write("a.dxf", Plan())));
                CadDocument closed = model.Document;

                Run(model, folder, close, "LINE 0,5 10,5 ");

                Assert.False(model.HasDocument);
                Assert.Equal(1, Lines(closed));
            }
        }

        [Fact]
        public void TwoOpensInOneScript_EachDrawingGetsItsOwnLines()
        {
            using (var folder = new TestFolder())
            {
                string b = folder.Write("b.dxf", Plan());
                string c = folder.Write("c.dxf", Plan());
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("a.dxf", Plan())));

                Run(model, folder, "OPEN", b, "LINE 0,5 10,5 ", "OPEN", c, "LINE 0,6 10,6 ", "LINE 0,7 10,7 ");

                Assert.Equal(c, model.Document.FileName);
                Assert.Equal(3, Lines(model.Document));
                Assert.True(model.Open(b));
                Assert.Equal(2, Lines(model.Document));
            }
        }
    }
}
