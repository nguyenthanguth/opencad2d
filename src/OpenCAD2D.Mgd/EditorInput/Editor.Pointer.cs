using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Geometry;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Hosting;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.EditorInput
{
    // What follows the cursor. Points are world coordinates, as AutoCAD's InputPointContext gives them.
    public sealed partial class Editor
    {
        private readonly EventList _filtering = new EventList();
        private readonly EventList _monitoring = new EventList();
        private readonly EventList _rolling = new EventList();
        private int _forced;

        /// <summary>
        /// Raised as the cursor moves and as a point is taken, typed or picked, before <see cref="PointMonitor"/>: a handler
        /// may put another point in its place, give words to show or have it asked again.
        /// </summary>
        public event PointFilterEventHandler PointFilter
        {
            add => Follow(_filtering, value);
            remove => _filtering.Remove(value);
        }

        /// <summary>
        /// Raised as the cursor moves over the drawing and as a point is taken, at a prompt, between commands and during a
        /// jig. What a handler draws through <see cref="InputPointContext.DrawContext"/> and its words beside the cursor
        /// stand until the next move.
        /// </summary>
        public event PointMonitorEventHandler PointMonitor
        {
            add => Follow(_monitoring, value);
            remove => _monitoring.Remove(value);
        }

        /// <summary>Raised as the cursor moves onto an object.</summary>
        public event RolloverEventHandler Rollover
        {
            add => Follow(_rolling, value);
            remove => _rolling.Remove(value);
        }

        /// <summary>Gets whether the cursor has moved since the last point was taken.</summary>
        public bool MouseHasMoved { get; private set; }

        /// <summary>
        /// Asks for the objects under the cursor though no object snap is on, which OpenCAD2D gives always: the count of the
        /// asks is kept and given, as AutoCAD 2021 gives it.
        /// </summary>
        /// <returns>The count.</returns>
        public int TurnForcedPickOn() => ++_forced;

        /// <summary>Takes back one <see cref="TurnForcedPickOn"/>.</summary>
        /// <returns>The count left, never below 0.</returns>
        public int TurnForcedPickOff() => _forced > 0 ? --_forced : 0;

        private void Follow(EventList list, Delegate handler)
        {
            list.Add(handler);
            PointWatch.Listen(Document.Session, this);
        }

        internal bool Follows => !(_filtering.IsEmpty && _monitoring.IsEmpty && _rolling.IsEmpty);

        internal CadPointSeen Watch(CadPointAt at)
        {
            MouseHasMoved = !at.Taken;

            if (_filtering.IsEmpty && _monitoring.IsEmpty)
            {
                return null;
            }

            using var picture = new PointPicture(this, at);
            var context = new InputPointContext(picture);
            var result = new PointFilterResult { NewPoint = context.ComputedPoint };
            var filtered = new PointFilterEventArgs(context, result);
            bool next = true;
            _filtering.Invoke(handler =>
            {
                if (next)
                {
                    ((PointFilterEventHandler)handler)(this, filtered);
                    next = filtered.CallNext;
                }
            });
            picture.Computed = result.NewPoint;
            var monitored = new PointMonitorEventArgs(context);
            _monitoring.Invoke(handler => ((PointMonitorEventHandler)handler)(this, monitored));
            string words = string.Join(
                "\n",
                new[] { result.ToolTipText, context.ToolTipText }.Where(w => !string.IsNullOrEmpty(w))
            );

            return new CadPointSeen
            {
                Point = new GeoPoint2(result.NewPoint.X, result.NewPoint.Y),
                Retry = result.Retry,
                ToolTip = words.Length > 0 ? words : null,
                Items = picture.Items(),
            };
        }

        internal void RollOnto(string handle)
        {
            if (
                _rolling.IsEmpty
                || !ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong number)
            )
            {
                return;
            }

            var picked = new FullSubentityPath(new[] { new ObjectId(Document.Database, number) }, SubentityId.Null);
            var args = new RolloverEventArgs(picked);
            _rolling.Invoke(handler => ((RolloverEventHandler)handler)(this, args));
        }
    }

    // The editors whose cursor a tool follows.
    internal sealed class PointWatch : CadPointWatch
    {
        private static readonly PointWatch Instance = new();
        private static readonly ConditionalWeakTable<CadCommandSession, Editor> Followed = new();

        internal static void Listen(CadCommandSession session, Editor editor)
        {
            Followed.AddOrUpdate(session, editor);
            Current = Instance;
        }

        private static Editor Of(CadCommandSession session) =>
            Followed.TryGetValue(session, out Editor editor) && editor.Follows ? editor : null;

        internal override CadPointSeen See(CadCommandSession session, CadPointAt at) => Of(session)?.Watch(at);

        internal override void Rolled(CadCommandSession session, string handle) => Of(session)?.RollOnto(handle);
    }

    // What one move of the cursor is made of, and what is drawn for it: made only where a handler draws.
    internal sealed class PointPicture : IDisposable
    {
        private ShapePicture _picture;
        private ShapeViewportDraw _draw;

        internal PointPicture(Editor editor, CadPointAt at)
        {
            Editor = editor;
            At = at;
            Computed = new Point3d(at.Computed.X, at.Computed.Y, 0.0);
        }

        internal Editor Editor { get; }

        internal CadPointAt At { get; }

        internal Point3d Computed { get; set; }

        internal bool IsDisposed { get; private set; }

        internal ViewportDraw Draw
        {
            get
            {
                ObjectDisposedException.ThrowIf(IsDisposed, typeof(InputPointContext));

                if (_draw == null)
                {
                    CadDocument drawing = Editor.Document.Session.Document;
                    _picture = new ShapePicture(drawing.Database);
                    var context = new ShapeContext(_picture, Editor.Document.Database, false, false);
                    _draw = new ShapeViewportDraw(_picture, new ShapeTraits(), context);
                }

                return _draw;
            }
        }

        internal IReadOnlyList<DisplayItem2> Items()
        {
            if (_picture == null)
            {
                return null;
            }

            CadDocument drawing = Editor.Document.Session.Document;
            return _picture.Items(new DisplayBuilder(drawing.Database, drawing));
        }

        public void Dispose() => IsDisposed = true;
    }
}
