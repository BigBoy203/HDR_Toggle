using System.Diagnostics;
using HdrToggle.Monitoring;
using HdrToggle.Rules;
using HdrToggle.UI;

namespace HdrToggle;

/// <summary>Owns the tray icon, config, process watcher and rule engine for the app's lifetime.</summary>
public sealed class TrayApplicationContext : ApplicationContext
{
    public const string ShowEventName = "HdrToggle_ShowEvent";

    private readonly NotifyIcon _tray;
    private readonly AppConfig _config;
    private readonly ProcessWatcher _watcher;
    private readonly RuleEngine _engine;
    private readonly MainForm _form;
    private readonly TrayFlyout _flyout;

    /// <summary>Open "Ready to black out the screens?" prompts, by game process name.</summary>
    private readonly Dictionary<string, BlackoutPrompt> _blackoutPrompts = new(StringComparer.OrdinalIgnoreCase);
    private readonly HotkeyManager _hotkeys;
    private readonly HotkeyActions _hotkeyActions = new();
    private readonly EventWaitHandle _showEvent;
    private readonly RegisteredWaitHandle _showWait;

    private readonly ToolStripLabel _statusItem;
    private readonly ToolStripMenuItem _overlayItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _updateItem;

    /// <summary>Background update check: first shortly after start, then daily.</summary>
    private readonly System.Windows.Forms.Timer _updateTimer;
    private const int FirstUpdateCheckMs = 20_000;     // let login and the first polls settle
    private const int UpdateCheckIntervalMs = 86_400_000; // 24 h
    private readonly CancellationTokenSource _exiting = new();

    /// <summary>The newer release the last background check found, if any.</summary>
    private UpdateInfo? _pendingUpdate;
    private bool _updateBalloonShowing;

    private readonly Icon _baseIcon;
    private readonly Dictionary<AppState, Icon> _stateIcons = new();

    /// <summary>Set while pushing engine state into the menu, so echoes don't loop back.</summary>
    private bool _syncing;

    public TrayApplicationContext(bool startHidden, bool justUpdated = false)
    {
        Logger.Log($"HDR Toggle {Application.ProductVersion.Split('+')[0]} starting.");
        _config = ConfigStore.Load();
        _engine = new RuleEngine(_config, Save);
        _engine.RecoverOnStartup(IsProcessRunning);
        _engine.SyncDriverLimits();

        _watcher = new ProcessWatcher(() => _config.Profiles, () => _config.Paused);
        _watcher.GameStarted += _engine.OnGameStarted;
        _watcher.GameStopped += _engine.OnGameStopped;
        // A game that sets its own display mode can undo the frame cap; this puts it back.
        _watcher.Polled += _engine.HoldFrameCap;

        // Registered on the UI thread, so WM_HOTKEY lands here without marshalling.
        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += _engine.ToggleOverlays;
        _hotkeys.Register(_config.PeekHotkey);
        _hotkeys.BindingPressed += _hotkeyActions.Run;
        _hotkeys.RegisterBindings(_config.Hotkeys);

        _form = new MainForm(_config, Save, _engine, _hotkeys);
        _ = _form.Handle; // force handle creation so BeginInvoke works before first Show

        _form.RefreshRequested += RefreshAll;
        _hotkeyActions.Reported += _form.ShowStatus;
        _form.RestartForUpdateRequested += RestartForUpdate;
        _flyout = new TrayFlyout(_config, _engine, _form, ShowMainForm, RefreshAll);
        _ = _flyout.Handle;

        _engine.BlackoutConfirmRequested += AskBlackout;
        _engine.BlackoutConfirmCancelled += profile =>
        {
            if (_blackoutPrompts.Remove(profile.ProcessName, out var prompt))
                prompt.Cancel();
        };

        _baseIcon = LoadAppIcon();

        // ===== tray menu =====
        _statusItem = new ToolStripLabel
        {
            ForeColor = Theme.TextDim,
            Font = Theme.Small,
        };

        var openItem = new ToolStripMenuItem("Open HDR Toggle", null, (_, _) => ShowMainForm())
        {
            ForeColor = Theme.Text,
        };
        openItem.Font = new Font(Theme.Base, FontStyle.Bold); // the double-click default

        _overlayItem = new ToolStripMenuItem("Overlays")
        {
            CheckOnClick = true,
            Checked = _engine.OverlaysEnabled,
            ForeColor = Theme.Text,
        };
        _overlayItem.CheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _engine.OverlaysEnabled = _overlayItem.Checked;
        };

