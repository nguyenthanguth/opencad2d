using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The order the entities of a block are drawn in, as AutoCAD's <c>DrawOrderTable</c> (SORTENTSTABLE).</summary>
    public class DrawOrderTable : DBObject
    {
        internal DrawOrderTable(Database database, ulong handle)
            : base(database, handle) { }

        private DxfDrawOrderTable Table => (DxfDrawOrderTable)Dxf;

        /// <summary>Gets the block the table is of.</summary>
        public ObjectId BlockId => Home.IdOf(Table.Block);

        /// <summary>Gets the entities of the block, the first drawn first.</summary>
        /// <param name="honorSortEntitiesMask">Ignored: the order is the same for every use, as AutoCAD 2021 gives it.</param>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetFullDrawOrder(byte honorSortEntitiesMask)
        {
            var ids = new ObjectIdCollection();

            foreach (DxfEntity entity in Table.GetFullDrawOrder())
            {
                ids.Add(Home.IdOf(entity));
            }

            return ids;
        }

        /// <summary>Gets whether the first entity is drawn before the second.</summary>
        /// <param name="first">An entity of the block.</param>
        /// <param name="second">Another.</param>
        /// <returns>True where it is.</returns>
        public bool FirstEntityIsDrawnBeforeSecond(ObjectId first, ObjectId second)
        {
            List<DxfEntity> order = Table.GetFullDrawOrder().ToList();
            return order.IndexOf(Of(first)) < order.IndexOf(Of(second));
        }

        /// <summary>Draws entities last, in the order they have among themselves.</summary>
        /// <param name="collection">The entities.</param>
        public void MoveToTop(ObjectIdCollection collection)
        {
            List<DxfEntity> moved = Of(collection);
            Reorder(() => Table.MoveToTop(moved));
        }

        /// <summary>Draws entities first, in the order they have among themselves.</summary>
        /// <param name="collection">The entities.</param>
        public void MoveToBottom(ObjectIdCollection collection)
        {
            List<DxfEntity> moved = Of(collection);
            Reorder(() => Table.MoveToBottom(moved));
        }

        /// <summary>Draws entities just after another; nothing where it is one of them.</summary>
        /// <param name="collection">The entities.</param>
        /// <param name="target">The entity they are drawn after.</param>
        public void MoveAbove(ObjectIdCollection collection, ObjectId target)
        {
            List<DxfEntity> moved = Of(collection);
            DxfEntity under = Of(target, ErrorStatus.InvalidKey);

            if (!moved.Contains(under))
            {
                Reorder(() => Table.MoveAbove(moved, under));
            }
        }

        /// <summary>Draws entities just before another; nothing where it is one of them.</summary>
        /// <param name="collection">The entities.</param>
        /// <param name="target">The entity they are drawn before.</param>
        public void MoveBelow(ObjectIdCollection collection, ObjectId target)
        {
            List<DxfEntity> moved = Of(collection);
            DxfEntity over = Of(target, ErrorStatus.InvalidKey);

            if (!moved.Contains(over))
            {
                Reorder(() => Table.MoveBelow(moved, over));
            }
        }

        /// <summary>Gives two entities each other's place.</summary>
        /// <param name="id1">An entity of the block.</param>
        /// <param name="id2">Another.</param>
        public void SwapOrder(ObjectId id1, ObjectId id2)
        {
            DxfEntity one = Of(id1);
            DxfEntity two = Of(id2);
            List<DxfEntity> order = Table.GetFullDrawOrder().ToList();
            int first = order.IndexOf(one);
            int second = order.IndexOf(two);

            if (first == second)
            {
                return;
            }

            if (first > second)
            {
                (first, second) = (second, first);
                (one, two) = (two, one);
            }

            Reorder(() =>
            {
                Table.MoveBelow(new[] { two }, one);

                if (second - first > 1)
                {
                    Table.MoveAbove(new[] { one }, order[second - 1]);
                }
            });
        }

        /// <summary>Draws entities in the order given, in the places they hold now among the others.</summary>
        /// <param name="collection">The entities, the first drawn first.</param>
        public void SetRelativeDrawOrder(ObjectIdCollection collection)
        {
            List<DxfEntity> given = Of(collection);
            List<DxfEntity> order = Table.GetFullDrawOrder().ToList();
            var set = new HashSet<DxfEntity>(given);
            List<DxfEntity> wanted = order.ToList();
            int next = 0;

            for (int i = 0; i < wanted.Count; i++)
            {
                if (set.Contains(wanted[i]))
                {
                    wanted[i] = given[next++];
                }
            }

            Reorder(() =>
            {
                // From the last: what an entity is put under stands where it belongs already.
                for (int i = wanted.Count - 1; i >= 0; i--)
                {
                    if (!set.Contains(wanted[i]))
                    {
                        continue;
                    }

                    if (i == wanted.Count - 1)
                    {
                        Table.MoveToTop(new[] { wanted[i] });
                    }
                    else
                    {
                        Table.MoveBelow(new[] { wanted[i] }, wanted[i + 1]);
                    }
                }
            });
        }

        private void Reorder(Action write)
        {
            RequireWrite();
            Home.Reordered(Table.Block, write);
        }

        // An entity of the block, given by its id.
        private DxfEntity Of(ObjectId id, ErrorStatus erased = ErrorStatus.WasErased)
        {
            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (ReferenceEquals(id.Database, Home) && Home.IsErased(id.Number))
            {
                throw new Exception(erased);
            }

            return
                ReferenceEquals(id.Database, Home)
                && Home.Find(id.Number) is DxfEntity entity
                && ReferenceEquals(entity.Owner, Table.Block)
                ? entity
                : throw new Exception(ErrorStatus.NotInBlock);
        }

        private List<DxfEntity> Of(ObjectIdCollection collection)
        {
            ArgumentNullException.ThrowIfNull(collection);

            if (collection.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            var found = new List<DxfEntity>(collection.Count);
            var seen = new HashSet<ObjectId>();

            foreach (ObjectId id in collection)
            {
                found.Add(seen.Add(id) ? Of(id) : throw new Exception(ErrorStatus.DuplicateKey));
            }

            return found;
        }
    }
}
