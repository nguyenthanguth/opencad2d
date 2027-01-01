using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The grips of a multileader: each leader line's vertices, where its leader lands, the end of the landing, and the content.</summary>
    public static partial class CadGrips
    {
        /// <summary>What a grip of a multileader stands for.</summary>
        internal enum MLeaderRole
        {
            /// <summary>A vertex of a leader line of its own, the first the arrowhead's: moves it.</summary>
            Vertex,

            /// <summary>Where the leader meets its landing, the last vertex of its lines: moves it (and the lines' ends with it).</summary>
            Landing,

            /// <summary>The far end of the landing, where it meets the content: moves the content and the landings.</summary>
            LandingEnd,

            /// <summary>The words or the block: moves the content and the landings, the leader lines' own vertices staying.</summary>
            Content,

            /// <summary>The width triangle of MText content: sets the wrapping width of the words.</summary>
            TextWidth,
        }

        internal sealed class MLeaderGrip
        {
            internal MLeaderGrip(
                CadGripKind kind,
                GeoPoint3 point,
                MLeaderRole role,
                int leader,
                int line,
                int vertex,
                GeoVector2 direction = default
            )
            {
                Kind = kind;
                Point = point;
                Role = role;
                Leader = leader;
                Line = line;
                Vertex = vertex;
                Direction = direction;
            }

            internal CadGripKind Kind { get; }

            internal GeoPoint3 Point { get; }

            internal MLeaderRole Role { get; }

            /// <summary>The index of the leader (90) a vertex or landing belongs to; -1 for the content.</summary>
            internal int Leader { get; }

            /// <summary>The index of the leader line (91) a vertex or a landing is read and moved through.</summary>
            internal int Line { get; }

            /// <summary>The index of the vertex in its line.</summary>
            internal int Vertex { get; }

            /// <summary>The direction a triangle grip points along; default for plain square grips.</summary>
            internal GeoVector2 Direction { get; }
        }

        /// <summary>
        /// The grips of a multileader, as AutoCAD 2021 shows them: for each leader in its order, the own vertices of each of
        /// its lines (the arrowhead first), then where the leader lands, then the far end of its landing where it has one;
        /// last the content, the words' location or the block's position. A leader with one line of two vertices and words has
        /// four: the arrowhead, the landing, the landing's end and the words.
        /// </summary>
        private static List<MLeaderGrip> MLeaderGripList(DxfMLeader mleader)
        {
            var list = new List<MLeaderGrip>();

            try
            {
                foreach (int leader in mleader.GetLeaderIndexes())
                {
                    IReadOnlyList<int> lines = mleader.GetLeaderLineIndexes(leader);

                    if (lines.Count == 0)
                    {
                        continue;
                    }

                    foreach (int line in lines)
                    {
                        // The last vertex of every line is the landing, the leader's: its own are those before it.
                        for (int v = 0; v < mleader.VerticesCount(line) - 1; v++)
                        {
                            list.Add(
                                new MLeaderGrip(
                                    CadGripKind.Vertex,
                                    mleader.GetVertex(line, v),
                                    MLeaderRole.Vertex,
                                    leader,
                                    line,
                                    v
                                )
                            );
                        }
                    }

                    int first = lines[0];
                    int count = mleader.VerticesCount(first);

                    if (count == 0)
                    {
                        continue;
                    }

                    GeoPoint3 landing = mleader.GetVertex(first, count - 1);
                    list.Add(
                        new MLeaderGrip(CadGripKind.Vertex, landing, MLeaderRole.Landing, leader, first, count - 1)
                    );

                    // The dogleg runs from the landing to the content, as long as it is drawn.
                    bool hasDogleg =
                        mleader.EnableLanding
                        && mleader.EnableDogleg
                        && mleader.LeaderLineType != DxfLeaderType.SplineLeader;
                    double length = hasDogleg ? mleader.GetDoglegLength(leader) * mleader.Scale : 0.0;
                    GeoVector3 way = mleader.GetDogleg(leader);

                    if (length > Tolerance.Default.EqualPoint && way.Length > 0.0)
                    {
                        GeoPoint3 end = landing.Add(way.Normalize().Multiply(length));
                        list.Add(
                            new MLeaderGrip(CadGripKind.End, end, MLeaderRole.LandingEnd, leader, first, count - 1)
                        );
                    }
                }

                switch (mleader.ContentType)
                {
                    case DxfContentType.MTextContent:
                        list.Add(
                            new MLeaderGrip(
                                CadGripKind.Insertion,
                                mleader.TextLocation,
                                MLeaderRole.Content,
                                -1,
                                -1,
                                -1
                            )
                        );
                        AddMLeaderTextWidthGrip(mleader, list);
                        break;
                    case DxfContentType.BlockContent:
                        list.Add(
                            new MLeaderGrip(
                                CadGripKind.Insertion,
                                mleader.BlockPosition,
                                MLeaderRole.Content,
                                -1,
                                -1,
                                -1
                            )
                        );
                        break;
                }
            }
            catch (ArgumentException)
            {
                // A multileader whose record the library cannot read through has the grips it read before.
            }
            catch (InvalidOperationException) { }

            return list;
        }

        /// <summary>The multileader grip at <paramref name="gripIndex"/>, or null where there is none.</summary>
        internal static MLeaderGrip MLeaderGripAt(DxfMLeader mleader, int gripIndex)
        {
            List<MLeaderGrip> list = MLeaderGripList(mleader);
            return gripIndex >= 0 && gripIndex < list.Count ? list[gripIndex] : null;
        }

        /// <summary>
        /// Sets the length of a multileader's landing dogleg from <paramref name="gripIndex"/> to <paramref name="target"/>
        /// (projected along the dogleg direction): dragging the landing start keeps the content where it stands, while dragging
        /// the landing end keeps the landing start where it stands. False where the grip has no dogleg or the length is below nought.
        /// </summary>
        internal static bool LengthenLandingAt(DxfEntity entity, int gripIndex, GeoPoint2 target)
        {
            if (!(entity is DxfMLeader mleader))
            {
                return false;
            }

            MLeaderGrip grip = MLeaderGripAt(mleader, gripIndex);

            if (grip == null || (grip.Role != MLeaderRole.Landing && grip.Role != MLeaderRole.LandingEnd))
            {
                return false;
            }

            double scale = mleader.Scale;

            if (
                !mleader.EnableLanding
                || !mleader.EnableDogleg
                || mleader.LeaderLineType == DxfLeaderType.SplineLeader
                || !(scale > 0.0)
            )
            {
                return false;
            }

            GeoVector3 way = mleader.GetDogleg(grip.Leader);

            if (way.Length <= Tolerance.Default.EqualVector)
            {
                return false;
            }

            GeoVector3 unit = way.Normalize();
            double oldDrawn = mleader.GetDoglegLength(grip.Leader) * scale;
            GeoPoint3 landing = mleader.GetVertex(grip.Line, grip.Vertex);
            GeoPoint3 end = landing.Add(unit.Multiply(oldDrawn));
            double newDrawn =
                grip.Role == MLeaderRole.Landing
                    ? (end.X - target.X) * unit.X + (end.Y - target.Y) * unit.Y
                    : (target.X - landing.X) * unit.X + (target.Y - landing.Y) * unit.Y;

            if (double.IsNaN(newDrawn) || double.IsInfinity(newDrawn) || newDrawn < 0.0)
            {
                return false;
            }

            GeoPoint3 contentBefore =
                mleader.ContentType == DxfContentType.BlockContent ? mleader.BlockPosition : mleader.TextLocation;
            mleader.SetDoglegLength(grip.Leader, newDrawn / scale);

            if (grip.Role == MLeaderRole.Landing)
            {
                GeoPoint3 contentAfter =
                    mleader.ContentType == DxfContentType.BlockContent ? mleader.BlockPosition : mleader.TextLocation;
                GeoVector3 shift = contentBefore - contentAfter;

                if (shift.Length > Tolerance.Default.EqualPoint)
                {
                    mleader.MoveMLeader(shift, DxfMoveType.MoveContentAndDoglegPoints);
                }
            }
            else
            {
                GeoPoint3 landingAfter = mleader.GetVertex(grip.Line, grip.Vertex);
                GeoVector3 shift = landing - landingAfter;

                if (shift.Length > Tolerance.Default.EqualPoint)
                {
                    mleader.MoveMLeader(shift, DxfMoveType.MoveContentAndDoglegPoints);
                }
            }

            return true;
        }

        /// <summary>Commits Lengthen Landing on a multileader's landing grip as one undo step.</summary>
        internal static CadEditResult LengthenLanding(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 target
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (!(document.FindEntity(handle) is DxfMLeader mleader))
            {
                return CadEditResult.Refuse(CadTexts.Format("error.grips.the-drawing-has-no-multileader", handle));
            }

            if (CadLayerEditor.IsLocked(document.Database, mleader.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            MLeaderGrip grip = MLeaderGripAt(mleader, gripIndex);

            if (grip == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.grips.the-multileader-has-no-grip", gripIndex));
            }

            if (grip.Role != MLeaderRole.Landing && grip.Role != MLeaderRole.LandingEnd)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.only-a-landing-grip-can-be"));
            }

            if (!LengthenLandingAt(mleader.Clone(), gripIndex, target))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-landing-length-cannot-be-negative"));
            }

            string was = mleader
                .GetDoglegLength(grip.Leader)
                .ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            return Reshape(document, handle, "Landing distance", was, null, () => // not translated: the name of an edit, read by programs
                LengthenLandingAt(document.FindEntity(handle), gripIndex, target)
            );
        }

        /// <summary>
        /// Inserts a new vertex on a multileader's leader line right after <paramref name="gripIndex"/>'s vertex at
        /// <paramref name="target"/> (leaving the landing vertex untouched). Used by both hover preview and
        /// <see cref="AddVertex"/>.
        /// </summary>
        internal static bool AddMLeaderVertexAt(DxfEntity entity, int gripIndex, GeoPoint2 target)
        {
            if (!(entity is DxfMLeader mleader) || !target.IsValid)
            {
                return false;
            }

            MLeaderGrip grip = MLeaderGripAt(mleader, gripIndex);

            if (grip == null || grip.Role != MLeaderRole.Vertex)
            {
                return false;
            }

            int count = mleader.VerticesCount(grip.Line);

            if (grip.Vertex < 0 || grip.Vertex >= count - 1)
            {
                return false;
            }

            var prefix = new GeoPoint3[grip.Vertex + 1];

            for (int i = 0; i <= grip.Vertex; i++)
            {
                prefix[i] = mleader.GetVertex(grip.Line, i);
            }

            mleader.AddFirstVertex(grip.Line, prefix[0]);

            for (int i = 1; i <= grip.Vertex; i++)
            {
                mleader.SetVertex(grip.Line, i, prefix[i]);
            }

            mleader.SetVertex(grip.Line, grip.Vertex + 1, new GeoPoint3(target.X, target.Y, grip.Point.Z));
            return true;
        }

        private static CadEditResult AddMLeaderVertex(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 point
        )
        {
            var mleader = (DxfMLeader)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, mleader.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            MLeaderGrip grip = MLeaderGripAt(mleader, gripIndex);

            if (grip == null || grip.Role != MLeaderRole.Vertex)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.grips.the-multileader-has-no-vertex-grip", gripIndex)
                );
            }

            if (!point.IsValid)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-vertex-point-is-not-valid"));
            }

            return Reshape(
                document,
                handle,
                "Add vertex", // not translated: the name of an edit, read by programs
                CadCommands.Values(grip.Point.X, grip.Point.Y),
                CadCommands.Values(point.X, point.Y),
                () => AddMLeaderVertexAt(document.FindEntity(handle), gripIndex, point)
            );
        }

        private static CadEditResult RemoveMLeaderVertex(CadDocument document, string handle, int gripIndex)
        {
            var mleader = (DxfMLeader)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, mleader.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            MLeaderGrip grip = MLeaderGripAt(mleader, gripIndex);

            if (grip == null || grip.Role != MLeaderRole.Vertex)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.grips.the-multileader-has-no-vertex-grip", gripIndex)
                );
            }

            if (mleader.VerticesCount(grip.Line) <= 2)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.a-leader-line-keeps-two-vertices"));
            }

            return Reshape(
                document,
                handle,
                "Remove vertex", // not translated: the name of an edit, read by programs
                CadCommands.Values(grip.Point.X, grip.Point.Y),
                null,
                () =>
                {
                    var m = (DxfMLeader)document.FindEntity(handle);

                    for (int i = grip.Vertex; i >= 1; i--)
                    {
                        m.SetVertex(grip.Line, i, m.GetVertex(grip.Line, i - 1));
                    }

                    m.RemoveFirstVertex(grip.Line);
                    return true;
                }
            );
        }

        /// <summary>The defined width of the words at every annotation scale, as Properties writes it.</summary>
        private static void SetMLeaderTextWidth(DxfMLeader mleader, double width) =>
            mleader.EditMLeaderAtEachScale(() => CadPropertyEditor.EditWords(mleader, words => words.Width = width));

        private static void AddMLeaderTextWidthGrip(DxfMLeader mleader, List<MLeaderGrip> list)
        {
            DxfMText mtext = mleader.MText;

            if (mtext == null || !(mtext.Width > Tolerance.Default.EqualPoint))
            {
                return;
            }

            GeoVector2 along = Unit(
                new GeoVector2(mtext.ReadingDirection.X, mtext.ReadingDirection.Y),
                new GeoVector2(1.0, 0.0)
            );
            int col = ((int)mtext.Attachment - 1) % 3;
            double sign = col == 2 ? -1.0 : 1.0;
            double width = mtext.Width;
            double reach = col == 1 ? width / 2.0 : width;
            GeoVector2 way = along * sign;
            GeoPoint3 loc = mleader.TextLocation;
            GeoPoint3 at = new GeoPoint3(loc.X + way.X * reach, loc.Y + way.Y * reach, loc.Z);
            list.Add(new MLeaderGrip(CadGripKind.MLeaderTextWidth, at, MLeaderRole.TextWidth, -1, -1, -1, way));
        }

        private static void MLeaderGrips(DxfMLeader mleader, Action<CadGripKind, GeoPoint2, GeoVector2> add)
        {
            foreach (MLeaderGrip grip in MLeaderGripList(mleader))
            {
                add(grip.Kind, new GeoPoint2(grip.Point.X, grip.Point.Y), grip.Direction);
            }
        }

        /// <summary>Computes the new MText wrapping width for dragging a <see cref="MLeaderRole.TextWidth"/> grip to <paramref name="to"/>.</summary>
        private static bool TryComputeMLeaderTextWidth(
            DxfMLeader mleader,
            MLeaderGrip grip,
            GeoPoint2 to,
            out double newWidth,
            out string refusal
        )
        {
            newWidth = 0.0;
            refusal = null;
            DxfMText beforeText = mleader.MText;

            if (beforeText == null)
            {
                refusal = CadTexts.Get("error.grips.the-multileader-has-no-mtext-content");
                return false;
            }

            GeoPoint3 loc = mleader.TextLocation;
            double proj = (to.X - loc.X) * grip.Direction.X + (to.Y - loc.Y) * grip.Direction.Y;
            int col = ((int)beforeText.Attachment - 1) % 3;
            double computed = Math.Max(0.0, col == 1 ? 2.0 * proj : proj);

            if (!Guard.IsFinite(computed))
            {
                refusal = CadTexts.Get("error.grips.the-text-width-is-not-finite");
                return false;
            }

            newWidth = computed;
            return true;
        }

        /// <summary>
        /// A grip of a multileader dragged to a point. A leader line's vertex goes there; the landing goes there with the ends of
        /// the leader's lines, the content and the other landings following as the library moves them (see
        /// <see cref="DxfMLeader.SetVertex"/>); the far end of a landing and the content move the content and the landings by the
        /// way the grip goes (<see cref="DxfMoveType.MoveContentAndDoglegPoints"/>), the leader lines' own vertices staying where
        /// they are.
        /// </summary>
        private static CadEditResult DragMLeader(
            CadDocument document,
            DxfMLeader mleader,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            List<MLeaderGrip> list = MLeaderGripList(mleader);

            if (gripIndex >= list.Count)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.grips.the-multileader-has-no-grip", gripIndex));
            }

            MLeaderGrip grip = list[gripIndex];

            if (grip.Role == MLeaderRole.TextWidth)
            {
                if (!TryComputeMLeaderTextWidth(mleader, grip, to, out double newWidth, out string refusal))
                {
                    return CadEditResult.Refuse(refusal);
                }

                return Reshape(document, handle, property, was, went, () =>
                {
                    var m = (DxfMLeader)document.FindEntity(handle);

                    if (m.MText == null)
                    {
                        return false;
                    }

                    SetMLeaderTextWidth(m, newWidth);
                    return true;
                });
            }

            return Reshape(document, handle, property, was, went, () =>
            {
                var m = (DxfMLeader)document.FindEntity(handle);

                if (grip.Role == MLeaderRole.Vertex || grip.Role == MLeaderRole.Landing)
                {
                    m.SetVertex(grip.Line, grip.Vertex, new GeoPoint3(to.X, to.Y, grip.Point.Z));
                }
                else
                {
                    m.MoveMLeader(
                        new GeoVector3(to.X - grip.Point.X, to.Y - grip.Point.Y, 0.0),
                        DxfMoveType.MoveContentAndDoglegPoints
                    );
                }

                return true;
            });
        }
    }
}
