#!/usr/bin/env python3
"""Makes a copy of the built documentation site that works when its pages are opened as files (file://), for the help
folder of the setup.

The site docfx builds (the modern template) is made for a web server. Opened from the disk, a browser refuses three
things it does: a module script (every page loads the template's code through one, so none of it runs and the sidebar,
the header menu and the search all stay empty), a Worker (the search runs in one) and fetch() of a local file (the
sidebar and the header menu read toc.json through it). This script leaves the site folder as it is and writes a second
folder, `--out`, in which:

  * the template's code (public/docfx.min.js and the one chunk it imports) is written again as one classic script,
    public/offline-docfx.js, and every page loads that script, deferred, in place of the module;
  * toc.json of every folder is kept in a script, public/offline-data-<path>.js, that the page's loader reads where it
    would fetch the file;
  * the search is the template's own box and result list over a small search of the page titles and texts, run on the
    page: a page matches when it holds every word typed, and one with a word in its title comes first. The pages are in
    public/offline-index.js, loaded on the first search, not on every page;
  * the highlighter of the code blocks (public/es-*.min.js) is a classic script, public/offline-es.js, loaded when a page
    has a code block.

Files nothing reads from the disk (the maps, xrefmap.yml, manifest.json, index.json, the search worker, the diagram and
formula code, the language files of the search) are not copied: the guides have no diagram and no formula, and the
script stops with an error if a page has one. The pages themselves are not touched except for that one script tag.

    python -I tools/docs/offline.py --site artifacts/site --out artifacts/help

Standard library only. The copy is written in a folder beside --out (its name and `.partial`) and takes the place of --out
only when it is whole, so a failure leaves --out as it was; it has the same bytes on every run. --out and --site must be two
folders, neither inside the other. Exit 0 on success, 1 with `error: <reason>` on standard error when the site is not what
the script knows (another docfx version, a main.js that holds something, a page with a diagram) or the folders overlap, 2 on
wrong arguments.
"""

from __future__ import annotations

import argparse
import json
import re
import shutil
import sys
from pathlib import Path

# The page's reader of the files this script writes, set up before the template's own code. A page opened from the disk
# finds its files beside the script, whatever its depth.
LOADER = r"""
(function () {
  var base = document.currentScript.src.replace(/[^\/]*$/, "");
  window.__ocadData = {};
  window.__ocadModules = {};

  function load(name) {
    return new Promise(function (resolve, reject) {
      var s = document.createElement("script");
      s.src = base + name;
      s.onload = resolve;
      s.onerror = function () { reject(new Error("Cannot load " + name)); };
      document.head.appendChild(s);
    });
  }

  // The highlighter the template imports as a module: here a classic script that sets its exports.
  window.__ocadImport = function (name) {
    if (window.__ocadModules[name]) {
      return Promise.resolve(window.__ocadModules[name]);
    }
    return load("offline-" + name + ".js").then(function () { return window.__ocadModules[name]; });
  };

  // fetch() of a toc.json the page is a folder of: answered from the copy in a script, where there is one.
  window.__ocadFetch = function (url) {
    var rel = document.querySelector('meta[name="docfx:rel"]');
    var root = new URL((rel && rel.content) || "./", window.location.href).href;
    var key = url.href.indexOf(root) === 0 ? url.href.slice(root.length) : "";
    if (!key || key.indexOf("toc.json") < 0) {
      return fetch(url);
    }
    var data = window.__ocadData[key];
    var ready = data ? Promise.resolve() : load("offline-data-" + key.replace(/\//g, "_").replace(/\.json$/, "") + ".js");
    return ready.then(function () {
      var d = window.__ocadData[key];
      return { json: function () { return Promise.resolve(d); } };
    });
  };

  // The search the template starts as a Worker: it answers the same messages.
  function OcadSearch() {
    this.onmessage = null;
    this.onerror = null;
    this.pages = null;
  }

  OcadSearch.prototype.post = function (e, d) {
    if (this.onmessage) {
      this.onmessage({ data: { e: e, d: d } });
    }
  };

  OcadSearch.prototype.postMessage = function (m) {
    var self = this;
    if (m.init) {
      self.post("index-ready");
      return;
    }
    if (m.q === undefined) {
      return;
    }
    var words = m.q.split(/\s+/).map(function (w) { return w.replace(/^\+/, "").toLowerCase(); }).filter(Boolean);
    var ready = self.pages ? Promise.resolve() : load("offline-index.js").then(function () {
      self.pages = Object.keys(window.__ocadIndex).sort().map(function (k) {
        var p = window.__ocadIndex[k];
        return { page: p, title: p.title.toLowerCase(), text: p.summary.toLowerCase() };
      });
    });
    ready.then(function () {
      var found = [];
      self.pages.forEach(function (p) {
        var score = 0;
        for (var i = 0; i < words.length; i++) {
          var inTitle = p.title.indexOf(words[i]) >= 0;
          if (!inTitle && p.text.indexOf(words[i]) < 0) {
            return;
          }
          score += inTitle ? 10 : 1;
        }
        found.push({ page: p.page, score: score });
      });
      // The pages are in the order of their address, so a stable sort keeps the address as the tie-break.
      found.sort(function (a, b) { return b.score - a.score; });
      self.post("query-ready", found.map(function (f) { return f.page; }));
    }, function (err) {
      if (self.onerror) { self.onerror(err); }
    });
  };
  window.__ocadSearch = OcadSearch;
})();
"""