        _pauseItem = new ToolStripMenuItem("Pause automation")
        {
            CheckOnClick = true,
            Checked = _config.Paused,
            ForeColor = Theme.Text,
        };
        _pauseItem.CheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _engine.Paused = _pauseItem.Checked;
        };

        var refreshItem = new ToolStripMenuItem("Refresh", null, (_, _) => RefreshAll())
        {
            ForeColor = Theme.Text,
            ToolTipText = "Rebuild the overlays and re-apply the running game's rules",
        };

        _updateItem = new ToolStripMenuItem("Check for updates…", null, (_, _) => OpenUpdateSettings())
        {
            ForeColor = Theme.Text,
        };

        var exitItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitApp()) { ForeColor = Theme.Text };

        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
            BackColor = Theme.Field,
            ForeColor = Theme.Text,
            Font = Theme.Base,
        };
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(openItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_overlayItem);
        menu.Items.Add(_pauseItem);
        menu.Items.Add(refreshItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_updateItem);
        menu.Items.Add(exitItem);

        _tray = new NotifyIcon
        {
            Icon = IconFor(_engine.State),
            Text = "HDR Toggle",
            Visible = true,
            ContextMenuStrip = menu,
        };
        // Left click: the mini window. Double-click still opens the full window.
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleFlyout();
        };
        _tray.DoubleClick += (_, _) =>
        {
            _flyout.Hide();
            ShowMainForm();
        };

        _engine.StateChanged += ApplyState;
        _hotkeys.Changed += ApplyState; // relabel the menu when the combo is rebound
        ApplyState();

        Autostart.Sync(_config.StartWithWindows, _config.StartHidden);

        // Second instances signal this event to bring the existing window up.
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => _form.BeginInvoke(ShowMainForm), null, Timeout.Infinite, executeOnlyOnce: false);

        if (!startHidden)
            ShowMainForm();

        if (justUpdated)
        {
            string version = Updater.CurrentVersion.ToString(3);
            Logger.Log($"Now running {version} after an update.");
            _tray.ShowBalloonTip(4000, "HDR Toggle updated", $"You're now on version {version}.", ToolTipIcon.Info);
        }

        // Clicking the "update available" notification opens Settings on the update.
        _tray.BalloonTipClicked += (_, _) =>
        {
            if (_updateBalloonShowing) OpenUpdateSettings();
            _updateBalloonShowing = false;
        };
        _tray.BalloonTipClosed += (_, _) => _updateBalloonShowing = false;

        _updateTimer = new System.Windows.Forms.Timer { Interval = FirstUpdateCheckMs };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = UpdateCheckIntervalMs;
            await CheckForUpdatesInBackground();
        };
        _updateTimer.Start();
    }

    private void OpenUpdateSettings()
    {
        _flyout.Hide();
        ShowMainForm();
        _form.ShowSettings(checkForUpdates: true);
    }

    /// <summary>
    /// The automatic check. The network call runs on the thread pool so the tray and window
    /// never wait on GitHub; only the result comes back to the UI thread. Failures are just
    /// logged — a missed check is retried tomorrow, and the button in Settings still works.
    /// </summary>
    private async Task CheckForUpdatesInBackground()
    {
        if (!_config.CheckForUpdatesAutomatically)
            return;

        UpdateInfo? update;
        try
        {
            var token = _exiting.Token;
            update = await Task.Run(() => Updater.CheckAsync(token), token);
        }
        catch (Exception ex)
        {
            if (!_exiting.IsCancellationRequested)
                Logger.Log($"Background update check failed: {ex.Message}");
            return;
        }
        if (_exiting.IsCancellationRequested || update is null)
            return;

        string version = update.Version.ToString(3);
        _updateItem.Text = $"Update to {version}…";
        _updateItem.Font = new Font(Theme.Base, FontStyle.Bold);

        // Once per version: the daily re-check shouldn't nag about the same release.
        if (_pendingUpdate?.Version == update.Version)
            return;
        _pendingUpdate = update;
        Logger.Log($"Update {version} is available.");
        _updateBalloonShowing = true;
        _tray.ShowBalloonTip(8000, "HDR Toggle update available",
            $"Version {version} is out (you have {Updater.CurrentVersion.ToString(3)}). Click to update.",
            ToolTipIcon.Info);
    }

    /// <summary>
    /// The new exe is in place: start it and get out of its way. It waits on the
    /// single-instance mutex until this process has exited.
    /// </summary>
    private void RestartForUpdate()
    {
        try
        {
            Updater.Relaunch();
        }
        catch (Exception ex)
        {
            Logger.Log($"Could not start the updated exe: {ex}");
            MessageBox.Show(_form, "The update is installed, but the new version couldn't be started:\n"
                + $"{ex.Message}\n\nClose HDR Toggle and start it again to finish.", "HDR Toggle",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        ExitApp();
    }

    /// <summary>Pushes the engine's current state into the tray icon, tooltip and menu.</summary>
    private void ApplyState()
    {
        var state = _engine.State;
        string status = _engine.StatusText;

        _tray.Icon = IconFor(state);
        _tray.Text = Truncate($"HDR Toggle — {status}", 63);

        _syncing = true;
        _statusItem.Text = status;
        _overlayItem.Checked = _engine.OverlaysEnabled;
        _overlayItem.ShowShortcutKeys = _hotkeys.IsRegistered;
        _overlayItem.ShortcutKeyDisplayString = HotkeyManager.Describe(_hotkeys.Current);
        _pauseItem.Checked = _engine.Paused;
        _syncing = false;
    }

    /// <summary>NotifyIcon tooltips are capped at 63 characters.</summary>
    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : string.Concat(text.AsSpan(0, max - 1), "…");

    private Icon IconFor(AppState state)
    {
        if (!_stateIcons.TryGetValue(state, out var icon))
        {
            icon = TrayIcons.ForState(_baseIcon, state);
            _stateIcons[state] = icon;
        }
        return icon;
    }

    private static bool IsProcessRunning(string name)
    {
        var procs = Process.GetProcessesByName(name);
        foreach (var p in procs) p.Dispose();
        return procs.Length > 0;
    }

    private static Icon LoadAppIcon()
    {
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
        catch { return SystemIcons.Application; }
    }

    private void Save() => ConfigStore.Save(_config);

    /// <summary>
    /// Opens or closes the tray flyout. The click on the tray icon is what takes focus away
    /// from an open flyout, so a flyout that hid itself a moment ago stays shut.
    /// </summary>
    private void ToggleFlyout()
    {
        if (_flyout.Visible)
        {
            _flyout.Hide();
            return;
        }
        if ((DateTime.UtcNow - _flyout.LastHidden).TotalMilliseconds < 300)
            return;
        _flyout.ShowNearTray();
    }

    /// <summary>
    /// The Refresh button (window, tray menu, mini window): the fix for overlays that have
    /// stopped working, short of restarting the app. Picks up any game that started or
    /// stopped right away rather than on the next poll, rebuilds the overlays from the
    /// current rules at each monitor's current position, re-applies the FPS cap,
    /// re-registers the peek hotkey and re-reads the displays on the open page.
    /// </summary>
    private void RefreshAll()
    {
        Logger.Log("Refresh requested.");
        try
        {
            _watcher.Poll();
            _engine.Refresh();
            _hotkeys.Register(_config.PeekHotkey);
            _hotkeys.RegisterBindings(_config.Hotkeys);
            _hotkeyActions.Refresh();
            _form.ReloadDisplays();
        }
        catch (Exception ex)
        {
            Logger.Log($"Refresh failed: {ex}");
        }
        ApplyState();
    }

    /// <summary>Asks "Ready to black out the screens?" for a game that just started.</summary>
    private void AskBlackout(GameProfile profile)
    {
        string name = profile.ProcessName;
        if (_blackoutPrompts.Remove(name, out var old))
            old.Cancel();

        var prompt = new BlackoutPrompt(profile);
        prompt.Answered += yes => _engine.AnswerBlackout(profile, yes);
        prompt.FormClosed += (_, _) =>
        {
            if (_blackoutPrompts.TryGetValue(name, out var current) && current == prompt)
                _blackoutPrompts.Remove(name);
        };
        _blackoutPrompts[name] = prompt;
        prompt.Show();
    }

    private void ShowMainForm()
    {
        _form.Show();
        if (_form.WindowState == FormWindowState.Minimized)
            _form.WindowState = FormWindowState.Normal;
        _form.Activate();
    }

    private void ExitApp()
    {
        _showWait.Unregister(null);
        foreach (var prompt in _blackoutPrompts.Values.ToList())
            prompt.Cancel();
        _blackoutPrompts.Clear();
        _flyout.Dispose();
        _hotkeys.Dispose();
        _hotkeyActions.CloseAll();
        _watcher.Dispose();
        _exiting.Cancel();
        _updateTimer.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        foreach (var icon in _stateIcons.Values)
            icon.Dispose();
        _stateIcons.Clear();
        _form.HideOnClose = false;
        _form.Close();
        ExitThread();
    }
}
