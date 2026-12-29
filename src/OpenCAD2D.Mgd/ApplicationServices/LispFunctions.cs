using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Lisp;

namespace OpenCAD2D.ApplicationServices
{
    // The call of a tool's [LispFunction] (and of a command of CommandFlags.Defun), on the thread that evaluates.
    internal static class LispFunctions
    {
        internal static object Call(
            Type type,
            MethodInfo method,
            ConditionalWeakTable<CadDocument, object> objects,
            CadCommandSession session,
            object[] arguments
        )
        {
            LispInterpreter lisp = session.Lisp;
            ParameterInfo[] parameters = method.GetParameters();
            bool command = parameters.Length == 0 && method.ReturnType == typeof(void);

            // AutoCAD 2021 registers a method of any shape, and a call of one that takes no ResultBuffer fails unrun.
            if (
                !command && (parameters.Length != 1 || parameters[0].ParameterType != typeof(ResultBuffer))
                || method.ContainsGenericParameters
            )
            {
                throw LispValues.Refused();
            }

            object[] given = command
                ? null
                : new object[]
                {
                    CadCodeRun.Current.OnOwner(() =>
                        LispValues.Arguments(lisp, Database.Of(session.Document), arguments)
                    ),
                };
            object answer = null;

            try
            {
                ToolRun.Run(() =>
                {
                    object target = method.IsStatic
                        ? null
                        : objects.GetValue(session.Document, _ =>
                            Activator.CreateInstance(
                                type,
                                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DoNotWrapExceptions,
                                null,
                                null,
                                null
                            )
                        );
                    answer = method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, given, null);
                });

                // What has no value prints nothing, as (princ).
                return method.ReturnType == typeof(void)
                    ? lisp.Nothing
                    : CadCodeRun.Current.OnOwner(() => LispValues.Answer(lisp, answer));
            }
            catch (Runtime.Exception exception) when (exception.InnerException is LispException stopped)
            {
                // Esc or an error stopped what Editor.Command ran: the evaluation ends as it ends for command.
                ExceptionDispatchInfo.Throw(stopped);
                throw;
            }
            catch (System.Exception exception) when (exception is not LispException)
            {
                // The exception is written, and AutoLISP gets the error vl-catch-all-apply takes, as AutoCAD 2021.
                CadCodeRun.Current.OnOwner(() =>
                {
                    session.Write(exception.GetType().FullName + ": " + exception.Message);
                    return true;
                });
                GeometryHelper.GeometryHelperLog.Warn("LispFunction " + method.Name + " failed.", exception);
                throw LispValues.Refused();
            }
        }
    }
}
