using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

public sealed class PhoneWebcamConfig
{
    public bool Enabled { get; set; }
    public bool AllowWifi { get; set; }
    public string Facing { get; set; } = "back";
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 720;
    public int Fps { get; set; } = 30;

    internal void Normalize()
    {
        Facing = Facing == "front" ? "front" : "back";
        (Width, Height, Fps) = Width == 640 ? (640, 480, 15) : (1280, 720, 30);
    }

    internal PhoneWebcamConfig ForWidget(string? facing) => facing is "front" or "back"
        ? new() { Enabled = Enabled, AllowWifi = AllowWifi, Facing = facing, Width = Width, Height = Height, Fps = Fps }
        : this;
}

public sealed partial class PhoneWebcam(ConfigStore config, UsbLink usb, PhoneMic mic, ILogger<PhoneWebcam> log) : BackgroundService
{
    private readonly object _gate = new();
    private Session? _active;
    private (string Serial, string Reason)? _failure;
    private readonly Func<Action, CancellationToken, Task>? _capture;

    internal PhoneWebcam(ConfigStore config, UsbLink usb, PhoneMic mic, ILogger<PhoneWebcam> log,
        Func<Action, CancellationToken, Task> capture) : this(config, usb, mic, log) => _capture = capture;

    private sealed class Session(string serial, string authorization, string deviceId, string widget, string facing)
    {
        public string Serial { get; } = serial;
        public string Authorization { get; } = authorization;
        public string DeviceId { get; } = deviceId;
        public string Widget { get; } = widget;
        public string Facing { get; } = facing;
        public string? NextFacing { get; set; }
        public CancellationTokenSource Cancel { get; } = new();
        public Task Work { get; set; } = Task.CompletedTask;
        public bool Streaming { get; set; }
    }

    public sealed record Status(string State, bool CanStart, bool CanStop, string? Reason = null, string? Transport = null,
        string? Facing = null, bool CanFlip = false);
    private sealed class Unavailable(string reason) : IOException(reason);

    internal static string? PanelSerial(AgentConfig cfg, IEnumerable<string> serials)
    {
        var keys = serials.Where(cfg.UsesUsbDevice).Take(2).ToArray();
        return keys is [var serial] && (!AgentConfig.IsNetworkSerial(serial) || cfg.PhoneWebcam.AllowWifi)
            ? serial : null;
    }

    private string? AuthenticatedSerial(AgentConfig cfg, string authorization) =>
        PanelSerial(cfg, usb.SerialsOf(authorization).Where(serial => usb.MatchesPhone(serial, authorization)));

    private static bool CaptureAllowed(AgentConfig cfg, string serial) =>
        cfg.PhoneWebcam.Enabled && cfg.UsesUsbDevice(serial)
        && (!AgentConfig.IsNetworkSerial(serial) || cfg.PhoneWebcam.AllowWifi);

    private static bool Allowed(AgentConfig cfg, Session session) =>
        CaptureAllowed(cfg, session.Serial)
        && PanelWidgets.Find(cfg, session.DeviceId, session.Widget, "phone-webcam")?.Bool("control") == true;

    private Status Snapshot(string? serial, string device, string widget)
    {
        var cfg = config.Get();
        if (!Supported && _capture is null) return new("unavailable", false, false, "unsupported-platform");
        if (serial is null) return new("unavailable", false, false, "usb-required");
        if (_active is { } active)
            return active.Serial != serial ? new("unavailable", false, false, "occupied")
                : active.Cancel.IsCancellationRequested ? new("stopping", false, false, Facing: active.Facing)
                : new(active.Streaming ? "streaming" : "starting", false, true, Facing: active.Facing,
                    CanFlip: active.Streaming && active.DeviceId == device && active.Widget == widget && Allowed(cfg, active));
        if (!cfg.PhoneWebcam.Enabled) return new("disabled", false, false, "disabled");
        var source = PanelWidgets.Find(cfg, device, widget, "phone-webcam");
        if (!CaptureAllowed(cfg, serial) || source?.Bool("control") != true)
            return new("unavailable", false, false, "control-required");
        var facing = cfg.PhoneWebcam.ForWidget(source.Str("facing")).Facing;
        return _failure is { } failure && failure.Serial == serial
            ? new("error", true, false, failure.Reason, Facing: facing)
            : new("ready", true, false, Transport: AgentConfig.IsNetworkSerial(serial) ? "wifi" : "usb", Facing: facing);
    }

