using System;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;

internal static partial class CombatTests
{
    private static void RunInviteTests()
    {
        // 只构造异常，不解析域名、不建立连接。
        const string host = "sample.trycloudflare.com";
        const string key = "0123456789abcdef0123456789abcdef";
        const string code = "ABC234";
        const string sample = "wss://" + host + "/ws/" + key + "#" + code;

        Test("邀请错误", "从 WebSocket 内层异常识别域名、超时、证书、网络和握手失败", () =>
        {
            ConnectFailure Wrapped(Exception cause) => InviteRetry.Classify(new WebSocketException(sample, cause));
            Equal(ConnectFailure.Dns, Wrapped(new SocketException((int)SocketError.HostNotFound)));
            Equal(ConnectFailure.Dns, Wrapped(new WebException(sample, WebExceptionStatus.NameResolutionFailure)));
            Equal(ConnectFailure.Timeout, Wrapped(new SocketException((int)SocketError.TimedOut)));
            Equal(ConnectFailure.Timeout, InviteRetry.Classify(new OperationCanceledException()));
            Equal(ConnectFailure.Tls, Wrapped(new AuthenticationException(sample)));
            Equal(ConnectFailure.Tls, Wrapped(new WebException(sample, WebExceptionStatus.TrustFailure)));
            Equal(ConnectFailure.Network, Wrapped(new SocketException((int)SocketError.NetworkUnreachable)));
            Equal(ConnectFailure.Handshake, InviteRetry.Classify(new WebSocketException(sample)));
        });

        Test("邀请重试", "从首次加入起计时，间隔依次为 2、4、8、10 秒，90 秒后停止", () =>
        {
            const double start = 4321.5;
            double now = start;
            var retry = new InviteRetry(start);
            foreach (int delay in new[] { 2, 4, 8, 10, 10 })
            {
                now += 1; // 模拟每次握手耗时。
                Equal(true, retry.TrySchedule(now, ConnectFailure.Dns));
                Equal(now + delay, retry.RetryAt);
                now = retry.RetryAt;
            }
            Equal(false, retry.TrySchedule(start + 80, ConnectFailure.Timeout));
            Equal(false, new InviteRetry(start).TrySchedule(start + 90, ConnectFailure.Network));
        });

        Test("邀请终止", "证书失败或已连接后断开，不重复提交加入请求", () =>
        {
            Equal(false, new InviteRetry(0).TrySchedule(1, ConnectFailure.Tls));
            Equal(false, new InviteRetry(0).TrySchedule(1, null));
        });

        Test("邀请隐私", "连接提示不包含邀请域名、访问密钥或房间码", () =>
        {
            var retry = new InviteRetry(0);
            var failure = InviteRetry.Classify(new WebSocketException(sample));
            Equal(true, retry.TrySchedule(1, failure));
            Equal(false, string.IsNullOrWhiteSpace(retry.Message));
            Equal(false, string.IsNullOrWhiteSpace(retry.Advice));
            foreach (string value in new[] { host, key, code })
                Equal(false, (retry.Message + retry.Advice).Contains(value, StringComparison.OrdinalIgnoreCase));
        });
    }
}
