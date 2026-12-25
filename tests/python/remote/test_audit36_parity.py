"""Audit 36: Local vs Remote backend parity tests (rows #1-#15).

Each test runs the same operation on both backends (``new_file`` / ``open_file`` locally and ``App`` over the headless
``OpenCAD2D.Remote.TestServer`` remotely) and checks that they produce the same result or refusal.
"""

from __future__ import annotations

import json
import threading
from collections.abc import Callable, Iterator
from pathlib import Path
from typing import Any

import pytest

from GeometryHelper.Dxf import (
    DxfBlockReference,
    DxfBlockScaling,
    DxfBlockTableRecord,
    DxfColor,
    DxfColorMethod,
    DxfDatabase,
    DxfDBText,
    DxfDimStyleTableRecord,
    DxfLine,
    DxfMLeader,
    DxfTable,
    DxfUnits,
)
from GeometryHelper.Geometry import GeoPoint3
from OpenCAD2D import CadDocument, CadMLeaderStyleEditor, CadTableStyleEditor
from OpenCAD2D.Remote import CadRemoteException


@pytest.fixture
def cad_app(app: Any) -> Iterator[Any]:
    """The ``opencad2d.cad`` App over this test's remote server connection."""
    from opencad2d.cad import App

    with App(app) as made:
        yield made


def _answer_later(server: Any, text: str, delay: float = 0.4) -> tuple[threading.Timer, list[str]]:
    answers: list[str] = []
    timer = threading.Timer(delay, lambda: answers.append(server.send(text)))
    timer.start()
    return timer, answers


# ---- Row #1 (HIGH): Missing block check in commit --------------------------------------------------------------------


def test_row01_missing_block_refused_on_both_backends(cad_app: Any) -> None:
    from opencad2d.cad import new_file

    def run(d: Any) -> tuple[str, list[str]]:
        d.add_insert("MISSING", (0, 0))
        with pytest.raises((RuntimeError, CadRemoteException), match="MISSING") as exc:
            d.commit()
        return str(exc.value), [str(b.Name) for b in d.blocks]

    local_msg, local_blocks = run(new_file())
    remote_msg, remote_blocks = run(cad_app.new())

    assert "MISSING" in local_msg and "MISSING" in remote_msg
    assert local_blocks == []
    assert remote_blocks == []


# ---- Row #2 (HIGH): Edit respects queued layer unlock/move, refuses modified+offset, atomic in undo_group ------------


def test_row02_edit_respects_queued_ops_and_undo_group_on_both_backends(cad_app: Any) -> None:
    from opencad2d import undo_group
    from opencad2d.cad import new_file

    def make_scene(d: Any) -> Any:
        d.layers.add("Steel", color=1)
        d.commit()
        d.add_line((0, 0), (100, 0), layer="Steel")
        d.commit()
        d.layers["Steel"].is_locked = True
        d.commit()
        return d.entities(DxfLine)[0]

    # (a1) Unlocking Steel and moving line on Steel in the same call succeeds on both backends.
    def unlock_and_move(d: Any) -> tuple[float, float]:
        ln = make_scene(d)
        d.layers["Steel"].is_locked = False
        moved = d.move([ln], (10, 0))
        return float(moved[0].net.StartPoint.X), float(moved[0].net.EndPoint.X)

    assert unlock_and_move(new_file()) == pytest.approx(unlock_and_move(cad_app.new()), abs=1e-6)

    # (a2) Moving entity off a locked layer and moving it in the same call succeeds on both backends.
    def relayer_and_move(d: Any) -> tuple[float, float, str]:
        ln = make_scene(d)
        ln.layer = "0"
        moved = d.move([ln], (10, 0))
        return float(moved[0].net.StartPoint.X), float(moved[0].net.EndPoint.X), moved[0].layer

    local_relayer = relayer_and_move(new_file())
    remote_relayer = relayer_and_move(cad_app.new())
    assert local_relayer[:2] == pytest.approx(remote_relayer[:2], abs=1e-6)
    assert local_relayer[2] == remote_relayer[2] == "0"

    # (b) Modifying a curve and offsetting it in the same call is refused on both backends.
    def modify_and_offset(d: Any) -> str:
        d.add_line((0, 0), (100, 0))
        d.commit()
        ln = d.entities(DxfLine)[0]
        ln.net.EndPoint = GeoPoint3(0, 50, 0)
        d.modify(ln)
        with pytest.raises((RuntimeError, CadRemoteException), match="cannot be offset") as exc:
            d.offset(ln, 5.0, (10, 10))
        return str(exc.value)

    assert "cannot be offset" in modify_and_offset(new_file())
    assert "cannot be offset" in modify_and_offset(cad_app.new())

    # (c) Locking a layer and moving its entity fails atomically, including inside an undo_group on Local.
    local_d = new_file()
    local_d.layers.add("Steel", color=1)
    local_d.commit()
    local_d.add_line((0, 0), (100, 0), layer="Steel")
    local_d.commit()
    local_line = local_d.entities(DxfLine)[0]

    with undo_group(local_d.net, "G"):
        local_d.add_circle((50, 50), 5)
        local_d.commit()
        local_d.layers["Steel"].is_locked = True
        with pytest.raises(RuntimeError, match="locked"):
            local_d.move([local_line], (10, 0))
    assert not local_d.layers["Steel"].is_locked
    assert len(local_d.entities()) == 2

    remote_d = cad_app.new()
    remote_d.layers.add("Steel", color=1)
    remote_d.commit()
    remote_d.add_line((0, 0), (100, 0), layer="Steel")
    remote_d.commit()
    remote_line = remote_d.entities(DxfLine)[0]
    remote_d.layers["Steel"].is_locked = True
    with pytest.raises(CadRemoteException, match="locked"):
        remote_d.move([remote_line], (10, 0))
    assert not remote_d.layers["Steel"].is_locked


