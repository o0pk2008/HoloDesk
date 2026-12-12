import { test, expect } from "@playwright/test";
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
test("offline camera stays in practice until explicitly enabled", async ({
  page,
}) => {
  const url = "https://lab.holodesk.invalid/";
  await page.route(url + "**", (route) => {
    const path = new URL(route.request().url()).pathname;
    if (path === "/api/desk") return route.fulfill({ status: 404, body: "" });
    return route.fulfill({
      path: join("bridge", "dist", path === "/" ? "index.html" : path),
    });
  });
  await page.addInitScript(() => {
    window.signals = [];
    window.chrome.webview = {
      postMessage: (m) => window.signals.push(m.kind),
      addEventListener: (type, cb) => {
        if (type === "message") window.receiveArea = cb;
      },
      removeEventListener: () => {},
    };
  });
  const posts = [];
  page.on("request", (req) => {
    if (req.method() === "POST") posts.push(req.postDataJSON().kind);
  });
  await page.goto(url);
  await expect(page.locator("#key")).toHaveCount(0);
  await expect(page.locator("#nodes")).toHaveText("42 个关节");
  await expect(page.locator("#edge-position")).toHaveText("操作区 56% × 44%");
  await page.evaluate(() => window.receiveArea({ data: { area: [.26, .24, .48, .36] } }));
  await expect(page.locator("#edge-position")).toHaveText("操作区 48% × 36%");
  await page.locator("#demo").selectOption("point");
  await expect(page.locator("#edge-point")).toBeVisible();
  await page.locator("#demo").selectOption("twoOpen");
  await page.locator("#goal").selectOption("twoOpen");
  await page.locator("#attempt").click();
  await expect(page.locator("#hits")).toHaveText("1 / 1");
  await page.locator("#demo").selectOption("fist");
  await page.locator("#attempt").click();
  await expect(page.locator("#hits")).toHaveText("1 / 2");
  await page.locator('[data-tab="learn"]').click();
  await page.locator("#demo").selectOption("point");
  await page.locator("#name").fill("指天");
  await page.locator("#record").click();
  await expect(page.locator("#instruction")).toContainText("已保存");
  await page.reload();
  await page.locator('[data-tab="bindings"]').click();
  await page.getByLabel("指天对应的操作").selectOption("back");
  await page.reload();
  await page.locator("#demo").selectOption("point");
  await expect(page.locator("#state")).toContainText("识别完成 · 返回");
  await page.locator("#start").click();
  await expect(page.locator("#state")).toHaveText("请举起手", {
    timeout: 15000,
  });
  await expect(page.locator("#goal")).not.toContainText("指天");
  expect(posts).toEqual([]);
  expect(await page.evaluate(() => window.signals)).toEqual(["ready"]);
  await page.locator("#control").click();
  await expect(page.locator("#live")).toBeVisible();
  await expect
    .poll(() => page.evaluate(() => window.signals.includes("frame")))
    .toBeTruthy();
  await page.locator("#start").click();
  await expect(page.locator("#simulation")).toBeVisible();
  await expect(page.locator("#live")).toBeHidden();
  expect(await page.evaluate(() => window.signals.at(-1))).toBe("pause");
  expect(posts).toEqual([]);
  await page.evaluate(() => {
    navigator.mediaDevices.getUserMedia = async (options) => {
      window.captureOptions = options;
      throw new DOMException("Blocked", "NotAllowedError");
    };
  });
  await page.locator("#control").click();
  await expect(page.locator("#notice")).toContainText("Windows 设置");
  await expect(page.locator("#live")).toBeHidden();
  expect(await page.evaluate(() => window.captureOptions.audio)).toBe(false);
  expect(await page.evaluate(() => window.signals.at(-1))).toBe("cameraError");
  expect(posts).toEqual([]);
});
