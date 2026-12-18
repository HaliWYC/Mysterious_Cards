using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;

// One lifetime per hosted room. No credentials on the command line, in
// PlayerPrefs or in logs. Closing the stdin pipe also covers a crashed Player.
internal sealed class DesktopRoomHost : IDisposable
{
    private readonly TaskCompletionSource<bool> stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile string status = "正在启动本机房间服务…";
    private volatile string error;
    private volatile string url;
    internal string Status => status;
    internal string Error => error;
    internal string Url => url;
    internal string Port { get; private set; }
    internal Task Lifetime { get; } = Task.CompletedTask;

    internal DesktopRoomHost()
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        const string rid = "win-x64";
        const string executable = "Cards.Server.exe";
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        string rid = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ||
            SystemInfo.processorType.StartsWith("Apple", StringComparison.OrdinalIgnoreCase)
            ? "osx-arm64" : "osx-x64";
        const string executable = "Cards.Server";
#else
        error = "当前平台暂不支持创建临时房间";
#endif
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
#if UNITY_EDITOR
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs"));
#else
        string root = Application.streamingAssetsPath;
#endif
        string folder = Path.Combine(root, "RoomHost", rid);
        Lifetime = Task.Run(() => Run(folder, Path.Combine(folder, executable)));
#endif
    }

    public void Dispose() => stop.TrySetResult(true);

    private async Task Run(string folder, string executable)
    {
        try
        {
            if (stop.Task.IsCompleted) return;
            if (!File.Exists(executable) || !File.Exists(Path.Combine(folder, "game.json")))
            {
#if UNITY_EDITOR
                error = "未找到开服工具，请先运行 Server/prepare-host.sh";
#else
                error = Explain("MISSING");
#endif
                return;
            }
            using var server = new Process
            {
                StartInfo = new ProcessStartInfo(executable, "--desktop-host")
                {
                    WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
                }
            };
            if (!server.Start()) { error = Explain("SERVER"); return; }
            try
            {
                // Drain diagnostics without echoing child output or invitation URLs.
                server.BeginErrorReadLine();
                var reader = ReadControl(server.StandardOutput);
                var timeout = Task.Delay(TimeSpan.FromSeconds(90));
                var completed = await Task.WhenAny(reader, stop.Task, timeout).ConfigureAwait(false);
                if (completed == timeout && url != null)
                    completed = await Task.WhenAny(reader, stop.Task).ConfigureAwait(false);
                if (completed == reader)
                    await reader.ConfigureAwait(false);
                if (!stop.Task.IsCompleted && error == null)
                    error = Explain(completed == timeout ? "TIMEOUT" : url == null ? "SERVER" : "STOPPED");
            }
            finally
            {
                try { server.StandardInput.Close(); }
                catch (IOException) { }
                if (!server.WaitForExit(5000)) server.Kill();
            }
        }
        catch (Exception e)
        {
            if (!stop.Task.IsCompleted && error == null)
            {
                error = Explain("SERVER");
                UnityEngine.Debug.LogWarning("[RoomHost] " + e.GetType().Name);
            }
        }
    }

    private async Task ReadControl(StreamReader input)
    {
        while (!stop.Task.IsCompleted)
        {
            string line = await input.ReadLineAsync().ConfigureAwait(false);
            if (line == null) return;
            if (!line.StartsWith("MC_HOST ", StringComparison.Ordinal)) continue;
            var fields = line.Split(' ');
            switch (fields[1])
            {
                case "STARTING": break;
                case "TUNNEL": status = "正在连接 Cloudflare，可随时取消…"; break;
                case "READY" when fields.Length == 4 && url == null:
                    if (!Uri.TryCreate(fields[3], UriKind.Absolute, out var remote) ||
                        TunnelInvite.SocketAddress(remote, fields[3], fields[2]) == remote)
                    { error = Explain("SERVER"); return; }
                    Port = fields[2];
                    status = "正在创建房间…";
                    url = fields[3];
                    break;
                case "ERROR" when fields.Length == 3:
                    error = Explain(fields[2]);
                    return;
                default: error = Explain("SERVER"); return;
            }
        }
    }

    private static string Explain(string code) => code switch
    {
        "MISSING" => "缺少开服组件，请重新完整解压游戏包",
        "RATE_LIMIT" => "Cloudflare 暂时限制建房（429），请稍后再试",
        "TIMEOUT" => "创建房间超时，请检查网络后重试",
        "TUNNEL" => "无法建立 Cloudflare 隧道，请检查网络后重试",
        "STOPPED" => "房间服务或隧道已停止，请重新建房并发送新邀请",
        _ => "无法启动本机服务，请确认游戏已完整解压且允许运行"
    };
}
