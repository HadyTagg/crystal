# Full-world performance comparison

Runs the actual server game loop, with a fresh copy of the bundled seed, no players, and an OS-assigned loopback-only game port. The status port and HTTP service are disabled. The test never starts in `Jev` and rejects a directory with an existing account database; it requires an explicit `.disposable-perf-world` marker. Startup must load every map and at least one start point. A normal server stop writes disposable state, so use a new copy for each run. No client or production server is needed.

Use the same host, SDK, settings and idle sample duration for baseline and candidate. Copy this test folder to a detached checkout at `420a4b3f` for the baseline. Example from each checkout (POSIX shell):

```sh
world=$(mktemp -d)
cp -a Jev/. "$world/"
touch "$world/.disposable-perf-world"
dotnet run -c Release --project Tests/WorldPerformance -- "$world" --prepare
dotnet run -c Release --project Tests/WorldPerformance -- "$world" 15
```

Preparation performs case-insensitive map name matching and copies Linux aliases into the disposable copy only (Windows already matches the names). The runner reports JSON: counts, server startup wall/CPU time, startup managed allocation, managed heap estimate and RSS after five seconds of settling, and process CPU and allocation during the chosen idle sample. The compact
storage diagnostic uses counts and backing array payload; it runs after the
timed sample and is not a total heap measurement. CPU milliseconds divided by wall milliseconds indicates equivalent logical cores. Do not confuse these results with player latency or sustained production RAM. Random spawn outcomes can differ slightly. Repeat runs and report ranges/medians; use a quiet machine to reduce timing noise. The benchmark shows initial world loading and idle behavior, not busy multiplayer or an overnight soak.
