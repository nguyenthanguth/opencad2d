using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Runtime
{
    /// <summary>The objects there is one of, as AutoCAD's <c>SystemObjects</c>.</summary>
    public sealed class SystemObjects
    {
        private static readonly Lazy<Dictionary> Classes = new Lazy<Dictionary>(() =>
            new Dictionary(RXClasses.All.Select(c => new KeyValuePair<string, RXObject>(c.Name, c)))
        );

        private SystemObjects() { }

        /// <summary>Gets the classes OpenCAD2D knows, by name.</summary>
        public static Dictionary ClassDictionary => Classes.Value;

        /// <summary>Gets what answers about loaded modules.</summary>
        public static DynamicLinker DynamicLinker { get; } = new DynamicLinker();
    }
}
