<img src="assets/icon.svg" width="56" height="56" alt="">

# Consume Station

Panel nativo ligero para **Windows 11** que unifica en un solo vistazo (bandeja del sistema + atajo global `Alt+Q` + *Mini-Pill* opcional) el **porcentaje de cuota restante** y el **tiempo exacto de renovación** de tus modelos de **Codex**, **Claude Code** y **Gemini / Antigravity**.

Diseñado con filosofía **pasivo primero, oficial siempre** para evitar bloqueos `429` y sanciones de ToS.

## Qué incluye

- **Host nativo Windows 11 (.NET 10 + WebView2)** con icono dinámico de 3 barras en la bandeja, flyout anclado sobre la barra de tareas, atajo global `Alt+Q`, autoarranque y **Mini-Pill flotante** arrastrable.
- **Adaptadores seguros por proveedor**:
  - **Codex (OpenAI)**: consulta oficial vía `codex app-server` JSON-RPC (`account/rateLimits/read`), autodetectando automáticamente `codex.exe` en `PATH`, `npm` o la extensión oficial de VS Code/Cursor, con respaldo pasivo en `~/.codex/sessions/**/*.jsonl`.
  - **Claude Code (Anthropic)**: instalador en 1 clic del hook oficial `statusLine` en `~/.claude/settings.json` (conservando tu configuración previa) + puente pasivo de navegador para `claude.ai/settings/usage` + lectura pasiva de actividad local (`~/.claude/projects/**/*.jsonl`).
  - **Gemini / Antigravity (Google)**: detección del CLI oficial `agy` (`agy -p "/usage" --output-format json` con caché ≥10 min) + actividad local en `~/.gemini/antigravity` y T3 Code + sincronización manual rápida.
- **Motor de ritmo (*pace*) y recomendación instantánea**: calcula si vas holgado, a ritmo alto o si tienes excedente aprovechable antes de un reset próximo.
- **Notificaciones ultra-selectivas**: avisa únicamente si un proveedor baja del **15%** o cuando uno agotado se renueva.
- **Puente pasivo de navegador** (`extensions/browser-bridge/`): extensión Manifest V3 para Edge/Chrome que sincroniza al instante cuando tú mismo visitas `claude.ai/settings/usage` o `chatgpt.com/codex/settings/usage`, sin polling ni lectura de cookies.

## Compilar y ejecutar

```powershell
# Compilar UI + ejecutable nativo en dist\ConsumeStation.exe y lanzarlo
.\scripts\build.ps1 -Launch
```

También puedes ejecutar las pruebas unitarias del núcleo y los parsers:

```powershell
dotnet test src/host.tests/ConsumeStation.Tests.csproj
```

## Activar el puente pasivo de navegador (opcional, recomendado si usas Claude desde T3 Code)

1. Abre `edge://extensions` o `chrome://extensions` y activa el **Modo de desarrollador**.
2. Haz clic en **Cargar descomprimida** y selecciona la carpeta `extensions/browser-bridge` (puedes abrirla en 1 clic desde **Ajustes → Abrir carpeta extensión** dentro de Consume Station).
3. Abre el icono de la extensión, pega el token copiado desde **Ajustes → Copiar token local** y guarda.
4. La próxima vez que abras `claude.ai/settings/usage`, Consume Station recibirá tu % exacto y cuenta atrás automáticamente.

## Consultar las cuotas desde el móvil

Abre Consume Station en Windows y comprueba la vista de solo lectura en `http://127.0.0.1:47833`. Esta vista requiere el runtime de ASP.NET Core 10, incluido en el SDK de .NET 10 usado para compilar el proyecto.

Conecta el PC y el móvil a la misma red de Tailscale. En el PC, ejecuta:

```powershell
tailscale serve --bg http://127.0.0.1:47833
```

Si Tailscale pide habilitar HTTPS para la red, sigue el enlace que indique. Abre en el móvil la URL HTTPS que muestra el comando. El PC debe permanecer encendido y Consume Station debe seguir ejecutándose.
