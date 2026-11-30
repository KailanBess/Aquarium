using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Aquarium.Core;

namespace Aquarium;

/// <summary>A local, opt-in launcher. It never launches a second app process.</summary>
internal sealed class CornerLauncher : IDisposable
{
    public sealed class Options { public bool Enabled { get; set; } }
    private readonly Window owner;
    private readonly JsonSettingsStore<Options> store;
    private SettingsSnapshot<Options>? snapshot;
    private Window? bubble;
    private readonly int slot;
    private readonly string icon;
    private readonly Action<string> error;
    private bool updating;
    private bool disposed;

    internal CornerLauncher(Window owner, string profile, string icon, int slot, Action<string> error)
    {
        this.owner = owner; this.icon = icon; this.slot = slot; this.error = error;
        store = new(Path.Combine(profile, "corner-launcher.json"), 1,
            new Dictionary<int, Action<System.Text.Json.Nodes.JsonObject>>());
        try { snapshot = store.Load(); if (snapshot.Value.Enabled) Show(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { error("Corner launcher settings are unavailable and were preserved. " + ex.Message); }
        owner.Closed += (_, _) => Dispose();
        owner.AppWindow.Changed += OwnerChanged;
    }

    internal UIElement Editor()
    {
        var panel = new StackPanel { Spacing = 8 };
        var toggle = new ToggleSwitch { Header = "Corner launcher", IsOn = snapshot?.Value.Enabled == true,
            IsEnabled = snapshot is not null, OffContent = "Off", OnContent = "On" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, "Show app icon in the desktop corner");
        toggle.Toggled += async (_, _) =>
        {
            if (updating || disposed || snapshot is null) return;
            toggle.IsEnabled = false;
            try
            {
                snapshot = await store.SaveAsync(snapshot, new Options { Enabled = toggle.IsOn });
                if (!disposed) { if (snapshot.Value.Enabled) Show(); else Hide(); }
            }
            catch (Exception ex)
            {
                updating = true; toggle.IsOn = snapshot.Value.Enabled; updating = false;
                error("Corner launcher was not saved. " + ex.Message);
            }
            finally { toggle.IsEnabled = !disposed; }
        };
        panel.Children.Add(toggle);
        panel.Children.Add(new TextBlock { Text = "A small app icon above the taskbar opens this app with one click. It stays available while the app is minimized. Closing the app also closes its launcher.", TextWrapping = TextWrapping.Wrap });
        return panel;
    }

    private void Show()
    {
        if (disposed || bubble is not null) return;
        var button = new Button { Content = new FontIcon { Glyph = "\uE8A7", FontSize = 20 },
            Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch, CornerRadius = new CornerRadius(20) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, "Open " + owner.Title);
        ToolTipService.SetToolTip(button, "Open " + owner.Title);
        // Windows extracts the app's actual icon; the glyph is only a decoding fallback.
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(owner);
        button.Click += (_, _) =>
        {
            var presenter = owner.AppWindow.Presenter as OverlappedPresenter;
            if (presenter?.State == OverlappedPresenterState.Minimized) presenter.Restore();
            owner.AppWindow.Show(); owner.Activate(); SetForegroundWindow(hwnd);
        };
        bubble = new Window { Title = "Open " + owner.Title, Content = button };
        var appWindow = bubble.AppWindow;
        appWindow.SetIcon(icon);
        appWindow.IsShownInSwitchers = false;
        var floating = OverlappedPresenter.Create();
        floating.SetBorderAndTitleBar(false, false);
        floating.IsResizable = false; floating.IsMaximizable = false; floating.IsMinimizable = false;
        floating.IsAlwaysOnTop = true;
        appWindow.SetPresenter(floating);
        var scale = Math.Max(1, GetDpiForWindow(hwnd)) / 96d;
        var size = (int)Math.Round(40 * scale);
        Position();
        // DrawIconEx retains the app icon without depending on XAML's ICO decoder.
        var loaded = LoadImage(IntPtr.Zero, icon, 1, size - 8, size - 8, 0x10);
        if (loaded != IntPtr.Zero)
        {
            try { button.Content = new Microsoft.UI.Xaml.Controls.Image { Width = 28, Height = 28,
                Source = IconBitmap(loaded, Math.Max(32, size - 8)) }; }
            finally { DestroyIcon(loaded); }
        }
        appWindow.Show(false);
    }

    private void OwnerChanged(AppWindow sender, AppWindowChangedEventArgs args) { if (!disposed) Position(); }
    private void Position()
    {
        if (bubble is null) return;
        var scale = Math.Max(1, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(owner))) / 96d;
        var size = (int)Math.Round(40 * scale);
        var area = DisplayArea.GetFromWindowId(owner.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        bubble.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            Math.Max(area.X, area.X + area.Width - size - (int)(12 * scale)),
            Math.Max(area.Y, area.Y + area.Height - size - (int)((12 + 48 * slot) * scale)), size, size));
    }

    private static Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap IconBitmap(IntPtr icon, int side)
    {
        var info = new BitmapInfo { Size = 40, Width = side, Height = -side, Planes = 1, Bits = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) throw new IOException("App icon could not be decoded.");
        var bitmap = CreateDIBSection(dc, ref info, 0, out var pixels, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero) { DeleteDC(dc); throw new IOException("App icon could not be decoded."); }
        var previous = SelectObject(dc, bitmap);
        try
        {
            var data = new byte[side * side * 4]; Marshal.Copy(data, 0, pixels, data.Length);
            DrawIconEx(dc, 0, 0, icon, side, side, 0, IntPtr.Zero, 3);
            Marshal.Copy(pixels, data, 0, data.Length);
            var result = new Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap(side, side);
            using var stream = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsStream(result.PixelBuffer);
            stream.Write(data); result.Invalidate(); return result;
        }
        finally { SelectObject(dc, previous); DeleteObject(bitmap); DeleteDC(dc); }
    }

    private void Hide() { var old = bubble; bubble = null; old?.Close(); }
    public void Dispose() { if (disposed) return; disposed = true; owner.AppWindow.Changed -= OwnerChanged; Hide(); }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo
    { public uint Size; public int Width, Height; public ushort Planes, Bits; public uint Compression, ImageSize; public int X, Y; public uint Used, Important; }
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadImage(IntPtr instance, string path, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int width, int height, uint step, IntPtr brush, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
