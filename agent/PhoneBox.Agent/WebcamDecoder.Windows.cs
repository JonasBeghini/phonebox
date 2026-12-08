#if WINDOWS
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhoneBox.Agent;

/// <summary>Owns the synchronous Windows H.264 transform. All calls run on the same MTA thread.</summary>
internal sealed unsafe class WebcamDecoder : IDisposable
{
    private static readonly Guid Decoder = new("62ce7e72-4c71-4d20-b15d-452831a87d9d");
    private static readonly Guid Transform = new("bf94c121-5b05-4e6f-8000-ba598961414d");
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid LowLatency = new("9c27891a-ed7a-40e1-88e8-b22727a024ee");
    private static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
    private static readonly Guid H264 = new("34363248-0000-0010-8000-00aa00389b71");
    private static readonly Guid Nv12 = new("3231564e-0000-0010-8000-00aa00389b71");
    private const int NeedInput = unchecked((int)0xc00d6d72);
    private const int StreamChange = unchecked((int)0xc00d6d61);
    private const int NotAccepting = unchecked((int)0xc00d36b5);
    private nint _transform;
    private int _width, _height, _codedHeight, _stride;
    private OutputInfo _info;

    public WebcamDecoder()
    {
        Check(CoInitializeEx(0, 0));
        try
        {
            Check(MFStartup(0x20070, 0));
            try { Check(CoCreateInstance(Decoder, 0, 1, Transform, out _transform)); }
            catch { MFShutdown(); throw; }
        }
        catch { CoUninitialize(); throw; }
    }

