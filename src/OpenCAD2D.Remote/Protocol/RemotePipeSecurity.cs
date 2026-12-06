using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// Checks on Windows that a connected named pipe belongs to the current user before the client sends any message or
    /// tool token over it: netstandard2.0 has no <c>PipeOptions.CurrentUserOnly</c>, so the check uses Win32
    /// <c>GetSecurityInfo</c> on the connected pipe handle and compares its owner SID against the current process token.
    /// </summary>
    internal static class RemotePipeSecurity
    {
        private const uint SeKernelObject = 6;
        private const uint OwnerSecurityInformation = 1;
        private const uint TokenQuery = 0x0008;
        private const int TokenUser = 1;
        private const int TokenOwner = 4;

        /// <summary>The well-known SID for <c>BUILTIN\Administrators</c>, accepted for older elevated apps whose pipe did not set <c>O:</c> explicitly.</summary>
        internal const string BuiltinAdministratorsSid = "S-1-5-32-544";

        [DllImport("advapi32.dll", SetLastError = false)]
        private static extern uint GetSecurityInfo(
            SafePipeHandle handle,
            uint objectType,
            uint securityInfo,
            out IntPtr sidOwner,
            IntPtr sidGroup,
            IntPtr dacl,
            IntPtr sacl,
            out IntPtr securityDescriptor
        );

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(
            IntPtr token,
            int informationClass,
            IntPtr information,
            int length,
            out int returned
        );

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr text);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>
        /// Gets whether the pipe handle is owned by the current Windows user (matching either the current process token's
        /// user SID or its default owner SID, so elevated and non-elevated processes of the same user both pass while any
        /// other local user's pipe is refused). Fails closed on Win32 errors; returns true only on non-Windows runtimes
        /// where advapi32 is absent.
        /// </summary>
        public static bool IsOwnedByCurrentUser(SafePipeHandle handle)
        {
            if (handle == null || handle.IsInvalid || handle.IsClosed)
            {
                return false;
            }

            try
            {
                string pipeOwner = PipeOwnerSid(handle);
                string currentUser = CurrentTokenSid(TokenUser);
                string currentOwner = CurrentTokenSid(TokenOwner);
                return IsAllowedOwnerSid(pipeOwner, currentUser, currentOwner);
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                return true;
            }
        }

        /// <summary>
        /// Gets whether a pipe's owner SID is allowed: matches the current process's user SID, its default owner SID,
        /// or <c>BUILTIN\Administrators</c> (<c>S-1-5-32-544</c>) so a normal client can still connect to an older app
        /// run as administrator while rejecting any other local user's SID.
        /// </summary>
        internal static bool IsAllowedOwnerSid(string pipeOwnerSid, string currentUserSid, string currentOwnerSid)
        {
            if (
                string.IsNullOrEmpty(pipeOwnerSid)
                || (string.IsNullOrEmpty(currentUserSid) && string.IsNullOrEmpty(currentOwnerSid))
            )
            {
                return false;
            }

            if (
                !string.IsNullOrEmpty(currentUserSid)
                && string.Equals(pipeOwnerSid, currentUserSid, StringComparison.OrdinalIgnoreCase)
            )
            {
                return true;
            }

            if (
                !string.IsNullOrEmpty(currentOwnerSid)
                && string.Equals(pipeOwnerSid, currentOwnerSid, StringComparison.OrdinalIgnoreCase)
            )
            {
                return true;
            }

            return string.Equals(pipeOwnerSid, BuiltinAdministratorsSid, StringComparison.OrdinalIgnoreCase);
        }

        private static string PipeOwnerSid(SafePipeHandle handle)
        {
            uint status = GetSecurityInfo(
                handle,
                SeKernelObject,
                OwnerSecurityInformation,
                out IntPtr ownerSid,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero,
                out IntPtr descriptor
            );

            try
            {
                if (status != 0 || ownerSid == IntPtr.Zero)
                {
                    return null;
                }

                return SidToString(ownerSid);
            }
            finally
            {
                if (descriptor != IntPtr.Zero)
                {
                    LocalFree(descriptor);
                }
            }
        }

        private static string CurrentTokenSid(int informationClass)
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out IntPtr token))
            {
                return null;
            }

            IntPtr buffer = IntPtr.Zero;

            try
            {
                GetTokenInformation(token, informationClass, IntPtr.Zero, 0, out int length);

                if (length <= 0)
                {
                    return null;
                }

                buffer = Marshal.AllocHGlobal(length);

                // Both TOKEN_USER (SID_AND_ATTRIBUTES) and TOKEN_OWNER start with a PSID pointer.
                if (!GetTokenInformation(token, informationClass, buffer, length, out _))
                {
                    return null;
                }

                IntPtr sid = Marshal.ReadIntPtr(buffer);
                return sid == IntPtr.Zero ? null : SidToString(sid);
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(buffer);
                }

                CloseHandle(token);
            }
        }

        private static string SidToString(IntPtr sid)
        {
            if (!ConvertSidToStringSidW(sid, out IntPtr text))
            {
                return null;
            }

            try
            {
                return Marshal.PtrToStringUni(text);
            }
            finally
            {
                LocalFree(text);
            }
        }
    }
}
