#!/usr/bin/env python3
"""Read local agent activity and serve a small loopback feed for browser tabs.

Apart from short inputs for the local topic labels, it reads metadata and the
question a finished Codex answer ends on. A completed assistant turn is reported
as idle; it is not treated as completion of the user's whole task. Each task that
is running or needs the user carries a lane, and triage.py gives the reason.
"""

import argparse
import datetime as dt
import json
import os
from pathlib import Path
import re
import sqlite3
import tempfile
import threading
import time
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlparse

import triage
from topic_context import topic_contexts
from topic_labels import TopicLabels

if os.name == "nt":
    import windows


PORT = 56987
POLL_SECONDS = 3
LIBRARY_POLLS = 10
WEB_LIVE_SECONDS = 35
WEB_DROP_SECONDS = 180
CODEX_WORKING_SECONDS = 6 * 60 * 60
CODEX_RECENT_SECONDS = 24 * 60 * 60
CLAUDE_FRESH_SECONDS = 6 * 60 * 60
STATUSES = {"working", "waiting", "done", "failed", "idle", "unknown"}
WEB_HOSTS = {"chatgpt.com": "ChatGPT", "chat.openai.com": "ChatGPT", "claude.ai": "Claude"}
TASK_PROGRESS_CACHE = {}
CLAUDE_TERMINAL_CACHE = {}
TRANSCRIPT_TITLES = {}
DESKTOP_SESSIONS = {}
CODEX_REQUESTS = {}
CODEX_STATUSES = {
    "inProgress": ("working", "正在执行这一轮"),
    "completed": ("idle", "这一轮已结束"),
    "failed": ("failed", "这一轮失败"),
    "interrupted": ("idle", "这一轮已中断"),
}
CLAUDE_TERMINAL_SETTLE_MS = 1500


def now_ms():
    return int(time.time() * 1000)


def iso_from_ms(value):
    return dt.datetime.fromtimestamp(value / 1000, dt.timezone.utc).isoformat().replace("+00:00", "Z")


def safe_json(path):
    try:
        with open(path, "r", encoding="utf-8") as handle:
            return json.load(handle)
    except (OSError, ValueError, UnicodeError):
        return None


def pid_alive(pid):
    if os.name == "nt":
        return windows.pid_alive(pid)
    try:
        os.kill(int(pid), 0)
        return True
    except (OSError, TypeError, ValueError):
        return False


def project_family(cwd, fallback):
    if isinstance(cwd, str) and cwd.strip():
        path = os.path.abspath(os.path.expanduser(cwd))
        name = os.path.basename(path.rstrip(os.sep)) or path
        return "project:" + path, name
    return "source:" + fallback.lower().replace(" ", "-"), fallback


def is_scratch(cwd):
    """Claude gives chats started without a folder a throwaway directory."""
    return isinstance(cwd, str) and "scratch-workspaces" in Path(cwd).parts


def clean_title(value, fallback):
    if not isinstance(value, str):
        return fallback
    title = " ".join(value.split()).strip()
    return title[:160] or fallback


def read_sqlite(path, query, params=()):
    if not path.is_file():
        return []
    uri = path.absolute().as_uri() + "?mode=ro"
    connection = None
    try:
        connection = sqlite3.connect(uri, uri=True, timeout=1)
        connection.row_factory = sqlite3.Row
        connection.execute("PRAGMA query_only=ON")
        return [dict(row) for row in connection.execute(query, params)]
    except sqlite3.Error:
        return []
    finally:
        if connection:
            connection.close()


def read_columns(path, table, columns, rest="", params=()):
    """Select the columns this version of the app has; the others come back as None."""
    known = {row["name"] for row in read_sqlite(path, "PRAGMA table_info({})".format(table))}
    if not known:
        return []
    fields = ", ".join(name if name in known else "NULL AS " + name for name in columns)
    return read_sqlite(path, "SELECT {} FROM {} {}".format(fields, table, rest), params)


def place(task, judged, answered_at=None):
    """Put a task in one of the pet's lanes, with the reason and the time it earned it."""
    if judged:
        task["lane"], task["reason"] = judged
        if answered_at:
            task["updated_at"] = iso_from_ms(answered_at)


