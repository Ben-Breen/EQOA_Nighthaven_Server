# E09 W10 bulk placement, extended movement and News

November 21, 2026, America/Chicago. One isolated Frontiers/PCSX2 run with Ellessar, the [W09 pilot](../interpretations/e09-w09-npc-pilot-20261121.md) placement logic, and five independently authored synthetic NPC rows. The rows cover quest, banker, coachman, merchant and Spirit Master roles. The test uses existing client resources and a disposable card.

## Controlled changes

- **NIGHTHAVEN DECISION, experiment only.** Activate all five validated rows on entity channels 1–5. The placement logic and test offsets carry over from W09. The boundary uses horizontal displacement from the first position report. It is specific to this lab.
- **NIGHTHAVEN DECISION, experiment only.** Replace the HTML-like News body with the same greeting as plain ASCII and CRLF. Retain the existing News route, HTTP status and `text/html` header so this test isolates the body change. The exact 35-byte body produces a 118-byte response. The updater catalog and Changes body are unchanged.
- **Offline qualification.** Package pins, 111 Python checks, 119 harness checks, eight wrapper recovery checks and read-only MySQL readiness passed. Nine loopback HTTP exchanges included six independently checked plain-text News responses with the expected body length, MIME header and response fingerprint.

## Live observations

1. At News, take one F8 screenshot before proceeding to Server Selection. Verify that the screenshot shows the greeting and whether any tags appear. Correlate it with the captured response fingerprint.
2. Enter the world as Ellessar and identify all five actors. Capture the group and any misplaced or overlapping actor. Move far enough to clear the group and return to check that each actor reappears once. Compare visible results with the per-channel state acknowledgments.
3. Continue walking and turning for about one minute through accessible terrain. Record the route scope, position-report duration and displacement, and any interruption. If **Connection Problem Detected** appears, capture the screen and compare it to client/server traffic timing.
4. Close PCSX2 normally and verify capture provenance, restoration and read-only character inventory. Record rendering, movement and News as separate outcomes. World persistence, NPC interactions and behavior are outside this trial.

The [W10 result](../interpretations/e09-w10-news-and-bulk-rendering-20261121.md) records the tag-free News screenshot, concurrent rendering, placement correction and movement limits.
