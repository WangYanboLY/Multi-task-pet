"""A quick, local guess at which conversations need the user, and why.

Nothing here reads a conversation through or calls a model. Codex and the Claude
desktop app already record who started a conversation, whether it was opened after
the last answer and what it is waiting for. These rules turn those marks into one
of the pet's lanes and a few words of explanation. Every platform shares them.
"""

import json
import re

HOUR = 60 * 60 * 1000
# A result nobody opened stops counting after two days, a request after a week.
RESULT_LIFETIME = 48 * HOUR
REQUEST_LIFETIME = 7 * 24 * HOUR

# What Claude Code says a stopped session is waiting for.
_WAITING = {
    "permission prompt": "在等你批准",
    "sandbox request": "在等你批准",
    "worker request": "在等你批准",
    "input needed": "在等你回答",
    "goal proposal": "在等你确认目标",
}
_TRAILING_QUESTION = re.compile(r"([^。！？!?\n]{2,80}[？?])[\s*_`”\"')）]*$")


def judge(signals, now):
    """Return ("answers" or "attention", reason), or None when nothing needs the user.

    signals may hold: waiting (why a live session stopped), answered_at, replied_at,
    automatic (not started by the user), opened (seen since the answer), failed (how
    it stopped), needs (what the app says it needs), asks (a question the answer ends
    on), unfinished, ready (marked for review) and took. Times are in milliseconds.
    """
    if signals.get("waiting"):
        return "attention", signals["waiting"]
    answered_at = signals.get("answered_at") or 0
    age = now - answered_at
    if not answered_at or age > REQUEST_LIFETIME or signals.get("automatic"):
        return None
    if (signals.get("replied_at") or 0) > answered_at:
        return None
    for reason in (signals.get("failed"), signals.get("needs")):
        if reason:
            return "attention", reason
    if signals.get("opened"):
        return None
    if signals.get("unfinished"):
        return "attention", "没做完就停了"
    if signals.get("asks"):
        return "attention", signals["asks"]
    if age > RESULT_LIFETIME:
        return None
    return "answers", "结果好了，等你看" if signals.get("ready") else finished(signals.get("took"))


def finished(took):
    minutes = int((took or 0) // 60_000)
    if minutes < 1:
        return "回答好了"
    hours, rest = divmod(minutes, 60)
    if not hours:
        return "跑了 {} 分钟，做完了".format(minutes)
    return "跑了 {} 小时{}，做完了".format(hours, " {} 分".format(rest) if rest else "")


def stopped(error):
    return "额度用完，停下了" if "limit" in str(error).lower() else "出错，停下了"


def waiting(what):
    return _WAITING.get(what, "在等你处理")


def request(text):
    """One line for something the user was asked, or None."""
    text = " ".join(text.split())[:160] if isinstance(text, str) else ""
    if not text:
        return None
    return ("问你：" if text.endswith(("？", "?")) else "等你：") + text


def trailing_question(text):
    """The question an answer ends on, if it ends on one."""
    match = _TRAILING_QUESTION.search(text[-240:].strip()) if isinstance(text, str) else None
    return match.group(1).strip(" -*#>") if match else None


def claude_signals(record):
    """Marks the Claude desktop app keeps next to each session."""
    answered_at = record.get("lastTurnEdgeAt") or record.get("lastActivityAt") or 0
    replied_at = record.get("latestUserFrameAt") or 0
    # The app's own summary only counts while it describes the latest answer.
    summary = wrap_up = {}
    if record.get("postTurnSummaryFor") == record.get("lastAssistantUuid"):
        summary = record.get("postTurnSummary") or {}
        wrap_up = record.get("turnWrapUp") or {}
    spawned = record.get("spawnedFrom") or {}
    return {
        "answered_at": answered_at,
        "replied_at": replied_at,
        # Sessions a project or a schedule runs report back somewhere else.
        "automatic": bool(record.get("remoteControlSpawn") or record.get("cronMade") or spawned.get("sideSession") or
                          (record.get("scheduledTaskId") and not record.get("scheduledRunContinued"))),
        "opened": (record.get("lastFocusedAt") or 0) >= answered_at,
        "failed": stopped(record["error"]) if record.get("error") else None,
        "needs": request(wrap_up.get("needsUser", summary.get("needs_action"))),
        "unfinished": bool(record.get("lastTurnCutShort")),
        "ready": summary.get("status_category") == "review_ready",
        "took": answered_at - replied_at if 0 < replied_at < answered_at else 0,
    }


def codex_signals(thread, turn, receipt):
    """Marks Codex keeps about a thread, its latest turn and what the user has read."""
    return {
        "answered_at": (turn.get("completed_at") or turn.get("started_at") or 0) * 1000,
        "automatic": (thread.get("thread_source") or "user") != "user",
        "opened": bool(receipt) and receipt["first_unread_turn"] is None and
        receipt["last_published_turn"] == turn.get("turn_id"),
        "failed": stopped(turn.get("error_json")) if turn.get("status") == "failed" else None,
        "took": turn.get("duration_ms"),
    }


def codex_request(item_json):
    """What a Codex answer asks: its own question cards, or the question it ends on."""
    try:
        answer = json.loads(item_json)
    except (TypeError, ValueError):
        return {}
    questions = answer.get("questions") or [{}]
    return {"needs": request(questions[0].get("title")), "asks": request(trailing_question(answer.get("text")))}
