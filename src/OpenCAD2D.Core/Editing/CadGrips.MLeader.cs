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
        private enum MLeaderRole
        {
            /// <summary>A vertex of a leader line of its own, the first the arrowhead's: moves it.</summary>
            Vertex,

            /// <summary>Where the leader meets its landing, the last vertex of its lines: moves it (and the lines' ends with it).</summary>
            Landing,

            /// <summary>The far end of the landing, where it meets the content: moves the content and the landings.</summary>
            LandingEnd,

            /// <summary>The words or the block: moves the content and the landings, the leader lines' own vertices staying.</summary>
            Content,
        }

        private sealed class MLeaderGrip
        {
            internal MLeaderGrip(CadGripKind kind, GeoPoint3 point, MLeaderRole role, int line, int vertex)
            {
                Kind = kind;
                Point = point;
                Role = role;
                Line = line;
                Vertex = vertex;
            }

            internal CadGripKind Kind { get; }

            internal GeoPoint3 Point { get; }

            internal MLeaderRole Role { get; }

            /// <summary>The index of the leader line (91) a vertex or a landing is read and moved through.</summary>
            internal int Line { get; }

            /// <summary>The index of the vertex in its line.</summary>
            internal int Vertex { get; }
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
                    list.Add(new MLeaderGrip(CadGripKind.Vertex, landing, MLeaderRole.Landing, first, count - 1));

                    // The dogleg runs from the landing to the content, as long as it is drawn.
                    double length = mleader.EnableDogleg ? mleader.GetDoglegLength(leader) * mleader.Scale : 0.0;
                    GeoVector3 way = mleader.GetDogleg(leader);

                    if (length > Tolerance.Default.EqualPoint && way.Length > 0.0)
                    {
                        GeoPoint3 end = landing.Add(way.Normalize().Multiply(length));
                        list.Add(new MLeaderGrip(CadGripKind.End, end, MLeaderRole.LandingEnd, first, count - 1));
                    }
                }

                switch (mleader.ContentType)
                {
                    case DxfContentType.MTextContent:
                        list.Add(
                            new MLeaderGrip(CadGripKind.Insertion, mleader.TextLocation, MLeaderRole.Content, -1, -1)
                        );
                        break;
                    case DxfContentType.BlockContent:
                        list.Add(
                            new MLeaderGrip(CadGripKind.Insertion, mleader.BlockPosition, MLeaderRole.Content, -1, -1)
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

        private static void MLeaderGrips(DxfMLeader mleader, Action<CadGripKind, double, double> add)
        {
            foreach (MLeaderGrip grip in MLeaderGripList(mleader))
            {
                add(grip.Kind, grip.Point.X, grip.Point.Y);
            }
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
                return CadEditResult.Refuse("The multileader has no grip " + gripIndex + ".");
            }

            MLeaderGrip grip = list[gripIndex];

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