def scheduled_codex_task_ids(codex_home):
    """Return local automation targets without guessing from conversation titles."""
    result = set()
    for path in (codex_home / "automations").glob("*/automation.toml"):
        try:
            if path.stat().st_size > 128 * 1024:
                continue
            content = path.read_text(encoding="utf-8")
        except (OSError, UnicodeError):
            continue
        match = re.search(r'^[ \t]*target_thread_id[ \t]*=[ \t]*"([^"]+)"[ \t]*(?:#.*)?$', content, re.MULTILINE)
        if not match:
            continue
        identifier = match.group(1)
        try:
            if str(uuid.UUID(identifier)) == identifier.lower():
                result.add("codex:" + identifier)
        except ValueError:
            continue
    return result


def codex_threads(codex_home, since=0):
    """Unarchived threads that no other agent runs, most recently touched first."""
    state = codex_home / "state_5.sqlite"
    children = {edge["child_thread_id"]
                for edge in read_sqlite(state, "SELECT child_thread_id FROM thread_spawn_edges")}
    rows = read_columns(
        state, "threads",
        ("id", "cwd", "title", "name", "agent_path", "source", "thread_source", "updated_at", "updated_at_ms"),
        """WHERE archived = 0 AND COALESCE(updated_at_ms, updated_at * 1000) >= ?
           ORDER BY COALESCE(updated_at_ms, updated_at * 1000) DESC""",
        (since,),
    )
    # Automatic reviews are subagents without a recorded parent.
    return [{**row, "updated_ms": int(row["updated_at_ms"] or (row["updated_at"] or 0) * 1000)}
            for row in rows
            if not row["agent_path"] and row["id"] not in children
            and not (row["source"] or "").startswith('{"subagent"')]


def codex_request(history, turn):
    """What the turn's last answer asks the user; nothing else of the answer is kept."""
    key = (turn["thread_id"], turn["turn_id"], turn["final_agent_item_id"])
    if key not in CODEX_REQUESTS:
        rows = read_columns(history, "thread_items", ("item_json",),
                            "WHERE thread_id = ? AND turn_id = ? AND item_id = ?", key)
        if not rows:
            return {}
        CODEX_REQUESTS[key] = triage.codex_request(rows[0]["item_json"])
    return CODEX_REQUESTS[key]


def collect_codex(codex_home, timestamp):
    """Threads that are running or need the user, then a few recent others."""
    threads = codex_threads(codex_home, timestamp - triage.REQUEST_LIFETIME)
    if not threads:
        return []
    history = codex_home / "thread_history_1.sqlite"
    identifiers = tuple(thread["id"] for thread in threads)
    chosen = "WHERE thread_id IN ({})".format(",".join("?" * len(identifiers)))
    # Later turns replace earlier ones.
    latest_turn = {turn["thread_id"]: turn for turn in read_columns(
        history, "thread_turns",
        ("thread_id", "turn_id", "status", "started_at", "completed_at", "duration_ms", "error_json",
         "final_agent_item_id", "rollout_ordinal"),
        chosen + " ORDER BY rollout_ordinal", identifiers)}
    receipts = {receipt["thread_id"]: receipt for receipt in read_columns(
        codex_home / "state_5.sqlite", "thread_read_receipts",
        ("thread_id", "first_unread_turn", "last_published_turn"), chosen, identifiers)}
    scheduled = scheduled_codex_task_ids(codex_home)

    placed, recent = [], []
    for thread in threads:
        turn = latest_turn.get(thread["id"])
        if not turn:
            continue
        updated_ms = thread["updated_ms"]
        status, detail = CODEX_STATUSES.get(turn["status"], ("unknown", "这一轮状态未识别"))
        # Historical crashes can leave inProgress forever. Require both a
        # recent turn start and a recently touched thread record.
        if status == "working" and (timestamp - min(int(turn["started_at"] or 0) * 1000, updated_ms) >
                                    CODEX_WORKING_SECONDS * 1000):
            continue
        family_id, family = project_family(thread["cwd"], "Codex")
        task = {
            "id": "codex:" + thread["id"],
            "source": "Codex",
            "family_id": family_id,
            "family": family,
            "title": clean_title(thread["name"] or thread["title"], "Codex 任务"),
            "status": status,
            "updated_at": iso_from_ms(updated_ms),
            "detail": detail,
        }
        # The thread's updated_at can change for metadata edits; only a
        # terminal completed turn is evidence of a new assistant answer.
        if turn["status"] == "completed" and turn["completed_at"] and turn["rollout_ordinal"] is not None:
            task["answer_revision"] = "{}:{}".format(turn["rollout_ordinal"], turn["completed_at"])
        if status == "working":
            task["lane"] = "running"
        elif turn["status"] in ("completed", "failed"):
            signals = triage.codex_signals(thread, turn, receipts.get(thread["id"]))
            signals["automatic"] |= task["id"] in scheduled
            if not signals["automatic"]:
                signals.update(codex_request(history, turn))
            place(task, triage.judge(signals, timestamp), signals["answered_at"])
        if "lane" in task:
            placed.append(task)
        elif timestamp - updated_ms <= CODEX_RECENT_SECONDS * 1000:
            recent.append(task)
    return placed + recent[:8]


