using System.ComponentModel;
using System.Globalization;

namespace AimCore;

// Numeric input with clearly visible - / + steppers and a reset-to-default button.
sealed class NumBox : Control
{
    private decimal _min, _max, _step, _default, _value;
    private readonly int _decimals;
    private readonly Panel _host;
    private readonly TextBox _edit;
    private readonly FlatButton _minus, _plus, _reset;
    private bool _sync;

    public event EventHandler ValueChanged;

    public NumBox(decimal min, decimal max, decimal value, decimal step, int decimals = 0)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
        _min = min;
        _max = Math.Max(min, max);
        _step = step > 0 ? step : 1;
        _decimals = Math.Max(0, decimals);
        _default = Clamp(Round(value));
        _value = _default;
        Size = new Size(190, 28);
        Margin = new Padding(0);
        TabStop = false;

        _host = new InputShell { Height = Height, Radius = 10, Fill = Theme.Control };
        _edit = new TextBox
        {
            BorderStyle = BorderStyle.None, BackColor = Theme.Control, ForeColor = Theme.Text,
            Font = new Font("Segoe UI", 9f), TextAlign = HorizontalAlignment.Left
        };
        _minus = MakeButton("-", 10.5f);
        _plus = MakeButton("+", 10.5f);
        _reset = MakeButton(Loc.T("Сбросить", "Reset"), 8.5f);
        _edit.Enter += (_, _) => _edit.SelectAll();
        _edit.TextChanged += (_, _) => OnEditChanged();
        _edit.Leave += (_, _) => CommitEdit(false);
        _edit.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; CommitEdit(true); }
            else if (e.KeyCode == Keys.Up) { e.Handled = true; e.SuppressKeyPress = true; StepUp(); }
            else if (e.KeyCode == Keys.Down) { e.Handled = true; e.SuppressKeyPress = true; StepDown(); }
        };
        _minus.Click += (_, _) => StepDown();
        _plus.Click += (_, _) => StepUp();
        _reset.Click += (_, _) => Reset();
        _host.Controls.Add(_edit);
        Controls.Add(_host);
        Controls.Add(_minus);
        Controls.Add(_plus);
        Controls.Add(_reset);
        UpdateText();
        UpdateButtons();
        LayoutChildren();
    }

    private static FlatButton MakeButton(string text, float fontSize)
    {
        var b = new FlatButton
        {
            Text = text, Radius = 10, Font = new Font("Segoe UI", fontSize, FontStyle.Bold), TabStop = false,
            MinimumSize = new Size(1, 1)
        };
        Theme.StyleButton(b);
        return b;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Value
    {
        get => _value;
        set
        {
            decimal v = Clamp(Round(value));
            bool changed = v != _value;
            _value = v;
            UpdateText();
            UpdateButtons();
            if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Minimum
    {
        get => _min;
        set
        {
            _min = value;
            if (_max < _min) _max = _min;
            if (_value < _min) Value = _min;
            else UpdateButtons();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Maximum
    {
        get => _max;
        set
        {
            _max = value;
            if (_min > _max) _min = _max;
            if (_value > _max) Value = _max;
            else UpdateButtons();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Increment
    {
        get => _step;
        set => _step = value > 0 ? value : 1;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DecimalPlaces => _decimals;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal DefaultValue => _default;

    public void StepUp() => Value = _value + _step;
    public void StepDown() => Value = _value - _step;

    public void Reset()
    {
        if (_value == _default)
        {
            UpdateText();
            UpdateButtons();
            return;
        }
        Value = _default;
    }

    private decimal Clamp(decimal v) => Math.Min(_max, Math.Max(_min, v));

    // FlatButtons clear their rounded corners with Parent.BackColor, so match the surrounding panel instead of staying transparent.
    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (Parent != null) BackColor = Parent.BackColor;
    }

    private decimal Round(decimal v)
        => _decimals <= 0 ? Math.Round(v, 0, MidpointRounding.AwayFromZero)
            : Math.Round(v, _decimals, MidpointRounding.AwayFromZero);

    private void OnEditChanged()
    {
        if (_sync) return;
        if (!TryParseValue(_edit.Text, out decimal v)) return;
        decimal r = Clamp(Round(v));
        bool changed = r != _value;
        _value = r;
        UpdateButtons();
        if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CommitEdit(bool selectAll)
    {
        if (!TryParseValue(_edit.Text, out decimal v)) v = _value;
        decimal r = Clamp(Round(v));
        bool changed = r != _value;
        _value = r;
        UpdateText();
        UpdateButtons();
        if (selectAll) _edit.SelectAll();
        if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool TryParseValue(string text, out decimal value)
    {
        text = (text ?? "").Trim();
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value)) return true;
        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private void UpdateText()
    {
        _sync = true;
        _edit.Text = _decimals <= 0
            ? ((long)Math.Round(_value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.CurrentCulture)
            : _value.ToString("0." + new string('#', _decimals), CultureInfo.CurrentCulture);
        _sync = false;
    }

    private void UpdateButtons()
    {
        bool on = Enabled;
        _minus.Enabled = on && _value > _min;
        _plus.Enabled = on && _value < _max;
        _reset.Enabled = on;
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        UpdateButtons();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
    }

    private void LayoutChildren()
    {
        if (_reset == null || _edit == null) return;
        int h = Math.Max(20, Height);
        int gap = 3;
        int signW = 30;
        int resetW = Math.Max(52, TextRenderer.MeasureText(_reset.Text, _reset.Font).Width + 12);
        int textW = Math.Max(28, Width - signW * 2 - resetW - gap * 3);
        _host.SetBounds(0, 0, textW, h);
        _edit.SetBounds(10, Math.Max(1, (h - _edit.PreferredHeight) / 2), Math.Max(8, textW - 20), _edit.PreferredHeight);
        int x = textW + gap;
        _minus.SetBounds(x, 0, signW, h);
        x += signW + gap;
        _plus.SetBounds(x, 0, signW, h);
        x += signW + gap;
        _reset.SetBounds(x, 0, Math.Max(10, Width - x), h);
    }
}
