using System;

namespace OpenCAD2D.Share
{
    /// <summary>
    /// The address of a tool on Share, as its page gives it: <c>https://opencad2d.com/share/stairs</c>, where <c>stairs</c> is
    /// the tool's slug. A slug is one to 64 lower-case letters, digits and hyphens.
    /// </summary>
    internal static class ShareLink
    {
        /// <summary>Gets the address Share is read at.</summary>
        public static Uri Site { get; } = new Uri("https://opencad2d.com/");

        /// <summary>
        /// Reads the slug out of a pasted link: <c>https://opencad2d.com/share/stairs</c> gives <c>stairs</c>; a trailing slash, a
        /// <c>www.</c> in front of the host, a query and a fragment are let go. The tool's page in another language of the
        /// site, under one first part of two letters or two, a hyphen and two (<c>/vi/share/stairs</c>,
        /// <c>/zh-cn/share/stairs</c>), is the same link. A link to another host, to another page of Share
        /// (<c>/share/by/someone</c>) or with no slug is no link to a tool.
        /// </summary>
        /// <param name="link">The text the user pasted; surrounding spaces are let go.</param>
        /// <param name="site">The address Share is read at; <see cref="Site"/> for the real one.</param>
        /// <param name="slug">The slug, or null where the text is no tool's link.</param>
        /// <returns>True where the text is a link to a tool.</returns>
        public static bool TryGetSlug(string link, Uri site, out string slug)
        {
            slug = null;

            if (site == null)
            {
                throw new ArgumentNullException(nameof(site));
            }

            if (
                string.IsNullOrWhiteSpace(link)
                || !Uri.TryCreate(link.Trim(), UriKind.Absolute, out Uri address)
                || !IsOnSite(address, site)
            )
            {
                return false;
            }

            string[] parts = address.AbsolutePath.Trim('/').Split('/');

            // The site's pages in each language stand under its own first part: /vi/, /ko/, /zh-cn/.
            int first = IsLanguage(parts[0]) ? 1 : 0;

            if (parts.Length != first + 2 || !string.Equals(parts[first], "share", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string name = parts[first + 1].ToLowerInvariant();

            if (!IsSlug(name))
            {
                return false;
            }

            slug = name;
            return true;
        }

        // Two ASCII letters, or two letters, a hyphen and two letters, in either case.
        private static bool IsLanguage(string part)
        {
            if (part.Length != 2 && !(part.Length == 5 && part[2] == '-'))
            {
                return false;
            }

            for (int i = 0; i < part.Length; i++)
            {
                if (i != 2 && !((part[i] >= 'a' && part[i] <= 'z') || (part[i] >= 'A' && part[i] <= 'Z')))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Gets whether <paramref name="address"/> uses the same scheme, host (allowing <c>www.</c>), and port as <paramref name="site"/> with no user info.</summary>
        internal static bool IsOnSite(Uri address, Uri site) =>
            address != null
            && site != null
            && string.Equals(address.Scheme, site.Scheme, StringComparison.OrdinalIgnoreCase)
            && address.Port == site.Port
            && string.IsNullOrEmpty(address.UserInfo)
            && (
                string.Equals(address.Host, site.Host, StringComparison.OrdinalIgnoreCase)
                || string.Equals(address.Host, "www." + site.Host, StringComparison.OrdinalIgnoreCase)
            );

        /// <summary>Gets whether a text is a slug: one to 64 lower-case letters, digits and hyphens, and not a Windows device name.</summary>
        /// <param name="text">The text.</param>
        /// <returns>True where it is.</returns>
        public static bool IsSlug(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 64)
            {
                return false;
            }

            foreach (char c in text)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'))
                {
                    return false;
                }
            }

            return !ShareInstaller.IsReserved(text);
        }
    }
}
