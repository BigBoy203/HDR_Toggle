# HDR Toggle

A small Windows tray app that automatically switches HDR on or off per display — and caps the frame rate — when a game you've profiled launches, and restores things when it exits.

## How it works

1. **Add a game** — click **+ Add game**: a dropdown lists the apps that are open right now
   (anything with a window, minus Windows' own shell and the games already in the library),
   each with its icon. Start the game, click it in the list, done. **Choose more…** at the
   bottom opens the file picker for a game that isn't running. It joins the library on the left, with its icon, and gets a page of its own: a **Play** button, the switches for that profile, and a card per display.
   - Play starts the game's `.exe`. If that isn't the right thing to start — a launcher, a mod loader, a shortcut — the **▾** beside it sets what Play launches, and can open the game's folder. The profile still *watches* the `.exe`, so the rules fire on the game however it was started.
   - While the game is up, Play reads **RUNNING** and the library row says so.
2. **Set rules per display** — each connected monitor gets a card; choose what happens when the game launches (*Turn HDR on / Turn HDR off / No change*) and when it exits (*Restore previous* — the default, *Turn HDR on / off*, or *No change*).
3. **Cap the frame rate** — one setting per game, in the profile header: on NVIDIA it sets the driver's per-game frame rate limit, and every display is held at that refresh rate for as long as the game runs (see below).
4. **While playing** (every display, HDR or not) — optionally *Black out screen* or *Dim screen* for the duration of the game. This is a pure overlay window (click-through, never steals focus, hidden from Alt+Tab) — no display settings are touched, and it disappears the moment the game closes.
   - Before a blackout goes up, a small **"Ready to black out the screens?"** window asks
     *Yes* or *No*. *No* leaves the screens on for this run of the game; dimming still
     applies, and HDR and the FPS cap are applied either way. Changed your mind? Press
     the peek hotkey and the blackout goes up (it also answers *Yes* while the question
     is still open). The window sits on a screen
     that isn't being blacked out and doesn't take focus from the game; if nobody answers
     (a fullscreen game can hide it) it says yes on its own after 15 seconds. Turn the
     question off under **⚙ Settings → Blackout**.
5. The app watches the process list from the system tray (polling every 2 seconds). When the game appears it snapshots the current HDR state and refresh rate of every display, applies your launch rules, and when the game closes it applies the exit rules (restoring the snapshot by default).

## Capping the frame rate

Some engines tie physics, animation or input to the frame rate and come apart above the
speed they were written for — GTA IV's bikes above 60 fps are the classic case. The
**FPS cap** picker in the profile header holds *every* display at the rate you choose for
as long as the game runs, and restores what they were on the moment it exits.

- It's one setting for the whole profile, not one per monitor: the game runs on one screen
  and the point is to be under the ceiling, so it applies to all of them.
- **On NVIDIA it also sets a real frame rate limit.** The same value is written to the
  game's driver profile as *Max Frame Rate* — the setting the NVIDIA Control Panel exposes
  under Manage 3D settings → Program Settings. The driver paces the game's own frames, so
  unlike the refresh-rate ceiling it caps the game **whether or not V-Sync is on, and in
  exclusive fullscreen**. That is the part that fixes a game that ignores the display.
  - The driver reads a game's profile when the game *starts*, so this is written the moment
    you pick the cap, not when the game launches — set it, then start the game.
  - It stays on the game's driver profile until you set the cap back to "No cap" or remove
    the profile. You can see and clear it by hand in the NVIDIA Control Panel.
  - It keys off the profile's .exe name, so point the profile at the game itself
    (`GTAIV.exe`, `EFLC.exe`) rather than at a launcher.
  - On AMD or Intel this part is skipped and the cap is the refresh rate alone. The header
    says which you're getting, under the picker: *hard limit via NVIDIA driver*, or
    *NVIDIA GPU required — refresh rate only*.
- The refresh-rate half of the cap only bites on a game that presents in sync with the
  display: V-Sync on, or usually a borderless window paced by the desktop compositor. **In
  exclusive fullscreen with V-Sync off it does nothing on its own** — that is what the
  driver limit above is for.
- A display that can't do exactly the chosen rate takes the closest it supports at or
  below it, so a mixed 144/60 Hz desk still ends up under the cap everywhere.
- The cap never changes resolution or colour depth, and a rate the panel rejects is refused
  before it is applied rather than dropping you to a black screen.
- **The status bar says whether it's working.** While a game runs, the status line (and the
  tray tooltip) reads `Running: GTAIV — displays at 60 Hz` or `cap not holding, 144 Hz`.
  That distinguishes the two failures: a display that isn't capped, versus a display that
  *is* capped while the game ignores it — the second means the game isn't syncing to the
  display, and no refresh rate will hold it.
