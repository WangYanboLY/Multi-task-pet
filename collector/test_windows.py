import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from windows import claude_desktop_home, pid_alive


class WindowsTests(unittest.TestCase):
    def test_desktop_data_comes_from_the_folder_used_last(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            environment = {"LOCALAPPDATA": str(root / "Local"), "APPDATA": str(root / "Roaming")}
            self.assertEqual(claude_desktop_home(environment), root / "Roaming/Claude")
            homes = [root / "Roaming/Claude",
                     root / "Local/Packages/Claude_abc/LocalCache/Roaming/Claude",
                     root / "Local/Claude-Data/claude_abc"]
            for age, home in enumerate(homes):
                sessions = home / "claude-code-sessions/account/workspace"
                sessions.mkdir(parents=True)
                os.utime(sessions, (1_000 + age, 1_000 + age))
                self.assertEqual(claude_desktop_home(environment), home)

    @unittest.skipUnless(os.name == "nt", "needs Windows")
    def test_only_a_running_process_is_alive(self):
        self.assertTrue(pid_alive(os.getpid()))
        child = subprocess.Popen([sys.executable, "-c", "pass"])
        child.wait()
        self.assertFalse(pid_alive(child.pid))
        self.assertFalse(pid_alive("not a number"))


if __name__ == "__main__":
    unittest.main()