def desktop_sessions(desktop_home):
    """What the Claude desktop app notes about its Code sessions, by session ID.

    The records are large and mostly idle, so each is read again only after it changes.
    """
    result, current = {}, {}
    for path in (desktop_home / "claude-code-sessions").glob("*/*/local_*.json"):
        try:
            stamp = path.stat().st_mtime_ns
        except OSError:
            continue
        cached = DESKTOP_SESSIONS.get(path)
        if cached is None or cached[0] != stamp:
            record = safe_json(path)
            cached = (stamp, desktop_session(record) if isinstance(record, dict) else None)
        current[path] = cached
        session = cached[1]
        if session and session["updated_ms"] >= result.get(session["id"], session)["updated_ms"]:
            result[session["id"]] = session
    DESKTOP_SESSIONS.clear()
    DESKTOP_SESSIONS.update(current)
    return result


def desktop_session(record):
    session_id, local_id, updated = (record.get(key) for key in ("cliSessionId", "sessionId", "lastActivityAt"))
    if not isinstance(session_id, str) or not session_id:
        return None
    linked = isinstance(local_id, str) and re.fullmatch(
        r"local_[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", local_id)
    return {
        "id": session_id,
        "local_id": local_id if linked else None,
        "title": clean_title(record.get("title"), ""),
        "cwd": record.get("cwd"),
        "archived": bool(record.get("isArchived")),
        "updated_ms": int(updated) if isinstance(updated, (int, float)) else 0,
        "revision": "{}:{}".format(record.get("lastAssistantUuid") or updated, record.get("errorAt") or ""),
        "signals": triage.claude_signals(record),
    }


def code_link(local_id):
    return "claude://code/continue?session=" + local_id


def claude_task_progress(transcript, timestamp):
    """Count only explicit Claude TaskCreate/TaskUpdate events in a session.

    Transcript reads are incremental while the collector is running. The count
    is omitted once the last task event is too old to describe current work.
    """
    try:
        size = transcript.stat().st_size
    except OSError:
        return None
    previous = TASK_PROGRESS_CACHE.get(transcript)
    if previous is None or size < previous["offset"]:
        previous = {"offset": 0, "tasks": {}, "pending": {}, "latest_ms": 0}
    if size > previous["offset"]:
        try:
            with transcript.open("r", encoding="utf-8", errors="replace") as handle:
                handle.seek(previous["offset"])
                while True:
                    position = handle.tell()
                    line = handle.readline()
                    if not line:
                        break
                    if not line.endswith("\n"):
                        handle.seek(position)
                        break
                    try:
                        event = json.loads(line)
                    except ValueError:
                        continue
                    contents = (event.get("message") or {}).get("content") or []
                    if not isinstance(contents, list):
                        continue
                    for block in contents:
                        if not isinstance(block, dict):
                            continue
                        name = block.get("name")
                        if name == "TaskCreate" and block.get("id"):
                            previous["pending"][block["id"]] = True
                        elif name == "TaskUpdate":
                            inputs = block.get("input") or {}
                            task_id = str(inputs.get("taskId") or "")
                            if task_id in previous["tasks"]:
                                state = inputs.get("status")
                                if state == "deleted":
                                    del previous["tasks"][task_id]
                                elif isinstance(state, str):
                                    previous["tasks"][task_id] = state
                                previous["latest_ms"] = max(previous["latest_ms"], event_timestamp_ms(event))
                        elif block.get("type") == "tool_result":
                            call_id = block.get("tool_use_id")
                            if call_id in previous["pending"]:
                                previous["pending"].pop(call_id, None)
                                if block.get("is_error"):
                                    continue
                                content = block.get("content")
                                if not isinstance(content, str):
                                    continue
                                match = re.search(r"(?i)\btask\s*(?:id|#)?\s*[:#]?\s*(\d+)\b", content)
                                if match:
                                    previous["tasks"][match.group(1)] = "pending"
                                    previous["latest_ms"] = max(previous["latest_ms"], event_timestamp_ms(event))
                previous["offset"] = handle.tell()
        except OSError:
            return None
        TASK_PROGRESS_CACHE[transcript] = previous
    if not previous["tasks"] or timestamp - previous["latest_ms"] > 48 * 60 * 60 * 1000:
        return None
    completed = sum(state == "completed" for state in previous["tasks"].values())
    return completed, len(previous["tasks"])