def test_row02_refused_offset_and_mirror_after_queued_unlock_leave_nothing_in_undo_group(cad_app: Any) -> None:
    """Round 2 (Must fix 1 & Should fix 2): a refused offset or mirror after a queued layer unlock applies nothing on
    either backend, including inside ``undo_group``, and uses the core's mirror threshold and wording."""
    from opencad2d import undo_group
    from opencad2d.cad import new_file

    def make_locked_line(d: Any) -> Any:
        d.layers.add("Steel", color=1)
        d.commit()
        d.add_line((0, 0), (100, 0), layer="Steel")
        d.commit()
        d.layers["Steel"].is_locked = True
        d.commit()
        return d.entities(DxfLine)[0]

    # Probe P1: queued add_circle + unlock Steel + refused offset (side point on line) inside undo_group.
    local_d = new_file()
    local_line = make_locked_line(local_d)
    with undo_group(local_d.net, "G"):
        local_d.add_circle((20, 20), 5)
        local_d.layers["Steel"].is_locked = False
        with pytest.raises(ValueError, match="side point lies on the curve"):
            local_d.offset(local_line, 5.0, (50, 0))
    local_after = (len(local_d.entities()), local_d.layers["Steel"].is_locked)

    remote_d = cad_app.new()
    remote_line = make_locked_line(remote_d)
    remote_d.add_circle((20, 20), 5)
    remote_d.layers["Steel"].is_locked = False
    with pytest.raises(CadRemoteException, match="side point lies on the curve"):
        remote_d.offset(remote_line, 5.0, (50, 0))
    remote_after = (len(remote_d.entities()), remote_d.layers["Steel"].is_locked)

    assert local_after == remote_after == (1, True)

    # Probe P2: mirror with points 1.5e-5 apart after a queued unlock uses the core's threshold and exact message.
    local_m = new_file()
    local_ml = make_locked_line(local_m)
    local_m.layers["Steel"].is_locked = False
    with pytest.raises(ValueError, match="The mirror line needs two points apart."):
        local_m.mirror([local_ml], (0, 0), (1.5e-5, 0))
    assert local_m.layers["Steel"].is_locked

    remote_m = cad_app.new()
    remote_ml = make_locked_line(remote_m)
    remote_m.layers["Steel"].is_locked = False
    with pytest.raises(CadRemoteException, match="The mirror line needs two points apart."):
        remote_m.mirror([remote_ml], (0, 0), (1.5e-5, 0))
    assert remote_m.layers["Steel"].is_locked


# ---- Row #3 (HIGH): Failed enqueue does not leak queued ops into next commit -----------------------------------------


