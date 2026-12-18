using System;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;

internal enum ConnectFailure { Dns, Timeout, Tls, Network, Handshake }

// One click, one invitation. Never retry a join once the server may have received it.
internal sealed class InviteRetry
{
    private int delay = 2;
    internal double Deadline { get; }
    internal double RetryAt { get; private set; }
    internal string Message { get; private set; }
    internal string Advice { get; private set; }

    internal InviteRetry(double now) => Deadline = now + 90;

    internal bool TrySchedule(double now, ConnectFailure? failure)
    {
        (Message, Advice) = failure switch
        {
            ConnectFailure.Dns => ("无法解析房间域名", "可切换网络后重试，或由你建房邀请朋友"),
            ConnectFailure.Tls => ("安全连接验证失败", "请检查系统时间和网络后重试"),
            ConnectFailure.Timeout => ("连接房间超时", "请检查网络，确认房主仍在房间内"),
            ConnectFailure.Network => ("网络连接失败", "请检查网络，或由你建房邀请朋友"),
            ConnectFailure.Handshake => ("未能建立房间连接", "请确认房主仍在房间内，邀请为最新一份"),
            _ => ("未收到加入结果", "请让房主确认房间状态后再试")
        };
        if (failure is null or ConnectFailure.Tls || now + delay >= Deadline)
            return false;
        RetryAt = now + delay;
        delay = Math.Min(10, delay * 2);
        return true;
    }

    // Use typed errors only. WebSocket exception messages can contain the private URL.
    internal static ConnectFailure Classify(Exception exception)
    {
        for (var e = exception; e != null; e = e.InnerException)
        {
            switch (e)
            {
                case AuthenticationException:
                case WebException { Status: WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure }:
                    return ConnectFailure.Tls;
                case SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData
                    or SocketError.TryAgain or SocketError.NoRecovery }:
                case WebException { Status: WebExceptionStatus.NameResolutionFailure }:
                    return ConnectFailure.Dns;
                case TimeoutException:
                case OperationCanceledException:
                case SocketException { SocketErrorCode: SocketError.TimedOut }:
                case WebException { Status: WebExceptionStatus.Timeout }:
                    return ConnectFailure.Timeout;
                case SocketException:
                    return ConnectFailure.Network;
            }
        }
        return exception is WebSocketException ? ConnectFailure.Handshake : ConnectFailure.Network;
    }
}
