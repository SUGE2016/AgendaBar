---
name: agendabar
description: Configure AgendaBar calendar sources, diagnose connections, and feed calendar events from an authorized service into its local JSON adapter.
---

# AgendaBar

Read `docs/AGENT.md` in the project or distribution before configuring a source. Prefer the user's existing calendar connection.

Use `--doctor`, then `--sync` to distinguish local readiness from a successful server read. Use `--configure <local JSON file>` to apply settings. Never put subscription secrets into command-line arguments or logs. Do not copy cache files into a repository.

For calendar tools without a native AgendaBar adapter, write the documented normalized JSON snapshot to a user-owned local file and configure `json-file`. Preserve event IDs, explicit time zones, all-day exclusive end dates and cancellation semantics. Update snapshots atomically. Do not modify the upstream calendar.

Authorization is performed by the user in the provider's UI. For Feishu split-flow follow the official lark-cli skill, show the unchanged URL plus QR, and complete polling only after the user confirms authorization. Do not request broad scopes or expose tokens.
