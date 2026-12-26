using System;
using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>(ssx)</c>, the function of the Express Tools' SSX: the same questions as the command SSX, and the objects found given
    /// back as a selection set, nil for none, so that it answers "Select objects:" too.
    /// </summary>
    internal static partial class LispDrawing
    {
        // Picking a red line on the layer A gives the filter of LINE, A and colour 1; Enter then finds every such line.
        private static object Ssx(LispInterpreter lisp, CadCommandSession session)
        {
            var filter = new List<KeyValuePair<int, object>>();
            SsxPick(lisp, session, ref filter);

            while (true)
            {
                if (filter.Count > 0)
                {
                    lisp.Write("\nCurrent filter: " + CadCommands.SsxPrinted(filter));
                }

                LispAsk ask = lisp.NewAsk(
                    LispAskKind.Keyword,
                    "\nEnter filter option [Block name/Color/Entity/Flag/LAyer/LType/Pick/Style/Thickness/Vector]: "
                );
                ask.Keywords = CadCommands.SsxOptions;
                string option = lisp.Ask(ask) as string;

                if (option == null)
                {
                    break;
                }

                if (option == "Pick")
                {
                    SsxPick(lisp, session, ref filter);
                    continue;
                }

                int code = CadCommands.SsxCodeOf(option);
                object value = null;

                if (code == 66)
                {
                    value = filter.Exists(p => p.Key == 66) ? null : (object)1;
                }
                else if (code == 210)
                {
                    object at = lisp.Ask(
                        lisp.NewAsk(LispAskKind.Point, "\n>>Specify extrusion Vector to add <RETURN to remove>: ")
                    );

                    if (PointOf(at) is GeoPoint3 to)
                    {
                        value = new[] { to.X, to.Y, to.Z };
                    }
                }
                else
                {
                    LispAsk text = lisp.NewAsk(
                        LispAskKind.String,
                        "\n>>Enter " + CadCommands.SsxWhat(code) + " to add <RETURN to remove>: "
                    );
                    string typed = (lisp.Ask(text) as string)?.Trim() ?? string.Empty;

                    if (!CadCommands.SsxTyped(code, typed, out value))
                    {
                        lisp.Write("\n" + CadCommands.SsxColorRange);
                        continue;
                    }
                }

                CadCommands.SsxChange(filter, code, value);
            }

            object found = lisp.OnOwner(() => Taken(session, CadCommands.SsxMatches(session, filter)));
            lisp.Write("\n" + ((found as LispSelectionSet)?.Handles.Count ?? 0) + " found.");
            return found;
        }

        private static void SsxPick(
            LispInterpreter lisp,
            CadCommandSession session,
            ref List<KeyValuePair<int, object>> filter
        )
        {
            object picked = lisp.Ask(lisp.NewAsk(LispAskKind.Entity, "\nSelect object <None>: "));
            filter =
                picked is LispCons list && LispInterpreter.ItemsOf(list)[0] is LispEntityName name
                    ? (List<KeyValuePair<int, object>>)lisp.OnOwner(() => CadCommands.SsxFilterOf(session, name.Handle))
                    : new List<KeyValuePair<int, object>>();
        }
    }
}
