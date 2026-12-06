using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>Entities found, counted and grouped in the app, a page at a time.</summary>
    public sealed partial class CadRemoteDocument
    {
        /// <summary>
        /// Finds the entities of a layout that pass the filters of the request, in the app: counts them, groups them and adds up
        /// their lengths or areas where asked, and reads one page of them with their objects and boxes. Only the page and the
        /// numbers cross the pipe, so the answer is as long for a drawing of a million entities as for one of ten, and a drawing of
        /// 232 000 entities is counted by kind in the time the app takes to walk its model space. Use <see cref="CadRemoteFindRequest.Skip"/>
        /// and <see cref="CadRemoteFindRequest.Take"/> (500 at most) to read the rest a page at a time.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A layout of 10 000 entities of which 1 200 are lines, asked for lines with <c>Take = 5</c>, gives a <see cref="CadRemoteFindResult.Total"/>
        /// of 1 200 and five rows. With a <see cref="CadRemoteFindRequest.Box"/> or <see cref="CadRemoteFindRequest.WithBoxes"/> the app asks the
        /// display list of the layout for the boxes, which builds it where the layout has not been drawn yet.
        /// </para>
        /// <para>
        /// Needs an app that announces <c>find</c> in <see cref="CadApplication.Features"/>; an older one refuses the request.
        /// </para>
        /// </remarks>
        /// <param name="request">What to find.</param>
        /// <returns>The count, the groups and the page.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, has no layout of that name, the request is not valid (a take over 500, a group that is not kind, layer, block or color), more than 10 000 groups come of it, or the app does not know the request.</exception>
        public CadRemoteFindResult Find(CadRemoteFindRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            JsonObject answer = Ask(RemoteOps.Find, request.Write);
            JsonArray handles = answer.GetArray("handles");
            JsonArray indexes = answer.GetArray("rowIndex");
            double[] boxes = NumbersOf(answer.GetArray("boxes"));
            var withoutBox = new HashSet<long>();

            foreach (object item in answer.GetArray("noBox"))
            {
                if (item is long row)
                {
                    withoutBox.Add(row);
                }
            }

            Dictionary<string, DxfEntity> objects = request.WithObjects ? ObjectsOfFind(answer, handles) : null;
            var rows = new List<CadRemoteFindRow>(handles.Count);

            for (int i = 0; i < handles.Count; i++)
            {
                string handle = handles[i] as string ?? string.Empty;
                DxfEntity entity = null;
                double[] box = null;

                if (objects != null)
                {
                    objects.TryGetValue(handle, out entity);
                }

                if (request.WithBoxes && !withoutBox.Contains(i) && boxes.Length >= 4 * (i + 1))
                {
                    box = new[] { boxes[4 * i], boxes[4 * i + 1], boxes[4 * i + 2], boxes[4 * i + 3] };
                }

                rows.Add(
                    new CadRemoteFindRow(
                        handle,
                        i < indexes.Count ? JsonObject.ClampInt(JsonObject.ToLong(indexes[i])) : 0,
                        entity,
                        box
                    )
                );
            }

            var groups = new List<CadRemoteFindGroup>();

            foreach (object item in answer.GetArray("groups"))
            {
                JsonObject group = RequireObject(item, "find group");
                groups.Add(
                    new CadRemoteFindGroup(
                        group.GetString("key") ?? string.Empty,
                        group.GetInt("count"),
                        group.GetInt("skipped"),
                        group.GetDouble("sum"),
                        group.GetDouble("min"),
                        group.GetDouble("max")
                    )
                );
            }

            JsonArray extents = answer.GetArray("extents");
            return new CadRemoteFindResult(
                answer.GetInt("total"),
                answer.GetString("layout"),
                groups,
                rows,
                extents.Count == 4 ? NumbersOf(extents) : null
            );
        }

        /// <summary>Reads the objects of the page of a find, once for each handle, by the handle of the app's drawing.</summary>
        private Dictionary<string, DxfEntity> ObjectsOfFind(JsonObject answer, JsonArray handles)
        {
            JsonArray references = answer.GetArray("refs");
            var once = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var uniqueHandles = new JsonArray();
            var uniqueReferences = new JsonArray();

            for (int i = 0; i < handles.Count && i < references.Count; i++)
            {
                if (handles[i] is string handle && references[i] is string reference && once.Add(handle))
                {
                    uniqueHandles.Add(handle);
                    uniqueReferences.Add(reference);
                }
            }

            JsonObject pack = new JsonObject()
                .Set("fragment", answer.GetString("fragment"))
                .Set("handles", uniqueHandles)
                .Set("refs", uniqueReferences)
                .Set("stubs", answer.GetArray("stubs"));
            var byHandle = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in Objects(pack))
            {
                string handle = HandleOf(entity);

                if (handle != null)
                {
                    byHandle[handle] = entity;
                }
            }

            return byHandle;
        }
    }
}
