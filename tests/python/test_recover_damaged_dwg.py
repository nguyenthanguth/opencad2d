"""A damaged DWG is opened with no app only where ``recover`` asks, as a drawing with no file, and is never written
over. The drawing is made in code: an AutoCAD 2000 file of twenty lines with its object map zeroed."""

import struct
from collections.abc import Callable
from pathlib import Path
from typing import Any

import pytest

import opencad2d  # noqa: F401  (boots .NET and loads the assemblies)
from GeometryHelper.Dwg import DwgWriter
from opencad2d.cad import open_file

LinesDatabase = Callable[[int], Any]


def _damaged(lines_database: LinesDatabase, path: Path) -> bytes:
    DwgWriter.Write(lines_database(20), str(path), version="AC1015")
    data = bytearray(path.read_bytes())
    # The section locators of AutoCAD 2000: their count at 0x15, then a number, a place and a size; 2 is the map.
    for index in range(struct.unpack_from("<i", data, 0x15)[0]):
        record = 0x19 + index * 9
        if data[record] == 2:
            at, size = struct.unpack_from("<ii", data, record + 1)
            data[at : at + size] = bytes(size)
    path.write_bytes(bytes(data))
    return bytes(data)


def test_a_damaged_dwg_is_opened_only_with_recover_and_is_never_written_over(
    lines_database: LinesDatabase, tmp_path: Path
) -> None:
    path = tmp_path / "plan.dwg"
    before = _damaged(lines_database, path)

    with pytest.raises(Exception, match="."):
        open_file(str(path))

    drawing = open_file(str(path), recover=True)
    assert drawing.name == "plan.dwg (recovered)"
    assert drawing.path is None
    assert len(drawing.entities()) == 20

    for other in (path, tmp_path / "PLAN.DWG", tmp_path / "." / "plan.dwg"):
        with pytest.raises(ValueError, match="it is not written over"):
            drawing.save_as(str(other))

    drawing.save_as(str(tmp_path / "saved.dwg"))
    assert len(open_file(str(tmp_path / "saved.dwg")).entities()) == 20
    assert path.read_bytes() == before


def test_a_file_of_which_nothing_can_be_recovered_is_refused(tmp_path: Path) -> None:
    path = tmp_path / "words.dwg"
    path.write_bytes(b"hello\r\nworld\r\n")

    with pytest.raises(ValueError, match="Nothing could be recovered"):
        open_file(str(path), recover=True)

    assert path.read_bytes() == b"hello\r\nworld\r\n"
