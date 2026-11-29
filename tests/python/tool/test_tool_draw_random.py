"""R14: the sample tool ``examples/Pythons/DrawRandom`` (PYRANDOM) in the process of a tool, with its prompts answered on the command
line of the drawing: Enter at ``Specify opposite corner`` ends the command with no error."""

import time
from collections.abc import Callable
from pathlib import Path
from typing import Any

import pytest
from tool_process import ToolProcess

Started = Callable[..., tuple[ToolProcess, str, str]]
Make = Callable[[str, str], Path]
Run = Callable[[ToolProcess, str, str], int]

SAMPLE = Path(__file__).resolve().parents[3] / "examples" / "Pythons" / "DrawRandom"

# The folder a tool is started with is a thin one that notes each prompt the sample asks and its answer on the standard error,
# then loads the sample itself: the sample is run as it is shipped.
WRAPPER = '''
import importlib.util
import sys

import opencad2d.cad as cad


def _noted(name):
    real = getattr(cad, name)

    def asking(message, *args, **kwargs):
        answer = real(message, *args, **kwargs)
        print("answered", message, type(answer).__name__, file=sys.stderr)
        return answer

    setattr(cad, name, asking)


for _name in ("get_integer", "get_point"):
    _noted(_name)

_spec = importlib.util.spec_from_file_location("draw_random_sample", r"%s")
_module = importlib.util.module_from_spec(_spec)
sys.modules["draw_random_sample"] = _module
_spec.loader.exec_module(_module)
'''


def _typed_until(tool: ToolProcess, server: Any, text: str, marker: str) -> None:
    """Types the text on the command line until the tool says it took it (as the prompts of the other tests do)."""
    deadline = time.monotonic() + 30
    while time.monotonic() < deadline:
        server.send("type " + text)
        settled = time.monotonic() + 0.6
        while time.monotonic() < settled:
            if marker in tool.stderr:
                return
            time.sleep(0.02)
    pytest.fail(f"The tool never took {text!r}: stderr {tool.stderr}")


def test_enter_at_the_opposite_corner_ends_pyrandom_without_an_error_and_draws_nothing(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any, server: Any
) -> None:
    tool, _, token = start_tool(tool_folder("Wrapper", WRAPPER % (SAMPLE / "__init__.py")))
    tool.receive("ready")
    run = run_command(tool, "PYRANDOM", token)

    _typed_until(tool, server, "5", "answered Number of objects int")
    _typed_until(tool, server, "0,0", "answered Specify first corner GeoPoint2")
    _typed_until(tool, server, "", "answered Specify opposite corner NoneType")

    assert tool.receive("ended")["run"] == run
    assert not any("Error" in line for line in tool.stderr), tool.stderr
    assert len(list(drawing.GetObjects())) == 0
