using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // What stands between a command and the object it changes, lists, snaps to or shows the grips of: a tool's overrules
    // (OpenCAD2D.Mgd). While nothing overrules, Current is null and every command works on the object itself. Each member
    // is given what the app does of its own, which it runs where no overrule takes the object and where the overrule's base
    // asks for it.
    internal abstract class CadObjectOverrules
    {
        private static volatile CadObjectOverrules s_current;

        [ThreadStatic]
        private static CadEditScope t_writing;

        /// <summary>Gets what overrules now; null where nothing does.</summary>
        internal static CadObjectOverrules Current => s_current;

        /// <summary>Gets or sets the edit that writes while an overrule is asked: what the tool writes beside is recorded in it.</summary>
        internal static CadEditScope Writing
        {
            get => t_writing;
            set => t_writing = value;
        }

        /// <summary>Puts what overrules now; null where nothing does.</summary>
        internal static void Set(CadObjectOverrules overrules) => s_current = overrules;

        // What Explode gives where the tool's overrule left the set empty: the object is erased and nothing takes its place,
        // told apart from the app's own answer of no pieces, which leaves it.
        internal static readonly IReadOnlyList<DxfEntity> Emptied = new List<DxfEntity>().AsReadOnly();

        // The changes of a command. False where the overrule refused: what it had not done is left undone.

        internal abstract bool Transform(
            CadEditScope scope,
            DxfEntity entity,
            GeoTransform3 transform,
            Action<GeoTransform3> own
        );

        internal abstract bool Erase(CadEditScope scope, DxfEntity entity, bool erasing, Action own);

        // The entity as the drawing holds it now: taken again by its handle where the drawing was read anew since it was
        // found, as a tool's overrule that writes and aborts leaves it.
        internal static T Live<T>(CadDocument document, DxfDatabase since, T entity)
            where T : DxfEntity =>
            ReferenceEquals(document.Database, since) ? entity : document.FindKept(entity.Handle) as T ?? entity;

        // Whether an ObjectOverrule or a TransformOverrule may take the entity: any other is copied as with none.
        internal abstract bool Copies(DxfEntity entity);

        // Whether a TransformOverrule takes the entity: only then is its copy made where it stands and moved after.
        internal abstract bool Moves(CadDocument document, DxfEntity entity);

        // The copy made; null where the overrule made none. Refused: it threw after the copy was made, which then stays
        // where its source is.
        internal abstract DxfEntity Copy(
            CadEditScope scope,
            DxfEntity source,
            DxfBlockTableRecord owner,
            Func<DxfEntity> clone,
            out bool refused
        );

        // Whether an entity is written into a file WBLOCK makes.
        internal abstract bool Wblocks(CadDocument document, DxfEntity entity);

        // What EXPLODE breaks an entity into; null where it is not broken.
        internal abstract IReadOnlyList<DxfEntity> Explode(
            CadDocument document,
            DxfEntity entity,
            Func<IReadOnlyList<DxfEntity>> own
        );

        // The lines LIST writes of an entity.
        internal abstract void List(CadDocument document, DxfEntity entity, Action own);

        // STRETCH: null where no overrule takes the entity's stretch points.
        internal abstract IReadOnlyList<GeoPoint3> StretchPoints(
            CadDocument document,
            DxfEntity entity,
            Func<IReadOnlyList<GeoPoint3>> own
        );

        internal abstract bool Stretch(
            CadEditScope scope,
            DxfEntity entity,
            IReadOnlyList<int> points,
            GeoVector3 by,
            Action<IReadOnlyList<int>, GeoVector3> own
        );

        // The grips of a tool's GripOverrule; null where none takes the entity, and the app's own are shown.
        internal abstract IReadOnlyList<CadGrip> Grips(
            CadDocument document,
            DxfEntity entity,
            double unitsPerPixel,
            int gripSize
        );

        // Moves grips Grips gave. False where the overrule refused.
        internal abstract bool MoveGrips(
            CadEditScope scope,
            DxfEntity entity,
            IReadOnlyList<CadGrip> hot,
            GeoVector3 offset
        );

        // Whether an OsnapOverrule takes the entity.
        internal abstract bool TakesSnaps(CadDocument document, DxfEntity entity);

        // The points an OsnapOverrule gives of one snap; own gives the entity's own of it.
        internal abstract IReadOnlyList<GeoPoint3> SnapPoints(
            CadDocument document,
            DxfEntity entity,
            CadSnapModes mode,
            GeoPoint2 pick,
            GeoPoint2? last,
            Func<IReadOnlyList<GeoPoint3>> own
        );
    }
}
