"use strict";

const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const contentScript = fs.readFileSync(path.join(__dirname, "content.js"), "utf8");

function tabHarness(initialWorking, links = []) {
  let now = 1_700_000_000_000;
  let mutationCallback;
  let heartbeat;
  let nextTimer = 0;
  const timers = new Map();
  const listeners = new Map();
  const sent = [];
  const libraries = [];
  const page = { working: initialWorking, focused: false };

  class Element {
    closest(selector) { return selector === 'button, [role="button"]' ? this : null; }
  }
  class HTMLElement extends Element {
    getAttribute(name) { return name === "aria-label" ? "Stop generating" : null; }
    getBoundingClientRect() { return { width: 24, height: 24 }; }
  }
  const stopButton = new HTMLElement();
  stopButton.textContent = "";

  const context = {
    URL,
    Element,
    HTMLElement,
    Date: class extends Date { static now() { return now; } },
    location: { href: "https://chatgpt.com/c/abcdef", hostname: "chatgpt.com", origin: "https://chatgpt.com" },
    document: {
      title: "A task - ChatGPT",
      documentElement: {},
      visibilityState: "visible",
      hasFocus() { return page.focused; },
      querySelectorAll(selector) {
        if (selector.includes("main a[href]")) {
          return links.map(([href, text]) => ({ href, textContent: text, getAttribute: () => null }));
        }
        return selector === 'button, [role="button"]' && page.working ? [stopButton] : [];
      }
    },
    getComputedStyle() { return { display: "block", visibility: "visible" }; },
    MutationObserver: class {
      constructor(callback) { mutationCallback = callback; }
      observe() {}
    },
    addEventListener(name, callback) { listeners.set(name, callback); },
    setInterval(callback) { heartbeat = callback; },
    setTimeout(callback, delay) {
      const id = ++nextTimer;
      timers.set(id, { at: now + delay, callback });
      return id;
    },
    clearTimeout(id) { timers.delete(id); },
    chrome: { runtime: { sendMessage(message) {
      if (message.type === "agent-pet-library") libraries.push(message.library);
      else sent.push(message.event);
    } } }
  };
  vm.runInNewContext(contentScript, context, { filename: "content.js" });

  function advance(milliseconds) {
    const target = now + milliseconds;
    while (true) {
      const due = [...timers].sort((a, b) => a[1].at - b[1].at)[0];
      if (!due || due[1].at > target) break;
      now = due[1].at;
      timers.delete(due[0]);
      due[1].callback();
    }
    now = target;
  }

  return {
    page,
    sent,
    libraries,
    stopButton,
    advance,
    mutate() { mutationCallback(); },
    heartbeat() { heartbeat(); },
    focus() { page.focused = true; listeners.get("focus")(); },
    clickStop() { listeners.get("click")({ target: stopButton }); }
  };
}

function latest(tab) { return tab.sent.at(-1); }

const existing = tabHarness(false);
assert.equal(latest(existing).status, "unknown");
assert.equal(latest(existing).answer_revision, undefined);
existing.heartbeat();
assert.equal(latest(existing).answer_revision, undefined);

const tab = tabHarness(true);
assert.equal(latest(tab).status, "working");
tab.page.working = false;
tab.mutate();
tab.advance(2_000);
assert.equal(latest(tab).status, "idle");
assert.equal(latest(tab).answer_revision, undefined);
tab.advance(1_999);
assert.equal(latest(tab).answer_revision, undefined);
tab.advance(1);
const firstRevision = latest(tab).answer_revision;
assert.match(firstRevision, /^[0-9]+$/);
tab.heartbeat();
assert.equal(latest(tab).answer_revision, firstRevision);

// Looking at the page after the answer marks it as seen, until the next answer.
assert.equal(latest(tab).answer_seen, false);
tab.focus();
tab.advance(2_000);
assert.equal(latest(tab).answer_seen, true);
tab.page.focused = false;
tab.heartbeat();
assert.equal(latest(tab).answer_seen, true);

tab.page.working = true;
tab.mutate();
tab.advance(2_000);
assert.equal(latest(tab).status, "working");
tab.page.working = false;
tab.mutate();
tab.advance(2_000);
tab.advance(2_000);
const secondRevision = latest(tab).answer_revision;
assert.notEqual(secondRevision, firstRevision);
assert.equal(latest(tab).answer_seen, false);

// A transient disappearance of the stop button must not announce completion.
tab.page.working = true;
tab.mutate();
tab.advance(2_000);
tab.page.working = false;
tab.mutate();
tab.advance(2_000);
tab.page.working = true;
tab.advance(2_000);
assert.equal(latest(tab).status, "working");
assert.equal(latest(tab).answer_revision, secondRevision);

// A deliberate stop click is an interruption, not a finished answer.
tab.clickStop();
tab.page.working = false;
tab.mutate();
tab.advance(2_000);
tab.advance(2_500);
assert.equal(latest(tab).answer_revision, secondRevision);

// Listed conversations are reported once, without duplicates, other pages or other sites.
const links = [
  ["https://chatgpt.com/c/abcdef", " Trip   plan "],
  ["https://chatgpt.com/c/abcdef?x=1", "Trip plan again"],
  ["https://chatgpt.com/g/g-123/c/ghijkl", "Inside a project"],
  ["https://chatgpt.com/library", "Library"],
  ["https://example.com/c/mnopqr", "Elsewhere"]
];
const listing = tabHarness(false, links);
listing.heartbeat();
assert.equal(listing.libraries.length, 1);
assert.equal(listing.libraries[0].source, "ChatGPT");
assert.deepEqual(JSON.parse(JSON.stringify(listing.libraries[0].items)), [
  { id: "abcdef", title: "Trip plan", url: "https://chatgpt.com/c/abcdef" },
  { id: "ghijkl", title: "Inside a project", url: "https://chatgpt.com/g/g-123/c/ghijkl" }
]);
links.push(["https://chatgpt.com/c/stuvwx", "New one"]);
listing.heartbeat();
assert.equal(listing.libraries.length, 2);

console.log("content observer tests passed");
