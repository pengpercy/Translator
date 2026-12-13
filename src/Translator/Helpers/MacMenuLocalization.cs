using System.Collections.Specialized;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Translator.Helpers;

/// <summary>
/// macOS native menu localization (ported from PostDesk) & Dock icon setter (NativeAOT-safe).
/// </summary>
internal static class MacMenuLocalization
{
    public static void SetMacDockIcon()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            var uri = new Uri("avares://Translator/Assets/Branding/app_icon_macos.png");
            if (!AssetLoader.Exists(uri)) return;

            using var stream = AssetLoader.Open(uri);
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();

            var pool = Send(Send(objc_getClass("NSAutoreleasePool"), sel_registerName("alloc")), sel_registerName("init"));
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var nsData = SendBytes(
                    objc_getClass("NSData"),
                    sel_registerName("dataWithBytes:length:"),
                    pinned.AddrOfPinnedObject(),
                    (nuint)bytes.Length);
                var nsImage = Send(
                    Send(objc_getClass("NSImage"), sel_registerName("alloc")),
                    sel_registerName("initWithData:"),
                    nsData);
                if (nsImage != 0)
                {
                    var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
                    SendVoid(app, sel_registerName("setApplicationIconImage:"), nsImage);
                    Send(nsImage, sel_registerName("release"));
                }
            }
            finally
            {
                pinned.Free();
                Send(pool, sel_registerName("drain"));
            }
        }
        catch
        {
        }
    }

    public static void AttachWindowMenu(Window window)
    {
        if (!OperatingSystem.IsMacOS() || NativeMenu.GetMenu(window) is not { } menu) return;

        void Refresh() => Dispatcher.UIThread.Post(() =>
        {
            if (window.IsVisible)
                RefreshMenuBarTitles(menu);
        }, DispatcherPriority.Background);

        window.Activated += (_, _) => Refresh();
        window.Opened += (_, _) => Refresh();
    }

    public static void AttachAppMenu(NativeMenu menu, bool isChinese = true)
    {
        if (!OperatingSystem.IsMacOS()) return;

        void Refresh()
        {
            foreach (var item in menu.Items.OfType<NativeMenuItem>())
                TranslateSystemItem(item, isChinese);
        }

        Refresh();
        if (menu.Items is INotifyCollectionChanged items)
        {
            items.CollectionChanged += (_, e) =>
            {
                if (e.NewItems is null) return;
                foreach (var item in e.NewItems.OfType<NativeMenuItem>())
                    TranslateSystemItem(item, isChinese);
            };
        }
    }

    private static void TranslateSystemItem(NativeMenuItem item, bool isZh)
    {
        var translated = item.Header switch
        {
            "Services" or "服务" => isZh ? "服务" : "Services",
            "Hide Translator" or "隐藏 Translator" => isZh ? "隐藏 Translator" : "Hide Translator",
            "Hide Others" or "隐藏其他" => isZh ? "隐藏其他" : "Hide Others",
            "Show All" or "全部显示" => isZh ? "全部显示" : "Show All",
            "Quit" or "Quit Translator" or "退出 Translator" => isZh ? "退出 Translator" : "Quit Translator",
            _ => null
        };

        if (translated is null) return;
        item.Header = translated;
        if (translated is "Hide Others" or "隐藏其他")
            item.Gesture = new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt);
    }

    public static void RefreshMenuBarTitles(NativeMenu menu)
    {
        var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        var menuBar = Send(app, sel_registerName("mainMenu"));
        var count = Send(menuBar, sel_registerName("numberOfItems"));
        var itemAtIndex = sel_registerName("itemAtIndex:");
        var submenuSelector = sel_registerName("submenu");
        var titleSelector = sel_registerName("title");
        var utf8String = sel_registerName("UTF8String");
        var setTitle = sel_registerName("setTitle:");
        var itemChanged = sel_registerName("itemChanged:");

        for (nint i = 1; i < count; i++)
        {
            var item = Send(menuBar, itemAtIndex, i);
            var submenu = Send(item, submenuSelector);
            if (submenu == 0) continue;

            var title = Send(item, titleSelector);
            var header = Marshal.PtrToStringUTF8(Send(title, utf8String));
            if (!menu.Items.Any(entry => entry is NativeMenuItem { Menu: not null } group && group.Header == header))
                continue;

            if (header == Marshal.PtrToStringUTF8(Send(Send(submenu, titleSelector), utf8String)))
                continue;

            SendVoid(submenu, setTitle, title);
            SendVoid(menuBar, itemChanged, item);
        }
    }

    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjcLib)] private static extern nint objc_getClass(string name);
    [DllImport(ObjcLib)] private static extern nint sel_registerName(string name);
    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")] private static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")] private static extern nint Send(nint receiver, nint selector, nint value);
    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")] private static extern nint SendBytes(nint receiver, nint selector, IntPtr bytes, nuint length);
    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")] private static extern void SendVoid(nint receiver, nint selector, nint value);
}
