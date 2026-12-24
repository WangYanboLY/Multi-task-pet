"""What the collector has to do differently on Windows."""

import ctypes
import os
from pathlib import Path


def pid_alive(pid):
    """On a Mac signal 0 only checks for a process. On Windows it is Ctrl+C, so ask the system instead."""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.restype = ctypes.c_void_p
    kernel.WaitForSingleObject.argtypes = (ctypes.c_void_p, ctypes.c_uint32)
    kernel.CloseHandle.argtypes = (ctypes.c_void_p,)
    synchronize, access_denied, still_running = 0x00100000, 5, 0x102
    try:
        handle = kernel.OpenProcess(synchronize, False, int(pid))
    except (TypeError, ValueError, ctypes.ArgumentError):
        return False
    if not handle:
        return ctypes.get_last_error() == access_denied
    try:
        return kernel.WaitForSingleObject(handle, 0) == still_running
    finally:
        kernel.CloseHandle(handle)


def claude_desktop_home(environment=os.environ):
    """The Claude app's data folder. It has moved between versions, so take the one used last."""
    local = Path(environment.get("LOCALAPPDATA") or Path.home() / "AppData/Local")
    roaming = Path(environment.get("APPDATA") or Path.home() / "AppData/Roaming")
    homes = [roaming / "Claude", *local.glob("Packages/Claude_*/LocalCache/Roaming/Claude"),
             *local.glob("Claude-Data/claude*")]
    return max(homes, key=_last_used)


def _last_used(home):
    # Session records are replaced rather than rewritten, which touches their folder.
    times = [0]
    for folder in (home / "claude-code-sessions").glob("*/*"):
        try:
            times.append(folder.stat().st_mtime)
        except OSError:
            continue
    return max(times)
