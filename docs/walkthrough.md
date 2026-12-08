# Two-minute walkthrough

Start the [local app](../README.md#run-locally) before the demo. Use two separate browser sessions. Open [Sign in](http://127.0.0.1:5091/SignIn) in a regular window for Morrow and a private window for Clover. A fresh demo database starts with Clover provisioned and no Morrow record.

| Time | Show | Expected result |
| --- | --- | --- |
| 0:00 | Sign in as Clover Repairs with `avery@staff.example` and `clover-demo-pass`. In the other window try Morrow Dispatch with the same user name and `morrow-demo-pass`. | Clover opens its operations page. Morrow reports no active portal access. |
| 0:30 | Run `node scripts/directory.mjs provision` twice from the checkout root. | The first request creates the user. The retry finds the same portal user ID. |
| 0:55 | Sign in again as Morrow and leave that page open. | Morrow's operations page shows **Access active**. |
| 1:15 | Run `node scripts/directory.mjs deactivate`. Reload the Morrow page in the same window. | The simulator reports `active: false`. Reload redirects to sign-in. |
| 1:35 | Reload the Clover page in its original window. | Clover's operations page still opens. |

To reset the walkthrough, stop the app and run `docker compose down --volumes`. If Docker runs in WSL, use `wsl.exe docker compose down --volumes` from PowerShell. This removes the disposable lab database. Follow the [local setup](../README.md#run-locally) to start again.