- **It holds the cap.** A game that sets its own display mode on the way into exclusive
  fullscreen would otherwise undo it, so any display that comes back above the cap is put
  back — up to five times per display per session, after which it stops rather than
  fighting the game over the display mode forever. `log.txt` records each correction.
- Unlike HDR there's no "leave it as the game set it" choice: the rate is always restored.
  If the app is killed mid-game, the leftover rate is restored on next start, same as HDR.
- Variable-refresh (G-Sync/FreeSync) displays follow the same rule: the chosen rate is the
  ceiling.

If a game ignores the desktop refresh rate entirely (it picks its own mode *and* runs with
V-Sync off), the refresh-rate ceiling can't touch it — that is exactly the case the NVIDIA
driver limit above is for. Without an NVIDIA GPU the remaining options are the game's own
frame limiter, AMD's Radeon Chill / Frame Rate Target Control, or an overlay tool like RTSS.

## Peeking at your other monitors

Blacking out the other screens is great for a movie right up to the moment you want
to glance at one. The **Overlays** switch — in the window header, in the tray menu, and
on a system-wide hotkey (**Ctrl+Alt+B** by default) — drops every overlay instantly and
puts them all back on the next press. HDR is deliberately left alone, so there's no
display mode change and no black-screen flicker mid-film.

- The switch is app-wide, not per-profile: it lifts every overlay on every display.
- The hotkey is global, so it works from inside a fullscreen game or video player.
  Rebind it from the **Peek hotkey** field in the bottom bar (click, press the combo;
  Esc cancels, Backspace clears). A modifier is required, and the field tells you if
  another app already owns the combo.
- A peek is a moment, not a setting: it isn't saved to disk, and it re-arms itself when
  the last profiled game exits, so a press you forgot to undo can't silently disable the
  blackout for the next movie.
