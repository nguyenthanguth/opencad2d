using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// MLEADEREDIT (MLE), AIMLEADEREDITADD and AIMLEADEREDITREMOVE, as AutoCAD 2021's (its prompts probed in its console):
    /// "Select a multileader:" (looping with "Object selected was not a multileader." or "1 was on a locked layer."), then
    /// "Specify leader arrowhead location or [Remove leaders]:" (for MLEADEREDIT and AIMLEADEREDITADD), each point given
    /// adding a leader line whose arrowhead stands there on the multileader's plane (as
    /// <see cref="DxfMLeader.AddLeaderLine(GeoPoint3)"/> adds one), and under Remove leaders (or AIMLEADEREDITREMOVE)
    /// "Specify leaders to remove or [Add leaders]:", the leader line picked taken away; Enter ends it, each change one
    /// edit of the command's one undo step. An annotative multileader has each change made in the context of every scale it
    /// is shown at, not in its default's alone: a line added for an arrowhead on the right of words lands against their
    /// right end at each scale, as AutoCAD 2021 lands it.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> MLeaderEdit(CadCommandContext c) => MLeaderEdit(c, true);

        private static IEnumerable<CadPrompt> MLeaderEditRemove(CadCommandContext c) => MLeaderEdit(c, false);

        private static IEnumerable<CadPrompt> MLeaderEdit(CadCommandContext c, bool adding)
        {
            string handle;

            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.mleader-edit.select-a-multileader"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                handle = c.Input.Handles[0];
                DxfEntity entity = c.Document.FindEntity(handle);

                if (!(entity is DxfMLeader))
                {
                    c.Write(CadTexts.Get("cmd.mleader-edit.object-selected-was-not-a-multileader"));
                    continue;
                }

                if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
                {
                    c.Write(CadCommandContext.LockedLine(1));
                    continue;
                }

                break;
            }

            while (true)
            {
                yield return adding
                    ? CadPrompt.ForPoint(
                        CadTexts.Get("cmd.mleader-edit.specify-leader-arrowhead-location"),
                        null,
                        new[] { "Remove leaders" }
                    )
                    : CadPrompt.ForPoint(
                        CadTexts.Get("cmd.mleader-edit.specify-leaders-to-remove"),
                        null,
                        new[] { "Add leaders" }
                    );

                if (c.Input.Is("Remove leaders") || c.Input.Is("Add leaders"))
                {
                    adding = c.Input.Is("Add leaders");
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 point = c.Input.Point;
                var mleader = (DxfMLeader)c.Document.FindEntity(handle);

                if (adding)
                {
                    ChangeLeaderLines(
                        c,
                        handle,
                        "Leader line added", // not translated: the name of an edit, read by programs
                        point,
                        m => m.AddLeaderLine(P3(point, MLeaderElevation(m))),
                        true
                    );
                    continue;
                }

                if (mleader.LeaderLineCount <= 1)
                {
                    c.Write(CadTexts.Get("cmd.mleader-edit.a-multileader-keeps-at-least-one"));
                    continue;
                }

                int line = NearestLeaderLine(mleader, point, c.Session.PickAperture);

                if (line < 0)
                {
                    c.Write(CadTexts.Get("cmd.mleader-edit.object-selected-was-not-a-multileader"));
                    continue;
                }

                ChangeLeaderLines(c, handle, "Leader line removed", point, m => m.RemoveLeaderLine(line)); // not translated: the name of an edit, read by programs
            }
        }

        /// <summary>
        /// The Z coordinate of a multileader's plane, as AutoCAD 2021 projects added leader arrowheads onto it regardless of
        /// current ELEVATION or explicit point Z.
        /// </summary>
        private static double MLeaderElevation(DxfMLeader mleader)
        {
            foreach (int leader in mleader.GetLeaderIndexes())
            {
                foreach (int line in mleader.GetLeaderLineIndexes(leader))
                {
                    return mleader.GetLastVertex(line).Z;
                }
            }

            if (mleader.ContentType == DxfContentType.MTextContent && mleader.HasContent())
            {
                return mleader.TextLocation.Z;
            }

            if (mleader.ContentType == DxfContentType.BlockContent && mleader.HasContent())
            {
                return mleader.BlockPosition.Z;
            }

            return mleader.GetPlane().Origin.Z;
        }

        /// <summary>
        /// Changes the leader lines of a multileader as one edit of the command, the point it was made at kept in the record.
        /// Where <paramref name="measured"/> the change is made with the words measured in the fonts the presenter reads (the
        /// folders of <see cref="CadDocument.Fonts"/> and the Fonts folder of Windows), as AutoCAD measures them: an arrowhead
        /// on the far side of one line of words then makes a leader of its own, landed against the right end of the ink.
        /// </summary>
        private static void ChangeLeaderLines(
            CadCommandContext c,
            string handle,
            string property,
            GeoPoint2 point,
            Action<DxfMLeader> change,
            bool measured = false
        )
        {
            var planned = new[]
            {
                new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, property, null, Values(point.X, point.Y)),
            };
            c.Apply(planned, s =>
            {
                if (!s.IsHandled(handle))
                {
                    // An annotative multileader has the change made in the context of each scale as well as in its record, as
                    // AutoCAD 2021's MLEADEREDIT makes it.
                    var mleader = (DxfMLeader)s.Document.FindEntity(handle);
                    using (measured ? Measuring(s.Document) : null)
                    {
                        mleader.EditMLeaderAtEachScale(() => change(mleader));
                    }
                }
            });
        }

        /// <summary>
        /// The index of the leader line of a multileader a point is nearest, within the pick aperture: the distance to the
        /// line through its vertices from its arrowhead; -1 where no line is within it.
        /// </summary>
        private static int NearestLeaderLine(DxfMLeader mleader, GeoPoint2 point, double aperture)
        {
            int found = -1;
            double nearest = double.PositiveInfinity;

            foreach (int leader in mleader.GetLeaderIndexes())
            {
                foreach (int line in mleader.GetLeaderLineIndexes(leader).OrderBy(i => i))
                {
                    int count = mleader.VerticesCount(line);
                    double distance = double.PositiveInfinity;

                    for (int i = 0; i < count; i++)
                    {
                        GeoPoint3 a = mleader.GetVertex(line, i);
                        GeoPoint3 b = i + 1 < count ? mleader.GetVertex(line, i + 1) : a;
                        distance = Math.Min(
                            distance,
                            SegmentDistance(new GeoPoint2(a.X, a.Y), new GeoPoint2(b.X, b.Y), point)
                        );
                    }

                    if (distance <= aperture && distance < nearest)
                    {
                        nearest = distance;
                        found = line;
                    }
                }
            }

            return found;
        }
    }
}
