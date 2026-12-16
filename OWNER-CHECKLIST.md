# Owner checklist: publishing ExponentialCMS.Client to nuget.org

What only the owner can do; the repository and its workflows are ready. Done items are marked.

## nuget.org (trusted publishing, no API key)

1. [x] nuget.org account `ExponentialCMS` (https://www.nuget.org/profiles/ExponentialCMS).
2. [x] Trusted publishing policy "Exponential" on that account: owner `ExponentialCMS`, repository owner `se7enxweb`,
   repository `exponentialcms-client-dotnet`, workflow file `publish.yml`, no environment.
   - The workflow (`.github/workflows/publish.yml`) has `permissions: id-token: write`, runs only on a pushed tag
     `v<version>`, takes a short-lived key with `NuGet/login@v1` (`user: ExponentialCMS`) and runs
     `dotnet nuget push`. No `NUGET_API_KEY` secret exists or is needed.
   - If the workflow file is ever renamed, or a GitHub environment is added, the policy has to be changed to match,
     or the push is refused.
   - A policy created before the first push is temporary until a package was pushed through it; nuget.org then binds
     it to the repository and owner ids. Check it stays "Active" in Account settings, Trusted Publishing.
3. [ ] Reserve the ID prefix `ExponentialCMS.` (so only this account can push `ExponentialCMS.*` packages, shown with
   the verified checkmark): ask through https://www.nuget.org/policies/Contact or account@nuget.org, from the account's
   address, naming the prefix and the account, per https://learn.microsoft.com/nuget/nuget-org/id-prefix-reservation.
4. [ ] Optional: add a second owner (an organization `exponentialcms` or a second person) to the package after the
   first push, so it does not depend on one sign-in. Turn on two-factor authentication for every owner.

## Release

1. Choose the version from what is published, never from memory:
   `git fetch --tags && git tag -l 'v*' --sort=version:refname | tail -5`, `gh release list`, and the versions on
   https://www.nuget.org/packages/ExponentialCMS.Client. The last position counts on (0.0.9, 0.0.10).
2. Set `VERSION`, add the `## <version>` section to `CHANGELOG.md`, commit to `main`, wait for green CI.
3. Push the tag `v<version>`. The Publish workflow checks that the tag is on `main` and equals `VERSION`, builds, tests,
   packs, creates the GitHub release with the `.nupkg` and `.snupkg`, and pushes to nuget.org.
4. A published version is permanent: never delete or move a tag, never replace a release asset, never unlist to "fix"
   one. A mistake is fixed by the next version.

## PowerShell Gallery

The module ExponentialCMS lives in https://github.com/se7enxweb/exponentialcms-powershell and has its own checklist
there (the Gallery has no trusted publishing; it uses an API key secret).
