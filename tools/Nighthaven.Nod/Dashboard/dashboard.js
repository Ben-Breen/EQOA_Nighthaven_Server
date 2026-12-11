"use strict";

const refresh = document.getElementById("refresh");
const refreshState = document.getElementById("refresh-state");
const worldList = document.getElementById("world-list");
const eventList = document.getElementById("event-list");
const eventTable = document.getElementById("event-table");
const emptyEvents = document.getElementById("empty-events");
const clearEvents = document.getElementById("clear-events");
const dateTime = new Intl.DateTimeFormat(undefined, {
  month: "short", day: "numeric", hour: "2-digit", minute: "2-digit", second: "2-digit"
});
const operationalStates = new Map([
  ["ready", ["Ready", "ready"]],
  ["checking", ["Starting", "starting"]],
  ["starting", ["Starting", "starting"]],
  ["not_ready", ["Not Ready", "not_ready"]],
  ["unavailable", ["Unavailable", "unavailable"]],
  ["invalid_response", ["Unavailable", "unavailable"]],
  ["stopped", ["Stopped", "stopped"]]
]);
const subsystemFields = [
  ["MySQL", "mysql_status"], ["Directory", "directory_status"],
  ["Updater", "updater_status"], ["Station", "authentication_status"], ["Discovery", "discovery_status"]
];
let active = false;
let lastSample = null;
let dashboardUnavailable = false;
let clearedThrough = -Infinity;
let currentWorlds = [];

function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className !== undefined) node.className = className;
  return node;
}

function label(value) {
  return value.replaceAll("_", " ");
}

function renderWorld(world) {
  const card = element("article", undefined, "world-card");
  const header = element("div", undefined, "world-header");
  const [statusLabel, status] = operationalStates.get(world.status) ?? ["Unknown", "unknown"];
  const badge = element("span", statusLabel, "state");
  badge.dataset.status = status;
  header.append(element("h3", world.world_id), badge);
  card.append(header);
  if (world.status === "invalid_response") {
    card.append(element("p", "Unexpected readiness response", "world-notice"));
  }

  const details = element("dl", undefined, "subsystems");
  for (const [name, key] of subsystemFields) {
    if (!world[key]) continue;
    const pair = element("div");
    pair.append(element("dt", name), element("dd", label(world[key])));
    details.append(pair);
  }
  if (details.childElementCount > 0) card.append(details);
  if (world.event_log_status === "unavailable") {
    card.append(element("p", "Event log unavailable", "log-warning"));
  }
  if (Number.isInteger(world.operator_port) && world.operator_port >= 1 && world.operator_port <= 65535) {
    const consoleLink = element("a", "Open command console", "console-link");
    consoleLink.href = `https://localhost:${world.operator_port}/internal/operator/console`;
    consoleLink.target = "_blank";
    consoleLink.rel = "noopener noreferrer";
    card.append(consoleLink);
  }
  return card;
}

function renderEvents(worlds) {
  const allEvents = worlds.flatMap(world => world.events
    .filter(event => Date.parse(event.timestamp_utc) > clearedThrough)
    .map(event => ({ ...event, world: world.world_id })));
  allEvents.sort((left, right) => Date.parse(right.timestamp_utc) - Date.parse(left.timestamp_utc));
  const rows = allEvents.slice(0, 30).map(event => {
    const row = element("tr");
    const time = element("time", dateTime.format(new Date(event.timestamp_utc)));
    time.dateTime = event.timestamp_utc;
    const firstCell = element("td");
    firstCell.append(time);
    const name = event.reason ? `${label(event.event)} (${label(event.reason)})` : label(event.event);
    row.append(firstCell, element("td", event.world), element("td", label(event.subsystem)), element("td", name));
    return row;
  });
  eventList.replaceChildren(...rows);
  eventTable.hidden = rows.length === 0;
  emptyEvents.hidden = rows.length > 0;
  clearEvents.disabled = rows.length === 0;
  emptyEvents.textContent = worlds.every(world => world.event_log_status === "checking")
    ? "Waiting for diagnostic events."
    : "No recent diagnostic events.";
}

async function update() {
  if (active) return;
  active = true;
  refresh.setAttribute("aria-busy", "true");
  try {
    const response = await fetch("/api/status", { cache: "no-store", signal: AbortSignal.timeout(3000) });
    if (!response.ok) throw new Error("Status unavailable");
    const data = await response.json();
    if (lastSample !== data.sampled_at_utc || !worldList.childElementCount) {
      worldList.replaceChildren(...data.worlds.map(renderWorld));
      currentWorlds = data.worlds;
      renderEvents(currentWorlds);
      lastSample = data.sampled_at_utc;
    }
    refreshState.classList.remove("failed");
    const message = lastSample ? `Updated ${dateTime.format(new Date(lastSample))}` : "Checking readiness…";
    if (refreshState.textContent !== message || dashboardUnavailable) refreshState.textContent = message;
    dashboardUnavailable = false;
  } catch {
    refreshState.classList.add("failed");
    const message = lastSample ? "Connection lost. Displaying the last sample." : "NOD is unavailable.";
    if (refreshState.textContent !== message) refreshState.textContent = message;
    dashboardUnavailable = true;
  } finally {
    refresh.removeAttribute("aria-busy");
    active = false;
  }
}

refresh.addEventListener("click", update);
clearEvents.addEventListener("click", () => {
  for (const world of currentWorlds) {
    for (const event of world.events) {
      clearedThrough = Math.max(clearedThrough, Date.parse(event.timestamp_utc));
    }
  }
  renderEvents(currentWorlds);
});
update();
setInterval(update, 2500);
