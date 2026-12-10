using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Themes;

namespace Xiyin.Controls;

public enum StatusKind
{
    Loading,
    Neutral,
    Accent,
    Error,
}

// 页面或卡片的状态显示：加载中、空状态、出错等
public sealed partial class StatusCard : UserControl
{
    public static readonly DependencyProperty KindProperty = Register(nameof(Kind), typeof(StatusKind), StatusKind.Neutral);
    public static readonly DependencyProperty GlyphProperty = Register(nameof(Glyph), typeof(string), "");
    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), typeof(string), "");
    public static readonly DependencyProperty TextProperty = Register(nameof(Text), typeof(string), "");
    public static readonly DependencyProperty BodyProperty = Register(nameof(Body), typeof(object), null);
    public static readonly DependencyProperty ActionsProperty = Register(nameof(Actions), typeof(object), null);
    public static readonly DependencyProperty CompactProperty = Register(nameof(Compact), typeof(bool), false);

    private long _visibilityToken;
    private bool _watching;

    public StatusCard()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        Apply();
    }

    public StatusKind Kind
    {
        get => (StatusKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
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

    public object? Body
    {
        get => GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public bool Compact
    {
        get => (bool)GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    private static DependencyProperty Register(string name, Type type, object? defaultValue) =>
        DependencyProperty.Register(
            name,
            type,
            typeof(StatusCard),
            new PropertyMetadata(defaultValue, (d, _) => ((StatusCard)d).Apply()));

    private static string DefaultGlyph(StatusKind kind) => kind switch
    {
        StatusKind.Error => "",
        StatusKind.Accent => "",
        _ => "",
    };

    private void Apply()
    {
        var loading = Kind == StatusKind.Loading;
        var compact = Compact;

        Ring.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        Card.Visibility = loading ? Visibility.Collapsed : Visibility.Visible;
        UpdateRing();

        if (compact)
        {
            Ring.Width = 20;
            Ring.Height = 20;
            Ring.Margin = new Thickness(0);
            Ring.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            Ring.ClearValue(WidthProperty);
            Ring.ClearValue(HeightProperty);
            Ring.Margin = new Thickness(0, 64, 0, 0);
            Ring.HorizontalAlignment = HorizontalAlignment.Center;
        }

        Card.Style = (Style)Resources[compact ? "CompactCardStyle" : "PageCardStyle"];
        Stack.Spacing = compact ? 8 : 16;
        Icon.FontSize = compact ? 20 : 24;
        TitleText.FontSize = compact ? 14 : 18;
        TitleText.FontWeight = compact ? FontWeights.Normal : FontWeights.SemiBold;

        Icon.Style = (Style)Resources[Kind switch
        {
            StatusKind.Accent => "AccentIconStyle",
            StatusKind.Error => "ErrorIconStyle",
            _ => "NeutralIconStyle",
        }];
        Icon.Glyph = string.IsNullOrEmpty(Glyph) ? DefaultGlyph(Kind) : Glyph;

        TitleText.Text = Title ?? "";
        DescriptionText.Text = Text ?? "";
        DescriptionText.Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        DescriptionText.IsTextSelectionEnabled = Kind == StatusKind.Error;

        BodyPresenter.Content = Body;
        BodyPresenter.Visibility = Body is null ? Visibility.Collapsed : Visibility.Visible;
        ActionsPresenter.Content = Actions;
        ActionsPresenter.Visibility = Actions is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_watching)
        {
            _visibilityToken = RegisterPropertyChangedCallback(VisibilityProperty, OnVisibilityChanged);
            _watching = true;
        }

        UpdateRing();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_watching)
        {
            UnregisterPropertyChangedCallback(VisibilityProperty, _visibilityToken);
            _watching = false;
        }

        Ring.IsActive = false;
    }

    private void OnVisibilityChanged(DependencyObject sender, DependencyProperty property)
    {
        UpdateRing();
        if (Visibility != Visibility.Visible)
        {
            return;
        }

        MotionHelper.PlayItemEnter(this, TimeSpan.Zero);

        if (Kind != StatusKind.Loading)
        {
            var peer = FrameworkElementAutomationPeer.FromElement(TitleText)
                ?? FrameworkElementAutomationPeer.CreatePeerForElement(TitleText);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    private void UpdateRing() =>
        Ring.IsActive = IsLoaded && Kind == StatusKind.Loading && Visibility == Visibility.Visible;
}
