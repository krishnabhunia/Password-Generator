import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import selftest  # noqa: E402


class ReportTests(unittest.TestCase):
    def test_a_passed_run_is_a_notice(self):
        ok, lines = selftest.report("Self-test", "PASSED\nCompact: 420x587\n", 0)
        self.assertTrue(ok)
        self.assertEqual(lines, ["::notice title=Self-test::PASSED%0ACompact: 420x587%0A"])

    def test_a_check_that_did_not_run_is_a_warning_not_a_silent_pass(self):
        ok, lines = selftest.report("Self-test (macOS)", "PASSED\nTyping check: SKIPPED, not allowed\nClipboard check: copied\n", 0)
        self.assertTrue(ok)
        self.assertEqual(len(lines), 2)
        self.assertTrue(lines[1].startswith("::warning title=Self-test (macOS), a check did not run::Typing check: SKIPPED"))

    def test_a_failed_run_is_an_error(self):
        ok, lines = selftest.report("Self-test", "FAILED\nCompact: cut off\n", 1)
        self.assertFalse(ok)
        self.assertTrue(lines[0].startswith("::error title=Self-test failed::FAILED%0ACompact: cut off"))

    def test_passed_text_with_a_failing_exit_code_is_an_error(self):
        self.assertFalse(selftest.report("Self-test", "PASSED\n", 1)[0])

    def test_no_result_file_is_an_error(self):
        ok, lines = selftest.report("Self-test", None, 134)
        self.assertFalse(ok)
        self.assertIn("No result file was written (exit code 134)", lines[0])

    def test_an_app_that_had_to_be_stopped_is_an_error(self):
        ok, lines = selftest.report("Self-test", "PASSED\n", None)
        self.assertFalse(ok)
        self.assertIn("did not finish in time", lines[0])

    def test_a_result_without_an_expected_text_is_an_error(self):
        result = "PASSED\nSystem: macOS 15.5 · Arm64\n"
        self.assertTrue(selftest.report("Self-test", result, 0, ["· Arm64"])[0])
        ok, lines = selftest.report("Self-test", result, 0, ["· X64"])
        self.assertFalse(ok)
        self.assertIn("does not say '· X64'", lines[0])

    def test_percent_and_line_breaks_are_escaped(self):
        self.assertEqual(selftest.escape("100%\r\nnext"), "100%25%0Anext")


class RunTests(unittest.TestCase):
    def run_app(self, script: str, timeout: int = 30) -> tuple[int, Path]:
        folder = Path(tempfile.mkdtemp())
        shots = folder / "shots"
        code = selftest.main(["--title", "Self-test", "--shots", str(shots), "--zip", str(folder / "out" / "shots.zip"),
                              "--timeout", str(timeout), "--", sys.executable, "-c", script, str(shots)])
        return code, folder

    def test_pictures_are_packed_and_a_passed_run_returns_zero(self):
        code, folder = self.run_app(
            "import sys, pathlib; d = pathlib.Path(sys.argv[1]); d.mkdir(parents=True);"
            "(d / 'smoke-result.txt').write_text('PASSED\\nok\\n'); (d / 'b.png').write_bytes(b'1'); (d / 'a.png').write_bytes(b'2')")
        self.assertEqual(code, 0)
        with zipfile.ZipFile(folder / "out" / "shots.zip") as bundle:
            self.assertEqual(bundle.namelist(), ["a.png", "b.png"])

    def test_a_failed_app_returns_one(self):
        code, _ = self.run_app(
            "import sys, pathlib; d = pathlib.Path(sys.argv[1]); d.mkdir(parents=True);"
            "(d / 'smoke-result.txt').write_text('FAILED\\nbad\\n'); sys.exit(1)")
        self.assertEqual(code, 1)

    def test_an_app_that_hangs_is_stopped(self):
        code, _ = self.run_app("import time; time.sleep(60)", timeout=1)
        self.assertEqual(code, 1)


if __name__ == "__main__":
    unittest.main()
