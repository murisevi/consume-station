const tokenInput = document.getElementById('token');
const saveBtn = document.getElementById('save');
const statusEl = document.getElementById('status');

async function refreshStatus() {
  const data = await chrome.storage.local.get(['token', 'lastSync']);
  if (data.token) {
    tokenInput.value = data.token;
  }

  chrome.runtime.sendMessage({ type: 'CHECK_HEALTH' }, (res) => {
    const syncText = data.lastSync
      ? ` · Última sync: ${data.lastSync.provider} (${Math.round(data.lastSync.primaryRemaining)}%)`
      : '';

    if (res?.ok) {
      statusEl.innerHTML = `<span class="ok">● Conectado a Consume Station</span>${syncText}`;
    } else {
      statusEl.innerHTML = `<span class="err">● Consume Station no detectado en 127.0.0.1:47832</span>`;
    }
  });
}

saveBtn.addEventListener('click', async () => {
  const token = tokenInput.value.trim();
  await chrome.storage.local.set({ token });
  statusEl.textContent = 'Token guardado. Probando...';
  refreshStatus();
});

refreshStatus();
