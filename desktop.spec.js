import { test, expect } from "@playwright/test";
import { spawn } from "node:child_process";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
test.use({
  channel: "chrome",
  launchOptions: {
    args: [
      "--use-fake-device-for-media-stream",
      "--use-fake-ui-for-media-stream",
      "--enable-unsafe-swiftshader",
    ],
  },
});
let proc, base, key, dir;
test.beforeAll(async () => {
  dir = mkdtempSync(join(tmpdir(), "holodesk-"));
  for (let i = 0; i < 10; i++)
    writeFileSync(join(dir, "文档" + i + ".txt"), "hello");
  proc = spawn(
    "./.local/BrowserPrototype.exe",
    ["-listen", "127.0.0.1:0", "-root", dir, "-control"],
    { windowsHide: true, env: { ...process.env, HOLODESK_KEY_FILE: "" } },
  );
  const output = await new Promise((resolve, reject) => {
    let msg = "";
    proc.once("error", reject);
    proc.once("exit", () => reject(Error("server exited")));
    proc.stdout.on("data", (chunk) => {
      msg += chunk;
      if (msg.includes("Pairing key:") && msg.endsWith("\n")) resolve(msg);
    });
  });
  key = output.match(/Pairing key: (\w+)/)[1];
  base = "http://" + output.match(/127\.0\.0\.1:\d+/)[0];
});
test.afterAll(() => {
  proc?.kill();
  if (dir) rmSync(dir, { recursive: true, force: true });
});
test("demo image, video and local camera model", async ({ page: p }) => {
  await p.goto(base);
  await p.locator("[data-type=images]").click({ force: true });
  await p.locator(".front").click();
  await expect
    .poll(() => p.locator(".stage img").evaluate((img) => img.naturalWidth))
    .toBeGreaterThan(0);
  await p.getByText("+", { exact: true }).click();
  await expect(p.locator(".bar small")).toHaveText("125%");
  await p.locator("#exit").click();
  await p.locator("#query").fill("mp4");
  await p.locator(".card").click();
  await expect
    .poll(() => p.locator(".stage video").evaluate((v) => v.currentTime))
    .toBeGreaterThan(0);
  await p.locator("#home").click();
  await p.locator("#hand").click();
  await expect(p.locator("aside small")).toHaveText("请举起手", {
    timeout: 12000,
  });
  await p.locator("#hand").click();
  await expect(p.locator("aside")).toBeHidden();
});
test("pair, rotate documents, search and enumerate windows", async ({
  page: p,
}) => {
  await p.goto(base);
  await p.locator("#settings").click();
  await p.locator(".field").fill(key);
  await p.locator(".primary").click();
  await expect(p.locator("#total")).toHaveText("10 个项目");
  await p.locator("[data-type=docs]").click({ force: true });
  await p.keyboard.press("ArrowRight");
  await expect(p.locator(".front")).toHaveText("文档1.txt");
  await p.locator("#query").fill("文档9");
  await expect(p.locator(".card")).toHaveCount(1);
  const res = await p.request.get(base + "/api/windows", {
    headers: { Authorization: "Bearer " + key },
  });
  expect(Array.isArray(await res.json())).toBeTruthy();
});

test("file miniatures and edge reveal", async ({ page: p }) => {
  await p.goto(base);
  await expect(p.locator("[data-type=images] .tile img")).toHaveCount(5);
  await p.mouse.move(550, 350);
  await expect(p.locator("body")).toHaveClass(/quiet/, { timeout: 8000 });
  await p.mouse.move(550, 16);
  await expect(p.locator("body")).not.toHaveClass(/quiet/);
});