def test_row03_enqueue_error_does_not_leak_pending_ops_on_both_backends(cad_app: Any) -> None:
    from opencad2d.cad import new_file

    def run(d: Any) -> tuple[int, list[str], str]:
        d.add_line((0, 0), (10, 0))
        d.layers.add("X", linetype=None)  # type: ignore[arg-type]
        with pytest.raises(Exception):
            d.commit()
        circle = d.add_circle((0, 0), 5)
        handles = d.commit()
        entities = d.entities()
        return len(handles), [e.dxf_type for e in entities], circle.handle

    local_len, local_types, local_handle = run(new_file())
    remote_len, remote_types, remote_handle = run(cad_app.new())

    assert local_len == remote_len == 1
    assert local_types == remote_types == ["CIRCLE"]
    assert local_handle != "~1"
    assert remote_handle != "~1"


# ---- Row #4 (HIGH): MLeaderStyle and TableStyle preserved when packing entities --------------------------------------


def test_row04_mleader_and_table_styles_preserved_on_both_backends(cad_app: Any, tmp_path: Path) -> None:
    from opencad2d.cad import open_file

    doc = CadDocument.From(DxfDatabase("AC1027"))
    CadMLeaderStyleEditor.AddStandard(doc)
    CadMLeaderStyleEditor.Add(doc, "CALLOUT", "Standard")
    CadTableStyleEditor.AddStandard(doc)
    db = doc.Database

    leader = DxfMLeader()
    db.ModelSpace.AppendEntity(leader)
    leader.MLeaderStyle = "CALLOUT"

    table = DxfTable(GeoPoint3(0, 0, 0), 2, 2, 10.0, 30.0)
    db.ModelSpace.AppendEntity(table)
    table.TableStyle = CadTableStyleEditor.Find(db, "Standard")

    path = tmp_path / "styles.dxf"
    doc.SaveAs(str(path))

    def read_styles(d: Any) -> tuple[str | None, str | None]:
        leaders = d.entities(DxfMLeader)
        tables = d.entities(DxfTable)
        return (
            None if leaders[0].net.MLeaderStyle is None else str(leaders[0].net.MLeaderStyle),
            None if tables[0].net.TableStyleName is None else str(tables[0].net.TableStyleName),
        )

    local_styles = read_styles(open_file(str(path)))
    remote_styles = read_styles(cad_app.open(str(path)))

    assert local_styles == ("CALLOUT", "Standard")
    assert remote_styles == ("CALLOUT", "Standard")


# ---- Row #5 (HIGH): Remote render / as_drawn / plot_pdf resolve relative DrawingFolder -------------------------------


def test_row05_remote_render_as_drawn_and_plot_resolve_relative_xref(cad_app: Any, tmp_path: Path) -> None:
    import numpy as np
    from opencad2d.cad import open_file

    xref_path = tmp_path / "ref.dxf"
    xref_db = DxfDatabase("AC1027")
    xref_db.ModelSpace.AppendEntity(DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(100, 0, 0)))
    xref_db.ModelSpace.AppendEntity(DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(0, 100, 0)))
    CadDocument.From(xref_db).SaveAs(str(xref_path))

    host_path = tmp_path / "host.dxf"
    host_db = DxfDatabase("AC1027")
    ref_blk = host_db.AttachXref("ref.dxf", "ref")
    host_db.ModelSpace.AppendEntity(DxfBlockReference(GeoPoint3(0, 0, 0), ref_blk))
    host_db.Save(str(host_path))

    local_d = open_file(str(host_path))
    remote_d = cad_app.open(str(host_path))

    local_img = local_d.render_image(box=(-10, -10, 110, 110), width=120)
    remote_img = remote_d.render_image(box=(-10, -10, 110, 110), width=120)

    assert int(np.count_nonzero(local_img)) > 0
    assert np.array_equal(local_img, remote_img)

    diff = remote_d.compare(local_d)
    assert diff.is_same

    local_pdf = tmp_path / "local.pdf"
    remote_pdf = tmp_path / "remote.pdf"
    local_info = local_d.layouts["Layout1"].plot_pdf(str(local_pdf))
    remote_info = remote_d.layouts["Layout1"].plot_pdf(str(remote_pdf))
    assert local_info.sheet == remote_info.sheet
    assert local_pdf.stat().st_size > 0 and remote_pdf.stat().st_size > 0


