using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.GraphicsInterface;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.EditorInput
{
    /// <summary>Handles <see cref="Editor.PointFilter"/>.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The point.</param>
    public delegate void PointFilterEventHandler(object sender, PointFilterEventArgs e);

    /// <summary>Handles <see cref="Editor.PointMonitor"/>.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The point.</param>
    public delegate void PointMonitorEventHandler(object sender, PointMonitorEventArgs e);

    /// <summary>Handles <see cref="Editor.Rollover"/>.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The object.</param>
    public delegate void RolloverEventHandler(object sender, RolloverEventArgs e);

    /// <summary>
    /// Where the cursor is and what came of it, as AutoCAD's <c>InputPointContext</c>; good while its handler runs. Points
    /// are world coordinates.
    /// </summary>
    public sealed class InputPointContext : IDisposable
    {
        private readonly PointPicture _picture;
        private string _words = string.Empty;

        internal InputPointContext(PointPicture picture) => _picture = picture;

        /// <summary>Gets the drawing's window.</summary>
        public Document Document => _picture.Editor.Document;

        /// <summary>Gets where the cursor is.</summary>
        public Point3d RawPoint => new Point3d(_picture.At.Raw.X, _picture.At.Raw.Y, 0.0);

        /// <summary>Gets the point the cursor stands for: snapped, on the ortho axis, or as a filter put it.</summary>
        public Point3d ComputedPoint => _picture.Computed;

        /// <summary>Gets whether a point was made of the cursor: true.</summary>
        public bool PointComputed => true;

        /// <summary>Gets the point an object snap found, else <see cref="ComputedPoint"/>.</summary>
        public Point3d ObjectSnappedPoint => ComputedPoint;

        /// <summary>Gets the point drawn from at the prompt, the origin where there is none.</summary>
        public Point3d LastPoint
        {
            get
            {
                var from = Document.Session.Prompt?.BasePoint;
                return from.HasValue ? new Point3d(from.Value.X, from.Value.Y, 0.0) : Point3d.Origin;
            }
        }

        /// <summary>Gets how the point came about.</summary>
        public PointHistoryBits History
        {
            get
            {
                var bits = (PointHistoryBits)0;
                CadPointAt at = _picture.At;

                if (Document.Session.Prompt?.BasePoint != null)
                {
                    bits |= PointHistoryBits.LastPoint;
                }

                if (at.Snap == CadSnapKind.Ortho)
                {
                    bits |= PointHistoryBits.Ortho;
                }
                else if (at.Snap == CadSnapKind.Polar)
                {
                    bits |= PointHistoryBits.PolarAngle;
                }
                else if (at.Snap == CadSnapKind.Grid)
                {
                    bits |= PointHistoryBits.CartSnapped;
                }
                else if (at.Snap != CadSnapKind.None)
                {
                    bits |= PointHistoryBits.ObjectSnapped;
                }

                return at.Typed ? bits | PointHistoryBits.FromKeyboard : bits;
            }
        }

        /// <summary>Gets the words the handlers before appended.</summary>
        public string ToolTipText => _words;

        /// <summary>Gets what draws until the next move, in world coordinates.</summary>
        public ViewportDraw DrawContext => _picture.Draw;

        /// <summary>Gets the objects under the cursor, the nearest first.</summary>
        /// <returns>A path of one object each.</returns>
        public FullSubentityPath[] GetPickedEntities()
        {
            ObjectDisposedException.ThrowIf(_picture.IsDisposed, this);
            CadCommandSession session = Document.Session;
            CadSpace space = session.Document.WorkingSpace;

            if (!(_picture.At.Aperture > 0.0))
            {
                return Array.Empty<FullSubentityPath>();
            }

            return session
                .Document.GetPickIndex(space)
                .Pick(_picture.At.Raw.X, _picture.At.Raw.Y, _picture.At.Aperture)
                .Select(handle =>
                    ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong number)
                        ? new FullSubentityPath(new[] { new ObjectId(Document.Database, number) }, SubentityId.Null)
                        : FullSubentityPath.Null
                )
                .Where(path => !path.IsNull)
                .ToArray();
        }

        internal void Append(string words) => _words += words;

        /// <summary>Ends the context; the app does it once the handlers have returned.</summary>
        public void Dispose() => _picture.Dispose();
    }

    /// <summary>What <see cref="Editor.PointMonitor"/> is told.</summary>
    public sealed class PointMonitorEventArgs : EventArgs, IDisposable
    {
        internal PointMonitorEventArgs(InputPointContext context) => Context = context;

        /// <summary>Gets the point and what came of it.</summary>
        public InputPointContext Context { get; }

        /// <summary>Adds words to those shown beside the cursor until it moves again.</summary>
        /// <param name="value">The words.</param>
        public void AppendToolTipText(string value) => Context.Append(value);

        /// <summary>Ends the context.</summary>
        public void Dispose() => Context.Dispose();
    }

    /// <summary>What a <see cref="Editor.PointFilter"/> handler makes of a point.</summary>
    public sealed class PointFilterResult : IDisposable
    {
        internal PointFilterResult() { }

        /// <summary>Gets or sets the point to take in place of the one computed.</summary>
        public Point3d NewPoint { get; set; }

        /// <summary>Gets or sets words to show beside the cursor.</summary>
        public string ToolTipText { get; set; } = string.Empty;

        /// <summary>Gets or sets whether a point taken is to be asked for again.</summary>
        public bool Retry { get; set; }

        /// <summary>Does nothing: there is nothing of the result's to let go.</summary>
        public void Dispose() { }
    }

    /// <summary>What <see cref="Editor.PointFilter"/> is told.</summary>
    public sealed class PointFilterEventArgs : EventArgs, IDisposable
    {
        internal PointFilterEventArgs(InputPointContext context, PointFilterResult result)
        {
            Context = context;
            Result = result;
        }

        /// <summary>Gets the point and what came of it.</summary>
        public InputPointContext Context { get; }

        /// <summary>Gets what is made of the point.</summary>
        public PointFilterResult Result { get; }

        /// <summary>Gets or sets whether the handlers after are called: true.</summary>
        public bool CallNext { get; set; } = true;

        /// <summary>Ends the context.</summary>
        public void Dispose() => Context.Dispose();
    }

    /// <summary>What <see cref="Editor.Rollover"/> is told.</summary>
    public sealed class RolloverEventArgs : EventArgs
    {
        internal RolloverEventArgs(FullSubentityPath picked) => Picked = picked;

        /// <summary>Gets the object the cursor moved onto.</summary>
        public FullSubentityPath Picked { get; }
    }
}
