using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NandoPro.UI;

/// <summary>Minimal replacement of the QSpinBox used by the Qt version.</summary>
public sealed class NumberBox : Grid
{
    private readonly TextBox _edit = new()
    {
        VerticalContentAlignment = VerticalAlignment.Center,
        Padding = new Thickness(4, 1, 4, 1),
        MinWidth = 60
    };

    private readonly RepeatButton _up = new() { Content = "\u25B2", FontSize = 6, Focusable = false };
    private readonly RepeatButton _down = new() { Content = "\u25BC", FontSize = 6, Focusable = false };

    private int _value;
    private int _minimum;
    private int _maximum = 100;
    private bool _updating;

    public NumberBox()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var buttons = new Grid();
        buttons.RowDefinitions.Add(new RowDefinition());
        buttons.RowDefinitions.Add(new RowDefinition());
        SetRow(_up, 0);
        SetRow(_down, 1);
        SetColumn(_up, 0);
        SetColumn(_down, 0);
        buttons.Children.Add(_up);
        buttons.Children.Add(_down);

        SetColumn(_edit, 0);
        SetColumn(buttons, 1);
        Children.Add(_edit);
        Children.Add(buttons);

        _edit.Text = "0";
        _edit.LostFocus += (_, _) => Commit();
        _edit.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) Commit();
        };
        _up.Click += (_, _) => Value++;
        _down.Click += (_, _) => Value--;
    }

    public event EventHandler? ValueChanged;

    public int Minimum
    {
        get => _minimum;
        set
        {
            _minimum = value;
            if (_value < _minimum) Value = _minimum;
        }
    }

    public int Maximum
    {
        get => _maximum;
        set
        {
            _maximum = Math.Max(value, _minimum);
            if (_value > _maximum) Value = _maximum;
        }
    }

    public bool IsReadOnly
    {
        get => !_edit.IsEnabled;
        set
        {
            _edit.IsEnabled = !value;
            _up.IsEnabled = !value;
            _down.IsEnabled = !value;
        }
    }

    public int Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(value, _minimum, _maximum);
            if (clamped == _value && _edit.Text == clamped.ToString(CultureInfo.InvariantCulture))
            {
                return;
            }

            _value = clamped;
            _updating = true;
            _edit.Text = _value.ToString(CultureInfo.InvariantCulture);
            _updating = false;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetRange(int minimum, int maximum)
    {
        _minimum = minimum;
        _maximum = Math.Max(maximum, minimum);
        Value = Math.Clamp(_value, _minimum, _maximum);
    }

    private void Commit()
    {
        if (_updating)
        {
            return;
        }

        if (int.TryParse(_edit.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            Value = parsed;
        }
        else
        {
            _edit.Text = _value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