# ---- Row #6 (HIGH): Layer validation, linetype trim/case, R2000 true_color, undo_group atomicity ---------------------


def test_row06_layer_validation_and_normalization_on_both_backends(cad_app: Any, tmp_path: Path) -> None:
    from opencad2d import undo_group
    from opencad2d.cad import new_file, open_file

    # (a) ByLayer / ByBlock refused on both backends.
    for bad_lt in ("ByLayer", "ByBlock"):
        for d in (new_file(), cad_app.new()):
            d.layers.add("Steel", linetype=bad_lt)
            with pytest.raises((RuntimeError, CadRemoteException), match="ByLayer or ByBlock"):
                d.commit()

    # (b) Leading/trailing spaces and lowercase linetype name normalized to canonical LinetypeTable casing.
    def add_trimmed(d: Any) -> str:
        d.layers.add("Trimmed", linetype=" continuous ")
        d.commit()
        return str(d.layers["Trimmed"].linetype)

    assert add_trimmed(new_file()) == add_trimmed(cad_app.new()) == "Continuous"

    # (c) TrueColor refused on R2000 (AC1015) drawing on both backends.
    from GeometryHelper.Dxf import DxfLayerTableRecord

    r2000_src = DxfDatabase("AC1027")
    rgb_lay = DxfLayerTableRecord()
    rgb_lay.Name = "RgbLayer"
    rgb_lay.Color = DxfColor.FromRgb(255, 0, 0)
    r2000_src.LayerTable.Add(rgb_lay)
    r2000_text = r2000_src.ToText().replace("AC1027", "AC1015", 1)
    r2000_path = tmp_path / "r2000.dxf"
    r2000_path.write_text(r2000_text, encoding="utf-8")
    for d in (open_file(str(r2000_path)), cad_app.open(str(r2000_path))):
        d.layers["RgbLayer"].is_locked = True
        with pytest.raises((RuntimeError, CadRemoteException), match="true colour"):
            d.commit()

    # (d) Modifying an Xref layer records VISRETAIN override XData on both backends.
    xref_src = tmp_path / "xref_lay.dxf"
    xref_db = DxfDatabase("AC1027")
    lay = DxfLayerTableRecord()
    lay.Name = "WALL"
    lay.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3)
    xref_db.LayerTable.Add(lay)
    xref_db.ModelSpace.AppendEntity(DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(10, 0, 0)))
    xref_db.Save(str(xref_src))

    hdb = DxfDatabase("AC1027")
    ref = hdb.AttachXref("xref_lay.dxf", "ref")
    hdb.ModelSpace.AppendEntity(DxfBlockReference(GeoPoint3(0, 0, 0), ref))
    raw_host = hdb.ToText()
    layer_tab = raw_host.index("  0\nTABLE\n  2\nLAYER\n")
    layer_end = raw_host.index("  0\nENDTAB\n", layer_tab)
    dep_layer = (
        "  0\nLAYER\n  5\nFFF1\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n"
        "  2\nref|WALL\n 70\n48\n 62\n3\n  6\nContinuous\n370\n-3\n"
    )
    host_text = raw_host[:layer_end] + dep_layer + raw_host[layer_end:]

    host_lay_local = tmp_path / "host_lay_local.dxf"
    host_lay_remote = tmp_path / "host_lay_remote.dxf"
    host_lay_local.write_text(host_text, encoding="utf-8")
    host_lay_remote.write_text(host_text, encoding="utf-8")

    local_xdoc = open_file(str(host_lay_local))
    local_xdoc.layers["ref|WALL"].color = 1
    local_xdoc.commit()
    local_xdoc.save()
    saved_local = CadDocument.Open(str(host_lay_local))
    local_xdata = saved_local.Database.LayerTable["ref|WALL"].GetXDataForApplication("AcXRefLayerPropertyOverride")
    local_bits = [f"{v.TypeCode}:{v.Value}" for v in local_xdata] if local_xdata is not None else []

    remote_xdoc = cad_app.open(str(host_lay_remote))
    remote_xdoc.layers["ref|WALL"].color = 1
    remote_xdoc.commit()
    remote_xdoc.save()
    saved_remote = CadDocument.Open(str(host_lay_remote))
    remote_xdata = saved_remote.Database.LayerTable["ref|WALL"].GetXDataForApplication("AcXRefLayerPropertyOverride")
    remote_bits = [f"{v.TypeCode}:{v.Value}" for v in remote_xdata] if remote_xdata is not None else []

    assert local_bits == remote_bits
    assert any(entry.startswith("1071:") and int(entry.split(":")[1]) != 0 for entry in local_bits)

    # (e) Layer error inside undo_group does not roll back earlier commits in the group.
    local_d = new_file()
    with undo_group(local_d.net, "G"):
        local_d.add_line((0, 0), (10, 0))
        local_d.commit()
        local_d.layers["0"].is_frozen = True
        with pytest.raises(RuntimeError, match="CURRENT"):
            local_d.commit()
    assert len(local_d.entities()) == 1


