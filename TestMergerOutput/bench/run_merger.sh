#!/usr/bin/env bash
# Usage: run_merger.sh <cli_dir> <base.gpkg> <bbox> <source.gpkg> <out_dir> <threads> <runs>
#   Times MergerCli (published to <cli_dir>) merging <source.gpkg> into a fresh copy of <base.gpkg>, <runs> times.
#   Prints one "threads=N run=I seconds=S" line per run and leaves the last result in <out_dir>/target.gpkg.
# Needs podman or docker. Exit codes: 0 ok, 1 merge failed, 2 bad arguments.
set -euo pipefail

SDK_IMAGE=mcr.microsoft.com/dotnet/sdk@sha256:c8fdd06e430de9f4ddd066b475ea350d771f341b77dd5ff4c2fafa748e3f2ef2

run_once() {
  local cli_dir=$1 base=$2 bbox=$3 source=$4 out_dir=$5 threads=$6
  cp "$base" "$out_dir/target.gpkg"
  "$ENGINE" run --rm --network none --memory=6g --memory-swap=6g \
    -v "$cli_dir":/app:ro,Z -v "$(dirname "$source")":/in:ro,Z -v "$out_dir":/out:Z -w /out \
    -e GENERAL__parallel__numOfThreads="$threads" "$SDK_IMAGE" \
    dotnet /app/MergerCli.dll MergerCli 1000 gpkg /out/target.gpkg "$bbox" gpkg "/in/$(basename "$source")" >/dev/null
}

main() {
  if [ $# -ne 7 ]; then
    sed -n 2,5p "$0" >&2
    exit 2
  fi
  local cli_dir base bbox source out_dir threads runs
  cli_dir=$(realpath "$1") base=$(realpath "$2") bbox=$3 source=$(realpath "$4") out_dir=$(realpath "$5")
  threads=$6 runs=$7
  ENGINE=$(command -v podman || command -v docker)
  mkdir -p "$out_dir"
  for i in $(seq "$runs"); do
    local start end
    start=$(date +%s.%N)
    run_once "$cli_dir" "$base" "$bbox" "$source" "$out_dir" "$threads" || exit 1
    end=$(date +%s.%N)
    printf 'threads=%s run=%s seconds=%.2f\n' "$threads" "$i" "$(echo "$end - $start" | bc)"
  done
}

main "$@"