def event_timestamp_ms(event):
    value = event.get("timestamp")
    if not isinstance(value, str):
        return 0
    try:
        return int(dt.datetime.fromisoformat(value.replace("Z", "+00:00")).timestamp() * 1000)
    except ValueError:
        return 0


def claude_terminal_answer(transcript, timestamp):
    """Return a settled top-level text end_turn after all later turn activity.

    Only event structure and timestamps are inspected. Message text and tool
    payloads are never read into the resulting state.
    """
    try:
        metadata = transcript.stat()
    except OSError:
        return None
    previous = CLAUDE_TERMINAL_CACHE.get(transcript)
    identity = (metadata.st_dev, metadata.st_ino)
    if (previous is None or previous["identity"] != identity or
            metadata.st_size < previous["offset"] or
            (metadata.st_size == previous["offset"] and
             metadata.st_mtime_ns != previous["mtime_ns"])):
        previous = {"identity": identity, "mtime_ns": metadata.st_mtime_ns,
                    "offset": 0, "terminal_ms": 0, "activity_ms": 0}
    if metadata.st_size > previous["offset"]:
        try:
            with transcript.open("r", encoding="utf-8", errors="replace") as handle:
                handle.seek(previous["offset"])
                while True:
                    position = handle.tell()
                    line = handle.readline()
                    if not line:
                        break
                    if not line.endswith("\n"):
                        handle.seek(position)
                        break
                    try:
                        event = json.loads(line)
                    except ValueError:
                        continue
                    if not isinstance(event, dict):
                        continue
                    event_ms = event_timestamp_ms(event)
                    if not event_ms:
                        continue
                    event_type = event.get("type")
                    if event_type in ("user", "queue-operation"):
                        previous["activity_ms"] = max(previous["activity_ms"], event_ms)
                    elif event_type == "assistant":
                        message = event.get("message") or {}
                        if not isinstance(message, dict):
                            continue
                        blocks = message.get("content") or []
                        is_final_text = (message.get("stop_reason") == "end_turn" and
                                         isinstance(blocks, list) and
                                         any(isinstance(block, dict) and block.get("type") == "text"
                                             for block in blocks))
                        if is_final_text:
                            previous["terminal_ms"] = max(previous["terminal_ms"], event_ms)
                        else:
                            previous["activity_ms"] = max(previous["activity_ms"], event_ms)
                previous["offset"] = handle.tell()
                previous["mtime_ns"] = metadata.st_mtime_ns
        except OSError:
            return None
        CLAUDE_TERMINAL_CACHE[transcript] = previous
    terminal_ms = previous["terminal_ms"]
    if (terminal_ms > previous["activity_ms"] and
            timestamp - terminal_ms >= CLAUDE_TERMINAL_SETTLE_MS):
        return terminal_ms
    return None


