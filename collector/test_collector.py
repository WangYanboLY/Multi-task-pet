import json
from http.client import HTTPConnection
from http.server import ThreadingHTTPServer
import os
from pathlib import Path
import sqlite3
import tempfile
import threading
import time
import unittest

from collector import Collector, claude_task_progress, claude_terminal_answer, collect_claude, collect_codex, make_handler, now_ms, scheduled_codex_task_ids, validate_web_event, validate_web_library


class CollectorTests(unittest.TestCase):
    def test_scheduled_codex_target_is_tagged_without_hiding_task(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            home = root / "codex"
            home.mkdir()
            target = "11111111-1111-1111-1111-111111111111"
            ordinary = "22222222-2222-2222-2222-222222222222"
            automation = home / "automations" / "heartbeat"
            automation.mkdir(parents=True)
            (automation / "automation.toml").write_text(
                'kind = "heartbeat"\ntarget_thread_id = "{}"\n'.format(target))
            cron = home / "automations" / "cron"
            cron.mkdir()
            (cron / "automation.toml").write_text('kind = "cron"\nname = "Ordinary task"\n')

            state = sqlite3.connect(home / "state_5.sqlite")
            state.execute("CREATE TABLE threads (id TEXT, cwd TEXT, title TEXT, name TEXT, agent_nickname TEXT, agent_path TEXT, updated_at INTEGER, updated_at_ms INTEGER, recency_at_ms INTEGER, archived INTEGER)")
            state.execute("CREATE TABLE thread_spawn_edges (parent_thread_id TEXT, child_thread_id TEXT)")
            history = sqlite3.connect(home / "thread_history_1.sqlite")
            history.execute("CREATE TABLE thread_turns (thread_id TEXT, status TEXT, started_at INTEGER, completed_at INTEGER, rollout_ordinal INTEGER)")
            current = now_ms()
            for identifier in (target, ordinary):
                state.execute("INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?,?)",
                              (identifier, directory, "Ordinary task", None, None, None,
                               current // 1000, current, current, 0))
                history.execute("INSERT INTO thread_turns VALUES (?,?,?,?,?)",
                                (identifier, "failed", (current - 1000) // 1000, None, 1))
            state.commit()
            history.commit()
            state.close()
            history.close()

            self.assertEqual(scheduled_codex_task_ids(home), {"codex:" + target})
            snapshot = Collector(home=root / "out", codex_home=home,
                                 claude_home=root / "claude", desktop_home=root / "desktop").snapshot()
            self.assertEqual(snapshot["scheduled_task_ids"], ["codex:" + target])
            self.assertEqual({task["id"] for task in snapshot["tasks"]},
                             {"codex:" + target, "codex:" + ordinary})

    def test_codex_requires_fresh_turn_and_thread(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory)
            state = sqlite3.connect(home / "state_5.sqlite")
            state.execute("CREATE TABLE threads (id TEXT, cwd TEXT, title TEXT, name TEXT, agent_nickname TEXT, agent_path TEXT, updated_at INTEGER, updated_at_ms INTEGER, recency_at_ms INTEGER, archived INTEGER)")
            state.execute("CREATE TABLE thread_spawn_edges (parent_thread_id TEXT, child_thread_id TEXT)")
            history = sqlite3.connect(home / "thread_history_1.sqlite")
            history.execute("CREATE TABLE thread_turns (thread_id TEXT, status TEXT, started_at INTEGER, completed_at INTEGER, rollout_ordinal INTEGER)")
            current = now_ms()
            for identifier, started in (("fresh", current - 20_000), ("stale", current - 7 * 86400_000)):
                state.execute("INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?,?)", (identifier, directory, identifier, None, None, None, current // 1000, current, current, 0))
                history.execute("INSERT INTO thread_turns VALUES (?,?,?,?,?)", (identifier, "inProgress", started // 1000, None, 1))
            state.commit()
            history.commit()
            state.close()
            history.close()
            tasks = collect_codex(home, current)
            self.assertEqual([task["id"] for task in tasks], ["codex:fresh"])
            self.assertEqual(tasks[0]["status"], "working")

    def test_codex_revision_requires_completed_turn_and_ignores_metadata_touch(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory)
            state = sqlite3.connect(home / "state_5.sqlite")
            state.execute("CREATE TABLE threads (id TEXT, cwd TEXT, title TEXT, name TEXT, agent_nickname TEXT, agent_path TEXT, updated_at INTEGER, updated_at_ms INTEGER, recency_at_ms INTEGER, archived INTEGER)")
            state.execute("CREATE TABLE thread_spawn_edges (parent_thread_id TEXT, child_thread_id TEXT)")
            history = sqlite3.connect(home / "thread_history_1.sqlite")
            history.execute("CREATE TABLE thread_turns (thread_id TEXT, status TEXT, started_at INTEGER, completed_at INTEGER, rollout_ordinal INTEGER)")
            current = now_ms()
            for identifier, turn_status in (("complete", "completed"), ("interrupted", "interrupted"), ("failed", "failed")):
                state.execute("INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?,?)", (identifier, directory, identifier, None, None, None, current // 1000, current, current, 0))
                history.execute("INSERT INTO thread_turns VALUES (?,?,?,?,?)", (identifier, turn_status, (current - 20_000) // 1000, current // 1000 if turn_status == "completed" else None, 3))
            state.commit()
            history.commit()
            by_id = {item["id"]: item for item in collect_codex(home, current)}
            self.assertEqual(by_id["codex:complete"]["answer_revision"], "3:{}".format(current // 1000))
            self.assertNotIn("answer_revision", by_id["codex:interrupted"])
            self.assertNotIn("answer_revision", by_id["codex:failed"])

            state.execute("UPDATE threads SET updated_at_ms = ? WHERE id = ?", (current + 1000, "complete"))
            state.commit()
            touched = {item["id"]: item for item in collect_codex(home, current + 1000)}
            self.assertEqual(touched["codex:complete"]["answer_revision"], by_id["codex:complete"]["answer_revision"])
            history.execute("INSERT INTO thread_turns VALUES (?,?,?,?,?)", ("complete", "completed", current // 1000, current // 1000 + 2, 4))
            history.commit()
            newer = {item["id"]: item for item in collect_codex(home, current + 2000)}
            self.assertEqual(newer["codex:complete"]["answer_revision"], "4:{}".format(current // 1000 + 2))
            state.close()
            history.close()

    def test_codex_omits_subagents_before_limits_and_exports_old_child_ids(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            home = root / "codex"
            home.mkdir()
            state = sqlite3.connect(home / "state_5.sqlite")
            state.execute("CREATE TABLE threads (id TEXT, cwd TEXT, title TEXT, name TEXT, agent_nickname TEXT, agent_path TEXT, updated_at INTEGER, updated_at_ms INTEGER, recency_at_ms INTEGER, archived INTEGER)")
            state.execute("CREATE TABLE thread_spawn_edges (parent_thread_id TEXT, child_thread_id TEXT)")
            history = sqlite3.connect(home / "thread_history_1.sqlite")
            history.execute("CREATE TABLE thread_turns (thread_id TEXT, status TEXT, started_at INTEGER, completed_at INTEGER, rollout_ordinal INTEGER)")
            current = now_ms()

            def add_thread(identifier, updated, title, agent_path=None, edge=False, with_turn=True):
                state.execute("INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?,?)",
                              (identifier, directory, title, None, None, agent_path,
                               updated // 1000, updated, updated, 0))
                if edge:
                    state.execute("INSERT INTO thread_spawn_edges VALUES (?,?)", ("top-0", identifier))
                if with_turn:
                    history.execute("INSERT INTO thread_turns VALUES (?,?,?,?,?)",
                                    (identifier, "completed", (updated - 1000) // 1000,
                                     updated // 1000, 1))

            # More than the SQL row limit are newer child threads. The two
            # independent child signals are both represented, including a
            # child with a normal-looking title.
            for index in range(360):
                identifier = "child-{}".format(index)
                add_thread(identifier, current - (index + 1) * 1000,
                           "Named task" if index == 0 else None,
                           agent_path="/root/child" if index % 2 else None,
                           edge=index % 2 == 0)
            for index in range(10):
                add_thread("top-{}".format(index), current - 600_000 - index * 1000,
                           None if index == 0 else "Top task {}".format(index))
            add_thread("old-child", current - 2 * 86400_000, "Older child",
                       agent_path="/root/old", with_turn=False)
            state.commit()
            history.commit()
            state.close()
            history.close()

            ignored = set()
            tasks = collect_codex(home, current, ignored)
            self.assertEqual([item["id"] for item in tasks],
                             ["codex:top-{}".format(index) for index in range(8)])
            self.assertEqual(tasks[0]["title"], "Codex 任务")
            self.assertEqual(len(ignored), 361)
            self.assertIn("codex:child-0", ignored)
            self.assertIn("codex:child-1", ignored)
            self.assertIn("codex:old-child", ignored)

            snapshot = Collector(home=root / "out", codex_home=home,
                                 claude_home=root / "claude", desktop_home=root / "desktop").snapshot()
            self.assertEqual(snapshot["ignored_task_ids"], sorted(ignored))
            self.assertEqual(json.loads((root / "out" / "tasks.json").read_text())["ignored_task_ids"],
                             sorted(ignored))

    def test_claude_uses_live_pid_and_does_not_call_idle_complete(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            sessions = root / "claude" / "sessions"
            sessions.mkdir(parents=True)
            timestamp = now_ms()
            (sessions / "current.json").write_text(json.dumps({
                "pid": os.getpid(), "sessionId": "live", "cwd": directory,
                "entrypoint": "cli", "status": "idle", "statusUpdatedAt": timestamp,
            }))
            (sessions / "desktop.json").write_text(json.dumps({
                "pid": os.getpid(), "sessionId": "desktop", "cwd": directory,
                "entrypoint": "claude-desktop", "status": "busy", "statusUpdatedAt": timestamp,
            }))
            child_dir = root / "claude" / "projects" / "work" / "live" / "subagents"
            child_dir.mkdir(parents=True)
            (child_dir / "agent-child.meta.json").write_text(json.dumps({"description": "Child work"}))
            (child_dir / "agent-child.jsonl").write_text("{}\n")
            tasks = collect_claude(root / "claude", root / "desktop", timestamp)
            self.assertEqual(len(tasks), 2)
            self.assertTrue(all(not task["id"].startswith("claude-agent:") for task in tasks))
            by_id = {task["id"]: task for task in tasks}
            self.assertEqual(by_id["claude-code:live"]["source"], "Claude Code")
            self.assertEqual(by_id["claude-code:live"]["status"], "idle")
            self.assertIn("这一轮已结束", by_id["claude-code:live"]["detail"])
            self.assertEqual(by_id["claude-code:live"]["answer_revision"], str(timestamp))
            self.assertEqual(by_id["claude-code:desktop"]["source"], "Claude")
            self.assertEqual(by_id["claude-code:desktop"]["status"], "working")
            self.assertNotIn("answer_revision", by_id["claude-code:desktop"])

    def test_claude_scratch_folder_is_not_shown_as_a_project(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory) / "claude"
            (home / "sessions").mkdir(parents=True)
            current = now_ms()
            scratch = "/Users/x/Library/Application Support/Claude/scratch-workspaces/a/b/scratch-2026-12-24-bf90d0"
            for name, cwd, title in (("one", scratch, "Compare flights"), ("two", "/Users/x/thesis", "Fix chapter 2")):
                (home / "sessions" / (name + ".json")).write_text(json.dumps({
                    "pid": os.getpid(), "sessionId": name, "cwd": cwd, "name": title, "status": "idle",
                    "entrypoint": "claude-desktop", "statusUpdatedAt": current, "updatedAt": current}))
            tasks = {task["title"]: task for task in collect_claude(home, Path(directory) / "desktop", current)}
            chat, project = tasks["Compare flights"], tasks["Fix chapter 2"]
            self.assertEqual((chat["family_id"], chat["family"]), (chat["id"], "Compare flights"))
            self.assertEqual(project["family"], "thesis")

    def test_library_lists_every_open_conversation_once(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            codex, claude, desktop = root / "codex", root / "claude", root / "desktop"
            codex.mkdir()
            state = sqlite3.connect(codex / "state_5.sqlite")
            state.execute("CREATE TABLE threads (id TEXT, cwd TEXT, title TEXT, name TEXT, agent_path TEXT, updated_at INTEGER, updated_at_ms INTEGER, archived INTEGER)")
            state.execute("CREATE TABLE thread_spawn_edges (parent_thread_id TEXT, child_thread_id TEXT)")
            for identifier, agent, archived in (("old", None, 0), ("child", None, 0), ("agent", "/root/x", 0), ("gone", None, 1)):
                state.execute("INSERT INTO threads VALUES (?,?,?,?,?,?,?,?)", (identifier, "/Users/x/thesis", "Title " + identifier, None, agent, 1, 1000, archived))
            state.execute("INSERT INTO thread_spawn_edges VALUES ('old', 'child')")
            state.commit()
            state.close()
            records = desktop / "claude-code-sessions" / "a" / "b"
            records.mkdir(parents=True)
            scratch = "/Users/x/Library/Application Support/Claude/scratch-workspaces/a/b/scratch-1"
            for name, cwd, archived in (("kept", scratch, False), ("hidden", "/Users/x/work", True)):
                (records / ("local_" + name + ".json")).write_text(json.dumps({
                    "sessionId": "local_" + name, "cliSessionId": name, "title": "Chat " + name,
                    "cwd": cwd, "lastActivityAt": 2000, "isArchived": archived}))
            projects = claude / "projects" / "work"
            projects.mkdir(parents=True)
            for name in ("kept", "hidden"):
                (projects / (name + ".jsonl")).write_text("{}\n")
            (projects / "terminal.jsonl").write_text(json.dumps({"type": "custom-title", "customTitle": "From the terminal"}) + "\n")
            collector = Collector(home=root / "out", codex_home=codex, claude_home=claude, desktop_home=desktop)
            collector.receive_library({"source": "ChatGPT", "items": [{"id": "abcdef", "title": "Trip", "url": "https://chatgpt.com/c/abcdef"}]})
            found = {item["title"]: item for item in collector.write_library()}
            self.assertEqual(set(found), {"Title old", "Chat kept", "From the terminal", "Trip"})
            self.assertIsNone(found["Chat kept"]["project"])
            self.assertEqual(found["Title old"]["project"], "thesis")
            self.assertEqual(found["Chat kept"]["url"], "claude://code/continue?session=local_kept")
            saved = json.loads((root / "out" / "conversations.json").read_text())["conversations"]
            self.assertEqual(len(saved), 4)

    def test_web_library_rejects_links_to_other_sites(self):
        items = [{"id": "abcdef", "title": "Trip", "url": "https://chatgpt.com/c/abcdef"},
                 {"id": "ghijkl", "title": "Phish", "url": "https://example.com/c/ghijkl"}, "junk"]
        kept = validate_web_library({"source": "ChatGPT", "items": items}, now_ms())
        self.assertEqual([item["title"] for item in kept], ["Trip"])

    def test_claude_desktop_code_links_only_matched_unarchived_local_sessions(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            sessions = root / "claude" / "sessions"
            desktop = root / "desktop" / "claude-code-sessions" / "project" / "sessions"
            sessions.mkdir(parents=True)
            desktop.mkdir(parents=True)
            timestamp = now_ms()
            for identifier, entrypoint in (
                ("linked", "claude-desktop"),
                ("archived", "claude-desktop"),
                ("invalid", "claude-desktop"),
                ("unmatched", "claude-desktop"),
                ("mismatched", "claude-desktop"),
                ("cli", "cli"),
            ):
                session = {
                    "pid": os.getpid(), "sessionId": identifier, "cwd": directory,
                    "entrypoint": entrypoint, "status": "idle", "statusUpdatedAt": timestamp,
                }
                if identifier not in ("unmatched", "mismatched"):
                    session["hostSessionId"] = "local_" + {
                        "linked": "11111111-1111-1111-1111-111111111111",
                        "archived": "22222222-2222-2222-2222-222222222222",
                        "invalid": "not-a-uuid",
                        "cli": "33333333-3333-3333-3333-333333333333",
                    }[identifier]
                if identifier == "mismatched":
                    session["hostSessionId"] = "local_44444444-4444-4444-4444-444444444444"
                (sessions / (identifier + ".json")).write_text(json.dumps(session))
            local_ids = {
                "linked": "local_11111111-1111-1111-1111-111111111111",
                "archived": "local_22222222-2222-2222-2222-222222222222",
                "invalid": "local_not-a-uuid",
                "mismatched": "local_55555555-5555-5555-5555-555555555555",
                "cli": "local_33333333-3333-3333-3333-333333333333",
            }
            for identifier, local_id in local_ids.items():
                (desktop / (local_id + ".json")).write_text(json.dumps({
                    "sessionId": local_id, "cliSessionId": identifier,
                    "title": "Desktop title " + identifier,
                    "isArchived": identifier == "archived",
                }))

            tasks = collect_claude(root / "claude", root / "desktop", timestamp)
            by_id = {task["id"]: task for task in tasks}
            linked = by_id["claude-code:linked"]
            self.assertEqual(linked["title"], "Desktop title linked")
            self.assertEqual(linked["url"],
                             "claude://code/continue?session=local_11111111-1111-1111-1111-111111111111")
            for identifier in ("archived", "invalid", "unmatched", "mismatched", "cli"):
                self.assertNotIn("url", by_id["claude-code:" + identifier])

    def test_claude_revision_requires_explicit_fresh_idle_status_time(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            sessions = root / "claude" / "sessions"
            sessions.mkdir(parents=True)
            timestamp = now_ms()
            for identifier, status_time, update_time in (
                ("fresh", timestamp - 1000, timestamp),
                ("fallback", None, timestamp),
                ("stale", timestamp - 7 * 60 * 60 * 1000, timestamp),
            ):
                data = {"pid": os.getpid(), "sessionId": identifier, "cwd": directory,
                        "entrypoint": "cli", "status": "idle", "updatedAt": update_time}
                if status_time is not None:
                    data["statusUpdatedAt"] = status_time
                (sessions / (identifier + ".json")).write_text(json.dumps(data))
            by_id = {item["id"]: item for item in collect_claude(root / "claude", root / "desktop", timestamp)}
            self.assertEqual(by_id["claude-code:fresh"]["answer_revision"], str(timestamp - 1000))
            self.assertNotIn("answer_revision", by_id["claude-code:fallback"])
            self.assertNotIn("answer_revision", by_id["claude-code:stale"])

    def test_desktop_code_finished_transcript_survives_late_idle_metadata(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            sessions = root / "claude" / "sessions"
            projects = root / "claude" / "projects" / "work"
            sessions.mkdir(parents=True)
            projects.mkdir(parents=True)
            current = now_ms()
            status_time = current - 30_000
            finished_at = current - 10_000

            def event(kind, when, stop=None, blocks=None):
                from datetime import datetime, timezone
                value = {"type": kind, "timestamp": datetime.fromtimestamp(when / 1000, timezone.utc).isoformat()}
                if kind in ("user", "assistant"):
                    value["message"] = {"role": kind, "content": [{"type": block} for block in (blocks or [])]}
                    if stop:
                        value["message"]["stop_reason"] = stop
                return json.dumps(value) + "\n"

            session = {"pid": os.getpid(), "sessionId": "desktop-late", "cwd": directory,
                       "entrypoint": "claude-desktop", "status": "busy", "statusUpdatedAt": status_time}
            (sessions / "desktop-late.json").write_text(json.dumps(session))
            transcript = projects / "desktop-late.jsonl"
            transcript.write_text(event("user", current - 20_000, blocks=["text"]) +
                                  event("assistant", finished_at - 50, "end_turn", ["thinking"]) +
                                  event("assistant", finished_at, "end_turn", ["text"]) +
                                  event("system", finished_at + 500))

            collector = Collector(home=root / "out", codex_home=root / "codex",
                                  claude_home=root / "claude", desktop_home=root / "desktop")
            first = collector.snapshot()["tasks"][0]
            self.assertEqual(first["status"], "idle")
            self.assertEqual(first["answer_revision"], "transcript:{}".format(finished_at))
            self.assertEqual(collector.snapshot()["tasks"][0]["answer_revision"], first["answer_revision"])

            session.update(status="idle", statusUpdatedAt=now_ms())
            (sessions / "desktop-late.json").write_text(json.dumps(session))
            caught_up = collector.snapshot()["tasks"][0]
            self.assertEqual(caught_up["status"], "idle")
            self.assertEqual(caught_up["answer_revision"], first["answer_revision"])

    def test_desktop_code_transcript_new_activity_blocks_stale_completion(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            sessions = root / "claude" / "sessions"
            projects = root / "claude" / "projects" / "work"
            sessions.mkdir(parents=True)
            projects.mkdir(parents=True)
            current = now_ms()
            (sessions / "desktop-active.json").write_text(json.dumps({
                "pid": os.getpid(), "sessionId": "desktop-active", "cwd": directory,
                "entrypoint": "claude-desktop", "status": "busy", "statusUpdatedAt": current - 40_000,
            }))

            def event(kind, when, stop=None, blocks=None):
                from datetime import datetime, timezone
                value = {"type": kind, "timestamp": datetime.fromtimestamp(when / 1000, timezone.utc).isoformat()}
                if kind in ("user", "assistant"):
                    value["message"] = {"role": kind, "content": [{"type": block} for block in (blocks or [])]}
                    if stop:
                        value["message"]["stop_reason"] = stop
                return json.dumps(value) + "\n"

            transcript = projects / "desktop-active.jsonl"
            transcript.write_text(event("user", current - 30_000, blocks=["text"]) +
                                  event("assistant", current - 20_000, "end_turn", ["text"]) +
                                  event("queue-operation", current - 15_000) +
                                  event("user", current - 14_000, blocks=["text"]) +
                                  event("assistant", current - 12_000, "tool_use", ["tool_use"]) +
                                  event("user", current - 10_000, blocks=["tool_result"]))
            task = collect_claude(root / "claude", root / "desktop", current)[0]
            self.assertEqual(task["status"], "working")
            self.assertNotIn("answer_revision", task)

            with transcript.open("a") as handle:
                handle.write(event("assistant", current - 5_000, "end_turn", ["text"]))
            task = collect_claude(root / "claude", root / "desktop", current)[0]
            self.assertEqual(task["status"], "idle")
            self.assertEqual(task["answer_revision"], "transcript:{}".format(current - 5_000))

            with transcript.open("a") as handle:
                handle.write(event("queue-operation", current - 4_000))
            task = collect_claude(root / "claude", root / "desktop", current)[0]
            self.assertEqual(task["status"], "working")
            self.assertNotIn("answer_revision", task)

    def test_claude_terminal_incremental_partial_line_and_truncation(self):
        with tempfile.TemporaryDirectory() as directory:
            transcript = Path(directory) / "conversation.jsonl"
            current = now_ms()
            from datetime import datetime, timezone
            finished_at = current - 5000
            final_event = json.dumps({
                "type": "assistant",
                "timestamp": datetime.fromtimestamp(finished_at / 1000, timezone.utc).isoformat(),
                "message": {"role": "assistant", "stop_reason": "end_turn",
                            "content": [{"type": "text"}]},
            })
            transcript.write_text(final_event)
            self.assertIsNone(claude_terminal_answer(transcript, current))
            with transcript.open("a") as handle:
                handle.write("\n")
            self.assertEqual(claude_terminal_answer(transcript, current), finished_at)
            self.assertEqual(claude_terminal_answer(transcript, current), finished_at)

            transcript.write_text("{}\n")
            self.assertIsNone(claude_terminal_answer(transcript, current))

    def test_web_events_validate_origin_data_and_expire(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            collector = Collector(home=root / "out", codex_home=root / "codex", claude_home=root / "claude", desktop_home=root / "desktop")
            event = {"source": "ChatGPT", "id": "conversation-1", "url": "https://chatgpt.com/c/1", "title": "A task", "status": "working"}
            self.assertIsNone(validate_web_event({**event, "url": "https://attacker.test/c/1"}, now_ms()))
            self.assertFalse(collector.receive({**event, "source": "Claude"}))
            self.assertTrue(collector.receive(event))
            self.assertEqual(collector.snapshot()["tasks"][0]["status"], "working")
            for value in collector.browser.values():
                value["seen_ms"] = now_ms() - 40_000
            self.assertEqual(collector.snapshot()["tasks"][0]["status"], "unknown")
            self.assertTrue((root / "out" / "tasks.json").is_file())

    def test_web_answer_revision_survives_heartbeats_without_false_changes(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            collector = Collector(home=root / "out", codex_home=root / "codex", claude_home=root / "claude", desktop_home=root / "desktop")
            event = {"source": "ChatGPT", "id": "conversation-1", "url": "https://chatgpt.com/c/1",
                     "title": "A task", "status": "idle", "answer_revision": str(now_ms() - 1000)}
            self.assertTrue(collector.receive(event))
            first = collector.snapshot()["tasks"][0]["answer_revision"]
            self.assertTrue(collector.receive(event))
            self.assertEqual(collector.snapshot()["tasks"][0]["answer_revision"], first)
            self.assertFalse(collector.receive({**event, "answer_revision": "not-a-revision"}))
            self.assertFalse(collector.receive({**event, "answer_revision": str(now_ms() + 60_000)}))
            self.assertTrue(collector.receive({**event, "answer_revision": str(now_ms())}))
            self.assertNotEqual(collector.snapshot()["tasks"][0]["answer_revision"], first)

    def test_claude_progress_counts_explicit_tasks_only(self):
        with tempfile.TemporaryDirectory() as directory:
            transcript = Path(directory) / "session.jsonl"
            stamp = "2026-09-22T20:00:00Z"
            events = [
                {"timestamp": stamp, "message": {"content": [{"name": "TaskCreate", "id": "a"}]}},
                {"timestamp": stamp, "message": {"content": [{"type": "tool_result", "tool_use_id": "a", "content": "Task #1 created"}]}},
                {"timestamp": stamp, "message": {"content": [{"name": "TaskCreate", "id": "b"}]}},
                {"timestamp": stamp, "message": {"content": [{"type": "tool_result", "tool_use_id": "b", "content": "Task #2 created"}]}},
                {"timestamp": stamp, "message": {"content": [{"name": "TaskUpdate", "input": {"taskId": "1", "status": "completed"}}]}},
            ]
            transcript.write_text("".join(json.dumps(event) + "\n" for event in events))
            current = int(time.mktime(time.strptime("2026-09-22T20:01:00Z", "%Y-%m-%dT%H:%M:%SZ")) * 1000)
            self.assertEqual(claude_task_progress(transcript, current), (1, 2))
            with transcript.open("a") as handle:
                handle.write(json.dumps({"timestamp": stamp, "message": {"content": [{"name": "TaskUpdate", "input": {"taskId": "2", "status": "completed"}}]}}) + "\n")
            self.assertEqual(claude_task_progress(transcript, current), (2, 2))

    def test_browser_bridge_accepts_extension_and_rejects_web_page(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            collector = Collector(home=root / "out", codex_home=root / "codex", claude_home=root / "claude", desktop_home=root / "desktop")
            server = ThreadingHTTPServer(("127.0.0.1", 0), make_handler(collector))
            worker = threading.Thread(target=server.serve_forever, daemon=True)
            worker.start()
            try:
                event = {"source": "Claude", "id": "conversation-1", "url": "https://claude.ai/chat/1", "title": "A task", "status": "working"}
                connection = HTTPConnection("127.0.0.1", server.server_port)
                connection.request("POST", "/event", json.dumps(event), {"Content-Type": "application/json", "Origin": "https://claude.ai"})
                self.assertEqual(connection.getresponse().status, 403)
                connection.close()
                connection = HTTPConnection("127.0.0.1", server.server_port)
                connection.request("POST", "/event", json.dumps(event), {"Content-Type": "application/json", "Origin": "chrome-extension://test"})
                self.assertEqual(connection.getresponse().status, 204)
                connection.close()
                self.assertEqual(collector.snapshot()["tasks"][0]["source"], "Claude")
            finally:
                server.shutdown()
                server.server_close()


if __name__ == "__main__":
    unittest.main()
