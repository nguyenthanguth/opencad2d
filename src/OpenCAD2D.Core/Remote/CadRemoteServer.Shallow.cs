using System;
using System.Collections.Generic;
using System.Globalization;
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

        /// <summary>The most objects the blocks an answer carries whole (anonymous blocks, dynamic definitions) may hold between them.</summary>
        private const int MostWholeEntities = 100000;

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

        /// <summary>The document whose dynamic fragment is bounded by <see cref="s_limitedTo"/> instead of <see cref="MostFragment"/>: a hook for tests, so that a block too big for the answer need not be 64 MiB.</summary>
        internal static CadDocument s_limitedDocument;

        /// <summary>The bound of <see cref="s_limitedDocument"/>, in bytes.</summary>
        internal static int s_limitedTo;

        /// <summary>
        /// Gives a block of the drawing as <see cref="Blocks"/> lists it, and a page of its entities: the block with all its
        /// attribute definitions, and the entities that are not attribute definitions from <c>skip</c>, at most <c>take</c> of
        /// them (500 at most), each with the blocks it places left out as <see cref="Pack"/> leaves them. <c>total</c> is the
        /// number of entities that are not attribute definitions, so that a client can ask for the pages; <c>found</c> is false
        /// where the drawing has no such block. With <c>dynamic</c> set, a dynamic block is also given whole as <c>dynamicFragment</c>,
        /// left out where it does not fit what is left of the answer's bound.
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

            JsonObject answer = new JsonObject()
                .Set("found", true)
                .Set("name", carried.Name)
                .Set("total", (long)others.Count)
                .Set("fragment", fragment.ToText());

            // A dynamic block is also given whole, in a small drawing of its own, where the request asks for it (<c>dynamic</c>):
            // what makes it dynamic names its entities, which the page does not hold all of, and a client that pages through a
            // block does not want the whole block with each page. It is left out where it would not fit what the answer may hold.
            if (request.GetBool("dynamic"))
            {
                DxfDatabase whole = DynamicWhole(carried);
                string text = whole?.ToText();
                long room =
                    (document == s_limitedDocument ? s_limitedTo : MostFragment)
                    - Utf8Length(answer.GetString("fragment"), MostFragment);

                if (text != null && room > 0 && Utf8Length(text, (int)room) <= room)
                {
                    answer.Set("dynamicFragment", text);
                }
            }

            return Bounded(answer);
        }

        /// <summary>
        /// A small drawing that holds a dynamic block whole, with its parameters and actions, as <see cref="CarryBlocks(DxfDatabase, List{CarriedBlock})"/> carries
        /// it; null where the block is not dynamic or the answer could not hold it: a block of more than
        /// <see cref="MostWholeEntities"/> objects is not carried whole.
        /// </summary>
        private static DxfDatabase DynamicWhole(CarriedBlock carried)
        {
            DxfBlockTableRecord block = carried.Block;

            if (!block.IsDynamicBlock || block.IsFromExternalReference || block.IsFromOverlayReference)
            {
                return null;
            }

            List<DxfEntity> entities = block.Where(e => !e.IsErased).ToList();

            if (entities.Count > MostWholeEntities)
            {
                return null;
            }

            var whole = new DxfDatabase(RemoteFragment.Version);

            try
            {
                CarryStubs(whole, carried.Source, entities);
            }
            catch (Refusal)
            {
                return null;
            }

            CarryBlocks(
                whole,
                new List<CarriedBlock>
                {
                    new CarriedBlock(block, carried.Name, carried.Source, carried.Dependent, carried.Resolved),
                }
            );
            return whole.BlockTable.Has(carried.Name) ? whole : null;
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
        /// Gives the small drawing a block of the name of each named block the INSERTs among the entities place, holding only the
        /// attribute definitions, before the entities are copied: the copy of an INSERT finds the block there and brings none, where
        /// it would bring the drawing's block with every object in it and every block it inserts.
        /// </summary>
        /// <remarks>
        /// Some blocks still come whole, because what an INSERT of them is cannot be cut: an anonymous block (<c>*U3</c> of an
        /// associative array or a dynamic block, <c>*D4</c>), and a dynamic block's own definition, which makes the INSERT of it
        /// dynamic. The named blocks those insert are stubbed in turn, so an array of an INSERT of a block of 2 000 lines answers
        /// the array's twelve INSERTs and the block's attribute definitions, not 2 000 lines; but the objects an anonymous block holds
        /// itself, and those of a dynamic definition, are carried. The work is bounded before anything is built: more than
        /// <see cref="MostWholeEntities"/> objects in the blocks carried whole refuses the request. A named block the INSERT of a
        /// dynamic block or of a dynamic definition places is not stubbed where that definition is carried whole in the same request.
        /// </remarks>
        /// <returns>The names of the blocks made as stubs, in the order they were met.</returns>
        /// <exception cref="Refusal">Thrown when the blocks to be carried whole hold too many objects.</exception>
        private static List<string> CarryStubs(
            DxfDatabase fragment,
            DxfDatabase source,
            IEnumerable<DxfEntity> entities
        )
        {
            var candidates = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var whole = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Queue<DxfBlockReference>(entities.OfType<DxfBlockReference>());
            int carried = 0;

            while (pending.Count > 0)
            {
                DxfBlockReference insert = pending.Dequeue();
                string name = insert.Name;
                var walk = new List<string>();

                if (CadDynamicBlocks.IsDynamic(insert))
                {
                    walk.Add(CadDynamicBlocks.NameOf(insert));
                }

                if (!string.IsNullOrEmpty(name) && name.StartsWith("*", StringComparison.Ordinal))
                {
                    walk.Add(name);
                }
                else if (!string.IsNullOrEmpty(name) && seen.Add(name))
                {
                    candidates.Add(name);
                }

                foreach (string block in walk)
                {
                    if (string.IsNullOrEmpty(block) || !source.BlockTable.Has(block) || !whole.Add(block))
                    {
                        continue;
                    }

                    foreach (DxfEntity inside in source.BlockTable[block])
                    {
                        if (inside.IsErased)
                        {
                            continue;
                        }

                        if (++carried > MostWholeEntities)
                        {
                            throw new Refusal(
                                "The objects place blocks that hold more than "
                                    + MostWholeEntities.ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ')
                                    + " objects that cannot be left out of the answer (an associative array, a dynamic block): ask for fewer objects, or read the block with the request block."
                            );
                        }

                        if (inside is DxfBlockReference nested)
                        {
                            pending.Enqueue(nested);
                        }
                    }
                }
            }

            var stubs = new List<CarriedBlock>();
            var names = new List<string>();

            foreach (string name in candidates)
            {
                if (source.BlockTable.Has(name) && !whole.Contains(name))
                {
                    DxfBlockTableRecord block = source.BlockTable[name];
                    stubs.Add(
                        new CarriedBlock(block, block.Name, source, IsMarkedDependent(block), block.IsResolved, true)
                    );
                    names.Add(block.Name);
                }
            }

            if (stubs.Count > 0)
            {
                CarryBlocks(fragment, stubs);
            }

            return names;
        }

        /// <summary>Refuses an answer whose fragment is past 64 MiB of UTF-8 text, before the message is built and the pipe turns it away.</summary>
        private static JsonObject Bounded(JsonObject answer)
        {
            string fragment = answer.GetString("fragment");

            if (fragment != null && Utf8Length(fragment, MostFragment) > MostFragment)
            {
                throw new Refusal(
                    "The answer is too large to send in one message: ask for fewer objects, or a smaller page."
                );
            }

            return answer;
        }
    }
}
