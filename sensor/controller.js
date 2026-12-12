import "./lab.css";
import logo from "../native/HoloDesk.png";
import { camera, skeleton } from "../src/hands.js";
import { sample } from "./demo.js";
import {
  actions,
  builtins,
  match,
  standard,
  capture,
  gate,
  trial,
  difference,
  stride,
} from "./poses.js";
const $ = (s) => document.querySelector(s),
  all = (s) => document.querySelectorAll(s);
$("#logo").src = logo;
const ctx = $("canvas").getContext("2d");
const limits = { close: 0.30, open: 0.55, rightDelay: 700 };
let area = [0.22, 0.20, 0.56, 0.44];
function setArea(bounds) {
  if (!Array.isArray(bounds) || bounds.length !== 4 || !bounds.every(Number.isFinite)) return;
  area = bounds;
  const box = $("#tracking-area");
  ["left", "top", "width", "height"].forEach((key,i) => {
    box.style[key] = (area[i]*100).toFixed(2)+"%";
  });
}
function showArea(hands) {
  const [left, top, width, height] = area;
  const point = $("#edge-point");
  const tip = hands.length === 1 && hands[0][8];
  point.hidden = !tip;
  let label = "";
  if (tip) {
    // The canvas is mirrored in CSS, the DOM overlay is not.
    const x = Math.max(0, Math.min(1, (1-tip.x-left)/width));
    const y = Math.max(0, Math.min(1, (tip.y-top)/height));
    point.style.left = x*100+"%";
    point.style.top = y*100+"%";
    label = (x===0 ? "左" : x===1 ? "右" : "") + (y===0 ? "上" : y===1 ? "下" : "");
  }
  $("#edge-position").textContent = label ? label + (label.length===2 ? "角" : "边缘") :
    "操作区 "+Math.round(width*100)+"% × "+Math.round(height*100)+"%";
}
let mode = "test",
  running = false,
  stop,
  tracked = false;
let tab = "verify",
  config,
  records = [],
  pending,
  learning,
  recognize = gate(),
  lastFrame = 0,
  rate = 0,
  resetMotion = false,
  messageTime = 0;
