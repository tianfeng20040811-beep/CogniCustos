# Weekly Update — 25 November to 2 December 2026

**Product:** CogniCustos — a local-first AI study assistant (Windows x64)
**Scope of this report:** everything merged between `ver1.0.0_261201` (30 Nov) and `ver1.0.10_261201` (2 Dec)

---

## 1. At a glance

| Metric | Value |
|---|---|
| Commits | 74 (including 5 merged pull requests) |
| Change size | 321 files, +50,173 / −2,563 lines |
| Releases | 11 runnable builds, `1.0.0` → `1.0.10` |
| Self-test assertions | 227 → 251 |
| UI tests | 172 → 202 |
| Busiest day | 29 Nov — 24 commits |

Three tracks ran in parallel: portal reading and data storage; the knowledge base, AI notes and the study plan; UI refactoring, releases and review.

The week's goal was to move the project from "it runs" to "it can be demonstrated and handed over". The result is a runnable build almost every day, each with a package and release notes, so rolling back is cheap.

---

## 2. Six threads

### 2.1 Portal reading

This is the largest piece of the week.

- The student signs in to the university portal once, in an embedded WebView2 window. The session is encrypted on disk with DPAPI and reused on the next start.
- Crawling is read-only and issues GET requests only. Each hop carries only the cookies of its own host — a per-hop allow-list rather than one global cookie jar.
- The Moodle calendar and assignment pages are parsed into **one confirmation card per change**: a new deadline, a rescheduled one, one that disappeared, and course material.
- Confirming a card writes the task and the calendar entry in one transaction. When the portal reschedules an event, the old row is **archived, not deleted** — a source that changes its mind must not erase the user's history.
- A material card downloads the file, extracts its text page by page, and adds it to the knowledge base with a source link, so later answers can cite it.

### 2.2 AI notes (UC11)

Every assistant request leaves a record: the question, the sources, the proposal, the answer and the model that produced it. Anything the AI wrote is marked as unchecked until the user confirms it, and a guidance box lets the user correct the assistant directly.

### 2.3 Study plan (UC09, first step)

The back end places study blocks in free time before each deadline; the page shows them on a one-week time grid with demo data. This is deliberately a first step — automatic replanning is not part of it.

### 2.4 Knowledge base

Materials are imported page by page, answers cite their sources, and follow-up questions keep the conversation context. We also ran an adversarial review of the import and search paths and fixed what it found.

### 2.5 Data and settings

This is the invisible engineering that makes the rest safe to ship.

- The data folder is fixed at `%LOCALAPPDATA%\CogniCustos` and no longer travels with the executable.
- Existing data is migrated automatically, including a previous version's folder found next to the program.
- `settings.json` carries a schema version, keeps unknown fields, and backs a broken file up as `settings.broken-*.json` instead of silently resetting.
- The data folder can be moved to another drive: enter a path, the app copies the data, and the change takes effect on the next start.
- The database schema went from version 10 to 12; an older file upgrades itself when it opens.

### 2.6 Models and updates

- Local models are chosen by size first — 0.5B, 1.5B, 3B or 7B — with a recommendation based on the machine's available memory. Nothing downloads until a size is picked.
- The interface language is now part of the settings: choose English once and it stays English on the next start.
- The settings page can check GitHub for a newer release and unpack it into `updates\`. The running program is deliberately **not** replaced: swapping a live executable on Windows needs a rename, a restart and a rollback path, which is a separate, riskier step.

---

## 3. Bugs fixed

| Problem | Fix |
|---|---|
| Confirming a material card froze the window | The download and the parse ran on the UI thread; they now run in the background with a 90-second timeout, and an HTML response is reported as an expired session |
| Unzipping into a new folder appeared to lose the data | The migration also scans a previous version's folder beside the program |
| Settings had no version, so any parse error silently reset them | Schema version, a migration chain, and a backup of the broken file |
| The pending list did not refresh after a portal scan | The board is reloaded after the scan |
| Four portal change types had no rendering rule | All four confirmation sentences and cards were added |
| A configured cloud model was reported as missing | Fixed the probe that decided whether a model is configured |
| UI strings were hard-coded in code | Every visible string goes through the language resources, and answers follow the chosen language |
| A date-sensitive test failed just after midnight | The test now accepts either "today" or "yesterday" |

---

## 4. Engineering

- Eleven runnable builds, each with a package and release notes.
- Pull requests #1–#5 are merged; `main` now holds the complete latest code. That merge touched 312 files, and the build and all tests were re-run afterwards.
- The front-page README still advertised LanceDB, Semantic Kernel, Avalonia 11 and a macOS/Linux build. It now matches the code: SQLite full-text search, an in-house orchestrator, Avalonia 12, and Windows x64 only.
- New documents: `docs/PORTAL-WEB.md` (portal reading design), `UPGRADE-PATH.md` (what survives an update), `ANDROID-PORT.md` (a long-term assessment, not scheduled), and `DEMO-GUIDE.md`.

---

## 5. Suggested demo flow (five minutes)

1. **Numbers** (30 s): 74 commits, 11 builds, self-tests from 227 to 251.
2. **Portal** (2 min): scan, open one card, confirm, show the calendar entry.
3. **Data folder and update check** (1 min): where the data lives, and that an update never touches it.
4. **One bug story plus the test numbers** (1 min).
5. **Close** (30 s): eleven builds, data survives updates, and the AI cannot write without approval.

---

## 6. Likely questions

**Who did what?**
Three parallel tracks. Portal reading, data and settings, models and updates were one; the knowledge base, AI notes and study plan another; the UI refactor, releases and review the third.

**Why a release almost every day?**
Small changes are cheap to review and cheap to roll back. Data is separate from the program, so an upgrade does not touch the database.

**Can the data be lost?**
The data lives in its own folder, the schema migrates forward on startup, and old rows are archived rather than deleted.

**Can the AI write on its own?**
No. Every write goes through the approval gate, and the gate only runs after the user confirms. The card shows exactly what will be written before that.

---

## 7. One story worth telling

A user reported that confirming a material card froze the window. The download ran on the UI thread, so the window stopped painting until the file was fetched. We moved the work to the background with a 90-second timeout, added a check for the case where the response is a login page rather than a file, changed the UI tests to wait for the asynchronous confirmation, and shipped 1.0.7 the same day.

It is a small bug, but it shows the whole loop: report, locate, fix, add a regression test, release.

---

## 8. Before the demo

- The app starts and the window title shows the data folder under `%LOCALAPPDATA%`.
- The portal has been signed in to at least once.
- The network is available (scanning and the update check both need it).
- Notifications are off and the window is at least 1280×720.
- If the "confirm writes to the database" moment should be shown, one pending card is left untouched beforehand.
