# Character naming — static findings and later experiment

Recorded November 14, 2026. No naming patch, new live test, database migration or production policy is implemented here. Keep the first Gnome Monk unlock separate from changes to naming behavior.

## Existing client evidence

**CONFIRMED — reference.** At public analysis revision `e803a6abd9b038c758603dc0f236561906d5530b`, [VIWndCharCreateName](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viwndcharcreatename.cpp) configures `SetMaxLength(13)`. Its validation rejects fewer than four characters and characters outside ASCII A–Z/a–z, then calls `CapitalizeName`. The exact capitalization transformation was not inspected in this pass.

The matching [VIWndEdit](https://github.com/DabDavis/eqoa-decomp/blob/e803a6abd9b038c758603dc0f236561906d5530b/modules/client/src/viwndedit.cpp) allocates 13 text slots, accepts insertion only when cursor plus one is below that bound, and preserves a final NUL. This establishes a source-derived manual entry maximum of **12 characters**. These static findings have not been promoted to a newly observed client/protocol limit.

`BeefcakeSupreme` is 15 ASCII characters and exceeds that unchanged input form. The existing lab summary serializer's separate 23-byte bound does not override the UI or prove that longer labels fit every screen. A shorter ordinary letter-only name should be used for the first race/class unlock control.

## Operator-requested experimental policy

**NIGHTHAVEN DECISION — requested research scope.** Preserve chosen letter capitalization and investigate allowing ASCII letters, digits 0–9, hyphen and underscore. Other symbols and whitespace are excluded from this requested scope. This requires examining client entry/filtering/capitalization and review/submission paths, as well as independent server validation, persistence and display. A server-only change cannot make a locally rejected string enterable.

**NIGHTHAVEN DECISION — operator clarification, November 14.** Target a maximum of **15 ASCII characters**, enough for `BeefcakeSupreme`. Preserve entered capitalization for display, but treat names differing only by letter case as the same name for uniqueness. Thus `BeefcakeSupreme` and `beefcakesupreme` must not be accepted as distinct names within the eventual uniqueness scope. These are experimental requirements, not implemented or runtime-verified behavior.

Name-uniqueness scope, minimum length, leading/trailing or repeated separators, and first-character restrictions remain unresolved. The current lab's nonunique, binary name index does not enforce the selected case-insensitive uniqueness requirement; storage/index and application behavior require review before implementation. No production backend or schema is selected by this experiment.

Acceptance should distinguish entered text, normalized/reviewed text, wire bytes, stored display value, identity/duplicate comparison and returned list value. Verify longer text in creation, review and selection UI; test each allowed symbol, rejected characters, boundaries and repeated submissions; verify cold-start reload and the selected uniqueness policy. Keep a standard rollback. Record untested screens and world/nameplate rendering as UNKNOWN.

Include 15-character acceptance, 16-character rejection, exact display-case preservation through save/reload, and case-only duplicate rejection. Merely preventing a duplicate in the UI is insufficient: verify the server/persistence boundary also enforces the chosen uniqueness scope, including competing submissions, before declaring that requirement complete.

## Random-name generator — deferred test

The operator also requested later testing of the random-name function. Determine whether generation is local or requires an exchange; capture the action, any request/response and populated field. Check compatibility with the chosen naming/uniqueness policy, then client-driven creation and reload of one generated name. Output structure, distribution, dependencies, collisions and original content provenance remain UNKNOWN; do not import proprietary name lists merely to reproduce output.

The later [S13 review](../interpretations/e05-s13-short-master-header-20261115.md) captures opcode `0x0012`, which the reference labels RandomName, bundled with a keepalive. This is a request-side lead only: exact UI action, application fields, required response and accepted populated name remain unverified. The transport receipt repair does not implement a generator or prove its response contract. Keep this separate from manual-name creation/save tests.