const storageKey = () => "holodesk.lab.v1." + (running ? "camera" : "practice");
const poses = () => [...builtins, ...config.custom];
const find = (id) => poses().find((p) => p.id === id);
const action = (p) => {
  const id = config.map[p.id] || p.action;
  return Object.hasOwn(actions, id) ? id : "off";
};
function notify(text = "") {
  $("#notice").hidden = !text;
  $("#notice").textContent = text;
}
function load() {
  config = { map: {}, custom: [], hold: 950, threshold: 80 };
  try {
    const saved = JSON.parse(localStorage.getItem(storageKey()));
    if (
      saved &&
      Array.isArray(saved.custom) &&
      saved.map &&
      saved.custom.every(
        (c) =>
          typeof c.name === "string" &&
          [1, 2].includes(c.count) &&
          Array.isArray(c.vector) &&
          c.vector.length === stride * c.count &&
          c.vector.every(Number.isFinite),
      )
    )
      config = saved;
  } catch {
    notify("无法读取手势配置，已使用默认值");
  }
  records = [];
  pending = learning = null;
  recognize = gate();
  $("#name").value = "";
  $("#sampling").value = 0;
  $("#record").textContent = "开始录入";
  $("#result").textContent = "";
  $("#instruction").textContent = running
    ? "请保持同一姿势约 1 秒，至少采集 12 帧。"
    : "当前为模拟练习。请先选择模拟姿势再录入。真人录入请开启摄像头。";
  $("#disclaimer").textContent = running
    ? "按当前目标统计本次会话。误识别和超时均计入总轮数，平均用时仅计算命中轮次。"
    : "模拟数据只用于练习，不能衡量真人识别准确率。开启摄像头后单独统计。";
  $("#simulation").hidden = running;
  $("#source").textContent = running
    ? "摄像头 · 本机识别"
    : "模拟手 · 非摄像头画面";
  $("#start").textContent = running ? "停止摄像头" : "开启摄像头";
  $("#hold").value = config.hold;
  $("#threshold").value = config.threshold;
  labels();
  render();
}
function save() {
  try {
    localStorage.setItem(storageKey(), JSON.stringify(config));
  } catch {
    notify("无法写入浏览器存储，本次更改仅在当前页面生效");
  }
}
function labels() {
  $("#ms").textContent = config.hold + " ms";
  $("#pct").textContent = config.threshold + "%";
}
function elem(parent, tag, text = "", cls = "") {
  const e = document.createElement(tag);
  e.textContent = text;
  e.className = cls;
  parent.append(e);
  return e;
}
function options(select, list) {
  select.replaceChildren();
  for (const [value, label] of list) select.add(new Option(label, value));
}
options($("#action"), Object.entries(actions));
function render() {
  const goal = $("#goal").value;
  options(
    $("#goal"),
    poses().map((p) => [
      p.id,
      (p.count === 1 ? "单手" : "双手") + "　" + p.name,
    ]),
  );
  if (find(goal)) $("#goal").value = goal;
  $("#mapping").replaceChildren();
  $("#summary").replaceChildren();
  for (const p of poses()) {
    const row = elem($("#mapping"), "div", "", "row"),
      name = elem(row, "span", p.name);
    elem(
      name,
      "small",
      (p.count === 2 ? "双手" : "单手") + (p.vector ? " · 自定义" : " · 内置"),
    );
    const select = elem(row, "select");
    select.setAttribute("aria-label", p.name + "对应的操作");
    options(select, Object.entries(actions));
    select.value = action(p);
    select.onchange = () => {
      config.map[p.id] = select.value;
      save();
      render();
    };
    if (p.vector) {
      const del = elem(row, "button", "删除");
      del.onclick = () => {
        if (!confirm("删除手势「" + p.name + "」？")) return;
        config.custom = config.custom.filter((c) => c.id !== p.id);
        delete config.map[p.id];
        save();
        render();
      };
    }
    const item = elem($("#summary"), "div", "", "row");
    elem(item, "span", p.name);
    elem(item, "span", actions[action(p)]);
  }
  stats();
}
function stats() {
  const rows = records.filter((r) => r.id === $("#goal").value),
    hits = rows.filter((r) => r.type === "hit");
  $("#rate").textContent = rows.length
    ? Math.round((100 * hits.length) / rows.length) + "%"
    : "—";
  $("#hits").textContent = hits.length + " / " + rows.length;
  $("#delay").textContent = hits.length
    ? (hits.reduce((s, r) => s + r.ms, 0) / hits.length / 1000).toFixed(2) + "s"
    : "—";
  $("#history").replaceChildren();
  for (const [i, r] of rows.slice(0, 12).entries()) {
    const line = elem($("#history"), "div", "", "row");
    elem(line, "span", "第 " + (rows.length - i) + " 轮");
    elem(
      line,
      "span",
      r.type === "hit"
        ? "命中"
        : r.type === "timeout"
          ? "超时"
          : "误识别 · " + r.label,
      r.type === "hit" ? "hit" : "miss",
    );
    elem(line, "span", (r.ms / 1000).toFixed(2) + " s");
  }
}
function cancel() {
  if (learning) $("#instruction").textContent = "已取消录入";
  if (pending) $("#result").textContent = "";
  learning = pending = null;
  $("#attempt").textContent = "开始一轮测试";
  $("#goal").disabled = false;
  $("#reset").disabled = false;
  $("#record").textContent = "开始录入";
  $("#name").disabled = $("#quantity").disabled = $("#action").disabled = false;
  recognize = gate();
  resetMotion = true;
}
function show(tabName) {
  cancel();
  tab = tabName;
  all("article").forEach((a) => (a.hidden = a.id !== tab));
  all("nav button").forEach((b) =>
    b.classList.toggle("active", b.dataset.tab === tab),
  );
  $("nav").hidden = tab === "live";
}
all("nav button").forEach((b) => (b.onclick = () => show(b.dataset.tab)));
$("#goal").onchange = () => {
  $("#result").textContent = "";
  stats();
};
$("#reset").onclick = () => {
  records = records.filter((r) => r.id !== $("#goal").value);
  $("#result").textContent = "";
  stats();
};
$("#attempt").onclick = () => {
  if (pending) {
    cancel();
    return;
  }
  const start = performance.now(),
    id = $("#goal").value;
  pending = { start, id, check: trial(id, start) };
  recognize = gate();
  $("#goal").disabled = $("#reset").disabled = true;
  $("#attempt").textContent = "取消本轮";
};
function testResult(actual, now) {
  if (!pending) return;
  const r = pending.check(actual, now);
  if (!r) {
    $("#result").textContent =
      "请做出「" +
      find(pending.id).name +
      "」 · 剩余 " +
      Math.max(0, (5000 - now + pending.start) / 1000).toFixed(1) +
      " 秒";
    return;
  }
  const label = find(actual)?.name;
  records.unshift({ ...r, id: pending.id, label });
  pending = null;
  $("#attempt").textContent = "开始一轮测试";
  $("#goal").disabled = $("#reset").disabled = false;
  $("#result").textContent =
    r.type === "hit"
      ? "命中 · " + label
      : r.type === "timeout"
        ? "超时 · 未检测到稳定手势"
        : "误识别为「" + label + "」";
  stats();
}
$("#record").onclick = () => {
  if (learning) {
    cancel();
    return;
  }
  const name = $("#name").value.trim(),
    count = Number($("#quantity").value);
  if (!name || poses().some((p) => p.name === name)) {
    $("#instruction").textContent = "请填写一个未使用的名称";
    return;
  }
  if (config.custom.length >= 30) {
    $("#instruction").textContent = "已达 30 个模板，请先删除不需要的手势";
    return;
  }
  learning = {
    name,
    count,
    action: $("#action").value,
    start: performance.now(),
    take: capture(count),
  };
  $("#name").disabled = $("#quantity").disabled = $("#action").disabled = true;
  $("#record").textContent = "取消录入";
  $("#sampling").value = 0;
};
function record(hands, now) {
  if (!learning) return;
  const { progress, vector } = learning.take(hands, now);
  $("#sampling").value = progress;
  $("#instruction").textContent = progress
    ? "采集中，请保持不动 · " + Math.round(progress * 100) + "%"
    : "等待稳定的" + (learning.count === 1 ? "单手" : "双手") + "姿势…";
  if (!vector) return;
  const duplicate = config.custom.find(
    (c) => difference(c.vector, vector) < 0.105,
  );
  const overlap = find(standard(hands));
  const { name, count, action } = learning;
  cancel();
  if (duplicate) {
    $("#instruction").textContent =
      "与「" + duplicate.name + "」过于相似，请换一个姿势";
    return;
  }
  const id = crypto.randomUUID?.() || "custom" + Date.now();
  config.custom.push({ name, count, action, id, vector });
  save();
  render();
  $("#goal").value = id;
  stats();
  $("#name").value = "";
  $("#instruction").textContent =
    "已保存「" +
    name +
    "」。" +
    (overlap ? "此姿势与「" + overlap.name + "」重叠，优先匹配新手势。" : "") +
    "可切到「识别测试」验证。";
}
for (const key of ["hold", "threshold"])
  $("#" + key).oninput = (e) => {
    config[key] = Number(e.target.value);
    labels();
    save();
  };