# ---- Row #7 (MEDIUM): Empty layout="" refused on both backends -------------------------------------------------------


def test_row07_empty_layout_refused_on_both_backends(cad_app: Any) -> None:
    from opencad2d.cad import new_file

    for d in (new_file(), cad_app.new()):
        with pytest.raises(ValueError):
            d.entities(layout="")
        with pytest.raises(ValueError):
            d.add(DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(10, 0, 0)), layout="")
        with pytest.raises(ValueError):
            d.current_layout = ""
        with pytest.raises(ValueError):
            d.bounds(layout="")
        with pytest.raises(ValueError):
            d.overlaps(layout="")
        with pytest.raises(ValueError):
            d.free_space((0, 0, 10, 10), layout="")
        with pytest.raises(ValueError):
            d.fits((0, 0, 1, 1, 0), layout="")
        with pytest.raises(ValueError):
            d.to_json(layout="")
        with pytest.raises(ValueError):
            d.to_graph(layout="")


# ---- Row #8 (MEDIUM): Exception types match between Local and Remote -------------------------------------------------


def test_row08_exception_types_match_on_both_backends(cad_app: Any, tmp_path: Path) -> None:
    from opencad2d.cad import new_file

    for d in (new_file(), cad_app.new()):
        # (a) Missing style in measure_text / measure_mtext -> ValueError (never raw .NET ArgumentException).
        with pytest.raises(ValueError):
            d.measure_text("A", (0, 0), 5.0, style="NOPE")
        with pytest.raises(ValueError):
            d.measure_mtext("A", (0, 0), 5.0, style="NOPE")

        # (b) NaN/Inf in select_window / select_crossing / set_variable -> ValueError.
        with pytest.raises(ValueError):
            d.select_window((float("nan"), 0), (10, 10))
        with pytest.raises(ValueError):
            d.select_crossing((0, 0), (float("inf"), 10))
        with pytest.raises(ValueError):
            d.set_variable("TEXTSIZE", float("nan"))

        # (c) Documented ValueError / RuntimeError calls.
        with pytest.raises(ValueError):
            d.measure_dimension("linear", [(0, 0), (10, 0), (5, 5)], dim_style="NOPE")
        with pytest.raises(ValueError):
            d.measure_leader((0, 0), (10, 10), "A", style="NOPE")
        with pytest.raises(ValueError):
            d.check({"schema": "bad"})
        with pytest.raises(ValueError):
            d.entities(layout="NOPE")
        with pytest.raises(ValueError):
            d.bounds(layout="NOPE")
        with pytest.raises(ValueError):
            d.overlaps(layout="NOPE")
        with pytest.raises(ValueError):
            d.free_space((0, 0, 10, 10), layout="NOPE")
        with pytest.raises(ValueError):
            d.fits((0, 0, 1, 1, 0), layout="NOPE")
        with pytest.raises(ValueError):
            d.to_json(layout="NOPE")
        with pytest.raises(ValueError):
            d.to_graph(layout="NOPE")
        with pytest.raises(ValueError):
            d.select(["FFFF"])
        with pytest.raises(ValueError):
            d.current_layout = "NOPE"
        with pytest.raises(RuntimeError):
            d.current_layer = "NOPE"
        with pytest.raises(RuntimeError):
            d.current_dim_style = "NOPE"

        # (d) save() on unsaved drawing -> RuntimeError; save_as(..., version="BAD") -> ValueError.
        with pytest.raises(RuntimeError):
            d.save()
        with pytest.raises(ValueError):
            d.save_as(str(tmp_path / "bad.dxf"), version="BAD")


