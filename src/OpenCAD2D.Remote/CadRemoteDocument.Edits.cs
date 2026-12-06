using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// The edits of a drawing as calls: move, copy, rotate, scale, mirror and offset objects as the app's own commands do.
    /// What is queued (<see cref="Insert"/>, <see cref="Modify(DxfEntity)"/>, <see cref="Delete(string)"/>, the layers) and the edit
    /// are one commit, so that the app applies them as one undo step, <c>REMOTE</c>, or as part of the step of the run
    /// where the drawing is worked in from a tool's run; a refusal anywhere applies nothing, queued changes included, and
    /// empties the queue.
    /// </summary>
    public sealed partial class CadRemoteDocument
    {
        /// <summary>
        /// Moves objects by a displacement, as MOVE does: a line from (0, 0) to (100, 0) moved by (10, 5) runs from (10, 5) to
        /// (110, 5) in the app. Sends the queued changes with it.
        /// </summary>
        /// <typeparam name="T">The type of the objects given.</typeparam>
        /// <param name="objects">Objects read from this drawing (<see cref="GetObject"/>, <see cref="GetObjects"/>, or what an edit gave back).</param>
        /// <param name="displacement">The displacement, in the world.</param>
        /// <returns>New copies of the objects as they are now, under the same handles, in the order given.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        /// <exception cref="ArgumentException">Thrown when an object was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses: an object is gone, erased, inside a block, on a locked layer, or its owner does not allow the change. Nothing is applied.</exception>
        public IReadOnlyList<T> Move<T>(IEnumerable<T> objects, GeoVector2 displacement)
            where T : DxfEntity
        {
            Finite(nameof(displacement), displacement.X, displacement.Y);
            return Edit(objects, handles =>
                Transform("move", handles).Set("dx", displacement.X).Set("dy", displacement.Y)
            );
        }

        /// <summary>
        /// Copies objects by a displacement, as COPY does: two lines copied by (0, 50) add two lines 50 above them in the app.
        /// Sends the queued changes with it.
        /// </summary>
        /// <typeparam name="T">The type of the objects given.</typeparam>
        /// <param name="objects">Objects read from this drawing.</param>
        /// <param name="displacement">The displacement of the copies, in the world.</param>
        /// <returns>Copies of the new objects, each of the type of its source, each with a handle of its own (<see cref="HandleOf"/>), in the order given.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        /// <exception cref="ArgumentException">Thrown when an object was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses, as <see cref="Move{T}"/> says. Nothing is applied.</exception>
        public IReadOnlyList<T> Copy<T>(IEnumerable<T> objects, GeoVector2 displacement)
            where T : DxfEntity
        {
            Finite(nameof(displacement), displacement.X, displacement.Y);
            return Edit(objects, handles =>
                Transform("copy", handles).Set("dx", displacement.X).Set("dy", displacement.Y)
            );
        }

        /// <summary>
        /// Copies objects once for each displacement, as COPY does with several displacements typed: two lines copied by (0, 50)
        /// and (0, 100) add four lines, the first two 50 above them and the last two 100 above. All the copies and the queued
        /// changes are one commit, one undo step, <c>REMOTE</c>, and the command line of the app and the selection of its user are
        /// not touched. Sends the queued changes with it.
        /// </summary>
        /// <typeparam name="T">The type of the objects given.</typeparam>
        /// <param name="objects">Objects read from this drawing.</param>
        /// <param name="displacements">The displacement of each set of copies, in the world; none makes no copy and sends nothing.</param>
        /// <returns>Copies of the new objects, each of the type of its source, each with a handle of its own (<see cref="HandleOf"/>): the copies of the first displacement in the order of the objects given, then those of the second, and so on.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the objects or the displacements are null.</exception>
        /// <exception cref="ArgumentException">Thrown when an object was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses, as <see cref="Move{T}"/> says. Nothing is applied.</exception>
        public IReadOnlyList<T> Copy<T>(IEnumerable<T> objects, IEnumerable<GeoVector2> displacements)
            where T : DxfEntity
        {
            if (displacements == null)
            {
                throw new ArgumentNullException(nameof(displacements));
            }

            var moves = new List<GeoVector2>(displacements);

            foreach (GeoVector2 displacement in moves)
            {
                Finite(nameof(displacements), displacement.X, displacement.Y);
            }

            return Edit(objects, handles =>
                moves.ConvertAll(d => Transform("copy", handles).Set("dx", d.X).Set("dy", d.Y))
            );
        }

        /// <summary>
        /// Turns objects about a base point, as ROTATE does: counter-clockwise, in radians, the angle taken from nought up to a
        /// whole turn as ROTATE takes it. Sends the queued changes with it.
        /// </summary>
        /// <typeparam name="T">The type of the objects given.</typeparam>
        /// <param name="objects">Objects read from this drawing.</param>
        /// <param name="basePoint">The point they turn about, in the world.</param>
        /// <param name="angle">The angle, in radians.</param>
        /// <returns>New copies of the objects as they are now, under the same handles, in the order given.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        /// <exception cref="ArgumentException">Thrown when an object was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses, as <see cref="Move{T}"/> says. Nothing is applied.</exception>
        public IReadOnlyList<T> Rotate<T>(IEnumerable<T> objects, GeoPoint2 basePoint, double angle)
            where T : DxfEntity
        {
            Finite(nameof(basePoint), basePoint.X, basePoint.Y);
            Finite(nameof(angle), angle);
            return Edit(objects, handles =>
                Transform("rotate", handles).Set("x", basePoint.X).Set("y", basePoint.Y).Set("angle", angle)
            );
        }

        /// <summary>
        /// Scales objects about a base point, as SCALE does: a circle of radius 10 scaled by 2 is one of radius 20. Sends the
        /// queued changes with it.
        /// </summary>
        /// <typeparam name="T">The type of the objects given.</typeparam>
        /// <param name="objects">Objects read from this drawing.</param>
        /// <param name="basePoint">The point that stays where it is, in the world.</param>
        /// <param name="factor">The factor, above nought.</param>
        /// <returns>New copies of the objects as they are now, under the same handles, in the order given.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        /// <exception cref="ArgumentException">Thrown when an object was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite or the factor is not above nought.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses, as <see cref="Move{T}"/> says. Nothing is applied.</exception>
        public IReadOnlyList<T> Scale<T>(IEnumerable<T> objects, GeoPoint2 basePoint, double factor)
            where T : DxfEntity
        {
            Finite(nameof(basePoint), basePoint.X, basePoint.Y);
            Positive(nameof(factor), factor, "A scale factor is a finite number above nought.");
            return Edit(objects, handles =>
                Transform("scale", handles).Set("x", basePoint.X).Set("y", basePoint.Y).Set("factor", factor)
            );
        }

        /// <summary>
        /// Mirrors objects across the line through two points, as MIRROR does: a text stays readable under MIRRTEXT 0, a
        /// dimension too. Sends the queued changes with it.
        /// </summary>
        /// <typeparam name="T">The type of the objects given.</typeparam>
        /// <param name="objects">Objects read from this drawing.</param>
        /// <param name="first">The first point of the mirror line, in the world.</param>
        /// <param name="second">The second point; the app refuses a line no longer than its tolerance.</param>
        /// <param name="eraseSource">Whether the objects are mirrored where they stand rather than copied; false, as MIRROR's default.</param>
        /// <returns>With <paramref name="eraseSource"/> false copies of the new objects, in the order given; else new copies of the objects as they are now, under the same handles.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        /// <exception cref="ArgumentException">Thrown when an object was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses, as <see cref="Move{T}"/> says, or the two points are not a line. Nothing is applied.</exception>
        public IReadOnlyList<T> Mirror<T>(
            IEnumerable<T> objects,
            GeoPoint2 first,
            GeoPoint2 second,
            bool eraseSource = false
        )
            where T : DxfEntity
        {
            Finite(nameof(first), first.X, first.Y);
            Finite(nameof(second), second.X, second.Y);
            return Edit(objects, handles =>
                Transform("mirror", handles)
                    .Set("x", first.X)
                    .Set("y", first.Y)
                    .Set("x2", second.X)
                    .Set("y2", second.Y)
                    .Set("eraseSource", eraseSource)
            );
        }

        /// <summary>
        /// Offsets a curve to the side of a point, as one pick of OFFSET with a distance typed: a line from (0, 0) to (100, 0)
        /// offset by 5 toward (50, 10) adds a line from (0, 5) to (100, 5) on the layer of the curve, which is kept. Sends the
        /// queued changes with it.
        /// </summary>
        /// <param name="curve">A curve read from this drawing: a line, arc, circle, ellipse, polyline, spline, xline or ray.</param>
        /// <param name="distance">The distance, above nought (the app refuses one the tolerance calls nought).</param>
        /// <param name="side">The point on the side to offset to, in the world, not on the curve.</param>
        /// <returns>Copies of the curves the offset added, each with a handle of its own.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the curve is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the curve was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite or the distance is not above nought.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses, as <see cref="Move{T}"/> says, or the curve is not one OFFSET takes, the side is on the curve, or the offset makes no curve. Nothing is applied.</exception>
        public IReadOnlyList<DxfCurve> Offset(DxfCurve curve, double distance, GeoPoint2 side)
        {
            if (curve == null)
            {
                throw new ArgumentNullException(nameof(curve));
            }

            Positive(nameof(distance), distance, "An offset distance is a finite number above nought.");
            Finite(nameof(side), side.X, side.Y);
            return Edit(new[] { curve }, handles => OffsetOperation((string)handles[0], distance, side, false));
        }

        /// <summary>
        /// Offsets a curve through a point, as OFFSET with its Through option does, and erases the curve where asked, as its Erase
        /// option does: a line from (0, 0) to (100, 0) offset through (50, 30) adds a line from (0, 30) to (100, 30) on the layer of
        /// the curve. Nothing is typed in the app, so the command line of its user is left as it was, and OFFSET's remembered
        /// settings are not changed. Needs the feature <c>offsetThrough</c> in <see cref="CadApplication.Features"/>: an older app
        /// would take the request for an offset by a distance of nought, so the call is refused before anything is sent. Sends the queued
        /// changes with it.
        /// </summary>
        /// <param name="curve">A curve read from this drawing: a line, arc, circle, ellipse, polyline, spline, xline or ray.</param>
        /// <param name="through">The point the new curve passes through, in the world, not on the curve.</param>
        /// <param name="eraseSource">Whether the curve is erased in the same undo step.</param>
        /// <returns>Copies of the curves the offset added, each with a handle of its own.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the curve is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the curve was not read from this drawing.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app is of a version that does not announce <c>offsetThrough</c> (the words say to update OpenCAD2D), or refuses, as <see cref="Move{T}"/> says, or the curve is not one OFFSET takes, the point is on the curve, or the offset makes no curve. Nothing is applied.</exception>
        public IReadOnlyList<DxfCurve> Offset(DxfCurve curve, GeoPoint2 through, bool eraseSource)
        {
            if (curve == null)
            {
                throw new ArgumentNullException(nameof(curve));
            }

            Finite(nameof(through), through.X, through.Y);
            RequireOffsetThrough();
            return Edit(new[] { curve }, handles => OffsetOperation((string)handles[0], null, through, eraseSource));
        }

        /// <summary>
        /// Offsets the curve of a handle as <see cref="Offset(DxfCurve, GeoPoint2, bool)"/> and <see cref="Offset(DxfCurve, double, GeoPoint2)"/>
        /// do, from the handle alone: no object is read first.
        /// </summary>
        /// <param name="handle">The handle of a curve of the drawing.</param>
        /// <param name="distance">The distance above nought, or null for through the point.</param>
        /// <param name="point">The point on the side to offset to, or to go through.</param>
        /// <param name="eraseSource">Whether the curve is erased in the same undo step.</param>
        /// <returns>The handles of the curves the offset added.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite or the distance is not above nought.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses, as <see cref="Offset(DxfCurve, GeoPoint2, bool)"/> says. Nothing is applied.</exception>
        internal IReadOnlyList<string> OffsetHandle(string handle, double? distance, GeoPoint2 point, bool eraseSource)
        {
            Finite(nameof(point), point.X, point.Y);

            if (!distance.HasValue || eraseSource)
            {
                RequireOffsetThrough();
            }

            if (distance.HasValue)
            {
                Positive(nameof(distance), distance.Value, "An offset distance is a finite number above nought.");
            }

            JsonObject answer = Send(
                new List<JsonObject> { OffsetOperation(handle, distance, point, eraseSource) },
                new List<string>(),
                true
            );
            var made = new List<string>();

            foreach (object list in answer.GetArray("edited"))
            {
                foreach (object item in RequireArray(list, "edited handles"))
                {
                    made.Add(RequireString(item, "edited handle"));
                }
            }

            return made;
        }

        /// <summary>Refuses, before anything is sent, an offset through a point or with the source erased on an app that does not take them.</summary>
        /// <exception cref="CadRemoteException">Thrown when the app does not announce <c>offsetThrough</c>.</exception>
        private void RequireOffsetThrough()
        {
            if (!AppAnnounces("offsetThrough"))
            {
                throw new CadRemoteException(
                    "This app is of a version that cannot offset through a point or erase the source: update OpenCAD2D, or offset by a distance with the source kept."
                );
            }
        }

        /// <summary>The edit operation of an offset: with a distance it is as the earlier versions sent it, without one it goes through the point.</summary>
        private static JsonObject OffsetOperation(string handle, double? distance, GeoPoint2 point, bool eraseSource)
        {
            JsonObject operation = new JsonObject()
                .Set("op", "offset")
                .Set("handle", handle)
                .Set("x", point.X)
                .Set("y", point.Y);

            if (distance.HasValue)
            {
                operation.Set("distance", distance.Value);
            }
            else
            {
                operation.Set("through", true);
            }

            return eraseSource ? operation.Set("eraseSource", true) : operation;
        }

        /// <summary>
        /// Copies the objects of the handles once for each displacement, as <see cref="Copy{T}(IEnumerable{T}, IEnumerable{GeoVector2})"/>
        /// does, but from the handles alone: no object is read first, so an object <see cref="GetObject"/> does not give (a viewport)
        /// is copied too. Sends the queued changes with it.
        /// </summary>
        /// <param name="handles">The handles of objects of the drawing, in any layout.</param>
        /// <param name="displacements">The displacements, in the world; none sends nothing.</param>
        /// <returns>The handles of the copies, those of the first displacement first, in the order of the handles given.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a number is not finite.</exception>
        /// <exception cref="CadRemoteException">Thrown when the app refuses: an object is gone, inside a block or on a locked layer. Nothing is applied.</exception>
        internal IReadOnlyList<string> CopyHandles(
            IReadOnlyList<string> handles,
            IReadOnlyList<GeoVector2> displacements
        )
        {
            var made = new List<string>();

            if (handles.Count == 0 || displacements.Count == 0)
            {
                return made;
            }

            var named = new JsonArray(handles.Cast<object>());
            var edits = new List<JsonObject>();

            foreach (GeoVector2 displacement in displacements)
            {
                Finite(nameof(displacements), displacement.X, displacement.Y);
                edits.Add(Transform("copy", named).Set("dx", displacement.X).Set("dy", displacement.Y));
            }

            JsonObject answer = Send(edits, new List<string>(), true);

            foreach (object list in answer.GetArray("edited"))
            {
                foreach (object handle in RequireArray(list, "edited handles"))
                {
                    made.Add(RequireString(handle, "edited handle"));
                }
            }

            return made;
        }

        /// <summary>Moves objects by handle without reading them first or packing the moved entities back.</summary>
        internal void MoveHandles(IReadOnlyList<string> handles, GeoVector2 displacement)
        {
            Finite(nameof(displacement), displacement.X, displacement.Y);

            if (handles.Count == 0)
            {
                return;
            }

            JsonArray named = ResolveHandles(handles);
            Send(
                new List<JsonObject> { Transform("move", named).Set("dx", displacement.X).Set("dy", displacement.Y) },
                new List<string>(),
                true
            );
        }

        /// <summary>Rotates objects by handle without reading them first or packing the rotated entities back.</summary>
        internal void RotateHandles(IReadOnlyList<string> handles, GeoPoint2 basePoint, double angle)
        {
            Finite(nameof(basePoint), basePoint.X, basePoint.Y);
            Finite(nameof(angle), angle);

            if (handles.Count == 0)
            {
                return;
            }

            JsonArray named = ResolveHandles(handles);
            Send(
                new List<JsonObject>
                {
                    Transform("rotate", named).Set("x", basePoint.X).Set("y", basePoint.Y).Set("angle", angle),
                },
                new List<string>(),
                true
            );
        }

        /// <summary>Scales objects by handle without reading them first or packing the scaled entities back.</summary>
        internal void ScaleHandles(IReadOnlyList<string> handles, GeoPoint2 basePoint, double factor)
        {
            Finite(nameof(basePoint), basePoint.X, basePoint.Y);
            Positive(nameof(factor), factor, "A scale factor is a finite number above nought.");

            if (handles.Count == 0)
            {
                return;
            }

            JsonArray named = ResolveHandles(handles);
            Send(
                new List<JsonObject>
                {
                    Transform("scale", named).Set("x", basePoint.X).Set("y", basePoint.Y).Set("factor", factor),
                },
                new List<string>(),
                true
            );
        }

        private JsonArray ResolveHandles(IReadOnlyList<string> handles)
        {
            var named = new JsonArray();

            for (int i = 0; i < handles.Count; i++)
            {
                named.Add(Resolve(handles[i]));
            }

            return named;
        }

        private static JsonObject Transform(string how, JsonArray handles) =>
            new JsonObject().Set("op", "transform").Set("how", how).Set("handles", handles);

        /// <summary>Refuses a number that is not finite, which the request cannot carry.</summary>
        private static void Finite(string name, params double[] numbers)
        {
            foreach (double number in numbers)
            {
                if (!(Math.Abs(number) <= double.MaxValue))
                {
                    throw new ArgumentOutOfRangeException(name, number, "A number of an edit is finite.");
                }
            }
        }

        /// <summary>Refuses a number that is not finite and above nought.</summary>
        private static void Positive(string name, double number, string message)
        {
            if (!(number > 0.0 && number <= double.MaxValue))
            {
                throw new ArgumentOutOfRangeException(name, number, message);
            }
        }

        /// <summary>
        /// Sends the queue and an edit operation as one commit and reads the objects it gave back. None given is no commit,
        /// and the queue stays.
        /// </summary>
        /// <param name="objects">The objects, which this drawing gave.</param>
        /// <param name="operation">Makes the operation of the edit from the handles of the objects.</param>
        private IReadOnlyList<T> Edit<T>(IEnumerable<T> objects, Func<JsonArray, JsonObject> operation)
            where T : DxfEntity => Edit(objects, handles => new[] { operation(handles) });

        /// <summary>
        /// Sends the queue and several edit operations as one commit and reads the objects they gave back, those of the first
        /// operation first. None given is no commit, and the queue stays.
        /// </summary>
        /// <param name="objects">The objects, which this drawing gave.</param>
        /// <param name="operations">Makes the operations of the edit from the handles of the objects.</param>
        private IReadOnlyList<T> Edit<T>(IEnumerable<T> objects, Func<JsonArray, IReadOnlyList<JsonObject>> operations)
            where T : DxfEntity
        {
            if (objects == null)
            {
                throw new ArgumentNullException(nameof(objects));
            }

            var handles = new JsonArray();

            foreach (T entity in objects)
            {
                string handle = HandleOf(entity ?? throw new ArgumentNullException(nameof(objects)));

                if (handle == null)
                {
                    throw new ArgumentException(
                        "An edit takes objects read from this drawing with GetObject or GetObjects, or given back by an edit.",
                        nameof(objects)
                    );
                }

                handles.Add(handle);
            }

            var results = new List<T>();

            if (handles.Count == 0)
            {
                return results;
            }

            IReadOnlyList<JsonObject> edits = operations(handles);

            if (edits.Count == 0)
            {
                return results;
            }

            JsonObject answer = Send(edits, new List<string>());

            foreach (DxfEntity made in Objects(answer.GetObject("objects") ?? new JsonObject()))
            {
                if (!(made is T typed))
                {
                    throw new CadRemoteException(
                        "The app returned a " + made.GetType().Name + " where a " + typeof(T).Name + " was expected."
                    );
                }

                results.Add(typed);
            }

            return results;
        }
    }
}