def collect_claude(claude_home, desktop_home, timestamp, prior_revisions=None):
    desktop = {key: session for key, session in desktop_sessions(desktop_home).items() if not session["archived"]}
    tasks = live_claude_sessions(claude_home, desktop, timestamp, prior_revisions or {})
    for session_id, session in desktop.items():
        task = tasks.get("claude-code:" + session_id)
        if task and task["status"] in ("working", "waiting"):
            continue
        signals = session["signals"]
        judged = triage.judge(signals, timestamp)
        if not task:
            if not judged:
                continue
            task = claude_task(session_id, "Claude", session["cwd"], session["title"])
            task.update(status="idle", detail="这一轮已结束 · Claude 桌面 Code")
            if session["local_id"]:
                task["url"] = code_link(session["local_id"])
            tasks[task["id"]] = task
        if signals["failed"]:
            task["status"] = "failed"
        task["answer_revision"] = session["revision"]
        place(task, judged, signals["answered_at"])
    return list(tasks.values())


def claude_task(session_id, source, cwd, title):
    task_id = "claude-code:" + session_id
    title = clean_title(title, "{} · {}".format(source, session_id[:8]))
    family_id, family = (task_id, title) if is_scratch(cwd) else project_family(cwd, source)
    return {"id": task_id, "source": source, "family_id": family_id, "family": family, "title": title}


def live_claude_sessions(claude_home, desktop, timestamp, prior_revisions):
    """Sessions whose process is still open, by task ID."""
    tasks = {}
    for path in (claude_home / "sessions").glob("*.json"):
        data = safe_json(path)
        if not isinstance(data, dict) or not pid_alive(data.get("pid")):
            continue
        session_id = data.get("sessionId")
        if not isinstance(session_id, str) or not session_id:
            continue
        try:
            status_updated_ms = int(data.get("statusUpdatedAt") or 0)
            updated_ms = int(data.get("statusUpdatedAt") or data.get("updatedAt") or 0)
            prompted_ms = int(data.get("promptedAt") or 0)
        except (TypeError, ValueError):
            continue
        if updated_ms <= 0:
            continue
        age = timestamp - updated_ms
        raw_status = data.get("status")
        # A session that asked for something stays blocked until it gets an answer.
        if age > (triage.REQUEST_LIFETIME if raw_status == "waiting" else 24 * 60 * 60 * 1000):
            continue
        if raw_status == "waiting":
            status, detail = "waiting", "在等你"
        elif raw_status == "busy" and age <= CLAUDE_FRESH_SECONDS * 1000:
            status, detail = "working", "正在执行"
        elif raw_status == "idle" and age <= CLAUDE_FRESH_SECONDS * 1000:
            status, detail = "idle", "这一轮已结束"
        else:
            status, detail = "unknown", "会话仍打开，状态较旧"
        entrypoint = data.get("entrypoint")
        source, place_name = (("Claude", "Claude 桌面 Code") if entrypoint == "claude-desktop"
                              else ("Claude Code", "CLI"))
        session = desktop.get(session_id) or {}
        task = claude_task(session_id, source, data.get("cwd"), session.get("title") or data.get("name"))
        task.update(status=status, updated_at=iso_from_ms(updated_ms), detail=detail + " · " + place_name)
        tasks[task["id"]] = task
        if (entrypoint == "claude-desktop" and session.get("local_id") and
                session["local_id"] == data.get("hostSessionId")):
            task["url"] = code_link(session["local_id"])
        transcript = next((claude_home / "projects").glob("*/{}.jsonl".format(session_id)), None)
        terminal_ms = claude_terminal_answer(transcript, timestamp) if transcript else None
        # A desktop Code session can leave its JSON status at busy after its
        # top-level transcript records a finished assistant answer. This
        # terminal event is a second completion signal, never a general file
        # modification time or a subagent's transcript.
        transcript_revision = "transcript:{}".format(terminal_ms) if terminal_ms else None
        if status == "working" and terminal_ms and terminal_ms > status_updated_ms:
            status = "idle"
            task.update(status=status, detail="这一轮已结束 · " + place_name,
                        updated_at=iso_from_ms(terminal_ms), answer_revision=transcript_revision)
        # Preserve the transcript revision when the session JSON eventually
        # catches up; switching to statusUpdatedAt would alert a second time.
        elif status == "idle" and transcript_revision and transcript_revision == prior_revisions.get(task["id"]):
            task["answer_revision"] = transcript_revision
        # updatedAt is not a completion signal. A fresh explicit idle status
        # otherwise keeps the existing stable revision behavior.
        if status == "idle" and status_updated_ms > 0:
            task.setdefault("answer_revision", str(status_updated_ms))
        progress = claude_task_progress(transcript, timestamp) if transcript else None
        if progress:
            task["completed"], task["total"] = progress
            task["detail"] += " · Task 清单进度"
        if status == "working":
            task["lane"] = "running"
        elif status == "waiting":
            place(task, triage.judge({"waiting": triage.waiting(data.get("waitingFor"))}, timestamp))
        elif entrypoint == "cli" and "answer_revision" in task:
            # A terminal leaves no trace of whether its answer was read.
            answered_at = terminal_ms or status_updated_ms
            place(task, triage.judge({"answered_at": answered_at,
                                      "took": answered_at - prompted_ms if prompted_ms else 0}, timestamp))
    return tasks


