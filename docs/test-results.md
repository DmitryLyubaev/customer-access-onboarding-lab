# Test results

Local verification on 8 December 2026 used .NET SDK 10.0.201 on Windows, PostgreSQL 17.12 in Docker through WSL, and desktop Chromium 156.0.8078.4 through Playwright. The directory was simulated. The requests went to a real local Kestrel listener and the tests used PostgreSQL.

| Suite | Result | Verified behaviour |
| --- | --- | --- |
| xUnit integration | 3 passed | Empty lookup, create and stable ID, lookup by ID, retry, duplicate `409` and exactly one scoped row. Deactivation remains findable, repeated deactivation is safe, and a different organisation cannot read or modify the record. A missing directory token returns `401`. |
| Playwright Chromium | 1 passed | The employee cannot enter before provisioning. After provisioning, their issued cookie opens the portal. Deactivation leaves the original cookie in the browser until its next actual portal request, which redirects to sign-in and clears it. The second organisation still gets `200`. |

Use the [README test commands](../README.md#run-the-checks) to reproduce the checks. GitHub Actions runs both suites in a clean checkout.
