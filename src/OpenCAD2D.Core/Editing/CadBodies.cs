using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What an edit command does with the objects the library cannot take where it takes the rest (an extruded, revolved,
    /// lofted or swept surface, a solid with no data of its shape, a mesh, a multiline whose style is gone): it leaves them
    /// as they are, does the others and says which it left. A 3DSOLID, a BODY, a REGION and a plane or NURBS surface go.
    /// </summary>
    internal static class CadBodies
    {
        /// <summary>
        /// Whether an entity can be given a transformation. Only an entity the file keeps as it has it can fail to: every
        /// other is told yes at once. A box of 60 by 40 by 30 goes anywhere and at any one scale; an extruded surface only
        /// stays where it is.
        /// </summary>
        /// <param name="entity">The entity.</param>
        /// <param name="transform">The transformation.</param>
        /// <returns>True when it can.</returns>
        public static bool Goes(DxfEntity entity, GeoTransform3 transform)
        {
            if (!(entity is DxfUnknownEntity))
            {
                return true;
            }

            try
            {
                entity.GetTransformedCopy(transform);
                return true;
            }
            catch (Exception exception)
                when (exception is NotSupportedException || exception is InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>
        /// Copies entities of a drawing into a block of another, leaving out each solid that drawing's version cannot be
        /// given rather than refusing them all, as the library leaves it out of a block inserted; what was left out is said by
        /// the drawing's <see cref="DxfDatabase.CopyWarnings"/>.
        /// </summary>
        /// <param name="from">The drawing the entities are of.</param>
        /// <param name="entities">The entities.</param>
        /// <param name="owner">The block they go into, of the drawing copied into.</param>
        /// <param name="move">What the caller moves the copies by afterwards; null where they stay.</param>
        /// <param name="withParameters">Whether every parameter the expressions of the constraints read comes too, as AutoCAD's
        /// WBLOCK command brings them: a line of d1=Wide*8 takes Wide into the file it is written to.</param>
        /// <param name="brought">What came along beside the copies, constraint dimensions among it, not yet moved.</param>
        /// <returns>The copies of what went.</returns>
        public static IReadOnlyList<DxfEntity> CloneLeavingOut(
            DxfDatabase from,
            IReadOnlyList<DxfEntity> entities,
            DxfBlockTableRecord owner,
            GeoTransform3 move,
            bool withParameters,
            out IReadOnlyList<DxfEntity> brought
        ) => CloneLeavingOut(from, entities, owner, move, withParameters, 0.0, out brought);

        /// <summary>
        /// <see cref="CloneLeavingOut(DxfDatabase, IReadOnlyList{DxfEntity}, DxfBlockTableRecord, GeoTransform3, bool, out IReadOnlyList{DxfEntity})"/>
        /// for a long work of a command, as <see cref="Clone"/> with the same share of its meter.
        /// </summary>
        internal static IReadOnlyList<DxfEntity> CloneLeavingOut(
            DxfDatabase from,
            IReadOnlyList<DxfEntity> entities,
            DxfBlockTableRecord owner,
            GeoTransform3 move,
            bool withParameters,
            double share,
            out IReadOnlyList<DxfEntity> brought
        )
        {
            DxfFile into = owner.File;
            DxfFile.CopyLosses begun = into.BeginLosses();
            into.Losses.LeavesGiven = true;
            bool done = false;

            try
            {
                IReadOnlyList<DxfEntity> copies = Clone(
                    from,
                    entities,
                    owner,
                    move,
                    withParameters,
                    share,
                    out brought
                );
                done = true;
                return copies;
            }
            finally
            {
                into.EndLosses(begun, done);
            }
        }

        /// <summary>
        /// Copies entities with their constraints, as <see cref="DxfDatabase.CloneWithConstraints(IEnumerable{DxfEntity}, DxfBlockTableRecord, GeoTransform3, bool, out IReadOnlyList{DxfEntity})"/>
        /// does, stopped by Esc and told on the meter of the work the calling thread runs.
        /// </summary>
        /// <remarks>
        /// The library stops <see cref="DxfDatabase.WblockCloneObjects(IEnumerable{DxfEntity}, DxfBlockTableRecord, IProgress{double}, CancellationToken)"/>
        /// and tells its progress, not the copy with constraints. Where none of the objects is under a 2D constraint the two
        /// copy the same, and the first is used: Esc is heard until it starts writing, about the first 0.4 of its work, and the
        /// meter moves to the end. Where one is, Esc is heard before and after the copy, not within it.
        /// </remarks>
        /// <param name="from">The drawing the entities are of.</param>
        /// <param name="entities">The entities.</param>
        /// <param name="owner">The block they go into.</param>
        /// <param name="move">What the caller moves the copies by afterwards; null where they stay.</param>
        /// <param name="withParameters">Whether every parameter the constraints read comes too.</param>
        /// <param name="share">How far the meter gets as the copy ends, 0 to 1; 0 leaves the meter and the stop out.</param>
        /// <param name="brought">What came along beside the copies.</param>
        /// <returns>The copies, in the order of the entities.</returns>
        /// <exception cref="OperationCanceledException">Thrown when Esc stopped it before anything was written.</exception>
        internal static IReadOnlyList<DxfEntity> Clone(
            DxfDatabase from,
            IReadOnlyList<DxfEntity> entities,
            DxfBlockTableRecord owner,
            GeoTransform3 move,
            bool withParameters,
            double share,
            out IReadOnlyList<DxfEntity> brought
        )
        {
            CadProgressMeter meter = share > 0.0 ? CadProgressMeter.Current : null;
            meter?.ThrowIfCancelled();

            if (meter == null || Constrained(from, entities))
            {
                return from.CloneWithConstraints(entities, owner, move, withParameters, out brought);
            }

            DxfFile into = owner.File;
            IReadOnlyList<DxfEntity> copies;

            // What the copy with constraints tells the drawing copied into, told here as it tells it: the blocks brought keep
            // their constraints in either copy.
            if (move != null)
            {
                into.CopyTransform = move;
                into.MovedBlock = owner.Handle;
            }

            into.CopyParameters = withParameters;

            try
            {
                copies = from.WblockCloneObjects(entities, owner, meter.Part(0.0, share), meter.Token);
            }
            finally
            {
                into.CopyTransform = null;
                into.MovedBlock = null;
                into.CopyParameters = false;
            }

            // What a LEADER's annotation and a clipped viewport's boundary came as, where they were not among the entities.
            var others = new List<DxfEntity>();

            if (!ReferenceEquals(into, from.File))
            {
                var given = new HashSet<string>(entities.Select(e => e.Handle), StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < entities.Count; i++)
                {
                    DxfEntity pointed = Pointed(entities[i]);

                    if (pointed != null && given.Add(pointed.Handle) && Pointed(copies[i]) is DxfEntity made)
                    {
                        others.Add(made);
                    }
                }
            }

            brought = others;
            return copies;
        }

        // What a LEADER or a clipped viewport brings into another drawing, as the library follows it; null for another object.
        private static DxfEntity Pointed(DxfEntity entity)
        {
            DxfEntity pointed =
                entity is DxfLeader leader ? leader.Annotation
                : entity is DxfViewport viewport ? viewport.NonRectClipEntity
                : null;
            return pointed != null && !pointed.IsErased ? pointed : null;
        }

        // Whether an object, or what it brings, is tied to a group of 2D constraints: the reactor to its dependency, as the
        // library finds them.
        private static bool Constrained(DxfDatabase database, IReadOnlyList<DxfEntity> entities)
        {
            DxfFile file = database.File;

            bool Tied(DxfEntity entity)
            {
                foreach (string reactor in entity.GetPersistentReactorIds())
                {
                    if (
                        file.ObjectItem(reactor) is DxfItem item
                        && (item.Type == "ACDBASSOCGEOMDEPENDENCY" || item.Type == "ACDBASSOCDEPENDENCY")
                        && file.ObjectItem(file.OwnerOf(item) ?? string.Empty)?.Type == "ACDBASSOC2DCONSTRAINTGROUP"
                    )
                    {
                        return true;
                    }
                }

                return false;
            }

            return entities.Any(e => Tied(e) || Pointed(e) is DxfEntity pointed && Tied(pointed));
        }

        /// <summary>
        /// The handles of the objects that can be given a transformation, in the order given, and the others said on the
        /// command line: <c>1 object cannot be moved (EXTRUDEDSURFACE 1): it is left as it is.</c>
        /// </summary>
        /// <param name="c">The command.</param>
        /// <param name="handles">The handles of the objects.</param>
        /// <param name="transform">The transformation.</param>
        /// <param name="done">What the command does with them, as <c>moved</c>.</param>
        /// <returns>The handles that go; the list given where all of them do.</returns>
        public static IReadOnlyList<string> Going(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            GeoTransform3 transform,
            string done
        )
        {
            List<string> going = null;
            var left = new List<DxfEntity>();

            for (int i = 0; i < handles.Count; i++)
            {
                DxfEntity entity = c.Document.FindEntity(handles[i]);

                if (entity != null && !Goes(entity, transform))
                {
                    going = going ?? handles.Take(i).ToList();
                    left.Add(entity);
                }
                else
                {
                    going?.Add(handles[i]);
                }
            }

            Say(c, left, done);
            return going ?? handles;
        }

        /// <summary>
        /// Moves the points the tie of a copied dimension or leader keeps (its DIMASSOC) as the copy was moved, as
        /// GeometryHelper's Insert moves them; nothing for another object, or for one tied to nothing.
        /// </summary>
        public static void MoveTie(DxfEntity copy, GeoTransform3 transform)
        {
            if (copy is DxfDimension || copy is DxfLeader)
            {
                DxfDimension.TransformDimAssoc(copy, transform);
            }
        }

        /// <summary>Says which objects a command left as they are (<see cref="Sentence"/>); nothing where it left none.</summary>
        /// <param name="c">The command.</param>
        /// <param name="left">The objects left.</param>
        /// <param name="done">What the command does with objects, as <c>moved</c>.</param>
        /// <param name="out">Whether they are left out of the drawing, as by a paste, and not left in it as they are.</param>
        public static void Say(CadCommandContext c, IReadOnlyCollection<DxfEntity> left, string done, bool @out = false)
        {
            if (left.Count > 0)
            {
                c.Write(Sentence(left, done, @out));
            }
        }

        /// <summary>
        /// What is said of objects left as they are, counted by their kind: <c>2 objects cannot be moved (EXTRUDEDSURFACE 1,
        /// SWEPTSURFACE 1): they are left as they are.</c>
        /// </summary>
        /// <param name="left">The objects left, one or more.</param>
        /// <param name="done">What the command does with objects, as <c>moved</c>.</param>
        /// <param name="out">Whether they are left out of the drawing: <c>it is left out.</c></param>
        /// <returns>The sentence.</returns>
        public static string Sentence(IReadOnlyCollection<DxfEntity> left, string done, bool @out = false)
        {
            var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);

            foreach (DxfEntity entity in left)
            {
                string kind = entity is DxfUnknownEntity unknown ? unknown.DxfName : entity.GetType().Name;
                kinds.TryGetValue(kind, out int count);
                kinds[kind] = count + 1;
            }

            return left.Count.ToString(CultureInfo.InvariantCulture)
                + (left.Count == 1 ? " object" : " objects")
                + " cannot be "
                + done
                + " ("
                + string.Join(
                    ", ",
                    kinds.Select(kind => kind.Key + " " + kind.Value.ToString(CultureInfo.InvariantCulture))
                )
                + (left.Count == 1 ? "): it is left " : "): they are left ")
                + (
                    @out ? "out."
                    : left.Count == 1 ? "as it is."
                    : "as they are."
                );
        }
    }
}
