using System.Runtime.InteropServices;
using HdrToggle.Rules;

namespace HdrToggle.Monitoring;

/// <summary>
/// Registers system-wide hotkeys on a message-only window, so they work from anywhere —
/// including while a fullscreen game or video has focus and the tray icon is nowhere
/// near the mouse. One is the peek toggle; the rest are the user's own HDR / black-out
/// hotkeys (<see cref="HotkeyBinding"/>).
/// </summary>
public sealed class HotkeyManager : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0xB07;
    private const int FirstBindingId = 0xC00; // binding i is registered as FirstBindingId + i

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000; // one message per press, not per key-repeat

    private static readonly IntPtr HwndMessage = new(-3);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private Keys _current = Keys.None;
    private bool _registered;

    private List<HotkeyBinding> _bindings = new();

    /// <summary>Bindings Windows accepted, by the id they're registered under.</summary>
    private readonly Dictionary<int, HotkeyBinding> _registeredBindings = new();

    /// <summary>Raised on the UI thread when the registered combo is pressed.</summary>
    public event Action? Pressed;

    /// <summary>Raised on the UI thread when one of the user's own hotkeys is pressed.</summary>
    public event Action<HotkeyBinding>? BindingPressed;

    /// <summary>Raised whenever the registered combo changes, so menus can relabel.</summary>
    public event Action? Changed;

    public HotkeyManager()
    {
        try
        {
            CreateHandle(new CreateParams { Parent = HwndMessage });
        }
        catch
        {
            // Message-only parenting is the tidy option, not a requirement.
            CreateHandle(new CreateParams());
        }
    }

    /// <summary>The combo the user picked, whether or not Windows accepted it.</summary>
    public Keys Current => _current;

    /// <summary>False when a combo is configured but another app already owns it.</summary>
    public bool IsRegistered => _registered;

    /// <summary>
    /// Swaps the registered combo. <see cref="Keys.None"/> just clears it.
    /// Returns false only when Windows refuses a real combo, i.e. it is already taken.
    /// </summary>
    public bool Register(Keys hotkey)
    {
        Suspend();
        _current = hotkey;

        var key = hotkey & Keys.KeyCode;
        if (key == Keys.None)
        {
            Logger.Log("Peek hotkey cleared.");
            Changed?.Invoke();
            return true;
        }

        _registered = RegisterHotKey(Handle, HotkeyId, Modifiers(hotkey), (uint)key);
        Logger.Log(_registered
            ? $"Peek hotkey registered: {Describe(hotkey)}"
            : $"Peek hotkey {Describe(hotkey)} rejected — another app already owns it.");

        Changed?.Invoke();
        return _registered;
    }

    private static uint Modifiers(Keys hotkey)
    {
        uint mods = ModNoRepeat;
        if (hotkey.HasFlag(Keys.Control)) mods |= ModControl;
        if (hotkey.HasFlag(Keys.Alt)) mods |= ModAlt;
        if (hotkey.HasFlag(Keys.Shift)) mods |= ModShift;
        return mods;
    }

    /// <summary>
    /// Releases the combo without forgetting it — used while the settings field is
    /// capturing keys, otherwise the hotkey would swallow its own replacement.
    /// </summary>
    public void Suspend()
    {
        if (!_registered)
            return;
        UnregisterHotKey(Handle, HotkeyId);
        _registered = false;
    }

    /// <summary>The user's hotkeys as last handed to <see cref="RegisterBindings"/>.</summary>
    public IReadOnlyList<HotkeyBinding> Bindings => _bindings;

    /// <summary>False when that binding's combo is already owned by another app.</summary>
    public bool IsBindingRegistered(HotkeyBinding binding) => _registeredBindings.ContainsValue(binding);

    /// <summary>
    /// Replaces the user's hotkeys with <paramref name="bindings"/>. Returns how many
    /// Windows refused because another app already owns the combo.
    /// </summary>
    public int RegisterBindings(IEnumerable<HotkeyBinding> bindings)
    {
        SuspendBindings();
        _bindings = bindings.ToList();

        int refused = 0;
        for (int i = 0; i < _bindings.Count; i++)
        {
            var binding = _bindings[i];
            var key = binding.Keys & Keys.KeyCode;
            if (key == Keys.None)
                continue;
            int id = FirstBindingId + i;
            if (RegisterHotKey(Handle, id, Modifiers(binding.Keys), (uint)key))
            {
                _registeredBindings[id] = binding;
            }
            else
            {
                refused++;
                Logger.Log($"Hotkey {Describe(binding.Keys)} rejected — another app already owns it.");
            }
        }
        if (_bindings.Count > 0)
            Logger.Log($"{_registeredBindings.Count} of {_bindings.Count} custom hotkey(s) registered.");
        Changed?.Invoke();
        return refused;
    }

    /// <summary>Releases the user's hotkeys without forgetting them (see <see cref="Suspend"/>).</summary>
    public void SuspendBindings()
    {
        foreach (int id in _registeredBindings.Keys)
            UnregisterHotKey(Handle, id);
        _registeredBindings.Clear();
    }

    /// <summary>Releases every hotkey while a field is capturing keys; <see cref="ResumeAll"/> puts them back.</summary>
    public void SuspendAll()
    {
        Suspend();
        SuspendBindings();
    }

    public void ResumeAll()
    {
        Register(_current);
        RegisterBindings(_bindings);
    }

    /// <summary>How many keys a combo takes: each modifier plus the key itself.</summary>
    public static int KeyCount(Keys hotkey)
    {
        int count = (hotkey & Keys.KeyCode) == Keys.None ? 0 : 1;
        if (hotkey.HasFlag(Keys.Control)) count++;
        if (hotkey.HasFlag(Keys.Alt)) count++;
        if (hotkey.HasFlag(Keys.Shift)) count++;
        return count;
    }

    /// <summary>Human-readable combo, e.g. "Ctrl+Alt+B".</summary>
    public static string Describe(Keys hotkey)
    {
        var key = hotkey & Keys.KeyCode;
        if (key == Keys.None)
            return "None";

        var parts = new List<string>(4);
        if (hotkey.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (hotkey.HasFlag(Keys.Alt)) parts.Add("Alt");
        if (hotkey.HasFlag(Keys.Shift)) parts.Add("Shift");
        parts.Add(KeyName(key));
        return string.Join("+", parts);
    }

    private static string KeyName(Keys key) => key switch
    {
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (key - Keys.D0))).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => "Num" + (key - Keys.NumPad0),
        Keys.Oemtilde => "`",
        Keys.OemMinus => "-",
        Keys.Oemplus => "=",
        Keys.OemOpenBrackets => "[",
        Keys.OemCloseBrackets => "]",
        Keys.OemPipe => "\\",
        Keys.OemSemicolon => ";",
        Keys.OemQuotes => "'",
        Keys.Oemcomma => ",",
        Keys.OemPeriod => ".",
        Keys.OemQuestion => "/",
        Keys.Space => "Space",
        _ => key.ToString(),
    };

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            int id = m.WParam.ToInt32();
            if (id == HotkeyId)
                Pressed?.Invoke();
            else if (_registeredBindings.TryGetValue(id, out var binding))
                BindingPressed?.Invoke(binding);
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        SuspendAll();
        if (Handle != IntPtr.Zero)
            DestroyHandle();
    }
}
