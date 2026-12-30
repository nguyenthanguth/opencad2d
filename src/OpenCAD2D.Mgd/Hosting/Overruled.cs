using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.Hosting
{
    // The chain of the overrules other than the drawing ones: which take an object, which comes after one, and what is done
    // where the last one's base is reached.
    internal static class Overruled
    {
        /// <summary>The overrules of a kind that take an object, the first asked first; null where none does.</summary>
        internal static List<T> Of<T>(DBObject subject)
            where T : Overrule
        {
            IReadOnlyList<(RXClass Target, Overrule Overrule)> added = Overrule.Added;

            if (added.Count == 0 || !Overrule.Overruling)
            {
                return null;
            }

            List<T> taking = null;
            RXClass kind = null;

            for (int i = 0; i < added.Count; i++)
            {
                if (added[i].Overrule is T overrule && (kind ??= subject.GetRXClass()).IsDerivedFrom(added[i].Target))
                {
                    bool takes = false;

                    if (overrule.AsksTool)
                    {
                        Ask(overrule, "IsApplicable", () => takes = overrule.Takes(subject.Dxf, () => subject));
                    }
                    else
                    {
                        takes = overrule.Takes(subject.Dxf, () => subject);
                    }

                    if (takes)
                    {
                        (taking ??= new List<T>()).Add(overrule);
                    }
                }
            }

            return taking;
        }

        /// <summary>The first overrule of a kind asked for an object; null where none takes it.</summary>
        internal static T First<T>(DBObject subject)
            where T : Overrule => Of<T>(subject)?[0];

        /// <summary>The overrule asked after one of them for an object; null where it is the last.</summary>
        internal static T Next<T>(T current, DBObject subject)
            where T : Overrule
        {
            ArgumentNullException.ThrowIfNull(subject);
            List<T> chain = Of<T>(subject);

            if (chain == null)
            {
                return null;
            }

            int at = chain.IndexOf(current);
            return at >= 0 && at + 1 < chain.Count ? chain[at + 1] : null;
        }

        // What was said once, not to be said at each object asked about.
        private static readonly HashSet<(Overrule, string)> Told = new();

        /// <summary>Calls a tool's code whose failure is told once, the app going on with its own answer. False where it threw.</summary>
        internal static bool Ask(Overrule overrule, string member, Action call)
        {
            try
            {
                ToolOwner.Run(overrule.GetType().Assembly, call);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (System.Exception exception)
            {
                Tell(overrule, member, exception);
                return false;
            }
        }

        /// <summary>
        /// Calls a tool's code that a change of the app's goes through. False where it refused by a throw: AutoCAD 2021 says
        /// nothing of a <see cref="Runtime.Exception"/> and leaves the object; anything else is told once.
        /// </summary>
        internal static bool Change(Overrule overrule, string member, Action call)
        {
            try
            {
                ToolOwner.Run(overrule.GetType().Assembly, call);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Runtime.Exception)
            {
                return false;
            }
            catch (System.Exception exception)
            {
                Tell(overrule, member, exception);
                return false;
            }
        }

        private static void Tell(Overrule overrule, string member, System.Exception exception)
        {
            if (Told.Add((overrule, member)))
            {
                GeometryHelperLog.Warn("OpenCAD2D.Mgd: an overrule threw.", exception);
                HostApplicationServices
                    .Here()
                    ?.WriteCode(
                        "\n; error in " + overrule.GetType().Name + "." + member + ": " + exception.Message + "\n"
                    );
            }
        }

        /// <summary>An overrule added or removed is told of its failures anew.</summary>
        internal static void Forget() => Told.Clear();
    }

    // What the app does of its own for an object while a command goes through the overrules: the base of the last one does
    // it, in place of what the object's own member does when a tool calls it.
    internal static class OwnOf<T>
        where T : Delegate
    {
        [ThreadStatic]
        private static DxfDBObject _subject;

        // The id of an object of a drawing: a tool that writes and aborts reads the drawing anew, the object another then.
        [ThreadStatic]
        private static ObjectId _id;

        [ThreadStatic]
        private static T _do;

        // Objects whose overrules change each other are asked again and again. AutoCAD 2021 does so without end; stopped
        // this deep, where the stack would overflow and take the app and the drawing with it.
        private const int Deepest = 64;

        [ThreadStatic]
        private static int _depth;

        internal static void With(DBObject subject, T own, Action call)
        {
            if (_depth >= Deepest)
            {
                throw new InvalidOperationException("The overrules of objects call each other without end.");
            }

            DxfDBObject was = _subject;
            ObjectId held = _id;
            T did = _do;
            _subject = subject.Dxf;
            _id = subject.ObjectId;
            _do = own;
            _depth++;

            try
            {
                call();
            }
            finally
            {
                _depth--;
                _subject = was;
                _id = held;
                _do = did;
            }
        }

        internal static T For(DBObject subject) =>
            _do != null && (_id.IsNull ? ReferenceEquals(_subject, subject.Dxf) : subject.ObjectId == _id) ? _do : null;
    }
}
