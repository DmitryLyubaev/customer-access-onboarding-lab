import { resolve } from "node:path";
import { fileURLToPath } from "node:url";

const users = "/scim/v2/Users";
const userName = "avery@staff.example";
const lookupPath = users + "?" + new URLSearchParams({ filter: `userName eq "${userName}"` });
const userSchema = "urn:ietf:params:scim:schemas:core:2.0:User";
const patchSchema = "urn:ietf:params:scim:api:messages:2.0:PatchOp";

async function send(origin, path, method, body, expectedStatus) {
  const response = await fetch(new URL(path, origin), {
    method,
    headers: {
      authorization: "Bearer morrow-directory-local",
      accept: "application/scim+json",
      ...(body && { "content-type": "application/scim+json" }),
    },
    body: body ? JSON.stringify(body) : undefined,
    redirect: "error",
    signal: AbortSignal.timeout(5_000),
  });
  if (response.status !== expectedStatus) {
    throw new Error(`${method} ${path.split("?")[0]} returned ${response.status}. Expected ${expectedStatus}.`);
  }
  return await response.json();
}

export async function lookup(origin) {
  const list = await send(origin, lookupPath, "GET", undefined, 200);
  if ((list.totalResults !== 0 && list.totalResults !== 1) || list.Resources?.length !== list.totalResults) {
    throw new Error("Expected zero or one matching user from the portal.");
  }
  return list.Resources[0] ?? null;
}

export async function provision(origin) {
  const existing = await lookup(origin);
  if (existing) return { created: false, user: existing };
  const user = await send(origin, users, "POST", {
    schemas: [userSchema], userName, displayName: "Avery Field", active: true,
  }, 201);
  return { created: true, user };
}

export async function deactivate(origin) {
  const existing = await lookup(origin);
  if (!existing) throw new Error("Provision the employee before deactivating them.");
  return await send(origin, users + "/" + encodeURIComponent(existing.id), "PATCH", {
    schemas: [patchSchema], Operations: [{ op: "Replace", path: "active", value: false }],
  }, 200);
}

async function main() {
  const [command, url = "http://127.0.0.1:5091"] = process.argv.slice(2);
  const origin = new URL(url);
  if (origin.protocol !== "http:" || origin.hostname !== "127.0.0.1") {
    throw new Error("Use the fixture with the local lab on http://127.0.0.1.");
  }
  if (command === "provision") {
    const result = await provision(origin);
    console.log(result.created ? "Created the portal user." : "Found the existing portal user.");
    console.log(result.user);
  } else if (command === "deactivate") {
    console.log(await deactivate(origin));
  } else if (command === "lookup") {
    console.log(await lookup(origin) ?? "No matching portal user.");
  } else {
    throw new Error("Usage: node scripts/directory.mjs lookup|provision|deactivate [local-url]");
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => {
    console.error(error.message);
    process.exitCode = 1;
  });
}