    internal async Task<IResult> Request(HttpRequest request, string widget, string action, string? facing = null)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        var cfg = config.Get();
        var authorization = request.Headers.Authorization.ToString();
        var serial = request.HttpContext.Connection.LocalPort == usb.Port
            ? AuthenticatedSerial(cfg, authorization) : null;
        var device = request.Headers["X-PhoneBox-Device"].ToString();
        if (serial is null)
            return Results.Json(new Status("unavailable", false, false,
                cfg.PhoneWebcam.AllowWifi ? "adb-link-required" : "usb-required"), statusCode: 403);
        Task? stop = null;
        lock (_gate)
        {
            var state = Snapshot(serial, device, widget);
            if (action == "status") return Results.Json(state);
            if (action == "flip")
            {
                if (!state.CanFlip || _active is not { } active || active.Authorization != authorization)
                    return Results.Json(state, statusCode: 409);
                active.NextFacing = active.Facing == "front" ? "back" : "front";
                active.Cancel.Cancel();
                stop = active.Work;
            }
            else if (action == "stop")
            {
                if (_active is { } active && active.Serial != serial) return Results.Json(state, statusCode: 403);
                stop = CancelActive();
            }
            else
            {
                if (_active is { } active && active.Serial == serial && state.CanStop) return Results.Json(state);
                if (!state.CanStart)
                    return Results.Json(state, statusCode: state.Reason is "control-required" or "disabled" ? 403 : 409);
                if (facing is not (null or "front" or "back")) return Results.BadRequest();
                StartCapture(new(serial, authorization, device, widget, facing ?? state.Facing!));
                return Results.Json(Snapshot(serial, device, widget), statusCode: 202);
            }
        }
        await stop;
        lock (_gate) return Results.Json(Snapshot(serial, device, widget));
    }

    private void StartCapture(Session session)
    {
        _failure = null;
        _active = session;
        session.Work = Task.Run(() => Capture(session));
    }

    private Task CancelActive()
    {
        if (_active is not { } active) return Task.CompletedTask;
        active.NextFacing = null;
        active.Cancel.Cancel();
        return active.Work;
    }

    public async Task<bool> StopCapture()
    {
        Task work;
        lock (_gate)
        {
            if (_active is null) return false;
            work = CancelActive();
        }
        await work;
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(stoppingToken))
                lock (_gate)
                    if (_active is { } s)
                    {
                        var cfg = config.Get();
                        if (!Allowed(cfg, s) || AuthenticatedSerial(cfg, s.Authorization) != s.Serial)
                            _ = CancelActive();
                    }
        }
        finally { await StopCapture(); }
    }

    private async Task Capture(Session session)
    {
        string? failure = null;
        try
        {
            var token = session.Cancel.Token;
            void FramePresented()
            {
                lock (_gate)
                    if (_active == session && !token.IsCancellationRequested) session.Streaming = true;
            }
            if (_capture is not null)
                await _capture(FramePresented, token);
            else
            {
                var cfg = config.Get();
                var widget = PanelWidgets.Find(cfg, session.DeviceId, session.Widget, "phone-webcam");
                if (!CaptureAllowed(cfg, session.Serial) || widget?.Bool("control") != true)
                    throw new Unavailable("control-required");
                var preset = cfg.PhoneWebcam.ForWidget(session.Facing);
                var adb = AdbReverse.FindAdb(cfg.AdbPath) ?? throw new Unavailable("adb-required");
                var transport = (await ReadAdbTransports(adb, cfg, token)).GetValueOrDefault(session.Serial)
                    ?? throw new Unavailable(cfg.PhoneWebcam.AllowWifi ? "adb-link-required" : "usb-required");
                await CheckAndroid(adb, transport, token);
                await mic.PrepareServer(adb, transport, cfg.PhoneMic, token);
                await CheckCamera(adb, transport, preset, token);
                await StreamCamera(adb, transport, preset, FramePresented, session.Cancel.Cancel, token);
            }
        }
        catch (OperationCanceledException) when (session.Cancel.IsCancellationRequested) { }
        catch (Exception ex)
        {
            failure = ex is Unavailable ? ex.Message : "capture-failed";
            log.LogDebug(ex, "Phone webcam stopped");
        }
        finally
        {
            lock (_gate)
            {
                _failure = session.Cancel.IsCancellationRequested || failure is null ? null : (session.Serial, failure);
                _active = null;
                session.Cancel.Dispose();
                if (session.NextFacing is { } next)
                {
                    var cfg = config.Get();
                    if (Allowed(cfg, session) && AuthenticatedSerial(cfg, session.Authorization) == session.Serial)
                        StartCapture(new(session.Serial, session.Authorization, session.DeviceId, session.Widget, next));
                }
            }
        }
    }

    internal static Dictionary<string, string> CameraTransports(string devices, AgentConfig cfg)
    {
        var found = new Dictionary<string, string>();
        var seen = new HashSet<string>();
        foreach (Match block in Regex.Matches(devices, @"(?m)^device\s*\{([^{}]*)\}"))
        {
            var fields = block.Groups[1].Value.Split('\n').Select(line => line.Trim()).ToArray();
            var serial = fields.FirstOrDefault(line => line.StartsWith("serial: \"", StringComparison.Ordinal)
                && line.EndsWith('"'))?[9..^1];
            if (string.IsNullOrWhiteSpace(serial)) continue;
            if (!seen.Add(serial)) { found.Remove(serial); continue; }
            var network = AgentConfig.IsNetworkSerial(serial);
            if (!cfg.UsesUsbDevice(serial) || (network && !cfg.PhoneWebcam.AllowWifi)
                || !fields.Contains(network ? "connection_type: SOCKET" : "connection_type: USB")
                || !fields.Contains("state: DEVICE"))
                continue;
            var id = fields.FirstOrDefault(line => line.StartsWith("transport_id: ", StringComparison.Ordinal))?[14..];
            if (ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                found.Add(serial, number.ToString(CultureInfo.InvariantCulture));
        }
        return found;
    }

    private static async Task<Dictionary<string, string>> ReadAdbTransports(string adb, AgentConfig cfg, CancellationToken ct)
    {
        // The Windows native ADB backend omits the USB bus path in "devices -l". The transport snapshot
        // reports the connection type explicitly, even with several wired and wireless phones attached.
        var psi = new ProcessStartInfo(adb)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true, WorkingDirectory = AppPaths.NeutralCwd,
        };
        psi.ArgumentList.Add("track-devices");
        psi.ArgumentList.Add("--proto-text");
        using var client = Process.Start(psi) ?? throw new IOException("ADB did not start.");
        client.BeginErrorReadLine();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var stream = client.StandardOutput.BaseStream;
            var header = new byte[4];
            await stream.ReadExactlyAsync(header, timeout.Token);
            if (!int.TryParse(Encoding.ASCII.GetString(header), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var length))
                throw new InvalidDataException("Invalid ADB device snapshot.");
            return CameraTransports(await ReadDeviceSnapshot(stream, length, timeout.Token), cfg);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or OperationCanceledException)
        {
            throw new Unavailable("adb-required");
        }
        finally
        {
            // Only this host-side tracker is ours. Keep the ADB server and phone shell sessions running.
            try { if (!client.HasExited) client.Kill(); } catch (InvalidOperationException) { }
        }
    }

    internal static async Task<string> ReadDeviceSnapshot(Stream stream, int length, CancellationToken ct)
    {
        // adb's Windows CLI writes stdout in text mode. The tracker length counts the server's LF bytes,
        // before the CLI expands them into CRLF. Proto text escapes control characters inside field values.
        var body = new byte[length];
        var chunk = new byte[4096];
        var written = 0;
        while (written < length)
        {
            var read = await stream.ReadAsync(chunk, ct);
            if (read == 0) throw new EndOfStreamException("Incomplete ADB device snapshot.");
            for (var i = 0; i < read && written < length; i++)
                if (chunk[i] != (byte)'\r') body[written++] = chunk[i];
        }
        return Encoding.UTF8.GetString(body);
    }

    private static async Task CheckAndroid(string adb, string transport, CancellationToken ct)
    {
        var api = await AdbReverse.Adb(adb, ["-t", transport, "shell", "getprop", "ro.build.version.sdk"], ct);
        if (!int.TryParse(api.Trim(), out var level) || level < 31) throw new Unavailable("android-too-old");
    }

    private static async Task CheckCamera(string adb, string transport, PhoneWebcamConfig preset, CancellationToken ct)
    {
        var listing = await AdbReverse.Adb(adb, ["-t", transport, "shell", ScrcpyVideo.ListCamerasCommand], ct);
        if (!ScrcpyVideo.SupportsPreset(listing, preset)) throw new Unavailable("camera-mode-unavailable");
    }

    internal async Task<PhoneDeviceSetup.Result> Setup(CancellationToken ct)
    {
        if (!Supported) return new(false, "Phone webcam requires the Windows agent.");
        try
        {
            CheckDecoder();
            var cfg = config.Get();
            var adb = AdbReverse.FindAdb(cfg.AdbPath) ?? throw new Unavailable("adb-required");
            var devices = await ReadAdbTransports(adb, cfg, ct);
            if (devices.Values.ToArray() is not [var transport])
                throw new Unavailable(cfg.PhoneWebcam.AllowWifi ? "adb-link-required" : "usb-required");
            using var http = new HttpClient();
            await CheckAndroid(adb, transport, ct);
            return await PhoneDeviceSetup.SetupWebcamAsync(config,
                (url, token) => PhoneDeviceSetup.DownloadAsync(http, url, token), async token =>
                {
                    await mic.PrepareServer(adb, transport, config.Get().PhoneMic, token);
                    await CheckCamera(adb, transport, cfg.PhoneWebcam, token);
                }, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogDebug(ex, "Phone webcam setup did not finish");
            return new(false, ex.Message switch
            {
                "adb-required" => "Configure ADB in desktop settings.",
                "usb-required" => "Connect one authorized Android phone by USB or select the phone to use.",
                "adb-link-required" => "Connect and select one authorized Android phone using USB or Wi-Fi ADB.",
                "android-too-old" => "Phone webcam requires Android 12 or later.",
                "camera-mode-unavailable" => "Choose another lens or video mode for this phone.",
                _ => "Could not check the Windows H.264 decoder or USB connection.",
            });
        }
    }

    private async Task StreamCamera(string adb, string transport, PhoneWebcamConfig preset,
        Action frame, Action closed, CancellationToken ct)
    {
        var scid = RandomNumberGenerator.GetInt32(0, int.MaxValue);
        ct.ThrowIfCancellationRequested();
        // Get the port even if Stop is pressed while ADB installs the forward, so it can always be removed.
        var forward = await AdbReverse.Adb(adb,
            ["-t", transport, "forward", "tcp:0", "localabstract:" + ScrcpyAudio.SocketName(scid)], CancellationToken.None);
        if (!int.TryParse(forward.Trim(), out var port) || port is < 1 or > 65535)
            throw new IOException("ADB did not allocate a port.");
        Process? server = null;
        try
        {
            ct.ThrowIfCancellationRequested();
            var psi = new ProcessStartInfo(adb)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, WorkingDirectory = AppPaths.NeutralCwd,
            };
            foreach (var arg in new[] { "-t", transport, "shell", ScrcpyVideo.Command(scid, preset) })
                psi.ArgumentList.Add(arg);
            server = Process.Start(psi) ?? throw new IOException("ADB did not start.");
            server.BeginOutputReadLine();
            server.BeginErrorReadLine();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                using var socket = await PhoneMic.Connect(port, server, deadline.Token);
                using var stream = new NetworkStream(socket);
                await Present(stream, () =>
                {
                    frame();
                    deadline.CancelAfter(TimeSpan.FromSeconds(5));
                }, closed, deadline.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new Unavailable("no-frames"); }
        }
        finally
        {
            if (server is not null)
            {
                if (!await PhoneMic.Exited(server, 1500))
                    try { await AdbReverse.Adb(adb, ["-t", transport, "shell", "pkill", "-f", $"'[s]cid={scid:x8}'"], CancellationToken.None, true); }
                    catch (Exception ex) { log.LogDebug(ex, "Could not stop the phone webcam server"); }
                server.Dispose();
            }
            try { await AdbReverse.Adb(adb, ["-t", transport, "forward", "--remove", $"tcp:{port}"], CancellationToken.None, true); }
            catch (Exception ex) { log.LogDebug(ex, "Could not remove the phone webcam forward"); }
        }
    }

#if !WINDOWS
    private static bool Supported => false;
    private static void CheckDecoder() => throw new PlatformNotSupportedException();
    private static Task Present(Stream stream, Action frame, Action closed, CancellationToken ct) =>
        throw new PlatformNotSupportedException();
#endif
}
