using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public sealed partial class CadCommandSession
    {
        /// <summary>
        /// Answers a prompt for one object with an object already known to be the one at a point, as a pick at that point
        /// answers it (<see cref="Feed(GeoPoint2, bool, bool)"/>), the point going with it: a double click starts REFEDIT this
        /// way, so that where two references overlap the one double-clicked is taken. False where no object is asked for.
        /// </summary>
        /// <param name="handle">The handle of the object.</param>
        /// <param name="at">The point it was picked at, in the drawing.</param>
        internal bool FeedPickedObject(string handle, GeoPoint2 at)
        {
            ThrowIfInEventHandler(nameof(FeedPickedObject));

            if (Prompt == null || Prompt.IsWaiting || Prompt.Kind != CadPromptKind.Entity)
            {
                return false;
            }

            if (!at.IsValid || Document.FindEntity(handle) == null)
            {
                return false;
            }

            RememberPoint(at);
            _trackPoints.Clear();
            return Answer(
                new CadInput(CadInputKind.Selection, at, 0.0, null, new[] { handle }) { IsPickedAt = true },
                PickEcho,
                null
            );
        }
    }
}
