using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.Hosting
{
    // A grip a tool's GripOverrule gave, as the window asks of it. Data is null for one of the points of the older method.
    internal sealed class ToolGrip : CadToolGrip
    {
        private readonly CadDocument _document;
        private readonly string _handle;

        internal ToolGrip(CadDocument document, string handle, GripData data)
        {
            _document = document;
            _handle = handle;
            Data = data;
        }

        internal GripData Data { get; }

        // The entity of the grip, read anew; null where it is gone.
        private Entity Entity =>
            _document.FindEntity(_handle) is DxfEntity found ? CommandOverrules.Wrap(_document, found) : null;

        private bool Ask(string member, Action<Entity, GripOverrule> ask)
        {
            if (Entity is not { } entity || Overruled.First<GripOverrule>(entity) is not { } overrule)
            {
                return false;
            }

            return Overruled.Ask(overrule, member, () => ask(entity, overrule));
        }

        internal override string Tooltip
        {
            get
            {
                string words = null;

                if (Data != null)
                {
                    Ask("GetTooltip", (_, _) => words = Data.GetTooltip());
                }

                return words;
            }
        }

        internal override GeoPoint2? BasePoint =>
            Data?.AlternateBasePoint is { } point ? new GeoPoint2(point.X, point.Y) : null;

        internal override void Hovered(CadDocument document)
        {
            if (Data != null)
            {
                Ask("OnHover", (entity, _) => Data.OnHover(entity.ObjectId, default));
            }
        }

        internal override bool Clicked(CadDocument document)
        {
            if (Data == null)
            {
                return false;
            }

            GripData.ReturnValue answer = GripData.ReturnValue.Ok;
            Ask("OnHotGrip", (entity, _) => answer = Data.OnHotGrip(entity.ObjectId, default));
            return Data.TriggerGrip
                || answer is GripData.ReturnValue.GripHotToWarm or GripData.ReturnValue.GetNewGripPoints;
        }

        internal override bool ClickOpensMenu => Data?.HotGripInvokesRightClick == true;

        internal override IReadOnlyList<CadToolGripItem> Menu(CadDocument document)
        {
            var items = new List<CadToolGripItem>();

            if (Data == null)
            {
                return items;
            }

            Ask("GetGripModes", (entity, _) =>
            {
                var protocol = RXObject.GetClass(typeof(MultiModesGripPE));

                if (entity.GetRXClass().Extension(protocol) is not MultiModesGripPE modes)
                {
                    return;
                }

                uint current = 0;
                var found = new GripModeCollection();

                if (!modes.GetGripModes(entity, Data, found, ref current))
                {
                    return;
                }

                foreach (GripMode mode in found)
                {
                    uint id = mode.ModeId;
                    bool drags = mode.Action == GripMode.ActionType.DragOn;
                    items.Add(
                        new CadToolGripItem
                        {
                            Text = mode.DisplayString,
                            Choose = () => Choose(modes, id, drags),
                            Stretches = drags,
                        }
                    );
                }
            });

            // AutoCAD 2021 opens the right-click menu at a click on such a grip.
            if (ClickOpensMenu)
            {
                items.AddRange(RightClick(document, new CadToolGrip[] { this }));
            }

            return items;
        }

        internal override IReadOnlyList<CadToolGripItem> RightClick(
            CadDocument document,
            IReadOnlyList<CadToolGrip> hot
        )
        {
            var items = new List<CadToolGripItem>();

            if (Data == null)
            {
                return items;
            }

            Ask("OnRightClick", (entity, _) =>
            {
                var grips = new GripDataCollection();
                var entities = new ObjectIdCollection();

                foreach (ToolGrip one in hot.OfType<ToolGrip>())
                {
                    if (one.Data != null && one.Entity is { } its)
                    {
                        grips.Add(one.Data);

                        if (!entities.Contains(its.ObjectId))
                        {
                            entities.Add(its.ObjectId);
                        }
                    }
                }

                foreach (IMenuItem item in Data.OnRightClick(grips, entities) ?? Array.Empty<IMenuItem>())
                {
                    if (item.Visible && item.Enabled)
                    {
                        items.Add(
                            new CadToolGripItem
                            {
                                Text = item.Text,
                                Choose = () => Ask("OnClicked", (_, _) => item.OnClicked(EventArgs.Empty)),
                            }
                        );
                    }
                }
            });

            return items;
        }

        // A mode chosen: taken by the tool, and, where it drags nothing, done at once as a move of the grip by nothing.
        private void Choose(MultiModesGripPE modes, uint id, bool drags)
        {
            Ask("SetCurrentMode", (entity, _) => modes.SetCurrentMode(entity, Data, id));

            if (drags || _document.FindEntity(_handle) is not DxfEntity found)
            {
                return;
            }

            var grip = new CadGrip(0, CadGripKind.Vertex, default) { Tool = this };
            var record = new CadEditRecord(CadEditRecordKind.Reshaped, _handle, "Grip mode");
            _document.ApplyEdit("GRIP", new[] { record }, s =>
                CadObjectOverrules.Current?.MoveGrips(s, found, new[] { grip }, default)
            );
        }

        // Whether the tool's class of grip draws the grip itself.
        private bool Draws =>
            Data.GetType().GetMethod(nameof(GripData.WorldDraw)).DeclaringType != typeof(GripData)
            || Data.GetType().GetMethod(nameof(GripData.ViewportDraw)).DeclaringType != typeof(GripData);

        internal override IReadOnlyList<DisplayItem2> Picture(
            CadDocument document,
            double unitsPerPixel,
            int gripSize,
            bool hover,
            bool hot
        )
        {
            if (Data == null || !Draws)
            {
                return null;
            }

            IReadOnlyList<DisplayItem2> drawn = null;
            GripData.DrawType how =
                hot ? GripData.DrawType.HotGrip
                : hover ? GripData.DrawType.HoverGrip
                : GripData.DrawType.WarmGrip;

            Ask("WorldDraw", (entity, overrule) =>
            {
                Database database = entity.Database;
                var picture = new ShapePicture(document.Database);
                var context = new ShapeContext(picture, database, false, false);
                var traits = new ShapeTraits();
                bool made = false;

                OverruleDraw.Draws(Data.GetType(), () =>
                {
                    made =
                        Data.ViewportDraw(
                            new ShapeViewportDraw(picture, traits, context),
                            entity.ObjectId,
                            how,
                            null,
                            gripSize
                        )
                        || Data.WorldDraw(
                            new ShapeWorldDraw(picture, traits, context),
                            entity.ObjectId,
                            how,
                            null,
                            gripSize * unitsPerPixel
                        );
                });

                if (made)
                {
                    drawn = picture.Items(new DisplayBuilder(document.Database, document));
                }
            });

            return drawn;
        }
    }
}
