using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// What takes the place of an object's own behaviour, as AutoCAD's <c>Overrule</c>: added for a class of objects, it
    /// is asked for every object of the class and of the classes below it that its filter takes.
    /// </summary>
    public abstract class Overrule : RXObject
    {
        private enum Filter
        {
            None,
            Custom,
            Ids,
            XData,
            Dictionary,
        }

        // Every overrule added, the first asked first: one chain for all classes, as AutoCAD 2021 asks them. Replaced,
        // never changed, so that a draw going on keeps the one it took.
        private static (RXClass Target, Overrule Overrule)[] s_added = Array.Empty<(RXClass, Overrule)>();
        private static bool s_overruling = true;

        private Filter _filter;
        private HashSet<ObjectId> _ids;
        private string _name;

        private protected Overrule()
            : base(true) { }

        /// <summary>
        /// Gets or sets whether overrules are asked; true until set. AutoCAD 2021's console goes on reading true after false
        /// was set, and goes on asking; here false stops them, as its documentation says.
        /// </summary>
        public static bool Overruling
        {
            get => s_overruling;
            set
            {
                if (s_overruling != value)
                {
                    s_overruling = value;
                    Changed();
                }
            }
        }

        /// <summary>
        /// Adds an overrule for a class of objects. Where <paramref name="bAtLast"/> is false it is asked before all those
        /// added before, else after them. The same overrule again for the class is eDuplicateKey.
        /// </summary>
        /// <param name="targetClass">The class of the objects.</param>
        /// <param name="overrule">The overrule.</param>
        /// <param name="bAtLast">Whether it is asked last.</param>
        public static void AddOverrule(RXClass targetClass, Overrule overrule, bool bAtLast)
        {
            ArgumentNullException.ThrowIfNull(targetClass);
            ArgumentNullException.ThrowIfNull(overrule);

            if (s_added.Any(a => ReferenceEquals(a.Target, targetClass) && ReferenceEquals(a.Overrule, overrule)))
            {
                throw new Exception(ErrorStatus.DuplicateKey);
            }

            var one = (targetClass, overrule);
            s_added = bAtLast ? s_added.Append(one).ToArray() : s_added.Prepend(one).ToArray();
            Changed();
        }

        /// <summary>Takes an overrule away from a class; nothing happens where it was not added for it.</summary>
        /// <param name="targetClass">The class.</param>
        /// <param name="overrule">The overrule.</param>
        public static void RemoveOverrule(RXClass targetClass, Overrule overrule)
        {
            ArgumentNullException.ThrowIfNull(targetClass);
            ArgumentNullException.ThrowIfNull(overrule);
            (RXClass, Overrule)[] left = s_added
                .Where(a => !(ReferenceEquals(a.Target, targetClass) && ReferenceEquals(a.Overrule, overrule)))
                .ToArray();

            if (left.Length != s_added.Length)
            {
                s_added = left;
                Changed();
            }
        }

        /// <summary>
        /// Gets whether an overrule of a class of overrules is asked for an object: the second argument is the class of the
        /// overrule, as <c>RXObject.GetClass(typeof(DrawableOverrule))</c>, not of the object.
        /// </summary>
        /// <param name="overruledSubject">The object.</param>
        /// <param name="targetClass">The class of the overrules.</param>
        /// <returns>True where one is added that takes the object.</returns>
        public static bool HasOverrule(RXObject overruledSubject, RXClass targetClass)
        {
            ArgumentNullException.ThrowIfNull(overruledSubject);
            RXClass kind = overruledSubject.GetRXClass();
            DxfDBObject own = (overruledSubject as DBObject)?.Dxf;
            return s_added.Any(a =>
                ReferenceEquals(a.Overrule.GetRXClass(), targetClass)
                && kind.IsDerivedFrom(a.Target)
                && a.Overrule.Takes(own, () => overruledSubject)
            );
        }

        /// <summary>
        /// Asked for each object after <see cref="SetCustomFilter"/> only; true unless a tool says otherwise.
        /// </summary>
        /// <param name="overruledSubject">The object.</param>
        /// <returns>True.</returns>
        public virtual bool IsApplicable(RXObject overruledSubject) => true;

        /// <summary>Takes the objects <see cref="IsApplicable"/> says, in place of the filter before.</summary>
        public abstract void SetCustomFilter();

        /// <summary>Takes the objects with an entry of this name in their extension dictionary.</summary>
        /// <param name="entryName">The name.</param>
        public abstract void SetExtensionDictionaryEntryFilter(string entryName);

        /// <summary>Takes these objects.</summary>
        /// <param name="ids">Their ids.</param>
        public abstract void SetIdFilter(ObjectId[] ids);

        /// <summary>Takes every object of the classes it was added for.</summary>
        public abstract void SetNoFilter();

        /// <summary>Takes the objects with extended data of this application.</summary>
        /// <param name="registeredApplicationName">The application.</param>
        public abstract void SetXDataFilter(string registeredApplicationName);

        private protected void FilterByCustom() => Filtered(Filter.Custom, null, null);

        private protected void FilterByNone() => Filtered(Filter.None, null, null);

        private protected void FilterByIds(ObjectId[] ids)
        {
            ArgumentNullException.ThrowIfNull(ids, "array");
            Filtered(Filter.Ids, new HashSet<ObjectId>(ids), null);
        }

        private protected void FilterByXData(string application) => Filtered(Filter.XData, null, application);

        private protected void FilterByEntry(string entry) => Filtered(Filter.Dictionary, null, entry);

        private void Filtered(Filter filter, HashSet<ObjectId> ids, string name)
        {
            _filter = filter;
            _ids = ids;
            _name = name;

            if (s_added.Any(a => ReferenceEquals(a.Overrule, this)))
            {
                Changed();
            }
        }

        // What is added is put in force: for the drawing, and for the commands.
        private static void Changed()
        {
            CommandOverrules.Refresh();
            OverruleDraw.Refresh();
        }

        // Whether Takes runs code of the tool, which is called as a tool is.
        internal bool AsksTool => _filter == Filter.Custom;

        // Whether the filter takes an object: its data where it has some, and the object itself where a tool is to say.
        internal bool Takes(DxfDBObject own, Func<RXObject> subject)
        {
            switch (_filter)
            {
                case Filter.Custom:
                    return IsApplicable(subject());

                case Filter.Ids:
                    return subject() is DBObject held && _ids.Contains(held.ObjectId);

                case Filter.XData:
                    return own != null
                        && !string.IsNullOrEmpty(_name)
                        && own.GetXDataForApplication(_name) is { Count: > 0 };

                case Filter.Dictionary:
                    return own?.ExtensionDictionary != null
                        && !string.IsNullOrEmpty(_name)
                        && own.ExtensionDictionary.Contains(_name);

                default:
                    return true;
            }
        }

        // Whether the filter may take an object, told of its data alone: false only where it certainly does not.
        internal bool MayTake(DxfDBObject own) =>
            _filter is not (Filter.XData or Filter.Dictionary) || Takes(own, null);

        // The overrules added, the first asked first.
        internal static IReadOnlyList<(RXClass Target, Overrule Overrule)> Added => s_added;

        // A tool that is unloaded leaves no overrule: it would hold the tool and run code that was terminated.
        internal static void Forget(IReadOnlyList<Assembly> assemblies)
        {
            Overruled.Forget();

            foreach (RXClass kind in RXClasses.All)
            {
                kind.ForgetX(assemblies);
            }

            (RXClass, Overrule)[] left = s_added.Where(a => !assemblies.Contains(a.Item2.GetType().Assembly)).ToArray();

            if (left.Length != s_added.Length)
            {
                s_added = left;
                Changed();
            }
        }
    }
}