    public void Configure(int width, int height)
    {
        _width = width;
        _height = height;
        nint attributes;
        Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(_transform, 8))(_transform, &attributes));
        try
        {
            var lowLatency = LowLatency;
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Method(attributes, 21))(
                attributes, &lowLatency, 1)); // IMFAttributes::SetUINT32
        }
        finally { Release(attributes); }
        Check(MFCreateMediaType(out var type));
        try
        {
            SetGuid(type, MajorType, Video);
            SetGuid(type, Subtype, H264);
            var key = FrameSize;
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)Method(type, 22))(
                type, &key, ((ulong)width << 32) | (uint)height)); // IMFAttributes::SetUINT64
            Check(SetType(15, type)); // IMFTransform::SetInputType
            SelectNv12();
            SendMessage(0x10000000); // MFT_MESSAGE_NOTIFY_BEGIN_STREAMING
            SendMessage(0x10000003); // MFT_MESSAGE_NOTIFY_START_OF_STREAM
        }
        finally { Release(type); }
    }

    private void SelectNv12()
    {
        // Prefer an advertised type so the transform's aligned frame dimensions survive negotiation.
        for (uint index = 0; ; index++)
        {
            nint type = 0;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, int>)Method(_transform, 14))(
                _transform, 0, index, &type)); // IMFTransform::GetOutputAvailableType
            try
            {
                var key = Subtype;
                Guid subtype;
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Method(type, 10))(type, &key, &subtype));
                if (subtype != Nv12) continue;
                Check(SetType(16, type)); // IMFTransform::SetOutputType
                key = FrameSize;
                ulong dimensions;
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong*, int>)Method(type, 8))(type, &key, &dimensions));
                var codedWidth = (uint)(dimensions >> 32);
                var codedHeight = (uint)dimensions;
                key = DefaultStride;
                uint stride;
                if (((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)Method(type, 7))(type, &key, &stride) < 0)
                    stride = codedWidth;
                if (codedWidth < _width || codedHeight < _height || stride < codedWidth
                    || stride > 4096 || codedHeight > 2048 || (codedHeight & 1) != 0)
                    throw new InvalidDataException("Unsupported decoded webcam layout.");
                _stride = (int)stride;
                _codedHeight = (int)codedHeight;
                OutputInfo info;
                Check(((delegate* unmanaged[Stdcall]<nint, uint, OutputInfo*, int>)Method(_transform, 7))(
                    _transform, 0, &info)); // IMFTransform::GetOutputStreamInfo
                _info = info;
                return;
            }
            finally { Release(type); }
        }
    }

    public void Decode(byte[] data, long timestamp, Action<Bitmap> publish)
    {
        var sample = CreateSample(data.Length, 0, out var buffer);
        try
        {
            nint bytes;
            Check(Lock(buffer, &bytes, null));
            try { Marshal.Copy(data, 0, bytes, data.Length); }
            finally { Unlock(buffer); }
            Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)Method(buffer, 6))(buffer, (uint)data.Length));
            Check(((delegate* unmanaged[Stdcall]<nint, long, int>)Method(sample, 36))(sample, timestamp));
            var result = Input(sample);
            if (result == NotAccepting) { Drain(publish); result = Input(sample); }
            Check(result);
            Drain(publish);
        }
        finally { Release(buffer); Release(sample); }
    }

    private void Drain(Action<Bitmap> publish)
    {
        while (true)
        {
            var supplied = (_info.Flags & 0x100) == 0; // MFT_OUTPUT_STREAM_PROVIDES_SAMPLES
            nint allocation = 0;
            var sample = supplied
                ? CreateSample(Math.Max(checked((int)_info.Size), _stride * _codedHeight * 3 / 2), _info.Alignment, out allocation)
                : 0;
            var output = new OutputBuffer { Sample = sample };
            try
            {
                uint status;
                var hr = ((delegate* unmanaged[Stdcall]<nint, uint, uint, OutputBuffer*, uint*, int>)Method(_transform, 25))(
                    _transform, 0, 1, &output, &status); // IMFTransform::ProcessOutput
                if (hr == NeedInput) return;
                if (hr == StreamChange) { SelectNv12(); continue; }
                Check(hr);
                if (output.Sample != 0 && (output.Status & 0x300) != 0x300)
                    publish(ReadBitmap(output.Sample));
            }
            finally
            {
                Release(output.Events);
                if (output.Sample != sample) Release(output.Sample);
                Release(allocation);
                Release(sample);
            }
        }
    }

    private Bitmap ReadBitmap(nint sample)
    {
        nint buffer;
        Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(sample, 41))(sample, &buffer));
        try
        {
            nint bytes;
            uint length;
            Check(Lock(buffer, &bytes, &length));
            try
            {
                if (length < _stride * _codedHeight * 3 / 2)
                    throw new InvalidDataException("Decoded webcam sample is truncated.");
                return ConvertNv12((byte*)bytes);
            }
            finally { Unlock(buffer); }
        }
        finally { Release(buffer); }
    }

    private Bitmap ConvertNv12(byte* bytes)
    {
        var bitmap = new Bitmap(_width, _height, PixelFormat.Format32bppRgb);
        try
        {
            var pixels = bitmap.LockBits(new(0, 0, _width, _height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
            try
            {
                var uv = bytes + _stride * _codedHeight;
                var hd = _height >= 720;
                for (var y = 0; y < _height; y++)
                {
                    var luma = bytes + y * _stride;
                    var chroma = uv + (y / 2) * _stride;
                    var dst = (byte*)pixels.Scan0 + y * pixels.Stride;
                    for (var x = 0; x < _width; x++)
                    {
                        var c = 298 * Math.Max(0, luma[x] - 16);
                        var u = chroma[x & ~1] - 128;
                        var v = chroma[(x & ~1) + 1] - 128;
                        dst[0] = Clamp(c + (hd ? 541 : 516) * u);
                        dst[1] = Clamp(c - (hd ? 55 : 100) * u - (hd ? 136 : 208) * v);
                        dst[2] = Clamp(c + (hd ? 459 : 409) * v);
                        dst[3] = 255;
                        dst += 4;
                    }
                }
            }
            finally { bitmap.UnlockBits(pixels); }
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    private static byte Clamp(int value) => (byte)Math.Clamp((value + 128) >> 8, 0, 255);

    private static nint CreateSample(int size, uint alignment, out nint buffer)
    {
        Check(MFCreateAlignedMemoryBuffer((uint)size, alignment, out buffer));
        nint sample = 0;
        try
        {
            Check(MFCreateSample(out sample));
            Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Method(sample, 42))(sample, buffer));
            return sample;
        }
        catch { Release(sample); Release(buffer); throw; }
    }

    // The slots are from the Windows SDK interfaces, including the inherited IUnknown/IMFAttributes methods.
    private static nint Method(nint instance, int slot) => (*(nint**)instance)[slot];
    private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);
    private static void Release(nint pointer) { if (pointer != 0) Marshal.Release(pointer); }
    private static void SetGuid(nint type, Guid key, Guid value) =>
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Method(type, 24))(type, &key, &value));
    private int SetType(int slot, nint type) =>
        ((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)Method(_transform, slot))(_transform, 0, type, 0);
    private void SendMessage(uint message) =>
        Check(((delegate* unmanaged[Stdcall]<nint, uint, nuint, int>)Method(_transform, 23))(_transform, message, 0));
    private int Input(nint sample) =>
        ((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)Method(_transform, 24))(_transform, 0, sample, 0);
    private static int Lock(nint buffer, nint* data, uint* length) =>
        ((delegate* unmanaged[Stdcall]<nint, nint*, uint*, uint*, int>)Method(buffer, 3))(buffer, data, null, length);
    private static void Unlock(nint buffer) => Check(((delegate* unmanaged[Stdcall]<nint, int>)Method(buffer, 4))(buffer));

    public void Dispose()
    {
        if (_transform == 0) return;
        Release(_transform);
        _transform = 0;
        MFShutdown();
        CoUninitialize();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OutputInfo { public uint Flags, Size, Alignment; }

    [StructLayout(LayoutKind.Sequential)]
    private struct OutputBuffer { public uint Stream; public nint Sample; public uint Status; public nint Events; }

    [DllImport("ole32.dll")] private static extern int CoInitializeEx(nint reserved, uint apartment);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
    [DllImport("ole32.dll")] private static extern int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint result);
    [DllImport("mfplat.dll")] private static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out nint type);
    [DllImport("mfplat.dll")] private static extern int MFCreateSample(out nint sample);
    [DllImport("mfplat.dll")] private static extern int MFCreateAlignedMemoryBuffer(uint size, uint alignment, out nint buffer);
}
#endif
