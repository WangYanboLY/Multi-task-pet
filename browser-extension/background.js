"use strict";

const COLLECTOR_URL = "http://127.0.0.1:56987";
const TAB_PATTERNS = ["https://chatgpt.com/*", "https://claude.ai/*"];
const STATUSES = new Set(["working", "waiting", "idle", "unknown"]);

function sourceForHost(hostname) {
  if (hostname === "chatgpt.com") return "ChatGPT";
  if (hostname === "claude.ai") return "Claude";
  return null;
}

function validObservation(raw, sender) {
  if (!raw || typeof raw !== "object" || !sender.tab || !sender.tab.url) {
    return null;
  }

  let observedUrl;
  let tabUrl;
  try {
    observedUrl = new URL(raw.url);
    tabUrl = new URL(sender.tab.url);
  } catch {
    return null;
  }

  const source = sourceForHost(observedUrl.hostname);
  if (
    observedUrl.protocol !== "https:" ||
    observedUrl.origin !== tabUrl.origin ||
    source !== raw.source ||
    !STATUSES.has(raw.status) ||
    typeof raw.id !== "string" ||
    !/^[A-Za-z0-9_-]{6,200}$/.test(raw.id) ||
    typeof raw.title !== "string" ||
    !Number.isFinite(raw.observed_at)
  ) {
    return null;
  }

  const revision = raw.answer_revision;
  if (revision !== undefined && (
    typeof revision !== "string" ||
    !/^[1-9][0-9]{0,15}$/.test(revision) ||
    !Number.isSafeInteger(Number(revision)) ||
    Number(revision) > raw.observed_at
  )) {
    return null;
  }

  return {
    source,
    id: raw.id,
    url: observedUrl.href,
    title: raw.title.trim().slice(0, 160),
    status: raw.status,
    observed_at: raw.observed_at,
    ...(revision ? { answer_revision: revision, answer_seen: raw.answer_seen === true } : {})
  };
}

function validLibrary(raw, sender) {
  if (!raw || !Array.isArray(raw.items) || !sender.tab?.url) return null;
  const origin = new URL(sender.tab.url).origin;
  if (sourceForHost(new URL(origin).hostname) !== raw.source) return null;
  const items = raw.items.slice(0, 500).filter((item) =>
    typeof item?.title === "string" &&
    typeof item.id === "string" && /^[A-Za-z0-9_-]{6,200}$/.test(item.id) &&
    typeof item.url === "string" && item.url.startsWith(`${origin}/`));
  return items.length ? { source: raw.source, items } : null;
}

chrome.runtime.onMessage.addListener((message, sender) => {
  if (message?.type === "agent-pet-observation") {
    deliver("/event", validObservation(message.event, sender));
  } else if (message?.type === "agent-pet-library") {
    deliver("/library", validLibrary(message.library, sender));
  }
});

// The service worker has localhost host permission. Page scripts never make
// collector requests, and the request carries no browser credentials.
function deliver(path, body) {
  if (!body) return;
  fetch(COLLECTOR_URL + path, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
    cache: "no-store",
    credentials: "omit"
  }).catch(() => {
    // The collector may be closed while the browser is running.
  });
}

async function injectIntoOpenTabs() {
  const tabs = await chrome.tabs.query({ url: TAB_PATTERNS });
  await Promise.allSettled(
    tabs
      .filter((tab) => Number.isInteger(tab.id))
      .map((tab) =>
        chrome.scripting.executeScript({
          target: { tabId: tab.id },
          files: ["content.js"]
        })
      )
  );
}

chrome.runtime.onInstalled.addListener(() => {
  void injectIntoOpenTabs().catch(() => {});
});

chrome.runtime.onStartup.addListener(() => {
  void injectIntoOpenTabs().catch(() => {});
});
