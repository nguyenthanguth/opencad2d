using System;

namespace OpenCAD2D.Runtime
{
    /// <summary>Turns the number a native call answers into an exception, as AutoCAD's <c>Interop</c>.</summary>
    public sealed class Interop
    {
        // The result buffer codes of AutoCAD's C interface: done, and cancelled.
        private const int Normal = 5100;
        private const int Cancelled = -5002;

        private Interop() { }

        /// <summary>Does nothing for 0; any other number is thrown as that <see cref="ErrorStatus"/>.</summary>
        /// <param name="returnValue">The number.</param>
        public static void Check(int returnValue)
        {
            if (returnValue != 0)
            {
                ThrowExceptionForErrorStatus(returnValue);
            }
        }

        /// <summary>Does nothing for 5100 (RTNORM); any other number is eInvalidInput.</summary>
        /// <param name="returnValue">The number.</param>
        public static void CheckAds(int returnValue)
        {
            if (returnValue != Normal)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        /// <summary>Gives true for 5100 (RTNORM), false for -5002 (RTCAN); any other number is eInvalidInput.</summary>
        /// <param name="returnValue">The number.</param>
        /// <returns>Whether the call was not cancelled.</returns>
        public static bool CheckAdsForCancel(int returnValue)
        {
            if (returnValue == Cancelled)
            {
                return false;
            }

            CheckAds(returnValue);
            return true;
        }

        /// <summary>Throws an <see cref="InvalidOperationException"/> for false.</summary>
        /// <param name="returnValue">The answer.</param>
        public static void CheckBool(bool returnValue)
        {
            if (!returnValue)
            {
                throw new InvalidOperationException();
            }
        }

        /// <summary>Throws an <see cref="InvalidOperationException"/> for 0.</summary>
        /// <param name="returnValue">The answer.</param>
        public static void CheckBoolean(int returnValue) => CheckBool(returnValue != 0);

        /// <summary>Throws a <see cref="NullReferenceException"/> for a zero pointer.</summary>
        /// <param name="returnValue">The pointer.</param>
        public static void CheckNull(IntPtr returnValue)
        {
            if (returnValue == IntPtr.Zero)
            {
                throw new NullReferenceException();
            }
        }

        /// <summary>Throws the <see cref="ErrorStatus"/> of a number, 0 included.</summary>
        /// <param name="errorStatus">The number.</param>
        public static void ThrowExceptionForErrorStatus(int errorStatus) =>
            throw new Exception((ErrorStatus)errorStatus);
    }
}
