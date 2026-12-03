# Contributing

Use the SDK version in `global.json` on Windows. Run `test.ps1` before submitting a change. Calendar parser tests use synthetic data and must run without credentials or personal calendar access.

New source adapters implement `ICalendarSource`; include fixtures for time zones, recurrence and cancellation. Keep credentials in the provider's authorization mechanism. Do not commit subscription URLs, private screenshots, cached events or account configuration.

For a release, update `VERSION`, the project version and `docs/releases/vX.Y.Z.md`. A matching `vX.Y.Z` tag triggers the release workflow after tests pass.