# ---- Row #9 (MEDIUM): Drawing.entity(handle) rejects entities inside block definitions -------------------------------


def test_row09_entity_inside_block_raises_key_error_on_both_backends(cad_app: Any, tmp_path: Path) -> None:
    from opencad2d.cad import open_file

    db = DxfDatabase("AC1027")
    blk = DxfBlockTableRecord()
    blk.Name = "BOLT"
    db.BlockTable.Add(blk)
    member = DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(10, 0, 0))
    blk.AppendEntity(member)
    path = tmp_path / "bolt.dxf"
    doc = CadDocument.From(db)
    doc.SaveAs(str(path))
    reloaded = CadDocument.Open(str(path))
    member_handle = str(next(iter(reloaded.Database.BlockTable["BOLT"])).Handle)

    for d in (open_file(str(path)), cad_app.open(str(path))):
        with pytest.raises(KeyError):
            d.entity(member_handle)


# ---- Row #10 (MEDIUM): Export > 64 MiB succeeds on both backends -----------------------------------------------------


def test_row10_export_over_64mib_succeeds_on_both_backends(cad_app: Any, tmp_path: Path) -> None:
    from GeometryHelper.Dxf import DxfLayerTableRecord
    from opencad2d.cad import open_file

    # 1 400 TEXT entities x 50 000 ASCII chars on a frozen layer > 67 MiB UTF-8 JSON (exceeds the 64 MiB pipe cap)
    # while skipping glyph layout in DisplayBuilder so the test fits comfortably under a 4 GB heap.
    db = DxfDatabase("AC1027")
    frozen = DxfLayerTableRecord()
    frozen.Name = "Hidden"
    frozen.IsFrozen = True
    db.LayerTable.Add(frozen)
    payload = "A" * 50_000
    for i in range(1400):
        txt = DxfDBText()
        txt.Layer = "Hidden"
        txt.TextString = payload
        txt.Position = GeoPoint3(0.0, float(i) * 10.0, 0.0)
        txt.Height = 2.5
        db.ModelSpace.AppendEntity(txt)
    path = tmp_path / "large65m.dxf"
    CadDocument.From(db).SaveAs(str(path))

    local_json = open_file(str(path)).to_json()
    remote_json = cad_app.open(str(path)).to_json()

    assert len(local_json.encode("utf-8")) > 64 * 1024 * 1024
    assert len(remote_json) == len(local_json)
    assert json.loads(remote_json)["entities"][0]["handle"] == json.loads(local_json)["entities"][0]["handle"]


# ---- Row #11 (MEDIUM): Remote name and path update immediately after SAVEAS command ----------------------------------


def test_row11_name_and_path_refresh_after_saveas_on_both_backends(cad_app: Any, tmp_path: Path) -> None:
    from opencad2d.cad import new_file

    local_target = tmp_path / "local_renamed.dxf"
    local_d = new_file()
    local_d.net.SaveAs(str(local_target))
    local_result = (local_d.name, Path(local_d.path).resolve())

    remote_target = tmp_path / "remote_renamed.dxf"
    remote_d = cad_app.new()
    result = cad_app.run_command(remote_d, f"_.SAVEAS\n\n\n{remote_target}\n")
    assert result.Completed
    remote_result = (remote_d.name, Path(remote_d.path).resolve() if remote_d.path else None)

    assert local_result == ("local_renamed.dxf", local_target.resolve())
    assert remote_result == ("remote_renamed.dxf", remote_target.resolve())


# ---- Row #12 (MEDIUM): pick_* Esc raises Cancelled and Enter returns None/[] on Remote -------------------------------


