"""Round 3 sweep test: Python ``blocks.add`` inherits the drawing's ``INSUNITS`` (matching ``BLOCK``)."""

from GeometryHelper.Dxf import DxfLine, DxfUnits
from GeometryHelper.Geometry import GeoPoint3

from opencad2d.cad import new_file


def test_blocks_add_inherits_drawing_insunits() -> None:
    drawing = new_file()
    drawing.set_variable("INSUNITS", 4)
    drawing.blocks.add("PY_MM", [DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(10, 0, 0))])
    drawing.commit()
    assert drawing.blocks["PY_MM"].Units == DxfUnits.Millimeters

    drawing.set_variable("INSUNITS", 0)
    drawing.blocks.add("PY_UL", [DxfLine(GeoPoint3(0, 0, 0), GeoPoint3(10, 0, 0))])
    drawing.commit()
    assert drawing.blocks["PY_UL"].Units == DxfUnits.Undefined
