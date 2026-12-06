using System;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// What part of a space the canvas shows and at what zoom: the point of the drawing at the centre of the canvas and the
    /// pixels one drawing unit takes, and the angle the drawing is turned by on the canvas, nought but through a twisted
    /// viewport. Zooming about the cursor and panning are arithmetic on these numbers, so they are tested here with no window.
    /// </summary>
    public sealed class CadView
    {
        private const double MinZoom = 1E-9;
        private const double MaxZoom = 1E9;

        /// <summary>Makes a view of a canvas of a size, showing the origin at 1 pixel to the unit.</summary>
        /// <param name="width">The width of the canvas in pixels.</param>
        /// <param name="height">The height of the canvas in pixels.</param>
        public CadView(double width, double height)
        {
            Width = ClampDimension(width);
            Height = ClampDimension(height);
            PixelsPerUnit = 1.0;
        }

        private static double ClampDimension(double value) => Guard.IsFinite(value) && value > 1.0 ? value : 1.0;

        /// <summary>Gets the axis-aligned width and height of a rectangle of size <paramref name="width"/> by <paramref name="height"/> turned by <paramref name="twist"/> radians.</summary>
        internal static void RotatedBounds(
            double width,
            double height,
            double twist,
            out double turnedWidth,
            out double turnedHeight
        )
        {
            double cos = Math.Abs(Math.Cos(twist));
            double sin = Math.Abs(Math.Sin(twist));
            turnedWidth = width * cos + height * sin;
            turnedHeight = width * sin + height * cos;
        }

        /// <summary>Gets the width of the canvas in pixels.</summary>
        public double Width { get; private set; }

        /// <summary>Gets the height of the canvas in pixels.</summary>
        public double Height { get; private set; }

        /// <summary>Gets the X of the point of the drawing at the centre of the canvas.</summary>
        public double CenterX { get; private set; }

        /// <summary>Gets the Y of the point of the drawing at the centre of the canvas.</summary>
        public double CenterY { get; private set; }

        /// <summary>Gets the pixels one drawing unit takes.</summary>
        public double PixelsPerUnit { get; private set; }

        /// <summary>
        /// Gets the angle the drawing is turned by on the canvas, in radians, counter-clockwise: nought but for model space seen
        /// through a viewport whose view is twisted, as a viewport twisted by 30 degrees shows the X axis of the world rising
        /// at 30 degrees.
        /// </summary>
        public double Twist { get; private set; }

        /// <summary>Gets the transformation from the drawing to the pixels of the canvas, Y up in the drawing becoming Y down on the screen.</summary>
        public Affine2 DrawingToScreen
        {
            get
            {
                if (Twist == 0.0)
                {
                    return new Affine2(
                        PixelsPerUnit,
                        0.0,
                        0.0,
                        -PixelsPerUnit,
                        Width / 2.0 - CenterX * PixelsPerUnit,
                        Height / 2.0 + CenterY * PixelsPerUnit
                    );
                }

                double cos = Math.Cos(Twist) * PixelsPerUnit;
                double sin = Math.Sin(Twist) * PixelsPerUnit;
                return new Affine2(
                    cos,
                    -sin,
                    -sin,
                    -cos,
                    Width / 2.0 - cos * CenterX + sin * CenterY,
                    Height / 2.0 + sin * CenterX + cos * CenterY
                );
            }
        }

        /// <summary>Gets the box of the drawing the canvas shows: through a twisted viewport the box about the canvas turned.</summary>
        public DisplayBox VisibleBox
        {
            get
            {
                double halfW = Width / 2.0 / PixelsPerUnit;
                double halfH = Height / 2.0 / PixelsPerUnit;

                if (Twist != 0.0)
                {
                    RotatedBounds(halfW, halfH, Twist, out halfW, out halfH);
                }

                return new DisplayBox(CenterX - halfW, CenterY - halfH, CenterX + halfW, CenterY + halfH);
            }
        }

        /// <summary>Changes the size of the canvas, keeping the centre of the view where it is.</summary>
        /// <param name="width">The new width in pixels.</param>
        /// <param name="height">The new height in pixels.</param>
        public void Resize(double width, double height)
        {
            Width = ClampDimension(width);
            Height = ClampDimension(height);
        }

        /// <summary>Gets the point of the drawing under a pixel.</summary>
        /// <param name="px">The X of the pixel.</param>
        /// <param name="py">The Y of the pixel, down from the top.</param>
        /// <param name="x">The X of the drawing point.</param>
        /// <param name="y">The Y of the drawing point.</param>
        public void ScreenToDrawing(double px, double py, out double x, out double y)
        {
            Unturn(
                (px - Width / 2.0) / PixelsPerUnit,
                -(py - Height / 2.0) / PixelsPerUnit,
                out double dx,
                out double dy
            );
            x = CenterX + dx;
            y = CenterY + dy;
        }

        /// <summary>Gets the pixel of a point of the drawing.</summary>
        /// <param name="x">The X of the drawing point.</param>
        /// <param name="y">The Y of the drawing point.</param>
        /// <param name="px">The X of the pixel.</param>
        /// <param name="py">The Y of the pixel, down from the top.</param>
        public void DrawingToPixel(double x, double y, out double px, out double py)
        {
            double dx = x - CenterX;
            double dy = y - CenterY;

            if (Twist != 0.0)
            {
                double cos = Math.Cos(Twist);
                double sin = Math.Sin(Twist);
                double turned = cos * dx - sin * dy;
                dy = sin * dx + cos * dy;
                dx = turned;
            }

            px = Width / 2.0 + dx * PixelsPerUnit;
            py = Height / 2.0 - dy * PixelsPerUnit;
        }

        /// <summary>Pans: moves the drawing under the canvas by a number of pixels, as dragging with the middle button does.</summary>
        /// <param name="dx">Pixels to the right.</param>
        /// <param name="dy">Pixels down.</param>
        public void Pan(double dx, double dy)
        {
            if (!Guard.IsFinite(dx) || !Guard.IsFinite(dy))
            {
                return;
            }

            Unturn(dx / PixelsPerUnit, -dy / PixelsPerUnit, out double mx, out double my);
            double nextX = CenterX - mx;
            double nextY = CenterY - my;

            if (!Guard.IsFinite(nextX) || !Guard.IsFinite(nextY))
            {
                return;
            }

            CenterX = nextX;
            CenterY = nextY;
        }

        /// <summary>Zooms about a pixel: the point of the drawing under it stays under it.</summary>
        /// <param name="px">The X of the pixel.</param>
        /// <param name="py">The Y of the pixel, down from the top.</param>
        /// <param name="factor">The factor by which things grow; 1.2 is one wheel notch in, 1 / 1.2 one out.</param>
        public void ZoomAt(double px, double py, double factor)
        {
            if (!Guard.IsFinite(px) || !Guard.IsFinite(py) || !Guard.IsFinite(factor) || !(factor > 0.0))
            {
                return;
            }

            ScreenToDrawing(px, py, out double x, out double y);
            double nextZoom = Math.Max(MinZoom, Math.Min(MaxZoom, PixelsPerUnit * factor));
            Unturn((px - Width / 2.0) / nextZoom, -(py - Height / 2.0) / nextZoom, out double dx, out double dy);
            double nextX = x - dx;
            double nextY = y - dy;

            if (!Guard.IsFinite(nextX) || !Guard.IsFinite(nextY))
            {
                return;
            }

            PixelsPerUnit = nextZoom;
            CenterX = nextX;
            CenterY = nextY;
        }

        /// <summary>Puts a point of the drawing at the centre at a zoom and a turn, as a view through a viewport is made.</summary>
        internal void Set(double centerX, double centerY, double pixelsPerUnit, double twist = 0.0)
        {
            if (!Guard.IsFinite(centerX) || !Guard.IsFinite(centerY))
            {
                return;
            }

            CenterX = centerX;
            CenterY = centerY;

            if (Guard.IsFinite(pixelsPerUnit) && pixelsPerUnit > 0.0)
            {
                PixelsPerUnit = Math.Max(MinZoom, Math.Min(MaxZoom, pixelsPerUnit));
            }

            Twist = Guard.IsFinite(twist) ? twist : 0.0;
        }

        /// <summary>Shows a box wholly, with a margin, as ZOOM Extents does; through a twisted viewport the box turned.</summary>
        /// <param name="box">The box; an empty box shows the origin at 1 pixel to the unit.</param>
        /// <param name="marginFraction">The margin as a fraction of the canvas, 0.05 for 5 per cent on each side.</param>
        public void ZoomTo(DisplayBox box, double marginFraction = 0.05)
        {
            if (!box.IsFinite)
            {
                CenterX = 0.0;
                CenterY = 0.0;
                PixelsPerUnit = 1.0;
                return;
            }

            double w = Guard.IsFinite(box.Width) ? Math.Max(box.Width, 1E-9) : double.PositiveInfinity;
            double h = Guard.IsFinite(box.Height) ? Math.Max(box.Height, 1E-9) : double.PositiveInfinity;

            if (Twist != 0.0)
            {
                RotatedBounds(w, h, Twist, out w, out h);
            }

            double margin = Guard.IsFinite(marginFraction) ? Math.Max(0.0, Math.Min(0.49, marginFraction)) : 0.05;
            double usable = 1.0 - 2.0 * margin;
            PixelsPerUnit = Math.Max(MinZoom, Math.Min(MaxZoom, Math.Min(Width * usable / w, Height * usable / h)));
            CenterX = box.MidX;
            CenterY = box.MidY;
        }

        /// <summary>
        /// Shows a view given by its centre and its height, as AutoCAD keeps the view of a viewport in a drawing (the VPORT
        /// record's groups 12, 22 and 40): the height of the canvas covers <paramref name="height"/> units, whatever the canvas's
        /// width, so that a canvas twice as wide shows twice the width. The turn of the view is kept.
        /// </summary>
        /// <param name="centerX">The X of the centre of the view.</param>
        /// <param name="centerY">The Y of the centre of the view.</param>
        /// <param name="height">The height of the view in drawing units; one of nought or less shows 1 pixel to the unit.</param>
        public void ZoomToHeight(double centerX, double centerY, double height)
        {
            if (!Guard.IsFinite(centerX) || !Guard.IsFinite(centerY))
            {
                return;
            }

            CenterX = centerX;
            CenterY = centerY;
            PixelsPerUnit =
                Guard.IsFinite(height) && height > 0.0 ? Math.Max(MinZoom, Math.Min(MaxZoom, Height / height)) : 1.0;
        }

        /// <summary>A step along the canvas, X right and Y up, as a step of the drawing: turned back by the twist.</summary>
        private void Unturn(double sx, double sy, out double x, out double y)
        {
            if (Twist == 0.0)
            {
                x = sx;
                y = sy;
                return;
            }

            double cos = Math.Cos(Twist);
            double sin = Math.Sin(Twist);
            x = cos * sx + sin * sy;
            y = -sin * sx + cos * sy;
        }
    }
}
