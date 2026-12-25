"""Fills a pretend user folder with made-up conversations, laid out as Codex and Claude do on Windows.

Usage: demo.py <user folder> <id of a process that stays open>
       demo.py <user folder> finish      gives the first running conversation an answer, and a newer one each time
"""

import datetime as dt
import json
from pathlib import Path
import sqlite3
import sys
import time
import uuid

USER = Path(sys.argv[1])
NOW = int(time.time() * 1000)
MINUTE = 60_000


def identifier(name):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "agent-pet-demo-" + name))


def write(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False), encoding="utf-8")


def codex():
    home = USER / ".codex"
    home.mkdir(parents=True)
    state = sqlite3.connect(home / "state_5.sqlite")
    history = sqlite3.connect(home / "thread_history_1.sqlite")
    state.execute("""CREATE TABLE threads (id TEXT, cwd TEXT, title TEXT, name TEXT, agent_path TEXT, source TEXT,
                     thread_source TEXT, updated_at INTEGER, updated_at_ms INTEGER, archived INTEGER)""")
    state.execute("CREATE TABLE thread_spawn_edges (parent_thread_id TEXT, child_thread_id TEXT)")
    state.execute("CREATE TABLE thread_read_receipts (thread_id TEXT, first_unread_turn TEXT, last_published_turn TEXT)")
    history.execute("""CREATE TABLE thread_turns (thread_id TEXT, turn_id TEXT, status TEXT, started_at INTEGER,
                       completed_at INTEGER, duration_ms INTEGER, error_json TEXT, final_agent_item_id TEXT, rollout_ordinal INTEGER)""")
    history.execute("CREATE TABLE thread_items (thread_id TEXT, turn_id TEXT, item_id TEXT, item_json TEXT)")
    threads = [
        ("把登录页改成两栏布局", "shop-web", 4, "inProgress", False, None),
        ("修复导出 PDF 时的中文乱码", "invoice-tool", 26, "failed", False, None),
        ("排查测试偶尔超时的原因", "shop-web", 95, "completed", False, "找到了两处竞争条件，已经加锁。"),
        ("给命令行工具补上 --help 说明", "cli-kit", 170, "completed", False, "说明都写好了。要不要顺手把子命令也按字母排序？"),
        ("Compare two vector databases", "search-lab", 1_500, "completed", True, "Done."),
        ("设计一个番茄钟小程序", "tomato", 4_400, "completed", True, "好了。"),
        ("整理发票并生成报销表", "invoice-tool", 35_000, "completed", True, "好了。"),
    ]
    for title, project, age, status, opened, answer in threads:
        thread, turn, when = identifier(title), identifier("turn " + title), NOW - age * MINUTE
        state.execute("INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?,?)",
                      (thread, "\\\\?\\C:\\Users\\demo\\code\\" + project, title, None, None, "vscode", "user", when // 1000, when, 0))
        state.execute("INSERT INTO thread_read_receipts VALUES (?,?,?)", (thread, None if opened else turn, turn))
        history.execute("INSERT INTO thread_turns VALUES (?,?,?,?,?,?,?,?,?)",
                        (thread, turn, status, when // 1000 - 700, None if status == "inProgress" else when // 1000, 700_000,
                         '{"message":"stream error"}' if status == "failed" else None, "answer", 1))
        if answer:
            history.execute("INSERT INTO thread_items VALUES (?,?,?,?)",
                            (thread, turn, "answer", json.dumps({"type": "agentMessage", "text": answer}, ensure_ascii=False)))
    for database in (state, history):
        database.commit()
        database.close()


def claude():
    records = USER / "AppData/Local/Claude-Data/claude_demo/claude-code-sessions" / identifier("account") / identifier("workspace")
    sessions = [
        # title, project, minutes since the last activity, live status, what it waits for, what it needs
        ("给周报加上自动汇总图表", "weekly-report", 2, "busy", None, None),
        ("整理旅行照片并按城市改名", None, 9, "busy", None, None),
        ("升级构建脚本", "docs-site", 6, "waiting", "permission prompt", None),
        ("Refactor the billing worker and add retry tests", "billing-service", 31, None, None, None),
        ("写一份读书会的主持提纲", None, 62, None, None, None),
        ("把数据库迁移脚本拆成可以单独回滚的小步骤，并写清楚每一步的检查方法", "billing-service", 300, None, None, None),
        ("画一张系统架构图", "docs-site", 360, None, None, None),
        ("给首页选一张封面图", "docs-site", 45, None, None, "三张图里你想用哪一张？"),
        ("把旧博客迁移到静态站点", "blog", 1_600, None, None, None),
        ("翻译产品说明书", "manuals", 5_800, None, None, None),
        ("给猫咪喂食器写固件", "feeder", 27_000, None, None, None),
        ("Set up nightly backups for the photo library", "home-server", 69_000, None, None, None),
    ]
    for number, (title, project, age, live, waiting, needs) in enumerate(sessions):
        session, local, when = identifier(title), "local_" + identifier("local " + title), NOW - age * MINUTE
        cwd = "C:\\Users\\demo\\code\\" + project if project else "C:\\Users\\demo\\AppData\\Local\\Claude-Data\\claude_demo\\scratch-workspaces\\" + session
        record = {
            "sessionId": local, "cliSessionId": session, "title": title, "cwd": cwd, "isArchived": False,
            "lastActivityAt": when, "lastTurnEdgeAt": when, "latestUserFrameAt": when - 18 * MINUTE,
            # Everything older than a day has been looked at.
            "lastFocusedAt": when + MINUTE if age > 1_440 else when - 18 * MINUTE,
            "lastAssistantUuid": identifier("answer " + title),
        }
        if needs:
            record.update(postTurnSummaryFor=record["lastAssistantUuid"], postTurnSummary={"needs_action": needs})
        write(records / (local + ".json"), record)
        if live:
            write(USER / ".claude/sessions" / "{}.json".format(4_000 + number), {
                "pid": int(sys.argv[2]), "sessionId": session, "cwd": cwd, "status": live, "statusUpdatedAt": when, "waitingFor": waiting,
                "entrypoint": "claude-desktop", "hostSessionId": local})
    terminal = identifier("terminal")
    transcript = USER / ".claude/projects/C--Users-demo-code-tools" / (terminal + ".jsonl")
    transcript.parent.mkdir(parents=True)
    transcript.write_text(json.dumps({"type": "ai-title", "aiTitle": "清理下载文件夹的脚本"}, ensure_ascii=False) + "\n", encoding="utf-8")


def pet():
    home = USER / ".agent-pet"
    stamp = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    write(home / "resolved-tasks.json", {"version": 1, "resolved": [
        {"id": "codex:" + identifier("old"), "source": "Codex", "title": "升级构建工具到最新版本", "status": "idle", "resolvedAt": stamp},
        {"id": "claude-code:" + identifier("older"), "source": "Claude", "title": "给登录页换图标", "status": "idle", "resolvedAt": stamp}]})
    (home / "thoughts.jsonl").write_text("".join(
        json.dumps({"id": identifier(text), "text": text, "createdAt": stamp}, ensure_ascii=False) + "\n"
        for text in ("周报可以自动附上上周的截图", "给桌宠加一个番茄钟？")), encoding="utf-8")
    write(home / "web-conversations.json", {key: {"id": key, "source": source, "title": title, "url": url} for key, source, title, url in (
        ("web:claude:" + identifier("walk"), "Claude", "周末去哪里徒步", "https://claude.ai/chat/" + identifier("walk")),
        ("web:chatgpt:" + identifier("fourier"), "ChatGPT", "解释一下傅里叶变换", "https://chatgpt.com/c/" + identifier("fourier")))})


def finish():
    live = USER / ".claude/sessions/4000.json"
    session = json.loads(live.read_text(encoding="utf-8"))
    record_path = next(USER.glob("AppData/Local/Claude-Data/*/claude-code-sessions/*/*/{}.json".format(session["hostSessionId"])))
    record = json.loads(record_path.read_text(encoding="utf-8"))
    record.update(lastActivityAt=NOW, lastTurnEdgeAt=NOW, lastAssistantUuid=identifier("finished {}".format(NOW)))
    write(record_path, record)
    session.update(status="idle", statusUpdatedAt=NOW)
    write(live, session)


if sys.argv[2] == "finish":
    finish()
else:
    codex()
    claude()
    pet()
