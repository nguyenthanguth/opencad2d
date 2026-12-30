"""The commands whose dialog is shown to the user at the screen alone, typed by a Python program: each ends, or is told as
waiting, with words on the command line and no dialog to wait for."""

import time
from typing import Any

import pytest

COMMANDS = (
    "PURGE",
    "LAYER",
    "LINETYPE",
    "COLOR",
    "STYLE",
    "DIMSTYLE",
    "UNITS",
    "BLOCK",
    "INSERT",
    "WBLOCK",
    "RENAME",
    "VPORTS",
    "VIEW",
    "TABLE",
    "PLOT",
    "XATTACH",
    "SCALELISTEDIT",
    "PEDIT",
    "SPLINEDIT",
    "MLEDIT",
)


@pytest.mark.parametrize("name", COMMANDS)
def test_a_command_typed_by_a_program_ends_or_is_told_as_waiting(drawing: Any, name: str) -> None:
    from System import TimeSpan

    start = time.perf_counter()
    result = drawing.SendCommand(name + "\n", TimeSpan.FromMilliseconds(1000))
    waited = time.perf_counter() - start

    output = list(result.Output)
    print(f"{name} {waited * 1000:.0f} ms completed={result.Completed}: {output}")
    assert output[0] == f"Command: {name}"
    assert not any("Unknown command" in line for line in output)
    if not result.Completed:
        # Waiting is told by what the command asks.
        assert len(output) > 1
    # It did not hang: a limit of speed would need the marker of the timing tests.
    assert waited < 10.0
