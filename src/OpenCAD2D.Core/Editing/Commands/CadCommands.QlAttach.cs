using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>QLATTACH, QLATTACHSET and QLDETACHSET, the Express Tools commands: leaders and their annotations.</summary>
    internal static partial class CadCommands
    {
        /// <summary>QLATTACH: an MTEXT, tolerance or block reference made the annotation of one leader picked.</summary>
        private static IEnumerable<CadPrompt> QlAttach(CadCommandContext c)
        {
            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.ql-attach.select-leader"));

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            if (!(c.Document.FindEntity(c.Input.Handles[0]) is DxfLeader leader))
            {
                c.Write(CadTexts.Get("cmd.ql-attach.wrong-object-type"));
                yield break;
            }

            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.ql-attach.select-annotation"));

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            DxfEntity note = c.Document.FindEntity(c.Input.Handles[0]);

            if (note == null || !CadLeaderNotes.Annotates(note))
            {
                c.Write(CadTexts.Get("cmd.ql-attach.wrong-object-type"));
                yield break;
            }

            if (CadLayerEditor.IsLocked(c.Database, leader.Layer))
            {
                c.Write(CadCommandContext.LockedLine(1));
                yield break;
            }

            Annotate(c, new[] { (leader, note) });
        }

        /// <summary>
        /// QLATTACHSET: each leader selected that points to nothing given the MTEXT, tolerance or block reference selected
        /// nearest its last vertex, each annotation to one leader, the shortest distances first.
        /// </summary>
        private static IEnumerable<CadPrompt> QlAttachSet(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            List<DxfEntity> selected = c.Selected.Select(h => c.Document.FindEntity(h)).Where(e => e != null).ToList();
            List<DxfLeader> leaders = selected.OfType<DxfLeader>().ToList();
            List<DxfEntity> notes = selected.Where(e => !(e is DxfLeader) && CadLeaderNotes.Annotates(e)).ToList();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pairs = new List<(DxfLeader, DxfEntity)>();

            var near =
                from leader in leaders
                where leader.Annotation == null && leader.NumVertices > 0
                from note in notes
                let away = AwayFromEnd(leader, note)
                orderby away, leader.Handle, note.Handle
                select (leader, note);

            foreach ((DxfLeader leader, DxfEntity note) in near)
            {
                if (!tied.Contains(leader.Handle) && !taken.Contains(note.Handle))
                {
                    tied.Add(leader.Handle);
                    taken.Add(note.Handle);
                    pairs.Add((leader, note));
                }
            }

            c.Write(CadTexts.Format("cmd.ql-attach.number-of-unlocked-leaders", leaders.Count));
            Annotate(c, pairs);
            c.Write(CadTexts.Format("cmd.ql-attach.number-with-annotation-attached", pairs.Count));
        }

        /// <summary>QLDETACHSET: the leaders selected made to point to nothing; their annotations stay.</summary>
        private static IEnumerable<CadPrompt> QlDetachSet(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), e => e is DxfLeader)
            )
            {
                yield return prompt;
            }

            List<DxfLeader> leaders = c.Selected.Select(h => c.Document.FindEntity(h)).OfType<DxfLeader>().ToList();
            List<DxfLeader> attached = leaders.Where(l => l.Annotation != null).ToList();
            c.Write(CadTexts.Format("cmd.ql-attach.number-of-unlocked-leaders", leaders.Count));

            if (attached.Count > 0)
            {
                c.Apply(
                    attached
                        .Select(l => new CadEditRecord(CadEditRecordKind.PropertyChanged, l.Handle, "Annotation"))
                        .ToList(),
                    s => attached.ForEach(l => l.Annotation = null)
                );
            }

            c.Write(CadTexts.Format("cmd.ql-attach.number-with-annotation-detached", attached.Count));
        }

        private static void Annotate(CadCommandContext c, IReadOnlyList<(DxfLeader Leader, DxfEntity Note)> pairs)
        {
            if (pairs.Count == 0)
            {
                return;
            }

            c.Apply(
                pairs
                    .Select(p => new CadEditRecord(CadEditRecordKind.PropertyChanged, p.Leader.Handle, "Annotation"))
                    .ToList(),
                s =>
                {
                    foreach ((DxfLeader leader, DxfEntity note) in pairs)
                    {
                        leader.Annotation = note;
                    }
                }
            );
        }

        // How far the leader's last vertex stands from the annotation's box; nought inside it.
        private static double AwayFromEnd(DxfLeader leader, DxfEntity note)
        {
            GeoPoint3 end = leader.VertexAt(leader.NumVertices - 1);
            GeoAabb3 box = note.GeometricExtents;
            double x = Math.Max(0.0, Math.Max(box.Min.X - end.X, end.X - box.Max.X));
            double y = Math.Max(0.0, Math.Max(box.Min.Y - end.Y, end.Y - box.Max.Y));
            return Math.Sqrt(x * x + y * y);
        }
    }
}
