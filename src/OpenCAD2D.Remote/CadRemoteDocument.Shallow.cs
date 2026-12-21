using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>Objects read with the blocks they place left out, and a block read a page at a time.</summary>
    public sealed partial class CadRemoteDocument
    {
        /// <summary>The most handles one request of the app takes, and the most entities of a block it gives in a page.</summary>
        private const int MostAtATime = 500;

        /// <summary>
        /// Gets whether an edit call (<see cref="Move{T}"/>, <see cref="Copy{T}(IEnumerable{T}, GeometryHelper.Geometry.GeoVector2)"/>, <see cref="Offset(DxfCurve, double, GeometryHelper.Geometry.GeoPoint2)"/>...) asks the app to give the
        /// objects it returns without the blocks of an INSERT, as <see cref="GetObjectsByHandle"/> reads them. Off, as the earlier
        /// versions answered. Only an app that announces <c>objectsShallow</c> in <see cref="CadApplication.Features"/> takes it.
        /// </summary>
        internal bool ShallowAnswers { get; set; }

        /// <summary>Gets whether the app announced a feature in its hello.</summary>
        internal bool AppAnnounces(string feature)
        {
            foreach (string word in _app.Features)
            {
                if (string.Equals(word, feature, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The names of the blocks an answer gives as their attribute definitions alone, <c>stubs</c>; null where it names none.</summary>
        private static HashSet<string> StubsOf(JsonObject answer)
        {
            JsonArray list = answer.GetArray("stubs");

            if (list.Count == 0)
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);

            foreach (object item in list)
            {
                if (item is string name && name.Length > 0)
                {
                    names.Add(name);
                }
            }

            return names;
        }

        /// <summary>
        /// Reads objects by their handles in as few requests as the app takes (500 handles to a request), each with the layers and
        /// styles it needs but not the blocks it places: an INSERT comes with a block of its name that holds only its attribute
        /// definitions, and a viewport, which <see cref="GetObject"/> leaves out, comes as any other object. The answer
        /// does not grow with the size of the drawing's blocks. Use <see cref="GetBlock(string, int, int)"/> for what a block holds.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The objects are copies, as <see cref="GetObject"/> gives them, with the handle in the app's drawing in
        /// <see cref="HandleOf"/>. Needs an app that announces <c>objectsShallow</c> in <see cref="CadApplication.Features"/>; an
        /// older one refuses the request.
        /// </para>
        /// <para>
        /// What is left to attribute definitions is each named block an INSERT places; an anonymous block (a <c>*U</c> of an array or of a
        /// dynamic block) and a dynamic block's definition are carried whole, the named blocks they insert stubbed, and more than 100 000
        /// objects in those refuse the read. An INSERT read this way goes back only into a drawing that has its block: <see cref="Insert"/>
        /// or <see cref="Modify(DxfEntity)"/> of it, committed to a drawing that has no block of that name (another drawing, or this one after the
        /// block was renamed), is refused, because the block there would hold no objects. Read the object with <see cref="GetObject"/> or
        /// <see cref="GetObjects"/> to put it into such a drawing.
        /// </para>
        /// </remarks>
        /// <param name="handles">The handles in the drawing, or the tickets of objects inserted and committed.</param>
        /// <returns>Copies of the objects as they are now, in the order the handles were given; a handle the drawing has no object of is left out.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, a handle is the ticket of an object not committed yet or of a commit that made no object (such as an MTEXT inserted into an R12 drawing), or the app does not know the request.</exception>
        public IReadOnlyList<DxfEntity> GetObjectsByHandle(IEnumerable<string> handles) =>
            ReadByHandles(handles, RemoteOps.ObjectsShallow);

        /// <summary>Reads objects by their handles with the request <paramref name="op"/>, <see cref="MostAtATime"/> to a request, in the order asked.</summary>
        private IReadOnlyList<DxfEntity> ReadByHandles(IEnumerable<string> handles, string op)
        {
            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            var wanted = new List<string>();

            foreach (string handle in handles)
            {
                wanted.Add(Resolve(handle));
            }

            var objects = new List<DxfEntity>();

            for (int from = 0; from < wanted.Count; from += MostAtATime)
            {
                var list = new JsonArray();

                for (int i = from; i < wanted.Count && i < from + MostAtATime; i++)
                {
                    list.Add(wanted[i]);
                }

                objects.AddRange(Objects(Ask(op, request => request.Set("handles", list))));
            }

            return objects;
        }

        /// <summary>
        /// Reads a block of the drawing a page at a time: the block with all its attribute definitions and up to <paramref name="take"/>
        /// of its other entities from <paramref name="skip"/>, in the order the block holds them, a copy in a small drawing of its
        /// own. A block of a hundred thousand entities is read in 200 requests of 500 and none of them grows with the rest of the
        /// drawing. An INSERT among the entities places a block of its name that holds only its attribute definitions.
        /// </summary>
        /// <remarks>
        /// The blocks are those <see cref="Blocks"/> lists: no layout, no block AutoCAD names itself, and the blocks a loaded
        /// external reference brings. Needs an app that announces <c>block</c> in <see cref="CadApplication.Features"/>; an older one
        /// refuses the request.
        /// </remarks>
        /// <param name="name">The name of the block, either case.</param>
        /// <param name="skip">How many entities, not counting attribute definitions, to skip: nought or more.</param>
        /// <param name="take">How many entities to give, from 0 (the attribute definitions only) to 500.</param>
        /// <returns>The block and its page, or null where the drawing has no such block.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the skip is negative or the take is not from 0 to 500.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed or the app does not know the request.</exception>
        public CadRemoteBlockPage GetBlock(string name, int skip, int take) => GetBlock(name, skip, take, false);

        /// <summary>
        /// Reads a block as <see cref="GetBlock(string, int, int)"/> does and, for a dynamic block, gives it whole in
        /// <see cref="CadRemoteBlockPage.Dynamic"/>: its entities, parameters and actions, which a page of its entities cannot hold.
        /// </summary>
        /// <remarks>
        /// The whole block comes with each such request, so ask for it once, with the first page, and not with every page of a block
        /// read in many. It is left out where it would not fit the answer (<see cref="CadRemoteBlockPage.Dynamic"/> is null then),
        /// and an app of a version before this one never sends it.
        /// </remarks>
        /// <param name="name">The name of the block, either case.</param>
        /// <param name="skip">How many entities, not counting attribute definitions, to skip: nought or more.</param>
        /// <param name="take">How many entities to give, from 0 to 500.</param>
        /// <param name="dynamic">True to ask for the dynamic block whole.</param>
        /// <returns>The block and its page, or null where the drawing has no such block.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the skip is negative or the take is not from 0 to 500.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed or the app does not know the request.</exception>
        public CadRemoteBlockPage GetBlock(string name, int skip, int take, bool dynamic)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (skip < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(skip), skip, "The skip is nought or more.");
            }

            if (take < 0 || take > MostAtATime)
            {
                throw new ArgumentOutOfRangeException(nameof(take), take, "The take is from 0 to " + MostAtATime + ".");
            }

            JsonObject answer = Ask(RemoteOps.Block, request =>
            {
                request.Set("name", name).Set("skip", (long)skip).Set("take", (long)take);

                if (dynamic)
                {
                    request.Set("dynamic", true);
                }
            });

            if (!answer.GetBool("found"))
            {
                return null;
            }

            DxfDatabase fragment = ParseFragment(answer);
            string blockName = RequireString(answer.Get("name"), "block name");

            if (!fragment.BlockTable.Has(blockName))
            {
                throw new CadRemoteException("The app's fragment does not contain block '" + blockName + "'.");
            }

            DxfBlockTableRecord whole = null;

            if (answer.GetString("dynamicFragment") != null)
            {
                DxfDatabase wholeDatabase = ParseFragment(answer, "dynamicFragment");
                whole = wholeDatabase.BlockTable.Has(blockName) ? wholeDatabase.BlockTable[blockName] : null;
            }

            return new CadRemoteBlockPage(
                fragment.BlockTable[blockName],
                answer.GetInt("total"),
                skip,
                fragment,
                whole
            );
        }
    }
}
