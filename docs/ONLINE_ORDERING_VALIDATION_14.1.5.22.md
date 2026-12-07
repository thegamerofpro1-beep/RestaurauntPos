# Online ordering validation for v14.1.5.22

Tested on 7 December 2026 against release commit [`51f75a7`](https://github.com/thegamerofpro1-beep/RestaurauntPos/commit/51f75a72e67f3a32f797fd0f652a3efed790e8ba), using the Online Release/x86 build and bundled Node.js 24.23.0. **Automatic KOT dispatch failed desktop integration testing.** The three findings below were open at the time of testing.

| Check | Result |
| --- | --- |
| Existing website and API suite | 10 of 10 passed |
| Additional API regression suite | 6 of 7 passed. A rejected menu update still changed the live menu. |
| Mobile and desktop browser flows | 10 checks passed, covering customer checkout, modifiers, stale-price recovery, E-Receipts and waiter ordering |
| Managed hosting | 19 checks passed, including local orders reaching the SQL inbox, restart persistence and offline ngrok configuration |
| Online Release/x86 build and resource audit | Both passed. The static audit found zero issues across 628 files. |
| Desktop order handling | Failed. The customer inbox, cart return and automatic dispatch cases below reproduced against a generated database. |

## Open findings

1. **High — Customer orders can fail in the desktop inbox and automatic dispatch.** Customer orders carry an empty waiter field. The desktop tries to read it as an object, which raises a JSON exception. In the test, the inbox failed to render and zero of four customer orders reached native KOT or takeaway records. Handle the waiter field as optional in both paths. [Inbox lookup](https://github.com/thegamerofpro1-beep/RestaurauntPos/blob/51f75a72e67f3a32f797fd0f652a3efed790e8ba/src/RestaurantPOS14/RestaurantPOS14/OnlineOrdering/OnlineStore.vb#L80) · [Dispatcher lookup](https://github.com/thegamerofpro1-beep/RestaurauntPos/blob/51f75a72e67f3a32f797fd0f652a3efed790e8ba/src/RestaurantPOS14/RestaurantPOS14/OnlineOrdering/OnlineAutoDispatcher.vb#L86)
2. **High — Saved-order matching can confuse unrelated bills.** SQL interprets the bracketed order marker as a pattern rather than literal text. The native cart test refused to return an unsaved order because it matched a different bill. In a separate waiter test, only two of four orders dispatched. Use literal marker matching in both the inbox and dispatcher. [Inbox matching](https://github.com/thegamerofpro1-beep/RestaurauntPos/blob/51f75a72e67f3a32f797fd0f652a3efed790e8ba/src/RestaurantPOS14/RestaurantPOS14/OnlineOrdering/OnlineStore.vb#L92) · [Dispatcher matching](https://github.com/thegamerofpro1-beep/RestaurauntPos/blob/51f75a72e67f3a32f797fd0f652a3efed790e8ba/src/RestaurantPOS14/RestaurantPOS14/OnlineOrdering/OnlineAutoDispatcher.vb#L112)
3. **Medium — A rejected menu update can change live prices.** The server saves the menu before it finishes validating staff and table data. The regression test received HTTP 400 but the new menu version was already live. Validate the full update before saving it atomically. [Menu publication](https://github.com/thegamerofpro1-beep/RestaurauntPos/blob/51f75a72e67f3a32f797fd0f652a3efed790e8ba/online-ordering/server.mjs#L503)

SQL and browser tests used synthetic data and generated databases based on the original blank schema. Customer records were untouched. Live public ngrok access from another network, physical kitchen printing and deployment on the customer PC remain unverified.
