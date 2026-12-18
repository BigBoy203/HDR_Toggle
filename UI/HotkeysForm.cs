using HdrToggle.Display;
using HdrToggle.Monitoring;
using HdrToggle.Rules;

namespace HdrToggle.UI;

/// <summary>
/// The user's own hotkeys: pick up to three keys, what they do (switch HDR, black out or
/// dim) and which display they do it to. Opened from the "+ Add game" menu. Every change
/// is saved and registered straight away, so there is no OK / Cancel.
/// </summary>
public sealed class HotkeysForm : Form
{
    private const int MaxKeys = 3;
    private const string AllDisplays = "All displays";

    private static readonly HotkeyAction[] Actions =
    {
        HotkeyAction.ToggleHdr, HotkeyAction.HdrOn, HotkeyAction.HdrOff,
        HotkeyAction.ToggleBlackout, HotkeyAction.ToggleDim,
    };

    private readonly AppConfig _config;
    private readonly Action _save;
    private readonly HotkeyManager _hotkeys;
    private readonly HotkeyBox _keysBox;
    private readonly OptionPicker _actionPicker;
    private readonly OptionPicker _displayPicker;
    private readonly Label _note;
    private readonly VerticalCardList _list;
    private readonly ToolTip _tips = new();

    /// <summary>Display picker label → device path (null for every display).</summary>
    private readonly Dictionary<string, string?> _displayChoices = new();

    /// <summary>Connected displays' names by device path, for describing saved hotkeys.</summary>
    private readonly Dictionary<string, string> _connectedNames = new();

    private int S(int v) => (int)Math.Round(v * DeviceDpi / 96.0);

    public HotkeysForm(AppConfig config, Action save, HotkeyManager hotkeys)
    {
        _config = config;
        _save = save;
        _hotkeys = hotkeys;

        Text = "Hotkeys";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(S(660), S(560));
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Base;

        int left = S(22);
        int y = S(22);

        Controls.Add(new Label
        {
            Text = "New hotkey",
            Font = Theme.Section,
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(left, y),
        });
        y += S(32);
        Controls.Add(new Label
        {
            Text = "Switch HDR or black out a display from anywhere — even inside a fullscreen game. "
                + $"Up to {MaxKeys} keys: one or two of Ctrl, Alt and Shift, plus any other key.",
            Font = Theme.Small,
            ForeColor = Theme.TextDim,
            BackColor = Theme.Bg,
            AutoSize = true,
            MaximumSize = new Size(ClientSize.Width - left * 2, 0),
            Location = new Point(left, y),
        });
        y += S(46);

        Label FieldLabel(string text, int x) => new()
        {
            Text = text,
            Font = Theme.Small,
            ForeColor = Theme.TextDim,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(x, y),
        };

        int keysX = left, actionX = keysX + S(160), displayX = actionX + S(170);
        Controls.Add(FieldLabel("Keys", keysX));
        Controls.Add(FieldLabel("Does", actionX));
        Controls.Add(FieldLabel("On", displayX));
        y += S(22);

        _keysBox = new HotkeyBox
        {
            MaxKeys = MaxKeys,
            Size = new Size(S(150), S(30)),
            Location = new Point(keysX, y),
        };
        _tips.SetToolTip(_keysBox, $"Click, then press up to {MaxKeys} keys together, e.g. Ctrl+Alt+H.\nEsc cancels, Backspace clears.");
        // Every live hotkey stands down while the field is capturing, so pressing a combo
        // that's already in use is captured here instead of firing.
        _keysBox.CaptureStarted += (_, _) =>
        {
            _hotkeys.SuspendAll();
            SetNote("Press the keys…", Theme.TextDim);
        };
        _keysBox.CaptureEnded += (_, _) => _hotkeys.ResumeAll();
        _keysBox.Refused += (_, reason) => SetNote(reason, Theme.Accent);
        _keysBox.ValueChanged += (_, _) => SetNote("", Theme.TextDim);
        Controls.Add(_keysBox);

        _actionPicker = new OptionPicker
        {
            Size = new Size(S(160), S(30)),
            Location = new Point(actionX, y),
        };
        _actionPicker.Options.AddRange(Actions.Select(HotkeyActions.Describe));
        _actionPicker.Value = HotkeyActions.Describe(HotkeyAction.ToggleHdr);
        Controls.Add(_actionPicker);

        _displayPicker = new OptionPicker
        {
            Size = new Size(S(200), S(30)),
            Location = new Point(displayX, y),
        };
        LoadDisplays();
        Controls.Add(_displayPicker);

        var addBtn = new Button
        {
            Text = "Add",
            Font = Theme.Header,
            Size = new Size(S(84), S(30)),
        };
        ControlStyling.StyleButton(addBtn, Theme.Accent, Color.FromArgb(30, 22, 8), Theme.AccentHover);
        addBtn.Location = new Point(ClientSize.Width - left - addBtn.Width, y);
        addBtn.Click += (_, _) => AddBinding();
        Controls.Add(addBtn);
        y += S(40);

        _note = new Label
        {
            Text = "",
            Font = Theme.Small,
            ForeColor = Theme.TextDim,
            BackColor = Theme.Bg,
            AutoSize = true,
            MaximumSize = new Size(ClientSize.Width - left * 2, 0),
            Location = new Point(left, y),
        };
        Controls.Add(_note);
        y += S(34);

        Controls.Add(new Label
        {
            Text = "Your hotkeys",
            Font = Theme.Section,
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(left, y),
        });
        y += S(36);

        var closeBtn = new Button
        {
            Text = "Close",
            Size = new Size(S(96), S(34)),
            DialogResult = DialogResult.OK,
        };
        ControlStyling.StyleButton(closeBtn, Theme.Field, Theme.Text);
        closeBtn.Location = new Point(ClientSize.Width - left - closeBtn.Width, ClientSize.Height - S(18) - closeBtn.Height);
        Controls.Add(closeBtn);
        CancelButton = closeBtn;

        _list = new VerticalCardList
        {
            BackColor = Theme.Bg,
            Location = new Point(left, y),
            Size = new Size(ClientSize.Width - left * 2, closeBtn.Top - S(14) - y),
        };
        _list.ClientSizeChanged += (_, _) => ResizeRows();
        Controls.Add(_list);

        RefreshList();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.EnableDarkTitleBar(Handle);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // A capture still running would leave every global hotkey suspended.
        _keysBox.CancelCapture();
        base.OnFormClosing(e);
    }

