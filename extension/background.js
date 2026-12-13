/* Connects the pages that the user has enabled with GrabSHellAgent.
 * The address of a page always comes from the browser, never from the page or the content script. */
'use strict';
const api = globalThis.browser ?? chrome; // Firefox and Chrome

// The agent's bridge; GrabSHell up to 0.1.15 only knows the old name, newer versions register both.
const HOSTS = ['net.grabdev.grabshell', 'net.grablabs.grabshell'];
let host = HOSTS[0];
const scriptId = pattern => 'login-' + pattern;

async function ask(message) {
  for (const name of [host, ...HOSTS.filter(h => h !== host)]) {
    try { const answer = await api.runtime.sendNativeMessage(name, message); host = name; return answer; }
    catch { /* try the other name */ }
  }
  return { error: 'no_host' }; // GrabSHell is not installed, or is too old
}

/* ---------- Pages: a content script for each one that the user has enabled ---------- */
async function register(patterns) {
  const known = new Set((await api.scripting.getRegisteredContentScripts()).map(s => s.id));
  for (const pattern of patterns) {
    if (known.has(scriptId(pattern))) continue;
    await api.scripting.registerContentScripts([{
      id: scriptId(pattern), matches: [pattern], js: ['content.js'], runAt: 'document_idle', allFrames: false, persistAcrossSessions: true,
    }]);
    // Pages that are already open
    for (const tab of await api.tabs.query({ url: pattern }))
      api.scripting.executeScript({ target: { tabId: tab.id }, files: ['content.js'] }).catch(() => {});
  }
}

api.permissions.onAdded.addListener(p => register(p.origins || []));
api.permissions.onRemoved.addListener(async p => {
  for (const pattern of p.origins || []) await api.scripting.unregisterContentScripts({ ids: [scriptId(pattern)] }).catch(() => {});
});
api.runtime.onInstalled.addListener(async () => register((await api.permissions.getAll()).origins || []));

/* ---------- Messages ---------- */
api.runtime.onMessage.addListener((message, sender, reply) => {
  if (sender.id !== api.runtime.id) return;
  let answer;
  if (sender.url?.startsWith(api.runtime.getURL(''))) answer = message.op === 'status' ? ask({ op: 'status' }) : null; // the popup
  else if (sender.tab && sender.frameId === 0) answer = fromPage(message, sender);
  if (!answer) return;
  answer.then(reply, () => reply(null));
  return true; // the answer comes later
});

async function fromPage(message, sender) {
  const tabId = sender.tab.id;
  switch (message.op) {
    case 'detected':
      api.action.setBadgeBackgroundColor({ tabId, color: '#16a34a' });
      api.action.setBadgeText({ tabId, text: message.on ? '✓' : '' });
      return null;
    case 'icon': // sent as data, so the icon does not have to be opened to all web pages
      return [...new Uint8Array(await (await fetch(api.runtime.getURL('icons/64.png'))).arrayBuffer())];
    case 'choose':
      return ask({ op: 'choose', origin: new URL(sender.url).origin });
    case 'sign':
      return ask({
        op: 'sign', origin: new URL(sender.url).origin,
        ticket: String(message.ticket), namespace: String(message.namespace), message: String(message.message),
      });
  }
}
