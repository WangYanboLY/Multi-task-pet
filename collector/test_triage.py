import json
import os
from pathlib import Path
import sqlite3
import tempfile
import unittest

from collector import collect_claude, collect_codex, codex_library, now_ms
from triage import HOUR, codex_request, judge, trailing_question

NOW = 1_800_000_000_000


class JudgeTests(unittest.TestCase):
    def lane(self, hours_ago=1, **signals):
        judged = judge({"answered_at": NOW - hours_ago * HOUR, **signals}, NOW)
        return judged and judged[0]

    def test_an_unopened_result_waits_for_two_days(self):
        self.assertEqual(self.lane(47), "answers")
        self.assertIsNone(self.lane(49))
        self.assertIsNone(self.lane(1, opened=True))

    def test_a_request_waits_for_a_week_even_after_it_was_opened(self):
        for signal in ("needs", "failed"):
            self.assertEqual(self.lane(6 * 24, opened=True, **{signal: "等你"}), "attention")
            self.assertIsNone(self.lane(8 * 24, **{signal: "等你"}))

    def test_a_guess_is_dropped_once_the_answer_was_opened(self):
        for signal in ({"asks": "问你：继续吗？"}, {"unfinished": True}):
            self.assertEqual(self.lane(**signal), "attention")
            self.assertIsNone(self.lane(opened=True, **signal))

    def test_a_reply_or_an_automatic_start_ends_the_wait(self):
        self.assertIsNone(self.lane(needs="等你", replied_at=NOW))
        self.assertIsNone(self.lane(needs="等你", automatic=True))

    def test_a_blocked_session_always_counts(self):
        self.assertEqual(judge({"waiting": "在等你批准"}, NOW), ("attention", "在等你批准"))

    def test_nothing_is_claimed_without_an_answer(self):
        self.assertIsNone(judge({}, NOW))

    def test_the_reason_says_how_long_it_ran(self):
        self.assertEqual(judge({"answered_at": NOW, "took": 125 * 60_000}, NOW)[1], "跑了 2 小时 5 分，做完了")
        self.assertEqual(judge({"answered_at": NOW, "took": 20_000}, NOW)[1], "回答好了")

    def test_only_a_closing_question_counts(self):
        self.assertEqual(trailing_question("改好了。\n\n**要我现在推上去吗？**"), "要我现在推上去吗？")
        self.assertIsNone(trailing_question("为什么慢？因为每次都重读。"))
        self.assertEqual(codex_request(json.dumps({"text": "", "questions": [{"title": "用 A 还是 B？"}]}))["needs"],
                         "问你：用 A 还是 B？")
        self.assertEqual(codex_request("not json"), {})


