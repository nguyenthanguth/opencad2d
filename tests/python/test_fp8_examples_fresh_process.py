"""FP8 (D1-15): every example of ``src/python/examples`` is importable in a fresh process, as ``python <file>`` starts one.

The remote tests load an example in a process that has imported ``opencad2d`` already, which is why ``pick_and_mark.py``
passed them while ``from System import TimeSpan`` above ``from opencad2d.cad import ...`` failed with ``ModuleNotFoundError``
for whoever ran the file: the CLR namespaces exist only once ``opencad2d`` has started .NET. Each example is run here with
``runpy`` in an interpreter of its own, under a name other than ``__main__`` so that the call of ``main`` is left out (the
remote examples need an app, the tools run only inside one): its imports and its definitions run, and nothing else.
"""

import subprocess
from collections.abc import Callable
from pathlib import Path

import pytest

EXAMPLES = Path(__file__).resolve().parents[2] / "src" / "python" / "examples"
FILES = sorted(
    (path for path in EXAMPLES.rglob("*.py") if path.name != "__init__.py" or path.parent.parent.name == "tools"),
    key=lambda path: path.relative_to(EXAMPLES).as_posix(),
)
RUN = "import runpy, sys; runpy.run_path(sys.argv[1], run_name='example')"


def test_the_examples_are_found() -> None:
    assert len(FILES) >= 19


@pytest.mark.parametrize("path", FILES, ids=lambda path: path.relative_to(EXAMPLES).as_posix())
def test_an_example_imports_in_a_fresh_process(
    path: Path, python: Callable[..., "subprocess.CompletedProcess[str]"]
) -> None:
    done = python(RUN, str(path))

    assert done.returncode == 0, done.stderr
