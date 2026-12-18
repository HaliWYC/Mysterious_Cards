using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

[assembly: InternalsVisibleTo("RoomTests")]

namespace Cards.Server;

// A single desktop room session. The game owns stdin and reads only the MC_HOST
// protocol from stdout. Never forward connector diagnostics or invite keys to logs.
internal static class DesktopHost
{
    internal static async Task<int> Run()
    {
        try
        {
            Console.WriteLine("MC_HOST STARTING");
            if (!Console.IsInputRedirected || !Console.IsOutputRedirected)
                return Error("SERVER");

            string executable = Path.Combine(AppContext.BaseDirectory,
                OperatingSystem.IsWindows() ? "cloudflared.exe" : "cloudflared");
            if (!File.Exists(executable)) return Error("MISSING");

            string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            await using var app = Program.Build([], null, key);
            await app.StartAsync();
            try
            {
                var origin = new Uri(app.Urls.Single());
                if (origin.Host != "127.0.0.1" || origin.Port == 0 || origin.Scheme != "http")
                    return Error("SERVER");
                // Console.ReadLineAsync can block synchronously on redirected stdin.
                // A closed pipe (game quit or crashed) and an explicit stop both end hosting.
                Task stop = Task.WhenAny(Task.Run(Console.ReadLine),
                    Task.Delay(Timeout.Infinite, app.Lifetime.ApplicationStopping));
                return await Connect(executable, origin, key, stop);
            }
            finally
            {
                await app.StopAsync(TimeSpan.FromSeconds(2));
            }
        }
        catch (Exception)
        {
            return Error("SERVER");
        }
    }

    private static int Error(string code)
    {
        Console.WriteLine("MC_HOST ERROR " + code);
        return 1;
    }

    private static async Task<int> Connect(string executable, Uri origin, string key, Task stop)
    {
        Console.WriteLine("MC_HOST TUNNEL");
        var folder = Directory.CreateTempSubdirectory("MC-Host-");
        using var connector = new Process();
        try
        {
            connector.StartInfo = ConnectorInfo(executable, folder.FullName, origin);
            var progress = new Registration();
            connector.ErrorDataReceived += (_, e) => progress.Read(e.Data);
            connector.OutputDataReceived += (_, e) => progress.Read(e.Data);
            if (stop.IsCompleted) return 0;
            if (!connector.Start()) return Error("TUNNEL");
            AppDomain.CurrentDomain.ProcessExit += Shutdown;
            connector.StandardInput.Close();
            connector.BeginOutputReadLine();
            connector.BeginErrorReadLine();

            var exited = connector.WaitForExitAsync();
            Task timeout = Task.Delay(TimeSpan.FromSeconds(65));
            await Task.WhenAny(stop, exited, progress.Result, timeout);
            if (stop.IsCompleted) return 0;
            if (progress.Result.IsCompleted && await progress.Result == null) return Error("RATE_LIMIT");
            if (exited.IsCompleted) return Error("TUNNEL");
            if (!progress.Result.IsCompleted) return Error("TIMEOUT");

            Console.WriteLine($"MC_HOST READY {origin.Port} {await progress.Result}/ws/{key}");
            await Task.WhenAny(stop, exited);
            if (!stop.IsCompleted) return Error("STOPPED");
            // The joiner may still be receiving the host's final leave snapshot.
            await Task.Delay(400);
            return 0;
        }
        catch (Exception)
        {
            return Error("TUNNEL");
        }
        finally
        {
            Shutdown(null, EventArgs.Empty);
            AppDomain.CurrentDomain.ProcessExit -= Shutdown;
            try { folder.Delete(recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Shutdown(object sender, EventArgs args)
        {
            try
            {
                if (!connector.HasExited) connector.Kill();
                connector.WaitForExit(1500);
            }
            catch (InvalidOperationException) { } // Not started, or already disposed.
            catch (System.ComponentModel.Win32Exception) { } // Exited while being stopped.
        }
    }

    internal static ProcessStartInfo ConnectorInfo(string executable, string folder, Uri origin)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
            ArgumentList = { "tunnel", "--no-autoupdate", "--metrics", "127.0.0.1:0",
                "--grace-period", "2s", "--url", origin.GetLeftPart(UriPartial.Authority) }
        };
        // Do not inherit any tunnel credentials, endpoint overrides or user config.
        info.Environment.Clear();
        if (OperatingSystem.IsWindows())
        {
            info.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            info.Environment["WINDIR"] = info.Environment["SystemRoot"];
        }
        foreach (var variable in new[] { "HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "TMPDIR", "TEMP", "TMP" })
            info.Environment[variable] = folder;
        return info;
    }

    // cloudflared can announce the hostname before it has a working edge connection.
    internal sealed class Registration
    {
        private static readonly Regex Host = new(
            @"(?:^|\s)https://([a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com)(?=\s|$)");
        private readonly TaskCompletionSource<string> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string url;
        private bool registered;
        internal Task<string> Result => result.Task;

        internal void Read(string line)
        {
            if (line == null || Result.IsCompleted) return;
            lock (result) // The two redirected output streams arrive independently.
            {
                if (line.Contains("status 429") || line.Contains("status code 429") ||
                    line.Contains("Too Many Requests", StringComparison.OrdinalIgnoreCase))
                    result.TrySetResult(null);
                if (url == null && Host.Match(line) is { Success: true } match)
                    url = "wss://" + match.Groups[1].Value;
                registered |= line.Contains("Registered tunnel connection");
                if (registered && url != null) result.TrySetResult(url);
            }
        }
    }
}
