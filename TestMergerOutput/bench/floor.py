#!/usr/bin/env python3
"""Lower-bound timings for merging one GeoPackage into another.

Usage: floor.py <base.gpkg> <source.gpkg> <workdir> <procs>
Prints seconds for: raw row copy (no image work) and full image work (decode, composite, JPEG encode) with <procs>.
"""
import io
import shutil
import sqlite3
import sys
import time
from multiprocessing import Pool

from PIL import Image

JPEG_QUALITY = 92  # ImageMagick's default when no quality is set


def tile_table(con):
    return con.execute("select table_name from gpkg_contents where data_type='tiles'").fetchone()[0]


def raw_copy(base, src, out):
    shutil.copy(base, out)
    start = time.perf_counter()
    con = sqlite3.connect(out)
    con.execute("attach ? as s", (src,))
    dst_t = tile_table(con)
    src_t = con.execute("select table_name from s.gpkg_contents where data_type='tiles'").fetchone()[0]
    con.execute(f'insert or replace into "{dst_t}"(zoom_level,tile_column,tile_row,tile_data) '
                f'select zoom_level,tile_column,tile_row,tile_data from s."{src_t}"')
    con.commit()
    con.close()
    return time.perf_counter() - start


def merge_one(job):
    key, src_bytes, base_bytes = job
    top = Image.open(io.BytesIO(src_bytes)).convert("RGBA")
    if base_bytes is not None:
        top = Image.alpha_composite(Image.open(io.BytesIO(base_bytes)).convert("RGBA"), top)
    buf = io.BytesIO()
    top.convert("RGB").save(buf, "JPEG", quality=JPEG_QUALITY)
    return key, buf.getvalue()


def image_merge(base, src, out, procs):
    shutil.copy(base, out)
    start = time.perf_counter()
    con = sqlite3.connect(out)
    dst_t = tile_table(con)
    s = sqlite3.connect(f"file:{src}?mode=ro", uri=True)
    rows = s.execute(f'select zoom_level,tile_column,tile_row,tile_data from "{tile_table(s)}"').fetchall()
    jobs = []
    for z, x, y, data in rows:
        hit = con.execute(f'select tile_data from "{dst_t}" where zoom_level=? and tile_column=? and tile_row=?',
                          (z, x, y)).fetchone()
        jobs.append(((z, x, y), data, hit[0] if hit else None))
    with Pool(procs) as pool:
        results = pool.map(merge_one, jobs, chunksize=64)
    con.executemany(f'insert or replace into "{dst_t}"(zoom_level,tile_column,tile_row,tile_data) values (?,?,?,?)',
                    [(*k, v) for k, v in results])
    con.commit()
    con.close()
    return time.perf_counter() - start


def main(base, src, workdir, procs):
    print(f"raw_copy seconds={raw_copy(base, src, f'{workdir}/floor_raw.gpkg'):.2f}")
    print(f"image_merge procs={procs} seconds={image_merge(base, src, f'{workdir}/floor_img.gpkg', int(procs)):.2f}")


if __name__ == "__main__":
    main(*sys.argv[1:])
