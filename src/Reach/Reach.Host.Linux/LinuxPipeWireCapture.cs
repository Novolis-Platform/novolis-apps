using System.Runtime.InteropServices;

namespace Novolis.Reach.Host.Linux;

internal sealed class LinuxPipeWireCapture : IDisposable
{
    private readonly nint _loop;
    private readonly nint _pipeline;
    private readonly nint _sink;
    private readonly Thread _mainLoop;
    private int _disposed;

    internal LinuxPipeWireCapture(int pipeWireFd, int nodeId)
    {
        LinuxPipeWireNative.gst_init(0, 0);
        var source = Require("pipewiresrc");
        var convert = Require("videoconvert");
        var caps = Require("capsfilter");
        _sink = Require("appsink");
        _pipeline = LinuxPipeWireNative.gst_pipeline_new("novolis-reach");
        if (_pipeline == 0)
            throw new InvalidOperationException("GStreamer did not create a pipeline.");

        SetInt(source, "fd", pipeWireFd);
        SetString(source, "path", nodeId.ToString());
        SetBool(source, "do-timestamp", true);
        var raw = LinuxPipeWireNative.gst_caps_from_string("video/x-raw,format=BGRA");
        SetBoxed(caps, "caps", raw, LinuxPipeWireNative.gst_caps_get_type());
        SetInt(_sink, "max-buffers", 1);
        SetBool(_sink, "drop", true);
        SetBool(_sink, "sync", false);

        foreach (var element in new[] { source, convert, caps, _sink })
        {
            if (LinuxPipeWireNative.gst_bin_add(_pipeline, element) == 0)
                throw new InvalidOperationException("GStreamer rejected a capture element.");
        }

        if (LinuxPipeWireNative.gst_element_link(source, convert) == 0
            || LinuxPipeWireNative.gst_element_link(convert, caps) == 0
            || LinuxPipeWireNative.gst_element_link(caps, _sink) == 0)
        {
            throw new InvalidOperationException("GStreamer could not link the capture pipeline.");
        }

        _loop = LinuxPipeWireNative.g_main_loop_new(0, 0);
        _mainLoop = new Thread(() => LinuxPipeWireNative.g_main_loop_run(_loop))
        {
            IsBackground = true,
            Name = "Reach portal loop",
        };
        _mainLoop.Start();
        if (LinuxPipeWireNative.gst_element_set_state(
                _pipeline,
                LinuxPipeWireNative.StatePlaying) == 0)
        {
            throw new InvalidOperationException("GStreamer capture did not start.");
        }
    }

    internal bool TryRead(out int width, out int height, out byte[] pixels)
    {
        width = 0;
        height = 0;
        pixels = [];
        var sample = LinuxPipeWireNative.gst_app_sink_try_pull_sample(_sink, 1_000_000_000);
        if (sample == 0)
            return false;

        try
        {
            var structure = LinuxPipeWireNative.gst_caps_get_structure(
                LinuxPipeWireNative.gst_sample_get_caps(sample),
                0);
            if (LinuxPipeWireNative.gst_structure_get_int(structure, "width", out width) == 0
                || LinuxPipeWireNative.gst_structure_get_int(structure, "height", out height) == 0)
            {
                return false;
            }

            var buffer = LinuxPipeWireNative.gst_sample_get_buffer(sample);
            var info = default(LinuxPipeWireNative.GstMapInfo);
            if (LinuxPipeWireNative.gst_buffer_map(buffer, ref info, LinuxPipeWireNative.MapRead) == 0
                || info.Data == 0
                || info.Size == 0)
            {
                return false;
            }

            try
            {
                pixels = new byte[(int)info.Size];
                Marshal.Copy(info.Data, pixels, 0, pixels.Length);
                return true;
            }
            finally
            {
                LinuxPipeWireNative.gst_buffer_unmap(buffer, ref info);
            }
        }
        finally
        {
            LinuxPipeWireNative.gst_sample_unref(sample);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        LinuxPipeWireNative.gst_element_set_state(_pipeline, LinuxPipeWireNative.StateNull);
        if (_loop != 0)
            LinuxPipeWireNative.g_main_loop_quit(_loop);
    }

    private static nint Require(string factory)
    {
        var element = LinuxPipeWireNative.gst_element_factory_make(factory, factory);
        if (element == 0)
            throw new InvalidOperationException($"GStreamer is missing {factory}.");

        return element;
    }

    private static void SetInt(nint element, string name, int value) =>
        Set(element, name, "gint", valueToSet => LinuxPipeWireNative.g_value_set_int(valueToSet, value));

    private static void SetBool(nint element, string name, bool value) =>
        Set(element, name, "gboolean", valueToSet =>
            LinuxPipeWireNative.g_value_set_boolean(valueToSet, value ? 1 : 0));

    private static void SetString(nint element, string name, string value) =>
        Set(element, name, "gchararray", valueToSet =>
            LinuxPipeWireNative.g_value_set_string(valueToSet, value));

    private static void SetBoxed(nint element, string name, nint boxed, nuint type) =>
        Set(element, name, type, valueToSet => LinuxPipeWireNative.g_value_set_boxed(valueToSet, boxed));

    private static void Set(nint element, string name, string typeName, Action<nint> assign)
    {
        var type = LinuxPipeWireNative.g_type_from_name(typeName);
        if (type == 0)
            throw new InvalidOperationException($"GStreamer does not know the {typeName} type.");

        Set(element, name, type, assign);
    }

    private static void Set(nint element, string name, nuint type, Action<nint> assign)
    {
        var value = Marshal.AllocHGlobal(32);
        try
        {
            for (var index = 0; index < 32; index++)
                Marshal.WriteByte(value, index, 0);

            LinuxPipeWireNative.g_value_init(value, type);
            assign(value);
            LinuxPipeWireNative.g_object_set_property(element, name, value);
            LinuxPipeWireNative.g_value_unset(value);
        }
        finally
        {
            Marshal.FreeHGlobal(value);
        }
    }
}
