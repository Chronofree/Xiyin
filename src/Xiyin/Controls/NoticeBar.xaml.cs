using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Xiyin.Controls;

// 页面里的提示条：图标、标题和说明，右边可以带一个操作按钮和关闭按钮
public sealed partial class NoticeBar : UserControl
{
    public static readonly DependencyProperty IsErrorProperty = Register(nameof(IsError), typeof(bool), false);
    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), typeof(string), "");
    public static readonly DependencyProperty TextProperty = Register(nameof(Text), typeof(string), "");
    public static readonly DependencyProperty ActionTextProperty = Register(nameof(ActionText), typeof(string), "");
    public static readonly DependencyProperty ShowActionProperty = Register(nameof(ShowAction), typeof(bool), true);
    public static readonly DependencyProperty CloseCommandProperty = Register(nameof(CloseCommand), typeof(ICommand), null);

    public NoticeBar()
    {
        InitializeComponent();
        Apply();
    }

    public event RoutedEventHandler? ActionClick;

    // 出错时图标用红色
    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    // 为空时没有操作按钮
    public string ActionText
    {
        get => (string)GetValue(ActionTextProperty);
        set => SetValue(ActionTextProperty, value);
    }

    public bool ShowAction
    {
        get => (bool)GetValue(ShowActionProperty);
        set => SetValue(ShowActionProperty, value);
    }

    // 为空时没有关闭按钮
    public ICommand? CloseCommand
    {
        get => (ICommand?)GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    private static DependencyProperty Register(string name, Type type, object? defaultValue) =>
        DependencyProperty.Register(
            name,
            type,
            typeof(NoticeBar),
            new PropertyMetadata(defaultValue, (d, _) => ((NoticeBar)d).Apply()));

    private void Apply()
    {
        Icon.Glyph = IsError ? "\uE783" : "\uE7BA";
        Icon.Style = (Style)Resources[IsError ? "ErrorIconStyle" : "WarningIconStyle"];
        TitleText.Text = Title ?? "";
        DescriptionText.Text = Text ?? "";

        ActionButton.Content = ActionText;
        ActionButton.Visibility = VisibleWhen(ShowAction && !string.IsNullOrEmpty(ActionText));
        CloseButton.Command = CloseCommand;
        CloseButton.Visibility = VisibleWhen(CloseCommand is not null);
    }

    private static Visibility VisibleWhen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void ActionButton_Click(object sender, RoutedEventArgs e) => ActionClick?.Invoke(this, e);
}
