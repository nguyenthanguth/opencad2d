using System;
using System.Collections.Generic;
using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.Runtime
{
    /// <summary>Small helpers of AutoCAD's <c>Utilities</c>: the words of an error and of the reserved names.</summary>
    public class Utilities
    {
        // Name, and local name where it differs, in the order of ReservedStringEnumType.
        private static readonly (string Name, string Local)[] Reserved =
        {
            ("ByLayer", "ByLayer"),
            ("ByBlock", "ByBlock"),
            ("None", "None"),
            ("Continuous", "Continuous"),
            ("Standard", "Standard"),
            ("Normal", "Normal"),
            ("Defpoints", "Defpoints"),
            ("Default", "Default"),
            ("missing", "missing"),
            ("ByColor", "ByColor"),
            ("Model", "Model"),
            ("Global", "Global"),
            ("2dWireframe", "2D Wireframe"),
            ("Wireframe", "Wireframe"),
            ("Hidden", "Hidden"),
            ("Realistic", "Realistic"),
            ("Conceptual", "Conceptual"),
            ("_TITLE", "Title"),
            ("_HEADER", "Header"),
            ("_DATA", "Data"),
            ("Shades of Gray", "Shades of Gray"),
            ("Sketchy", "Sketchy"),
            ("X-Ray", "X-Ray"),
            ("Shaded with edges", "Shaded with edges"),
            ("Shaded", "Shaded"),
        };

        /// <summary>Gives the words of an error: <c>eInvalidInput</c>.</summary>
        /// <param name="eStatus">The error.</param>
        /// <returns>The words.</returns>
        public static string GetErrorStatus(ErrorStatus eStatus) => ErrorWords.Of(eStatus);

        /// <summary>Gives a reserved name, as <c>ByLayer</c>.</summary>
        /// <param name="reservedType">Which.</param>
        /// <param name="bGetLocalized">The name the user sees.</param>
        /// <returns>The name.</returns>
        public static string GetReservedString(ReservedStringEnumType reservedType, bool bGetLocalized)
        {
            (string name, string local) = Reserved[(int)reservedType];
            return bGetLocalized ? local : name;
        }

        /// <summary>
        /// Gives a reserved name as AutoCAD writes it, whatever the case given: "bylayer" is "ByLayer"; another text as it is.
        /// </summary>
        /// <param name="pGlobalName">The name.</param>
        /// <returns>The name.</returns>
        public static string TranslateReservedString(string pGlobalName)
        {
            foreach ((string name, string local) in Reserved)
            {
                if (string.Equals(name, pGlobalName, StringComparison.OrdinalIgnoreCase))
                {
                    return local;
                }
            }

            return pGlobalName;
        }
    }
}
