using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 设置项的开关，用法和 ToggleSwitch 相同
public sealed partial class OnOffSwitch : UserControl
{
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(
        nameof(IsOn), typeof(bool), typeof(OnOffSwitch), new PropertyMetadata(false, (d, _) => ((OnOffSwitch)d).Sync()));

    public OnOffSwitch()
    {
        InitializeComponent();
        IsEnabledChanged += (_, _) => StateText.Opacity = Dimming.Unless(IsEnabled);
    }

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    /// <summary>读屏软件读出的名称</summary>
    public string Label
    {
        get => AutomationProperties.GetName(Switch);
        set => AutomationProperties.SetName(Switch, value);
    }

    private void Sync()
    {
        Switch.IsOn = IsOn;
        StateText.Text = IsOn ? "开" : "关";
    }

    private void Switch_Toggled(object sender, RoutedEventArgs e) => IsOn = Switch.IsOn;
}
