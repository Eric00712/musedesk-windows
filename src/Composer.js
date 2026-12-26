// Adapted for MuseDesk from 叠号 webview_scripts.rs and site_adapters.rs.
// Copyright 2026 ldjx7. Apache-2.0. Local changes: exact destination checks,
// unique composer, staged insert/click, no generic keypress or automatic approval.
((action, promptText, expectedUrl) => {
  'use strict';
  if (window !== window.top || !['https://muse.ai', 'https://www.muse.ai'].includes(location.origin)
      || location.href !== expectedUrl) return 'changed';

  const isVisibleEl = (el, minW = 16, minH = 12) => {
    if (!el || !el.isConnected) return false;
    const r = el.getBoundingClientRect();
    if (r.width < minW || r.height < minH) return false;
    let cur = el;
    for (let d = 0; cur && cur.nodeType === 1 && d < 8; d++) {
      try {
        const st = getComputedStyle(cur);
        if (st.display === 'none' || st.visibility === 'hidden') return false;
        const op = parseFloat(st.opacity);
        if (!Number.isNaN(op) && op < 0.05) return false;
      } catch (_) {}
      cur = cur.parentElement;
    }
    return true;
  };
  const isUsableComposer = (el) => {
    if (!el || el.disabled || el.readOnly) return false;
    if (el.getAttribute('aria-disabled') === 'true') return false;
    if (el.getAttribute('contenteditable') === 'false') return false;
    const type = (el.getAttribute('type') || '').toLowerCase();
    if (type === 'hidden' || type === 'password' || type === 'email' || type === 'search') return false;
    const ph = ((el.getAttribute('placeholder') || el.getAttribute('aria-label') || '') + '').toLowerCase();
    if (/\b(search|filter)\b|搜索|筛选/.test(ph)) return false;
    return isVisibleEl(el, 80, 16);
  };
  const isUsableSendBtn = (b) => {
    if (!b || b.disabled || b.getAttribute('aria-disabled') === 'true') return false;
    if (!isVisibleEl(b, 16, 16)) return false;
    const label = ((b.getAttribute('aria-label') || '') + ' ' + (b.getAttribute('title') || '') + ' ' + (b.getAttribute('data-testid') || '') + ' ' + (b.innerText || '')).trim().toLowerCase();
    if (/stop|停止|attach|upload|voice|mic|record|menu|上传|附件|附加|语音|录音|听写|dictat|模型/.test(label)) return false;
    return true;
  };

  const visible = selector => [...document.querySelectorAll(selector)].filter(el => isVisibleEl(el));
  if (visible('input[type="password"], input[type="email"], input[autocomplete="one-time-code"], input[autocomplete="username"]').length)
    return 'login';
  if (visible('dialog[open], [role="dialog"], [role="alertdialog"], [aria-modal="true"]').length)
    return 'dialog';
  if (visible('button[aria-label*="停止"],button[data-testid*="stop" i],button[aria-label*="Stop" i]').length)
    return 'busy';

  const candidates = [...document.querySelectorAll(
    'textarea[placeholder*="消息"],textarea[placeholder*="message" i],textarea,[contenteditable="true"],[contenteditable="plaintext-only"]'
  )].filter(el => isUsableComposer(el) && !el.closest('nav,aside,[role="search"],[role="navigation"]'));
  if (candidates.length !== 1) return candidates.length ? 'ambiguous' : 'missing';
  const composer = candidates[0];
  const hint = ['name','placeholder','aria-label','data-placeholder','autocomplete'].map(k => composer.getAttribute(k) || '').join(' ');
  if (/sign in|log in|password|otp|phone|email|验证码|密码|邮箱|手机号|feedback|反馈|comment|评论|搜索|search/i.test(hint))
    return 'missing';

  const textarea = composer.tagName === 'TEXTAREA';
  const read = () => (textarea ? composer.value : composer.innerText).replace(/\r\n?/g, '\n');
  const form = composer.closest('form');
  const scopes = [];
  for (let cur = composer.parentElement; cur && cur !== document.body && scopes.length < 6; cur = cur.parentElement) {
    scopes.push(cur);
    if (cur === form || cur.tagName === 'MAIN') break;
  }
  const area = form || scopes[Math.min(scopes.length - 1, 2)] || composer;
  if ([...area.querySelectorAll('input[type="file"]')].some(el => el.files?.length)
      || area.querySelector('[data-testid*="attachment-preview" i], [aria-label*="Remove attachment" i], [aria-label*="移除附件"]'))
    return 'attachment';

  if (action === 'insert' || action === 'check') {
    if (read().trim()) return 'draft';
    if (action === 'check') return 'ready';
    if (!promptText.trim() || (textarea && composer.maxLength >= 0 && promptText.length > composer.maxLength))
      return 'length';
    composer.focus();
    if (location.href !== expectedUrl || !isUsableComposer(composer) || read().trim()) return 'changed';
    if (textarea) {
      const desc = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value');
      if (!desc || typeof desc.set !== 'function') return 'manual';
      desc.set.call(composer, promptText);
      composer.dispatchEvent(new InputEvent('input', {
        bubbles: true, inputType: 'insertText', data: promptText
      }));
      composer.dispatchEvent(new Event('change', { bubbles: true }));
    } else {
      const sel = window.getSelection();
      if (!sel) return 'manual';
      sel.removeAllRanges();
      const range = document.createRange();
      range.selectNodeContents(composer);
      sel.addRange(range);
      // Let the site's editor update its own document model. Never inject HTML.
      document.execCommand('insertText', false, promptText);
    }
    return 'inserted';
  }

  if (action !== 'submit' || !promptText.trim() || read() !== promptText) return 'manual';
  const sendLabel = /^(?:send(?: message| prompt| request| to muse)?|submit(?: message| prompt)?|发送(?:消息|给 Muse)?|提交(?:消息)?|提问)(?:\s*[(（](?:enter|回车)[)）])?$/i;
  for (const scope of scopes) {
    const buttons = [...scope.querySelectorAll('button,[role="button"]')].filter(b => {
      if (!isUsableSendBtn(b)) return false;
      const names = [b.getAttribute('aria-label'), b.getAttribute('title'), b.innerText]
        .map(s => (s || '').trim()).filter(Boolean);
      if (names.some(s => /approve|allow|sign in|login|授权|确认|允许|登录|购买|支付/i.test(s))) return false;
      if (names.some(s => sendLabel.test(s))) return true;
      const testId = b.getAttribute('data-testid') || '';
      if (/^(?:composer-)?send(?:-message)?(?:-button)?$/i.test(testId)) return true;
      return !names.length && !testId && form && b.form === form && b.getAttribute('type') === 'submit';
    });
    if (buttons.length > 1) return 'manual';
    if (buttons.length === 1) {
      if (location.href !== expectedUrl || !isUsableComposer(composer) || read() !== promptText) return 'changed';
      buttons[0].click();
      return 'clicked';
    }
  }
  return 'wait';
})
