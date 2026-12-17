import io
import sqlite3
import tempfile
import unittest

from PIL import Image

import floor


def png(color):
    buf = io.BytesIO()
    Image.new("RGBA", (4, 4), color).save(buf, "PNG")
    return buf.getvalue()


def make_gpkg(path, tiles):
    con = sqlite3.connect(path)
    con.execute("create table gpkg_contents (table_name text, data_type text)")
    con.execute("insert into gpkg_contents values ('t', 'tiles')")
    con.execute("create table t (zoom_level int, tile_column int, tile_row int, tile_data blob, "
                "unique (zoom_level, tile_column, tile_row))")
    con.executemany("insert into t values (?,?,?,?)", [(*k, v) for k, v in tiles.items()])
    con.commit()
    con.close()


def read_tiles(path):
    con = sqlite3.connect(path)
    return {(z, x, y): d for z, x, y, d in con.execute("select zoom_level, tile_column, tile_row, tile_data from t")}


class FloorTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()
        self.base, self.src = f"{self.dir}/base.gpkg", f"{self.dir}/src.gpkg"
        make_gpkg(self.base, {(1, 0, 0): png((255, 0, 0, 255)), (1, 1, 0): png((0, 0, 255, 255))})
        make_gpkg(self.src, {(1, 1, 0): png((0, 255, 0, 0)), (1, 2, 0): png((0, 255, 0, 255))})

    def test_raw_copy_writes_union_with_source_bytes(self):
        floor.raw_copy(self.base, self.src, f"{self.dir}/raw.gpkg")
        tiles = read_tiles(f"{self.dir}/raw.gpkg")
        self.assertEqual(set(tiles), {(1, 0, 0), (1, 1, 0), (1, 2, 0)})
        self.assertEqual(tiles[(1, 1, 0)], png((0, 255, 0, 0)))

    def test_image_merge_composites_overlaps_and_encodes_jpeg(self):
        floor.image_merge(self.base, self.src, f"{self.dir}/img.gpkg", 1)
        tiles = read_tiles(f"{self.dir}/img.gpkg")
        self.assertEqual(set(tiles), {(1, 0, 0), (1, 1, 0), (1, 2, 0)})
        self.assertEqual(tiles[(1, 0, 0)], png((255, 0, 0, 255)), "base-only tile left untouched")
        overlap = Image.open(io.BytesIO(tiles[(1, 1, 0)]))
        self.assertEqual(overlap.format, "JPEG")
        r, g, b = overlap.getpixel((0, 0))
        self.assertTrue(b > 200 and g < 50, "transparent source keeps the base pixel")
        self.assertEqual(Image.open(io.BytesIO(tiles[(1, 2, 0)])).format, "JPEG")


if __name__ == "__main__":
    unittest.main()
