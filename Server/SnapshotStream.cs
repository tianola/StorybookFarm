#nullable enable
using System.Net.WebSockets;
using System.Text.Json;
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// One open /api/stream socket. It sends the session's snapshot at a fixed rate until the client
// closes, the session expires (closed with 4401 so the client knows to join again) or the server
// stops. Every frame is a full FarmSnapshot, the same JSON GET /api/farm returns, so a client can
// switch between push and poll without a second parser.
public static class SnapshotStream
{
    public const int DefaultHz = 10;
    public const WebSocketCloseStatus SessionExpired = (WebSocketCloseStatus)4401;

    public static async Task RunAsync(WebSocket socket, FarmService service, ServerDiagnostics diagnostics,
        string token, FarmSnapshot first, TimeSpan period, CancellationToken stopping)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var cancel = linked.Token;
        // The client sends nothing but close frames; reading them is how a closed tab is noticed.
        var reader = DrainAsync(socket, linked);
        try
        {
            await SendAsync(socket, first, diagnostics, cancel);
            using var timer = new PeriodicTimer(period);
            while (socket.State == WebSocketState.Open && await timer.WaitForNextTickAsync(cancel))
            {
                var next = service.GetFarm(token);
                if (next.StatusCode != 200 || next.Value is null)
                {
                    await socket.CloseOutputAsync(SessionExpired, "Session expired. Join again.", CancellationToken.None);
                    break;
                }
                await SendAsync(socket, next.Value, diagnostics, cancel);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            linked.Cancel();
            try { await reader; } catch { }
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,
                        stopping.IsCancellationRequested ? "Server stopping." : "Bye.", CancellationToken.None);
                }
                catch (WebSocketException) { }
            }
        }
    }

    private static async Task SendAsync(WebSocket socket, FarmSnapshot snapshot, ServerDiagnostics diagnostics,
        CancellationToken cancel)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, HttpJson.Replies);
        diagnostics.ObserveSnapshotBytes(bytes.Length);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancel);
    }

    private static async Task DrainAsync(WebSocket socket, CancellationTokenSource linked)
    {
        var buffer = new byte[256];
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(buffer, linked.Token);
                if (result.MessageType == WebSocketMessageType.Close) break;
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            linked.Cancel();
        }
    }
}
