using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What the Hatch Editor tab does to the hatches selected: a value changed in it is one undo step named HATCHEDIT, written
    /// as HATCHEDIT and -HATCHEDIT write it, so that the tab and the commands leave the same hatch.
    /// </summary>
    internal static class CadHatchEditor
    {
        /// <summary>The name of the undo step of an edit made in the tab.</summary>
        internal const string Step = "HATCHEDIT";

        /// <summary>
        /// Changes hatches with an action, one undo step: each hatch found again in the drawing as the edit begins. A hatch the
        /// drawing's owner of it allows no change is refused in the owner's words and nothing is changed.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="handles">The handles of the hatches.</param>
        /// <param name="change">Changes a hatch it is given.</param>
        /// <returns>What came of it.</returns>
        internal static CadEditResult Edit(
            CadDocument document,
            IReadOnlyList<string> handles,
            Action<CadEditScope, DxfHatch> change
        )
        {
            var planned = handles
                .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h, "Hatch"))
                .ToList();
            return document.ApplyEdit(Step, planned, s =>
            {
                foreach (string handle in handles)
                {
                    if (s.Document.FindEntity(handle) is DxfHatch hatch)
                    {
                        change(s, hatch);
                    }
                }
            });
        }

        /// <summary>
        /// Puts a hatch of the drawing in the draw order an index of the draw orders -HATCH offers names (do Not assign, send to
        /// Back, bring to Front, send beHind boundary, bring in front of bounDary): to the back or the front of the space, or behind
        /// or in front of the lowest or topmost of the objects the hatch follows; nowhere where it follows none.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="hatch">The hatch.</param>
        /// <param name="order">The index of the order; 0 changes nothing.</param>
        internal static void Place(CadDocument document, DxfHatch hatch, int order)
        {
            if (order <= 0)
            {
                return;
            }

            DxfBlockTableRecord block = document.WorkingSpace.Block;
            DxfDrawOrderTable table = block.CreateDrawOrderTable();
            var moving = new List<DxfEntity> { hatch };

            if (order == 1)
            {
                table.MoveToBottom(moving);
            }
            else if (order == 2)
            {
                table.MoveToTop(moving);
            }
            else
            {
                DxfEntity target = CadCommands.Extreme(block, hatch.GetAssociatedObjects().ToList(), order == 4);

                if (target != null && order == 3)
                {
                    table.MoveBelow(moving, target);
                }
                else if (target != null)
                {
                    table.MoveAbove(moving, target);
                }
            }
        }

        /// <summary>
        /// Gives the hatches the pattern, gradient, scale, angle, island style and annotation of settings, each hatch keeping
        /// the origin its pattern is laid from and whether it follows its objects; one undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="handles">The handles of the hatches.</param>
        /// <param name="settings">The settings, as <see cref="CadCommands.HatchSettingsOf"/> reads them and the tab changed them.</param>
        /// <param name="fault">The fault of a pattern that is in no file, or null.</param>
        /// <returns>What came of it.</returns>
        internal static CadEditResult ApplySettings(
            CadDocument document,
            IReadOnlyList<string> handles,
            CadHatchSettings settings,
            out string fault
        ) => ApplySettingsOf(document, handles, h => settings.Clone(), out fault);

        /// <summary>
        /// Changes one thing in each hatch: the settings of each hatch are read from it, <paramref name="edit"/> changes them, and
        /// they are written back, so that a hatch the edit does not touch keeps its own pattern, scale and angle (an angle typed
        /// for an ANSI31 hatch at scale 10 and a BRICK hatch at scale 50 leaves each at its own scale); one undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="handles">The handles of the hatches.</param>
        /// <param name="edit">Changes the settings it is given, those of one hatch.</param>
        /// <param name="fault">The fault of a pattern that is in no file, or null.</param>
        /// <returns>What came of it.</returns>
        internal static CadEditResult ApplyChange(
            CadDocument document,
            IReadOnlyList<string> handles,
            Action<CadHatchSettings> edit,
            out string fault
        ) =>
            ApplySettingsOf(
                document,
                handles,
                h =>
                {
                    CadHatchSettings own = CadCommands.HatchSettingsOf(h, document);
                    edit(own);
                    return own;
                },
                out fault
            );

        /// <summary>
        /// Gives each hatch a colour as its own type shows one: a gradient its first colour, or its second where
        /// <paramref name="background"/> is true (nothing for no colour); any other hatch its colour or its background, which is
        /// <paramref name="current"/> (or by layer) for no colour, and none for no background. One undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="handles">The handles of the hatches.</param>
        /// <param name="color">The colour; null for the current colour, or no background.</param>
        /// <param name="background">Whether the colour is the second colour of a gradient, or the background of the others.</param>
        /// <param name="current">The colour a new object takes, for no colour; null for by layer.</param>
        /// <param name="fault">The fault of a pattern that is in no file, or null.</param>
        /// <returns>What came of it.</returns>
        internal static CadEditResult Recolor(
            CadDocument document,
            IReadOnlyList<string> handles,
            DxfColor color,
            bool background,
            DxfColor current,
            out string fault
        )
        {
            string said = null;
            CadEditResult result = Edit(document, handles, (s, h) =>
            {
                if (CadHatchSettings.Of(h).Type == CadHatchType.Gradient)
                {
                    if (color != null)
                    {
                        CadHatchSettings own = CadCommands.HatchSettingsOf(h, document);

                        if (background)
                        {
                            own.GradientColor2 = color;
                        }
                        else
                        {
                            own.GradientColor1 = color;
                        }

                        own.Associative = h.Associative;
                        said = CadCommands.ApplyEditedSettings(s, h.Handle, own) ?? said;
                    }
                }
                else if (background)
                {
                    h.BackgroundColor = color ?? DxfColor.FromColorIndex(DxfColorMethod.None, 0);
                }
                else
                {
                    h.Color = color ?? current ?? DxfColor.ByLayer;
                }
            });
            fault = said;
            return result;
        }

        private static CadEditResult ApplySettingsOf(
            CadDocument document,
            IReadOnlyList<string> handles,
            Func<DxfHatch, CadHatchSettings> settingsOf,
            out string fault
        )
        {
            string said = null;
            CadEditResult result = Edit(document, handles, (s, h) =>
            {
                CadHatchSettings own = settingsOf(h);
                GeoPoint2 origin = CadHatchOrigin.Of(h, document);
                own.OriginX = origin.X;
                own.OriginY = origin.Y;
                own.Associative = h.Associative;
                said = CadCommands.ApplyEditedSettings(s, h.Handle, own) ?? said;
            });
            fault = said;
            return result;
        }
    }
}
