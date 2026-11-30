# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Security

- `KeyStats.Agent`: exclusions apply to Store (UWP) apps, whose foreground
  window belongs to `ApplicationFrameHost.exe`: the executable, elevation and
  exclusion are taken from the hosted app's process, found among the frame's
  child windows (#16). Until that process is found, the frame counts as an
  unknown app (counters only), and the lookup is retried for 10 s.
- `KeyStats.Agent`: the control pipe is created with `CreateNamedPipeW` and
  `PIPE_REJECT_REMOTE_CLIENTS`, which `NamedPipeServerStream` cannot set, so
  a client connecting over the network is refused even with the current
  user's credentials (#67). The ACL and owner match `CurrentUserOnly`, and
  `ControlServer` gains a constructor taking the pipe factory.

- `KeyStats.Core`, `KeyStats.Dashboard`: the Export CSV card offers
  "Détail touche par touche", the one clear-text export of what was typed
  (#369). It needs the dashboard unlocked and a warning the user accepts;
  `POST /api/export` answers `locked` without opening the folder dialog
  otherwise. The file streams from the decrypted raw straight to the picked
  folder, with no temporary file, and is deleted if writing fails. Rule 1 of
  `CLAUDE.md`, the README and `SECURITY.md` state this single exception.

- `KeyStats.Core`: after a passphrase change or a Windows Hello re-enrolment,
  the replaced key envelope is overwritten in the database file and the WAL
  journal is emptied, and the backup mirror drops it at its next run. Copies
  made before the change, and the mirror until then, still open with the old
  passphrase, since the master key is unchanged (rotation tracked in #389).
- `KeyStats.Dashboard`: `POST /api/key/hello` deletes the Windows Hello key
  it replaces from the Windows store, once the new envelope is written. A key
  created by a failed attempt from the Réglages page (prompt cancelled,
  session locked meanwhile) is deleted instead.
- `KeyStats.Dashboard`: a renderer crash dump may hold the passphrase or
  decrypted text. WebView2 crash reports are no longer sent to Microsoft, the
  profile's Crashpad report folders deny file creation to the user, and
  anything found there is deleted at start, after a process failure and on
  close.

### Added

- `KeyStats.Agent`: the product name of each application (`FileDescription`,
  else `ProductName`, from the executable's version information) is read off
  the capture thread, once per executable and agent run, and stored in the
  new `app.name` column (schema version 5) when the agent next sees the app
  (#621). It never comes from a window title.
- `KeyStats.Core`: `/api/overview` returns `spread`, the standard deviation
  from one session to the next of the real speed (`realWpmSd`, weighted by
  duration) and of text accuracy (`accuracySd`, weighted by typed
  characters), around the means the tiles show; null under two sessions
  (#629).
- `KeyStats.Dashboard`: the Vue d'ensemble speed and accuracy tiles carry a
  reading key: which direction is better, the spread from one session to the
  next, and for speed the published mean and standard deviation from Dhakal
  et al., CHI 2018 (transcription of English sentences, cited in a tooltip).
  Accuracy has no published reference: the study counts errors left in the
  final text, not corrected ones (#629).
- `KeyStats.Core`: the time distributions of `/api/rhythm`, `/api/shortcuts`
  and `/api/typos` return `q1Ms` and `q3Ms`, the first and third quartiles,
  read from the histogram like the median (#629).
- `KeyStats.Dashboard`: reading keys on the Vitesse, Fautes and Rythme cards.
  The speed distribution gives the middle half of the sessions and the
  published mean and standard deviation; day accuracy its spread from one day
  to the next; key hold time its middle half and the published mean per
  person; the overlap rate and the regularity figures their direction
  (#629).
- `KeyStats.Dashboard`: the Vue d'ensemble progression curve carries a
  reading key for speed and accuracy: which direction is better, the spread
  from one day or week to the next (each point weighted by its writing time,
  the current partial one left out), and for speed the published mean from
  Dhakal et al., CHI 2018. Writing time has no key (#629).
- `KeyStats.Core`, `KeyStats.Dashboard`: `/api/keyboard` returns `holdQ1Ms`
  and `holdQ3Ms`, the quartiles of the hold times of the writing keys, as in
  `/api/rhythm`. The Clavier heat map, on "Durée d'appui", gives the middle
  half of those presses and the published mean per person (#629).
- `KeyStats.Agent`, `KeyStats.Dashboard`: a backup folder refused because it
  holds another `keystats.db` is reported in the `backup_failure` meta key
  with the code `foreign`, and the Réglages backup card says that the folder
  holds another database, left intact (#573).
- `tests/KeyStats.Core.Tests`: `SampleSiteFixturesTests` reads every file of
  `tools/sample-site/api` with the generated JSON contexts, refusing unknown
  and missing required fields, and checks that each file has its response
  type, so a change to a response record cannot leave its sample behind
  (#479).
  It also checks that every `/api/` route constant of Core is either a GET
  route with its sample file or a listed POST-only route, so a new GET route
  cannot ship without sample data (#611).
- `KeyStats.Agent`, `KeyStats.Dashboard`: the agent writes the last failed
  nightly backup into the `backup_failure` meta key of the database (UTC time
  and a short code, never a path or a message), and the next successful backup
  clears it. `GET /api/backup` adds `failedMs` and `failureCode`, and the
  Réglages backup card shows the date and cause of that failure (#484).
- `KeyStats.Dashboard`: Fautes page, the "Manière d'effacer" card shows the
  Ctrl+Backspace presses on an unknown buffer (`deletion.wordUnknown`, for
  example after a click, an arrow key, Enter or a window change) under the
  Ctrl+Backspace line, outside the character shares, and its note says why
  (#444). When only such presses exist, the empty card gives their count.
- `KeyStats.Core`, `KeyStats.Agent`: the agent records the time it was not
  running as `Stopped` pauses (#332). Each batch rewrites a pulse in `meta`
  (`agent_pulse`: last alive time, plus the external pause in progress); at
  start, the gap since the last pulse becomes a `Stopped` row, and a pause
  that was still running is closed at that pulse. The day timeline of
  `/api/activity/day` also counts as unobserved a pause in progress and, once
  the pulse is older than 150 s or marks a clean stop, the time since then.
  The legend names the paused case.

- Dashboard: a Relancer button next to the « Agent arrêté » header pill starts
  the agent through the new internal route `POST /api/agent/start` (served by
  `WebResourceRequested`, no port); an agent already running is not started
  a second time, and a failed start offers to try again (#152).
- `KeyStats.Agent`: the tray menu gains « Ouvrir les statistiques », which
  brings the open dashboard forward or starts it from the agent's folder on
  the same database, and « Compteur en direct », a check mark that shows or
  hides the live counter at once and stores `liveCounter.enabled` in
  `settings.json` (#52). A refused settings file is left as is; the choice
  then holds until the agent stops. A missing dashboard or a failed start
  leaves `dashboard-missing` or `dashboard-start-failed` in `agent.log`.
- `tools/sample-site`: synthetic `/api/*` JSON for every page and a
  `serve.mjs` script (Node, `127.0.0.1` only) that serves `wwwroot` with it,
  so the dashboard pages can be checked in a browser without the WebView2
  host (#171). `CONTRIBUTING.md` describes it.
- `KeyStats.Core`: `LocalDayClock.IsZoneChange` holds the rule that tells a
  time-zone change (new id, or same id with revised daylight saving rules)
  from a plain clock correction, with unit tests (#49).
- `tests/KeyStats.Agent.Tests`: test project for the agent's pure rules. It
  covers the mapping from a control-pipe command to its tray action and the
  decoding of the `SendMessageTimeout` result into a reply (#70).
- `tests/KeyStats.Dashboard.Tests`: Windows test project for the dashboard
  host. It starts a child process with `--db "C:\a b\keystats.db"` and reads
  its arguments back through `ProcessArguments.Of`, as `AgentControl` does
  to find the agent of a database (#521).
- Dashboard scripts: `node --test` suites for the pure helpers of
  `wwwroot/js` (filters, route parsing, median, speed bins, histogram bins,
  ISO weeks) under `tests/KeyStats.Dashboard.Js`, run locally with no package
  to install (#154, #182). Route parsing moves to `route.js` and the speed
  bins to `speedBins` so they can be tested.

- `KeyStats.Dashboard`: Rythme page, "Régularité" card: hitch rate within
  words, word-start hesitation rate and usual spread around the median
  interval over the period, plus the hitch rate day by day. `/api/rhythm`
  gains a `regularity` object with the totals, the spread (half the
  interquartile range of interval ratios, over the median) and one entry per
  day of the period.
- `KeyStats.Core`: rhythm regularity of each writing session. Intervals
  between two letters of a word are divided by the session median; a hitch is
  one at least three times the median and at least 400 ms, a word-start
  hesitation the same gap before a word. Stored as day metrics (80 to 83) and a
  day histogram of interval ratios (`IntervalRatio`); recomputing from the raw
  archive fills them for past days.
- `LICENSE` (MIT) and `NOTICE`: the French word-length table derived from
  Lexique 4.15 stays under CC BY-SA 4.0, and the vendored Apache ECharts under
  Apache 2.0. `SECURITY.md` makes GitHub private vulnerability reporting the
  only reporting channel. The README links both.

- `KeyStats.Dashboard`: the "Détail à la milliseconde" page replays one
  session key by key once the data is unlocked. Sessions of the period are
  listed with a search by application or date; the chosen one is drawn on two
  lanes with each press from key down to key up, overlaps, keys erased
  afterwards and backspaces, with zoom, a window position slider, and the
  selected key's timings. Keys are labelled with their AZERTY keycap: the typed
  text is not rebuilt. The page asks to unlock while the data is locked.
- `tools/install.ps1` builds the NativeAOT agent and the dashboard and installs
  them for the current user, without administrator rights, in
  `%LOCALAPPDATA%\Programs\KeyStats`: start-up entry in the per-user Run key,
  "KeyStats" Start-menu shortcut, then the agent starts and the dashboard opens
  on the first-run wizard. Running it again upgrades in place after asking the
  running agent to quit. `tools/uninstall.ps1` reverses it and keeps
  `%LOCALAPPDATA%\KeyStats` unless `-RemoveData` is passed. Neither script
  writes to the data folder otherwise.
- `KeyStats.Dashboard`: on first run, a full-window wizard sets up encryption
  before the dashboard opens. It explains what is encrypted and what stays
  readable, asks for the recovery passphrase (12 characters minimum, typed
  twice), offers Windows Hello, then calls `POST /api/setup`, which restarts
  the agent so that it records the encrypted detail. A refused Windows prompt
  can be retried, or skipped and enabled later from Réglages.

- `KeyStats.Dashboard`: the Réglages page recomputes the statistics of a past
  period with the current thresholds, from the encrypted raw input, after
  unlocking. The card shows the day in progress, the days done and an estimated
  remaining time, and can cancel between two days. Days without complete raw
  input are kept as they were.

- `KeyStats.Dashboard`: the Réglages page exports statistics per day, per
  session and per key as CSV files, for the whole history, the period of the
  filters or chosen dates, into a folder picked in the Windows folder picker.

- `KeyStats.Dashboard`: the Réglages page shows the backup folder and the time
  of the last backup, picks a new folder in the Windows folder picker and
  backs up on demand.

- `KeyStats.Dashboard`: the Chiffrement card changes the recovery passphrase
  after the current one or Windows Hello. Backups made before a change still
  open with the old passphrase, since the master key stays the same.

- `KeyStats.Dashboard`: the Réglages page shows the encryption state and
  re-enables Windows Hello for an unlocked session.

- `KeyStats.Dashboard`: `GET /api/backup` gives the backup folder and the time
  of the last backup, `POST /api/backup/folder` sets the folder through the
  Windows folder picker, and `POST /api/backup/run` backs up now.

- `KeyStats.Dashboard`: `POST /api/key/passphrase` replaces the recovery
  passphrase once the current one or Windows Hello is given, and
  `POST /api/key/hello` enrols a new Windows Hello key for an unlocked session.
  The master key itself does not change.

- `KeyStats.Dashboard`: the Réglages page switches the live counter on or off
  and sets its corner and opacity. Each change is saved at once.

- `KeyStats.Agent`: the live counter takes its corner of the work area and its
  opacity (20 to 100 %) from `liveCounter.position` and `liveCounter.opacity`
  in `settings.json`, applied at once on `reload`.

- `KeyStats.Dashboard`: the Activité et origine page shows one day minute by
  minute as a strip: typing shaded by keys per minute, pauses, and hatched
  unobserved time, with the three totals and the pause threshold from the
  settings. Buttons move to the previous or next written day; a hidden table
  gives the keys and unobserved time per hour for screen readers.

- `KeyStats.Dashboard`: the Réglages page lists the excluded applications.
  An executable is added through the Windows file picker or removed. A running
  agent applies the list at once, a stopped one at its next start.

- `KeyStats.Dashboard`: the Réglages page edits the detection thresholds. A
  change restarts a running agent, which reads them only at start. A refused
  `settings.json` is shown, never rewritten.

- `KeyStats.Core`: GET `/api/activity/day?day=` gives one local day minute by
  minute: keys per minute, local hour marks (DST days included), the finished
  periods when the session was locked or asleep or capture was paused, and the
  writing, pause and unobserved totals. Without `day`, the last written day;
  links to the previous and next written days. The time the agent is not
  running is not recorded yet and counts as pause (#332).

- `KeyStats.Dashboard`: GET and POST `/api/settings` read and edit the
  detection thresholds, the excluded applications and the live counter switch
  in `settings.json`. Values are checked against the agent's own bounds before
  anything is written, and a refused file is never rewritten. A changed
  threshold restarts a running agent with the same executable; any other
  change sends `reload`.

- `KeyStats.Dashboard`: the Activité et origine page breaks the writing time
  down by application. Opening an application lists its window titles once the
  key is unlocked; while it is locked, the row offers Windows Hello or the
  passphrase instead.

- `KeyStats.Dashboard`: Raccourcis et combinaisons page, keys pressed
  together. A matrix of Ctrl, Alt, Ctrl + Alt (AltGr) and Win against nine key
  groups, shaded by use with the last day of use on hover, and the share of
  presses made with one, two, three, or four keys or more held.

- `KeyStats.Dashboard`: Raccourcis et combinaisons page, first cards. The
  most used shortcuts with a bar per use count, and the overlap card: the split
  between letter rolls, Maj held and shortcuts, the distribution of overlap
  durations with its median, and the letter pairs that overlap most.

- `KeyStats.Dashboard`: the Activité et origine page shows the writing time
  per day over the last twelve months as a calendar, and per hour and weekday
  over the period as a heatmap, both on a five-step ramp with a hidden table
  for screen readers.

- `KeyStats.Core`: GET `/api/activity/titles?target=` gives the writing time
  of one application per window title, the ten most used decrypted, the rest
  and the untitled time summed. It answers 403 while the key is locked; titles
  are decrypted in the dashboard memory only and are never logged.

- `KeyStats.Core`: GET `/api/activity` gives the active writing time per local
  day over the last 53 weeks, per weekday and local hour over the period (a
  session spanning several hours is split pro rata, by quarter hour so that
  zones offset by 30 or 45 minutes stay right), and per application. Every
  figure comes from the writing sessions and follows all the header filters.

- `KeyStats.Core`: GET `/api/shortcuts` gives the most used shortcuts, how
  many keys are held at each press, what overlapping presses are (letter
  rolls, held Shift, shortcuts), the overlap duration and the pairs of keys
  that overlap most, and how often Ctrl, Alt, Ctrl + Alt and Win were combined
  with each key group, with the last day of use.

- `KeyStats.Core`: the analysis measures how long two character keys stay
  pressed together, from the second press to the first release, per pair of
  keys, in a new `day_hist` kind (`OverlapMs`). An overlap longer than the
  hold cap (2 s) is not measured. Days analysed before this
  change have no overlap durations until history is recalculated.

- `KeyStats.Dashboard`: the Lettres et mots page shows the share of each letter
  typed against French reference ticks, with an optional English comparison,
  the average word length overall, in prose and in code, the median, and the
  share of words by length next to French.

- `KeyStats.Core`: GET `/api/letters` gives the frequency of each letter a–z
  (accents folded), next to French and English reference shares, word counts
  by length from 1 to 15 and over, the overall median word length, and the
  average word length overall, in prose and in code, next to French. The
  French word lengths come from Lexique 4.15 (CC BY-SA 4.0), weighted by film
  subtitle frequencies and split at non-letters like the typed words: 3.95
  letters per word. `LanguageReference` loses its unused `AverageWordLength`.

- `KeyStats.Core`: GET `/api/keyboard` gives, for each key, its presses, its
  prose error rate, its median hold time and the median delay before it, and
  for each digit how many were typed on the top row and on the numeric keypad.
  Twenty new day metrics count digits by origin; days recorded earlier need a
  recalculation from the raw data.
- `KeyStats.Core`: GET `/api/rhythm` gives the bigrams that cost the most
  (frequency × delay over the median inter-key delay) with their error rate,
  the distribution and median of hold durations, the overlap rate, and the
  indicative standard AZERTY fingering: presses per finger, same-finger bigrams,
  hand alternation and the Shift side of capitals.
- `KeyStats.Core`: three new day metrics count capitals typed with the Shift of
  the opposite hand, with the Shift on the same side, or under Caps Lock, hands
  taken from the standard AZERTY fingering. Days recorded earlier have no Shift
  side until the recalculation from the raw data is available.
- `KeyStats.Core`: GET `/api/keyboard/minutes?key=` gives the presses of one key
  minute by minute on the latest day of the period it was used.
- `KeyStats.Core`: GET `/api/typos` gives the accuracy of each day of the
  period, the most confused pairs with an AZERTY neighbour flag, the error rate
  of accented characters, error types, the detection delay (median and
  distribution), the correction cost (collateral deletions, KSPC, keys lost)
  and the characters deleted by single, held and Ctrl+Backspace. Two new day
  metrics count backspace repeats and characters erased by Ctrl+Backspace;
  days recorded earlier need a recalculation from the raw data.
- `KeyStats.Dashboard`: Fautes page, first card: accuracy of each day of the
  period, with the period figure and the best day of at least 200 characters.
- `KeyStats.Dashboard`: Fautes page, confused pairs (filter on AZERTY
  neighbours) and the error rate of each accented character.
- `KeyStats.Dashboard`: Fautes page, share of each error type and distribution
  of the detection delay.
- `KeyStats.Dashboard`: Fautes page, cost of corrections (collateral deletions,
  KSPC, keys lost) and the share of characters deleted by single, held and
  Ctrl+Backspace.
- `KeyStats.Dashboard`: Clavier page, heatmap of the presses of each key on the
  laptop AZERTY layout and the numeric keypad.
- `KeyStats.Dashboard`: Clavier heatmap measure selector (presses, share of the
  total, error rate, hold time, slowness against the mean of the keys), with a
  legend and a warm ramp for the measures where a high value is a defect.
- `KeyStats.Dashboard`: Rythme page, first card: the bigrams that cost the most
  (frequency × delay over the median), sortable by cost or by error rate.
- `KeyStats.Dashboard`: Rythme page, hold durations with the overlap rate, load
  per finger and per hand, same-finger bigrams, hand alternation and capitals
  made with the opposite Shift, from the standard AZERTY fingering.
- `KeyStats.Dashboard`: Clavier page key detail. A click on a key shows its
  total, share, error rate, hold time and slowness, and its presses minute by
  minute on the latest day of the period it was used.
- `KeyStats.Dashboard`: Clavier page digits card: for each digit, the share
  typed on the top row and on the numeric keypad, and the keypad share overall.
- `KeyStats.Dashboard`: speed page from the design: each session of the period
  with the rolling median of the last 10, speed against accuracy for text
  sessions, and the distribution of speeds with the median and the peak.
- `KeyStats.Dashboard`: speed page, second half: median speed per application
  and per hour of the day, typing speed against real throughput week by week.
- `KeyStats.Core`: GET `/api/speed` gives each session of the period (start,
  application, real and typing speed, peak, accuracy, duration; the 5,000 most
  recent at most) and the typing speed and real throughput of the last 8
  calendar weeks.
- `KeyStats.Dashboard`: weekly progression chart on the overview page: speed,
  accuracy or writing time over the last 12 weeks, the current week dashed.
- `KeyStats.Dashboard`: overview page from the design: the period's keys,
  words, writing time, real speed and accuracy, each compared with the
  previous period.
- `KeyStats.Dashboard`: unlock dialog from the design (Windows Hello, waiting,
  failure, passphrase with show and hide), opened from a header button; a
  second header button locks the data again.
- `KeyStats.Dashboard`: shared view states from the design: loading, period
  without typing, agent stopped, read error with retry, and page not yet
  available. A slow view no longer overwrites the page opened after it.
- `KeyStats.Dashboard`: the page header shows whether the agent runs and whether
  the detailed data is unlocked, and carries the global filters (period,
  application, content, keyboard), kept in the address across pages.
- `KeyStats.Dashboard`: the page frame from the design: navigation between the
  dashboard pages, routed by the address fragment, and the page header.
- `KeyStats.Dashboard`: ECharts 6.1.0 (Apache-2.0) is vendored under
  `wwwroot/vendor/echarts/` for the charts, served locally like the rest of
  the page.
- `KeyStats.Core`: GET `/api/overview` gives the key figures of the period
  and of the previous one (keys, words, writing time, real speed, accuracy)
  and the last 12 calendar weeks of speed, accuracy and writing time.
- `KeyStats.Core`: the dashboard header filters (period, application, text
  kind, keyboard) are read from the request query by `StatsFilter`, with the
  previous period of the same length for comparisons. GET `/api/filters` lists
  the applications and keyboards to choose from and the first recorded day.
  Application, kind and keyboard only filter writing sessions; per-day tables
  ignore them.
- `KeyStats.Core`: `KeySetup` creates the master key on first run, writes its
  public part and its passphrase envelope (plus a Windows Hello one, through
  `IHelloEnroller`) in one transaction, and never replaces an existing key.
  POST `/api/setup` runs it, keeps the new key unlocked in the session and
  restarts the agent so it encrypts with the new public key.
- `KeyStats.Dashboard`: unlock the encrypted data with Windows Hello or the
  passphrase, and lock it again, from the page. The key is wiped when the
  window closes.
- `KeyStats.Dashboard`: POST requests from the page reach the router through
  a bridge; `RequestBody` in Core reads at most 16 KiB of body and clears its
  buffers.
- `KeyStats.Core`: `KeySession` keeps the master key in memory once unlocked by
  Windows Hello (through `IHelloSigner`) or the passphrase, and accepts only the
  key matching the stored public key. `/api/key` gives the state, POST
  `/api/key/unlock` and `/api/key/lock` change it. The router takes POST routes
  (body capped at 16 KiB, cleared once answered).
- `KeyStats.Dashboard`: WebView2 window that serves `https://keystats.app/`
  from memory through `WebResourceRequested`, with no server and no open port.
  Navigation to any other address and new windows are refused, SmartScreen
  URL checks are off, and responses carry a strict Content-Security-Policy and
  `Cache-Control: no-store`. `--db` picks the database.
- `KeyStats.Core`: `WebRouter` for the dashboard (API routes, then files of
  `wwwroot` under a closed list of types, path traversal refused, a fixed 500
  for any exception so no request is left to the network) and `/api/status`
  (encryption set up, agent running through `ControlProtocol.MutexName`).
- `KeyStats.Agent`: the live counter stays hidden while an application runs full
  screen (game, video) or in presentation mode (`SHQueryUserNotificationState`),
  and confirms each snooze click on the icon with the remaining time for 1.5 s.
- `KeyStats.Core`: `LiveDisplay.Snooze` (snooze confirmation, rounded up to the
  minute) and `LiveDisplay.Quiet` (notification states that hide the counter).
- `KeyStats.Agent`: application manifest declaring per-monitor DPI awareness
  (PerMonitorV2), so the live counter is drawn at each screen's scale, plus the
  usual `asInvoker` level and Windows 10 compatibility entries.
- `KeyStats.Agent`: live counter bottom right of the active window's screen,
  above the taskbar. Layered window drawn with per-pixel alpha, click-through,
  never activated, hidden from Alt+Tab and from screen capture. Its timer runs
  only while it is shown; a pause hides it, and `liveCounter.enabled` applies
  at start and on `reload`.
- `KeyStats.Core`: `LiveDisplay.Frame` gives the text of one counter frame (speed
  smoothed while typing, cpm on the same smoothing), and `LiveImage` composes
  the counter image (text on a dark rounded background, premultiplied alpha).
- `KeyStats.Core`: what the live counter shows and where. `LiveMeter.Shown`
  signals the start of real typing, so the display polls only while visible;
  `LiveDisplay` gives the text (wpm and cpm while typing, wpm and accuracy in
  the summary) and the bottom-right position above the taskbar, scaled to the
  screen DPI; `LiveSmoother` smooths the speed shown.
- `KeyStats.Core`: `settings.json` model (excluded apps, analysis thresholds,
  live counter, backup folder), read and written by source-generated JSON. A
  missing key keeps its default, an unknown key is ignored; a malformed, too
  large or out-of-bounds file gives the defaults and is left untouched. Saving
  goes through a temporary file. Format in `docs/settings.md`.
- `KeyStats.Agent`: loads `settings.json` at start, and rereads it on the new
  `reload` pipe command. Excluded apps and the backup folder apply at once,
  analysis thresholds at the next start; a refused file keeps the current
  settings and the command answers `failed`.
- `KeyStats.Agent`: nightly backup into `backup\` next to the database. Checked
  2 minutes after start, then every 10 minutes, on a pool thread with its own
  connections; capture and analysis go on meanwhile. A failure is retried an
  hour later, timed on a monotonic clock so that a clock set back does not
  extend the wait.
- `KeyStats.Core`: incremental mirror backup of the database. Append-only
  tables (raw blocks, focus, titles, epochs) are copied from the last id, the
  others replaced whole, in one transaction over a consistent snapshot read
  without locking the source; the mirror is a single file. The nightly run is
  due once a night from 3:00 local time, or at the first chance after.
- `KeyStats.Agent`: single instance per database and Windows session (a
  second launch exits at once), and the control pipe: `snooze`, `pause`,
  `resume` and `quit` act like the tray menu, `flush` replies once the pending
  batch is written.
- `KeyStats.Core`: named-pipe server and client for the agent control channel.
  One client at a time and one command per connection; only the current user
  is admitted on either side, and the server refuses to start when the name is
  already taken. A client gone before the connection completes, a silent client
  or a slow handler leaves the server serving the next one.
- `KeyStats.Core`: line format of the agent control pipe, one ASCII command
  (`snooze`, `pause`, `resume`, `flush`, `quit`) and a one-line reply (`ok`,
  `unknown`, `failed`). The pipe is named per Windows session and per database.
- `KeyStats.Agent`: tray icon. A left click snoozes for 5 more minutes; the
  right-click menu snoozes until resumed, resumes now or quits. The icon turns
  grey with a pause badge, the tooltip shows the resume time and is refreshed
  every second only during a timed snooze. The icon comes back after an
  Explorer restart (`TaskbarCreated`).
- `KeyStats.Core`: `PauseLabel` gives the tray tooltip text: recording, snoozed
  until a local `HH:mm` with the minutes left, snoozed until resumed, or locked.
- `KeyStats.Agent`: the real agent. `KeyStats.Agent.exe [--db <path>]` runs
  capture, analysis and writing until the Windows session ends. A hidden window
  pauses on lock and sleep (epoch key dropped), resumes with a key-state reset
  and a clock resync, follows time zone changes and writes everything on
  `WM_ENDSESSION`. The capture clock is also resynced every 10 minutes.
- `KeyStats.Core`: `PauseSources` combines lock, sleep and the tray snooze
  (+5 minutes per click, or until resumed) into one external pause, posted as
  recorder commands. A snooze that expired unnoticed resumes at its planned end
  (never before the last posted change), and is settled before any later change.
  The epoch key is dropped on lock and sleep only.
- `KeyStats.Core`: lifecycle commands (pause, resume, epoch drop, time zone,
  flush) posted from any thread and applied by the ring pump in time order
  between keystrokes; a failing command is counted and skipped. `Posted` and
  `Applied` let a caller wait until its commands are applied (or failed), not
  just dequeued.
- `KeyStats.Agent`: analysis thread that drains the event ring into the
  recorder and writes to `%LOCALAPPDATA%\KeyStats\keystats.db`. The window-title
  key is protected by DPAPI. `--probe N --db <path>` runs the whole pipeline
  against a test database.
- `KeyStats.Core`: ring pump and writer between the capture and analysis
  threads. After a lost event, a key-state reset is written at the gap on the
  producer side. Window markers are resolved on the consumer side, and an
  exception is counted for the failing event only. `EventClock.PeekMs` gives
  the event time scale to another thread.
- `KeyStats.Core`: recorder for the analysis thread. It writes statistics, the
  encrypted raw block, focus rows with encrypted titles and unobserved periods
  in one transaction, every 60 s or on window change. Before encryption is set
  up, only statistics are written. External pauses (lock, sleep, snooze) stop
  all counting (key state resets still go through); an epoch drop or a time zone change writes pending data first.
  After the clock goes back, the 60 s write timer restarts from the new time.
- `KeyStats.Core`: key tracking (repeats, overlaps, chords, shortcuts), AZERTY
  layout with dead keys and Alt codes, writing-session detection and speeds,
  correction analysis (real typos versus collateral deletions), SQLite schema
  and stats writer, encrypted raw archive, Windows Hello and passphrase key
  wrapping, reference letter frequencies.
- `FocusState.Secret`: keystrokes in a detected password field only count
  keys, like an excluded app.
- `KeyStats.Agent`: Raw Input capture thread (keyboard and mouse buttons,
  listen-only, injected keystrokes dropped) feeding a lock-free event ring;
  `--probe <seconds>` prints capture counters only.
- Foreground window tracking: `FocusTracker`, `ExclusionList` (password
  managers, remote desktop, Windows credential prompts) and `FocusChannel`,
  which keeps each window change in keystroke order; the agent follows the
  active window and its title through `SetWinEventHook`, without polling, and
  never reads the title of an excluded app.

### Changed

- `KeyStats.Core`, `KeyStats.Dashboard`: the header's application filter
  lists only the apps with statistics in the selected period and keyboard,
  plus the selected app, by product name, falling back to the executable name
  without `.exe` (#621). `GET /api/filters` takes the `period`, `app` and
  `device` filters (400 on an invalid one), and the dashboard reloads the list
  when they change.
- `KeyStats.Dashboard`: the Vue d'ensemble progression curve plots writing
  time in minutes, written like every other duration ("42 min",
  "1 h 30 min") on its axis, pointer and tooltip, instead of decimal hours
  (#625).
- `KeyStats.Core`, `KeyStats.Dashboard`: the Clavier key detail shows the
  key's use over the period as a smoothed curve over the time of day (#628).
  `/api/keyboard/minutes` sums presses per wall-clock minute of the day and
  gives `days`, the days the key served, in place of `day`; the curve is a
  Gaussian density (20-minute deviation) in presses per hour per such day.
- `KeyStats.Dashboard`: numbers and charts visibly animate (#624). Key
  figures (overview tiles, speed peak, typo, letter, rhythm and key tiles)
  count up from zero to their value in 800 ms with an ease-out, on page
  arrival and after a filter change, keeping the French number format;
  durations count in minutes and the final text is the exact one. Charts
  draw in over 800 ms and move to new values in 700 ms (instead of 300 ms
  and 250 ms). Nothing moves under `prefers-reduced-motion: reduce`.

- `KeyStats.Dashboard`: chart values show without aiming at the curve (#626).
  Line and bar charts open their tooltip as soon as the pointer is over the
  plot, following the horizontal axis, and a dashed cross pointer labels the
  vertical axis with the value at the pointer's height, written like the
  ticks. The session and accuracy scatters keep the tooltip of the hovered
  point and gain the same cross pointer with its labels.
- `KeyStats.Core`, `KeyStats.Dashboard`: the Vue d'ensemble progression
  curve shows speed, accuracy or writing time day by day by default, with
  the weekly curve one click away (#623). `/api/overview` gains `days`, the
  days of the selected period (at least the last 7, the last one in
  progress), and its `weeks` now cover the whole period, at least the last
  12. Past about two months of days, the curve drops its point marks.

- `KeyStats.Dashboard`: on the Clavier heatmap, the Taux de faute, Durée
  d'appui and Lenteur measures color keys on a logarithmic scale, so 10 %
  stands apart from 1 % (#627). A key with fewer than 50 presses stays
  neutral, its value and press count kept in its tooltip, so one rare key at
  100 % no longer flattens the scale; such keys also leave the mean delay
  behind Lenteur. The sample site's `&` key is now such a rare key.

- `tests/KeyStats.Core.Tests`: `AnalyzerTests` is split by capability into
  partial files (sessions, typos, shortcuts, characters, privacy), with no
  test changed (#261).
- `KeyStats.Dashboard`: the Régularité card of the Rythme page says only
  text (prose) sessions count, not code or mixed ones, and that days recorded
  before that rule keep their former values until a recompute from the raw
  data (#464).
- `KeyStats.Dashboard`, README: under a kind filter, the Touches figure of
  the overview says it counts the keystrokes of sessions of that kind only,
  since keystrokes outside sessions have no kind (#600, step 7 of #550). The
  README describes the header filters and the rows recorded before schema v4,
  which a filter on a dimension their table lacked leaves out until a
  recompute from the raw.
- `KeyStats.Core`: the lock report written to the raw stream after an
  excluded window is tracked by `LockReport`, outside `Recorder`, with no
  change in behaviour (#577).
- Rythme page: bigrams rank by potential gain (#559) instead of cost against
  the global median, so hard but regular bigrams no longer lead the card.
  `/api/rhythm` bigrams carry `medianMs`, `fastMs` (first quartile; both read
  inside the log buckets, the quartile moved a quarter bucket towards the
  median so that a bigram held in one bucket has no gain), `gainMs` =
  count × (`medianMs` − `fastMs`) and
  `slowness`, a frequency-free z-score of the median's logarithm against all
  measured latencies of the period; `delayMs` and `costMs` are gone. The card
  "Bigrammes où gagner le plus" sorts by gain, abnormal slowness or error rate.
- `KeyStats.Dashboard`: a filter change keeps each chart of the page and
  moves its series from the old values to the new ones, in 250 ms, instead
  of drawing it again from nothing (#556). A card keeps its chart under the
  page and its title; charts that no render takes back are released once the
  new content is in place.

- `KeyStats.Core`, Fautes and Vue d'ensemble pages, CSV export: the header's
  app, kind and keyboard filters apply to the per-day tables and to
  `key_minute`, not only to sessions (#595, step 4 of #550). One helper,
  `StatsFilter.Where`, builds the condition for `session` and the per-day
  tables; `StatsFilter.MinuteWhere` does the same for `key_minute`. The Fautes
  page drops its "filter does not apply" notes and `/api/typos` loses
  `dayTablesUnfiltered`; the Touches figure of the overview counts keystrokes
  in and out of sessions under every filter, and `keysInSessions` is gone. The
  per-key CSV follows all filters, and the Clavier page's presses too. Rows
  written before schema v4 keep only the dimension their table already had
  (kind for `day_char` and `day_wordlen`, keyboard for `key_minute`) and sit
  under the unknown app, kind or keyboard otherwise, so a filter on a missing
  dimension leaves them out until a recompute from the raw. The accented
  characters card drops pre-v4 `day_char` rows under a filter, since their
  errors lost the kind.
- `KeyStats.Core`, Clavier and Lettres et mots pages: the header filters apply
  to every per-day table these pages read (#598, step 5 of #550). The error
  rate, hold time, delay and digits of the Clavier page follow the app, kind
  and keyboard filters like the presses; the Lettres et mots page follows the
  app and keyboard filters as well as the kind. `/api/keyboard` and
  `/api/letters` lose `dayTablesUnfiltered`, and both pages drop their
  "filter does not apply" notes. As on the accented characters card, the
  per-key error rate drops pre-v4 `day_char` rows under a filter.
- `KeyStats.Core`, Rythme and Raccourcis pages: the header's app, kind and
  keyboard filters apply to the per-day tables behind both pages (#599, step 6
  of #550): bigrams, hold times, fingers, overlaps, capitals, rhythm
  regularity, shortcuts, held keys and combinations. `/api/rhythm` and
  `/api/shortcuts` lose `dayTablesUnfiltered`, and the shared "filter does
  not apply" note (`unfilteredKeys` in `chart-card.js`) is gone with its last
  users.

- `KeyStats.Core`: the analyzer files per-day rows and `key_minute` under the
  focused app, the keyboard of each keystroke and the kind of the session the
  keystroke belongs to, its first key included; rows written at the end of a
  session take the session's own app and keyboard (#585, step 3 of #550). New
  keystrokes, and history recomputed from the raw, no longer land in the
  unknown bucket. The pages do not filter these tables yet.

- `KeyStats.Core`: `StatsAccumulator` keys every per-day row and `key_minute`
  by app, session kind and keyboard, and `StatsWriter` writes and merges on
  that full key, histogram re-reads included (#569, step 2 of #550). The
  caller sets the current app and keyboard. Callers do not set dimensions
  yet, so rows still land in the unknown bucket as before.

- `KeyStats.Core`: keystroke stats added while a session is open stay apart
  in `StatsAccumulator`, are neither written nor cleared by a periodic save,
  and take the session's kind when it closes (#582, step 2 of #550). Callers
  do not open session scopes yet.

- `KeyStats.Core`: schema v4 (#557, step 1 of #550). `day_char`, `day_bigram`,
  `day_wordlen`, `day_shortcut`, `day_error_pair`, `day_metric`, `day_hist`
  and `key_minute` gain `app_id`, `kind` and `device_id` in their primary
  keys, so the pages can later follow every filter. Existing rows go to the
  unknown bucket (0, 0, 0; `day_char` and `day_wordlen` keep their kind,
  `key_minute` its keyboard) and still count in unfiltered totals. A backup
  mirror migrates on the next backup, after which older binaries refuse it.

- `KeyStats.Dashboard`: the dashboard moves instead of swapping content
  abruptly (#548). The cards of a page rise in one short staggered entrance
  on arrival. A filter change dims the current content until the new data is
  in, then fades it in. Filter segments, navigation links, buttons and heatmap
  keys ease their hover and press states, and the unlock dialog fades in.
  ECharts animations last 300 ms instead of a full second. Durations stay
  between 150 and 300 ms, and nothing moves under `prefers-reduced-motion`.

- `KeyStats.Agent`: a reopen of the faulted database is counted
  (`reopens=` in the diagnostic probe, a `db-reopened` line in `agent.log`
  with the loss counters so far), and the write, raw and statistics loss
  counters of the faulted recorder carry over to the new one instead of
  restarting from zero (#531).
- `KeyStats.Agent`: the control pipe logs its outage through the shared
  `Outage` helper (`pipe-unavailable` once, `pipe-open <n>` on recovery) (#489).
  A test covers the recreation of a lost pipe at the next retry (#473).
- `KeyStats.Agent`: `WM_TIMECHANGE` decides whether the time zone changed
  through `LocalDayClock.IsZoneChange`, the rule shared with Core (#456).
- `KeyStats.Core`: CSV exports write times as ISO 8601 local time with the
  UTC offset in force at that instant (`2026-11-29T14:03:12.481+01:00`), so
  the hour repeated when winter time starts is no longer ambiguous; session
  start and end times now carry milliseconds like the keystroke export (#366).
- `KeyStats.Dashboard`: the lock card of the Détail à la milliseconde page
  says the data also locks again when the dashboard closes.

- `KeyStats.Core`: the statistics routes read the first recorded day from
  `day_metric` only for `period=all`, instead of on every request (#134).
- `KeyStats.Dashboard`: a view that answers within 150 ms replaces the previous
  one directly; the loading skeleton only appears for a slower view, so it no
  longer flashes on every filter change. The view is marked `aria-busy` while
  it loads.

- `KeyStats.Core`: the analyzer's key state (held keys, character keys held,
  keys held across a mode switch, lock keys) moves to its own `KeyState`
  module, with no change in behaviour (#293).
- `README.md` rewritten for the first installable version, in an impersonal
  register: what KeyStats records, privacy guarantees, requirements, install,
  upgrade and uninstall, tray icon, unlock, data and backup locations, build
  commands.
- `KeyStats.Core`: schema version 2. `day_wordlen` gains a session kind, so
  word lengths can be read for prose and code apart. Rows recorded earlier
  have no kind: they stay in the totals under kind 0 until a recalculation
  from the raw data.

### Removed

- `KeyStats.Dashboard`: the Contenu (texte, code, mixte) filter of the header
  and the `kind=` parameter of the page addresses and of the stats API (#622).
  The session kind stays internal: the typo analysis still runs on text
  sessions only. An old address carrying `kind=` loads without that filter.
- `KeyStats.Dashboard`: the unlock block from before the design, below the
  page; the header buttons and the unlock dialog replace it.

### Fixed

- `tests/KeyStats.Core.Tests`: the backup test that holds a write
  transaction in the source no longer bounds the run to 2 s; it asserts that
  the run succeeds while the transaction stays open on the same thread, which
  a wait on that lock could not do (#614). Timing the steps showed the slow
  runs come from `ATTACH` under load, with or without an open transaction,
  not from a wait on the agent's writer.
- `KeyStats.Agent`: a backup file that was locked at the first check (antivirus,
  sync client) and became damaged later is now set aside at the next hourly try,
  without restarting the agent. Only a file that `quick_check` could read and
  found sound stays refused without being checked again (#574).
- `KeyStats.Core`, `KeyStats.Agent`: each damaged backup mirror set aside
  keeps its own name, `keystats.db.<UTC time>.damaged` (for example
  `keystats.db.20261130T171500Z.damaged`), with its journal; a second
  damaged mirror in the same folder no longer replaces the first one, and
  two in the same second take a rank (`-2`). `DamagedMirror.SetAside` takes
  the current time and returns the new path (#606).
- `tests/KeyStats.Core.Tests`: the settings and control-pipe tests run in a
  non-parallel `Timing` collection, and the two settings tests that release
  a file lock do so from a dedicated thread (once the temporary file exists,
  for the replacement retry); the control-pipe tests wait up to 15 s for a
  reply and allow 3 s for a stop that must not wait. A loaded full run no
  longer exhausts their retry windows (#576).
- `KeyStats.Core`: an extended local backup folder (`\\?\C:\...`) is no
  longer taken for a network folder when the agent loads its settings, so
  the check that refuses the data folder itself applies to it; the
  identity checks shared by the backup and the settings live in
  `FolderIdentity` (#564).
- `KeyStats.Core`: a session opened while its keyboard could not be saved
  in the `device` table (database refusing writes) takes the first device
  that resolves, so the session detail finds its later keystrokes (#580).
- `KeyStats.Core`: after a database reopen, the Caps Lock and Num Lock
  state is always written to the raw stream at the next recorded window, so a
  lock change lost with the faulted batch no longer makes a recompute differ
  from the live stats (#578).
- `KeyStats.Core`: identified keyboards and mice get ids from 1000 up, so
  none takes the run-local number that old raw events (mouse clicks among
  them) still carry (#570).
- `KeyStats.Core`: after a database reopen, device ids are read again from
  the reopened file instead of a cache that a restore could have outdated (#570).
- Dashboard: the Réglages page rereads the live counter setting when the
  window regains focus, so the switch follows a change made from the tray menu
  meanwhile.
- `KeyStats.Core`: a database reopened after a fault keeps the Caps Lock and
  Num Lock state, and a lock change made in an excluded app before the fault
  is still written to the raw stream at the next recorded window (#565).
- `KeyStats.Agent`: the nightly backup checks the folder before its first
  copy into it (#558). A `keystats.db` holding another database there (a
  `backupFolder` edited by hand in `settings.json`) is never written: the
  copy is skipped, retried an hour later, and `agent.log` notes
  `backup-refused foreign` once per folder. The agent's own mirror made
  before the key existed is still completed. A damaged file found there is
  renamed to `keystats.db.damaged` without being opened for writing, and an
  unreadable source counts as an ordinary failure, not as a foreign folder.

- `KeyStats.Agent`, `KeyStats.Core`: keyboards and mice are recorded in the
  `device` table, so the keyboard filter shows up (#547). The agent keeps
  only the SHA-256 hash of each Raw Input device path and a label
  (`Clavier intégré`, `Clavier USB 046D:C31C`…); sessions, `key_minute` and the raw
  stream carry a device id stable across restarts. Older run-local numbers
  are adopted once as `Clavier N (avant identification)` rows.

- `KeyStats.Core`, `KeyStats.Dashboard`: choosing a backup folder while the
  data cannot be read (database locked past the timeout, newer schema) no
  longer reports the folder as holding another database (#513).
  `POST /api/backup/folder` answers `unchecked`, nothing is saved, and the
  Réglages card asks to try again. A mirror without a key is still refused
  for a source that has one.

- `KeyStats.Core`: in a session that spans midnight, typo pairs and bigram
  typos are counted on the day the wrong key was typed (`ErrorRecord.Ms`),
  like the characters they are divided by, instead of the session's start day
  (#503). Per-letter typo rates and the accent table no longer mix two days.
  Session typo counts (`day_metric`) stay on the session's start day, with the
  other session metrics. Older days change only after a recompute from the raw
  data.
- `KeyStats.Dashboard`: the accuracy axis of « Vitesse en fonction de la
  précision » on the Vitesse page stops at 100 % instead of rounding up to
  102 % (#551).
- `KeyStats.Core`, `KeyStats.Dashboard`: a WAL truncation refused after a key
  change (the agent was reading) is now retried when the dashboard locks and
  before each manual backup, not only when the dashboard exits, so the old key
  envelope does not stay in `keystats.db-wal` while the window stays open
  (#516).
- `KeyStats.Core`: a Caps Lock or Num Lock change made in an excluded app
  reaches the raw stream even when the focus row of the next window fails to
  write or a pause is active then (#482). The change is kept until the next
  recorded window, so a recompute from the raw stream matches the live run.
- `KeyStats.Dashboard`: the Vitesse page buckets sessions per hour with the
  `localHour` of `/api/speed`, the hour in the time zone in force when the
  session was typed, so a time-zone change no longer moves older sessions
  (#493, #186). Sessions written before the offset was kept fall back to the
  browser's hour until a recompute from the raw data. Recorder tests prove
  that two sessions around a zone change or a daylight saving change keep
  their own `utc_offset_min` (#495).
- `KeyStats.Core`, `KeyStats.Dashboard`: the first-run wizard no longer opens
  a Windows Hello prompt on a machine where Hello is not set up.
  `POST /api/setup` answers `unavailable` without writing anything, and the
  Windows Hello step says to add a PIN, a fingerprint or face recognition in
  the Windows sign-in options, or to go on with the passphrase alone (#519).
- `KeyStats.Core`, `KeyStats.Agent`: `settings.json` has two writers, the
  dashboard and the tray menu's « Compteur en direct » (#508). Each now reads,
  changes and writes the file under `settings.json.lock`
  (`SettingsStore.Update`), so the two never write the temporary file at the
  same moment, and a change made by one between the other's read and write is
  kept.
- `KeyStats.Dashboard`: when an export fails and the key-by-key file could
  not be deleted, the Export CSV card names the file and its folder, says it
  holds part of the keystrokes in clear text and asks for it to be deleted,
  instead of the generic failure text (#488).
- `KeyStats.Core`: the key-by-key export opens its file before the guarded
  block, so a same-name file open elsewhere makes the export fail without
  being reported as a file left by it; a left file is a distinct
  `KeystrokeLeft` result, and the `failed` answer naming it after a
  statistics failure is covered by a test (#490).
- `KeyStats.Agent`: a Store app frame closed while the agent still looks for
  the hosted app no longer publishes one extra excluded window change for the
  dead frame: the retries stop as soon as the frame is gone (#496).
- `KeyStats.Dashboard`: the combinations matrix of the Raccourcis page is a
  `grid` with `gridcell` cells, so screen readers switch to focus mode when a
  cell takes focus and the arrow keys reach the matrix (#467). The
  roving tab stop and the detail line are covered by a test on the fake
  document (#468).

- `KeyStats.Agent`: when a failed rollback leaves the database faulted, the
  analysis thread closes it, opens it again and goes on recording with a new
  `Recorder` instead of refusing every write until the next start (#452). The
  live counter, the time zone, the current window and the external pause carry
  over; the time since the last pulse becomes a `Stopped` period. A failed
  reopen is retried a minute later. `--probe` writes `stats_dropped`.
- `KeyStats.Core`: the `Stopped` periods the agent recovers at start from its
  last pulse are no longer dropped after an hour of refused writes; they leave
  with the first batch that succeeds, which also rewrites the pulse, so that
  downtime stays unobserved in the day timeline (#512). A batch carrying only
  the pulse no longer counts in `RecorderCounters.Batches`.
- `KeyStats.Dashboard`: a passphrase change or a Windows Hello activation that
  succeeds after the Réglages page was left now shows its message in a notice
  under the header, closed with Fermer, instead of nowhere (#360).
- `KeyStats.Dashboard`: closing the notice under the header with Fermer moves
  the focus to the page title instead of leaving it on the page body, so a
  keyboard user goes on from the top of the page (#525). `node --test` suites
  now cover where the Chiffrement card sends an answer that arrives after the
  card or its form left the page (notice, or the card's status line).
- `KeyStats.Dashboard`: when a threshold change stops the agent but the new one
  does not start, `POST /api/settings` answers `agentStopped: true` and the
  Réglages page says capture is stopped and points to the Relancer button,
  instead of saying the thresholds wait for the next start (#317).
- `KeyStats.Dashboard`: after a restart that stopped the agent without
  starting it again, the Relancer button starts the executable of the agent
  that was stopped (a development `--db` agent, or one without installation),
  and falls back to the agent installed next to the dashboard only if that
  executable no longer starts or does not take the database within 10 s (#523). `AgentControl` reaches the system through
  `IAgentProcess`, so its outcomes are covered by `tests/KeyStats.Dashboard.Tests`.
- `KeyStats.Dashboard`: a threshold change restarts the agent of this database
  with the executable of the agent process whose command line names this
  database, never with the binary of another agent (a development `--db` agent
  next to the installed one); without such a process nothing is stopped. The
  Relancer button starts only the agent installed next to the dashboard (#331).
- `KeyStats.Dashboard`: on a machine where Windows Hello is not set up, "Réactiver
  Windows Hello" no longer opens a prompt that fails with the generic refusal;
  `POST /api/key/hello` answers `unavailable` and the Chiffrement card says
  where to set up a PIN, a fingerprint or face recognition (#352).
- `KeyStats.Core`: the setup wizard deletes the Windows Hello key it created
  when that key is not recorded (prompt refused after the creation, unusable
  signature, or another dashboard finishing the setup first), and a failed
  agent restart after the key is written answers `done` with
  `agentRestarted: false` instead of an error (#130).
- `KeyStats.Agent`: a damaged backup mirror no longer fails every hour forever.
  After three failures in a row, a mirror that SQLite reports as damaged
  (`PRAGMA quick_check`, or an open refused as corrupt) is renamed to
  `keystats.db.damaged` with its journal, and the next check builds a full
  mirror; a failure from another cause leaves the mirror in place (#79).
- `KeyStats.Core`: a WAL truncation refused after a passphrase or Windows Hello
  change (the agent reading at that moment) is retried when the dashboard
  closes its database, so the old key envelope no longer stays in
  `keystats.db-wal` while the agent runs; refusals are counted (#397).
- `KeyStats.Dashboard`: when the answer to the setup wizard's request is lost
  and "Réessayer" then finds encryption already set up, the wizard reads the
  key state again and shows the confirmation with the real Windows Hello
  state, instead of closing without saying what was configured (#385).
- `KeyStats.Core`, `KeyStats.Dashboard`: a backup folder that already holds
  another `keystats.db` (another profile's data, a database that is not a
  mirror) is refused with a message in the backup card, instead of having its
  tables emptied by the next backup. A mirror of the same data is still
  accepted (#359).
- `KeyStats.Core`: recomputing yesterday is refused (`Current`) while a
  session that started before midnight may still be open in the agent (its
  last keystroke covered by no recorded session, and the raw data written so
  far not yet showing the silence that closes it), so its keystrokes are no
  longer counted twice once the agent writes it (#375). A session counts in
  the day it started; each character and bigram now counts in the day it was
  typed.
- `tools/install.ps1`, `tools/uninstall.ps1`: the WebView2 processes of the
  data folder's profile are no longer stopped while a dashboard started from
  another folder (development build) still uses the same data folder; the
  script warns instead. `-InstallDir` refuses a drive or share root, which
  the trailing-backslash trim turned into the drive's current folder (#402).
- `tools/install.ps1`: checks before building that a 10.x SDK is installed
  (listing the SDKs found otherwise) and that the Visual Studio MSVC x64 tools
  of the "Desktop development with C++" workload are present, instead of
  failing inside the NativeAOT publish (#401).
- `KeyStats.Agent`: the reset written after a ring loss carries the Caps Lock
  and Num Lock state followed from the Raw Input presses (#32). The capture
  thread receives no keyboard message, so `GetKeyState` there only gives the
  state at start-up; a Caps Lock turned on later no longer comes back off
  after a reset, which decoded letters in the wrong case.
- `KeyStats.Core`, `KeyStats.Agent`: a backup folder that leads to the data
  folder by another path (junction, symbolic link, 8.3 short name) is
  recognised as the data folder: `BackupMirror` refuses to copy the database
  onto itself, `POST /api/backup/folder` answers `invalid`, and the agent
  refuses a `settings.json` whose `backupFolder` points there, keeping the
  defaults at start and the current settings on `reload` (#358, #83). The
  check drops a probe file in the folder and looks for it in the data folder,
  without any Win32 call in Core.
- `KeyStats.Agent`: a window that rewrites its title continuously (progress
  counter, timer) no longer leaves one focus change per rewrite (#17). A
  title-only change is kept until the title has held 2 s; a new window or a
  change of exclusion or elevation still goes through at once.
  `--probe` prints `titles_held`.
- `KeyStats.Dashboard`: on a data folder whose volume cannot hold access
  rules (FAT, some network shares picked through `--db`), the dashboard still
  refuses to start, since a crash dump could then stay on disk, and now says
  why instead of the generic start error (#129). The current user's
  `WindowsIdentity` is read once and disposed. The README and `uninstall.ps1`
  state that the WebView2 profile, with its write-denying rule, stays in the
  kept data folder.
- `KeyStats.Core`: each session stores the UTC offset of the time zone in
  force when it started (schema version 3, `session.utc_offset_min`), and
  `/api/speed` returns its `localHour`, the hour in the zone where it was
  typed, which a later time-zone change no longer moves (#186). The speed page
  still uses the browser's hour until it reads this field (#493). Sessions
  written before stay without an offset (`localHour` null) until recomputed
  from the raw data.
- `KeyStats.Core`: `SettingsStore.Save` retries the replacement of
  `settings.json` for up to half a second when the agent holds the file open,
  instead of failing the save at once (#89).
- `KeyStats.Core`: the key-by-key export takes the key under the session lock
  one day at a time, so locking the dashboard during a long export waits for
  the current day only; the file already started is then deleted and the
  export answers `locked`. When the detail file of an interrupted export
  cannot be deleted, the `failed` answer names its folder and file (#433).
- `KeyStats.Agent`: an exception while the capture thread applies new
  exclusions counts in the focus counters (`focus_callback_errors`) instead of
  the keyboard callback errors (#78).
- `KeyStats.Agent`: a refused `settings.json` writes
  `settings-refused start` or `settings-refused reload` to `agent.log` (#78).
- `KeyStats.Agent`: a failed nightly backup leaves a trace in `agent.log`
  (#78): `backup-failed <exception type>` at the first failure of an outage,
  `backup-ok <failure count>` at the next success. Writes to `agent.log` are
  serialized, since the backup thread now writes to it too.
- `KeyStats.Dashboard`: a page none of whose cards carries a chart no longer
  loads ECharts (#261), for example a Rythme page with bigrams but no hold
  duration.

- `KeyStats.Core`: when focus leaves an excluded app or a password field, the
  recorder writes the Caps Lock and Num Lock state into the raw stream, so a
  recompute from the raw data reads capitals and numpad digits as the live
  run did after a lock pressed in that window (#219). Raw recorded before
  carries no such event and keeps the former reading.
- `KeyStats.Dashboard`: the frieze of the Détail page answers the full slider
  keys (#411): ↑ and ↓ as aliases of → and ←, PageUp and PageDown to jump one
  window of time. Its accessible name is now short, with the key hint read as
  a description. Its hidden table for screen readers is rebuilt only when the
  shown window changes, not on every key, and holds at most 200 presses, with
  a caption saying how many are left out.
- `KeyStats.Agent`: when the control pipe name is already taken by another
  program or account, the agent retries every 30 seconds instead of running
  without a pipe until restart, and also recreates a pipe it lost. The first
  failure writes `pipe-unavailable` and its error code to `agent.log`, the
  recovery `pipe-open` and the failure count (#66).
- `KeyStats.Agent`: an agent started in a locked session (restart after a
  crash, launch over Remote Desktop) starts paused until the session is
  unlocked, instead of recording until the next lock (#48).
- `KeyStats.Core`: `/api/typos` returns the 50 most frequent substitutions of
  each kind, neighbouring keys and the others, ordered by count, so the
  Voisines and Non voisines filters of the Fautes page no longer run short when
  one kind fills the overall top 50 (#193).
- `KeyStats.Dashboard`: the cells of the "Touches enfoncées ensemble" matrix
  can be reached from the keyboard (#327). Tab enters the matrix on one cell,
  the arrow keys, Home and End move between cells, and the line under the
  matrix shows the focused or hovered cell's count and last use, which was
  only in a mouse tooltip before.
- `KeyStats.Dashboard`: when the key state cannot be read, the Détail à la
  milliseconde page says so with a Réessayer button instead of showing the lock
  card, which pointed to Réglages as if the data were locked.

- `KeyStats.Dashboard`: the header explains the key states that offer no
  unlock button. It says "Chiffrement non configuré" with a Configurer button
  that opens the setup wizard, "Aucun déverrouillage disponible" when neither
  Windows Hello nor a recovery phrase is stored, and "État du chiffrement
  inconnu" when the key state cannot be read, instead of showing nothing.

- `KeyStats.Agent`: a fatal error or an incomplete stop leaves a line in
  `agent.log` next to the database (UTC time, event, exception type or exit
  code), since the agent has no console. The detail keeps ASCII letters,
  digits, dots, dashes and underscores only, and the file stays under 64 KiB
  (#44).
- `KeyStats.Core`: rhythm regularity is measured in prose sessions only (#420),
  since code and mixed sessions break words with symbols and auto-completion,
  and the interval leading to a letter composed with a dead key (ê = ^ then e)
  is left out, since it spans two key presses (#421). Days recorded before
  keep the former values until a recompute from the raw data.
- `KeyStats.Agent`: the notification icon is drawn at the scale of the primary
  screen, and redrawn when that scale or the display changes, instead of
  keeping its start-up size and being stretched by Explorer (#53).
- `KeyStats.Core`: the recorder no longer grows in memory while the database
  refuses every write. Once the database is faulted, or after an hour of
  continuous refusals, the pending statistics are dropped and counted
  (`StatsDropped`); `Recorder.IsFaulted` tells the agent to reopen it. A
  failed write on lock or sleep erases the clear raw data instead of keeping it
  until the next write, and keystrokes left without a window row are counted in
  `RawDropped` (#23, #33).

- `KeyStats.Core`, `KeyStats.Agent`: a control-pipe reply already computed
  when the server stops is always sent, even when the handler outlasts the
  stop wait; the server then releases the pipe itself (#88). The agent stops
  the pipe without waiting on the end-of-session path, so the 5 s Windows
  grants after `WM_ENDSESSION` go to the capture and analysis threads (#69).
- `KeyStats.Dashboard`: on a day that starts at 1 h because the clock change
  falls at midnight (America/Santiago, Asia/Beirut), the minute-by-minute strip
  of the Activité page has its "1 h" tick at the start of the axis.

- `KeyStats.Core`: Ctrl+Backspace counts its auto-repeats and its presses on
  an unknown buffer (after a click, an arrow key or a window switch) apart
  (day metrics 46 and 47). The Raccourcis page's Ctrl × Retour arr. cell and
  shortcut share of overlaps count real presses only (#312). On the Fautes
  page, the per-press average of Ctrl+Backspace covers known text only, and an
  unknown-buffer press no longer counts as one erased character; `/api/typos`
  gains `deletion.wordUnknown` (#192). Days recorded earlier keep their former
  counts until a recalculation from the raw data.

- `KeyStats.Dashboard`: on a daylight saving change day, the key detail of the
  Clavier page shows wall-clock time. The minute curve spans the 23 or 25 hours
  of the day, its axis labels sit on 0 h, 6 h, 12 h and 18 h, and the hidden
  table names each hour by its wall-clock time, marking the repeated one
  (#268).

- `KeyStats.Core`: "/" and "+" map to their main-block key instead of the
  numpad operator, so the Rythme page's same-finger and alternation counts and
  the neighbour test of the Fautes page use the right finger and key (#228).
- `KeyStats.Core`: a bigram latency setting above 32767 ms no longer lets a
  longer latency wrap around into a short, plausible one (#423).
- `KeyStats.Core`: the live counter's end-of-burst summary shows the gross
  speed with the accuracy, and the net speed below it. Deleting text typed
  before the burst (held Backspace, Ctrl+Backspace) no longer lowers the net
  speed, which could fall to a few wpm after a fast burst.
- `KeyStats.Core`: Caps Lock and Num Lock pressed in an excluded app now toggle
  the tracked lock state, so the next characters typed elsewhere keep the right
  case and numpad meaning.
