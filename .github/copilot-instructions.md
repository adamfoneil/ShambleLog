# Repository instructions

## Core changes

- Changes to `ShambleLog.Core` are allowed. When publishing a new Core package, increment the `Version` in `ShambleLog.Core\ShambleLog.Core.csproj` to an unpublished version appropriate for the change (patch for compatible fixes, minor for compatible features, major for breaking changes). Run the publishing workflow's Release test command against the current sources before publishing.
- When publishing, commit and push the intended Core changes and version to the branch or tag to publish, without including unrelated work. Manually dispatch **Publish ShambleLog.Core** (`.github\workflows\publish-core.yml`) for that revision and check that the workflow succeeds. It uses NuGet trusted publishing; do not publish from a local build or expose credentials.
- The workflow skips duplicate versions, so a successful run alone does not establish that it published the intended build. Verify the version is new before publishing; do not treat an existing package as the new build.
- After publication, wait for the exact version to be listed on NuGet.org and verify it can be restored from NuGet.org without relying on a cached copy. Feed propagation can take time; retry with a bounded wait and report the blocker if the workflow fails, publication cannot be verified, or the package remains unavailable.
- PostgreSQL and RCL should reference the latest published `ShambleLog.Core` package by default. If a pending Core change must be consumed by either project before it is published, temporarily switch that project's package reference to a local Core project reference to build and test the cross-project change. After publishing the needed Core version, switch back to the published package reference and validate the dependent package against it.

## Internal EF Core queries

- Tag EF Core LINQ queries executed by ShambleLog itself with `TagAsShambleLogInternal()` from `ShambleLog.Core` before execution. Use the helper rather than repeating the tag literal, including for queries enumerated indirectly (such as by `RemoveRange`).
- Do not tag application queries merely because they use ShambleLog; `SaveChangesAsync` commands cannot be tagged with this LINQ helper.

## Tests and package publishing

- Do not write tests coupled to UI components or their implementation, including rendered HTML, CSS classes, render trees, UI events, or private component state.
- Test behavior through non-UI APIs and services instead. Keep tests used by NuGet publishing independent of the UI project, browsers, and interactive sessions, and make them reliable on the Linux GitHub Actions runner as well as locally.
- Core publishing requires the tests to pass before the new Core package exists. Tests of the current Core code must use the source project, not require the unpublished package. Check transitive project and package references for older Core binaries compiled against incompatible APIs; do not make Core publication depend on updating downstream packages first.
- When temporarily switching a dependent project's Core package reference to a local project reference for a pending Core change, preserve the intended package dependency metadata and run the publishing workflow's Release test command against the current sources.
- Do not skip, disable, or weaken failing tests merely to make a package publish. Investigate failures and preserve meaningful behavioral coverage.
