# Customer admin setup and acceptance

## Set up the test

Follow the [local setup](../README.md#run-locally). The included directory is a simulator. Its Morrow fixture sends a tenant-scoped bearer token to the local portal, and the [walkthrough](walkthrough.md) has the synthetic browser sign-in details. Live Microsoft Entra provisioning is a separate follow-up.

The first release supports this subset of SCIM 2.0 Users under `/scim/v2`.

| Request | Expected response |
| --- | --- |
| `GET /Users?filter=userName eq "…"` | `200` and a SCIM list with zero or one record for the token's organisation. Inactive records remain findable. |
| `GET /Users/{id}` | `200` for the matching resource in that organisation, or `404` if it is absent. |
| `POST /Users` | `201` and a stable portal ID for an active user. A duplicate user name in the same organisation returns `409`. |
| `PATCH /Users/{id}` | A single SCIM PatchOp that replaces `active` with Boolean `false`. The response is `200` with the updated user and the same ID. |

The lab accepts one exact user-name filter and one deactivation operation. It focuses on the join and deactivate flow for individual users. The request shapes follow the [Microsoft SCIM provisioning examples](https://learn.microsoft.com/en-us/entra/identity/app-provisioning/use-scim-to-provision-users-and-groups).

## Accept the change

1. Retry provisioning and confirm the simulator reports the same ID. The browser can sign in once the record is active.
2. Deactivate the record and verify that lookup still returns the same ID and `active: false`.
3. Reload the employee's existing portal page. Confirm the browser lands at sign-in. Reload the other customer’s portal page and confirm access continues.

## Troubleshoot an employee who cannot enter the portal

For example, Avery appears in the simulated Morrow directory but the portal says there is no active access. Run `node scripts/directory.mjs lookup` and check the following.

- **No portal user.** Check the organisation on the directory token and the mapped `userName`. Complete provisioning and look up the record again.
- **User is inactive.** Check the directory deactivation history. A lookup or provisioning retry preserves the inactive record. This demo supports deactivation only.
- **User is active.** Check that the browser sign-in names the same organisation and `userName`. The same user name can occur in both organisations. Use the fixture password for the correct organisation.
