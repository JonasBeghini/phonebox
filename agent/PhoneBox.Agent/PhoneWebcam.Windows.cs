#if WINDOWS
using System.Drawing;
using System.Windows.Forms;

namespace PhoneBox.Agent;

public sealed partial class PhoneWebcam
{
    private static bool Supported => true;

    private static void CheckDecoder()
    {
        using var decoder = new WebcamDecoder();
    }

    private static async Task Present(Stream stream, Action frame, Action closed, CancellationToken ct)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var window = new WebcamWindow(frame, closed, ending.Token);
        var display = window.ShowAsync(ending.Cancel);
        try
        {
            await Task.Run(() => Decode(stream, window, ending.Token), ending.Token);
        }
        finally
        {
            await ending.CancelAsync();
            await display;
        }
    }

    private static void Decode(Stream stream, WebcamWindow window, CancellationToken ct)
    {
        var codec = ScrcpyVideo.ReadCodec(stream, ct).GetAwaiter().GetResult();
        if (codec is 0 or 1) throw new Unavailable("camera-unavailable");
        if (codec != ScrcpyVideo.H264) throw new InvalidDataException("Unexpected webcam codec.");
        var header = new byte[12];
        WebcamDecoder? decoder = null;
        byte[]? configuration = null;
        var needsKeyFrame = true;
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                stream.ReadExactlyAsync(header, ct).AsTask().GetAwaiter().GetResult();
                var packet = ScrcpyVideo.ParseHeader(header);
                if (packet.Session)
                {
                    decoder?.Dispose();
                    decoder = new WebcamDecoder();
                    decoder.Configure(packet.Width, packet.Height);
                    configuration = null;
                    needsKeyFrame = true;
                    continue;
                }
                if (decoder is null) throw new InvalidDataException("Missing webcam session header.");
                var data = new byte[packet.Length];
                stream.ReadExactlyAsync(data, ct).AsTask().GetAwaiter().GetResult();
                if (packet.Config)
                {
                    configuration = data;
                    continue;
                }
                if (needsKeyFrame && (!packet.KeyFrame || configuration is null)) continue;
                needsKeyFrame = false;
                if (packet.KeyFrame && configuration is not null)
                {
                    var accessUnit = new byte[configuration.Length + data.Length];
                    configuration.CopyTo(accessUnit, 0);
                    data.CopyTo(accessUnit, configuration.Length);
                    data = accessUnit;
                }
                decoder.Decode(data, checked(packet.Pts * 10), window.Publish);
            }
        }
        finally { decoder?.Dispose(); }
    }

    private sealed class WebcamWindow(Action presented, Action closed, CancellationToken ct) : IDisposable
    {
        private readonly object _frameGate = new();
        private Bitmap? _pending;

        public void Publish(Bitmap bitmap)
        {
            lock (_frameGate)
            {
                _pending?.Dispose();
                _pending = bitmap;
            }
        }

        public Task ShowAsync(Action failed)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try
                {
                    RunWindow();
                    done.SetResult();
                }
                catch (Exception ex)
                {
                    failed();
                    done.SetException(ex);
                }
            }) { IsBackground = true, Name = "PhoneBox Webcam" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        private void RunWindow()
        {
            if (ct.IsCancellationRequested) return;
            using var form = new Form { Text = "PhoneBox Webcam", ClientSize = new(640, 360), BackColor = Color.Black };
            using var picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
            using var timer = new System.Windows.Forms.Timer { Interval = 15 };
            form.Controls.Add(picture);
            form.FormClosed += (_, _) => { if (!ct.IsCancellationRequested) closed(); };
            timer.Tick += (_, _) =>
            {
                if (ct.IsCancellationRequested)
                {
                    var image = picture.Image;
                    picture.Image = null;
                    image?.Dispose();
                    picture.Refresh();
                    form.Close();
                    return;
                }
                Bitmap? next;
                lock (_frameGate)
                {
                    next = _pending;
                    _pending = null;
                }
                if (next is null) return;
                var previous = picture.Image;
                picture.Image = next;
                previous?.Dispose();
                picture.Refresh();
                presented();
            };
            timer.Start();
            try { Application.Run(form); }
            finally { picture.Image?.Dispose(); }
        }

        public void Dispose()
        {
            lock (_frameGate) _pending?.Dispose();
        }
    }
}
#endif
