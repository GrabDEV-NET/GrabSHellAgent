/* Shows whether the agent is ready, and enables or disables the recognition for the current site. */
'use strict';
const api = globalThis.browser ?? chrome; // Firefox and Chrome
const t = (key, ...values) => api.i18n.getMessage(key, values);
const $ = id => document.getElementById(id);
document.documentElement.lang = api.i18n.getUILanguage();
document.documentElement.dir = t('@@bidi_dir');

async function showStatus() {
  const status = await api.runtime.sendMessage({ op: 'status' });
  $('status').textContent = status?.ok ? t('status_ready', String(status.keys)) : t('error_' + (status?.error || 'no_host'));
  $('status').className = status?.ok ? 'ok' : 'bad';
}

async function showSite() {
  const [tab] = await api.tabs.query({ active: true, currentWindow: true });
  const url = URL.canParse(tab?.url) ? new URL(tab.url) : null;
  const local = url?.protocol === 'http:' && ['localhost', '127.0.0.1'].includes(url.hostname);
  if (url?.protocol !== 'https:' && !local) {
    $('text').textContent = t('not_here');
    return;
  }
  const origins = [`${url.protocol}//${url.hostname}/*`];
  const on = await api.permissions.contains({ origins });
  $('site').textContent = url.hostname;
  $('text').textContent = t(on ? 'enabled' : 'disabled');
  $('toggle').hidden = false;
  $('toggle').textContent = t(on ? 'disable' : 'enable');
  $('toggle').className = on ? 'off' : '';
  $('toggle').onclick = async () => {
    // The question of the browser needs the click itself, so nothing may be awaited before.
    const done = await (on ? api.permissions.remove({ origins }) : api.permissions.request({ origins }));
    if (done && on) api.tabs.reload(tab.id); // removes the button from the page
    window.close();
  };
}

showStatus();
showSite();