CHUNK_IMPORT = re.compile(r'^import\{([^}]*)\}from"\./chunk-[A-Za-z0-9]+\.min\.js";')
EXPORT = re.compile(r"export\{([^}]*)\};?\s*$")


class SiteError(Exception):
    """The site is not what the script knows."""


def strip_trailer(text: str) -> str:
    """Drops the signature block and the source map line the template's files end with."""
    lines = [line for line in text.split("\n") if not line.startswith("// SIG //") and not line.startswith("//# sourceMappingURL=")]
    return "\n".join(lines).rstrip() + "\n"


def import_names(names: str) -> str:
    """Turns the names of `import{a as x,b as y}` into the pattern `a:x,b:y` of a destructuring."""
    return ",".join(item.strip().replace(" as ", ":") for item in names.split(","))


def export_object(names: str) -> str:
    """Turns the names of `export{a as default,b as Name}` into `return{default:a,Name:b}`: the name after `as` is the key."""
    pairs = []
    for item in names.split(","):
        pieces = item.strip().split(" as ")
        pairs.append(f"{pieces[-1]}:{pieces[0]}")
    return "return{" + ",".join(pairs) + "};"


def to_function(text: str, own_name: str) -> str:
    """Writes an ES module of the site as a classic script: a function that takes the shared chunk where the module
    imported it and gives back what the module exported, assigned to `window.__ocadModules[own_name]`."""
    text = strip_trailer(text)
    imported = CHUNK_IMPORT.match(text)
    destructure = ""
    if imported:
        destructure = "const{" + import_names(imported.group(1)) + "}=window.__ocadChunk;"
        text = text[imported.end():]
    if re.search(r"(^|[;}])import[{ *]", text):
        raise SiteError(f"{own_name}: an import other than the shared chunk")
    exported = EXPORT.search(text)
    returned = "return{};"
    if exported:
        returned = export_object(exported.group(1))
        text = text[: exported.start()]
    return f'window.__ocadModules["{own_name}"]=(function(){{"use strict";{destructure}\n{text}\n{returned}}})();\n'


def replace_once(text: str, pattern: str, replacement: str, what: str) -> str:
    """Replaces the one place `pattern` (a regular expression) matches; any other count is a different template."""
    found = re.findall(pattern, text)
    if len(found) != 1:
        raise SiteError(f"{what}: expected 1 place in docfx.min.js, found {len(found)}")
    return re.sub(pattern, lambda _: replacement, text)


