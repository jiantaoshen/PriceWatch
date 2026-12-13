"""Verify the scheduled C# entry point without registering a Windows task."""
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LAUNCHER = ROOT / "scheduler" / "bin" / "Release" / "net10.0" / "ScheduleManager.exe"


@unittest.skipUnless(os.name == "nt" and LAUNCHER.is_file(), "Build the Windows scheduler in Release first")
class ScrapeLauncherTests(unittest.TestCase):
    def test_passes_database_and_exit_code_and_captures_both_streams(self):
        with tempfile.TemporaryDirectory(prefix="PriceWatch launcher ") as folder:
            root = Path(folder)
            database = root / "custom prices.sqlite3"
            database.touch()
            (root / "scraper").mkdir()
            (root / "scraper" / "run_once.py").write_text(
                "import json, os, sys\n"
                "print(json.dumps(os.environ['PRICEWATCH_SQLITE_PATH']), flush=True)\n"
                "sys.stdout.buffer.write(b'x' * 100_000)\n"
                "sys.stderr.buffer.write(b'y' * 100_000)\n"
                "sys.exit(7)\n",
                encoding="utf-8",
            )

            result = subprocess.run(
                [str(LAUNCHER), "launch-scrape", sys.executable, database.name],
                cwd=root, capture_output=True, timeout=30, check=False,
            )

            self.assertEqual(result.returncode, 7, result.stderr)
            logs = root / "logs"
            header, output = next(logs.glob("scrape-*.stdout.log")).read_bytes().split(b"\n", 1)
            self.assertEqual(Path(json.loads(header)), database)
            self.assertEqual(output, b"x" * 100_000)
            self.assertEqual(next(logs.glob("scrape-*.stderr.log")).read_bytes(), b"y" * 100_000)
            summary = (logs / "scheduler.log").read_text(encoding="utf-8")
            self.assertIn("Started", summary)
            self.assertIn("Finished exit=7", summary)

    def test_reports_missing_default_database_without_starting_python(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            result = subprocess.run(
                [str(LAUNCHER), "launch-scrape", sys.executable],
                cwd=root, capture_output=True, timeout=30, check=False,
            )

            self.assertEqual(result.returncode, 2)
            logs = root / "logs"
            self.assertIn("SQLite database was not found", (logs / "scheduler.log").read_text(encoding="utf-8"))
            self.assertEqual(list(logs.glob("scrape-*.stdout.log")), [])
