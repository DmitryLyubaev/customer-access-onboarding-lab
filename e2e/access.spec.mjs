import { spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import { once } from "node:events";
import { resolve } from "node:path";
import { expect, test } from "@playwright/test";
import { deactivate, provision } from "../scripts/directory.mjs";

const labTest = test.extend({
  origin: async ({}, use) => {
    const child = spawn("dotnet", [
      resolve("app/bin/Release/net10.0/AccessLab.dll"),
      "--urls", "http://127.0.0.1:0",
      "--Lab:Schema", "access_browser_" + randomBytes(8).toString("hex"),
    ], { cwd: resolve("app"), windowsHide: true });
    try {
      await use(await listeningAddress(child));
    } finally {
      if (child.pid && child.exitCode === null && child.signalCode === null) {
        const closed = once(child, "close");
        child.kill();
        await closed;
      }
    }
  },
});

function listeningAddress(child) {
  return new Promise((resolveAddress, reject) => {
    let log = "";
    const timer = setTimeout(() => reject(new Error("App startup timed out. " + log)), 15_000);
    child.stderr.on("data", data => { log += data; });
    child.stdout.on("data", data => {
      log += data;
      const url = /Now listening on: (http:\/\/127\.0\.0\.1:\d+)[\r\n]/.exec(log)?.[1];
      if (url) {
        clearTimeout(timer);
        resolveAddress(url);
      }
    });
    child.once("error", error => { clearTimeout(timer); reject(error); });
    child.once("exit", code => { clearTimeout(timer); reject(new Error(`App exited (${code}). ${log}`)); });
  });
}

async function signIn(page, origin, organisation, password) {
  await page.goto(origin + "/SignIn");
  await page.getByLabel("Organisation").selectOption(organisation);
  await page.getByLabel("User name").fill("avery@staff.example");
  await page.getByLabel("Demo password").fill(password);
  await page.getByRole("button", { name: "Sign in" }).click();
}

labTest("provisioning grants access, then deactivation revokes the same session only for its organisation",
  async ({ browser, origin }) => {
    const employeeContext = await browser.newContext();
    const controlContext = await browser.newContext();
    try {
      const employee = await employeeContext.newPage();
      const control = await controlContext.newPage();

      await signIn(control, origin, "clover", "clover-demo-pass");
      await expect(control.getByRole("heading", { name: "Clover Repairs operations" })).toBeVisible();
      await signIn(employee, origin, "morrow", "morrow-demo-pass");
      await expect(employee.getByRole("alert")).toHaveText("No active portal access for this demo sign-in.");
      expect((await employeeContext.cookies()).some(cookie => cookie.name === "AccessLab.Session")).toBe(false);

      const first = await provision(origin);
      const retry = await provision(origin);
      expect(first.created).toBe(true);
      expect(retry).toMatchObject({ created: false, user: { id: first.user.id, active: true } });

      await signIn(employee, origin, "morrow", "morrow-demo-pass");
      await expect(employee.getByRole("heading", { name: "Morrow Dispatch operations" })).toBeVisible();
      const issued = (await employeeContext.cookies()).find(cookie => cookie.name === "AccessLab.Session");
      expect(issued).toBeDefined();
      expect((await deactivate(origin)).active).toBe(false);
      expect((await employeeContext.cookies()).find(cookie => cookie.name === issued.name)?.value).toBe(issued.value);

      const protectedRequest = employee.waitForResponse(response =>
        response.url() === origin + "/Portal" && response.request().isNavigationRequest());
      await employee.reload();
      const denied = await protectedRequest;
      expect(denied.status()).toBe(302);
      expect(denied.headers()["cache-control"]).toContain("no-store");
      await expect(employee).toHaveURL(/\/SignIn(?:\?|$)/i);
      await expect(employee.getByRole("heading", { name: "Morrow Dispatch operations" })).toHaveCount(0);
      expect((await employeeContext.cookies()).some(cookie => cookie.name === "AccessLab.Session")).toBe(false);

      expect((await control.reload())?.status()).toBe(200);
      await expect(control.getByRole("heading", { name: "Clover Repairs operations" })).toBeVisible();
    } finally {
      await employeeContext.close();
      await controlContext.close();
    }
  });
