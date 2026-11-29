"""R14: a tool folder is imported by its path, so a folder named like a module the process has loaded (``json``), or with a dot in
its name (``Stairs.v2``), binds its commands like any other."""

from collections.abc import Callable
from pathlib import Path
from typing import Any

import pytest
from tool_process import ToolProcess

Started = Callable[..., tuple[ToolProcess, str, str]]
Make = Callable[[str, str], Path]
Run = Callable[[ToolProcess, str, str], int]

SOURCE = '''
import sys
from opencad2d.cad import command

@command("SAY")
def say():
    print("said", file=sys.stderr)
'''


@pytest.mark.parametrize("name", ["json", "queue", "Stairs.v2", "my tool"])
def test_a_folder_named_like_a_loaded_module_or_with_a_dot_binds_its_commands_and_runs_them(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any, name: str
) -> None:
    tool, _, token = start_tool(tool_folder(name, SOURCE))

    assert tool.receive("ready")["commands"] == ["SAY"]
    run = run_command(tool, "SAY", token)

    assert tool.receive("ended")["run"] == run
    assert tool.stderr == ["said"]


def test_a_folder_with_a_name_of_no_module_is_imported_under_that_name(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any
) -> None:
    source = SOURCE + '''
@command("NAME")
def name():
    print("module", __name__, file=sys.stderr)
'''
    tool, _, token = start_tool(tool_folder("Stairs", source))
    tool.receive("ready")

    run_command(tool, "NAME", token)

    tool.receive("ended")
    assert tool.stderr == ["module Stairs"]


def test_run_many_from_a_tool_imported_by_path_runs_its_function_in_workers_with_or_without_a_timeout(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any
) -> None:
    source = '''
import sys
from opencad2d.cad import command
from opencad2d.parallel import run_many

def double(item, seed):
    return item * 2

@command("MANY")
def many():
    for options in ({"workers": 1}, {"workers": 2}, {"workers": 2, "timeout": 120.0}):
        outcomes = run_many(double, [1, 2, 3], **options)
        print("many", options, [o.value for o in outcomes], [o.error for o in outcomes], file=sys.stderr)
'''
    tool, _, token = start_tool(tool_folder("json", source))
    tool.receive("ready")

    run_command(tool, "MANY", token)

    tool.receive("ended", timeout=240.0)
    assert tool.stderr == [
        "many {'workers': 1} [2, 4, 6] [None, None, None]",
        "many {'workers': 2} [2, 4, 6] [None, None, None]",
        "many {'workers': 2, 'timeout': 120.0} [2, 4, 6] [None, None, None]",
    ]
