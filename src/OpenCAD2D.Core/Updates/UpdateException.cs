using System;

namespace OpenCAD2D.Updates
{
    /// <summary>What went wrong with an update check or download.</summary>
    internal enum UpdateFault
    {
        /// <summary>The server could not be reached, answered an error or a redirect, or was too slow.</summary>
        Network,

        /// <summary>The answer is not a release this app can read: not JSON, no tag, or a pre-release tag.</summary>
        Unreadable,

        /// <summary>The download was refused before or while it ran: an address, a file name or a size it may not have.</summary>
        Refused,

        /// <summary>The file downloaded is not the one the release published: its SHA-256 differs.</summary>
        DigestMismatch,

        /// <summary>The release publishes no SHA-256 for its setup, so nothing is installed from it.</summary>
        NoDigest,

        /// <summary>The setup could not be written to the folder it is downloaded to.</summary>
        Disk,
    }

    /// <summary>
    /// A failure of an update check or download, with the sentence to show. A request cancelled by the caller is not one: it
    /// throws <see cref="OperationCanceledException"/>.
    /// </summary>
    internal sealed class UpdateException : Exception
    {
        /// <summary>Makes the exception.</summary>
        /// <param name="fault">What went wrong.</param>
        /// <param name="message">The sentence.</param>
        /// <param name="host">The server the failure belongs to, as <c>api.github.com</c>; empty for none.</param>
        /// <param name="inner">The cause; null for none.</param>
        public UpdateException(UpdateFault fault, string message, string host = "", Exception inner = null)
            : base(message, inner)
        {
            Fault = fault;
            Host = host ?? string.Empty;
        }

        /// <summary>Gets what went wrong.</summary>
        public UpdateFault Fault { get; }

        /// <summary>Gets the server the failure belongs to; empty for none.</summary>
        public string Host { get; }

        /// <summary>Gets the SHA-256 the release published, 64 lower-case hex digits, for a <see cref="UpdateFault.DigestMismatch"/>; empty otherwise.</summary>
        public string Expected { get; internal set; } = string.Empty;

        /// <summary>Gets the SHA-256 of the file downloaded, 64 lower-case hex digits, for a <see cref="UpdateFault.DigestMismatch"/>; empty otherwise.</summary>
        public string Actual { get; internal set; } = string.Empty;
    }
}
