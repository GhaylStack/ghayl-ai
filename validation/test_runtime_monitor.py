import json
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from runtime_monitor import RuntimeMonitor


class MonitorTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.proc = self.root / 'proc'
        (self.proc / 'self').mkdir(parents=True)
        (self.proc / 'self/cgroup').write_text('0::/work\n')
        self.cg = self.root / 'cgroup'
        self.group = self.cg / 'work'
        self.group.mkdir(parents=True)
        (self.group / 'memory.current').write_text('4096\n')
        (self.group / 'memory.max').write_text('max\n')
        (self.group / 'memory.events').write_text('oom 1\noom_kill 0\n')

    def monitor(self, processes=(), **kwargs):
        return RuntimeMonitor(self.root, processes, proc_root=self.proc, cgroup_root=self.cg,
                              interval=0.01, **kwargs)

    def wait_samples(self, monitor, expected):
        deadline = time.monotonic() + 3
        while monitor.samples < expected and time.monotonic() < deadline:
            time.sleep(0.005)
        self.assertGreaterEqual(monitor.samples, expected)

    def test_events_delta_and_bounded_output(self):
        m = self.monitor(max_samples=2)
        m.start()
        self.addCleanup(m.finish)
        self.wait_samples(m, 2)
        (self.group / 'memory.events').write_text('oom 3\noom_kill 1\n')
        result = m.finish()
        self.assertEqual(result['cgroup_event_deltas']['memory.events'], {'oom': 2, 'oom_kill': 1})
        self.assertEqual(result['samples'], 2)
        self.assertTrue(result['sample_limit_reached'])
        lines = (self.root / result['sample_file']).read_text().splitlines()
        self.assertEqual(len(lines), 2)
        self.assertEqual(json.loads(lines[0])['supervisor_cgroup_memory']['memory.max'], 'max')

    def test_real_process_exit_without_attributing_cause(self):
        p = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(60)'])
        self.addCleanup(p.wait)
        self.addCleanup(p.kill)
        m = self.monitor([('model', p)])
        m.start()
        self.addCleanup(m.finish)
        self.wait_samples(m, 1)
        p.kill()
        p.wait(timeout=3)
        result = m.finish()
        self.assertNotEqual(p.returncode, 0)
        self.assertEqual(result['before_shutdown']['processes'][0]['exit_code'], p.returncode)
        self.assertEqual(result['cgroup_event_deltas']['memory.events']['oom_kill'], 0)

    def test_proc_status_reads_only_whitelisted_fields(self):
        class Process:
            pid = 123
            def poll(self): return None
        (self.proc / '123').mkdir()
        (self.proc / '123/status').write_text('Name:\tprivate-value\nVmRSS: 456 kB\nThreads: 4\nVmSwap: 0 kB\n')
        row = self.monitor([('api', Process())]).snapshot('test')['processes'][0]
        self.assertEqual(row, {'name': 'api', 'pid': 123, 'exit_code': None, 'VmRSS_KiB': 456, 'Threads': 4, 'VmSwap_KiB': 0})

    def test_unavailable_and_invalid_cgroup(self):
        (self.proc / 'self/cgroup').write_text('0::/../\n')
        self.assertIsNone(self.monitor().snapshot('test')['supervisor_cgroup_memory'])
        (self.proc / 'self/cgroup').unlink()
        self.assertIsNone(self.monitor().snapshot('test')['supervisor_cgroup_memory'])

    def test_sampling_failure_is_reported(self):
        (self.root / 'runtime-resource-samples.jsonl').write_text('existing evidence')
        m = self.monitor()
        m.start()
        result = m.finish()
        self.assertEqual(result['sampling_error'], 'FileExistsError')
        self.assertEqual((self.root / result['sample_file']).read_text(), 'existing evidence')

    def test_counter_reset_not_claimed_as_negative_event(self):
        m = self.monitor()
        m.start()
        (self.group / 'memory.events').write_text('oom 0\noom_kill 0\n')
        self.assertNotIn('oom', m.finish()['cgroup_event_deltas']['memory.events'])

    def test_reject_invalid_limits(self):
        with self.assertRaises(ValueError):
            self.monitor(max_samples=0)


if __name__ == '__main__':
    unittest.main()
