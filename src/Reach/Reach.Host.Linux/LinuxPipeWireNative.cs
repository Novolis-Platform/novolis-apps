using System.Runtime.InteropServices;

namespace Novolis.Reach.Host.Linux;

internal static partial class LinuxPipeWireNative
{
    internal const int StatePlaying = 4;
    internal const int StateNull = 1;
    internal const int MapRead = 1;

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial void gst_init(nint argc, nint argv);

    [LibraryImport("libgstreamer-1.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_element_factory_make(string factory, string? name);

    [LibraryImport("libgstreamer-1.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_pipeline_new(string name);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial int gst_bin_add(nint bin, nint element);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial int gst_element_link(nint source, nint destination);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial int gst_element_set_state(nint element, int state);

    [LibraryImport("libgstreamer-1.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_caps_from_string(string caps);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial nuint gst_caps_get_type();

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial nint gst_sample_get_caps(nint sample);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial nint gst_caps_get_structure(nint caps, uint index);

    [LibraryImport("libgstreamer-1.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int gst_structure_get_int(nint structure, string field, out int value);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial nint gst_sample_get_buffer(nint sample);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial int gst_buffer_map(nint buffer, ref GstMapInfo info, int flags);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial void gst_buffer_unmap(nint buffer, ref GstMapInfo info);

    [LibraryImport("libgstreamer-1.0.so.0")]
    internal static partial void gst_sample_unref(nint sample);

    [LibraryImport("libgstapp-1.0.so.0")]
    internal static partial nint gst_app_sink_try_pull_sample(nint sink, ulong timeout);

    [LibraryImport("libgobject-2.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void g_object_set_property(nint instance, string name, nint value);

    [LibraryImport("libgobject-2.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nuint g_type_from_name(string name);

    [LibraryImport("libgobject-2.0.so.0")]
    internal static partial void g_value_init(nint value, nuint type);

    [LibraryImport("libgobject-2.0.so.0")]
    internal static partial void g_value_set_int(nint value, int valueToSet);

    [LibraryImport("libgobject-2.0.so.0")]
    internal static partial void g_value_set_boolean(nint value, int valueToSet);

    [LibraryImport("libgobject-2.0.so.0", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void g_value_set_string(nint value, string valueToSet);

    [LibraryImport("libgobject-2.0.so.0")]
    internal static partial void g_value_set_boxed(nint value, nint boxed);

    [LibraryImport("libgobject-2.0.so.0")]
    internal static partial void g_value_unset(nint value);

    [LibraryImport("libglib-2.0.so.0")]
    internal static partial nint g_main_loop_new(nint context, int isRunning);

    [LibraryImport("libglib-2.0.so.0")]
    internal static partial void g_main_loop_run(nint loop);

    [LibraryImport("libglib-2.0.so.0")]
    internal static partial void g_main_loop_quit(nint loop);

    [LibraryImport("libc", SetLastError = true)]
    internal static partial int dup(int fd);

    [StructLayout(LayoutKind.Sequential)]
    internal struct GstMapInfo
    {
        internal nint Memory;
        internal int Flags;
        internal int Pad;
        internal nint Data;
        internal nuint Size;
        internal nuint MaxSize;
        internal nint User0;
        internal nint User1;
        internal nint User2;
        internal nint User3;
        internal nint Reserved0;
        internal nint Reserved1;
        internal nint Reserved2;
        internal nint Reserved3;
    }
}