$("#defaults").onclick = () => {
  config.map = {};
  config.hold = 950;
  config.threshold = 80;
  $("#hold").value = 950;
  $("#threshold").value = 80;
  save();
  labels();
  render();
};
function frame(hands, now) {
  if (mode !== "live") showArea(hands);
  const m = match(hands, config.custom, config.threshold),
    p = find(m.id);
  const result = recognize(m.id, now, config.hold);
  $("#count").textContent = hands.length + " 只手";
  $("#nodes").textContent = hands.length * 21 + " 个关节";
  if (running && now > lastFrame) {
    rate = rate * 0.86 + 140 / (now - lastFrame);
  }
  lastFrame = now;
  $("#fps").textContent = running ? Math.round(rate) + " FPS" : "模拟练习";
  $("#recognized").textContent =
    p?.name ||
    (m.ambiguous ? "手势过于相似" : hands.length ? "未匹配" : "等待手势");
  $("#measure").textContent = p?.vector ? "模板相似度" : "保持进度";
  $("#score").textContent =
    (p?.vector ? m.score : Math.round(100 * result.progress)) + "%";
  $("#progress").value = result.progress;
  $("#state").textContent = !hands.length
    ? "请举起手"
    : p
      ? (result.latched ? "识别完成 · " : "保持姿势 · ") + actions[action(p)]
      : "调整姿势或移开双手";
  if (learning) record(hands, now);
  if (result.fire) testResult(p.id, now);
  if (mode === "live" && running) {
    post({
      kind: "frame",
      aspect: ctx.canvas.width / ctx.canvas.height,
      points: hands.map((h) => h.flatMap(({ x, y }) => [1 - x, y])),
      block: !!p?.vector && action(p) !== "off",
      action: result.fire ? action(p) : "off",
    });
    return false;
  }
  if (resetMotion || p?.vector) {
    resetMotion = false;
    $("#motion").textContent = "";
    return false;
  }
  return true;
}
setInterval(() => {
  const now = performance.now();
  if (!running) {
    const hands = $("#demo").value === "none" ? [] : sample($("#demo").value);
    skeleton(ctx, hands);
    frame(hands, now);
  }
  testResult(null, now);
  if (learning && now - learning.start > 15000) {
    cancel();
    $("#instruction").textContent =
      "录入超时，请检查手的数量和画面，保持姿势后重试";
  }
}, 60);

