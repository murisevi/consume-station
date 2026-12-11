using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConsumeStation.Models;

namespace ConsumeStation.Services;

public sealed class LocalIngestServer : IDisposable
{
    private readonly StateStore _store;
    private readonly Func<string> _getToken;
    private readonly Func<string, Task> _onIngestAccepted;
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    public int Port { get; }
    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public LocalIngestServer(
        StateStore store,
        int port,
        Func<string> getToken,
        Func<string, Task> onIngestAccepted)
    {
        _store = store;
        Port = port;
        _getToken = getToken;
        _onIngestAccepted = onIngestAccepted;
    }

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        try
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _listener.Start();
            _cts = new CancellationTokenSource();
            IsRunning = true;
            LastError = null;
            _loopTask = Task.Run(() => ListenLoopAsync(_cts.Token));
        }
        catch (Exception ex)
        {
            IsRunning = false;
            LastError = ex.Message;
        }
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { IsListening: true })
        {
            try
            {
                var ctx = await _listener.GetContextAsync().WaitAsync(ct);
                _ = Task.Run(() => HandleRequestAsync(ctx), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch
            {
                // Keep listener alive on transient socket errors.
            }
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext ctx)
    {
        try
        {
            var req = ctx.Request;
            var res = ctx.Response;
            res.ContentType = "application/json; charset=utf-8";

            var path = (req.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();

            if (req.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            if (req.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase) && path == "/health")
            {
                await WriteJsonAsync(res, 200, new { ok = true, service = "consume-station" });
                return;
            }

            if (req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase) && path == "/ingest")
            {
                var suppliedToken = req.Headers["X-Consume-Token"] ?? "";
                var expectedToken = _getToken();
                if (!SecureEquals(suppliedToken, expectedToken))
                {
                    await WriteJsonAsync(res, 401, new { ok = false, error = "invalid_token" });
                    return;
                }

                if (req.ContentLength64 > 65536)
                {
                    await WriteJsonAsync(res, 413, new { ok = false, error = "payload_too_large" });
                    return;
                }

                using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync();
                var payload = JsonSerializer.Deserialize<IngestPayload>(body, JsonDefaults.Options);
                if (payload is null || StateStore.NormalizeProviderId(payload.Provider) is not { } providerId)
                {
                    await WriteJsonAsync(res, 400, new { ok = false, error = "invalid_provider_or_payload" });
                    return;
                }

                _store.WriteIngestFile(payload);
                await _onIngestAccepted(providerId);
                await WriteJsonAsync(res, 200, new { ok = true, provider = providerId });
                return;
            }

            await WriteJsonAsync(res, 404, new { ok = false, error = "not_found" });
        }
        catch (Exception ex)
        {
            try
            {
                await WriteJsonAsync(ctx.Response, 500, new { ok = false, error = ex.Message });
            }
            catch
            {
                // Ignore response write failure.
            }
        }
    }

    private static bool SecureEquals(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return false;
        }

        var ba = Encoding.UTF8.GetBytes(a);
        var bb = Encoding.UTF8.GetBytes(b);
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }

    private static async Task WriteJsonAsync(HttpListenerResponse res, int statusCode, object payload)
    {
        res.StatusCode = statusCode;
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonDefaults.Options));
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
        res.Close();
    }

    public void Dispose()
    {
        IsRunning = false;
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _cts?.Dispose();
    }
}