def test_row12_remote_picks_distinguish_enter_and_escape(server: Any, cad_app: Any) -> None:
    from opencad2d.cad import Cancelled

    d = cad_app.new()
    d.add_line((0, 0), (100, 0))
    d.commit()

    # Enter returns None / [].
    t1, a1 = _answer_later(server, "type")
    assert d.pick_point("Point") is None
    t1.join()
    assert a1 == ["DONE"]

    t2, a2 = _answer_later(server, "type")
    assert d.pick_object("Obj") is None
    t2.join()
    assert a2 == ["DONE"]

    t3, a3 = _answer_later(server, "type")
    assert d.pick_objects("Objs") == []
    t3.join()
    assert a3 == ["DONE"]

    # Esc raises Cancelled on all three pick calls, matching _ToolBackend.
    for call in (
        lambda: d.pick_point("Point"),
        lambda: d.pick_object("Obj"),
        lambda: d.pick_objects("Objs"),
    ):
        t, a = _answer_later(server, "escape")
        with pytest.raises(Cancelled):
            call()
        t.join()
        assert a == ["DONE"]


# ---- Row #13 (MEDIUM): Second close() is refused on both backends ----------------------------------------------------


def test_row13_second_close_refused_on_both_backends(cad_app: Any) -> None:
    from opencad2d.cad import new_file

    local_d = new_file()
    local_d.close()
    with pytest.raises(RuntimeError, match="closed"):
        local_d.close()

    remote_d = cad_app.new()
    remote_d.close()
    with pytest.raises(CadRemoteException, match="no longer open"):
        remote_d.close()


# ---- Row #14 (LOW): Unicode case-insensitive sort order matches on both backends -------------------------------------


def test_row14_unicode_case_insensitive_sort_matches_on_both_backends(cad_app: Any) -> None:
    from opencad2d.cad import new_file

    def run(d: Any) -> tuple[list[str], list[str], list[str]]:
        d.text_styles.add("ß")
        d.text_styles.add("T")
        d.dimension_styles.add("ß")
        d.dimension_styles.add("T")
        d.blocks.add("ß", [DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(1, 0, 0))])
        d.blocks.add("T", [DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(1, 0, 0))])
        d.commit()
        return (
            [str(s.Name) for s in d.text_styles],
            [str(s.Name) for s in d.dimension_styles],
            [str(b.Name) for b in d.blocks],
        )

    local_order = run(new_file())
    remote_order = run(cad_app.new())
    assert local_order == remote_order
    # Verify OrdinalIgnoreCase puts "T" before "ß".
    assert local_order[2] == ["T", "ß"]


# ---- Row #15 (LOW): Xref block record metadata and dependent Dimblk match on both backends ---------------------------


def test_row15_xref_block_metadata_and_dependent_dimblk_match_on_both_backends(cad_app: Any, tmp_path: Path) -> None:
    from opencad2d.cad import open_file

    db = DxfDatabase("AC1027")
    xref_blk = db.AttachXref("grid.dxf", "grid")
    xref_blk.Comments = "Structural grid"
    xref_blk.Units = DxfUnits.Meters
    xref_blk.Explodable = False
    xref_blk.BlockScaling = DxfBlockScaling.Uniform

    arrow = DxfBlockTableRecord()
    arrow.Name = "GRIDARROW"
    db.BlockTable.Add(arrow)
    arrow.AppendEntity(DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(2, 1, 0)))

    dimstyle = DxfDimStyleTableRecord()
    dimstyle.Name = "XDIM"
    dimstyle.Dimblk = arrow
    db.DimStyleTable.Add(dimstyle)

    text = db.ToText().replace("GRIDARROW", "grid|ARROW")
    path = tmp_path / "xref_meta.dxf"
    CadDocument.From(DxfDatabase.Parse(text)).SaveAs(str(path))

    def read_meta(d: Any) -> tuple[str, int, bool, int, str | None]:
        blk = d.blocks["grid"]
        ds = d.dimension_styles["XDIM"]
        return (
            str(blk.Comments),
            int(blk.Units),
            bool(blk.Explodable),
            int(blk.BlockScaling),
            None if ds.Dimblk is None else str(ds.Dimblk.Name),
        )

    local_meta = read_meta(open_file(str(path)))
    remote_meta = read_meta(cad_app.open(str(path)))

    assert local_meta == remote_meta
    assert local_meta[0] == "Structural grid"
    # AutoCAD 2021 discards a DXF with a block record of a | in its name, so a save writes an underscore.
    assert local_meta[4] == "grid_ARROW"
