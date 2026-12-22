using System;
using System.Linq;
using System.Threading;
using System.Windows;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Hovering a multileader's landing grip on <see cref="CadCanvas"/> opens AutoCAD 2021's hover menu and runs its items
    /// without showing a window.
    /// </summary>
    public sealed class GripMenuMLeaderCanvasTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        /// <inheritdoc/>
        public void Dispose() => _folder.Dispose();

        [Fact]
        public void HoveringMultileaderLandingGripOpensAutoCadMenuAndStartsLengthenLanding()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var database = new DxfDatabase("AC1027");
                    var model = new MainViewModel();
                    model.OpenDocument(CadDocument.From(database, "mleader-grips.dxf"), "mleader-grips.dxf");
                    model.Session.Feed("MLEADER");
                    model.Session.Feed(new GeoPoint2(0, 100));
                    model.Session.Feed(new GeoPoint2(20, 120));
                    model.Session.Feed("NOTE");

                    DxfMLeader mleader = model.Document.ModelSpace.Block.OfType<DxfMLeader>().Single();
                    GeoPoint2 landing = CadGrips.Of(mleader)[1].Point;

                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                    };
                    canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));
                    canvas.RenderNow();
                    canvas.View.ZoomTo(new DisplayBox(-20, 60, 80, 160));
                    model.Document.Selection.Set(new[] { mleader.Handle });
                    canvas.RenderNow();

                    Point landingScreen = CanvasMouseTests.At(canvas, landing.X, landing.Y);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, landingScreen);
                    Assert.True(canvas.OpenGripMenuNow());
                    Assert.Equal(
                        new[] { "Stretch", "Lengthen Landing", "Add Leader", "Remove Leader" },
                        canvas.GripMenuItems.Select(i => i.Text).ToArray()
                    );
                    Assert.False(canvas.GripMenuItems.Single(i => i.Text == "Remove Leader").Enabled);

                    Assert.True(canvas.ChooseGripMenuRow(1));
                    Assert.Contains("** LENGTHEN LEADER LANDING **", model.Session.History);
                    Assert.Contains("Specify leader landing endpoint", model.Session.PromptText);
                    canvas.Dispose();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }
    }
}
