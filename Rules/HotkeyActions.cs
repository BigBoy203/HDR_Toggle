using HdrToggle.Display;

namespace HdrToggle.Rules;

/// <summary>
/// Carries out the user's own hotkeys: switch HDR on a display, or black out / dim it.
/// These are manual and stand apart from the game rules — the overlays live on their own
/// <see cref="OverlayManager"/>, so the peek switch and a game exiting leave them alone,
/// and pressing the same hotkey again is what takes them off.
/// </summary>
public sealed class HotkeyActions
{
    private readonly OverlayManager _overlays = new();

    /// <summary>A line for the status bar saying what the hotkey just did.</summary>
    public event Action<string>? Reported;

    public static string Describe(HotkeyAction action) => action switch
    {
        HotkeyAction.ToggleHdr => "Toggle HDR",
        HotkeyAction.HdrOn => "Turn HDR on",
        HotkeyAction.HdrOff => "Turn HDR off",
        HotkeyAction.ToggleBlackout => "Toggle black out",
        HotkeyAction.ToggleDim => "Toggle dim",
        _ => action.ToString(),
    };

    public void Run(HotkeyBinding binding)
    {
        List<DisplayInfo> displays;
        try
        {
            displays = HdrController.GetDisplays();
        }
        catch (Exception ex)
        {
            Report($"Hotkey: could not read the displays — {ex.Message}");
            return;
        }

        var targets = binding.DisplayPath is null
            ? displays
            : displays.Where(d => d.DevicePath == binding.DisplayPath).ToList();
        if (targets.Count == 0)
        {
            Report($"Hotkey: {binding.DisplayName} isn't connected");
            return;
        }

        string where = binding.DisplayPath is null ? "every display" : targets[0].FriendlyName;
        switch (binding.Action)
        {
            case HotkeyAction.ToggleHdr:
            case HotkeyAction.HdrOn:
            case HotkeyAction.HdrOff:
                SwitchHdr(binding.Action, targets, where);
                break;
            case HotkeyAction.ToggleBlackout:
                ToggleOverlay(OverlayAction.Blackout, targets, where);
                break;
            case HotkeyAction.ToggleDim:
                ToggleOverlay(OverlayAction.Dim, targets, where);
                break;
        }
    }

    private void SwitchHdr(HotkeyAction action, List<DisplayInfo> targets, string where)
    {
        var capable = targets.Where(d => d.SupportsHdr).ToList();
        if (capable.Count == 0)
        {
            Report($"Hotkey: {where} doesn't support HDR");
            return;
        }

        // A toggle over several displays moves them together: if any has HDR on, they all
        // go off, so one press always leaves them matching.
        bool enable = action switch
        {
            HotkeyAction.HdrOn => true,
            HotkeyAction.HdrOff => false,
            _ => !capable.Any(d => d.HdrEnabled),
        };

        int failed = 0;
        foreach (var display in capable.Where(d => d.HdrEnabled != enable))
        {
            if (!HdrController.SetHdr(display, enable))
                failed++;
        }
        Report(failed == 0
            ? $"Hotkey: HDR {(enable ? "on" : "off")} for {where}"
            : $"Hotkey: HDR {(enable ? "on" : "off")} failed on {failed} display(s)");
    }

    private void ToggleOverlay(OverlayAction kind, List<DisplayInfo> targets, string where)
    {
        // Same rule as HDR: if any target already shows this overlay, the press clears them all.
        bool cover = !targets.Any(d => _overlays.WantedOn(d.DevicePath) == kind);
        foreach (var display in targets)
            _overlays.Set(display.DevicePath, cover ? kind : OverlayAction.None);

        string what = kind == OverlayAction.Blackout ? "Blacked out" : "Dimmed";
        string undo = kind == OverlayAction.Blackout ? "Black out" : "Dim";
        Report(cover ? $"Hotkey: {what} {where}" : $"Hotkey: {undo} lifted from {where}");
    }

    /// <summary>Rebuilds the hotkey overlays at each monitor's current position (the Refresh button).</summary>
    public void Refresh() => _overlays.Reset(_overlays.WantedSnapshot());

    /// <summary>Takes every hotkey overlay down, e.g. on exit.</summary>
    public void CloseAll() => _overlays.CloseAll();

    private void Report(string message)
    {
        Logger.Log(message);
        Reported?.Invoke(message);
    }
}
