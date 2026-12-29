namespace Loupedeck.AgentDeckPlugin.Server
{
    using System;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public sealed class LocalHookServer : IDisposable
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false,
        };

        private readonly AgentStateStore _store;
        private readonly AgentDeckConfig _config;
        private HttpListener _listener;
        private CancellationTokenSource _cts;
        private Task _acceptLoop;

        public LocalHookServer(AgentStateStore store, AgentDeckConfig config)
        {
            this._store = store;
            this._config = config;
        }

        public void Start()
        {
            this._cts = new CancellationTokenSource();
            this._listener = new HttpListener();
            this._listener.Prefixes.Add($"http://127.0.0.1:{this._config.Port}/");
            this._listener.Start();
            this._acceptLoop = Task.Run(() => this.AcceptLoopAsync(this._cts.Token));
        }

        public void Stop()
        {
            try
            {
                this._cts?.Cancel();
                if (this._listener != null && this._listener.IsListening)
                {
                    this._listener.Stop();
                }
                this._listener?.Close();
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "LocalHookServer.Stop encountered an error");
            }
        }

        public void Dispose()
        {
            this.Stop();
            this._cts?.Dispose();
            this._listener = null;
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && this._listener != null && this._listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await this._listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (HttpListenerException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "LocalHookServer accept error");
                    await Task.Delay(200, ct).ConfigureAwait(false);
                    continue;
                }

                // Handle each request concurrently so long-polling /api/permission-request never blocks /api/event or /api/status
                _ = Task.Run(() => this.HandleRequestAsync(ctx, ct), ct);
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext ctx, CancellationToken ct)
        {
            try
            {
                var path = (ctx.Request.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
                var method = ctx.Request.HttpMethod.ToUpperInvariant();

                if (method == "GET" && (path == "/api/status" || path == ""))
                {
                    await WriteJsonAsync(ctx.Response, 200, this._store.BuildStatusDto()).ConfigureAwait(false);
                    return;
                }

                if (method == "POST" && path == "/api/event")
                {
                    var body = await ReadBodyAsync(ctx.Request).ConfigureAwait(false);
                    var payload = JsonSerializer.Deserialize<HookEventPayload>(body, JsonOptions);
                    if (payload == null)
                    {
                        await WriteJsonAsync(ctx.Response, 400, new { ok = false, error = "Invalid JSON payload" }).ConfigureAwait(false);
                        return;
                    }

                    this._store.ApplyEvent(payload);
                    await WriteJsonAsync(ctx.Response, 200, new { ok = true }).ConfigureAwait(false);
                    return;
                }

                if (method == "POST" && path == "/api/permission-request")
                {
                    var body = await ReadBodyAsync(ctx.Request).ConfigureAwait(false);
                    var payload = String.IsNullOrWhiteSpace(body)
                        ? new PermissionRequestPayload()
                        : JsonSerializer.Deserialize<PermissionRequestPayload>(body, JsonOptions) ?? new PermissionRequestPayload();

                    if (this._store.AutoApprove)
                    {
                        var autoDecision = new PermissionDecision { Behavior = "allow", Source = "auto-approve" };
                        await WriteJsonAsync(ctx.Response, 200, autoDecision).ConfigureAwait(false);
                        return;
                    }

                    var pending = this._store.EnqueuePermissionRequest(payload);
                    var timeoutMs = Math.Max(5, this._config.PermissionTimeoutSeconds) * 1000;

                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeoutCts.CancelAfter(timeoutMs);

                    PermissionDecision decision;
                    try
                    {
                        decision = await pending.Completion.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        this._store.RemovePendingPermission(pending.Id, resetStateIfEmpty: true);
                        decision = new PermissionDecision
                        {
                            Behavior = "fallback",
                            Message = ct.IsCancellationRequested ? "Plugin unloaded" : "Timed out waiting for keypad",
                            Source = "timeout",
                        };
                    }

                    await WriteJsonAsync(ctx.Response, 200, decision).ConfigureAwait(false);
                    return;
                }

                await WriteJsonAsync(ctx.Response, 404, new { ok = false, error = "Not found" }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                PluginLog.Error(ex, "LocalHookServer request error");
                try
                {
                    await WriteJsonAsync(ctx.Response, 500, new { ok = false, error = ex.Message }).ConfigureAwait(false);
                }
                catch
                {
                    // Ignore double-fault on closed socket
                }
            }
        }

        private static async Task<String> ReadBodyAsync(HttpListenerRequest req)
        {
            using var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
            return await reader.ReadToEndAsync().ConfigureAwait(false);
        }

        private static async Task WriteJsonAsync(HttpListenerResponse resp, Int32 statusCode, Object dto)
        {
            var json = JsonSerializer.Serialize(dto, JsonOptions);
            var bytes = Encoding.UTF8.GetBytes(json);
            resp.StatusCode = statusCode;
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
            resp.OutputStream.Close();
        }
    }
}
