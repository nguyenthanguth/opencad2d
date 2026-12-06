"""Importing a tool folder by its path, and finding a function of it again in another process.

``opencad2d.tool`` imports a folder that a module name cannot reach (one named like a module already loaded, ``json``, or with a
dot or a space in its name) under a name of its own, ``opencad2d_tool_<name>_<hash>`` (with 8 hex digits of the resolved folder path). A worker process of ``opencad2d.parallel`` is not
given that name by the interpreter, so a function of such a folder is pickled as the place of its folder and found again here,
when the worker first calls it.
"""

from __future__ import annotations

import hashlib
import importlib
import importlib.util
import re
import sys
from collections.abc import Callable
from pathlib import Path
from types import ModuleType
from typing import Any

PREFIX: str = "opencad2d_tool_"
"""The start of the module name of a tool folder imported by its path."""


def import_by_path(folder: Path) -> ModuleType:
    """Imports the folder's ``__init__.py`` as a package of a name of its own, so that no other module of that name is in the way."""
    resolved = folder.resolve()
    entry = resolved / "__init__.py"
    if not entry.is_file():
        raise ImportError(f"The folder {folder} has no __init__.py to import.")
    digest = hashlib.sha256(str(resolved).encode("utf-8")).hexdigest()[:8]
    clean = re.sub(r"\W", "_", resolved.name)
    name = f"{PREFIX}{clean}_{digest}"
    spec = importlib.util.spec_from_file_location(name, entry, submodule_search_locations=[str(resolved)])
    if spec is None or spec.loader is None:
        raise ImportError(f"The folder {folder} has no __init__.py to import.")
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    try:
        spec.loader.exec_module(module)
    except BaseException:
        prefix = name + "."
        for key in [k for k in sys.modules if k == name or k.startswith(prefix)]:
            sys.modules.pop(key, None)
        raise
    return module


def _find(module: str, qualname: str) -> Any:
    """What ``module`` holds under ``qualname``, as pickle looks a function up."""
    found: Any = importlib.import_module(module)
    for part in qualname.split("."):
        found = getattr(found, part)
    return found


def function_of(folder: str, module: str, qualname: str) -> Callable[..., Any]:
    """The function ``qualname`` of ``module``, a module of the tool folder ``folder`` that was imported by its path: the folder
    is imported again here where this process has not done so."""
    if module.split(".")[0] not in sys.modules:
        import_by_path(Path(folder))
    return _find(module, qualname)


_found: dict[tuple[str, str, str], tuple[Callable[..., Any] | None, BaseException | None]] = {}
"""What ``Lazy.resolve`` found for each place in this process: the function, or the exception its import raised."""


class Lazy:
    """Where a function of a tool folder imported by its path is, which finds it (``function_of``) once, with ``resolve``, and not
    when it is unpickled: a module that fails to import in a worker is then the error of each item, with its own words, and not a
    worker that ends before it has an item. A worker calls ``resolve`` before it takes an item, so a slow import is not counted in
    the time of the first item."""

    def __init__(self, folder: str, module: str, qualname: str) -> None:
        self._where = (folder, module, qualname)

    def resolve(self) -> None:
        """Imports the tool folder and finds the function, keeping what came of it, the function or the exception; it raises
        nothing and does it once in a process."""
        if self._where not in _found:
            try:
                _found[self._where] = (function_of(*self._where), None)
            except (Exception, SystemExit) as error:  # noqa: BLE001  (an import that fails is that item's error, not the worker's end)
                _found[self._where] = (None, error)

    def __call__(self, *args: Any) -> Any:
        self.resolve()
        function, error = _found[self._where]
        if function is None:
            assert error is not None
            raise error.with_traceback(None)
        return function(*args)


class ByPath:
    """A function of a tool folder imported by its path, which pickles as where to find it (``Lazy``) and not as the module
    name a worker could not import. It calls the function it holds, in the process that made it."""

    def __init__(self, function: Callable[..., Any], folder: str) -> None:
        self._function = function
        self._folder = folder

    def __call__(self, *args: Any) -> Any:
        return self._function(*args)

    def __reduce__(self) -> tuple[type[Lazy], tuple[str, str, str]]:
        return Lazy, (self._folder, self._function.__module__, self._function.__qualname__)


def by_path(function: Callable[..., Any]) -> Callable[..., Any]:
    """The function made picklable for a worker where it lives in a tool folder imported by its path and is found again by its name
    there (a function of the module, a method of a class of it); the function itself, to pickle as it would, where it is not."""
    module = str(getattr(function, "__module__", ""))
    qualname = str(getattr(function, "__qualname__", ""))
    root = sys.modules.get(module.split(".")[0])
    if not module.startswith(PREFIX) or root is None or not getattr(root, "__file__", None):
        return function
    try:
        if _find(module, qualname) is not function:
            return function
    except (ImportError, AttributeError):
        return function
    return ByPath(function, str(Path(str(root.__file__)).parent))
