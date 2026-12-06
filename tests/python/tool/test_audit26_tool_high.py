"""Audit 26 HIGH rows (tool): #12."""

from __future__ import annotations

import json
from collections.abc import Callable
from pathlib import Path
from typing import Any

from tool_process import ToolProcess

Started = Callable[..., tuple[ToolProcess, str, str]]
Make = Callable[[str, str], Path]
Run = Callable[[ToolProcess, str, str], int]


def test_row12_tool_modify_edit_and_pre_commit_net_copy_never_silently_drops(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any, tmp_path: Path
) -> None:
    out = tmp_path / "row12_tool.json"
    source = f'''
import json
from GeometryHelper.Geometry import GeoPoint3
from opencad2d.cad import active_drawing, command

@command("ROW12TOOL")
def row12_tool():
    d = active_drawing()
    ln = d.add_line((0, 0), (100, 0))
    d.commit()
    ln.color = 1
    d.commit()
    color_after = d.entity(ln.handle).color

    ln.net.EndPoint = GeoPoint3(200, 0, 0)
    d.modify(ln)
    d.commit()
    end_x_after_modify = float(d.entity(ln.handle).net.EndPoint.X)

    d.move([ln], (10, 20))
    start_x_after_move = float(ln.net.StartPoint.X)

    ln2 = d.add_line((0, 0), (100, 0))
    held = ln2.net
    d.commit()
    held.EndPoint = GeoPoint3(200, 0, 0)
    stale_error = None
    try:
        d.modify(ln2)
    except RuntimeError as error:
        stale_error = str(error)

    open({str(out)!r}, "w", encoding="utf-8").write(json.dumps({{
        "color_after": color_after,
        "end_x_after_modify": end_x_after_modify,
        "start_x_after_move": start_x_after_move,
        "stale_error": stale_error,
    }}))
'''
    tool, _, token = start_tool(tool_folder("Row12Tool", source))
    tool.receive("ready")
    run_command(tool, "ROW12TOOL", token)
    tool.receive("ended")

    data = json.loads(out.read_text(encoding="utf-8"))
    assert data["color_after"] == 1
    assert data["end_x_after_modify"] == 200.0
    assert data["start_x_after_move"] == 10.0
    assert data["stale_error"] is not None and "before commit" in data["stale_error"]
