# Contributions

All subsequent changes must be made on a separate branch and submitted via a pull request targeting main. Repository owner @romanilyin alone confirms and merges PRs after review. Direct pushes to main, agent self-approval or merging through the owner's credentials, force-pushes, branch-protection bypass, and releases without explicit owner approval are prohibited. Initial repository publication is the sole bootstrap exception.

Keep commits focused. Run relevant targeted validation; report what was actually tested and distinguish source/math tests from rendered-image or performance acceptance. Preserve upstream attribution and license notices, keep private captures and absolute local machine paths out of commits, do not commit generated binaries unless explicitly authorized.

Push the contributor branch, open a PR, and wait for owner confirmation before merge. Do not approve or merge your own change as an automated agent.


## Cleanup after validation
After verifying a build or test run, remove your own obsolete builds and temporary artifacts if they are no longer needed and are reproducible. Preserve accepted builds, useful logs and reports, unique results, and user files. If uncertain, do not delete; verify ownership, exact paths, provenance and absence of an active owner. Do not follow reparse points or touch other projects. Never bypass a cleanup refusal.
