# Crystal idle scheduler microbenchmark

Uses the actual Crystal monster scheduler and two real worker partitions (one on the calling thread). It creates synthetic MonsterObject instances whose Process simply counts calls, with 50ms operate intervals and staggered first deadlines. This measures fixed-time scanning/worker scheduling, not AI, map simulation, networking, or production-server CPU. The active case adds a disposable connection sentinel solely to test the idle gating. No production data or listening sockets are used.

From repository root:

```sh
dotnet run --project Tests/IdlePerformance -c Release -- 10000 idle
dotnet run --project Tests/IdlePerformance -c Release -- 10000 active
dotnet run --project Tests/IdlePerformance -c Release -- 0 idle
dotnet run --project Tests/IdlePerformance -c Release -- 0 active
```

Optional third argument sets measured duration in milliseconds (default 2000, following 500ms warmup). No arguments defaults to 10000 monsters per partition, idle, 2000ms measurement. Run each case several times in otherwise idle conditions on the same host/runtime, both baseline and candidate. The benchmark requires the hardened monster scheduler introduced in commit 420a4b3f. To reproduce baseline, copy this test directory into a disposable checkout at that commit, build and run the same command. Compare total process CPU milliseconds per wall millisecond, cycles, counts and lateness; do not infer whole-world speedups from this isolated synthetic workload. It asserts complete monster servicing and clean worker shutdown; timing and CPU are printed rather than hard-coded pass thresholds.