def codex_library(codex_home):
    """Every top-level Codex conversation that has not been archived."""
    return [{
        "id": "codex:" + thread["id"],
        "source": "Codex",
        "title": clean_title(thread["name"] or thread["title"], "Codex 任务"),
        "project": project_family(thread["cwd"], "")[1] or None,
        "updated_at": iso_from_ms(thread["updated_ms"]),
    } for thread in codex_threads(codex_home)]


def transcript_title(path):
    """The name a session was given; no message text is read."""
    title = None
    try:
        with path.open("r", encoding="utf-8", errors="replace") as handle:
            for line in handle:
                if '-title"' not in line[:200]:
                    continue
                try:
                    event = json.loads(line)
                except ValueError:
                    continue
                title = event.get("customTitle") or event.get("aiTitle") or title
    except OSError:
        return None
    return title


def claude_library(claude_home, desktop_home):
    """Claude Code sessions from the desktop app, then command line ones it does not know."""
    result, known = [], desktop_sessions(desktop_home)
    for session in known.values():
        if session["archived"] or not session["updated_ms"]:
            continue
        cwd = session["cwd"]
        item = {
            "id": "claude-code:" + session["id"],
            "source": "Claude",
            "title": session["title"] or "Claude Code 对话",
            "project": None if is_scratch(cwd) else project_family(cwd, "")[1] or None,
            "updated_at": iso_from_ms(session["updated_ms"]),
        }
        if session["local_id"]:
            item["url"] = code_link(session["local_id"])
        result.append(item)
    for path in (claude_home / "projects").glob("*/*.jsonl"):
        if path.stem in known:
            continue
        try:
            stamp = path.stat().st_mtime_ns
        except OSError:
            continue
        cached = TRANSCRIPT_TITLES.get(path)
        if cached is None or cached[0] != stamp:
            cached = TRANSCRIPT_TITLES[path] = (stamp, transcript_title(path))
        result.append({
            "id": "claude-code:" + path.stem,
            "source": "Claude Code",
            "title": clean_title(cached[1], "Claude Code · " + path.stem[:8]),
            "project": None,
            "updated_at": iso_from_ms(stamp // 1_000_000),
        })
    return result


def validate_web_library(value, timestamp):
    """Titles and links from the sidebar of an open ChatGPT or Claude page."""
    if not isinstance(value, dict) or not isinstance(value.get("items"), list):
        return []
    result = []
    for item in value["items"][:500]:
        event = validate_web_event({**item, "source": value.get("source")}, timestamp) if isinstance(item, dict) else None
        if event:
            result.append({key: event[key] for key in ("id", "source", "title", "url")})
    return result


def validate_web_event(value, timestamp):
    if not isinstance(value, dict):
        return None
    url = value.get("url")
    if not isinstance(url, str) or len(url) > 2048:
        return None
    parsed = urlparse(url)
    source = WEB_HOSTS.get((parsed.hostname or "").lower())
    if parsed.scheme != "https" or source is None or value.get("source") != source:
        return None
    status = value.get("status")
    if status not in STATUSES:
        status = "unknown"
    title = clean_title(value.get("title"), source + " 对话")
    identifier = value.get("id")
    if not isinstance(identifier, str) or not identifier or len(identifier) > 512:
        identifier = parsed.path or "/"
    result = {
        "id": "web:{}:{}".format(source.lower(), identifier),
        "source": source,
        "family_id": "web:" + source.lower(),
        "family": source + " 网页",
        "title": title,
        "status": status,
        "updated_at": iso_from_ms(timestamp),
        "detail": "已打开标签页 · 浏览器观察",
        "url": url,
        "seen_ms": timestamp,
    }
    revision = value.get("answer_revision")
    if revision is not None:
        # A content script sends this only after seeing a response end. It is
        # stable across heartbeats, unlike updated_at and observed_at.
        if (not isinstance(revision, str) or
                not re.fullmatch(r"[1-9][0-9]{0,15}", revision) or
                int(revision) > timestamp):
            return None
        result["answer_revision"] = revision
        result["answer_seen"] = value.get("answer_seen") is True
    return result


def atomic_json(path, value):
    path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    fd, temporary = tempfile.mkstemp(prefix=".agent-pet-", suffix=".json", dir=str(path.parent))
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as handle:
            json.dump(value, handle, ensure_ascii=False, separators=(",", ":"))
            handle.write("\n")
        replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def replace(source, target):
    """Windows refuses while another program, such as a virus scanner, has the target open for a moment."""
    for _ in range(20):
        try:
            return os.replace(source, target)
        except PermissionError:
            time.sleep(0.05)
    os.replace(source, target)


class Collector:
    def __init__(self, home=None, codex_home=None, claude_home=None, desktop_home=None):
        user_home = Path.home()
        self.home = Path(home or os.environ.get("AGENT_PET_HOME") or user_home / ".agent-pet")
        self.codex_home = Path(codex_home or os.environ.get("AGENT_PET_CODEX_HOME") or user_home / ".codex")
        self.claude_home = Path(claude_home or os.environ.get("AGENT_PET_CLAUDE_HOME") or user_home / ".claude")
        self.chosen_desktop_home = desktop_home or os.environ.get("AGENT_PET_CLAUDE_DESKTOP_HOME")
        self.topic_labels = TopicLabels(self.home)
        self.browser = {}
        self.lock = threading.Lock()
        saved = safe_json(self.home / "web-conversations.json")
        self.web_library = saved if isinstance(saved, dict) else {}
        self.library_written = None

    @property
    def desktop_home(self):
        if self.chosen_desktop_home:
            return Path(self.chosen_desktop_home)
        return windows.claude_desktop_home() if os.name == "nt" else Path.home() / "Library/Application Support/Claude"

    def receive(self, value):
        event = validate_web_event(value, now_ms())
        if event is None:
            return False
        with self.lock:
            self.browser[event["id"]] = event
        return True

    def receive_library(self, value):
        items = validate_web_library(value, now_ms())
        if not items:
            return False
        with self.lock:
            before = dict(self.web_library)
            self.web_library.update({item["id"]: item for item in items})
            if self.web_library != before:
                atomic_json(self.home / "web-conversations.json", self.web_library)
        return True

    def write_library(self):
        """Every conversation this computer knows about, for the panel's search."""
        with self.lock:
            web = list(self.web_library.values())
        conversations = codex_library(self.codex_home) + claude_library(self.claude_home, self.desktop_home)
        conversations.sort(key=lambda item: item["updated_at"], reverse=True)
        conversations += web
        if conversations != self.library_written:
            atomic_json(self.home / "conversations.json", {"conversations": conversations})
            self.library_written = conversations
        return conversations

    def snapshot(self):
        timestamp = now_ms()
        tasks = collect_codex(self.codex_home, timestamp)
        previous = safe_json(self.home / "tasks.json")
        prior_revisions = {}
        if isinstance(previous, dict) and isinstance(previous.get("tasks"), list):
            prior_revisions = {
                task["id"]: task["answer_revision"]
                for task in previous["tasks"]
                if isinstance(task, dict) and
                isinstance(task.get("id"), str) and task["id"].startswith("claude-code:") and
                isinstance(task.get("answer_revision"), str)
            }
        tasks.extend(collect_claude(self.claude_home, self.desktop_home, timestamp, prior_revisions))
        with self.lock:
            for key, event in list(self.browser.items()):
                age = timestamp - event["seen_ms"]
                if age > WEB_DROP_SECONDS * 1000:
                    del self.browser[key]
                    continue
                task = {k: v for k, v in event.items() if k not in ("seen_ms", "answer_seen")}
                if age > WEB_LIVE_SECONDS * 1000:
                    task["status"] = "unknown"
                    task["detail"] = "标签页最近未回报"
                if task["status"] == "working":
                    task["lane"] = "running"
                else:
                    answered_at = int(event.get("answer_revision") or 0)
                    place(task, triage.judge({
                        "waiting": triage.waiting("permission prompt") if task["status"] == "waiting" else None,
                        "answered_at": answered_at,
                        "opened": event.get("answer_seen"),
                    }, timestamp), answered_at)
                tasks.append(task)
        order = {"working": 0, "waiting": 1, "failed": 2, "unknown": 3, "idle": 4, "done": 5}
        tasks.sort(key=lambda task: (order.get(task["status"], 6), task["family"], task["title"]))
        # Without a labeler there is no reason to look at any prompt.
        contexts = topic_contexts(tasks, self.codex_home, self.claude_home) if self.topic_labels.available else {}
        self.topic_labels.attach(tasks, contexts)
        result = {"generated_at": iso_from_ms(timestamp), "tasks": tasks}
        atomic_json(self.home / "tasks.json", result)
        return result


def make_handler(collector):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, fmt, *args):
            return

        def permitted_origin(self):
            origin = self.headers.get("Origin")
            return origin is None or origin.startswith(("chrome-extension://", "edge-extension://"))

        def send_headers(self, status):
            self.send_response(status)
            origin = self.headers.get("Origin")
            if origin and self.permitted_origin():
                self.send_header("Access-Control-Allow-Origin", origin)
                self.send_header("Vary", "Origin")
                self.send_header("Access-Control-Allow-Methods", "POST, OPTIONS")
                self.send_header("Access-Control-Allow-Headers", "Content-Type")
            self.send_header("Content-Type", "application/json")
            self.end_headers()

        def do_OPTIONS(self):
            self.send_headers(204 if self.permitted_origin() else 403)

        def do_POST(self):
            receivers = {"/event": collector.receive, "/library": collector.receive_library}
            if self.path not in receivers or not self.permitted_origin():
                self.send_headers(403)
                return
            try:
                length = int(self.headers.get("Content-Length", "0"))
                if not 0 < length <= (65536 if self.path == "/event" else 1_000_000):
                    raise ValueError("length")
                payload = json.loads(self.rfile.read(length))
            except (ValueError, UnicodeError):
                self.send_headers(400)
                return
            self.send_headers(204 if receivers[self.path](payload) else 400)

    return Handler


