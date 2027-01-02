using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Batch 3 of acad.pgp's 2D commands: SOLID, HATCHTOBACK, GRADIENT and CLASSICINSERT here, REGION in CadCommands.Regions.cs, -BOUNDARY in
    /// CadCommands.BoundaryTyped.cs, -HATCH in CadCommands.HatchTyped.cs and SPLINEDIT in CadCommands.SplineEdit.cs.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddShapesBatchTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("SOLID", Solid));
            registry.Add(new CadCommand("-BOUNDARY", BoundaryTyped));
            registry.Add(new CadCommand("-HATCH", HatchTyped));
            registry.Add(new CadCommand("GRADIENT", Gradient));
            registry.Add(new CadCommand("HATCHTOBACK", HatchToBack));
            registry.Add(new CadCommand("REGION", Region));
            registry.Add(new CadCommand("UNION", Union));
            registry.Add(new CadCommand("SUBTRACT", Subtract));
            registry.Add(new CadCommand("INTERSECT", Intersect));
            registry.Add(new CadCommand("SPLINEDIT", SplineEdit, true));
            registry.Add(new CadCommand("CLASSICINSERT", Insert));
        }

        /// <summary>
        /// SOLID: "Specify first point:", second, third and "Specify fourth point or &lt;exit&gt;:", the corners kept in the
        /// order they are picked (the area runs 1, 2, 4, 3 round, so 1 and 2 are one side and 3 and 4 the other); Enter at
        /// the fourth makes a triangle of the third corner twice. The command goes on with "Specify third point:", the third
        /// and fourth corners of the last solid the first and second of the next, until Enter. Each solid is made as it is
        /// completed, the whole command one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> Solid(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-point"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 first = c.Input.Point;
            double elevation = PointElevation(c);
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-second-point"), first);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 second = c.Input.Point;

            while (true)
            {
                GeoPoint2 one = first;
                GeoPoint2 two = second;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.shapes-batch.specify-third-point"), two)
                    .Previewing(
                        CadPreview.MakingOne(c, input => SolidOf(c, one, two, input.Point, input.Point, elevation))
                    );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 third = c.Input.Point;
                yield return CadPrompt
                    .ForPoint(CadTexts.Prompt("cmd.shapes-batch.specify-fourth-point-or", null, "<exit>"), third)
                    .Previewing(CadPreview.MakingOne(c, input => SolidOf(c, one, two, third, input.Point, elevation)));

                // Enter is a triangle: the third corner is the fourth too.
                GeoPoint2 fourth = c.Input.IsPoint ? c.Input.Point : third;
                c.Apply(null, s => s.Append(c.Space, SolidOf(c, one, two, third, fourth, elevation)));
                first = third;
                second = fourth;
            }
        }

        private static DxfSolid SolidOf(
            CadCommandContext c,
            GeoPoint2 a,
            GeoPoint2 b,
            GeoPoint2 third,
            GeoPoint2 fourth,
            double elevation
        ) => Current(c, new DxfSolid(P3(a, elevation), P3(b, elevation), P3(third, elevation), P3(fourth, elevation)));

        /// <summary>
        /// GRADIENT: HATCH with the type set to a gradient, asking "Pick internal point or [Select objects/remove Boundaries]:"
        /// as AutoCAD 2021 does, and keeping the type a gradient for the HATCH that follows.
        /// </summary>
        private static IEnumerable<CadPrompt> Gradient(CadCommandContext c)
        {
            if (c.Document.HatchSettings.Type != CadHatchType.Gradient)
            {
                CadHatchSettings settings = c.Document.HatchSettings.Clone();
                settings.Type = CadHatchType.Gradient;
                c.Document.HatchSettings = settings;
            }

            foreach (CadPrompt prompt in HatchInteractive(c, true))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// HATCHTOBACK: every hatch of the current space sent behind the other objects, keeping their order among themselves,
        /// as one undo step; "1 hatch object(s) sent to back." or "No hatch objects found.".
        /// </summary>
        private static IEnumerable<CadPrompt> HatchToBack(CadCommandContext c)
        {
            List<DxfEntity> hatches = c.Space.Block.OfType<DxfHatch>().Cast<DxfEntity>().ToList();

            if (hatches.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.shapes-batch.no-hatch-objects-found"));
                yield break;
            }

            CadEditResult result = c.Apply(
                // not translated: the name of an edit, read by programs
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Draw order", null, "Back") },
                s => c.Space.Block.CreateDrawOrderTable().MoveToBottom(hatches)
            );

            if (result.Succeeded)
            {
                c.Write(CadTexts.Plural("cmd.shapes-batch.hatch-object-s-sent-to-back", hatches.Count));
            }
        }
    }
}
