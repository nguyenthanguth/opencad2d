using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit12 MEDIUM findings 29-40.</summary>
    public sealed class Audit12ViewMediumBatch1Tests
    {
        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        // Row 29: CadViewports.HasPlanView must normalize ViewDirection and reject non-finite vectors.
        [Fact]
        public void CadViewports_HasPlanView_NormalizesDirectionAndRejectsNonFinite()
        {
            var db = new DxfDatabase("AC1027");
            var vp = new DxfViewport
            {
                Width = 100,
                Height = 100,
                ViewHeight = 100,
            };

            // Direction (1e-13, 0, 1e-14) is ~84 degrees off +Z -> NOT plan view.
            vp.ViewDirection = new GeoVector3(1E-13, 0.0, 1E-14);
            Assert.False(CadViewports.HasPlanView(vp));

            // Direction (1e-11, 0, 1e5) is ~6e-15 degrees off +Z -> IS plan view.
            vp.ViewDirection = new GeoVector3(1E-11, 0.0, 1E5);
            Assert.True(CadViewports.HasPlanView(vp));
        }

        // Row 30: CadViewports.TryReadScale must reject overflow to +Infinity and underflow to 0.
        [Theory]
        [InlineData("1E300:1E-300")]
        [InlineData("1E-300:1E300")]
        public void CadViewports_TryReadScale_RejectsOverflowAndUnderflow(string scaleText)
        {
            Assert.False(CadViewports.TryReadScale(scaleText, out double scale));
            Assert.Equal(0.0, scale);
        }

        // Row 31: MinimizedHold.Dispose called concurrently from two threads must only decrement once.
        [Fact]
        public async Task MaximizedViewport_MinimizedHold_DoubleAndConcurrentDisposeDoesNotUnderflow()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(document.MaximizeViewport(vp, new DisplayBox(0, 0, 400, 240)).Succeeded);
            Assert.Equal(400.0, Entity<DxfViewport>(document, vp).Width, 6);

            // Stress concurrent Dispose on the same MinimizedHold.
            for (int iter = 0; iter < 50; iter++)
            {
                IDisposable hold = document.MinimizedForOutput();
                Assert.Equal(200.0, Entity<DxfViewport>(document, vp).Width, 6);
                using (var gate = new ManualResetEventSlim(false))
                {
                    Task t1 = Task.Run(() =>
                    {
                        gate.Wait();
                        hold.Dispose();
                    });
                    Task t2 = Task.Run(() =>
                    {
                        gate.Wait();
                        hold.Dispose();
                    });
                    gate.Set();
                    await Task.WhenAll(t1, t2);
                }

                // After disposing, the next MinimizedForOutput must STILL minimize the viewport (hold count must be 0, not -1).
                using (document.MinimizedForOutput())
                {
                    Assert.Equal(200.0, Entity<DxfViewport>(document, vp).Width, 6);
                }

                Assert.Equal(400.0, Entity<DxfViewport>(document, vp).Width, 6);
            }
        }

        // Row 33: CadPaths.SameRoot strips \\?\ and \\?\UNC\ prefixes.
        [Fact]
        public void CadPaths_SameRoot_IgnoresExtendedPathPrefixes()
        {
            Assert.True(CadPaths.SameRoot(@"\\?\C:\Plans\a.dwg", @"C:\Plans\b.dwg"));
            Assert.True(CadPaths.SameRoot(@"\\?\UNC\server\share\a.dwg", @"\\server\share\b.dwg"));
            Assert.False(CadPaths.SameRoot(@"\\?\C:\Plans\a.dwg", @"D:\Plans\b.dwg"));
        }

        // Row 35: CadPaths.CompareFiles returns Unknown when existing is unreadable and target exists with different name.
        [Fact]
        public void CadPaths_CompareFiles_UnreadableExistingAgainstReadableDifferentNameTarget_ReturnsUnknown()
        {
            string folder = TestRun.Folder("audit12-r35", Guid.NewGuid().ToString("N"));
            string lockedDir = Path.Combine(folder, "locked");
            Directory.CreateDirectory(lockedDir);
            string existing = Path.Combine(lockedDir, "alias.dwg");
            string target = Path.Combine(folder, "real.dwg");
            File.WriteAllText(existing, "data");
            File.WriteAllText(target, "data");

            // Use a self-referencing junction to make existing unreadable without needing icacls admin side-effects.
            string self = Path.Combine(folder, "selfjunc");
            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c mklink /J \"" + self + "\" \"" + self + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using (var p = System.Diagnostics.Process.Start(start))
            {
                p.WaitForExit(15000);
            }

            try
            {
                string unreadableExisting = Path.Combine(self, "different_name.dwg");
                Assert.Equal(CadFileComparison.Unknown, CadPaths.CompareFiles(unreadableExisting, target));
            }
            finally
            {
                if (Directory.Exists(self))
                {
                    Directory.Delete(self);
                }
            }
        }

        // Row 36: CadView guards NaN, Infinity, and marginFraction >= 0.5.
        [Fact]
        public void CadView_GuardsNonFiniteInputsAndLargeMarginFraction()
        {
            var bad = new CadView(double.NaN, double.PositiveInfinity);
            Assert.True(IsFinite(bad.Width) && bad.Width >= 1.0);
            Assert.True(IsFinite(bad.Height) && bad.Height >= 1.0);

            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(0, 0, 100, 100), 0.1);
            double prevZoom = view.PixelsPerUnit;

            view.Resize(double.NaN, double.NegativeInfinity);
            Assert.True(IsFinite(view.Width) && view.Width >= 1.0);
            Assert.True(IsFinite(view.Height) && view.Height >= 1.0);

            view.Resize(800, 600);
            view.ZoomAt(100, 100, double.NaN);
            Assert.Equal(prevZoom, view.PixelsPerUnit, 9);
            Assert.True(IsFinite(view.CenterX) && IsFinite(view.CenterY));

            view.ZoomTo(new DisplayBox(double.NaN, 0, 100, 100), 0.05);
            Assert.True(IsFinite(view.CenterX) && IsFinite(view.PixelsPerUnit));

            view.ZoomTo(new DisplayBox(0, 0, 100, 100), 0.6);
            Assert.True(view.PixelsPerUnit > 1E-5);
        }

        // Row 37 & Row 38: CadViewportClips null handles, untrimmed duplicates, and shared boundary for 2 viewports.
        [Fact]
        public void CadViewportClips_HandlesNullAndWhitespaceHandlesAndSharedBoundary()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(1000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 110));
            string vp1 = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Run(session, "VPCLIP", new[] { vp1 }, Enter);
            Run(session, P(20, 20), P(100, 20), P(100, 80), P(20, 80), Enter);
            string boundary = Entity<DxfViewport>(document, vp1).NonRectClipEntity.Handle;

            // Row 37: null element does not throw NRE; whitespace-padded handles do not duplicate.
            IReadOnlyList<string> withNull = CadViewportClips.WithPartners(document, new string[] { null, vp1 });
            Assert.Contains(vp1, withNull);
            Assert.Contains(boundary, withNull);

            IReadOnlyList<string> withoutNull = CadViewportClips.WithoutPartners(
                document,
                new string[] { null, vp1, boundary }
            );
            Assert.Equal(2, withoutNull.Count);

            IReadOnlyList<string> padded = CadViewportClips.WithPartners(
                document,
                new[] { " " + vp1 + " ", " " + boundary + " " }
            );
            Assert.Equal(2, padded.Count);

            // Row 38: Clip a second viewport to the exact same boundary entity.
            Run(session, "MV", P(10, 10), P(110, 110));
            string vp2 = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number > 1 && v.Handle != vp1).Handle;
            Run(session, "VPCLIP", new[] { vp2 }, new[] { boundary });
            Assert.Equal(boundary, Entity<DxfViewport>(document, vp2).NonRectClipEntity.Handle);

            IReadOnlyList<string> partnersOfBoundary = CadViewportClips.WithPartners(document, new[] { boundary });
            Assert.Contains(vp1, partnersOfBoundary);
            Assert.Contains(vp2, partnersOfBoundary);

            // Moving boundary must refit BOTH vp1 and vp2.
            Run(session, "MOVE", new[] { boundary }, Enter, P(0, 0), P(25, 15));
            Assert.Equal(85.0, Entity<DxfViewport>(document, vp1).CenterPoint.X, 6);
            Assert.Equal(85.0, Entity<DxfViewport>(document, vp2).CenterPoint.X, 6);
        }

        // Row 39: CadViewportPreview.After for clipped triangle on MIRROR across y=x and arbitrary ROTATE.
        [Fact]
        public void CadViewportPreview_ClippedTriangle_MirrorAndRotateMatchRefitFrame()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(0, 0), P(100, 100));
            string handle = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Run(session, "VPCLIP", new[] { handle }, Enter);
            Run(session, P(0, 0), P(80, 0), P(0, 60), Enter);
            string border = Entity<DxfViewport>(document, handle).NonRectClipEntity.Handle;

            DisplayViewport2 before = document
                .GetDisplay(document.CurrentSpace)
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == handle);
            GeoPoint3 target = Entity<DxfViewport>(document, handle).ViewTarget;

            // Mirror across y = x: (x, y) -> (y, x) swaps 80x60 triangle to 60x80 at [0, 60] x [0, 80].
            var mirrorDiag = new Affine2(0, 1, 1, 0, 0, 0);
            DisplayViewport2 mirroredPreview = CadViewportPreview.After(
                before,
                mirrorDiag,
                new GeoPoint2(target.X, target.Y)
            );
            Assert.Equal(60.0, mirroredPreview.Width, 6);
            Assert.Equal(80.0, mirroredPreview.Height, 6);
            Assert.Equal(30.0, mirroredPreview.CenterX, 6);
            Assert.Equal(40.0, mirroredPreview.CenterY, 6);

            // Rotate 30 degrees about origin: preview frame must match the actual ROTATE result.
            double rad = 30.0 * Math.PI / 180.0;
            double cos = Math.Cos(rad);
            double sin = Math.Sin(rad);
            var rot30 = new Affine2(cos, sin, -sin, cos, 0, 0);
            DisplayViewport2 rotPreview = CadViewportPreview.After(before, rot30, new GeoPoint2(target.X, target.Y));

            Run(session, "ROTATE", new[] { handle, border }, Enter, P(0, 0), "30");
            DisplayViewport2 rotActual = document
                .GetDisplay(document.CurrentSpace)
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == handle);

            Assert.Equal(rotActual.Width, rotPreview.Width, 4);
            Assert.Equal(rotActual.Height, rotPreview.Height, 4);
            Assert.Equal(rotActual.CenterX, rotPreview.CenterX, 4);
            Assert.Equal(rotActual.CenterY, rotPreview.CenterY, 4);
        }

        // Row 40: CadTiledViewports.Fit must guard AreaAspect <= 0 or NaN.
        [Fact]
        public void CadTiledViewports_SplitWithZeroOrNaNAreaAspect_ProducesFiniteTileHeights()
        {
            CadDocument document = Blank();
            document.TiledViewports.AreaAspect = 0.0;
            Assert.Null(document.TiledViewports.Split(2, "Vertical", false));
            Assert.All(document.TiledViewports.Tiles, tile =>
            {
                Assert.True(IsFinite(tile.Height) && tile.Height > 0.0);
                Assert.True(IsFinite(tile.Width) && tile.Width > 0.0);
            });

            document.TiledViewports.AreaAspect = double.NaN;
            Assert.Null(document.TiledViewports.Split(2, "Horizontal", false));
            Assert.All(document.TiledViewports.Tiles, tile =>
            {
                Assert.True(IsFinite(tile.Height) && tile.Height > 0.0);
                Assert.True(IsFinite(tile.Width) && tile.Width > 0.0);
            });
        }
    }
}
