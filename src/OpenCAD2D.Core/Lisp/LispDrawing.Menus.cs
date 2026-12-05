using System;
using System.Globalization;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>menucmd</c> and <c>getcname</c>, the two functions of the menus that need the session: the first evaluates a DIESEL
    /// expression (<c>(menucmd "M=$(getvar,date)")</c>) with the session's system variables and gives nil for every other menu
    /// string, as the presenter has no menu to point at; the second gives the English name of a command from its local one and
    /// back, as the presenter's commands are named in English: <c>(getcname "LINE")</c> is <c>"_LINE"</c> and
    /// <c>(getcname "_LINE")</c> is <c>"LINE"</c>.
    /// </summary>
    internal static partial class LispDrawing
    {
        /// <summary>Defines the functions of this file; called with the others of the entity functions.</summary>
        private static void RegisterMenuFunctions(LispInterpreter lisp, CadCommandSession session)
        {
            lisp.Define("MENUCMD", 1, 1, a => lisp.OnOwner(() => MenuCommand(session, LispInterpreter.Str(a[0]))));
            lisp.Define("GETCNAME", 1, 1, a => CommandName(session, LispInterpreter.Str(a[0])));
        }

        private static object MenuCommand(CadCommandSession session, string text)
        {
            if (!text.StartsWith("M=", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var diesel = new CadDiesel(
                name =>
                {
                    var variable = session.Registry.FindVariable(name);
                    string shown = variable?.GetValue(session);
                    return variable == null ? null
                        : shown != null && shown.Length >= 2 && shown[0] == '"' && shown[shown.Length - 1] == '"'
                            ? shown.Substring(1, shown.Length - 2)
                        : shown ?? string.Empty;
                },
                DateTime.Now,
                CultureInfo.CurrentCulture
            );
            return diesel.Evaluate(text.Substring(2));
        }

        private static object CommandName(CadCommandSession session, string typed)
        {
            string name = typed.Trim();
            bool english = name.StartsWith("_", StringComparison.Ordinal);

            // AutoCAD 2021 (accoreconsole): "LINE" -> "_LINE", "_LINE" -> "LINE", ".LINE" -> "_LINE", "_.LINE" -> "LINE", "._LINE" -> "_LINE".
            if (name.StartsWith("_.", StringComparison.Ordinal) || name.StartsWith("._", StringComparison.Ordinal))
            {
                name = name.Substring(2);
            }
            else if (name.StartsWith("_", StringComparison.Ordinal) || name.StartsWith(".", StringComparison.Ordinal))
            {
                name = name.Substring(1);
            }

            CadCommand command = session.Registry.FindByName(name);

            if (command == null)
            {
                return null;
            }

            return english ? command.Name : "_" + command.Name;
        }
    }
}
