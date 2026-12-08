using System.Buffers.Binary;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public class PhoneWebcamTests
{
    [Theory]
    [InlineData("front", "front")]
    [InlineData("back", "back")]
    [InlineData("desktop", "back")]
    [InlineData("invalid", "back")]
    [InlineData(null, "back")]
    public void WidgetLensOverridesOnlyTheDesktopLens(string? widgetFacing, string expected)
    {
        var desktop = new PhoneWebcamConfig { Facing = "back", Width = 640, Height = 480, Fps = 15 };
        var preset = desktop.ForWidget(widgetFacing);
        Assert.Equal(expected, preset.Facing);
        Assert.Equal((640, 480, 15), (preset.Width, preset.Height, preset.Fps));
        Assert.Equal("back", desktop.Facing);
        Assert.Contains("camera_facing=" + expected, ScrcpyVideo.Command(5, preset));
    }
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task AdbTrackerLengthCountsLfEvenWhenWindowsWritesCrlf(string newline)
    {
        const string snapshot = "device {\n  serial: \"FIRST\"\n  state: DEVICE\n  connection_type: USB\n  transport_id: 1\n}\n";
        var bytes = System.Text.Encoding.UTF8.GetBytes(snapshot.Replace("\n", newline));
        var normalized = await PhoneWebcam.ReadDeviceSnapshot(new FragmentedStream(bytes), snapshot.Length, default);
        Assert.Equal("1", PhoneWebcam.CameraTransports(normalized, new())["FIRST"]);
    }

    [Fact]
    public void ReadsSessionDimensionsBeforeInterpretingPayloadLength()
    {
        var session = ScrcpyVideo.ParseHeader(Header(0x80000000_00000500, 720));
        Assert.True(session.Session);
        Assert.Equal((1280, 720, 0), (session.Width, session.Height, session.Length));
    }

    [Theory]
    [InlineData(0UL, 0U)]
    [InlineData(0UL, uint.MaxValue)]
    [InlineData(0x80000000_00000500UL, 721U)]
    [InlineData(0x80000000_0000FFFFUL, 720U)]
    public void RejectsInvalidSizes(ulong flags, uint tail) =>
        Assert.Throws<InvalidDataException>(() => ScrcpyVideo.ParseHeader(Header(flags, tail)));

    [Fact]
    public void CarriesKeyFrameConfigAndTimestampIndependently()
    {
        Assert.Equal(new ScrcpyVideo.Packet(0, 0, 99, true, false, 7),
            ScrcpyVideo.ParseHeader(Header((1UL << 62) | 99, 7)));
        Assert.Equal(new ScrcpyVideo.Packet(0, 0, 123, false, true, 8),
            ScrcpyVideo.ParseHeader(Header((1UL << 61) | 123, 8)));
    }

    [Fact]
    public async Task ReadsFragmentedMetadataAndRejectsEofOrCancellation()
    {
        var metadata = new byte[68];
        BinaryPrimitives.WriteUInt32BigEndian(metadata.AsSpan(64), ScrcpyVideo.H264);
        Assert.Equal(ScrcpyVideo.H264, await ScrcpyVideo.ReadCodec(new FragmentedStream(metadata), default));
        await Assert.ThrowsAsync<EndOfStreamException>(() => ScrcpyVideo.ReadCodec(new FragmentedStream(metadata[..67]), default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ScrcpyVideo.ReadCodec(new FragmentedStream(metadata), new CancellationToken(true)));
    }

    [Fact]
    public void UsesOnlyTheAllowedPresets()
    {
        var command = ScrcpyVideo.Command(5, new() { Facing = "front", Width = 640 });
        Assert.Contains("video=true video_source=camera video_codec=h264 audio=false control=false", command);
        Assert.Contains("scid=00000005", command);
        Assert.EndsWith("camera_facing=front camera_size=640x480 camera_fps=15", command);
        Assert.EndsWith("camera_facing=back camera_size=1280x720 camera_fps=30",
            ScrcpyVideo.Command(5, new() { Facing = "front; other", Width = 9999 }));
    }

    [Fact]
    public void OnlyTheFirstMatchingLensesOrdinaryCaptureModesAreUsed()
    {
        const string listing = """
            [server] INFO: List of cameras:
                --camera-id=0    (back, 4000x3000, fps={15, 30}, zoom-range=[1, 4])
                    - 1280x720
                  High speed capture (--camera-high-speed):
                    - 640x480 (fps={120})
                --camera-id=1    (back, 640x480, fps={15, 30})
                    - 640x480
                --camera-id=2    (front, 640x480, fps={15})
                    - 640x480
            """;
        Assert.True(ScrcpyVideo.SupportsPreset(listing, new()));
        Assert.True(ScrcpyVideo.SupportsPreset(listing, new() { Facing = "front", Width = 640 }));
        Assert.False(ScrcpyVideo.SupportsPreset(listing, new() { Width = 640 }));
        Assert.False(ScrcpyVideo.SupportsPreset(listing, new() { Facing = "front" }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebcamControlsSerializeCaptureAndRequireTheOwner(bool wireless)
    {
        const string key = "k3Y_0123456789abcdefghijklmnopqrstuvwxyzABCD";
        const string other = "Zz9_0123456789abcdefghijklmnopqrstuvwxyzABCD";
        var path = Path.GetTempFileName();
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            const string json = """
                {"phoneWebcam":{"enabled":true},"pages":[{"id":"home","enabled":true,"widgets":[
                   {"id":"camera","type":"phone-webcam","x":0,"y":0,"w":4,"h":4,"options":{"control":true}}
                ]}]}
                """;
            const string wifiSerial = "192.0.2.1:38177";
            await File.WriteAllTextAsync(path, wireless
                ? json.Replace("""{"phoneWebcam":{"enabled":true}""",
                    """{"deviceSerial":"192.0.2.1:38177","phoneWebcam":{"enabled":true,"allowWifi":true}""")
                : json);
            var cfg = new ConfigStore(path);
            var usb = new UsbLink(45701, new string('a', 64));
            usb.SetKey("FIRST", key);
            usb.SetKey("SECOND", other);
            if (wireless) usb.SetKey(wifiSerial, key);
            using var mic = new PhoneMic(cfg, null!, NullLogger<PhoneMic>.Instance);
            using var webcam = new PhoneWebcam(cfg, usb, mic, NullLogger<PhoneWebcam>.Instance, async (present, token) =>
            {
                present();
                try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
                finally
                {
                    cleanup.TrySetResult();
                    await release.Task;
                }
            });

            async Task<IResult> Send(string keyForPhone, string action, int port = 45701, string widget = "home/camera", string? facing = null)
            {
                var ctx = new DefaultHttpContext();
                ctx.Connection.LocalPort = port;
                ctx.Request.Headers.Authorization = "Bearer " + keyForPhone;
                return await webcam.Request(ctx.Request, widget, action, facing);
            }
            static int Code(IResult result) => ((IStatusCodeHttpResult)result).StatusCode ?? 200;
            static PhoneWebcam.Status Status(IResult result) => Assert.IsType<PhoneWebcam.Status>(((IValueHttpResult)result).Value);
            async Task<int> Request(string phone, string action, int port = 45701) => Code(await Send(phone, action, port));

            Assert.Equal(403, await Request(key, "start", 8765));
            Assert.Equal(202, await Request(key, "start"));
            Assert.Equal(200, await Request(key, "start"));
            Assert.Equal(wireless ? 403 : 409, await Request(other, "start"));
            Assert.Equal(403, await Request(other, "stop"));
            var stop = Request(key, "stop");
            await cleanup.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Equal(409, await Request(key, "start"));
            Assert.False(stop.IsCompleted);
            release.SetResult();
            Assert.Equal(200, await stop);
            Assert.Equal(200, await Request(key, "stop"));

            try
            {
                Assert.Equal(400, Code(await Send(key, "start", facing: "unknown")));
                Assert.Equal("front", Status(await Send(key, "start", facing: "front")).Facing);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                while (!Status(await Send(key, "status")).CanFlip) await Task.Delay(10, deadline.Token);
                Assert.Equal(409, Code(await Send(key, "flip", widget: "home/other")));
                Assert.Equal(wireless ? 403 : 409, await Request(other, "flip"));
                Assert.Equal("back", Status(await Send(key, "flip")).Facing);
            }
            finally { await webcam.StopCapture(); }
        }
        finally { release.TrySetResult(); File.Delete(path); }
    }

    [Fact]
    public void RejectsAmbiguousKeysAndSelectsOnlyOnlinePhysicalTransport()
    {
        var cfg = new AgentConfig();
        const string wifiSerial = "192.0.2.1:38177";
        Assert.Equal("FIRST", PhoneWebcam.PanelSerial(cfg, ["FIRST"]));
        Assert.Null(PhoneWebcam.PanelSerial(cfg, ["FIRST", "SECOND"]));
        Assert.Null(PhoneWebcam.PanelSerial(cfg, [wifiSerial]));
        const string devices = """
            device {
              serial: "FIRST"
              state: DEVICE
              connection_type: USB
              transport_id: 2
            }
            device {
              serial: "SECOND"
              state: UNAUTHORIZED
              connection_type: USB
              transport_id: 3
            }
            device {
              serial: "192.0.2.1:38177"
              state: DEVICE
              connection_type: SOCKET
              transport_id: 4
            }

            """;
        Assert.Equal("2", PhoneWebcam.CameraTransports(devices, cfg)["FIRST"]);
        Assert.Single(PhoneWebcam.CameraTransports(devices, cfg));
        Assert.Empty(PhoneWebcam.CameraTransports(devices + devices, cfg));
        cfg.DeviceSerial = wifiSerial;
        Assert.Null(PhoneWebcam.PanelSerial(cfg, [wifiSerial]));
        Assert.Empty(PhoneWebcam.CameraTransports(devices, cfg));
        cfg.PhoneWebcam.AllowWifi = true;
        Assert.Equal(wifiSerial, PhoneWebcam.PanelSerial(cfg, ["FIRST", wifiSerial]));
        Assert.Equal("4", PhoneWebcam.CameraTransports(devices, cfg)[wifiSerial]);
        Assert.Empty(PhoneWebcam.CameraTransports(devices.Replace("connection_type: SOCKET", "connection_type: USB"), cfg));
        cfg.DeviceSerial = null;
        Assert.Null(PhoneWebcam.PanelSerial(cfg, [wifiSerial]));
    }

    [Theory]
    [InlineData("GET", "/api/phone-webcam", true)]
    [InlineData("POST", "/api/phone-webcam/start", true)]
    [InlineData("POST", "/api/phone-webcam/stop", true)]
    [InlineData("POST", "/api/phone-webcam/flip", true)]
    [InlineData("GET", "/api/phone-webcam/flip", false)]
    [InlineData("POST", "/api/phone-webcam/setup", false)]
    [InlineData("GET", "/api/phone-webcam/start", false)]
    public void OnlyPanelMethodsAreAvailableOverTheUsbTunnel(string method, string path, bool usb)
    {
        Assert.Equal(usb, UsbLink.Allowed(method, path));
        Assert.False(Lan.AllowedOverLan(path));
    }

    private static byte[] Header(ulong flags, uint tail)
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, flags);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), tail);
        return bytes;
    }

    private sealed class FragmentedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
    }
}
