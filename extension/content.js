/* Recognizes logins with an SSH key and offers the keys of GrabSHellAgent.
 * The page only gets the public key and one signature, as with "ssh-keygen -Y sign". A field for the private key file is never filled in. */
'use strict';
(() => {
const api = globalThis.browser ?? chrome; // Firefox and Chrome
if (window.__grabshell) return; // already running in this page
window.__grabshell = true;

const t = (key, ...values) => api.i18n.getMessage(key, values);
const visible = e => !!e && e.getClientRects().length > 0 && getComputedStyle(e).visibility !== 'hidden';
const find = selector => [...document.querySelectorAll(selector)].find(visible);

/* ---------- What the page shows ---------- */

/** Namespace and text of a command like: printf '%s' 'text' | ssh-keygen -Y sign -n name -f key. Null if it is not completely clear. */
function parseCommand(text) {
  if (text.length > 5000 || !/\bssh-keygen\b[^|;]*\s-Y\s+sign\b/.test(text)) return null;
  const ns = /\bssh-keygen\b[^|;]*\s-n\s+(["']?)([A-Za-z0-9][A-Za-z0-9._@-]{0,63})\1(?=\s|$)/.exec(text);
  const message = /\b(?:printf\s+(?:'%s'|"%s"|%s)|echo\s+-n|Set-Content\b[^;|']*?)\s+(["'])([ !#%&(-[\]-_a-~]+)\1(?=\s*[|;>]|$)/.exec(text); // no quotes, \, $ or `
  if (!ns || !message) return null;
  return { namespace: ns[2], message: message[2] };
}

const signatureField = () => [...document.querySelectorAll('textarea')].find(e =>
  visible(e) && !e.readOnly && !e.disabled && /BEGIN SSH SIGNATURE/.test(e.placeholder + ' ' + (e.getAttribute('aria-label') || '')));

function findCommand() {
  for (const e of document.querySelectorAll('code, pre, textarea[readonly], input[readonly]')) {
    if (!visible(e)) continue;
    const found = parseCommand(e.value ?? e.textContent);
    if (found) return found;
  }
  return null;
}

/** A field for a private key file, recognized by the text around it. It is often hidden behind its label. */
function keyFileField() {
  for (const input of document.querySelectorAll('input[type=file]')) {
    const shown = visible(input) ? input : input.closest('label') || (input.id && document.querySelector(`label[for="${CSS.escape(input.id)}"]`));
    if (!shown || !visible(shown) || /\.pub\b/i.test(input.accept)) continue;
    for (let box = shown, i = 0; box && i < 4; box = box.parentElement, i++) {
      const text = box.textContent;
      if (text.length > 1500) break;
      if (/id_(ed25519|rsa|ecdsa)|\.ppk\b|OpenSSH|SSH[- ]?(private|key|schlüssel)/i.test(text)) return shown;
    }
  }
  return null;
}

/* ---------- Pages whose steps are known ---------- */

/** Login and registration wizard of a partner site (elements #acc-wz …): from the key file to the way with ssh-keygen. Recognized by its elements, because it runs on several addresses. */
const wizard = {
  matches: () => !!document.getElementById('acc-wz'),
  place: () => find('#acc-wz .acc-file.wz-drop') || find('#acc-pub'),
  isReady: () => !!find('[data-acc="file-login"], [data-acc="cli-login"], [data-acc="file-register"], [data-acc="cli-register"]'),
  async enterKey(publicKey) {
    const name = find('#acc-name-f')?.value; // of a new account; the other way has its own field
    if (!find('#acc-pub')) {
      click(find('[data-acc="wz-back"]'));
      click(await waitFor(() => find('[data-acc="wz-method"][data-v="cli"]')));
    }
    fill(await waitFor(() => find('#acc-pub')), publicKey);
    const next = () => find('[data-acc="cli-login"], [data-acc="cli-register"]');
    click(next());
    // The page disables its buttons while it asks the server. If this one comes back, the page has refused the key and says why.
    const ready = () => signatureField() && findCommand();
    await waitFor(() => ready() || next()?.disabled === false);
    if (!ready()) throw new Error('cancelled');
    if (name) fill(find('#acc-name-c'), name);
  },
  /** Logs in. A new account is created by the user: the name can still be changed, and the page shows its terms there. */
  finish() {
    const name = find('#acc-name-c');
    if (!name) { click(find('[data-acc="cli-finish"]')); return ''; }
    name.focus();
    return t('confirm_account');
  },
};

function click(element) {
  if (!element) throw new Error('changed');
  element.click();
}

function fill(field, text) {
  field.value = text;
  field.dispatchEvent(new Event('input', { bubbles: true }));
  field.dispatchEvent(new Event('change', { bubbles: true }));
}

async function waitFor(test, time = 15000) {
  for (const end = Date.now() + time; Date.now() < end;) {
    const found = test();
    if (found) return found;
    await new Promise(r => setTimeout(r, 100));
  }
  throw new Error('changed');
}

/** Where the button belongs, and what it does. Null if there is no login. */
function detect() {
  const field = signatureField();
  if (field && findCommand()) return { kind: 'signature', place: field };
  if (wizard.matches()) {
    const place = wizard.isReady() && wizard.place();
    return place ? { kind: 'wizard', place } : null;
  }
  const file = keyFileField();
  return file ? { kind: 'file', place: file } : null;
}

/* ---------- Button with the icon of the agent. In a shadow tree, so that the styles of the page do not change it ---------- */
let host = null, label = null, note = null, busy = false, shown = false;

function style(element, values) {
  for (const [name, value] of Object.entries(values)) element.style.setProperty(name, value, 'important');
  return element;
}

async function drawIcon(canvas) {
  const data = await api.runtime.sendMessage({ op: 'icon' });
  const image = await createImageBitmap(new Blob([new Uint8Array(data)], { type: 'image/png' }));
  canvas.getContext('2d').drawImage(image, 0, 0, canvas.width, canvas.height);
}

function createButton() {
  host = style(document.createElement('div'), { all: 'initial', display: 'block', margin: '10px 0' });
  const button = style(document.createElement('button'), {
    all: 'initial', display: 'inline-flex', 'align-items': 'center', gap: '10px', padding: '8px 16px 8px 10px', cursor: 'pointer',
    'border-radius': '9px', border: '1px solid #22d3ee', background: 'linear-gradient(135deg, #0b1622, #10303c)', color: '#f1f5f9',
    font: '600 14px "Segoe UI", system-ui, sans-serif', 'box-shadow': '0 0 12px rgba(34, 211, 238, .35)',
  });
  button.type = 'button';
  const icon = style(document.createElement('canvas'), { width: '28px', height: '28px', flex: 'none' });
  icon.width = icon.height = 64;
  label = document.createElement('span');
  label.textContent = t('choose');
  button.append(icon, label);
  button.addEventListener('focus', () => style(button, { outline: '2px solid #22d3ee', 'outline-offset': '2px' }));
  button.addEventListener('blur', () => style(button, { outline: 'none' }));
  button.addEventListener('click', e => {
    e.preventDefault();
    e.stopPropagation();
    if (e.isTrusted) run(); // only the user, not a script of the page
  });
  note = style(document.createElement('div'), {
    all: 'initial', display: 'none', margin: '8px 0 0', padding: '8px 12px', 'border-radius': '8px', 'max-width': '560px',
    background: '#1e293b', color: '#fde68a', font: '13px/1.45 "Segoe UI", system-ui, sans-serif',
  });
  note.setAttribute('role', 'status');
  host.attachShadow({ mode: 'closed' }).append(button, note);
  drawIcon(icon).catch(() => {});
}

function say(text) {
  note.textContent = text;
  style(note, { display: text ? 'block' : 'none' });
}

function update() {
  if (busy) return;
  const found = detect();
  if (!!found !== shown) {
    shown = !!found;
    api.runtime.sendMessage({ op: 'detected', on: shown }).catch(() => {});
  }
  if (!found) { host?.remove(); return; }
  if (!host) createButton();
  if (found.place.nextElementSibling !== host) {
    say('');
    found.place.after(host);
  }
}

/* ---------- Login. The agent shows the address and asks for the key; nothing happens without the user ---------- */
async function request(message) {
  const answer = await api.runtime.sendMessage(message);
  if (!answer || answer.error) throw new Error(answer?.error || 'no_host');
  return answer;
}

async function run() {
  const found = busy ? null : detect();
  if (!found) return;
  say('');
  if (found.kind === 'file') { say(t('file_only')); return; }
  busy = true;
  label.textContent = t('waiting');
  let error = '', hint = '';
  try {
    const key = await request({ op: 'choose' });
    if (found.kind === 'wizard') await wizard.enterKey(key.publicKey);
    const command = findCommand(), field = signatureField();
    if (!command || !field) throw new Error('changed');
    const { signature } = await request({ op: 'sign', ticket: key.ticket, ...command });
    if (!field.isConnected) throw new Error('changed');
    fill(field, signature);
    if (found.kind === 'wizard') hint = wizard.finish();
  } catch (e) { error = e.message; }
  busy = false;
  label.textContent = t('choose');
  update();
  if (hint) say(hint);
  if (error && error !== 'cancelled') say(t('error_' + error) || t('error_changed'));
}

/* ---------- Changes of the page, at most every 200 ms ---------- */
let timer = 0;
new MutationObserver(() => { timer ||= setTimeout(() => { timer = 0; update(); }, 200); })
  .observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['hidden', 'class', 'style', 'open'] });
update();
})();
