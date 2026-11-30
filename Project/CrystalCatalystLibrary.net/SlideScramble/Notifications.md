# SlideScramble notifications

| Producer and purpose | Original placement | Revised placement and lifetime | Importance and chirp |
| --- | --- | --- | --- |
| HUD game mode, moves, timer, goal, recording, scramble and solved state | HUD and solved banner | Same, derived from game state | Gameplay state, silent; existing start and victory chimes still apply |
| Footer command shortcut and deferred Session controls warning | Footer | Same, available when there is no transient or active lens placement | Navigation, silent |
| Input and Board slide rejection, grid compatibility | Footer and Session text | Footer for blocked slides and incompatible grids | Warning, silent |
| Portable Lens preset change; unsupported gestures, rules, size and activity blocks | Session text | Footer | Information or warning, silent |
| Portable Lens placement instructions, selected anchor, acceptance and cancellation | Session text | Footer placement instructions while positioning, with spatial lens overlay; brief acceptance and cancellation | Guidance, silent |
| Rules preset and input preference changes; compatibility and activity blocks | Session text and contextual popup previews | Footer for changes and blocks; popup retains previews and help | Information or warning, silent |
| Session operation and primitive positions, mode, recording start/stop and continued prefix | Session panel | Session panel, persistent while relevant | Session context, silent |
| Session save and reversal; busy, unavailable Record/Stop actions, invalid filename, missing session and stale Continue errors | Session text | Footer; Continue confirmation remains a dialog | Confirmation chirp for save/reversal; failures silent |
| Selection list, loading preview, challenge goal and selection failures | Selector popup | Same, while choosing an entry | Guidance or error, silent |
| Selection open failure or refusal; successful board or moves load | Session text | Footer | Confirmation chirp on successful load; failures silent |
| Board Editor tile selection and editing instructions | Board and editor status | Same, throughout editing | Guidance, silent |
| Board Editor entry refusal and challenge save result | Session text and editor status | Footer | Confirmation chirp for save; failures silent |
| Animation preference, operation completion and cancellation or failure | Session text | Footer | Information, warning or error, silent |
| Animation in progress and playback operation | Session text, moving tiles and playback lens | Active animation text and last playback operation in Session; moving tiles and lens on board | Progress, silent |
| Challenge generation, identity fallback, mismatch and exceptions | Session text and HUD | HUD for progress, footer for fallback and failures | Progress, warning or error, silent |
| Generated challenge ready and attached solution | Session text and goal HUD | Persistent solution guidance in Session, short ready message in footer | Information; existing game-start sound, silent footer |
| Clipboard copy result and provider failure | Footer | Footer | Confirmation chirp on copy; failures silent |
| Audio and chirp setting changes | New | Settings shows current values; footer briefly confirms changes | Information, silent |

Footer notifications use a monotonic clock. Information and confirmations last 2.5 seconds, warnings 3.5 seconds, and errors 5 seconds. Warnings and errors take priority over routine feedback while visible. Reposting the same visible notification leaves its lifetime and audio alone. A short audio cooldown also limits successive confirmations. The footer abbreviates long text at the current font size.

Open **Space → Settings** to manage audio. **Audio** defaults to On and is the
master switch for game-start and victory chimes, **Notification Chirp**, and
the two pop settings. **Notification Chirp** marks confirmations, **Operation Sound**
marks committed player and playback moves, and **Scramble Sound** marks moves during
Generate Challenge and Scramble. The three optional cues default to Off. Settings are saved
automatically. See [Settings](SlideScramble.README.md#settings) for locations and reset.

Window command and input handlers post notifications. The footer state owns timing, replacement and audio eligibility. The HUD reads this state and fits text to the available width. Window posts pass eligible confirmations to CrystalOpenAL, which owns the synthesized samples and playback resources. Timing and text fitting could be reused if another Crystal application needs the same behavior.
