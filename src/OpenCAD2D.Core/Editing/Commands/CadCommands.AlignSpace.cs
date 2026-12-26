using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>ALIGNSPACE, the Express Tools command: a viewport's view set from points of its model and of the paper.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// ALIGNSPACE: one or two points of model space through a viewport, then as many of the paper; the view is panned so
        /// that the first points meet, and with two also scaled and twisted so that the second ones do. Model points 100 apart
        /// on X, paper points 20 apart on Y, give a viewport at 1:5 with its view twisted a quarter turn. A locked viewport
        /// is aligned too and stays locked.
        /// </summary>
        private static IEnumerable<CadPrompt> AlignSpace(CadCommandContext c)
        {
            CadDocument document = c.Document;

            if (document.CurrentSpace.IsModel)
            {
                c.Write("Command not allowed unless TILEMODE is set to 0");
                yield break;
            }

            DxfViewport viewport = document.ActiveViewport ?? document.ViewportToEnter();

            if (viewport == null)
            {
                c.Write("There are no active Model space viewports.");
                yield break;
            }

            string handle = viewport.Handle;
            c.OpenUndoStep();
            document.WorkThrough(handle, "MSPACE");
            GeoPoint2 model1;
            GeoPoint2? model2;

            while (true)
            {
                yield return CadPrompt.ForPoint("FIRST alignment point in MODEL space");

                if (c.Input.Kind != CadInputKind.Point)
                {
                    yield break;
                }

                model1 = c.Input.Point;
                yield return CadPrompt.ForPoint("SECOND point in MODEL space or <Return> for none", model1);

                if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Point)
                {
                    yield break;
                }

                model2 = c.Input.IsNone ? (GeoPoint2?)null : c.Input.Point;

                if (model2 == null || !model1.IsEqualTo(model2.Value, c.Session.Tolerance))
                {
                    break;
                }

                c.Write("*Invalid* Points cannot be the same.");
            }

            document.WorkThrough(null, "PSPACE");
            GeoPoint2 paper1;
            GeoPoint2? paper2 = null;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    model2 == null ? "Alignment point in PAPER space" : "FIRST alignment point in PAPER space"
                );

                if (c.Input.Kind != CadInputKind.Point)
                {
                    yield break;
                }

                paper1 = c.Input.Point;

                if (model2 == null)
                {
                    break;
                }

                yield return CadPrompt.ForPoint("SECOND alignment point in PAPER space", paper1);

                if (c.Input.Kind != CadInputKind.Point)
                {
                    yield break;
                }

                paper2 = c.Input.Point;

                if (!paper1.IsEqualTo(paper2.Value, c.Session.Tolerance))
                {
                    break;
                }

                c.Write("*Invalid* Points cannot be the same.");
            }

            document.WorkThrough(handle, "MSPACE");

            if (document.CurrentSpace.Layout.GetViewports().Count(v => v.Number != 1 && !v.IsErased) > 1)
            {
                yield return CadPrompt.ForString("Activate the desired viewport to align and press ENTER to continue");
            }

            viewport = document.ActiveViewport;

            if (viewport == null || !CadViewports.HasPlanView(viewport))
            {
                c.Write("*Invalid*");
                c.Write("Cannot use viewports that are turned off or have perspective view on.");
                yield break;
            }

            AlignView(c, viewport, model1, model2, paper1, paper2);
        }

        // View = twist(model - target), paper = frame + (view - view centre) * scale: solved for the twist, height and centre.
        private static void AlignView(
            CadCommandContext c,
            DxfViewport viewport,
            GeoPoint2 model1,
            GeoPoint2? model2,
            GeoPoint2 paper1,
            GeoPoint2? paper2
        )
        {
            double scale = viewport.Height / viewport.ViewHeight;
            double twist = viewport.TwistAngle;

            if (model2 is GeoPoint2 second && paper2 is GeoPoint2 shown)
            {
                GeoVector2 along = second - model1;
                GeoVector2 sheet = shown - paper1;
                scale = sheet.Length / along.Length;
                twist = Math.Atan2(sheet.Y, sheet.X) - Math.Atan2(along.Y, along.X);
                twist = twist < 0.0 ? twist + 2.0 * Math.PI : twist;
            }

            GeoPoint3 target = viewport.ViewTarget;
            GeoPoint3 frame = viewport.CenterPoint;
            double x = model1.X - target.X;
            double y = model1.Y - target.Y;
            var centre = new GeoPoint2(
                Math.Cos(twist) * x - Math.Sin(twist) * y - (paper1.X - frame.X) / scale,
                Math.Sin(twist) * x + Math.Cos(twist) * y - (paper1.Y - frame.Y) / scale
            );
            double height = viewport.Height / scale;
            c.Apply(new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, viewport.Handle, "View") }, s =>
            {
                viewport.TwistAngle = twist;
                viewport.ViewHeight = height;
                viewport.ViewCenter = centre;
            });
            string places = "F" + Math.Max(0, Math.Min(8, (int)c.Database.Luprec));
            c.Write("Paper space = Model space");
            c.Write(
                "     "
                    + 1.0.ToString(places, CultureInfo.InvariantCulture)
                    + " = "
                    + (1.0 / scale).ToString(places, CultureInfo.InvariantCulture)
            );
            c.Write("Current zoom factor = " + scale.ToString(places, CultureInfo.InvariantCulture) + "xp");
        }
    }
}