    private void SetNote(string text, Color color)
    {
        _note.Text = text;
        _note.ForeColor = color;
    }

    private void LoadDisplays()
    {
        _displayChoices.Clear();
        _displayChoices[AllDisplays] = null;
        try
        {
            foreach (var d in HdrController.GetDisplays())
            {
                _connectedNames[d.DevicePath] = d.FriendlyName;
                // Two of the same monitor share a name; number them so both can be picked.
                string label = d.FriendlyName;
                for (int n = 2; _displayChoices.ContainsKey(label); n++)
                    label = $"{d.FriendlyName} #{n}";
                _displayChoices[label] = d.DevicePath;
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"Hotkeys: could not list displays: {ex.Message}");
        }
        _displayPicker.Options.Clear();
        _displayPicker.Options.AddRange(_displayChoices.Keys);
        _displayPicker.Value = AllDisplays;
    }

    private void AddBinding()
    {
        var keys = _keysBox.Value;
        if ((keys & Keys.KeyCode) == Keys.None)
        {
            SetNote("Click the Keys box and press the combo first.", Theme.Accent);
            return;
        }
        if (keys == _config.PeekHotkey)
        {
            SetNote($"{HotkeyManager.Describe(keys)} is already the peek hotkey (Settings) — pick another.", Theme.Accent);
            return;
        }
        if (_config.Hotkeys.Any(b => b.Keys == keys))
        {
            SetNote($"{HotkeyManager.Describe(keys)} is already one of your hotkeys — remove it first to change what it does.", Theme.Accent);
            return;
        }

        string? path = _displayChoices.GetValueOrDefault(_displayPicker.Value);
        var binding = new HotkeyBinding
        {
            Keys = keys,
            Action = Actions.First(a => HotkeyActions.Describe(a) == _actionPicker.Value),
            DisplayPath = path,
            DisplayName = path is null ? AllDisplays : _connectedNames.GetValueOrDefault(path, _displayPicker.Value),
        };

        _config.Hotkeys.Add(binding);
        _hotkeys.RegisterBindings(_config.Hotkeys);
        if (!_hotkeys.IsBindingRegistered(binding))
        {
            // Another app owns the combo; keeping it would be a hotkey that never fires.
            _config.Hotkeys.Remove(binding);
            _hotkeys.RegisterBindings(_config.Hotkeys);
            SetNote($"{HotkeyManager.Describe(keys)} is already taken by another app — pick another.", Theme.Accent);
            return;
        }

        _save();
        Logger.Log($"Hotkey added: {HotkeyManager.Describe(keys)} → {Describe(binding)}");
        _keysBox.Value = Keys.None; // before the note: clearing the field clears the note
        SetNote($"Added {HotkeyManager.Describe(keys)} — works right away.", Theme.Good);
        RefreshList();
    }

