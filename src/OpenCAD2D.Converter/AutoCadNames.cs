using System;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Converter
{
    /// <summary>How the files of AutoCAD are known by their names.</summary>
    internal static class AutoCadNames
    {
        private static readonly Regex Library = new Regex(
            @"^(accoremgd|acdbmgd|acmgd|acdbmgdbrep|AdWindows|AcWindows|AcMPolygonMGD|AcCui|AcDx|AcMr|acTcMgd|AcExportLayoutEx|AcPublishMgd|AcLayer|AcCustomize)$",
            RegexOptions.IgnoreCase
        );

        private static readonly Regex Com = new Regex(
            @"^(Autodesk\.AutoCAD\.Interop(\.Common)?|AXDBLib|AutoCAD)$",
            RegexOptions.IgnoreCase
        );

        private static readonly Regex Vertical = new Regex(
            @"^(Aec|Aecc|AeccDb|AecDb|ManagedMapApi|Autodesk\.(Aec|Civil|Gis)).*",
            RegexOptions.IgnoreCase
        );

        private static readonly Regex Package = new Regex(
            @"^(AutoCAD\.NET|AutoCAD\d{4}|Speckle\.AutoCAD\.API|Autodesk\.AutoCAD)(\..*)?$",
            RegexOptions.IgnoreCase
        );

        /// <summary>Whether an assembly, by its simple name, is one of AutoCAD's .NET libraries.</summary>
        public static bool IsLibrary(string name) => Library.IsMatch(name);

        /// <summary>Whether an assembly or COM reference reaches AutoCAD through COM.</summary>
        public static bool IsCom(string name) => Com.IsMatch(name);

        /// <summary>Whether an assembly belongs to a product built on AutoCAD (Civil 3D, Architecture, Map).</summary>
        public static bool IsVertical(string name) => Vertical.IsMatch(name);

        /// <summary>Whether a NuGet package carries AutoCAD's libraries.</summary>
        public static bool IsPackage(string id) => Package.IsMatch(id);
    }
}
