using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// 3DPOLY as AutoCAD 2021's console asks it: "Specify start point of polyline:", then "Specify endpoint of line or
    /// [Undo]:" for the first two endpoints and "Specify endpoint of line or [Close/Undo]:" from the third, Enter ending it. The
    /// result is one 3D polyline, a POLYLINE of flag 8 whose vertices are of flag 32. The presenter's points are those of a
    /// plane, so a Z typed (<c>10,0,5</c>) is read and left out: every vertex is on Z 0.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Polyline3d(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.poly3d.specify-start-point-of-polyline"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            var points = new List<GeoPoint3> { InputPoint3(c) };
            string handle = null;
            Dictionary<string, double> before = KeepLastDrawn(c.Session);

            // ARC and the next LINE go on from the last segment, and LASTANGLE reads its way, as after LINE.
            void Remember(GeoPoint3 from, GeoPoint3 to) => RememberLast(c, P2(to), RanAlong(c, from, to), false, to.Z);

            while (true)
            {
                GeoPoint3 last = points[points.Count - 1];
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.poly3d.specify-endpoint-of-line"),
                        P2(last),
                        points.Count >= 3 ? new[] { "Close", "Undo" } : new[] { "Undo" }
                    )
                    .FromZ(last.Z);

                if (c.Input.Is("Undo"))
                {
                    if (points.Count == 1)
                    {
                        c.Write(CadTexts.Get("cmd.common.already-undone"));
                        continue;
                    }

                    if (points.Count == 2)
                    {
                        EraseAll(c, new[] { handle });
                        handle = null;
                    }
                    else
                    {
                        string growing = handle;
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, growing) }, s =>
                            ((DxfPolyline3d)s.Document.FindEntity(growing)).Last().Erase()
                        );
                    }

                    points.RemoveAt(points.Count - 1);
                    c.Session.SetLastPoint(points[points.Count - 1]);

                    if (points.Count >= 2)
                    {
                        Remember(points[points.Count - 2], points[points.Count - 1]);
                    }
                    else
                    {
                        PutBackLastDrawn(c.Session, before);
                    }
                }
                else if (c.Input.Is("Close"))
                {
                    string growing = handle;
                    c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, growing) }, s =>
                        ((DxfPolyline3d)s.Document.FindEntity(growing)).Closed = true
                    );
                    Remember(last, points[0]);
                    yield break;
                }
                else if (c.Input.IsPoint)
                {
                    GeoPoint3 next = InputPoint3(c);

                    if (handle == null)
                    {
                        GeoPoint3 first = last;
                        handle = AddedHandle(
                            c.Apply(null, s =>
                                s.Append(
                                    c.Space,
                                    Current(
                                        c,
                                        new DxfPolyline3d(DxfPoly3dType.SimplePoly, new[] { first, next }, false)
                                    )
                                )
                            )
                        );

                        if (handle == null)
                        {
                            yield break;
                        }
                    }
                    else
                    {
                        string growing = handle;
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, growing) }, s =>
                            ((DxfPolyline3d)s.Document.FindEntity(growing)).AppendVertex(new DxfPolylineVertex3d(next))
                        );
                    }

                    points.Add(next);
                    Remember(last, next);
                }
                else
                {
                    yield break;
                }
            }
        }
    }
}