- If you answered **No** to the blackout question, the next press puts the blackout up
  instead of peeking (there's nothing up to peek past); presses after that peek as usual.

## Hotkeys for HDR and black out

**+ Add game ▸ Hotkeys…** sets up system-wide hotkeys of your own, separate from any game:

| Action | What a press does |
| --- | --- |
| Toggle HDR | HDR on if it's off, off if it's on |
| Turn HDR on / Turn HDR off | Always that state |
| Toggle black out | Covers the display in black; the next press takes it off |
| Toggle dim | The same, with the dimming overlay |

Each hotkey acts on one display or on **All displays**. Over several displays a toggle
moves them together — if any of them has HDR on (or is blacked out), the press turns them
all off — so one press always leaves them matching.

- Up to **3 keys**: one or two of Ctrl, Alt and Shift, plus any other key
  (e.g. **Ctrl+Alt+H**, **Shift+F9**). Click the *Keys* box and press the combo; Esc
  cancels, Backspace clears. A bare key isn't allowed — it would stop working in every
  other app.
- A combo already used by the peek hotkey, by another of your hotkeys, or by another app
  is refused with a note saying which.
- They work from inside a fullscreen game, whether or not a profiled game is running, and
  while automation is paused. Each press says what it did in the status bar and `log.txt`.
- Hotkey black-outs are manual: the peek switch and a game exiting leave them alone; press
  the hotkey again to lift them. **Refresh** rebuilds them at each monitor's current spot.
- HDR switched by a hotkey while a profiled game runs is still put back by that game's
  exit rules (*Restore previous* goes back to how things were when the game started).
- Hotkeys are saved in `config.json` and listed in the same window, with **Remove** beside
  each. A hotkey for a display that's unplugged says so and does nothing until it's back.

## Refresh

If a black-out or dim overlay isn't showing — it never came up, it's on the wrong spot
after a display change, or something else got on top of it — hit **⟳ Refresh** instead of
restarting the app. It's beside **⚙ Settings** in the window, in the tray's right-click
menu, and in the top corner of the tray mini window. It:

- re-checks for running games straight away rather than on the next 2-second poll;
- tears down every overlay window and puts fresh ones up, from the profiles' rules *as
  they are now* — so an overlay rule you changed while the game was running takes effect;
- places them using each monitor's current position, read fresh from the driver;
- re-arms the overlays if a peek was left on, re-applies the FPS cap, and re-registers the
  peek hotkey and your own hotkeys (and rebuilds any hotkey black-outs).

HDR isn't touched (switching it mid-game is a display mode change and a flicker), and a
blackout you answered **No** to stays off (press the peek hotkey to put it up). The status line
says what it did, e.g. `Refreshed — 2 overlays up for GTAIV`, and `log.txt` records it.

## Settings

**⚙ Settings**, at the bottom of the library list, holds the app-wide things: *Start with
Windows* and *Start hidden in the tray*, **Check for updates**, the peek hotkey, whether to ask before blacking out screens, which build this is, whether hard frame rate limiting is
available, and a shortcut to the settings folder. Everything that belongs to one game —
its rules, its FPS cap, what Play launches — stays on that game's own page.

### Starting with Windows

- **Start with Windows** adds HDR Toggle to your Windows startup apps (a `HKCU\...\Run`
  entry, no admin needed). Turning it off removes the entry.
- **Start hidden in the tray** (on by default) decides what that login launch looks like:
  on, the app starts quietly in the tray; off, the window opens. It's greyed out while
  *Start with Windows* is off, and it only affects the login launch — starting the app
  yourself always opens the window.

### Updating

**Check for updates** (in Settings, and in the tray's right-click menu) asks GitHub for the
latest release of this repo. If it's newer than the running build, the button becomes
**Update to x.y.z**; click it, confirm, and the app:

1. downloads the release's `HdrToggle.exe` and checks it against the SHA-256 checksum
   GitHub publishes for it (and that the exe really is a newer version);
2. moves the running exe aside to `HdrToggle.exe.old` and puts the new one in its place —
   same folder, same name, so shortcuts and the startup entry keep working;
3. restarts into the new version, which deletes the `.old` file and pops a tray
   notification saying which version you're on.

**Automatic checks:** with *Check for updates automatically* on (the default), the app
checks in the background about 20 seconds after it starts and then once a day while it
keeps running. The check never holds up the window or the tray, and it never installs
anything by itself: when there's a newer version, a tray notification says so (once per
version) and the tray menu item turns into **Update to x.y.z…**. Clicking either opens
Settings at the update button. A failed check is only logged and tried again the next day.

Games, rules and settings live in `%APPDATA%\HdrToggle` and aren't touched. If the exe sits
in a folder you can't write to without admin (e.g. Program Files), Windows asks for
permission once to swap the files; the app itself still runs as you. If anything fails
along the way, the current version stays in place and the reason is shown under the
button and written to `log.txt`.

**Publishing an update:** bump `<Version>` in `HdrToggle.csproj`, publish, and create a
GitHub release whose tag is the version (`1.7`, `1.7.0` or `v1.7.0` all work) with the
published `HdrToggle.exe` attached — the one in
`bin\Release\net10.0-windows\win-x64\publish\` (about 350 KB). That's the only build
that runs on its own; the updater refuses a launcher-only exe that would need
`HdrToggle.dll` beside it. The tag and the exe's built-in version both have to be
newer than what people are running — an exe that still says the old version is refused
rather than installed in a loop.

## The tray icon

Closing the window hides the app to the tray. **Left-click** the icon for the mini window;
double-click opens the full window; right-click gives you the current status, **Open**,
**Overlays**, **Pause automation**, **Refresh**, **Check for updates…**, and **Exit**.

The mini window shows:

- **Main game** — the game selected in the library, whether it's running, and **Play**.
  **Change** switches to another game in the library (the full window follows, and the
  choice is remembered across restarts).
- **Quick add — open apps** — while none of the library's games is open, the programs
  that are open (anything with a window, minus Windows' own shell) each get a **+ Add**
  button that adds it to the library and makes it the main game. Start the game, click
  the tray icon, add it. Its rules start applying on the next 2-second poll.
- The **Overlays** switch, **Open HDR Toggle**, and **⟳ Refresh** (top right).

It closes when you click anywhere else, or press Esc.
The icon carries a status dot so you can tell what the app is doing at a glance:

| Dot | Meaning |
| --- | --- |
| Blue | Watching — idle, polling for a profiled game |
| Green | A profiled game is running and its rules are applied |
| Amber | Overlays lifted for a peek |
| Faded icon | Automation paused |

## Running it

- The version in the bottom-left corner names the build; its tooltip adds the build time and
  whether driver-level frame limiting is available, which is the quick way to confirm a
  rebuild actually replaced the running exe. The same version line is written to `log.txt`
  at every start.
- Published exe: `bin\Release\net10.0-windows\win-x64\publish\HdrToggle.exe` (framework-dependent; needs the .NET 10 Desktop Runtime).
- **Start with Windows**: switch in Settings — writes a `HKCU\...\Run` entry; with *Start hidden in the tray* on (the default) it launches with `--tray`, so the window stays closed.
- Config lives in `%APPDATA%\HdrToggle\config.json`; a small activity log is written to `%APPDATA%\HdrToggle\log.txt`. If the config ever fails to parse it is copied to `config.bad.json` before the app starts fresh, so profiles are recoverable.

### Command-line helpers

```
HdrToggle --list              list displays, their HDR state and refresh rates
HdrToggle --set <index> on    turn HDR on/off for a display (for testing)
HdrToggle --rate <index> 60   switch a display to a refresh rate (for testing)
HdrToggle --fps GTAIV.exe 60  set the NVIDIA per-game frame rate limit ("off" clears it)
HdrToggle --fps GTAIV.exe     read it back, and dump every setting on the game's profile
```

`--fps <exe>` with no value prints the whole driver profile: which profile claims the .exe
and every setting on it by id and value. That is how to check what the control panel really
writes — set *Max Frame Rate* by hand in the NVIDIA Control Panel, run it, and compare. The
app logs the same dump to `log.txt` whenever a limit it wrote doesn't read back as asked.

## Notes

- HDR is switched via the Windows CCD API (`DisplayConfigSetDeviceInfo`): the Windows 11 24H2+ `SET_HDR_STATE` call, falling back to `SET_ADVANCED_COLOR_STATE` on older builds. No admin rights required.
- The frame rate cap is a refresh-rate switch through the GDI mode API
  (`ChangeDisplaySettingsEx` with `dmDisplayFrequency`, resolution and colour depth left
  alone), applied to every connected display and re-applied from the same 2-second poll
  that watches for the game. No overlay, no injection into the game, no admin rights.
- The driver-level limit goes through NVAPI's driver settings (DRS) API: the game's own
  profile is found by .exe name and its `Max Frame Rate` setting written, exactly as the
  control panel does it. Every NVAPI struct carries its own size in a version field, so a
  driver that doesn't recognise a call rejects it rather than misreading it; anything
  missing (no NVIDIA driver, an entry point that moved) turns the feature off with a reason
  shown in the picker's tooltip. Saving driver settings can require running as
  administrator on some machines — the status line says so if the save is refused.
- Driver limits are re-checked against the config once at startup, so a driver reinstall or
  a control-panel "restore defaults" can't leave a cap silently unenforced.
- A per-display cap saved by an earlier version is folded into the profile-wide one on
  first load — the lowest rate wins — so existing profiles keep capping.
- Displays are identified by their stable monitor device path, so rules survive reboots and display re-ordering. Rules for a disconnected monitor show as "(Disconnected display)" and are skipped safely.
- If the app was killed while a game was running, on next start it restores the leftover HDR and refresh-rate snapshot (unless the game is still running).
- If two profiled games overlap, restore happens only after the last one exits, using the snapshot taken before the first launched.

## Building

```
dotnet build -c Release
dotnet publish -c Release /p:RuntimeIdentifier=win-x64 /p:SelfContained=false /p:PublishSingleFile=true
```
