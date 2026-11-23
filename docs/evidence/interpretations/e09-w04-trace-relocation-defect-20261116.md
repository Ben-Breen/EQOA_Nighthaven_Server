# W04 — trace address relocation defect

November 16, 2026, America/Chicago. Live session `E09-W04-20261117T004651326Z`. **Instrumentation incomplete; initialization stall not located.** Recovery/result review remains pending until normal close.

The initialization candidate was sent and acknowledged again in the helper's live observation. No world-stage trace lines appeared. This absence must not be interpreted as evidence that the client never called the parser or resource functions.

**CONFIRMED — reference, recorded lab metadata:** the observer's module registry eventually contains `003E3D00`, `002A8180`, `00566B00`; its corresponding client-call target is decimal `6787120` (`0x00679030`). The original CLIENT module's named `client_main` export offset is `0x112530`; subtracting it from the recorded entry target yields `0x00566B00`, which agrees with the registry. This cross-check supports the actual runtime CLIENT base, rather than the public analysis image's `0x00BB4980` base. The attempted second PINE observation timed out because the existing observer held the connection; it produced no new module evidence or guest-memory writes.

The W04 logger used fixed addresses derived from `0x00BB4980`. It therefore missed the relocated calls; its signature guards did not make those unexecuted fixed addresses valid. Initial synthetic controls exercised the same fixed-address assumption and failed to catch relocation. This is a diagnostic-tool defect, not evidence of a game/protocol failure or bad coordinates. The stall's parser/resource boundary remains **UNKNOWN**.

## Correction being validated

The private host logger now identifies CLIENT via its loaded SNR/export table and the named `client_main__FPcT0` export, checks the export offset relationship, and relocates the stage targets and resource-call intervals from the actual module base. It retains per-target entry signature guards. It logs the resolved module/main addresses before interpreting stage events. No protocol response or client memory is changed.

The host-only control now also resolves the module at `0x00566B00`, verifies the resulting Msg000D target `0x005827B0`, and passes. A revised actual-emulator synthetic ELF places its module registry/export table and routines at the relocated base and must pass parser/resource call/return checks before another game run. The corrected executable will have a separate filename; the W04 executable remains preserved.

An auxiliary mask-reader script also retained the previous `cardtrace` executable identity and logged a failure after the host filename changed. This does not establish the loading-stall cause. A follow-up bundle must correct **all** identity consumers, including Python helpers, and test them rather than only replacing PowerShell references.

No successful parser/world trace, safe spawn, world readiness or W04 completion is claimed. No second live run, commit or push is authorized by this document alone.
