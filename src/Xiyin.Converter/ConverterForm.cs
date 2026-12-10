using System.Diagnostics;

namespace Xiyin.Converter;

// 转换工具的窗口：选择文件夹，转换，显示每个卡池的条数
[System.ComponentModel.DesignerCategory("")]
public sealed class ConverterForm : Form
{
    private readonly TextBox _dataBox = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly TextBox _outputBox = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly Button _convertButton = new() { Text = "开始转换", AutoSize = true, Padding = new Padding(12, 2, 12, 2) };
    private readonly Button _openButton = new() { Text = "打开输出文件夹", AutoSize = true, Enabled = false };
    private readonly TextBox _logBox = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        WordWrap = true,
    };

    public ConverterForm()
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = "汐音 · 原项目抽卡数据转换";
        Font = new Font("Microsoft YaHei UI", 9F);
        ClientSize = new Size(640, 440);
        MinimumSize = new Size(520, 360);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);

        _outputBox.Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        _logBox.Text = "选择原项目的 data 文件夹（例如 F:\\WutheringWavesTool\\data），再点“开始转换”。" + Environment.NewLine
                       + "只读取原文件，不会修改或删除。";

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 3,
            RowCount = 4,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        layout.Controls.Add(CreateLabel("原项目的 data 文件夹"), 0, 0);
        layout.Controls.Add(_dataBox, 1, 0);
        layout.Controls.Add(BrowseButton(_dataBox), 2, 0);

        layout.Controls.Add(CreateLabel("输出到"), 0, 1);
        layout.Controls.Add(_outputBox, 1, 1);
        layout.Controls.Add(BrowseButton(_outputBox), 2, 1);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 6) };
        buttons.Controls.Add(_convertButton);
        buttons.Controls.Add(_openButton);
        layout.Controls.Add(buttons, 0, 2);
        layout.SetColumnSpan(buttons, 3);

        layout.Controls.Add(_logBox, 0, 3);
        layout.SetColumnSpan(_logBox, 3);

        Controls.Add(layout);
        AcceptButton = _convertButton;

        _convertButton.Click += OnConvertClick;
        _openButton.Click += (_, _) => OpenFolder(_outputBox.Text);

        ActiveControl = _dataBox;
    }

    private async void OnConvertClick(object? sender, EventArgs e)
    {
        var data = _dataBox.Text.Trim().Trim('"');
        var output = _outputBox.Text.Trim().Trim('"');
        if (output.Length == 0)
        {
            output = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            _outputBox.Text = output;
        }

        if (data.Length == 0)
        {
            _logBox.Text = "请先选择原项目的 data 文件夹。";
            return;
        }

        _convertButton.Enabled = false;
        _openButton.Enabled = false;
        _logBox.Text = "正在转换…";

        var writer = new StringWriter();
        var code = await Task.Run(() => ConverterApp.Run([data, output], writer, DateTimeOffset.Now));

        _logBox.Text = writer.ToString();
        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.ScrollToCaret();
        _convertButton.Enabled = true;
        _openButton.Enabled = code == 0;
    }

    private static Label CreateLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 6, 8, 6),
    };

    private static Button BrowseButton(TextBox target)
    {
        var button = new Button { Text = "选择…", AutoSize = true, Margin = new Padding(6, 3, 0, 3) };
        button.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择文件夹" };
            if (Directory.Exists(target.Text))
            {
                dialog.InitialDirectory = target.Text;
            }

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                target.Text = dialog.SelectedPath;
            }
        };
        return button;
    }

    private static void OpenFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true })?.Dispose();
        }
    }
}