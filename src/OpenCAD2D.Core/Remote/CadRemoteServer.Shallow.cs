using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// Reading objects and blocks without the blocks they place: an INSERT of a block of 2 000 lines is answered with the INSERT
    /// and a block of its name that holds the attribute definitions, so an answer is as long for a drawing of a hundred blocks as
    /// for one of forty thousand, and a block is read a page at a time.
    /// </summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>The most handles one <c>objectsShallow</c> takes, and the most entities one page of <c>block</c> gives.</summary>
        private const int MostShallow = 500;

        /// <summary>The longest fragment an answer carries, in characters: 64 MiB of text, past which the request is refused.</summary>
        private const int MostFragment = 64 * 1024 * 1024;

        /// <summary>
        /// Reads the objects of some handles as <see cref="Get"/> does, the blocks they place left out (<see cref="Pack"/> with
        /// shallow set), and says which handles had no object.
        /// </summary>
        private static JsonObject ObjectsShallow(CadDocument document, JsonArray handles)
        {
            if (handles.Count > MostShallow)
            {
                throw new Refusal(
                    "objectsShallow takes at most "
                        + MostShallow
                        + " handles at a time; this one has "
                        + handles.Count
                        + "."
                );
            }

            var found = new List<DxfEntity>();
            var missing = new JsonArray();

            foreach (object item in handles)
            {
                DxfEntity entity = item is string handle ? document.FindEntity(handle) : null;

                if (entity != null && !entity.IsErased)
                {
                    found.Add(entity);
                }
                else
                {
                    missing.Add(item as string ?? string.Empty);
                }
            }

            return Bounded(Pack(document, found, true).Set("missing", missing));
        }

        /// <summary>
        /// Gives a block of the drawing as <see cref="Blocks"/> lists it, and a page of its entities: the block with all its
        /// attribute definitions, and the entities that are not attribute definitions from <c>skip</c>, at most <c>take</c> of
        /// them (500 at most), each with the blocks it places left out as <see cref="Pack"/> leaves them. <c>total</c> is the
        /// number of entities that are not attribute definitions, so that a client can ask for the pages; <c>found</c> is false
        /// where the drawing has no such block.
        /// </summary>
        private static JsonObject BlockPage(CadDocument document, JsonObject request)
        {
            string name = request.GetString("name");
            long skip = request.GetLong("skip");
            long take = request.Get("take") == null ? MostShallow : request.GetLong("take");

            if (string.IsNullOrEmpty(name))
            {
                throw new Refusal("The request block needs the name of a block.");
            }

            if (skip < 0 || take < 0 || take > MostShallow)
            {
                throw new Refusal(
                    "The request block takes a skip of nought or more and a take from 0 to " + MostShallow + "."
                );
            }

            CarriedBlock carried = Listed(document, name);

            if (carried == null)
            {
                return new JsonObject().Set("found", false);
            }

            var fragment = new DxfDatabase(RemoteFragment.Version);
            CarryBlocks(fragment, new List<CarriedBlock> { carried });

            if (!fragment.BlockTable.Has(carried.Name))
            {
                return new JsonObject().Set("found", false);
            }

            DxfBlockTableRecord record = fragment.BlockTable[carried.Name];
            List<DxfEntity> others = carried.Block.Where(e => !e.IsErased && !(e is DxfAttributeDefinition)).ToList();
            List<DxfEntity> page = others.Skip((int)Math.Min(skip, int.MaxValue)).Take((int)take).ToList();

            if (page.Count > 0)
            {
                CarryStubs(fragment, carried.Source, page);
                CloneAll(carried.Source, page, record, (k, copy) => { });
            }

            return Bounded(
                new JsonObject()
                    .Set("found", true)
                    .Set("name", carried.Name)
                    .Set("total", (long)others.Count)
                    .Set("fragment", fragment.ToText())
            );
        }

        /// <summary>
        /// Finds the block <see cref="Blocks"/> lists under a name, either case, and not carried yet: a block of the drawing that is
        /// no layout and no block AutoCAD names itself, or one a loaded external reference brings (<c>grid|TAG</c>) that the
        /// drawing holds no record of. Its attribute definitions are what is carried.
        /// </summary>
        private static CarriedBlock Listed(CadDocument document, string name)
        {
            DxfDatabase source = document.Database;

            if (source.BlockTable.Has(name))
            {
                DxfBlockTableRecord block = source.BlockTable[name];

                return block.IsLayout || block.IsAnonymous || block.Name.StartsWith("*", StringComparison.Ordinal)
                    ? null
                    : new CarriedBlock(block, block.Name, source, IsMarkedDependent(block), block.IsResolved, true);
            }

            foreach (CadDependentBlock dependent in CadXrefBlocks.Of(document).Dependents)
            {
                if (string.Equals(dependent.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return new CarriedBlock(dependent.Block, dependent.Name, dependent.Source, true, true, true);
                }
            }

            return null;
        }

        /// <summary>
        /// Gives the small drawing a block of the name of each block an INSERT among the entities places, holding only the attribute
        /// definitions, before the entities are copied: the copy of an INSERT finds the block there and brings none, where it
        /// would bring the drawing's block with every object in it and every block it inserts. A name the drawing has no block
        /// of, and the blocks AutoCAD names itself (<c>*U3</c>, which an INSERT of a dynamic block places) are left to the copy.
        /// </summary>
        private static void CarryStubs(DxfDatabase fragment, DxfDatabase source, IEnumerable<DxfEntity> entities)
        {
            var stubs = new List<CarriedBlock>();
            var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockReference insert in entities.OfType<DxfBlockReference>())
            {
                string name = insert.Name;

                if (
                    !string.IsNullOrEmpty(name)
                    && !name.StartsWith("*", StringComparison.Ordinal)
                    && source.BlockTable.Has(name)
                    && named.Add(name)
                )
                {
                    DxfBlockTableRecord block = source.BlockTable[name];
                    stubs.Add(
                        new CarriedBlock(block, block.Name, source, IsMarkedDependent(block), block.IsResolved, true)
                    );
                }
            }

            if (stubs.Count > 0)
            {
                CarryBlocks(fragment, stubs);
            }
        }

        /// <summary>Refuses an answer whose fragment is past 64 MiB of text, before the message is built and the pipe turns it away.</summary>
        private static JsonObject Bounded(JsonObject answer)
        {
            if (answer.GetString("fragment")?.Length > MostFragment)
            {
                throw new Refusal(
                    "The answer is too large to send in one message: ask for fewer objects, or a smaller page."
                );
            }

            return answer;
        }
    }
}
