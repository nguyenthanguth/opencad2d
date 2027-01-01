using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// MASSPROP for regions: "Select objects:", then the report AutoCAD 2021 writes (<see cref="CadMassProperties"/>): full
    /// 2D area, perimeter, bounding box, centroid, moments of inertia, product of inertia, radii of gyration and principal
    /// moments when the regions lie on the XY plane (Z = 0), or area, perimeter, 3D bounding box and 3D centroid on any other
    /// plane. Regions not coplanar with the first selected region are ignored with "N region(s) ignored.". Then
    /// "Write analysis to a file? [Yes/No] &lt;N&gt;:"; Yes asks "Enter file name &lt;plan.mpr&gt;:" and writes the report to that
    /// file as AutoCAD writes its .mpr. "Nothing selected." and "No solids or regions selected." are AutoCAD's words where
    /// nothing, or nothing of a region, was picked. The 3D solids MASSPROP also takes are not part of the presenter.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> MassProperties(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectFirst(CadPrompt.ForSelection()))
            {
                yield return prompt;
            }

            c.ClearsSelection = true;

            if (c.Input.Handles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.common.nothing-selected"));
                yield break;
            }

            var shapes = new List<DxfRegionShape>();
            IReadOnlyList<string> ordered =
                c.Input.PickOrder.Count == c.Input.Handles.Count ? c.Input.PickOrder : c.Input.Handles;

            foreach (string handle in ordered)
            {
                if (
                    c.Document.FindEntity(handle) is DxfUnknownEntity region
                    && region.DxfName == "REGION"
                    && region.GetRegionShape() is DxfRegionShape shape
                )
                {
                    shapes.Add(shape);
                }
            }

            if (shapes.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.mass-prop.no-solids-or-regions-selected"));
                yield break;
            }

            // AutoCAD 2021 keeps regions coplanar with the first selected region and reports the rest as ignored.
            DxfRegionShape reference = shapes[0];
            var coplanar = new List<DxfRegionShape>(shapes.Count) { reference };

            for (int i = 1; i < shapes.Count; i++)
            {
                if (shapes[i].IsCoplanarWith(reference, c.Session.Tolerance))
                {
                    coplanar.Add(shapes[i]);
                }
            }

            int ignored = shapes.Count - coplanar.Count;

            if (ignored > 0)
            {
                c.Write(CadTexts.Plural("cmd.mass-prop.regions-ignored", ignored));
            }

            CadMassProperties found = CadMassProperties.Of(coplanar, c.Session.Tolerance);

            if (found == null)
            {
                c.Write(CadTexts.Get("cmd.mass-prop.the-regions-have-no-area"));
                yield break;
            }

            foreach (string line in found.Lines(c.Database.Lunits, c.Database.Luprec))
            {
                c.Write(line);
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.mass-prop.write-analysis-to-a-file"),
                new[] { "Yes", "No" },
                "N"
            );

            if (!c.Input.Is("Yes"))
            {
                yield break;
            }

            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                c.Write(dryRun);
                yield break;
            }

            string fallback = null;

            try
            {
                fallback =
                    c.Document.HasFile && Path.IsPathRooted(c.Document.FileName)
                        ? Path.ChangeExtension(c.Document.FileName, ".mpr")
                        : Path.Combine(
                            Environment.CurrentDirectory,
                            Path.GetFileNameWithoutExtension(c.Document.Title) + ".mpr"
                        );
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                fallback = Path.Combine(Environment.CurrentDirectory, "drawing.mpr");
            }

            yield return CadPrompt.ForString(CadTexts.Get("cmd.common.enter-file-name"), fallback);
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            string path = typed.Length > 0 ? typed : fallback;

            if (!IsUsablePathText(path))
            {
                c.Write(CadTexts.Format("cmd.mass-prop.cannot-write-the-file-invalid-file", path));
                yield break;
            }

            string resolved = CadDataSource.Resolve(path, c.Document.DrawingFolder) ?? path;

            if (!TryFullPath(resolved, out _))
            {
                c.Write(CadTexts.Format("cmd.mass-prop.cannot-write-the-file-invalid-file", path));
                yield break;
            }

            path = resolved;

            try
            {
                CadSettingsFile.ReplacingText(
                    path,
                    found.FileText(c.Database.Lunits, c.Database.Luprec),
                    new UTF8Encoding(false)
                );
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is ArgumentException
                    || e is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.mass-prop.cannot-write-the-file", path, e.Message));
            }
        }
    }
}
