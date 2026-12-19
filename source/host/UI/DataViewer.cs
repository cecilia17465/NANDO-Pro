using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace NandoPro.UI;

/// <summary>
/// Hex viewer of a file, modelled after dataviewer.cpp of the Qt version: 16 bytes
/// per line, an address column, the hex dump and the ASCII representation. Only the
/// visible part of the file is read, so arbitrarily large images can be displayed.
/// </summary>
public sealed class DataViewer : Grid
{
    private const int BytesPerLine = 16;

    private readonly ScrollBar _verticalBar = new()
    {
        Orientation = Orientation.Vertical,
        SmallChange = 1,
        LargeChange = 16,
        Focusable = false
    };

    private readonly ScrollBar _horizontalBar = new()
    {
        Orientation = Orientation.Horizontal,
        SmallChange = 40,
        LargeChange = 400,
        Focusable = false
    };

    private readonly byte[] _bytes = new byte[BytesPerLine * 4096];

    private FileStream? _stream;
    private string? _path;
    private long _length;
    private int _firstLine;
    private double _xOffset;

    private Typeface _typeface = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private double _fontSize = 12;
    private double _charWidth = 7;
    private double _rowHeight = 18;
    private double _pixelsPerDip = 1;
    private int _addressDigits = 8;
    private double _contentWidth;