    private void RemoveBinding(HotkeyBinding binding)
    {
        _config.Hotkeys.Remove(binding);
        _hotkeys.RegisterBindings(_config.Hotkeys);
        _save();
        Logger.Log($"Hotkey removed: {HotkeyManager.Describe(binding.Keys)}");
        SetNote($"Removed {HotkeyManager.Describe(binding.Keys)}.", Theme.TextDim);
        RefreshList();
    }

    /// <summary>"Toggle HDR — LG ULTRAGEAR", flagging a display that isn't plugged in.</summary>
    private string Describe(HotkeyBinding b)
    {
        string where = b.DisplayPath is null
            ? "all displays"
            : _connectedNames.TryGetValue(b.DisplayPath, out var name)
                ? name
                : $"{b.DisplayName} (not connected)";
        return $"{HotkeyActions.Describe(b.Action)} — {where}";
    }

    private void RefreshList()
    {
        _list.SuspendLayout();
        foreach (var old in _list.Controls.OfType<Control>().ToList())
            old.Dispose();
        _list.Controls.Clear();

        if (_config.Hotkeys.Count == 0)
        {
            _list.Controls.Add(new Label
            {
                Text = "No hotkeys yet. Pick the keys, what they do and the display above, then Add.",
                Font = Theme.Small,
                ForeColor = Theme.TextDim,
                BackColor = Theme.Bg,
                AutoSize = true,
                Margin = new Padding(0, S(4), 0, 0),
            });
        }

        foreach (var binding in _config.Hotkeys)
        {
            var row = new CardPanel
            {
                Height = S(48),
                Margin = new Padding(0, 0, 0, S(8)),
            };

            var combo = new Label
            {
                Text = HotkeyManager.Describe(binding.Keys),
                Font = Theme.Header,
                ForeColor = Theme.Accent,
                BackColor = Theme.Card,
                AutoSize = false,
                Size = new Size(S(150), S(22)),
                Location = new Point(S(14), S(13)),
            };
            bool live = _hotkeys.IsBindingRegistered(binding);
            var what = new Label
            {
                Text = live ? Describe(binding) : $"{Describe(binding)}  ·  taken by another app",
                ForeColor = live ? Theme.Text : Theme.TextDim,
                BackColor = Theme.Card,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(combo.Right + S(8), S(14)),
                Height = S(22),
            };
            var remove = new Button
            {
                Text = "Remove",
                Font = Theme.Small,
                Size = new Size(S(76), S(28)),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
            };
            ControlStyling.StyleButton(remove, Theme.Field, Theme.Danger);
            var target = binding;
            // Deferred: the list rebuild disposes the button being clicked.
            remove.Click += (_, _) => BeginInvoke(() => RemoveBinding(target));

            row.Controls.Add(combo);
            row.Controls.Add(what);
            row.Controls.Add(remove);
            row.Resize += (_, _) =>
            {
                remove.Location = new Point(row.ClientSize.Width - remove.Width - S(10), (row.Height - remove.Height) / 2);
                what.Width = Math.Max(S(40), remove.Left - what.Left - S(8));
            };
            _list.Controls.Add(row);
        }

        ResizeRows();
        _list.ResumeLayout();
    }

    private void ResizeRows()
    {
        foreach (var row in _list.Controls.OfType<CardPanel>())
            row.Width = _list.ClientSize.Width - row.Margin.Horizontal;
    }
}
