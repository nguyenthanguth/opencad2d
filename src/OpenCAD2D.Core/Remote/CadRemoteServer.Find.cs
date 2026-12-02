using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// Finding entities in the app: the filters, the counts and groups and the page of a layout are worked out here, so only the
    /// page crosses the pipe. The rules are <see cref="CadEntityQuery"/>'s, which the file backend of the MCP server runs too.
    /// </summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>
        /// Answers <c>find</c>: the number of rows that pass (<c>total</c>), the groups, and the page with its handles, boxes and
        /// objects, the blocks the objects place left out as <see cref="ObjectsShallow"/> leaves them.
        /// </summary>
        private static JsonObject FindRows(CadDocument document, JsonObject request)
        {
            CadRemoteFindRequest find = FindRequestOf(request);
            CadRemoteFindResult result;

            try
            {
                result = CadEntityQuery.Find(document, find, CadEntityQuery.MostGroups);
            }
            catch (ArgumentException ex)
            {
                throw new Refusal(ex.Message);
            }

            var groups = new JsonArray();

            foreach (CadRemoteFindGroup group in result.Groups)
            {
                JsonObject entry = new JsonObject().Set("key", group.Key).Set("count", (long)group.Count);

                if (find.Measure != null)
                {
                    entry
                        .Set("skipped", (long)group.Skipped)
                        .Set("sum", group.Sum)
                        .Set("min", group.Min)
                        .Set("max", group.Max);
                }

                groups.Add(entry);
            }

            var handles = new JsonArray();
            var indexes = new JsonArray();

            foreach (CadRemoteFindRow row in result.Rows)
            {
                handles.Add(row.Handle);
                indexes.Add((long)row.RowIndex);
            }

            JsonObject answer = new JsonObject()
                .Set("total", (long)result.Total)
                .Set("layout", result.Layout)
                .Set("groups", groups)
                .Set("handles", handles);

            if (find.Rows == "texts")
            {
                answer.Set("rowIndex", indexes);
            }

            if (find.WithBoxes)
            {
                var boxes = new JsonArray();
                var without = new JsonArray();

                for (int i = 0; i < result.Rows.Count; i++)
                {
                    double[] box = result.Rows[i].Box;

                    if (box == null)
                    {
                        without.Add((long)i);
                    }

                    for (int k = 0; k < 4; k++)
                    {
                        boxes.Add(box == null ? 0.0 : box[k]);
                    }
                }

                answer.Set("boxes", boxes).Set("noBox", without);
            }

            if (result.Extents != null)
            {
                answer.Set("extents", new JsonArray(result.Extents.Cast<object>()));
            }

            return find.WithObjects ? Bounded(WithObjects(document, answer, result)) : answer;
        }

        /// <summary>Adds the objects of the page to the answer: the fragment, and for each row the handle of its object in the fragment.</summary>
        private static JsonObject WithObjects(CadDocument document, JsonObject answer, CadRemoteFindResult result)
        {
            var once = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var entities = new List<DxfEntity>();

            foreach (CadRemoteFindRow row in result.Rows)
            {
                if (once.Add(row.Handle))
                {
                    entities.Add(row.Object);
                }
            }

            JsonObject packed = Pack(document, entities, true);
            var references = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            JsonArray from = packed.GetArray("handles");
            JsonArray to = packed.GetArray("refs");

            for (int i = 0; i < from.Count && i < to.Count; i++)
            {
                references[(string)from[i]] = (string)to[i];
            }

            var refs = new JsonArray();

            foreach (CadRemoteFindRow row in result.Rows)
            {
                refs.Add(references.TryGetValue(row.Handle, out string reference) ? reference : string.Empty);
            }

            answer.Set("refs", refs);

            if (packed.Get("fragment") != null)
            {
                answer.Set("fragment", packed.GetString("fragment")).Set("stubs", packed.GetArray("stubs"));
            }

            return answer;
        }

        /// <summary>Reads the members of a <c>find</c> request, each refused in words where it is of the wrong kind.</summary>
        private static CadRemoteFindRequest FindRequestOf(JsonObject request)
        {
            var find = new CadRemoteFindRequest
            {
                Layout = TextMember(request, "layout"),
                Kinds = NamesMember(request, "kinds"),
                Layers = NamesMember(request, "layers"),
                Linetypes = NamesMember(request, "linetypes"),
                Rows = TextMember(request, "rows"),
                Styles = NamesMember(request, "styles"),
                Contains = TextMember(request, "contains"),
                Types = NamesMember(request, "types"),
                GroupBy = TextMember(request, "groupBy"),
                Measure = TextMember(request, "measure"),
                Handles = NamesMember(request, "handles"),
                Like = TextMember(request, "like"),
                Match = NamesMember(request, "match"),
                Selectable = request.GetBool("selectable"),
                Skip = (int)Math.Min(request.GetLong("skip"), int.MaxValue),
                Take = (int)Math.Min(request.GetLong("take"), int.MaxValue),
                WithExtents = request.GetBool("extents"),
            };

            if (request.Get("colors") != null)
            {
                if (!(request.Get("colors") is JsonArray list) || list.Any(c => !(c is long)))
                {
                    throw new Refusal("The member colors has to be a list of whole numbers.");
                }

                find.Colors = list.Select(c => (int)Math.Max(Math.Min((long)c, int.MaxValue), int.MinValue)).ToList();
            }

            if (request.Get("box") != null)
            {
                find.Box = NumbersMember(request, "box", 4, "box is [minX, minY, maxX, maxY], four numbers.");
            }

            foreach (object item in request.GetArray("with"))
            {
                find.WithObjects |= (item as string) == "objects";
                find.WithBoxes |= (item as string) == "boxes";
            }

            return find;
        }
    }
}
