using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>Reading objects: by handle, by filter, and the packing of them into the small drawing they travel in.</summary>
    public sealed partial class CadRemoteServer
    {
        private JsonObject Get(CadDocument document, JsonArray handles)
        {
            var entities = new List<DxfEntity>();

            foreach (object item in handles)
            {
                DxfEntity entity = item is string handle ? document.FindEntity(handle) : null;

                if (entity != null && !entity.IsErased)
                {
                    entities.Add(entity);
                }
            }

            return Pack(document, entities);
        }

        private JsonObject Query(CadDocument document, JsonObject request)
        {
            Type kind = null;
            string kindName = request.GetString("kind");

            if (kindName != null)
            {
                kind = typeof(DxfEntity).Assembly.GetType(kindName);

                if (kind == null || !typeof(DxfEntity).IsAssignableFrom(kind))
                {
                    throw new Refusal(kindName + " is not a kind of object the drawing holds.");
                }
            }

            string layer = request.GetString("layer");
            string layout = request.GetString("layout");
            IEnumerable<CadSpace> spaces = document.Spaces.Where(s => !s.IsBlockEditor);

            if (layout != null)
            {
                spaces = spaces.Where(s => string.Equals(s.Name, layout, StringComparison.OrdinalIgnoreCase));

                if (!spaces.Any())
                {
                    throw new Refusal("The drawing " + document.Title + " has no layout named " + layout + ".");
                }
            }

            var found = new List<DxfEntity>();

            foreach (CadSpace space in spaces)
            {
                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        !entity.IsErased
                        && (kind == null || kind.IsInstanceOfType(entity))
                        && (layer == null || string.Equals(entity.Layer, layer, StringComparison.OrdinalIgnoreCase))
                    )
                    {
                        found.Add(entity);
                    }
                }
            }

            return Pack(document, found);
        }

        /// <summary>
        /// Puts the objects into a small drawing, each with the layers, styles and blocks it needs: the DXF text, and for each
        /// object that could be put in, its handle in the drawing and its handle in the small drawing, which the client reads
        /// the object by. An object that cannot be copied (a record that follows another, as an ATTRIB) is left out. With
        /// <paramref name="shallow"/> the named blocks the INSERTs place come as a block of the same name holding only its attribute
        /// definitions (their names are in <c>stubs</c>), so the answer does not grow with those blocks; a viewport, which only a layout
        /// holds, is put into the paper space of the small drawing. Still carried whole: an anonymous block an INSERT places (the *U of
        /// an associative array or of a dynamic block, a dimension's *D), a dynamic block's definition, which keeps its INSERT dynamic,
        /// and what other objects bring (the blocks of a multileader or a table, a dimension's arrowheads); the named blocks the first
        /// two insert are stubbed in turn, and more than 100 000 objects in those two refuse the request. See <see cref="CarryStubs"/>.
        /// </summary>
        private static JsonObject Pack(CadDocument document, IReadOnlyList<DxfEntity> entities, bool shallow = false)
        {
            var handles = new JsonArray();
            var references = new JsonArray();

            if (entities.Count == 0)
            {
                return new JsonObject().Set("handles", handles).Set("refs", references);
            }

            var fragment = new DxfDatabase(RemoteFragment.Version);
            var copies = new DxfEntity[entities.Count];

            List<string> stubs = null;

            if (shallow)
            {
                stubs = CarryStubs(fragment, document.Database, entities);
            }

            // A viewport goes into the paper space of the small drawing, every other object into its model space.
            foreach (DxfBlockTableRecord owner in new[] { fragment.ModelSpace, fragment.PaperSpace })
            {
                var indexes = new List<int>();

                for (int i = 0; i < entities.Count; i++)
                {
                    if (
                        ReferenceEquals(
                            shallow && entities[i] is DxfViewport ? fragment.PaperSpace : fragment.ModelSpace,
                            owner
                        )
                    )
                    {
                        indexes.Add(i);
                    }
                }

                if (indexes.Count > 0)
                {
                    CloneAll(document.Database, indexes.Select(i => entities[i]).ToList(), owner, (k, copy) =>
                    {
                        copies[indexes[k]] = copy;
                        CadTableRecords.NameStyle(document.Database, entities[indexes[k]], copy, fragment);
                    });
                }
            }

            // The library refuses a linetype, text style or dimension style the object's own file has no record of, so a client that
            // sets one the drawing has (but this object does not use) on an object it read would be refused: every one of the drawing
            // is named in the small drawing, as a record of that name alone, as a client names one for a commit (the app keeps its own).
            foreach (DxfLinetypeTableRecord linetype in document.Database.LinetypeTable)
            {
                if (!string.IsNullOrEmpty(linetype.Name) && !fragment.LinetypeTable.Has(linetype.Name))
                {
                    fragment.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = linetype.Name });
                }
            }

            foreach (DxfTextStyleTableRecord style in document.Database.TextStyleTable)
            {
                if (!string.IsNullOrEmpty(style.Name) && !fragment.TextStyleTable.Has(style.Name))
                {
                    fragment.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = style.Name });
                }
            }

            foreach (DxfDimStyleTableRecord style in document.Database.DimStyleTable)
            {
                if (!string.IsNullOrEmpty(style.Name) && !fragment.DimStyleTable.Has(style.Name))
                {
                    fragment.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = style.Name });
                }
            }

            for (int i = 0; i < entities.Count; i++)
            {
                if (copies[i] != null)
                {
                    Note(entities[i], copies[i], handles, references);
                }
            }

            JsonObject answer = new JsonObject()
                .Set("fragment", fragment.ToText())
                .Set("handles", handles)
                .Set("refs", references);
            return stubs == null ? answer : answer.Set("stubs", new JsonArray(stubs.Cast<object>()));
        }

        /// <summary>
        /// Copies entities of the drawing into a block of the small drawing together; where the library refuses the set, one by one,
        /// leaving out the ones it refuses. <paramref name="made"/> is told each copy, with the index of its entity among those
        /// given, as soon as it is made.
        /// </summary>
        private static void CloneAll(
            DxfDatabase source,
            IReadOnlyList<DxfEntity> entities,
            DxfBlockTableRecord owner,
            Action<int, DxfEntity> made
        )
        {
            IReadOnlyList<DxfEntity> copies = null;

            try
            {
                copies = source.WblockCloneObjects(entities, owner);
            }
            catch (ArgumentException ex)
            {
                GeometryHelperLog.Debug("CadRemoteServer: the objects were copied one by one: " + ex.Message);
            }

            if (copies != null)
            {
                for (int i = 0; i < entities.Count; i++)
                {
                    made(i, copies[i]);
                }
            }
            else
            {
                for (int i = 0; i < entities.Count; i++)
                {
                    try
                    {
                        DxfEntity single = source.WblockCloneObjects(new[] { entities[i] }, owner)[0];
                        made(i, single);
                    }
                    catch (ArgumentException ex)
                    {
                        GeometryHelperLog.Debug("CadRemoteServer: " + entities[i] + " was left out: " + ex.Message);
                    }
                }
            }
        }

        private static void Note(DxfEntity original, DxfEntity copy, JsonArray handles, JsonArray references)
        {
            if (!string.IsNullOrEmpty(copy.Handle) && !copy.IsErased && !string.IsNullOrEmpty(original.Handle))
            {
                handles.Add(original.Handle);
                references.Add(copy.Handle);
            }
        }
    }
}
