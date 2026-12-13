using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OpenCAD2D.Tests
{
    /// <summary>
    /// GitHub's API and the website's download link as a test serves them, with no network: what each request is answered with is
    /// <see cref="Respond"/>, which a test sets (a release, a redirect, a status, a body that stops, a network that is down). Every
    /// request it sees is kept in <see cref="Requests"/>, so that a test can say that nothing was asked, and its User-Agent and
    /// Accept and Authorization headers in <see cref="Agents"/>, <see cref="Accepts"/> and <see cref="Authorizations"/>.
    /// </summary>
    internal sealed class FakeUpdateServer : HttpMessageHandler
    {
        /// <summary>
        /// The answer of <c>GET /repos/nguyenthanguth/opencad2d/releases/latest</c> as GitHub gave it for 3.1.0 on 2026-12-13, with the
        /// author and the other links left out and the release notes cut after their fifth paragraph.
        /// </summary>
        public const string LatestRelease = """
{
  "url": "https://api.github.com/repos/nguyenthanguth/opencad2d/releases/479600798",
  "html_url": "https://github.com/nguyenthanguth/opencad2d/releases/tag/v3.1.0",
  "id": 479600798,
  "tag_name": "v3.1.0",
  "target_commitish": "main",
  "name": "OpenCAD2D 3.1.0",
  "draft": false,
  "prerelease": false,
  "created_at": "2026-12-12T15:04:30Z",
  "published_at": "2026-12-12T15:47:39Z",
  "assets": [
    {
      "name": "opencad2d-3.1.0-py3-none-win_amd64.whl",
      "size": 17485579,
      "digest": "sha256:a20a04c32a04595d551431c57fcaf3c8f6b839bc8f43b35e099fde2eae9c1ad1",
      "state": "uploaded",
      "content_type": "application/octet-stream",
      "browser_download_url": "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.1.0/opencad2d-3.1.0-py3-none-win_amd64.whl"
    },
    {
      "name": "OpenCAD2D-Setup-3.1.0.exe",
      "size": 96813959,
      "digest": "sha256:72a312913301f980fdbcf1966e34999f7366830214bd51877fc9cd4e466f0d7b",
      "state": "uploaded",
      "content_type": "application/x-msdownload",
      "browser_download_url": "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.1.0/OpenCAD2D-Setup-3.1.0.exe"
    },
    {
      "name": "OpenCAD2D.Core.3.1.0.nupkg",
      "size": 4358162,
      "digest": "sha256:8efcbc1d7c666f4c0dcbdccffe1d88b7f2ab4e068812029c212b94029742c2fc",
      "state": "uploaded",
      "content_type": "application/octet-stream",
      "browser_download_url": "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.1.0/OpenCAD2D.Core.3.1.0.nupkg"
    },
    {
      "name": "OpenCAD2D.Remote.3.1.0.nupkg",
      "size": 123976,
      "digest": "sha256:4c09205941d9a6be01c716540a2aeda2b775b7b66deb21f8aa533b96a9694771",
      "state": "uploaded",
      "content_type": "application/octet-stream",
      "browser_download_url": "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.1.0/OpenCAD2D.Remote.3.1.0.nupkg"
    }
  ],
  "body": "OpenCAD2D 3.1.0, a free 2D CAD program for Windows that works like AutoCAD 2021.\n\nThe setup `OpenCAD2D-Setup-3.1.0.exe` is attached below (per-user install, .NET included, no administrator needed). The Python package is `pip install opencad2d==3.1.0`. Tools made by others: https://opencad2d.com/share\n\n## Highlights\n\n**Excel sheets and other OLE objects are shown.** An Excel sheet pasted into a drawing (an embedded OLE object) is drawn from the picture the drawing keeps of it, as AutoCAD 2021 shows it, Korean and other text included; a static metafile picture is drawn too. Pictures are played at the size they are shown, so a drawing of 613 sheets fits on the screen in under a second. Right-click an OLE object for the **OLE** menu: **Open** opens the embedded workbook in Excel (a copy; changes are not brought back yet), **Reset** gives it back its own size. The commands are `OLEOPEN` and `OLERESET`.\n\n**Dynamic blocks through MCP.** An AI agent can now make a dynamic block from nothing and use it: `define_dynamic_block` gives a block linear, polar, XY, point, rotation, flip, alignment, base point, visibility and lookup parameters with value sets, and the move, scale, stretch, polar stretch, array, rotate and flip actions that follow them, in one undo step; `get_dynamic_properties`, `set_dynamic_property` and `reset_block` read, set and reset a block reference's properties, and `get_block` describes a dynamic block. Blocks made this way open in AutoCAD 2021 with AUDIT finding no error."
}
""";

        private readonly object _lock = new object();
        private readonly List<string> _requests = new List<string>();
        private readonly List<string> _agents = new List<string>();
        private readonly List<string> _accepts = new List<string>();
        private readonly List<string> _authorizations = new List<string>();

        /// <summary>Gets or sets what a request is answered with; a 404 where not set.</summary>
        public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; }

        /// <summary>Gets the requests seen, in order, as <c>GET https://api.github.com/...</c>.</summary>
        public IReadOnlyList<string> Requests
        {
            get
            {
                lock (_lock)
                {
                    return _requests.ToList();
                }
            }
        }

        /// <summary>Gets the User-Agent of each request, in order.</summary>
        public IReadOnlyList<string> Agents
        {
            get
            {
                lock (_lock)
                {
                    return _agents.ToList();
                }
            }
        }

        /// <summary>Gets the Accept header of each request, in order.</summary>
        public IReadOnlyList<string> Accepts
        {
            get
            {
                lock (_lock)
                {
                    return _accepts.ToList();
                }
            }
        }

        /// <summary>Gets the Authorization header of each request, in order; empty for a request that sent none.</summary>
        public IReadOnlyList<string> Authorizations
        {
            get
            {
                lock (_lock)
                {
                    return _authorizations.ToList();
                }
            }
        }

        /// <summary>Makes a client over this server that follows no redirect, as the app's does.</summary>
        /// <returns>The client.</returns>
        public HttpClient Client() => new HttpClient(this);

        /// <summary>Answers each request with a fixed answer chosen by its address, a 404 for any other.</summary>
        /// <param name="routes">The answers by address, as <c>https://api.github.com/repos/nguyenthanguth/opencad2d/releases/latest</c>.</param>
        public void Route(IDictionary<string, Func<HttpResponseMessage>> routes) =>
            Respond = (request, cancel) =>
                Task.FromResult(
                    routes.TryGetValue(request.RequestUri.AbsoluteUri, out Func<HttpResponseMessage> answer)
                        ? answer()
                        : new HttpResponseMessage(HttpStatusCode.NotFound)
                );

        /// <summary>A 200 with a JSON body.</summary>
        /// <param name="json">The body.</param>
        /// <returns>The answer.</returns>
        public static HttpResponseMessage Json(string json) =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, new UTF8Encoding(false), "application/json"),
            };

        /// <summary>A 200 with a body of bytes.</summary>
        /// <param name="bytes">The body.</param>
        /// <returns>The answer.</returns>
        public static HttpResponseMessage File(byte[] bytes) =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

        /// <summary>A 302 to an address.</summary>
        /// <param name="location">The address; may be relative.</param>
        /// <returns>The answer.</returns>
        public static HttpResponseMessage Redirect(string location)
        {
            var answer = new HttpResponseMessage(HttpStatusCode.Found);
            answer.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return answer;
        }

        /// <summary>A status with no body.</summary>
        /// <param name="status">The status.</param>
        /// <returns>The answer.</returns>
        public static HttpResponseMessage Status(HttpStatusCode status) => new HttpResponseMessage(status);

        /// <summary>Makes the bytes of a setup that is nothing but a count, so that two of them differ.</summary>
        /// <param name="length">How many bytes.</param>
        /// <param name="seed">A number that makes this setup differ from another of the same length.</param>
        /// <returns>The bytes.</returns>
        public static byte[] Setup(int length, byte seed = 1)
        {
            var bytes = new byte[length];

            for (int i = 0; i < length; i++)
            {
                bytes[i] = (byte)((i * 31 + seed) & 0xFF);
            }

            return bytes;
        }

        /// <summary>The SHA-256 of some bytes as 64 lower-case hex digits.</summary>
        /// <param name="bytes">The bytes.</param>
        /// <returns>The digest.</returns>
        public static string Sha(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
            }
        }

        /// <summary>
        /// The JSON GitHub gives for a release of a version whose setup is these bytes, as the app reads it: the tag, the date, the
        /// notes, and the setup with its address, size and digest.
        /// </summary>
        /// <param name="version">The version, as <c>3.2.0</c>.</param>
        /// <param name="setup">The bytes of the setup; its size and SHA-256 are published.</param>
        /// <param name="notes">The release notes.</param>
        /// <param name="digest">The digest to publish instead of the real one; null for the real; empty for none.</param>
        /// <param name="url">The address of the setup; the release page's of this version where null.</param>
        /// <returns>The JSON.</returns>
        public static string Release(
            string version,
            byte[] setup,
            string notes = "Notes.",
            string digest = null,
            string url = null
        )
        {
            string published =
                digest == null ? "sha256:" + Sha(setup)
                : digest.Length == 0 ? null
                : digest;
            string address = url
                ?? "https://github.com/nguyenthanguth/opencad2d/releases/download/v"
                    + version
                    + "/OpenCAD2D-Setup-"
                    + version
                    + ".exe";
            return "{\"tag_name\":\"v"
                + version
                + "\",\"draft\":false,\"prerelease\":false,\"published_at\":\"2026-12-13T09:00:00Z\",\"body\":"
                + Quote(notes)
                + ",\"assets\":[{\"name\":\"OpenCAD2D-Setup-"
                + version
                + ".exe\",\"size\":"
                + setup.Length
                + (published == null ? string.Empty : ",\"digest\":\"" + published + "\"")
                + ",\"browser_download_url\":\""
                + address
                + "\"}]}";
        }

        private static string Quote(string text) =>
            "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";

        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            lock (_lock)
            {
                _requests.Add(request.Method.Method + " " + request.RequestUri.AbsoluteUri);
                _agents.Add(request.Headers.UserAgent.ToString());
                _accepts.Add(request.Headers.Accept.ToString());
                _authorizations.Add(request.Headers.Authorization?.ToString() ?? string.Empty);
            }

            return Respond == null
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))
                : Respond(request, cancel);
        }
    }
}
