using System;

namespace OpenCAD2D.Mcp
{
    /// <summary>The <see cref="CadRenderOptions"/> a <see cref="RenderRequest"/> stands for.</summary>
    internal static class RenderOptions
    {
        /// <summary>The pixels along the width of a picture where the request gives no size: a size a model reads well.</summary>
        public const int DefaultWidth = 1024;

        /// <summary>The colour of a white ground, as 0xRRGGBB.</summary>
        private const int White = 0xFFFFFF;

        /// <summary>
        /// The ground a request's <c>background</c> asks for, as 0xRRGGBB: <c>white</c> (or none given) is white, on which the
        /// renderer draws colour 7 black, as on paper; <c>dark</c> is the ground of the app's own canvas, on which it draws colour 7
        /// white, as the canvas shows it. Letters of either case count the same.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown for any other word.</exception>
        public static int Ground(string background)
        {
            if (
                string.IsNullOrEmpty(background)
                || string.Equals(background, "white", StringComparison.OrdinalIgnoreCase)
            )
            {
                return White;
            }

            if (string.Equals(background, "dark", StringComparison.OrdinalIgnoreCase))
            {
                return new GlobalSettings().CanvasBackground;
            }

            throw new ArgumentException(
                "The background is white or dark, not "
                    + background
                    + ": white draws as on paper, dark as the app's canvas does."
            );
        }

        /// <summary>
        /// Whether a request's <c>text</c> asks for every text in its letters: <c>canvas</c> (or none given) is the canvas's level of
        /// detail, where a text under 5 pixels high is a solid bar; <c>full</c> draws every text in its letters however small.
        /// Letters of either case count the same.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown for any other word.</exception>
        public static bool EveryText(string text)
        {
            if (string.IsNullOrEmpty(text) || string.Equals(text, "canvas", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.Equals(text, "full", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            throw new ArgumentException(
                "The text is canvas or full, not "
                    + text
                    + ": canvas draws a text under 5 pixels high as a bar, as the app's canvas does, full draws every text in its letters."
            );
        }

        /// <summary>Makes the options: the ground asked for (white by default, so that colour 7 is drawn black, as on paper), the layout and the part asked for.</summary>
        public static CadRenderOptions Of(RenderRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var options = new CadRenderOptions
            {
                Layout = string.IsNullOrEmpty(request.Layout) ? "Model" : request.Layout,
                Width = request.Width,
                Height = request.Height,
                Dpi = request.Dpi > 0.0 ? request.Dpi : 96.0,
                Background = Ground(request.Background),
                EveryTextInLetters = EveryText(request.Text),
                PlotPreview = request.PlotPreview,
                PlotStyle = request.PlotStyle,
            };

            if (request.Width == 0 && request.Height == 0 && request.Dpi <= 0.0)
            {
                options.Width = DefaultWidth;
            }

            if (request.Box != null)
            {
                options.Box = new DisplayBox(request.Box[0], request.Box[1], request.Box[2], request.Box[3]);
            }

            return options;
        }
    }
}