class LoopbackServer(ThreadingHTTPServer):
    daemon_threads = True
    # Windows would let a second collector share the port and take half of the reports.
    allow_reuse_address = os.name != "nt"


def serve(collector):
    """Listen for the browser companion. None while something else has the port."""
    try:
        server = LoopbackServer(("127.0.0.1", PORT), make_handler(collector))
    except OSError:
        return None
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server


def is_orphan(parent_pid):
    if not parent_pid:
        return False
    # On Windows a process keeps naming its first parent, even after that has ended.
    return not pid_alive(parent_pid) if os.name == "nt" else os.getppid() != parent_pid


def main():
    parser = argparse.ArgumentParser(description="Local task feed for Agent Pet")
    parser.add_argument("--once", action="store_true", help="write one snapshot and exit")
    parser.add_argument("--parent-pid", type=int, help="exit if the owning app exits")
    args = parser.parse_args()
    collector = Collector()
    if args.once:
        collector.snapshot()
        collector.write_library()
        return
    server = None
    polls = 0
    try:
        while not is_orphan(args.parent_pid):
            # This computer's own conversations do not depend on the port, so carry on without it.
            if server is None and polls % LIBRARY_POLLS == 0:
                server = serve(collector)
            collector.snapshot()
            if polls % LIBRARY_POLLS == 0:
                collector.write_library()
            polls += 1
            time.sleep(POLL_SECONDS)
    except KeyboardInterrupt:
        pass
    finally:
        if server:
            server.shutdown()
            server.server_close()


if __name__ == "__main__":
    main()
