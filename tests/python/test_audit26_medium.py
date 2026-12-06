"""Audit 26 MEDIUM rows (headless / local): #40, #41, #42, #43."""

from __future__ import annotations

from pathlib import Path

import pytest


def test_row40_local_cannot_freeze_current_layer() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.layers["0"].is_frozen = True
    with pytest.raises(RuntimeError, match="CURRENT layer"):
        d.commit()
    assert not d.layers["0"].is_frozen


def test_row41_dimstyle_supports_arrow_char_color_and_validates_variable_overrides() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.dimension_styles.add(
        "ARCH",
        Dimblk="Architectural tick",
        Dimdsep=",",
        Dimclrd=1,
    )
    d.commit()
    arch = d.dimension_styles["ARCH"]
    assert arch.Dimblk is not None
    assert str(arch.Dimblk.Name) == "_ArchTick"
    assert str(arch.Dimdsep) == ","
    assert int(arch.Dimclrd.ColorIndex) == 1

    # Passing negative/non-positive Dimscale/Dimtxt/Dimasz via **variables must be rejected.
    with pytest.raises(ValueError):
        d.dimension_styles.add("BAD_SCALE", Dimscale=-1.0)
    with pytest.raises(ValueError):
        d.dimension_styles.add("BAD_TXT", Dimtxt=0.0)
    with pytest.raises(ValueError):
        d.dimension_styles.add("BAD_ASZ", Dimasz=-2.0)


def test_row41_dimstyle_unknown_arrowhead_block_raises_value_error() -> None:
    from GeometryHelper.Dxf import DxfLine
    from GeometryHelper.Geometry import GeoPoint3
    from opencad2d.cad import new_file

    d = new_file()
    for var in ("Dimblk", "Dimblk1", "Dimblk2", "Dimldrblk"):
        d.dimension_styles.add("BAD_" + var, **{var: "NOSUCHBLOCK"})
        with pytest.raises(ValueError, match="NOSUCHBLOCK"):
            d.commit()

    # Layout blocks are not valid arrowhead blocks.
    d.dimension_styles.add("BAD_LAYOUT", Dimblk="*Model_Space")
    with pytest.raises(ValueError, match="Model_Space"):
        d.commit()

    # Valid built-ins ("Closed filled", None), existing user blocks, and same-commit user blocks all succeed.
    d.blocks.add("EXISTING_ARROW", [DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(-1, 0.5, 0))])
    d.commit()
    d.dimension_styles.add("CLOSED_DEFAULT", Dimblk="Closed filled", Dimblk1=None)
    d.dimension_styles.add("USER_EXIST", Dimblk="EXISTING_ARROW")
    d.dimension_styles.add("USER_SAME", Dimblk1="SAME_COMMIT_ARROW", Dimldrblk="Dot")
    d.blocks.add("SAME_COMMIT_ARROW", [DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(-1, -0.5, 0))])
    d.commit()

    assert d.dimension_styles["CLOSED_DEFAULT"].Dimblk is None
    assert d.dimension_styles["CLOSED_DEFAULT"].Dimblk1 is None
    assert str(d.dimension_styles["USER_EXIST"].Dimblk.Name) == "EXISTING_ARROW"
    assert str(d.dimension_styles["USER_SAME"].Dimblk1.Name) == "SAME_COMMIT_ARROW"
    assert str(d.dimension_styles["USER_SAME"].Dimldrblk.Name) == "_Dot"


def test_row42_staged_records_apply_in_dependency_order() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.dimension_styles.add("PLAN", text_style="NOTE")
    d.text_styles.add("NOTE", font="txt")
    d.commit()
    assert "NOTE" in d.text_styles
    assert "PLAN" in d.dimension_styles
    assert str(d.dimension_styles["PLAN"].Dimtxsty.Name).upper() == "NOTE"


def test_row43_check_reads_standard_json_with_utf8_bom(tmp_path: Path) -> None:
    from opencad2d.cad import new_file

    std = tmp_path / "company_bom.json"
    std.write_bytes(b'\xef\xbb\xbf{"schema":"opencad2d.standard","version":1,"textHeights":{"paper":[2.5]}}')
    d = new_file()
    d.add_text("A", (0, 0), 2.5)
    d.commit()
    result = d.check(std)
    assert result.total == pytest.approx(1.0)
