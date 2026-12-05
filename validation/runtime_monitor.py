"""Bounded, credential-free Linux resource evidence for native acceptance runs.

Samples are diagnostic observations, not proof of why a process was killed.
"""
from __future__ import annotations

import json
import threading
import time
from pathlib import Path


class RuntimeMonitor:
    def __init__(self, directory, processes, *, interval=2.0, max_samples=3600,
                 proc_root=Path('/proc'), cgroup_root=Path('/sys/fs/cgroup')):
        if interval <= 0 or max_samples < 1:
            raise ValueError('Positive sampling interval and limit required.')
        self.directory = Path(directory)
        self.processes = processes
        self.interval = interval
        self.max_samples = max_samples
        self.proc_root = Path(proc_root)
        self.cgroup_root = Path(cgroup_root).resolve()
        self._stop = threading.Event()
        self._thread = None
        self.samples = 0
        self.error = None
        self._start = time.monotonic()
        self._baseline = None
        self._group = self._resolve_group()

    @staticmethod
    def _read(path):
        try:
            return path.read_text(encoding='utf-8')
        except (OSError, UnicodeError):
            return None

    def _resolve_group(self):
        membership = self._read(self.proc_root / 'self/cgroup')
        for line in (membership or '').splitlines():
            if line.startswith('0::/'):
                group = (self.cgroup_root / line[4:]).resolve()
                if group.is_relative_to(self.cgroup_root) and group.is_dir():
                    return group
        return None

    def _memory(self):
        if self._group is None:
            return None
        values = {}
        for name in ('memory.current', 'memory.peak', 'memory.max', 'memory.swap.current'):
            raw = self._read(self._group / name)
            if raw is not None:
                raw = raw.strip()
                if raw == 'max' or raw.isdecimal():
                    values[name] = 'max' if raw == 'max' else int(raw)
        for name in ('memory.events', 'memory.events.local'):
            raw = self._read(self._group / name)
            if raw is not None:
                entries = {}
                for line in raw.splitlines():
                    fields = line.split()
                    if len(fields) == 2 and fields[1].isdecimal():
                        entries[fields[0]] = int(fields[1])
                values[name] = entries
        return values or None

    def _process(self, name, process):
        code = process.poll()
        row = {'name': name, 'pid': process.pid, 'exit_code': code}
        if code is not None:
            return row
        status = self._read(self.proc_root / str(process.pid) / 'status')
        for line in (status or '').splitlines():
            key, _, rest = line.partition(':')
            if key in ('VmRSS', 'VmHWM', 'VmSwap', 'Threads'):
                parts = rest.split()
                if parts and parts[0].isdecimal():
                    row[key + ('_KiB' if key != 'Threads' else '')] = int(parts[0])
        return row

    def snapshot(self, phase):
        return {'phase': phase, 'elapsed_seconds': round(time.monotonic() - self._start, 3),
                'supervisor_cgroup_memory': self._memory(),
                'processes': [self._process(name, p) for name, p in list(self.processes)]}

    def start(self):
        if self._thread is not None:
            raise RuntimeError('Monitor already started.')
        self._baseline = self.snapshot('start')
        self._thread = threading.Thread(target=self._run, name='acceptance-resource-monitor', daemon=True)
        self._thread.start()

    def _run(self):
        try:
            with (self.directory / 'runtime-resource-samples.jsonl').open('x', encoding='utf-8') as stream:
                while not self._stop.is_set() and self.samples < self.max_samples:
                    stream.write(json.dumps(self.snapshot('periodic'), separators=(',', ':')) + '\n')
                    stream.flush()
                    self.samples += 1
                    self._stop.wait(self.interval)
        except Exception as error:
            # Avoid recording exception messages that could include local paths.
            self.error = type(error).__name__

    def finish(self):
        self._stop.set()
        if self._thread is not None:
            self._thread.join()
        final = self.snapshot('before_service_shutdown')
        deltas = {}
        for key in ('memory.events', 'memory.events.local'):
            old = ((self._baseline or {}).get('supervisor_cgroup_memory') or {}).get(key, {})
            new = (final.get('supervisor_cgroup_memory') or {}).get(key, {})
            deltas[key] = {name: value - old[name] for name, value in new.items()
                           if name in old and value >= old[name]}
        return {'sample_file': 'runtime-resource-samples.jsonl', 'samples': self.samples,
                'sample_limit': self.max_samples, 'interval_seconds': self.interval,
                'sample_limit_reached': self.samples >= self.max_samples, 'sampling_error': self.error,
                'start': self._baseline, 'before_shutdown': final, 'cgroup_event_deltas': deltas,
                'scope': 'Linux /proc service parent PIDs and supervisor cgroup v2 only; '
                         'not process trees, GPU memory or attribution of SIGKILL. '
                         'Unavailable metrics are omitted. Counters may include unrelated processes.'}
