const DEFAULT_PORT = 47832;

chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
  if (msg?.type === 'PUSH_QUOTA' && msg.payload) {
    handlePush(msg.payload)
      .then((res) => sendResponse(res))
      .catch((err) => sendResponse({ ok: false, error: String(err) }));
    return true;
  }

  if (msg?.type === 'CHECK_HEALTH') {
    checkHealth()
      .then((res) => sendResponse(res))
      .catch((err) => sendResponse({ ok: false, error: String(err) }));
    return true;
  }
});

async function getConfig() {
  const data = await chrome.storage.local.get(['token', 'port']);
  return {
    token: (data.token || '').trim(),
    port: Number(data.port) || DEFAULT_PORT,
  };
}

async function checkHealth() {
  const { port } = await getConfig();
  const res = await fetch(`http://127.0.0.1:${port}/health`, { method: 'GET' });
  return { ok: res.ok, status: res.status };
}

async function handlePush(payload) {
  const { token, port } = await getConfig();
  if (!token) {
    return { ok: false, error: 'missing_token' };
  }

  const res = await fetch(`http://127.0.0.1:${port}/ingest`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      'X-Consume-Token': token,
    },
    body: JSON.stringify(payload),
  });

  const body = await res.json().catch(() => ({}));
  if (res.ok) {
    await chrome.storage.local.set({
      lastSync: {
        provider: payload.provider,
        at: Date.now(),
        primaryRemaining: payload.primary?.remainingPercent ?? (100 - (payload.primary?.usedPercent ?? 0)),
      },
    });
  }
  return { ok: res.ok, status: res.status, body };
}
