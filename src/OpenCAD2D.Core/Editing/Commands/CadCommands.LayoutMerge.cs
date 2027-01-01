using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>LAYOUTMERGE and -LAYOUTMERGE, the Express Tools command: the objects of layouts moved onto one.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// LAYOUTMERGE: the paper objects of the layouts named moved onto a destination layout, set side by side a quarter of
        /// their diagonal apart, their viewports with them; the emptied layouts deleted on request. A destination that the
        /// drawing has not is made. The named view AutoCAD 2021 keeps for each layout merged is not made.
        /// </summary>
        private static IEnumerable<CadPrompt> LayoutMerge(CadCommandContext c)
        {
            string offered = c.Document.CurrentSpace.IsModel ? null : c.Document.CurrentSpace.Name;
            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.layout-merge.enter-layout-s-to-merge"), offered)
                .AllowingSpaces();
            string listed = Typed(c, offered ?? string.Empty);
            List<string> wanted = listed.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();

            if (wanted.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.layout-merge.enter-destination-layout"), offered)
                .AllowingSpaces();
            string target = Typed(c, offered ?? string.Empty);

            if (
                target.Length == 0
                || target.IndexOfAny(LayoutBadCharacters.ToCharArray()) >= 0
                || string.Equals(target, "Model", StringComparison.OrdinalIgnoreCase)
            )
            {
                c.Write(CadTexts.Get("cmd.layout-merge.invalid-destination-layout"));
                yield break;
            }

            List<string> sources = LayoutSpaces(c)
                .Select(s => s.Name)
                .Where(n => !string.Equals(n, target, StringComparison.OrdinalIgnoreCase))
                .Where(n => wanted.Any(w => w == "*" || string.Equals(w, n, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (sources.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.layout-merge.0-layouts-merged"));
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.layout-merge.delete-unused-layouts"),
                new[] { "Yes", "No" },
                "Yes"
            );

            if (!c.Input.IsNone && !c.Input.Is("Yes") && !c.Input.Is("No"))
            {
                yield break;
            }

            bool delete = !c.Input.Is("No");
            c.OpenUndoStep();

            if (FindLayout(c, target) == null)
            {
                c.Apply(
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layout", null, target) // not translated: the name of an edit, read by programs
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => AddLayout(s.Database, target)
                );
            }

            CadSpace onto = FindLayout(c, target);

            if (onto == null)
            {
                yield break;
            }

            c.Document.ShowSpace(onto);

            // A move refused or failed takes the whole command back: no layout is deleted with its objects still on it.
            if (!MergeLayouts(c, sources, onto))
            {
                c.Session.CancelGroup();
                yield break;
            }

            if (delete)
            {
                CadLayouts.DeleteLayouts(c.Document, sources);
            }

            c.Write(CadTexts.Plural("cmd.layout-merge.layouts-merged", sources.Count));
        }

        // Each source's paper objects moved past what the destination holds, in the order of the tabs: the lower left of a
        // source's objects goes a quarter of the diagonal of what was last placed to its right, at its height. The first of
        // them onto an empty layout stays where it was.
        private static bool MergeLayouts(CadCommandContext c, List<string> sources, CadSpace onto)
        {
            GeoPoint3? at = null;
            var held = PaperObjects(onto);

            if (TryExtentsOf(held, out GeoAabb3 before))
            {
                at = new GeoPoint3(before.Max.X + 0.25 * Diagonal(before), before.Min.Y, 0.0);
            }

            foreach (string name in sources)
            {
                CadSpace source = FindLayout(c, name);
                List<DxfEntity> moved = source == null ? new List<DxfEntity>() : PaperObjects(source);

                if (moved.Count == 0)
                {
                    continue;
                }

                GeoTransform3 shift = GeoTransform3.Translation(
                    at is GeoPoint3 to && TryExtentsOf(moved, out GeoAabb3 own)
                        ? new GeoVector3(to.X - own.Min.X, to.Y - own.Min.Y, 0.0)
                        : new GeoVector3(0.0, 0.0, 0.0)
                );
                CadEditResult result = c.Apply(
                    moved
                        .Select(e => new CadEditRecord(CadEditRecordKind.Erased, e.Handle) { ReplacesObject = true })
                        .ToList(),
                    s =>
                    {
                        foreach (DxfEntity entity in moved)
                        {
                            entity.TransformBy(shift);
                        }

                        CadArrays.Transformed(s, moved, shift);
                        onto.Block.AssumeOwnershipOf(moved);

                        foreach (DxfEntity entity in moved)
                        {
                            s.AddedAgain(onto, entity);
                        }
                    }
                );

                if (!result.Succeeded)
                {
                    return false;
                }

                if (TryExtentsOf(moved, out GeoAabb3 after))
                {
                    at = new GeoPoint3(after.Max.X + 0.25 * Diagonal(after), after.Min.Y, 0.0);
                }
            }

            return true;
        }

        // What a layout holds, without its sheet's own viewport.
        private static List<DxfEntity> PaperObjects(CadSpace space) =>
            space.Block.Where(e => !(e is DxfViewport viewport && viewport.Number == 1)).ToList();

        private static double Diagonal(GeoAabb3 box) =>
            Math.Sqrt(
                (box.Max.X - box.Min.X) * (box.Max.X - box.Min.X) + (box.Max.Y - box.Min.Y) * (box.Max.Y - box.Min.Y)
            );

        private static bool TryExtentsOf(IEnumerable<DxfEntity> entities, out GeoAabb3 box)
        {
            box = GeoAabb3.Empty;

            foreach (DxfEntity entity in entities)
            {
                try
                {
                    GeoAabb3 own = entity.GeometricExtents;

                    if (!own.IsEmpty)
                    {
                        box = box.IsEmpty ? own : box.Union(own);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Of no extents (a ray, a construction line): it sets nothing apart.
                }
            }

            return !box.IsEmpty;
        }
    }
}
