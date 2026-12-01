"""V14: a tool folder imported by its path whose module cannot be imported in a worker is the item's error with its real message,
not a worker that dies before it has an item (a broken pool, a worker that never gets ready)."""

import os
from pathlib import Path

import pytest

import opencad2d  # noqa: F401  (boots .NET and loads the assemblies)
from opencad2d._folder import import_by_path
from opencad2d.parallel import run_many

SOURCE = '''
import os

if os.getpid() != {parent}:
    raise RuntimeError("this module is refused in a worker")


def scaled(item, seed):
    return item * 2
'''


@pytest.mark.parametrize("timeout", [None, 120.0])
def test_a_tool_module_that_fails_to_import_in_the_worker_is_each_items_error_with_its_own_words(
    tmp_path: Path, timeout: float | None
) -> None:
    folder = tmp_path / "Stairs.v2"
    folder.mkdir()
    (folder / "__init__.py").write_text(SOURCE.replace("{parent}", str(os.getpid())), encoding="utf-8")
    module = import_by_path(folder)

    outcomes = run_many(module.scaled, [1, 2], workers=2, timeout=timeout)

    assert [o.value for o in outcomes] == [None, None]
    assert all(o.error is not None and "this module is refused in a worker" in o.error for o in outcomes)


SLOW_SOURCE = '''
import os
import time

if os.getpid() != {parent}:
    time.sleep(1.5)


def scaled(item, seed):
    return item * 2
'''


@pytest.mark.timing
@pytest.mark.parametrize("timeout", [None, 1.0])
def test_a_slow_import_of_the_tool_folder_in_the_worker_is_not_counted_in_the_time_of_an_item(
    tmp_path: Path, timeout: float | None
) -> None:
    folder = tmp_path / "Stairs.v2"
    folder.mkdir()
    (folder / "__init__.py").write_text(SLOW_SOURCE.replace("{parent}", str(os.getpid())), encoding="utf-8")
    module = import_by_path(folder)

    outcomes = run_many(module.scaled, [1, 2, 3], workers=2, timeout=timeout)

    assert [o.value for o in outcomes] == [2, 4, 6]
    assert [o.error for o in outcomes] == [None, None, None]
    assert all(o.seconds < 1.0 for o in outcomes)
