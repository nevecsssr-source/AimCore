using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace AimCore;

static class KeyNames
{
    private static readonly Dictionary<int, string> Map = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x1B] = "Esc",
        [0x20] = "Space", [0x10] = "Shift", [0x11] = "Ctrl", [0x12] = "Alt",
        [0x14] = "CapsLock", [0x21] = "PgUp", [0x22] = "PgDn", [0x23] = "End",
        [0x24] = "Home", [0x25] = "←", [0x26] = "↑", [0x27] = "→", [0x28] = "↓",
        [0x2D] = "Insert", [0x2E] = "Delete", [0x5B] = "Win", [0x5C] = "Win",
        [0x90] = "NumLock", [0xDC] = "\\", [0xDB] = "[", [0xDD] = "]", [0xBA] = ";",
        [0xDE] = "'", [0xBC] = ",", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`"
    };

    public static string Name(int vk)
    {
        if (Map.TryGetValue(vk, out var s)) return s;
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
        if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
        return "VK" + vk.ToString("X2");
    }
}

sealed class HotkeyBox : Control
{
    private readonly List<int> _keys = new();

    public event EventHandler KeysChanged;

    public HotkeyBox()
    {
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = Theme.Control;
        ForeColor = Theme.Text;
        Height = 26;
        Text = Loc.T("Не назначено", "Not assigned");
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int[] Value
    {
        get => _keys.ToArray();
        set
        {
            _keys.Clear();
            if (value != null) _keys.AddRange(value.Where(k => k > 0).Take(3));
            UpdateText(fire: false);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        e.SuppressKeyPress = true;
        if (e.KeyCode is Keys.Escape or Keys.Back)
        {
            _keys.Clear();
            UpdateText(fire: true);
            return;
        }
        int vk = e.KeyValue;
        if (vk > 0 && _keys.Count < 3 && !_keys.Contains(vk))
        {
            _keys.Add(vk);
            UpdateText(fire: true);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
    }

    protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }
    protected override void OnLeave(EventArgs e) { base.OnLeave(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, 10);
        using var fill = new SolidBrush(Enabled ? Theme.Control : Theme.Surface);
        g.FillPath(fill, path);
        using var border = new Pen(Focused ? Color.FromArgb(190, 255, 255, 255) : Theme.Border, 1f);
        g.DrawPath(border, path);
        var textRect = new Rectangle(12, 0, Math.Max(0, Width - 22), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : Theme.Dim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void UpdateText(bool fire)
    {
        Text = _keys.Count == 0 ? Loc.T("Не назначено", "Not assigned") : string.Join(" + ", _keys.Select(KeyNames.Name));
        Invalidate();
        if (fire) KeysChanged?.Invoke(this, EventArgs.Empty);
    }
}

sealed class GlobalKeyboardHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYUP = 0x0105;

    private delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    private readonly LowLevelProc _proc;
    private IntPtr _hook;
    private readonly HashSet<int> _pressed = new();

    public event Action<int> KeyDown;
    public event Action<int> KeyUp;

    public GlobalKeyboardHook()
    {
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
    }

    public bool IsDown(int vk) => _pressed.Contains(vk);

    public bool AllDown(int[] keys)
        => keys is { Length: > 0 } && keys.All(_pressed.Contains);

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int vk = Marshal.ReadInt32(lParam);
            int msg = wParam.ToInt32();
            if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
            {
                if (_pressed.Add(vk)) KeyDown?.Invoke(vk);
            }
            else if (msg is WM_KEYUP or WM_SYSKEYUP)
            {
                _pressed.Remove(vk);
                KeyUp?.Invoke(vk);
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}

