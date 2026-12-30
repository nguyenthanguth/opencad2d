using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Hosting
{
    // The overrules of tools, as the commands of the app ask them.
    internal sealed class CommandOverrules : CadObjectOverrules
    {
        private static readonly CommandOverrules Instance = new();

        // Puts in force what is added now: nothing stands between a command and its objects while no tool overrules them.
        internal static void Refresh()
        {
            bool any =
                Overrule.Overruling
                && Overrule.Added.Any(a =>
                    a.Overrule
                        is ObjectOverrule
                            or TransformOverrule
                            or PropertiesOverrule
                            or OsnapOverrule
                            or GripOverrule
                );
            Set(any ? Instance : null);
        }

        // The wrapper of an entity of a drawing; null for one with no handle. An object opened for a tool's overrule may be
        // written where the command is about to change it.
        internal static Entity Wrap(CadDocument document, DxfEntity entity, bool write = false)
        {
            if (
                document == null
                || !ulong.TryParse(
                    entity.Handle,
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out ulong number
                )
                || Database.Of(document).Wrap(number, entity) is not Entity made
            )
            {
                return null;
            }

            made.IsReadEnabled = true;
            made.IsWriteEnabled = write;
            return made;
        }

        // Whether an overrule of one of these kinds may take an entity, told of the entity itself: a command over 100,000
        // objects makes no wrapper of those no overrule is for.
        private static bool May<TOne, TOther>(DxfEntity entity)
            where TOne : Overrule
            where TOther : Overrule
        {
            IReadOnlyList<(RXClass Target, Overrule Overrule)> added = Overrule.Added;
            RXClass kind = null;

            for (int i = 0; i < added.Count; i++)
            {
                if (
                    added[i].Overrule is TOne or TOther
                    && (kind ??= RXClasses.Of(entity)).IsDerivedFrom(added[i].Target)
                    && added[i].Overrule.MayTake(entity)
                )
                {
                    return true;
                }
            }

            return false;
        }

        private static bool May<T>(DxfEntity entity)
            where T : Overrule => May<T, T>(entity);

        // Runs a change of the app's on an entity between the Open and the Close its ObjectOverrule hears, what the tool
        // writes beside recorded in the edit. False where the tool refused.
        private static bool Changed(CadEditScope scope, Entity wrapper, Func<bool> change)
        {
            CadEditScope was = Writing;
            Writing = scope;

            try
            {
                ObjectOverrule opened = Overruled.First<ObjectOverrule>(wrapper);

                if (opened != null && !Overruled.Change(opened, "Open", () => opened.Open(wrapper, OpenMode.ForWrite)))
                {
                    return false;
                }

                bool done = false;

                try
                {
                    done = change();
                }
                finally
                {
                    if (opened != null)
                    {
                        if (!done)
                        {
                            Overruled.Change(opened, "Cancel", () => opened.Cancel(wrapper));
                        }

                        Overruled.Change(opened, "Close", () => opened.Close(wrapper));
                    }
                }

                return done;
            }
            finally
            {
                Writing = was;
            }
        }

        internal override bool Transform(
            CadEditScope scope,
            DxfEntity entity,
            GeoTransform3 transform,
            Action<GeoTransform3> own
        )
        {
            if (
                !May<ObjectOverrule, TransformOverrule>(entity) || Wrap(scope.Document, entity, true) is not { } wrapper
            )
            {
                own(transform);
                return true;
            }

            return Changed(scope, wrapper, () =>
            {
                if (Overruled.First<TransformOverrule>(wrapper) is not { } first)
                {
                    own(transform);
                    return true;
                }

                Matrix3d given = Wrapping.From(transform);

                // The very transformation of the command where the tool passes it on: not one read back of a matrix.
                void Own(Matrix3d by) => own(by.Equals(given) ? transform : Wrapping.To(by));

                return Overruled.Change(first, "TransformBy", () =>
                    OwnOf<Action<Matrix3d>>.With(wrapper, Own, () => first.TransformBy(wrapper, given))
                );
            });
        }

        internal override bool Erase(CadEditScope scope, DxfEntity entity, bool erasing, Action own)
        {
            if (!May<ObjectOverrule>(entity) || Wrap(scope.Document, entity, true) is not { } wrapper)
            {
                own();
                return true;
            }

            return Changed(scope, wrapper, () =>
            {
                // As AutoCAD 2021, only a throw keeps the object: it is erased though the tool calls no base.
                if (
                    Overruled.First<ObjectOverrule>(wrapper) is { } first
                    && !Overruled.Change(first, "Erase", () => first.Erase(wrapper, erasing))
                )
                {
                    return false;
                }

                own();
                return true;
            });
        }

        internal override bool Copies(DxfEntity entity) => May<ObjectOverrule, TransformOverrule>(entity);

        internal override bool Moves(CadDocument document, DxfEntity entity) =>
            May<TransformOverrule>(entity)
            && Wrap(document, entity) is { } wrapper
            && Overruled.First<TransformOverrule>(wrapper) != null;

        internal override DxfEntity Copy(
            CadEditScope scope,
            DxfEntity source,
            DxfBlockTableRecord owner,
            Func<DxfEntity> clone,
            out bool refused
        )
        {
            refused = false;

            if (
                !May<ObjectOverrule>(source)
                || Wrap(scope.Document, source) is not { } wrapper
                || Overruled.First<ObjectOverrule>(wrapper) is not { } first
            )
            {
                return clone();
            }

            DxfEntity made = null;
            Database database = wrapper.Database;
            var map = new IdMapping { OriginalDatabase = database, DestinationDatabase = database };

            DBObject Own()
            {
                made = clone();
                Entity copy = Wrap(scope.Document, made, true);

                if (copy != null)
                {
                    map.Add(new IdPair(wrapper.ObjectId, copy.ObjectId, true, true, true));
                }

                return copy;
            }

            CadEditScope was = Writing;
            Writing = scope;

            try
            {
                DBObject into = owner == null ? null : database.Wrap(Handle(owner.Handle), owner);

                // As AutoCAD 2021, a throw after the base leaves the copy made, where its source is.
                refused =
                    !Overruled.Change(first, "DeepClone", () =>
                        OwnOf<Func<DBObject>>.With(wrapper, Own, () => first.DeepClone(wrapper, into, map, true))
                    )
                    && made != null;
            }
            finally
            {
                Writing = was;
            }

            return made;
        }

        private static ulong Handle(string hex) =>
            ulong.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        internal override bool Wblocks(CadDocument document, DxfEntity entity)
        {
            if (
                !May<ObjectOverrule>(entity)
                || Wrap(document, entity) is not { } wrapper
                || Overruled.First<ObjectOverrule>(wrapper) is not { } first
            )
            {
                return true;
            }

            bool cloned = false;
            var map = new IdMapping { OriginalDatabase = wrapper.Database, DeepCloneContext = DeepCloneType.Wblock };

            DBObject Own()
            {
                cloned = true;
                return DBObject.Detached((DxfEntity)entity.Clone());
            }

            return Overruled.Change(first, "WblockClone", () =>
                    OwnOf<Func<DBObject>>.With(wrapper, Own, () =>
                        first.WblockClone(wrapper, wrapper.Database, map, true)
                    )
                ) && cloned;
        }

        internal override IReadOnlyList<DxfEntity> Explode(
            CadDocument document,
            DxfEntity entity,
            Func<IReadOnlyList<DxfEntity>> own
        )
        {
            if (
                !May<TransformOverrule>(entity)
                || Wrap(document, entity) is not { } wrapper
                || Overruled.First<TransformOverrule>(wrapper) is not { } first
            )
            {
                return own();
            }

            var set = new DBObjectCollection();
            bool empty = false;

            void Own(DBObjectCollection into)
            {
                IReadOnlyList<DxfEntity> pieces = own() ?? throw new Exception(ErrorStatus.NotApplicable);
                empty = pieces.Count == 0;

                foreach (DxfEntity piece in pieces)
                {
                    into.Add(DBObject.Detached(piece));
                }
            }

            bool done = Overruled.Change(first, "Explode", () =>
                OwnOf<Action<DBObjectCollection>>.With(wrapper, Own, () => first.Explode(wrapper, set))
            );

            if (!done)
            {
                return null;
            }

            // As AutoCAD 2021, a set the tool left empty erases the object; the app's own answer of no pieces leaves it.
            return set.Count > 0 ? set.Cast<DBObject>().Select(o => (DxfEntity)o.Dxf).ToList()
                : empty ? null
                : Emptied;
        }

        internal override void List(CadDocument document, DxfEntity entity, Action own)
        {
            if (
                !May<PropertiesOverrule>(entity)
                || Wrap(document, entity) is not { } wrapper
                || Overruled.First<PropertiesOverrule>(wrapper) is not { } first
            )
            {
                own();
                return;
            }

            Overruled.Change(first, "List", () => OwnOf<Action>.With(wrapper, own, () => first.List(wrapper)));
        }

        // Whether an overrule of the chain says one of these otherwise than the class of AutoCAD's does.
        private static bool Says(IEnumerable<GripOverrule> chain, string member, params Type[] parameters) =>
            chain.Any(o => o.GetType().GetMethod(member, parameters)?.DeclaringType != typeof(GripOverrule));

        private static readonly Type[] PointGrips =
        {
            typeof(Entity),
            typeof(Point3dCollection),
            typeof(IntegerCollection),
            typeof(IntegerCollection),
        };

        private static readonly Type[] DataGrips =
        {
            typeof(Entity),
            typeof(GripDataCollection),
            typeof(double),
            typeof(int),
            typeof(Vector3d),
            typeof(GetGripPointsFlags),
        };

        private static readonly Type[] ByIndex = { typeof(Entity), typeof(IntegerCollection), typeof(Vector3d) };

        internal override IReadOnlyList<CadGrip> Grips(
            CadDocument document,
            DxfEntity entity,
            double unitsPerPixel,
            int gripSize
        )
        {
            if (
                !May<GripOverrule>(entity)
                || Wrap(document, entity) is not { } wrapper
                || Overruled.Of<GripOverrule>(wrapper) is not { } chain
            )
            {
                return null;
            }

            GripOverrule first = chain[0];

            if (Says(chain, nameof(GripOverrule.GetGripPoints), DataGrips))
            {
                var data = new GripDataCollection();

                Overruled.Ask(first, "GetGripPoints", () =>
                    first.GetGripPoints(
                        wrapper,
                        data,
                        unitsPerPixel,
                        gripSize,
                        Vector3d.ZAxis,
                        GetGripPointsFlags.GripPointsOnly
                    )
                );

                if (data.Count > 0)
                {
                    return data.Select(
                            (one, i) =>
                                new CadGrip(i, CadGripKind.Vertex, new GeoPoint2(one.GripPoint.X, one.GripPoint.Y))
                                {
                                    Tool = new ToolGrip(document, entity.Handle, one),
                                }
                        )
                        .ToList();
                }
            }

            // A tool that says nothing of the grips leaves the app's own, of every kind.
            if (
                !Says(chain, nameof(GripOverrule.GetGripPoints), PointGrips)
                && !Says(chain, nameof(GripOverrule.MoveGripPointsAt), ByIndex)
            )
            {
                return null;
            }

            var points = new Point3dCollection();

            if (
                !Overruled.Ask(first, "GetGripPoints", () =>
                    first.GetGripPoints(wrapper, points, new IntegerCollection(), new IntegerCollection())
                )
            )
            {
                return null;
            }

            return points
                .Cast<Point3d>()
                .Select(
                    (p, i) =>
                        new CadGrip(i, CadGripKind.Vertex, new GeoPoint2(p.X, p.Y))
                        {
                            Tool = new ToolGrip(document, entity.Handle, null),
                        }
                )
                .ToList();
        }

        internal override bool MoveGrips(
            CadEditScope scope,
            DxfEntity entity,
            IReadOnlyList<CadGrip> hot,
            GeoVector3 offset
        )
        {
            if (
                !May<GripOverrule>(entity)
                || Wrap(scope.Document, entity, true) is not { } wrapper
                || Overruled.First<GripOverrule>(wrapper) is not { } first
            )
            {
                return false;
            }

            Vector3d by = Wrapping.From(offset);
            List<GripData> data = hot.Select(g => (g.Tool as ToolGrip)?.Data).Where(d => d != null).ToList();

            bool moved = Changed(scope, wrapper, () => Overruled.Change(first, "MoveGripPointsAt", () =>
                {
                    if (data.Count > 0)
                    {
                        var grips = new GripDataCollection();
                        data.ForEach(grips.Add);
                        first.MoveGripPointsAt(wrapper, grips, by, default);
                    }
                    else
                    {
                        var indices = new IntegerCollection();

                        foreach (CadGrip grip in hot)
                        {
                            indices.Add(grip.Index);
                        }

                        first.MoveGripPointsAt(wrapper, indices, by);
                    }
                }));

            // A preview moves a copy: the tool is not told that its grips are done with.
            if (!scope.Document.IsPreviewScratch)
            {
                foreach (GripData one in data)
                {
                    Overruled.Ask(first, "OnGripStatusChanged", () =>
                        one.OnGripStatusChanged(
                            wrapper.ObjectId,
                            moved ? GripData.Status.GripEnd : GripData.Status.GripAbort
                        )
                    );
                }

                Overruled.Ask(first, "OnGripStatusChanged", () =>
                    first.OnGripStatusChanged(wrapper, GripStatus.GripsDone)
                );
            }

            return moved;
        }

        internal override IReadOnlyList<GeoPoint3> StretchPoints(
            CadDocument document,
            DxfEntity entity,
            Func<IReadOnlyList<GeoPoint3>> own
        )
        {
            if (
                !May<GripOverrule>(entity)
                || Wrap(document, entity) is not { } wrapper
                || Overruled.Of<GripOverrule>(wrapper) is not { } chain
                || (
                    !Says(chain, nameof(GripOverrule.GetStretchPoints), typeof(Entity), typeof(Point3dCollection))
                    && !Says(chain, nameof(GripOverrule.MoveStretchPointsAt), ByIndex)
                )
            )
            {
                return null;
            }

            var points = new Point3dCollection();

            void Own(Point3dCollection into)
            {
                foreach (GeoPoint3 point in own())
                {
                    into.Add(Wrapping.From(point));
                }
            }

            return Overruled.Ask(chain[0], "GetStretchPoints", () =>
                OwnOf<Action<Point3dCollection>>.With(wrapper, Own, () => chain[0].GetStretchPoints(wrapper, points))
            )
                ? points.Cast<Point3d>().Select(p => Wrapping.To(p)).ToList()
                : null;
        }

        internal override bool Stretch(
            CadEditScope scope,
            DxfEntity entity,
            IReadOnlyList<int> points,
            GeoVector3 by,
            Action<IReadOnlyList<int>, GeoVector3> own
        )
        {
            if (
                !May<GripOverrule>(entity)
                || Wrap(scope.Document, entity, true) is not { } wrapper
                || Overruled.First<GripOverrule>(wrapper) is not { } first
            )
            {
                own(points, by);
                return true;
            }

            void Own(IntegerCollection taken, Vector3d way) => own(taken.Cast<int>().ToList(), Wrapping.To(way));

            var indices = new IntegerCollection();

            foreach (int point in points)
            {
                indices.Add(point);
            }

            return Changed(scope, wrapper, () =>
                Overruled.Change(first, "MoveStretchPointsAt", () =>
                    OwnOf<Action<IntegerCollection, Vector3d>>.With(wrapper, Own, () =>
                        first.MoveStretchPointsAt(wrapper, indices, Wrapping.From(by))
                    )
                )
            );
        }

        internal override bool TakesSnaps(CadDocument document, DxfEntity entity) =>
            May<OsnapOverrule>(entity)
            && Wrap(document, entity) is { } wrapper
            && Overruled.First<OsnapOverrule>(wrapper) != null;

        internal override IReadOnlyList<GeoPoint3> SnapPoints(
            CadDocument document,
            DxfEntity entity,
            CadSnapModes mode,
            GeoPoint2 pick,
            GeoPoint2? last,
            Func<IReadOnlyList<GeoPoint3>> own
        )
        {
            if (
                !May<OsnapOverrule>(entity)
                || Wrap(document, entity) is not { } wrapper
                || Overruled.First<OsnapOverrule>(wrapper) is not { } first
            )
            {
                return own();
            }

            var points = new Point3dCollection();

            bool asked = Overruled.Ask(first, "GetObjectSnapPoints", () =>
            {
                bool inside =
                    entity is not DxfBlockReference
                    || mode == CadSnapModes.Insertion
                    || first.IsContentSnappable(wrapper);

                void Own(Point3dCollection into)
                {
                    foreach (GeoPoint3 point in inside ? own() : Array.Empty<GeoPoint3>())
                    {
                        into.Add(Wrapping.From(point));
                    }
                }

                OwnOf<Action<Point3dCollection>>.With(wrapper, Own, () =>
                    first.GetObjectSnapPoints(
                        wrapper,
                        Asked(mode),
                        IntPtr.Zero,
                        new Point3d(pick.X, pick.Y, 0.0),
                        new Point3d(last?.X ?? 0.0, last?.Y ?? 0.0, 0.0),
                        Matrix3d.Identity,
                        points,
                        new IntegerCollection(),
                        Matrix3d.Identity
                    )
                );
            });

            // As AutoCAD 2021, a tool that throws leaves nothing to snap to.
            return asked ? points.Cast<Point3d>().Select(p => Wrapping.To(p)).ToList() : Array.Empty<GeoPoint3>();
        }

        private static ObjectSnapModes Asked(CadSnapModes mode) =>
            mode switch
            {
                CadSnapModes.Endpoint => ObjectSnapModes.ModeEnd,
                CadSnapModes.Midpoint => ObjectSnapModes.ModeMid,
                CadSnapModes.Center => ObjectSnapModes.ModeCenter,
                CadSnapModes.Node => ObjectSnapModes.ModeNode,
                CadSnapModes.Quadrant => ObjectSnapModes.ModeQuad,
                CadSnapModes.Insertion => ObjectSnapModes.ModeIns,
                CadSnapModes.Perpendicular => ObjectSnapModes.ModePerpendicular,
                CadSnapModes.Tangent => ObjectSnapModes.ModeTangent,
                _ => ObjectSnapModes.ModeNear,
            };
    }
}
