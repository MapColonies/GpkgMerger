# End-to-end merge benchmark

Contents: [TLDR](#tldr)
· [Requirements](#requirements) · [Run it](#run-it) · [Reading the numbers](#reading-the-numbers)

## TLDR

Times a real `MergerCli` gpkg-into-gpkg merge and compares it with two lower bounds for the same merge, so you know
how much speed-up is possible before you start optimizing.

## Requirements

- `podman --version` or `docker --version`. The merge runs in a pinned .NET SDK image with no network. The first run
  pulls that image, so it needs network once. Each merge container is capped at 6 GB of memory.
- `dotnet --list-sdks` showing the SDK the projects target, to publish the CLI, or publish inside the image (step 1).
- `python3 -c 'import PIL'` (Pillow, listed in `../requirements.txt`).
- `bc --version`.
- Two GeoPackages to merge, a base and a source, and a bbox covering both in EPSG:4326 degrees. Neither script
  modifies the base file: each run works on a fresh copy.

## Run it

Run every command from the repository root.

1. Publish the CLI into `out/`:

   ```sh
   dotnet publish MergerCli/MergerCli.csproj -c Release -o out
   ```

   Without a local SDK, run the same command in the image `run_merger.sh` uses (`SDK_IMAGE` at its top):

   ```sh
   podman run --rm -v "$PWD":/src:Z -w /src <SDK_IMAGE> dotnet publish MergerCli/MergerCli.csproj -c Release -o out
   ```

2. Time the merge, 3 runs. The arguments are the CLI folder, base, bbox, source, output folder, thread count and
   run count:

   ```sh
   TestMergerOutput/bench/run_merger.sh out base.gpkg <minX,minY,maxX,maxY> source.gpkg bench-out 8 3
   ```

   The last result stays in `bench-out/target.gpkg`. The CLI's batch size is fixed at 1000.
3. Time the lower bounds with the same number of processes as threads in step 2. Each call is one run, so run it 3
   times:

   ```sh
   python3 -I TestMergerOutput/bench/floor.py base.gpkg source.gpkg bench-out 8
   ```

   It writes `bench-out/floor_raw.gpkg` and `bench-out/floor_img.gpkg`, next to the merge result.
4. Tests for the floor script: `cd TestMergerOutput/bench && python3 -m unittest test_floor`.

## Reading the numbers

`floor.py` prints two timings:

- `raw_copy`: copies the source rows into the base with SQLite and does no image work. Nothing can beat this.
- `image_merge`: does the image work the merger's output needs (decode, alpha-composite overlapping tiles, encode
  JPEG) with Pillow across the given number of processes. This is a realistic target for the same output.

The speed-up still available without changing the output is the `MergerCli` time minus about 1–2 s of container and
.NET startup, divided by the `image_merge` time. Compare the same thread and process count, and report the fastest
and slowest of the 3 runs, not one number: disk caching alone can move a run by a few seconds.
