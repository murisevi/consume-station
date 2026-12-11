// Strictly passive DOM observer: runs ONLY when the user visits their own usage settings page.
// Makes zero external requests and never touches auth cookies or tokens.

(() => {
  const host = window.location.hostname;
  const provider = host.includes('claude.ai') ? 'claude' : host.includes('chatgpt.com') ? 'codex' : null;
  if (!provider) return;

  let lastSignature = '';
  let debounceTimer = null;

  function parseResetUnix(text) {
    const nowSec = Math.floor(Date.now() / 1000);

    // Match relative durations like "Resets in 3 hr 42 min", "in 4h 15m", "en 2 h 10 min", "in 5 days 4 hr"
    const rel = text.match(
      /(?:resets?\s+in|renueva\s+en|in)\s+(?:(\d+)\s*(?:d(?:ays?)?|d[ií]as?)\s*)?(?:(\d+)\s*(?:h(?:r|ours?|oras?)?)\s*)?(?:(\d+)\s*(?:m(?:in|ins?|inutes?|inutos?)?))?/i
    );
    if (rel && (rel[1] || rel[2] || rel[3])) {
      const secs =
        (Number(rel[1] || 0) * 86400) +
        (Number(rel[2] || 0) * 3600) +
        (Number(rel[3] || 0) * 60);
      if (secs > 0) return nowSec + secs;
    }

    // Match weekday + time like "Resets Thu 10:00 AM" or "Resets Fri at 14:30"
    const wk = text.match(
      /(?:resets?|renueva)\s+(?:on\s+)?(sun|mon|tue|wed|thu|fri|sat)[a-z]*[\s,]+(?:at\s+)?(\d{1,2}):(\d{2})\s*(am|pm)?/i
    );
    if (wk) {
      const days = ['sun', 'mon', 'tue', 'wed', 'thu', 'fri', 'sat'];
      const targetDay = days.indexOf(wk[1].toLowerCase().slice(0, 3));
      let hour = Number(wk[2]);
      const min = Number(wk[3]);
      const ampm = (wk[4] || '').toLowerCase();
      if (ampm === 'pm' && hour < 12) hour += 12;
      if (ampm === 'am' && hour === 12) hour = 0;

      const d = new Date();
      let delta = (targetDay - d.getDay() + 7) % 7;
      d.setDate(d.getDate() + delta);
      d.setHours(hour, min, 0, 0);
      if (d.getTime() <= Date.now()) {
        d.setDate(d.getDate() + 7);
      }
      return Math.floor(d.getTime() / 1000);
    }

    return null;
  }

  function extractFromPageText(text) {
    const blocks = text
      .split(/\n{2,}/)
      .map((b) => b.replace(/\s+/g, ' ').trim())
      .filter((b) => b.length > 0 && b.includes('%'));

    let primary = null;
    let secondary = null;

    // Also evaluate sliding windows of lines in case layout uses single newlines
    const lines = text.split('\n').map((l) => l.trim()).filter(Boolean);
    const chunks = [...blocks];
    for (let i = 0; i < lines.length; i++) {
      const slice = lines.slice(i, i + 4).join(' ');
      if (slice.includes('%')) chunks.push(slice);
    }

    for (const chunk of chunks) {
      const pctMatch = chunk.match(/(\d+(?:\.\d+)?)\s*%\s*(used|left|remaining|usado|restante|disponible)?/i);
      if (!pctMatch) continue;

      const value = Number(pctMatch[1]);
      if (Number.isNaN(value) || value < 0 || value > 100) continue;

      const qualifier = (pctMatch[2] || '').toLowerCase();
      const isLeft = qualifier === 'left' || qualifier === 'remaining' || qualifier === 'restante' || qualifier === 'disponible' ||
        /remaining|left|restante|disponible/i.test(chunk);

      const usedPercent = isLeft ? Math.round((100 - value) * 10) / 10 : value;
      const resetsAtUnix = parseResetUnix(chunk);

      const isPrimary = /current session|5[\s-]*hour|5h|sesi[oó]n actual/i.test(chunk);
      const isSecondary = /weekly|all models|7[\s-]*day|7d|semanal/i.test(chunk);

      if (isPrimary && !primary) {
        primary = {
          id: 'five_hour',
          label: 'Ventana 5h',
          usedPercent,
          windowDurationMins: 300,
          resetsAtUnix,
        };
      } else if (isSecondary && !secondary) {
        secondary = {
          id: 'seven_day',
          label: 'Ventana 7d',
          usedPercent,
          windowDurationMins: 10080,
          resetsAtUnix,
        };
      }
    }

    if (!primary && !secondary) return null;

    return {
      provider,
      source: 'browser_bridge',
      fetchedAtUnix: Math.floor(Date.now() / 1000),
      primary,
      secondary,
    };
  }

  function scanAndSync() {
    const text = document.body?.innerText || '';
    if (!text.includes('%')) return;

    const payload = extractFromPageText(text);
    if (!payload) return;

    const sig = JSON.stringify({
      p: payload.primary?.usedPercent,
      pr: payload.primary?.resetsAtUnix,
      s: payload.secondary?.usedPercent,
      sr: payload.secondary?.resetsAtUnix,
    });
    if (sig === lastSignature) return;
    lastSignature = sig;

    chrome.runtime.sendMessage({ type: 'PUSH_QUOTA', payload }, (resp) => {
      if (chrome.runtime.lastError || !resp?.ok) {
        // Allow retry if host wasn't reachable yet
        lastSignature = '';
      }
    });
  }

  function scheduleScan() {
    clearTimeout(debounceTimer);
    debounceTimer = setTimeout(scanAndSync, 900);
  }

  const observer = new MutationObserver(scheduleScan);
  observer.observe(document.body, { childList: true, subtree: true, characterData: true });
  scheduleScan();
})();
