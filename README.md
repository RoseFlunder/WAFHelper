# WAF Co-Trainer

[![Build](https://github.com/RoseFlunder/WAFHelper/actions/workflows/build.yml/badge.svg)](https://github.com/RoseFlunder/WAFHelper/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/RoseFlunder/WAFHelper)](https://github.com/RoseFlunder/WAFHelper/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/RoseFlunder/WAFHelper/total)](https://github.com/RoseFlunder/WAFHelper/releases)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Windows](https://img.shields.io/badge/platform-Windows-0078D6)
[![License: MIT](https://img.shields.io/github/license/RoseFlunder/WAFHelper)](LICENSE)

A side-by-side assistant coach for **We Are Football 2024** (Windows, .NET 10, Avalonia 12).
It reads your current save game and proposes the starting eleven, the bench, a playing style and training goals —
following the rules from *"WAF2024 – Der ultimative Guide"*. UI in German and English.

## Features

- **Opponent-aware lineup:** among nearly equal formations the one that covers the weakest duel against the next opponent's XI or attacks his weakest side comes first, with the reason as a note.
- **Live mode:** reads form, fitness and your current lineup straight from the running game (read-only, every 3 s) and compares your starting eleven with the recommendation.
- Reads the newest save game automatically (`%USERPROFILE%\Saved Games\We Are Football\saves_waf2024`) and reloads when the game autosaves.
- Prepared for later releases (e.g. We Are Football 2027): release-specific values are bundled in `GameEdition` (`src/WafHelper.Core/Games`); adding a release means adding one entry there and, where a data format changed, a branch in the affected reader.
- Squad overview: level (Stufe), estimated strength, form, fitness (Kondition × Frische), player type; untick players who are injured/suspended.
- Lineup proposal for 8 formations (optimal assignment), respecting the guide's rule *"at least one Leader, Artist, Analyst and Team player on the pitch"*.
- Bench of 9: backup keeper, cover per line, alternatives per position.
- Contracts: salary and contract end per player, compared with the salary market of the own league (all first-team contracts in the save), with a guide value for offers.
- Task suggestions (captain, defensive leader, penalties, free kicks and corners left/right, throw-ins, emergency keeper) from skills, foot and character.
- Tactics: style profile of the eleven, pressing / effort / wing-play advice, player-type balance.
- Training: team focus and per-player goals (weaknesses first, learning speed and age from the guide).
- Week plan until the next match: the game's day types (Regeneration, Free, Strain, Tapering, Match), intensity by freshness, units named as in the game (weakly trained tactics first, then the eleven's weaknesses), training groups and the player to boost.
- Game wording (positions, skills, traits, types) is read from the game's own translation files, so terms match the game exactly.

## Projects

| Path | Content |
|---|---|
| `src/WafHelper.Core` | Save-game decoder (`Save/`), live memory reader (`Live/`), coach logic (`Coach/`), localisation (`Localization/`) |
| `src/WafHelper.App` | Avalonia desktop app (MVVM, CommunityToolkit) |
| `tests/WafHelper.Core.Tests` | xUnit tests against an anonymised real save game |
| `research/` | Reverse-engineering notes ([SAVEFORMAT.md](research/SAVEFORMAT.md)) and the Python prototype |
| `tools/gen_resx.py` | Single source for all UI/advice texts → generates `Strings.resx` (de) and `Strings.en.resx` |

## Build & run

```powershell
dotnet run --project src/WafHelper.App -c Release
```

```powershell
dotnet test tests/WafHelper.Core.Tests -c Release --filter "Category!=Live"
```

The fast run above takes ~3 s (Debug ~9 s). The fixture save is
decoded once per run and shared (`Fixtures.OldenburgSave`). Plain `dotnet test` also runs the `Live` tests, which
read the running game (~10 s) and skip when it is not running.

The test fixture `tests/Fixtures/*.bin` is a WAF2024 save and is not in the repository (it contains the game's
database). Put your own save there to run those tests; they skip silently when the fixture is missing.

### Release (single file)

GitHub Actions (`.github/workflows/build.yml`) builds and tests every push. A version tag publishes the single-file exe
as a GitHub release:

```powershell
git tag v0.2.0; git push origin v0.2.0
```

Local build:

```powershell
.\tools\publish.ps1
```

Builds `publish\WafHelper.App.exe` (≈ 48 MB, self-contained, no .NET installation needed). Copy it anywhere and
start it next to the running game; it finds the save folder and the game on its own.

## Localisation

- UI and advice texts: edit `tools/gen_resx.py`, then run `python tools/gen_resx.py`.
- Game terms: taken from `<game>\Editor\Translation\GameText_*.txt` at runtime (fallbacks built in).

## Notes

- Strength on a position: in live mode the game's own per-position table; otherwise the model
  `Stärke ≈ 0.93 × Stufe + 0.07 + 0.134 × Σ(position weight × skill) − steps × 0.1 × Stufe` (steps from the main
  position, weak foot, secondary position = 1; mean error 0.036 against the game's table).
- Player type is an estimate from the six character traits (16/19 matched the game's symbols).
- The save game and the game process are only ever read, never modified.
- Live tests (`Category=Live`) run only while the game is running.

## License

[MIT](LICENSE). A fan-made tool, not affiliated with the makers of *We Are Football 2024*; it ships no game data.