function post(message) {
  window.chrome?.webview?.postMessage(message);
}
function switchMode(next) {
  if (mode === "live" && next !== "live") post({ kind: "pause" });
  mode = next;
  $("#test").classList.toggle("active", mode === "test");
  $("#control").classList.toggle("active", mode === "live");
  $("#control").textContent = mode === "live" ? "控制中" : "开始控制本机";
  show(mode === "live" ? "live" : "verify");
}
$("#test").onclick = $("#disconnect").onclick = () => switchMode("test");
$("#control").onclick = async () => {
  if (mode === "live") return;
  if (!window.chrome?.webview)
    return notify("请从 HoloDesk 托盘打开手势实验室");
  if (!running) await startCamera();
  if (!running) return;
  notify();
  switchMode("live");
  post({ kind: "start" });
};
window.chrome?.webview?.addEventListener("message", (e) => {
  if (e.data?.area) setArea(e.data.area);
  if (Number.isFinite(e.data?.close) && Number.isFinite(e.data?.open)) {
    limits.close = e.data.close;
    limits.open = e.data.open;
    if (Number.isFinite(e.data.rightDelay)) limits.rightDelay = e.data.rightDelay;
  }
  if (e.data === "pause") switchMode("test");
  if (e.data === "stop") shutdown();
  if (e.data === "start") $("#control").click();
});
function shutdown(msg = "") {
  stop?.();
  stop = null;
  switchMode("test");
  running = false;
  load();
  $("#motion").textContent = "";
  ctx.canvas.width = 960;
  ctx.canvas.height = 720;
  notify(msg);
  if (msg) post({ kind: "cameraError", message: msg });
}
async function startCamera() {
  if ($("#start").disabled) return;
  $("#start").disabled = true;
  $("#start").textContent = "正在加载…";
  notify();
  try {
    stop = await camera({
      limits,
      observe: frame,
      ended: shutdown,
      move: (x, y) => {
        if (x == null) {
          if (tracked) $("#motion").textContent = "";
          tracked = false;
          return;
        }
        tracked = true;
        const point = [x / innerWidth, y / innerHeight];

        return point;
      },
      tap: (t, right) => {
        if (t) {
          $("#motion").textContent = right ? "右键点击" : "左键点击";
          messageTime = performance.now();
        }
      },
      drag: () => {},
      scale: () => {},
      status: (s) => {
        if (performance.now() - messageTime > 700)
          $("#motion").textContent = s === "请举起手" ? "" : s;
      },
    });
    cancel();
    running = true;
    rate = 0;
    load();
  } catch (e) {
    shutdown(
      {
        NotFoundError: "未检测到摄像头，请连接设备后重试。",
        NotAllowedError: "请在 Windows 设置 → 隐私和安全性 → 摄像头中允许桌面应用访问摄像头。",
        NotReadableError: "摄像头被占用，请关闭其他采集程序",
      }[e.name] || e.message,
    );
  } finally {
    $("#start").disabled = false;
  }
}
$("#start").onclick = () => (running ? shutdown() : startCamera());

$("#bones").onchange = (e) =>
  (ctx.canvas.style.visibility = e.target.checked ? "visible" : "hidden");
$("#image").onchange = (e) =>
  ($("video").style.visibility = e.target.checked ? "visible" : "hidden");
load();
post({ kind: "ready" });
