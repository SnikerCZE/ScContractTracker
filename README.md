# SC Contract Tracker

**English** · [Čeština](README.cs.md)

[![Support on Ko-fi](https://img.shields.io/badge/Support%20development%20on%20Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white)](https://ko-fi.com/snikercze)

**The app is free and always will be.** If it helps you, you can voluntarily support its development – it does not unlock anything.

A Windows desktop app for **Star Citizen** that tracks your accepted contracts,
measures how long they take and calculates your **earnings in aUEC per hour**.

> Unofficial, independent fan-made tool. It is not affiliated with, endorsed by or supported by
> Roberts Space Industries (RSI) or Cloud Imperium Games (CIG).
> The app does not modify the game, does not read its memory and sends nothing to the game.

## Features

- **Automatic contract tracking** – accepted, completed, failed, abandoned and ended on logout, with exact times.
- **Active contracts overview** – compact cards with contract type, contractor, reward, time accepted
  and the **current objective** (what to do and where). Once an objective is done, the next one shows up right away.
  Expand a card to see all details. A finished contract stays in the overview, marked with its result,
  until you press **Clear** or close the app (it is in History right away).
- **Reward, contractor, description and objectives** are read from the mobiGlas when you open *Contracts › Accepted*.
- **Acceptance fee** and **net earnings** (reward − fee).
- **3 nearest locations** for each contract and what to do there.
- **History** – colour-coded by outcome, grouped by type / contractor / title, expandable to the full card,
  editing, deleting, time period filter.
- **Statistics** – number of contracts, success rate, earnings, average and median reward, durations, **aUEC/h**
  and best contracts, overall and per group.
- **Blueprints and items** – everything you have earned from contracts, with search.
- **Manual entry and editing** of a contract, including all details.
- **AUTO / MANUAL completion mode** – a contract ends on its own based on the game, or only when you press a button in the app.
- **Import of older history** from previous game sessions.
- **Customisable tables** – show/hide columns, width and order (right-click the header).
- **Game telemetry (optional)** – live objective, progress and time limit of the contract you track in game,
  the actual payout taken from your balance and your exact location. Off by default.
- **Automatic updates** – new versions download by themselves.

## Installation

1. Download **`ScContractTracker-win-Setup.exe`** from [Releases](../../releases) and run it.
   No administrator rights are needed.
   A shortcut is created in the Start menu; on first launch the app asks whether you also want a desktop shortcut.
2. On first launch, check the game path in *Settings › Preferences*
   (default `C:\Program Files\Roberts Space Industries\StarCitizen\LIVE`) and the game language.
3. Play. You can keep the app open next to the game or on a second monitor.

**Requirements:** Windows 10 (version 2004 or newer) or Windows 11.

## Tips

- **Contract reward and description:** after accepting a contract, open *Contracts › Accepted* in the mobiGlas and click the contract.
  The app reads the details on its own. You can also trigger it manually via *Help › Read mobiGlas now*.
- **Game display mode:** Windowed, Borderless and Fullscreen all work. If the status bar reports a black image,
  press **PrtScn** in the game on the Accepted tab – the app will read the screenshot.
- **Text recognition:** the app uses Windows text recognition (OCR). If it is missing for your game language, the app
  installs it by itself (Windows asks for confirmation once). You can run it later from *Settings › Install OCR for game language*.
- **Location for nearest places:** type `/showlocation` in the in-game chat – the app picks up the coordinates from the clipboard.
- **Older contracts:** *File › Import history from logbackups…* loads contracts, blueprints and items from previous sessions.
- **Game crash:** accepted contracts stay active (just like in the game). Logging out or quitting the game via the menu ends them.
- **If the app reads wrong values:** use *Help › Save OCR diagnostics* and send the saved files in [Issues](../../issues).

## Game telemetry (optional)

Star Citizen has an official local telemetry service. If you turn it on, the app gets more precise data
without reading the mobiGlas. It is **off by default** – when it is off, the app makes no connection at all.

1. Telemetry is disabled in the game by default. Add this line to `user.cfg` in the game folder yourself
   (the app never changes game files) and restart the game:

   ```
   server.game.telemetry.enabled = 1
   ```
2. In the game, copy the passphrase from *Options › Comms, FOIP, VR & Head Tracking*.
3. In the app open *Settings › Preferences › Game telemetry*, tick the switch, paste the passphrase and press
   **Test connection**. The address and port (`127.0.0.1:2942`) normally stay as they are.

A small indicator in the status bar shows the state: *Disconnected / Connecting / Connected / Wrong passphrase*.
If the game rejects the passphrase (for example after you generate a new one in game), paste the new one in the settings.

What you get:

- **Tracked contract** – title, contractor, current objective, progress (N/M) and time limit of the contract
  you track in game. Telemetry only reports the tracked contract; the others keep working as before.
- **Actual payout** – the increase of your aUEC balance within a minute of completing a contract, shown in its own
  column in History and Statistics (hide it by right-clicking the table header). The reward read from the mobiGlas
  is kept as is. If several contracts finish within the same minute, the payout is marked as uncertain instead.
- **Location** – your current place for the *3 nearest locations*, without typing `/showlocation`.
- **Quantum travel** – destination, time and distance left on the card of the tracked contract.

The description, offered reward and acceptance fee are still read from the mobiGlas.

## Languages

In *Settings* you set the **app language** and the **game language** (the language you play in) separately.
English, Czech and German are built in.

## Data and privacy

Everything stays on your computer in `%AppData%\ScContractTracker` (history, settings).
The app sends nothing; it only connects to GitHub to check for new versions (can be turned off in settings).

With game telemetry turned on, the app additionally connects to the game's telemetry service **on your own computer**
and reads: the tracked contract (title, contractor, current objective, progress, time limit), your aUEC balance,
your location, the quantum travel target and the game state (menu / loading / in game). It only reads this data –
it never triggers any action in the game and sends none of it off your computer. Your player name is neither stored
nor shown. The passphrase is saved encrypted for your Windows account.

## Support

The app is free and always will be. If it helps you, you can voluntarily support its development on [Ko-fi](https://ko-fi.com/snikercze) – it does not unlock anything.

## Bugs and ideas

Report them in [Issues](../../issues).

## License

MIT © 2026 Jiří Libich.
Star Citizen® is a trademark of Cloud Imperium Rights LLC. This project is unofficial and independent; it is not
affiliated with, endorsed by or supported by Roberts Space Industries or Cloud Imperium Games.

The telemetry interface definitions in `src/ScContractTracker.Telemetry/Protos` come from
[cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin) and are covered by the
Star Citizen Developer Terms, not by the MIT license of this project.
