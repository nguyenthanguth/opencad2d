using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>The boxes of the entities as they are drawn and the overlaps of their words, asked from outside.</summary>
    public sealed partial class CadRemoteServer
    {
        // The tolerance of an overlap sent with none: a thousandth of a millimetre, the library's own.
        private static readonly Tolerance Touching = new Tolerance(
            Tolerance.DefaultEqualPoint,
            Tolerance.DefaultEqualVector
        );

        private static JsonObject Bounds(CadDocument document, JsonObject request)
        {
            List<string> handles = NamesMember(request, "handles");
            string layout = TextMember(request, "layout");
            CadBoundsTable table =
                handles != null
                    ? CadSpatial.Bounds(document, handles)
                    : CadSpatial.Bounds(document, SpaceNamed(document, layout));

            // A page of the rows (skip and take) is cut here, so a client that wants five of ten thousand is sent five.
            if (request.Get("take") != null)
            {
                if (request.GetLong("skip") < 0 || request.GetLong("take") < 0)
                {
                    throw new Refusal("The request bounds takes a skip and a take of nought or more.");
                }

                long skip = Math.Min(request.GetLong("skip"), table.Count);
                long take = Math.Min(request.GetLong("take"), table.Count - skip);
                var page = new double[4 * take];
                var names = new string[take];
                Array.Copy(table.Boxes, 4 * skip, page, 0, 4 * take);
                Array.Copy(table.Handles, skip, names, 0, take);
                return new JsonObject()
                    .Set("handles", Strings(names))
                    .Set("boxes", Numbers(page))
                    .Set("total", (long)table.Count);
            }

            return new JsonObject().Set("handles", Strings(table.Handles)).Set("boxes", Numbers(table.Boxes));
        }

        private static JsonObject Overlaps(CadDocument document, JsonObject request)
        {
            var options = new CadOverlapOptions
            {
                Words = NamesMember(request, "words"),
                Over = NamesMember(request, "over"),
                Handles = NamesMember(request, "handles"),
            };
            Tolerance tolerance = ToleranceOf(request);
            string layout = TextMember(request, "layout");
            CadOverlapTable table = CadSpatial.Overlaps(document, SpaceNamed(document, layout), options, tolerance);
            return new JsonObject()
                .Set("words", Strings(table.Words))
                .Set("others", Strings(table.Others))
                .Set("boxes", Numbers(table.Boxes));
        }

        private static JsonArray Strings(string[] items) => new JsonArray(items.Cast<object>());

        private static JsonArray Numbers(double[] items)
        {
            var numbers = new JsonArray { Capacity = items.Length };

            foreach (double item in items)
            {
                numbers.Add(item);
            }

            return numbers;
        }
    }
}
