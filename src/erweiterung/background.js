// Xifez – Browser-Erweiterung. Spricht nur mit Xifez auf diesem PC (127.0.0.1), sonst mit niemandem.
const ADDRESS = 'ws://127.0.0.1:47833/';
let ws = null;
let ping = null;

function brand() {
  try {
    const names = ((navigator.userAgentData && navigator.userAgentData.brands) || []).map(b => b.brand);
    for (const n of ['Brave', 'Microsoft Edge', 'Opera', 'Vivaldi', 'Google Chrome']) if (names.includes(n)) return n;
  } catch (e) { }
  return '';
}

function connect() {
  if (ws && ws.readyState <= 1) return;
  try { ws = new WebSocket(ADDRESS); } catch (e) { ws = null; return; }
  ws.onopen = () => {
    report();
    clearInterval(ping);
    // alle 20 Sekunden ein Lebenszeichen, damit der Browser die Erweiterung wach hält
    ping = setInterval(() => { if (ws && ws.readyState === 1) ws.send('{"t":"ping"}'); }, 20000);
  };
  ws.onmessage = ev => {
    try {
      const m = JSON.parse(ev.data);
      if (typeof m.close === 'number') chrome.tabs.remove(m.close).catch(() => { });
    } catch (e) { }
  };
  ws.onclose = () => { clearInterval(ping); ws = null; };
  ws.onerror = () => { };
}

async function report() {
  if (!ws || ws.readyState !== 1) { connect(); return; }
  try {
    const w = await chrome.windows.getLastFocused();
    const [tab] = await chrome.tabs.query({ active: true, windowId: w.id });
    ws.send(JSON.stringify({
      t: 'tab', id: tab ? tab.id : -1, url: tab ? (tab.url || tab.pendingUrl || '') : '',
      focused: !!w.focused, browser: brand()
    }));
  } catch (e) { }
}

chrome.tabs.onActivated.addListener(report);
chrome.tabs.onUpdated.addListener((id, info) => { if (info.url || info.status === 'complete') report(); });
chrome.windows.onFocusChanged.addListener(report);
chrome.runtime.onStartup.addListener(connect);
chrome.runtime.onInstalled.addListener(connect);
// Xifez erst später gestartet: jede Minute neu versuchen
chrome.alarms.create('xifez', { periodInMinutes: 1 });
chrome.alarms.onAlarm.addListener(connect);
connect();