def build_template_script(public: Path) -> str:
    """The script that replaces public/docfx.min.js: the loader, the shared chunk, then the template's code."""
    docfx = strip_trailer((public / "docfx.min.js").read_text(encoding="utf-8"))
    chunk_match = CHUNK_IMPORT.match(docfx)
    if not chunk_match:
        raise SiteError("docfx.min.js does not start with the import of its chunk")
    chunk_name = re.search(r'from"\./(chunk-[A-Za-z0-9]+\.min\.js)"', chunk_match.group(0)).group(1)
    chunk = strip_trailer((public / chunk_name).read_text(encoding="utf-8"))
    exported = EXPORT.search(chunk)
    if not exported:
        raise SiteError(f"{chunk_name} has no export")
    shared = "window.__ocadChunk=(function(){" + chunk[: exported.start()] + export_object(exported.group(1)) + "})();\n"

    # The template reads the site's own main.js for the settings of a page; the copy answers with an empty object, which is
    # what a main.js that holds nothing but `export default {}` gives.
    main_js = public / "main.js"
    if not main_js.is_file() or strip_trailer(main_js.read_text(encoding="utf-8")).strip() != "export default {}":
        raise SiteError("public/main.js is not `export default {}`: the offline copy would drop its settings")

    body = docfx[chunk_match.end():]
    destructure = "const{" + import_names(chunk_match.group(1)) + "}=window.__ocadChunk;"
    body = replace_once(body, r'import\("\./main\.js"\)\.then\(\w+=>\w+\.default\)', "Promise.resolve({})", "main.js")
    body = replace_once(body, r'import\("\./es-[A-Za-z0-9]+\.min\.js"\)', 'window.__ocadImport("es")', "the highlighter")
    body = replace_once(
        body, r'new Worker\(\w+\+"public/search-worker\.min\.js",\{type:"module"\}\)', "new window.__ocadSearch", "the search worker"
    )
    # The two places the template reads a toc.json with fetch.
    count = body.count("await(await fetch(")
    if count != 1:
        raise SiteError(f"the toc fetch: expected 1 place, found {count}")
    body = body.replace("await(await fetch(", "await(await window.__ocadFetch(")
    count = body.count("await fetch(")
    if count != 1:
        raise SiteError(f"the navbar fetch: expected 1 place, found {count}")
    body = body.replace("await fetch(", "await window.__ocadFetch(")
    if re.search(r"[^.\w]fetch\(", body) or "XMLHttpRequest" in body:
        raise SiteError("docfx.min.js reads a file by a way this script does not know")
    # Top-level await is allowed in a module, not in a function: the whole body runs inside an async function.
    return LOADER.lstrip() + shared + "(async function(){\"use strict\";" + destructure + "\n" + body + "\n})();\n"


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--site", required=True, type=Path, help="the site docfx built")
    parser.add_argument("--out", required=True, type=Path, help="the folder to write, replaced when the copy is whole")
    args = parser.parse_args(argv)
    site: Path = args.site
    out: Path = args.out
    work = None

    try:
        if not (site / "index.html").is_file() or not (site / "public" / "docfx.min.js").is_file():
            raise SiteError(f"{site} is not a built docfx site (no index.html or public/docfx.min.js)")
        site_path, out_path = site.resolve(), out.resolve()
        if site_path == out_path or site_path in out_path.parents or out_path in site_path.parents:
            raise SiteError("--out and --site must be two folders, neither inside the other")

        template = build_template_script(site / "public")
        highlighter = next(iter(sorted((site / "public").glob("es-*.min.js"))), None)
        if highlighter is None:
            raise SiteError("no public/es-*.min.js (the highlighter)")
        highlighter_script = to_function(highlighter.read_text(encoding="utf-8"), "es")

        # Written in a folder beside --out and renamed at the end, so that a failure leaves --out as it was.
        work = out_path.parent / (out_path.name + ".partial")
        if work.exists():
            shutil.rmtree(work)
        public_out = work / "public"

        def skip(directory: str, names: list[str]) -> list[str]:
            at_public = Path(directory).resolve() == (site / "public").resolve()
            at_root = Path(directory).resolve() == site.resolve()
            skipped = [n for n in names if n.endswith(".map")]
            if at_public:
                skipped += [n for n in names if n.endswith(".js")]
            if at_root:
                skipped += [n for n in names if n in ("xrefmap.yml", "manifest.json", "index.json")]
            return skipped

        shutil.copytree(site, work, ignore=skip)

        def write(path: Path, text: str) -> None:
            path.parent.mkdir(parents=True, exist_ok=True)
            with open(path, "w", encoding="utf-8", newline="\n") as f:
                f.write(text)

        write(public_out / "offline-docfx.js", template)
        write(public_out / "offline-es.js", highlighter_script)

        index = json.loads((site / "index.json").read_text(encoding="utf-8"))
        write(public_out / "offline-index.js", "window.__ocadIndex=" + json.dumps(index, separators=(",", ":"), sort_keys=True) + ";\n")

        for toc in sorted(site.rglob("toc.json")):
            key = toc.relative_to(site).as_posix()
            data = json.loads(toc.read_text(encoding="utf-8"))
            name = "offline-data-" + key.replace("/", "_")[: -len(".json")] + ".js"
            write(public_out / name, "window.__ocadData[" + json.dumps(key) + "]=" + json.dumps(data, separators=(",", ":")) + ";\n")

        tag = re.compile(r'<script type="module" src="([^"]*)public/docfx\.min\.js"></script>')
        rewritten = 0
        for page in sorted(work.rglob("*.html")):
            text = page.read_text(encoding="utf-8")
            # No page may need what is not copied.
            if "lang-mermaid" in text or 'class="math' in text or "data-mermaid" in text:
                raise SiteError(f"{page}: a diagram or a formula, whose code the offline copy does not carry")
            changed, n = tag.subn(lambda m: f'<script defer src="{m.group(1)}public/offline-docfx.js"></script>', text)
            if n:
                rewritten += 1
                with open(page, "w", encoding="utf-8", newline="") as f:
                    f.write(changed)
        if rewritten == 0:
            raise SiteError("no page loads public/docfx.min.js")
        if out.exists():
            shutil.rmtree(out)
        work.rename(out)
        work = None
        print(f"offline copy of {site} written to {out}: {rewritten} pages rewritten")
    except SiteError as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    finally:
        if work is not None and work.exists():
            shutil.rmtree(work)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
