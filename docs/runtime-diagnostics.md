# Native model runtime diagnostics

The native acceptance runner now starts a bounded Linux resource monitor during each run. It writes periodic JSONL evidence to the private, unique run directory under `.data/acceptance/` every two seconds, up to 3,600 samples (two hours), plus a final snapshot before intentional service shutdown. The execution report records sample count, any sampling failure, the sample file SHA-256, and deltas of available cgroup v2 memory event counters. Metrics include parent service PIDs, exit codes, RSS, peak RSS, swap and thread count; no command lines, environment variables, model inputs or credentials are sampled. Run directory creation is exclusive, and the temporary database password file is removed even on initdb failure.

## Interpret evidence carefully

The cgroup counters are for the supervisor's cgroup, not a definitive per-process OOM diagnosis. Processes may belong to different groups; counters may include other workloads. SIGKILL alone does not establish OOM. RSS is not whole-system or GPU memory, and the samples do not include every descendant. Missing values are unavailable, not zero. The periodic file is bounded; the final snapshot still occurs after the cap. Monitoring does not change the model, resource limits, prompts, timeouts, or any release gates, and does not automatically retry requests. Keep the private run logs on an isolated test host and inspect/redact before sharing.

## Checks

Run `python3 -m unittest discover -s validation -p test_runtime_monitor.py -v` from the repository root. Seven unit tests cover a bounded sample count, simulated cgroup event deltas, missing/invalid cgroup paths, whitelisted process fields, a real child process killed with SIGKILL, exclusive evidence files, and invalid limits/counter reset. The standalone monitor tests were executed in a Python environment; native runner integration and model inference require a separate Linux acceptance run with .NET, PostgreSQL and the pinned local models. No new answer-quality or production-performance result is claimed.
