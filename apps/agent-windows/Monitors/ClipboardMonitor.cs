using ActivityLogger.Agent.Interop;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// Notes that something was copied and what kind (text/image/file/url). Never opens or reads the clipboard
/// contents: only checks which formats are available. Respects the formats password managers set to opt out.
/// </summary>
public sealed class ClipboardMonitor : NativeWindow, IDisposable
{
    private static readonly IntPtr HWND_MESSAGE = new(-3);
    private readonly Recorder _rec;
    private readonly uint _excludeFormat = Native.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private readonly uint _ignoreFormat = Native.RegisterClipboardFormat("Clipboard Viewer Ignore");
    private readonly uint _urlFormat = Native.RegisterClipboardFormat("UniformResourceLocatorW");

    public ClipboardMonitor(Recorder rec) => _rec = rec;

    public void Start()
    {
        CreateHandle(new CreateParams { Parent = HWND_MESSAGE });
        if (!Native.AddClipboardFormatListener(Handle)) Log.Write("AddClipboardFormatListener failed.");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_CLIPBOARDUPDATE) OnChanged();
        base.WndProc(ref m);
    }

    private void OnChanged()
    {
        if (Native.IsClipboardFormatAvailable(_excludeFormat) || Native.IsClipboardFormatAvailable(_ignoreFormat)) return;

        var kind =
            Native.IsClipboardFormatAvailable(Native.CF_HDROP) ? "file" :
            Native.IsClipboardFormatAvailable(Native.CF_DIB) || Native.IsClipboardFormatAvailable(Native.CF_BITMAP) ? "image" :
            Native.IsClipboardFormatAvailable(_urlFormat) ? "url" :
            Native.IsClipboardFormatAvailable(Native.CF_UNICODETEXT) ? "text" : "other";

        var owner = Native.GetClipboardOwner();
        AppIdentity? app = null;
        if (owner != IntPtr.Zero) (app, _) = AppIdentity.FromWindow(owner);
        _rec.Emit(new AgentEvent(EventTypes.ClipboardCopy)
            { App = app?.Name, BundleId = app?.Exe, Detail = new() { ["kind"] = kind } });
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            Native.RemoveClipboardFormatListener(Handle);
            DestroyHandle();
        }
    }
}
