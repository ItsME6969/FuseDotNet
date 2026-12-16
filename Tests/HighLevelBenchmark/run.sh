#!/bin/sh
set -eu

BACKING=${1:?backing directory}
MOUNT=${2:?mount point}
SIZE_MIB=${3:-1024}
FILE_COUNT=${4:-10}
PROBE_PARALLELISM=${5:-10}
PROBE_ROUNDS=${6:-3}
DOTNET_BIN=${DOTNET:-dotnet}
BENCH_ONLY=${FUSEDOTNET_BENCH_ONLY:-}
ROOT=$(mktemp -d)
PID=

cleanup() {
    set +e
    if [ -n "$PID" ]; then kill "$PID" 2>/dev/null; fi
    fusermount3 -u "$MOUNT" 2>/dev/null || umount "$MOUNT" 2>/dev/null || true
    rm -rf "$ROOT"
}
trap cleanup EXIT INT TERM

mkdir -p "$BACKING" "$MOUNT"
FILE="$BACKING/fusedotnet-benchmark.bin"
dd if=/dev/zero of="$FILE" bs=1M count="$SIZE_MIB" status=progress
for index in $(seq 0 $((FILE_COUNT - 1))); do
    probe_name=$(printf 'fusedotnet-probe-%03d.bin' "$index")
    dd if=/dev/zero of="$BACKING/$probe_name" bs=1M count=4 status=none
done

"$DOTNET_BIN" build Tests/HighLevelBenchmark/ProbeBench.csproj -c Release -p:TargetFrameworks=net10.0 -m:1 >/dev/null

run_mode() {
    MODE=$1
    PROJECT=$2
    FOREGROUND=$3
    READ_BUF=$4
    shift 4
    if [ "$FOREGROUND" = yes ]; then
        set -- -f "$@"
    fi
    if [ -n "$BENCH_ONLY" ] && [ "$BENCH_ONLY" != "$MODE" ]; then
        return 0
    fi
    echo "=== $MODE ==="
    FUSEDOTNET_READ_BUF="$READ_BUF" "$DOTNET_BIN" run --project "$PROJECT" -c Release -f net10.0 --no-restore -- "$BACKING" "$@" "$MOUNT" >"$ROOT/mirror-$MODE.log" 2>&1 &
    PID=$!
    for _ in $(seq 1 100); do
        [ -f "$MOUNT/fusedotnet-benchmark.bin" ] && break
        sleep 0.1
    done
    if [ ! -f "$MOUNT/fusedotnet-benchmark.bin" ]; then
        cat "$ROOT/mirror-$MODE.log"
        return 1
    fi
    sync
    START_NS=$(date +%s%N)
    BYTES=$(dd if="$MOUNT/fusedotnet-benchmark.bin" bs=1M status=none | wc -c)
    EXPECTED_BYTES=$((SIZE_MIB * 1024 * 1024))
    if [ "$BYTES" -ne "$EXPECTED_BYTES" ]; then
        echo "sequential: expected $EXPECTED_BYTES bytes, received $BYTES"
        cat "$ROOT/mirror-$MODE.log"
        return 1
    fi
    END_NS=$(date +%s%N)
    printf 'sequential: %s ms\n' "$(( (END_NS - START_NS) / 1000000 ))"
    "$DOTNET_BIN" run --project Tests/HighLevelBenchmark/ProbeBench.csproj -c Release -f net10.0 --no-build -- "$MOUNT" "$FILE_COUNT" "$PROBE_PARALLELISM" "$PROBE_ROUNDS"
    if command -v fio >/dev/null 2>&1; then
        fio --name=fusedotnet-random --filename="$MOUNT/fusedotnet-benchmark.bin" --rw=randread --bs=1M --iodepth=32 --numjobs=4 --runtime=10 --time_based --group_reporting --direct=1
    else
        echo 'fio not installed; random-read measurement skipped'
    fi
    fusermount3 -u "$MOUNT" 2>/dev/null || umount "$MOUNT"
    wait "$PID" || true
    PID=
}

run_mode sync-read-buf MirrorFs/MirrorFs.csproj yes 1
run_mode sync-managed-read MirrorFs/MirrorFs.csproj yes 0
run_mode async Tests/HighLevelBenchmark/AsyncMirrorFs.csproj no 1
run_mode sync-single-threaded MirrorFs/MirrorFs.csproj yes 0 -s
