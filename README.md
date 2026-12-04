# Alexander Senate: development state

Rome-only Senate extension for Project Alexander. The Senate button replaces the body of the government view; **Back to Government** returns to vanilla. A Rome-only international organization provides the HRE-style institutional shell, while the internal faction-seat system decides all Senate outcomes. Foreign countries cannot join or receive seats.

Implemented: three Senate factions with approval, seats, family leaders, independent senators, social coalitions, office influence, elections, crises and civil-war ultimatums; a 100–160 member chamber; four faction-weighted motions; and patronage actions that alter both approval and the actual seat distribution. The view uses Imperator's Senate debate art, faction icons, approval icon, Senate frame and Senate-seat icon. Rome also uses one-year consular elections: the primary consul is EU5's ruler and the second consul is represented by a co-consul character variable. When the ruler belongs to a faction family, the co-consul is selected from its strongest rival faction.

Important: scripted GUI and on-action changes require the game to load the updated definitions. Do not rely on GUI hot reload to load new script databases. The running game has not yet been used to verify this build. Load a disposable test campaign, inspect errors, advance at least one month and one year, and verify values, leader selection, save/reload and cooldowns before considering the feature playable. Do not test on the sole copy of an important save.

The mod completely overrides in_game/gui/government_lateralview.gui, based on local checksum 3fe799f897b20dd02e3ae4caefa85169. Other mods changing the same file can conflict; update the copy when the game changes. Disable the extension to remove it from a playset. Scripted country and character variables may persist in saves made with the extension; rollback behavior has not been verified.

## Current Senate rules

- Rome begins with 100 senators. **Expand Senate** costs 100 gold, adds 5 seats to the highest-approval faction, is available once every five years, and caps at 160 senators.
- Voting thresholds scale with Senate size: 51% is a clean pass; 30% is a compromise pass with a prestige cost.
- Every faction has a leader family, a count of adult members, and individually assigned independent senators. Independents reduce their faction's vote contribution.
- Senate elections run every five years. Consular elections run annually through Rome's dedicated election selection. Faction crises build only while a large bloc is deeply dissatisfied; an ultimatum can end in a faction-led civil war.
- Agendas have distinct coalitions: Optimates back holdings, Boni back stability/public works, and Populares back civic law.

Still required: game-campaign verification of persistence and outcomes; actual EU5 holdings, buildings and laws instead of generic rewards; office expectations and character influence; AI behavior; action gating/override penalties; and final UI scaling against multiple resolutions.

## Checking the mod without the game

`tools/Check-Mod.ps1` finds most load-time mistakes in a few seconds, without launching EU5. It needs only Windows PowerShell and the game installed through Steam.

```powershell
.\tools\Check-Mod.ps1 -ChangedOnly
```

`-ChangedOnly` reports only files changed since the last commit, plus new files; leave it out to check the whole mod. `-NoWarnings` hides warnings. If EU5 is not in the default Steam folder, pass `-GamePath` or set `EU5_GAME_PATH`. The script exits with 1 when it finds an error, so it can run before a commit.

It reports:

- **Errors:** braces that do not balance, strings that never close, localization files without a UTF-8 BOM or `l_english:` header, malformed or duplicate localization lines, and references to modifiers, scripted effects or triggers (`pa_` names), scripted GUIs, events or images that neither the mod nor the game defines.
- **Warnings:** missing English localization for titles, descriptions, tooltips, GUI text and static modifier names (`STATIC_MODIFIER_NAME_<name>`); variables the mod reads but never sets; and top-level names defined twice in one folder.

The checker respects `replace_paths` in `.metadata/metadata.json` and any game file the mod overrides, so a definition removed from a mod copy of a vanilla file is reported as missing. It caches the game's definitions in `tools/.cache` (not committed) and rebuilds the cache when the game updates. It cannot confirm that script runs correctly: values, scopes, GUI layout and save migration still need the game and its `error.log`.

Run its tests after changing the checker:

```powershell
.\tools\tests\Test-ModChecker.ps1
```
