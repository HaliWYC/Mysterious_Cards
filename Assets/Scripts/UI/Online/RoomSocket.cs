using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Mysterious_Cards.Combat;
using Newtonsoft.Json;

// A socket owns its inbox. Abandoning it also abandons any late callbacks from the old room.
internal sealed class RoomSocket : IDisposable
{
    private readonly ClientWebSocket socket = new();
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim writer = new(1, 1);
    private readonly ConcurrentQueue<RoomReply> inbox = new();
    private int count;
    internal ConnectFailure? OpeningFailure { get; private set; }

    internal RoomSocket(Uri url, RoomRequest first)
    {
        _ = Task.Run(() => Run(url, first, stop.Token));
    }

    internal bool Read(out RoomReply reply)
    {
        if (!inbox.TryDequeue(out reply))
            return false;
        Interlocked.Decrement(ref count);
        return true;
    }

    private async Task Run(Uri url, RoomRequest first, CancellationToken token)
    {
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(9));
                try
                {
                    await socket.ConnectAsync(url, timeout.Token).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    // Set only before Write(first). A failed send or a lost reply may already occupy a seat.
                    OpeningFailure = InviteRetry.Classify(e);
                    Lost("connect " + OpeningFailure + " " + e.GetType().Name);
                    return;
                }
            }
            await Write(first, token).ConfigureAwait(false);
            var buffer = new byte[16384];
            using var message = new MemoryStream();
            while (!token.IsCancellationRequested)
            {
                var part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                if (part.MessageType != WebSocketMessageType.Text)
                    break;
                message.Write(buffer, 0, part.Count);
                if (message.Length > 1024 * 1024)
                    throw new InvalidDataException();
                if (!part.EndOfMessage)
                    continue;
                var json = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                var reply = JsonConvert.DeserializeObject<RoomReply>(json);
                if (reply == null || Interlocked.Increment(ref count) > 64)
                    throw new InvalidDataException();
                inbox.Enqueue(reply);
            }
            Lost("连接已关闭");
        }
        catch (Exception e)
        {
            Lost(e.GetType().Name);
        }
    }

    internal void Send(RoomRequest request) => _ = Write(request, stop.Token);

    private async Task Write(RoomRequest request, CancellationToken token)
    {
        try
        {
            var data = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(request));
            await writer.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Text, true, token)
                    .ConfigureAwait(false);
            }
            finally { writer.Release(); }
        }
        catch (Exception e) { Lost(e.GetType().Name); }
    }

    private void Lost(string reason)
    {
        if (!stop.IsCancellationRequested)
            inbox.Enqueue(new RoomReply { Op = "lost", Error = reason });
    }

    public void Dispose()
    {
        stop.Cancel();
        socket.Dispose();
    }
}
