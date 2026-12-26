// Read just the visible billing widgets. Never infer quota from a conversation.
(expectedUrl => {
  if (window !== window.top || location.href !== expectedUrl ||
      !['https://muse.ai','https://www.muse.ai'].includes(location.origin)) return null;
  const widgets = document.querySelectorAll(
    '[data-testid*="usage" i],[data-testid*="quota" i],[data-testid*="subscription" i],' +
    '[class*="usage" i],[aria-label*="usage" i],[aria-label*="用量"],[aria-label*="额度"],' +
    '[role="dialog"],[role="menu"],[data-testid*="billing" i],aside'
  );
  for (const el of widgets) {
    if (!el.getClientRects().length || el.closest('[data-message-author-role],article,[data-role="assistant"],[contenteditable="true"]')
        || el.querySelector('[data-message-author-role],[data-role="user"],[data-role="assistant"],article')) continue;
    const raw = (el.innerText || '').trim();
    if (raw.length > 1600) continue;
    const label = [el.className,el.getAttribute('aria-label'),el.getAttribute('data-testid'),raw].join(' ');
    if (!/usage|quota|subscription|billing|额度|用量|订阅|使用量/i.test(label)) continue;
    const reset = raw.split(/\r?\n/).map(x => x.trim()).find(x => /重置|resets?\b/i.test(x) && x.length <= 64) || '';
    if (/unlimited|无限额度|不限量/i.test(raw)) return { state: 'unlimited', reset };
    if (/quota depleted|额度已用尽|额度耗尽/i.test(raw)) return { state: 'depleted', reset };
    const text = raw.replace(/\s+/g,' ');
    const percent = text.match(/(?:^|[^\d.])(\d{1,3}(?:\.\d+)?)\s*%/g) || [];
    if (percent.length !== 1) continue;
    const used = /(?:已用|已使用|已消耗|used)(?:本月额度的|额度的|了)?\s*[:：]?\s*(\d+(?:\.\d+)?)\s*%/i.exec(text)
      || /(\d+(?:\.\d+)?)\s*%\s*(?:of (?:the )?(?:daily|weekly|monthly) limit )?(?:used|consumed|已用|已使用)/i.exec(text);
    const left = /(?:剩余(?:额度)?|remaining|available)\s*[:：]?\s*(\d+(?:\.\d+)?)\s*%/i.exec(text)
      || /(\d+(?:\.\d+)?)\s*%\s*(?:remaining|left|available|剩余)/i.exec(text);
    if (!!used === !!left) continue;
    const n = Number((used || left)[1]);
    if (n >= 0 && n <= 100) return { remaining: Math.round((used ? 100 - n : n) * 10) / 10, reset };
  }
  return null;
})