    private static readonly Brush Foreground = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
    private static readonly Brush AddressBrush = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));
    private static readonly Brush AsciiBrush = new SolidColorBrush(Color.FromRgb(0x10, 0x60, 0x10));
    private static readonly Brush PairBrush = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));
    private static readonly Brush HeaderBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF4));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE4)), 1);

    public DataViewer()
    {
        Background = Brushes.White;
        ClipToBounds = true;

        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        SetRow(_verticalBar, 0);
        SetColumn(_verticalBar, 1);
        SetRow(_horizontalBar, 1);
        SetColumn(_horizontalBar, 0);
        Children.Add(_verticalBar);
        Children.Add(_horizontalBar);

        _verticalBar.Visibility = Visibility.Collapsed;
        _horizontalBar.Visibility = Visibility.Collapsed;

        _verticalBar.ValueChanged += (_, _) =>
        {
            _firstLine = (int)_verticalBar.Value;
            InvalidateVisual();
        };

        _horizontalBar.ValueChanged += (_, _) =>
        {
            _xOffset = _horizontalBar.Value;
            InvalidateVisual();
        };

        RecalculateMetrics();
    }

    /// <summary>Font used by the dump; the Qt version switched to Courier New 9 on Windows.</summary>
    public FontFamily DumpFontFamily
    {
        get => _typeface.FontFamily;
        set
        {
            _typeface = new Typeface(value, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            RecalculateMetrics();
            InvalidateVisual();
        }
    }

    public double DumpFontSize
    {
        get => _fontSize;
        set
        {
            _fontSize = value;
            RecalculateMetrics();
            InvalidateVisual();
        }
    }

    public string? FilePath => _path;

    public long Length => _length;

    public void SetFile(string? path)
    {
        _stream?.Dispose();
        _stream = null;
        _path = path;
        _length = 0;

        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                _stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
                _length = _stream.Length;
            }
            catch (IOException)
            {
                _stream = null;
                _length = 0;
            }
        }

        _firstLine = 0;
        _xOffset = 0;
        RecalculateMetrics();
        UpdateScrollBars();
        InvalidateVisual();
    }

    /// <summary>Re-reads the file after its content changed (finished read/write).</summary>
    public void Refresh()
    {
        var path = _path;
        SetFile(path);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateScrollBars();
    }

    protected override void OnMouseWheel(System.Windows.Input.MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollLines(-Math.Sign(e.Delta) * 3);
        e.Handled = true;
    }

    private void ScrollLines(int delta)
    {
        var maximum = _verticalBar.Maximum;
        var value = Math.Clamp(_firstLine + delta, 0, maximum);
        _verticalBar.Value = value;
    }

    private void RecalculateMetrics()
    {
        _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var probe = BuildText("0123456789ABCDEF", Foreground);
        _charWidth = Math.Max(1, probe.WidthIncludingTrailingWhitespace / 16.0);
        _rowHeight = Math.Max(1, probe.Height * 1.25);

        _addressDigits = 8;
        var largest = Math.Max(0, _length - 1);
        var digits = largest == 0 ? 1 : (int)Math.Floor(Math.Log(largest, 16)) + 1;
        _addressDigits = Math.Max(_addressDigits, digits);

        // address column, separator, 16 * "XX " and the ASCII column
        _contentWidth = (_addressDigits + 2) * _charWidth + BytesPerLine * 3 * _charWidth +
                        (BytesPerLine + 2) * _charWidth;
    }

    private void UpdateScrollBars()
    {
        var headerHeight = _rowHeight;
        var viewHeight = Math.Max(0, ActualHeight - _horizontalBar.ActualHeight - headerHeight);
        var visibleLines = Math.Max(1, (int)(viewHeight / _rowHeight));
        var totalLines = (int)((_length + BytesPerLine - 1) / BytesPerLine);

        _verticalBar.Maximum = Math.Max(0, totalLines - visibleLines);
        _verticalBar.ViewportSize = visibleLines;
        _verticalBar.LargeChange = Math.Max(1, visibleLines - 1);
        _verticalBar.Visibility = totalLines > visibleLines ? Visibility.Visible : Visibility.Collapsed;
        if (_firstLine > _verticalBar.Maximum) _firstLine = (int)_verticalBar.Maximum;
        _verticalBar.Value = _firstLine;

        var viewWidth = Math.Max(0, ActualWidth - _verticalBar.ActualWidth);
        var maximum = Math.Max(0, _contentWidth - viewWidth + 8);
        _horizontalBar.Maximum = maximum;
        _horizontalBar.ViewportSize = Math.Max(1, viewWidth);
        _horizontalBar.LargeChange = Math.Max(1, viewWidth);
        _horizontalBar.Visibility = maximum > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_xOffset > maximum) _xOffset = maximum;
        _horizontalBar.Value = _xOffset;
    }

    private FormattedText BuildText(string text, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, _fontSize, brush, _pixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        var width = Math.Max(0, ActualWidth - _verticalBar.ActualWidth);
        var height = Math.Max(0, ActualHeight - _horizontalBar.ActualHeight);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var left = -(double)(int)_xOffset;
        var addressX = left + _charWidth;
        var hexX = left + (_addressDigits + 2) * _charWidth;
        var asciiX = hexX + BytesPerLine * 3 * _charWidth + _charWidth;

        // Header
        dc.DrawRectangle(HeaderBrush, null, new Rect(0, 0, width, _rowHeight));
        dc.DrawLine(GridPen, new Point(0, _rowHeight), new Point(width, _rowHeight));
        dc.DrawText(BuildText("ADDRESS", AddressBrush), new Point(addressX, 0));
        dc.DrawText(BuildText("HEX", AddressBrush), new Point(hexX, 0));
        dc.DrawText(BuildText("ASCII", AddressBrush), new Point(asciiX, 0));

        if (_stream is null || _length == 0)
        {
            return;
        }

        var firstLine = _firstLine;
        var lineCount = (int)((height - _rowHeight) / _rowHeight) + 1;
        var byteStart = (long)firstLine * BytesPerLine;
        var byteCount = (long)lineCount * BytesPerLine;
        if (byteStart >= _length)
        {
            return;
        }

        byteCount = Math.Min(byteCount, _length - byteStart);
        int available;
        try
        {
            _stream.Position = byteStart;
            available = (int)Math.Min(byteCount, _bytes.Length);
            available = _stream.Read(_bytes, 0, available);
        }
        catch (IOException)
        {
            return;
        }

        dc.PushClip(new RectangleGeometry(new Rect(0, _rowHeight, width, height - _rowHeight)));

        var hexCharBrush = Foreground;
        var lineIndex = 0;
        for (var offset = 0; offset < available; offset += BytesPerLine, lineIndex++)
        {
            var y = _rowHeight + lineIndex * _rowHeight;

            // alternating background for every other two-byte pair
            for (var pair = 0; pair < BytesPerLine / 2; pair++)
            {
                if (pair % 2 != 0) continue;
                var pairOffset = offset + pair * 2;
                if (pairOffset >= available) break;
                var x = hexX + pair * 2 * 3 * _charWidth;
                dc.DrawRectangle(PairBrush, null, new Rect(x, y, 6 * _charWidth, _rowHeight));
            }

            var address = (long)(firstLine + lineIndex) * BytesPerLine;
            dc.DrawText(BuildText(address.ToString("X8"), AddressBrush), new Point(addressX, y));

            for (var i = 0; i < BytesPerLine && offset + i < available; i++)
            {
                var value = _bytes[offset + i];
                dc.DrawText(BuildText(value.ToString("x2"), hexCharBrush),
                    new Point(hexX + i * 3 * _charWidth, y));
            }

            var asciiStart = asciiX;
            for (var i = 0; i < BytesPerLine && offset + i < available; i++)
            {
                var value = _bytes[offset + i];
                var ch = value is >= 0x20 and < 0x7F ? ((char)value).ToString() : ".";
                dc.DrawText(BuildText(ch, AsciiBrush), new Point(asciiStart + i * _charWidth, y));
            }
        }

        dc.Pop();
    }
}
