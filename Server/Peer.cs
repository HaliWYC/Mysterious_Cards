using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using Mysterious_Cards.Combat;

namespace Cards.Server;

// One receive loop and one send loop per socket. Slow clients cannot hold the room lock.
internal sealed class Peer(WebSocket socket)
{
    internal static readonly JsonSerializerOptions Json = new() { IncludeFields = true, MaxDepth = 32 };
    private readonly Channel<byte[]> outgoing = Channel.CreateBounded<byte[]>(16);

    public void Send(RoomReply reply)
    {
        reply.SupportsDecks = true;
        reply.SupportsClownDeck = true;
        if (!outgoing.Writer.TryWrite(JsonSerializer.SerializeToUtf8Bytes(reply, Json)))
            socket.Abort();
    }

    public void Reject(string reason, string code = null) =>
        Send(new RoomReply { Op = "error", Error = reason, ErrorCode = code });

    internal async Task Run(RoomHub hub, CancellationToken stop)
    {
        var writer = Write(stop);
        try
        {
            await Read(hub, stop);
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or IOException)
        {
            // A broken connection is resumable, just like an unexpected close frame.
        }
        finally
        {
            hub.Disconnected(this);
            outgoing.Writer.TryComplete();
            await writer;
        }
    }

    private async Task Read(RoomHub hub, CancellationToken stop)
    {
        byte[] buffer = new byte[16 * 1024];
        long window = Environment.TickCount64;
        int requests = 0;
        while (socket.State == WebSocketState.Open)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(55));
            int used = 0;
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, used, buffer.Length - used), timeout.Token);
                if (part.MessageType == WebSocketMessageType.Close)
                    return;
                used += part.Count;
                if (part.MessageType != WebSocketMessageType.Text || (!part.EndOfMessage && used == buffer.Length))
                {
                    Reject("只接受不超过 16 KiB 的文本消息");
                    return;
                }
            } while (!part.EndOfMessage);

            if (Environment.TickCount64 - window >= 1000)
            {
                window = Environment.TickCount64;
                requests = 0;
            }
            if (++requests > 30)
            {
                Reject("操作过快，请稍后重连");
                return;
            }
            RoomRequest request;
            try
            {
                request = JsonSerializer.Deserialize<RoomRequest>(buffer.AsSpan(0, used), Json);
            }
            catch (JsonException)
            {
                Reject("请求格式错误");
                continue;
            }
            if (string.IsNullOrEmpty(request?.Op))
                Reject("缺少操作类型");
            else
                hub.Process(this, request);
        }
    }

    private async Task Write(CancellationToken stop)
    {
        try
        {
            await foreach (var message in outgoing.Reader.ReadAllAsync(stop))
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                await socket.SendAsync(message, WebSocketMessageType.Text, true, deadline.Token);
            }
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", stop);
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or IOException)
        {
            socket.Abort();
        }
    }
}
