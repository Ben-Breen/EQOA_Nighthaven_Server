# E05-S12R05 — actual service startup and cleanup verified without a guest

Session `E05-S12R05-20261115T030505541Z`, November 14, 2026 (America/Chicago). Following repeated launcher failures, the operator required functional validation before another run command. This qualification used the pinned R05 launcher in `ValidateServices` mode, not a replacement smoke-test implementation.

## Actual execution and result

**CONFIRMED — reference / local runtime.** The actual startup chain completed with host Wi-Fi enabled: emulator non-TAP outbound guard, two TAP-bound UDP endpoints, isolated DNS with its host-originated health query, TAP PktMon capture, and TCP/7000 updater plus TCP/9735 account readiness. The branch before the sole PCSX2 launch site then entered cleanup. `guest_started` remained false; no Play/EULA, guest network exchange, character submission or database mutation was part of this qualification.

Final result: **`SERVICE_READINESS_VERIFIED_NO_GUEST`**, with no session error. HTTP and account reports both record `NO_CLIENT`, zero bytes received/sent and closed listener/client handles. The UDP report records `STOPPED`, zero receives/sends and closed sockets. All restoration flags passed; the host-egress block was removed, original DNS/INI and sources verified, and physical adapter administrative states matched their before snapshot. Wi-Fi was independently observed Up afterward; Ethernet remained disconnected but administratively enabled. The runner did not toggle either physical adapter. These facts do not establish external internet reachability or guest interoperability.

Qualification required the elevated PktMon status check to report idle after stopping the owned capture. A subsequent independent query from the ordinary runner token was denied, so no additional non-elevated PktMon-status verification is claimed. No owned session firewall rules or PCSX2 process were returned by the post-run inspection.

## Preserved evidence

All **67 file references** passed size/SHA-256 checks: eight input and 59 session references, including overlaps. The DNS configuration, logs, card/BIOS working copies and capture remain restricted outside Git. No proprietary game content or credentials are published here.

| Restricted artifact | SHA-256 |
| --- | --- |
| Service qualification | `08d70989d7f212cb3170016b212d4a8849ea8be63710b2a4ebbad6a2faa88603` |
| Pre-guest service readiness | `cfd82c65539966f94d78e9db289d7688c224102afc1f5870ec94d323f3269fd8` |
| HTTP/account closure result | `85a77e2cc24a84a5fcf0077a42bdbc4bd5e6a045559161137d493cd28c2a9a2e` |
| UDP closure result | `347adb8dd5ae941b103cb9ac87e5ce44f8a2b3a4e9bdb77ba8eca68240d512f9` |
| Session result | `2bec32cd8b264735a55e598c38f2c69b1671a80090d7efe7e126dc80548588e3` |

## Scope of acceptance

This verifies the formerly failing service-startup/teardown path under the measured host-online configuration. It is stronger evidence than the earlier unit tests but is not a promise that a guest menu patch, authentication transition or Gnome Monk creation will succeed. The next `Run` uses the same pinned startup and cleanup functions; only then does it boot the guest. That run still needs to verify the mask guard, menu availability and captured nonstandard submission. Saving is disabled for this candidate; naming changes, world entry and global race/class unlock remain separate.

R05 additionally passes 11 mocked tests executing actual shard startup, 103 qualification acceptance/rejection checks, nine host-online prerequisite checks, six DNS race/delegation checks, 119 harness checks and 46 Python tests. The missing shard-helper call was fixed, DNS uses host-online containment, and the legacy assertion is now only a forwarding compatibility alias. Earlier failed bundles and records remain unchanged. No commit or push occurred.
