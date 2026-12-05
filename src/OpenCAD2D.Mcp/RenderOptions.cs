using System;
using System.Globalization;
using System.Text.Json;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>The <see cref="CadRenderOptions"/> a <see cref="RenderRequest"/> stands for, made by the same rules the app uses for a picture it draws itself (<see cref="CadOutputJobs"/>).</summary>
    internal static class RenderOptions
    {
        /// <summary>The pixels along the width of a picture where the request gives no size: a size a model reads well.</summary>
        public const int DefaultWidth = CadOutputJobs.DefaultWidth;

        /// <summary>
        /// The ground a request's <c>background</c> asks for, as 0xRRGGBB: <c>white</c> (or none given) is white, on which the
        /// renderer draws colour 7 black, as on paper; <c>dark</c> is the ground of the app's own canvas, on which it draws colour 7
        /// white, as the canvas shows it. Letters of either case count the same.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown for any other word.</exception>
        public static int Ground(string background) => CadOutputJobs.Ground(background);

        /// <summary>
        /// Whether a request's <c>text</c> asks for every text in its letters: <c>canvas</c> (or none given) is the canvas's level of
        /// detail, where a text under 5 pixels high is a solid bar; <c>full</c> (or <c>0</c>) draws every text in its letters however small;
        /// any other non-negative finite number sets the pixel-height threshold. Letters of either case count the same.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown for a negative, NaN, infinite or unrecognised value.</exception>
        public static bool EveryText(string text) => CadOutputJobs.EveryText(text);

        /// <summary>
        /// Normalises and validates a tool's <c>text</c> argument (null, <c>canvas</c>, <c>full</c>, or a non-negative finite number
        /// passed as a JSON number or string) through <see cref="CadOutputJobs.SmallTextPixels"/>.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown for a negative, NaN, infinite or unrecognised value.</exception>
        public static string TextValue(JsonElement? text)
        {
            if (!text.HasValue || text.Value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (text.Value.ValueKind == JsonValueKind.String)
            {
                string value = text.Value.GetString();
                CadOutputJobs.SmallTextPixels(value);
                return value;
            }

            if (text.Value.ValueKind == JsonValueKind.Number)
            {
                string raw = text.Value.TryGetDouble(out double pixels)
                    ? (pixels == 0.0 ? "0" : pixels.ToString("R", CultureInfo.InvariantCulture))
                    : text.Value.GetRawText();
                CadOutputJobs.SmallTextPixels(raw);
                return raw;
            }

            CadOutputJobs.SmallTextPixels(text.Value.GetRawText());
            return null;
        }

        /// <summary>Makes the options: the ground asked for (white by default, so that colour 7 is drawn black, as on paper), the layout and the part asked for.</summary>
        public static CadRenderOptions Of(RenderRequest request) => CadOutputJobs.OptionsOf(Remote(request));

        /// <summary>The request as the app is sent it, for a picture it draws itself.</summary>
        public static CadRemoteRenderRequest Remote(RenderRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            return new CadRemoteRenderRequest
            {
                Layout = request.Layout,
                Box = request.Box,
                Width = request.Width,
                Height = request.Height,
                Dpi = request.Dpi,
                Background = request.Background,
                Text = request.Text,
                PlotPreview = request.PlotPreview,
                PlotStyle = request.PlotStyle,
            };
        }
    }
}
