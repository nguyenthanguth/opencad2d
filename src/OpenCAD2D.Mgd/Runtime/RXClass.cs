using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// The class of an object, as AutoCAD's <c>RXClass</c> names it: <c>AcDbLine</c>, <c>LINE</c> in a DXF, whose parent is
    /// <c>AcDbCurve</c>. There is one object per class.
    /// </summary>
    public sealed class RXClass : RXObject
    {
        private readonly Type _type;

        internal RXClass(
            string name,
            string dxfName,
            string appName,
            Version version,
            int proxyFlags,
            RXClass parent,
            Type type
        )
        {
            ProxyFlags = proxyFlags;
            Name = name;
            DxfName = dxfName;
            AppName = appName;
            ClassVersion = version;
            MyParent = parent;
            _type = type;
        }

        /// <summary>Gets the name of the class, as <c>AcDbLine</c>.</summary>
        public string Name { get; }

        /// <summary>Gets the name a DXF writes the objects of the class under, as <c>LINE</c>; empty for none.</summary>
        public string DxfName { get; }

        /// <summary>Gets the application the class is of: <c>ObjectDBX Classes</c>, or empty.</summary>
        public string AppName { get; }

        /// <summary>Gets the version of the class, as AutoCAD 2021 numbers it: 19.0.0.0 for a line.</summary>
        public Version ClassVersion { get; }

        /// <summary>Gets the flags of a proxy of the class, as AutoCAD 2021 has them: 0 for a line, 1025 for a table.</summary>
        public int ProxyFlags { get; }

        /// <summary>Gets the class this one derives from; null for <c>AcRxObject</c>.</summary>
        public RXClass MyParent { get; }

        // What AddX gave the class, by protocol; looked up only.
        private Dictionary<RXClass, RXObject> _extensions;

        /// <summary>
        /// Gives the class what does a part of its work, as a <see cref="MultiModesGripPE"/> for the grips of its objects
        /// and of those of the classes below it; of the protocols of AutoCAD 2021 the app asks that one alone.
        /// </summary>
        /// <param name="runtimeClass">The protocol.</param>
        /// <param name="protocolExtension">What does it.</param>
        /// <returns><see cref="IntPtr.Zero"/>: there is no native object.</returns>
        public IntPtr AddX(RXClass runtimeClass, RXObject protocolExtension)
        {
            ArgumentNullException.ThrowIfNull(runtimeClass);
            ArgumentNullException.ThrowIfNull(protocolExtension);
            (_extensions ??= new Dictionary<RXClass, RXObject>())[runtimeClass] = protocolExtension;
            return IntPtr.Zero;
        }

        /// <summary>Takes away what <see cref="AddX"/> gave of a protocol.</summary>
        /// <param name="runtimeClass">The protocol.</param>
        /// <returns><see cref="IntPtr.Zero"/>.</returns>
        public IntPtr DelX(RXClass runtimeClass)
        {
            ArgumentNullException.ThrowIfNull(runtimeClass);
            _extensions?.Remove(runtimeClass);
            return IntPtr.Zero;
        }

        // What AddX gave of a protocol, to this class or the nearest above it; null where none was given.
        internal RXObject Extension(RXClass protocol)
        {
            for (RXClass at = this; at != null; at = at.MyParent)
            {
                if (at._extensions != null && at._extensions.TryGetValue(protocol, out RXObject found))
                {
                    return found;
                }
            }

            return null;
        }

        // A tool that is unloaded leaves nothing it gave a class.
        internal void ForgetX(IReadOnlyList<System.Reflection.Assembly> assemblies)
        {
            if (_extensions == null)
            {
                return;
            }

            foreach (RXClass protocol in _extensions.Keys.ToArray())
            {
                if (assemblies.Contains(_extensions[protocol].GetType().Assembly))
                {
                    _extensions.Remove(protocol);
                }
            }
        }

        /// <summary>Gets whether this class is the one given or derives from it.</summary>
        /// <param name="runtimeClass">The class.</param>
        /// <returns>True when it does.</returns>
        public bool IsDerivedFrom(RXClass runtimeClass)
        {
            if (runtimeClass == null)
            {
                throw new NullReferenceException();
            }

            for (RXClass at = this; at != null; at = at.MyParent)
            {
                if (ReferenceEquals(at, runtimeClass))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gives the .NET type of the class's objects; of a class OpenCAD2D.Mgd has no type of its own for, that of the
        /// nearest class above it that has one, and null where there is none.
        /// </summary>
        /// <returns>The type.</returns>
        public Type GetRuntimeType() => _type ?? MyParent?.GetRuntimeType();

        /// <summary>
        /// Makes a new object of the class, in no drawing; a class that cannot be made (<c>AcDbEntity</c>) is a
        /// <see cref="NullReferenceException"/>, as in AutoCAD 2021.
        /// </summary>
        /// <returns>The object.</returns>
        public object Create()
        {
            Type type = _type;
            return type == null || type.IsAbstract || type.GetConstructor(Type.EmptyTypes) == null
                ? throw new NullReferenceException()
                : Activator.CreateInstance(type);
        }
    }
}
