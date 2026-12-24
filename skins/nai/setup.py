"""Fetch three optional still images from pinned upstream commits for local use."""
import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import time
from urllib.error import URLError
from urllib.request import urlopen


def fetch(url, expected):
    if not url.startswith("https://raw.githubusercontent.com/"):
        raise ValueError("Expected a GitHub source URL")
    for attempt in range(3):
        try:
            with urlopen(url, timeout=20) as response:
                data = response.read(2 * 1024 * 1024)
            break
        except (URLError, TimeoutError):
            if attempt == 2:
                raise
            time.sleep(1 + attempt)
    if hashlib.sha256(data).hexdigest() != expected or not data.startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError("Unexpected image data from " + url)
    return data


def install(folder):
    sources = json.loads((folder / "sources.json").read_text(encoding="utf-8"))
    target = folder / "family"
    with TemporaryDirectory(dir=folder) as temp:
        pending = []
        for key in ("active", "answers", "quiet"):
            item = sources[key]
            dest = target / (key + ".png")
            if dest.exists():
                if hashlib.sha256(dest.read_bytes()).hexdigest() != item["sha256"]:
                    raise FileExistsError("Existing local image differs. Kept " + dest.name)
                continue
            candidate = Path(temp) / dest.name
            candidate.write_bytes(fetch(item["url"], item["sha256"]))
            pending.append((candidate, dest))
        target.mkdir(exist_ok=True)
        for candidate, dest in pending:
            candidate.replace(dest)
    print("All three status icons verified. Restart Agent Pet to use them.")


if __name__ == "__main__":
    install(Path(__file__).resolve().parent)
