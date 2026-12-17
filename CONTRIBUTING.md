# Contributing

Pull requests are welcome at https://github.com/se7enxweb/exponentialcms-client-dotnet.

- **Generated code is not edited by hand.** `src/ExponentialCMS.Client/Generated` is written by
  `scripts/generate.py` from `schema/exponential-extended.openapi.json` (`CONTRACT=core|extended`, default extended); change the script (or the contract, in the
  kernel) and run it again. CI fails when the committed files differ from what the contract generates.
- **Tests are part of the change.** A fix comes with a test that fails without it (`tests/ExponentialCMS.Client.Tests`,
  against a stub handler or `tests/mock_server.py`).
- **Every public member has XML documentation**; the build treats a missing one as an error.
- **No reflection-based serialization**: new types go into `ExponentialJsonContext` (the generator does it for the
  contract's types), so the library stays safe to trim and to compile with Native AOT.
- **netstandard2.0 stays**: use only APIs that exist there, or guard them with `#if NET`.
- **CHANGELOG.md:** add a line under `## Unreleased`, starting with `Added:`, `Updated:`, `Removed:` or `Renamed:`.
- **Commit messages** start with the same prefixes and say what changed and why.
- **Style:** American English, and the product name Exponential.

## License of contributions

Contributions are accepted under the same three licenses as the project: MIT OR LGPL-2.1-or-later OR
GPL-2.0-or-later (see [LICENSING.md](LICENSING.md)). By opening a pull request you agree that your contribution may be
used under any of them.
