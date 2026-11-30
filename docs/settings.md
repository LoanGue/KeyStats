# `settings.json`

Settings of the agent, written by the dashboard and read by the agent at start and on the `reload` pipe command. On `reload`, `excludedApps`, `backupFolder` and `liveCounter` apply at once (the active window is read again, a new backup folder gets a full mirror at the next check, a counter switched back on shows from the next burst); `analysis` applies at the next start, since running analyzers keep their thresholds. A refused file, or a capture thread that cannot take the new list, leaves the current settings in place and `reload` answers `failed`. `ok` means the new list is handed to the capture thread, which applies it to the next events; keys already queued keep the previous state. The file sits next to the database: `%LOCALAPPDATA%\KeyStats\settings.json` for an installed agent, or the folder of the `--db` database otherwise. It holds executable names, thresholds and the counter's corner and opacity only, never typed text or window titles.

The Réglages page of the dashboard edits `analysis.activeGapMs`, `analysis.sessionGapMs` and `excludedApps` through `POST /api/settings`. It refuses a value outside the bounds below before writing and never rewrites a refused file. A save rewrites the whole file from the keys described here: their values are kept, while unknown keys and comments are dropped. The new file is written next to it, then moved in place, so a reader sees the old file or the new one, never a truncated one. When the agent holds `settings.json` open at that moment (reading it on `reload`), Windows refuses the replacement: the dashboard retries it every 50 ms for up to half a second, then reports the save as failed and leaves the previous file in place. A changed threshold restarts a running agent, since `analysis` applies only at start; any other change sends `reload`. Its backup card writes `backupFolder` through `POST /api/backup/folder`: the folder comes only from the Windows folder picker, must exist and differ from the data folder, also when reached by a junction, a symbolic link or a short name (when the folder already holds a file named like the database, an empty `.keystats-probe-<guid>` file is created there and deleted at once to tell them apart; the hourly backup does the same check, so a synchronised folder may see that file pass), must not already hold another database under the database's name (a file of that name that is not a mirror written by KeyStats with the same public key, or with none when the database has none yet, answers `foreign` and is left untouched, since the backup would empty its tables; when the database itself cannot be read for that check, locked past the timeout or of a newer schema, the route answers `unchecked`, writes nothing and does not blame the folder), and the save is followed by `reload`.

## Format

UTF-8 JSON, keys in camelCase. Comments (`//`, `/* */`) and trailing commas are accepted, so the file can be edited by hand.

```json
{
  "version": 1,
  "excludedApps": ["KeePass.exe", "KeePassXC.exe", "Bitwarden.exe"],
  "analysis": {
    "sessionGapMs": 5000,
    "activeGapMs": 2000,
    "minNetChars": 30
  },
  "liveCounter": { "enabled": true, "position": "bottomRight", "opacity": 100 },
  "backupFolder": null
}
```

| Key | Type | Default | Meaning |
| --- | --- | --- | --- |
| `version` | integer | `1` | Format version. A file with a higher version is refused. |
| `excludedApps` | array of strings, `null` or absent | built-in list | Executables for which only the key count is kept: no raw data, no title, no text analysis. Matched on the file name, case-insensitive. An array replaces the built-in list, and an empty array excludes nothing; `null`, as the dashboard writes it, is the same as an absent key. |
| `analysis` | object | see below | Analysis thresholds. |
| `liveCounter.enabled` | boolean | `true` | Shows the live counter. |
| `liveCounter.position` | `"topLeft"`, `"topRight"`, `"bottomLeft"` or `"bottomRight"` | `"bottomRight"` | Corner of the work area of the screen being typed on, so the counter stays clear of the taskbar. Case-sensitive. |
| `liveCounter.opacity` | integer, 20 to 100 | `100` | Opacity of the counter, in percent. |
| `backupFolder` | absolute path, or `null` | `null` | Folder of the nightly mirror; `null` means `backup\` next to the database. A folder set by hand gets the same identity check from the agent before its first copy: another database under that name is never written, the copy is skipped and checked again every hour (`backup-refused foreign` in `agent.log`). |

`analysis` takes the properties of `AnalysisSettings` (`src/KeyStats.Core/Analysis/AnalysisSettings.cs`), whose comments give their meaning. Bounds are inclusive.

| Key | Default | Min | Max |
| --- | --- | --- | --- |
| `sessionGapMs` | 5000 | 1 | 600000 |
| `activeGapMs` | 2000 | 1 | `sessionGapMs` |
| `minNetChars` | 30 | 0 | 100000, and at most `maxSessionChars` |
| `minSpaces` | 3 | 0 | 100000, and at most `maxSessionChars` |
| `minDurationMs` | 8000 | 1 | 3600000 |
| `minTextRatio` | 0.75 | 0 | 1 |
| `minDistinctChars` | 10 | 0 | 1000 |
| `maxRepeatRatio` | 0.3 | 0 | 1 |
| `proseMaxSymbolRatio` | 0.03 | 0 | `codeMinSymbolRatio` |
| `codeMinSymbolRatio` | 0.08 | 0 | 1 |
| `peakWindowMs` | 30000 | 1 | 120000 |
| `holdCapMs` | 2000 | 1 | 10000 |
| `bigramMaxLatencyMs` | 1000 | 1 | 10000 |
| `fakeCtrlMs` | 5 | 0 | 100 |
| `maxCorrectionLength` | 40 | 1 | 128 (half the correction buffer) |
| `maxSessionChars` | 20000 | 1 | 100000 |
| `liveShowMinChars` | 12 | 0 | 1000 |
| `liveShowMinSpaces` | 2 | 0 | 1000 |
| `liveShowWindowMs` | 6000 | 1 | 30000 |
| `liveSpeedWindowMs` | 8000 | 1 | 30000 |

## Rules

- A missing file gives the defaults, at start and on `reload`.
- An absent key keeps its default; an unknown key is ignored, so later additions within version 1 stay readable by an older agent.
- The whole file is refused when it is not valid JSON, is larger than 1 MiB, has a value of the wrong type (numbers are never read from strings), or a value out of bounds: an `analysis` value outside the table above, a blank or `null` name in `excludedApps`, a relative `backupFolder` or a local one where the mirror would be the database itself (the agent only, since the dashboard must read the file to let another folder be picked; a network folder is not checked at load, so that an offline share never delays the capture, and the backup itself still refuses to write over the database), a `null` `analysis` or `liveCounter`, an unknown `liveCounter.position` or a `liveCounter.opacity` outside 20 to 100. At start, a refused file gives the defaults; on `reload`, the current settings stay in place. A refused file is never rewritten by the agent.
- Two programs write the file: the dashboard (Réglages and Sauvegarde pages) and the agent (« Compteur en direct » in the tray menu). Each writer holds `settings.json.lock` (empty, deleted on close) while it reads the file, applies its change and writes it back, so a change made by the other writer in the meantime is kept. The file is written to `settings.json.tmp` first, then moved over `settings.json`: a reader sees either the old file or the new one.
