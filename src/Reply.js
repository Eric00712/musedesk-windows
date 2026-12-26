// Adapted from 叠号 webview_scripts.rs (Copyright 2026 ldjx7, Apache-2.0).
// Extract only a uniquely marked reply or a role-labelled reply to this turn.
((expected, key) => {
  if (window !== window.top || location.href !== expected || !/^[a-f0-9]{16}$/.test(key)
      || !['https://muse.ai','https://www.muse.ai'].includes(location.origin)) return null;
  const shown = el => el.getClientRects().length && getComputedStyle(el).visibility !== 'hidden' &&
    !el.closest('aside,nav,form,[contenteditable=true],[aria-hidden=true],[role=dialog],textarea');
  const busy = [...document.querySelectorAll('button[aria-label*="Stop" i],button[aria-label*="停止"],' +
    'button[data-testid*="stop" i],[data-streaming=true],[data-is-streaming=true]')].some(shown);
  const pack = (body, complete) => ({
    Text: body.length > 50000 ? '' : body,
    Complete: complete, Busy: busy, TooLong: body.length > 50000
  });
  const tag = 'MD-' + key;
  const root = document.querySelector('main,[role="main"]') || document.body;
  if (!root) return null;
  const assistant = '[data-message-author-role="assistant"],[data-role="assistant"],' +
    '[data-testid="assistant-message"],[data-testid="assistant-response"],[data-testid="message-assistant"]';
  const user = '[data-message-author-role="user"],[data-role="user"],[data-testid="user-message"],[data-testid="message-user"]';
  const nodes = [...root.querySelectorAll(assistant + ',' + user)].filter(shown);
  const extract = text => {
    const lines = text.replace(/\r/g, '').split('\n');
    const clean = s => s.trim().replace(/^[*\x60]+|[*\x60]+$/g,'').trim();
    // The prompt mentions both markers inline. Never import that instruction as a reply.
    const start = lines.findLastIndex(s => clean(s) === tag + '-BEGIN');
    if (start < 0) return null;
    const end = lines.findIndex((s, i) => i > start && clean(s) === tag + '-END');
    if (end < 0) return pack('', false);
    const body = lines.slice(start + 1, end).join('\n').trim();
    return body ? pack(body, true) : null;
  };
  for (const node of nodes.slice(-12).reverse()) {
    if (!node.matches(assistant) || node.closest(user)) continue;
    const found = extract(node.innerText || '');
    if (found) return found;
  }
  // Unlabelled renderers are supported only when both delimiters match.
  const bounded = extract(root.innerText || '');
  if (bounded) return bounded;
  const lastUser = nodes.findLastIndex(el => el.matches(user));
  if (lastUser < 0 || !nodes[lastUser].innerText.includes('小组任务 ' + tag)) return null;
  const subsequent = nodes.slice(lastUser + 1).filter(el => el.matches(assistant) && !el.closest(user));
  if (subsequent.length !== 1) return null;
  const body = (subsequent[0].innerText || '').trim();
  return body && !body.includes(tag) ? pack(body, false) : null;
})