class CollectedLaneTests(unittest.TestCase):
    def test_codex_uses_origin_receipts_and_the_closing_question(self):
        with tempfile.TemporaryDirectory() as directory:
            home = Path(directory)
            current = now_ms()
            state = sqlite3.connect(home / "state_5.sqlite")
            state.execute("CREATE TABLE threads (id TEXT, cwd TEXT, title TEXT, name TEXT, agent_path TEXT, source TEXT, thread_source TEXT, updated_at INTEGER, updated_at_ms INTEGER, archived INTEGER)")
            state.execute("CREATE TABLE thread_spawn_edges (parent_thread_id TEXT, child_thread_id TEXT)")
            state.execute("CREATE TABLE thread_read_receipts (thread_id TEXT, first_unread_turn TEXT, last_published_turn TEXT)")
            history = sqlite3.connect(home / "thread_history_1.sqlite")
            history.execute("CREATE TABLE thread_turns (thread_id TEXT, turn_id TEXT, status TEXT, started_at INTEGER, completed_at INTEGER, duration_ms INTEGER, error_json TEXT, final_agent_item_id TEXT, rollout_ordinal INTEGER)")
            history.execute("CREATE TABLE thread_items (thread_id TEXT, turn_id TEXT, item_id TEXT, item_json TEXT)")
            guardian = '{"subagent":{"other":"guardian"}}'
            rows = {  # id: origin, source, status, first unread turn, last published turn, answer, error
                "unread": ("user", "vscode", "completed", "turn", "turn", "好了。", None),
                "read": ("user", "vscode", "completed", None, "turn", "要继续吗？", None),
                "older-receipt": ("user", "vscode", "completed", None, "before", "好了。", None),
                "asks": ("user", "vscode", "completed", "turn", "turn", "好了。要我推上去吗？", None),
                "limit": ("user", "vscode", "failed", "turn", "turn", None, '{"message":"usage limit"}'),
                "stopped": ("user", "vscode", "interrupted", "turn", "turn", None, None),
                "scheduled": ("automation", "vscode", "completed", "turn", "turn", "好了。", None),
                "by-agent": ("agent_created_thread", "vscode", "completed", "turn", "turn", "好了吗？", None),
                "review": ("guardian_review", guardian, "completed", "turn", "turn", "好了。", None),
            }
            for identifier, (origin, source, status, unread, published, text, error) in rows.items():
                state.execute("INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?,?)", (identifier, "/Users/x/thesis", identifier, None, None, source, origin, current // 1000, current, 0))
                state.execute("INSERT INTO thread_read_receipts VALUES (?,?,?)", (identifier, unread, published))
                history.execute("INSERT INTO thread_turns VALUES (?,?,?,?,?,?,?,?,?)", (identifier, "turn", status, current // 1000 - 900, current // 1000 - 60, 840_000, error, "item", 1))
                history.execute("INSERT INTO thread_items VALUES (?,?,?,?)", (identifier, "turn", "item", json.dumps({"text": text})))
            for connection in (state, history):
                connection.commit()
                connection.close()
            found = {task["id"][len("codex:"):]: (task.get("lane"), task.get("reason")) for task in collect_codex(home, current)}
            self.assertEqual(found, {
                "unread": ("answers", "跑了 14 分钟，做完了"),
                "read": (None, None),
                "older-receipt": ("answers", "跑了 14 分钟，做完了"),
                "asks": ("attention", "问你：要我推上去吗？"),
                "limit": ("attention", "额度用完，停下了"),
                "stopped": (None, None),
                "scheduled": (None, None),
                "by-agent": (None, None),
            })
            self.assertNotIn("codex:review", {item["id"] for item in codex_library(home)})

    def test_claude_uses_the_desktop_notes_and_live_requests(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            records = root / "desktop" / "claude-code-sessions" / "a" / "b"
            sessions = root / "claude" / "sessions"
            records.mkdir(parents=True)
            sessions.mkdir(parents=True)
            current = now_ms()
            asked, answered = current - 10 * 60_000, current - 5 * 60_000
            summary = {"postTurnSummaryFor": "last", "lastAssistantUuid": "last"}
            rows = {
                "unseen": {},
                "seen": {"lastFocusedAt": current},
                "replied": {"latestUserFrameAt": current},
                "needs": {"lastFocusedAt": current, "postTurnSummary": {"needs_action": "选一个\n方案"}, **summary},
                "old-summary": {"lastFocusedAt": current, **summary, "lastAssistantUuid": "newer", "postTurnSummary": {"needs_action": "选一个方案"}},
                "ready": {"postTurnSummary": {"status_category": "review_ready"}, **summary},
                "limit": {"error": "You've hit your session limit", "errorAt": answered},
                "cut": {"lastTurnCutShort": True},
                "project": {"remoteControlSpawn": {"folder": "x"}},
                "archived": {"isArchived": True},
                "blocked": {"lastFocusedAt": current},
                "running": {},
            }
            for index, (name, extra) in enumerate(rows.items()):
                (records / "local_{:08d}-1111-1111-1111-111111111111.json".format(index)).write_text(json.dumps({
                    "sessionId": "local_{:08d}-1111-1111-1111-111111111111".format(index), "cliSessionId": name,
                    "title": name, "cwd": "/Users/x/thesis", "lastActivityAt": answered, "lastTurnEdgeAt": answered,
                    "latestUserFrameAt": asked, "lastFocusedAt": asked, **extra}))
            for name, status in (("blocked", {"status": "waiting", "waitingFor": "permission prompt"}), ("running", {"status": "busy"})):
                (sessions / (name + ".json")).write_text(json.dumps({
                    "pid": os.getpid(), "sessionId": name, "cwd": "/Users/x/thesis", "entrypoint": "claude-desktop",
                    "statusUpdatedAt": current - 1000, **status}))
            tasks = {task["title"]: task for task in collect_claude(root / "claude", root / "desktop", current)}
            self.assertEqual({name: (task["lane"], task.get("reason")) for name, task in tasks.items()}, {
                "unseen": ("answers", "跑了 5 分钟，做完了"),
                "needs": ("attention", "等你：选一个 方案"),
                "ready": ("answers", "结果好了，等你看"),
                "limit": ("attention", "额度用完，停下了"),
                "cut": ("attention", "没做完就停了"),
                "blocked": ("attention", "在等你批准"),
                "running": ("running", None),
            })
            self.assertEqual(tasks["unseen"]["url"],
                             "claude://code/continue?session=local_00000000-1111-1111-1111-111111111111")

    def test_a_desktop_note_is_read_again_after_it_changes(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            note = root / "claude-code-sessions" / "a" / "b" / "local_1.json"
            note.parent.mkdir(parents=True)
            current = now_ms()
            record = {"sessionId": "local_1", "cliSessionId": "one", "title": "One", "lastActivityAt": current - 1000}
            note.write_text(json.dumps(record))
            self.assertEqual(len(collect_claude(root / "claude", root, current)), 1)
            note.write_text(json.dumps({**record, "lastFocusedAt": current}))
            os.utime(note, ns=(1, 1))
            self.assertEqual(collect_claude(root / "claude", root, current), [])


if __name__ == "__main__":
    unittest.main()
