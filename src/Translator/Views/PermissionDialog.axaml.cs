using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Translator.Services;

namespace Translator.Views;

public partial class PermissionDialog : Window
{
    private readonly MacPermissionKind _kind;

    public PermissionDialog() : this(MacPermissionKind.ScreenRecording)
    {
    }

    public PermissionDialog(MacPermissionKind kind)
    {
        _kind = kind;
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);

        if (kind == MacPermissionKind.ScreenRecording)
        {
            Title = "需要录屏权限";
            TitleText.Text = "截图翻译需要「录屏与系统录音」权限";
            DetailText.Text = "macOS 要求应用获得录屏权限后才能识别其他窗口中的文字，否则截图只会包含桌面壁纸。原始截图识别后会立即删除，不会写入历史记录。";
            HintText.Text = "请点击「前往系统设置」，在「隐私与安全性 → 录屏与系统录音」中勾选 Translator。授权后可能需要重启应用生效；取消后仍可手动输入翻译。";
            if (this.FindResource("IconScreenshot") is Geometry g)
                PermissionIcon.Data = g;
        }
        else
        {
            Title = "需要辅助功能权限";
            TitleText.Text = "划词翻译需要「辅助功能」权限";
            DetailText.Text = "仅在您主动按下划词快捷键时读取当前选中的文本，不会在后台监控键盘或剪贴板。";
            HintText.Text = "请点击「前往系统设置」，在「隐私与安全性 → 辅助功能」中勾选 Translator。授权后即可在任意应用中划词翻译；取消后仍可手动输入翻译。";
            if (this.FindResource("IconSelection") is Geometry g)
                PermissionIcon.Data = g;
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();

    private void OnOpenSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (_kind == MacPermissionKind.ScreenRecording)
            MacPermissionService.OpenScreenRecordingSettings();
        else
            MacPermissionService.OpenAccessibilitySettings();
        Close();
    }
}
