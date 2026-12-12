import { ring } from "./ring";
let carousel;
import "./style.css";
import "./immersion.css";
import {
  createIcons,
  Search,
  Mic,
  Maximize,
  Settings,
  Monitor,
  ChevronDown,
  RefreshCw,
  CircleHelp,
  Mouse,
  Orbit,
  LayoutGrid,
  PanelsTopLeft,
  Hand,
  Bell,
  VideoOff,
  ArrowLeft,
  X,
  Image,
  Blocks,
  FileText,
  Music,
  Film,
  Folder,
  Plus,
  Minus,
  RotateCw,
  Play,
  Pause,
  Volume2,
} from "lucide";
import { types, initSpace } from "./space";
import { camera } from "./hands";
const $ = (s) => document.querySelector(s),
  icons = () =>
    createIcons({
      icons: {
        Search,
        Mic,
        Maximize,
        Settings,
        Monitor,
        ChevronDown,
        RefreshCw,
        CircleHelp,
        Mouse,
        Orbit,
        LayoutGrid,
        PanelsTopLeft,
        Hand,
        Bell,
        VideoOff,
        ArrowLeft,
        X,
        Image,
        Blocks,
        FileText,
        Music,
        Film,
        Folder,
        Plus,
        Minus,
        RotateCw,
        Play,
        Pause,
        Volume2,
      },
    });
const sheet = $("#sheet"),
  body = $("#content"),
  query = $("#query"),
  cursor = $("#cursor");
const samples = [
  ["暮色山湖.svg", "images", "/dusk.svg"],
  ["无限轨道.mp4", "videos", "/orbit.mp4"],
  ["星云计划.md", "docs"],
  ["HoloDesk.lnk", "apps"],
  ["灵感收藏", "other"],
  ...[
    "Studio",
    "Notes",
    "Gallery",
    "Music",
    "Explorer",
    "Paint",
    "Clock",
    "Terminal",
  ].map((n) => [n + ".lnk", "apps"]),
  ...[
    "项目计划.pdf",
    "手势记录.txt",
    "预算.xlsx",
    "灵感笔记.md",
    "交互设计.ppt",
  ].map((n) => [n, "docs"]),
  ...["旅行", "工作", "生活", "归档"].map((n) => [n, "other"]),
  ...[54, 122, 224, 316].map((h, i) => [
    "暮色变奏 " + (i + 1) + ".jpg",
    "images",
    variation(h),
  ]),
  ["脉冲.wav", "audio"],
];
function variation(hue) {
  const c = document.createElement("canvas");
  c.width = 960;
  c.height = 540;
  const g = c.getContext("2d");
  const grad = g.createLinearGradient(0, 0, 0, 540);
  grad.addColorStop(0, "hsl(" + hue + " 54% 24%)");
  grad.addColorStop(1, "hsl(" + (hue + 66) + " 89% 78%)");
  g.fillStyle = grad;
  g.fillRect(0, 0, 960, 540);
  g.fillStyle = "#fff7d6";
  g.beginPath();
  g.arc(200 + hue, 250, 105, 0, Math.PI * 2);
  g.fill();
  for (let j = 0; j < 4; j++) {
    g.fillStyle = "hsl(" + hue + " 45% " + (40 - j * 9) + "%)";
    g.beginPath();
    g.moveTo(0, 540);
    for (let x = 0; x <= 960; x += 5)
      g.lineTo(
        x,
        320 +
          j * 54 +
          Math.sin(x * 0.008 + hue + j) * 55 +
          Math.sin(x * 0.028 + j) * 9,
      );
    g.lineTo(960, 540);
    g.fill();
  }
  return c.toDataURL("image/jpeg", 0.87);
}
function tone() {
  const n = 8000 * 4,
    b = new ArrayBuffer(44 + n),
    v = new DataView(b);
  for (const [i, s] of [
    [0, "RIFF"],
    [8, "WAVEfmt "],
    [36, "data"],
  ])
    for (let j = 0; j < s.length; j++) v.setUint8(i + j, s.charCodeAt(j));
  for (const [i, val] of [
    [4, n + 36],
    [16, 16],
    [20, 65537],
    [24, 8000],
    [28, 8000],
    [32, 524289],
    [40, n],
  ])
    v.setUint32(i, val, true);
  for (let i = 0; i < n; i++)
    v.setUint8(
      44 + i,
      128 +
        60 *
          Math.sin(i * [0.173, 0.259, 0.346, 0.388][Math.floor(i / 8000)]) *
          Math.exp(-(i % 8000) / 2400),
    );
  return URL.createObjectURL(new Blob([b], { type: "audio/wav" }));
}
const demo = samples.map(([Name, Kind, URL]) => ({
  Name,
  Kind,
  URL: Kind === "audio" ? tone() : URL,
}));
let key = location.hash.slice(1) || sessionStorage.keyHD || "",
  files = demo,
  real = false,
  control = false,
  page = "",
  category = "",
  selected,
  zoom = 1,
  angle = 0,
  alerts = [],
  timer,
  stopCam,
  aim,
  spaceZoom = 1;
const layer =
  window.chrome?.webview && new URLSearchParams(location.search).get("layer");
history.replaceState(null, "", location.pathname + location.search);
let idle;
function wake() {
  document.body.classList.remove("quiet");
  clearTimeout(idle);
  idle = setTimeout(() => {
    if (
      !page &&
      document.activeElement.tagName !== "INPUT" &&
      !document.querySelector(
        "header :hover,footer :hover, .tools :hover,.crumb :hover",
      )
    )
      document.body.classList.add("quiet");
  }, 4200);
}
function approach(y) {
  if (y < 130 || y > innerHeight - 110) wake();
}
window.addEventListener("pointermove", (e) => approach(e.clientY));
window.addEventListener("keydown", wake);
window.addEventListener("click", wake, true);
query.onblur = wake;
document
  .querySelectorAll("header,footer,.tools,.crumb")
  .forEach((node) => node.addEventListener("pointerleave", wake));
if (layer) {
  document.body.classList.add("layer");
  window.chrome.webview.addEventListener("message", (e) => {
    if (e.data === "pause") {
      if (stopCam) $("#hand").click();
      document.querySelectorAll("video,audio").forEach((m) => m.pause());
    }
  });
  if (!key) {
    window.chrome.webview.postMessage("ready");
    toast("演示模式 · 左上角可配对主机");
  }
  button($(".status"), "收起", () =>
    window.chrome.webview.postMessage("dismiss"),
  );
  button($(".status"), "退出", () => window.chrome.webview.postMessage("quit"));
}
wake();
const space = initSpace((id) => {
  query.value = "";
  grid(id);
});
function toast(s) {
  $("#toast").textContent = s;
  $("#toast").hidden = false;
  clearTimeout(timer);
  timer = setTimeout(() => ($("#toast").hidden = true), 3500);
}
function note(s) {
  alerts.unshift(new Date().toLocaleTimeString() + " · " + s);
  alerts.length = Math.min(40, alerts.length);
  $("#bell").classList.add("new");
  toast(s);
}
function tick() {
  $("time").textContent = new Date().toTimeString().slice(0, 5);
}
tick();
setInterval(tick, 10000);
async function api(route, data) {
  const r = await fetch("/api/" + route, {
    headers: { Authorization: "Bearer " + key },
    method: data ? "POST" : "GET",
    body: data && JSON.stringify(data),
    signal: AbortSignal.timeout(6000),
  });
  if (!r.ok)
    throw Error(
      r.status === 401
        ? "配对码无效，请重新连接"
        : r.status === 409
          ? "窗口已变化或 Windows 拒绝了操作"
          : "无法访问主机",
    );
  return r.json();
}
function showSpace() {
  space.counts(files);
  $("#total").textContent = files.length + " 个项目";
  $(".crumb strong").textContent = real ? "我的桌面" : "演示桌面";
  $("#online").textContent = real ? "主机在线" : "演示空间";
}
let loading = false;
async function sync(manual = false) {
  if (loading) return;
  if (!key) {
    if (manual) settings();
    return;
  }
  loading = true;
  try {
    const res = await api("desk");
    if (real) {
      const names = new Set(files.map((f) => f.Name)),
        added = res.files.filter((f) => !names.has(f.Name));
      if (added.length)
        note("桌面新增 " + added.length + " 项 · " + added[0].Name);
      if (
        page === "grid" &&
        JSON.stringify(res.files) !== JSON.stringify(files)
      ) {
        files = res.files;
        grid(category);
      }
    }
    files = res.files;
    control = res.control;
    if (layer && !real) {
      window.chrome.webview.postMessage("ready");
      toast(
        layer === "hotkey"
          ? "Ctrl + Alt + 空格 唤出或收起 · Alt + F4 退出"
          : "快捷键被占用 · Esc 退出",
      );
    }
    real = true;
    sessionStorage.keyHD = key;
    showSpace();
    if (manual) {
      home();
      toast("已同步主机桌面");
    }
  } catch (e) {
    $("#online").textContent = "连接中断";
    if (manual || !real) {
      toast(e.message);
      settings();
    }
  } finally {
    loading = false;
  }
}
function active(id) {
  document
    .querySelectorAll("nav button:not(#hand)")
    .forEach((b) => b.classList.toggle("active", b.id === id));
}
function home() {
  wake();
  carousel = null;
  page = "";
  sheet.hidden = true;
  $("#space").classList.remove("dim");
  body.replaceChildren();
  query.value = "";
  query.blur();
  active("home");
  category = "";
  selected = null;
}
function panel(kind, title, compact = false, count = "") {
  wake();
  carousel = null;
  page = kind;
  sheet.hidden = false;
  sheet.classList.toggle("compact", compact);
  $("#space").classList.add("dim");
  $(".heading h2").textContent = title;
  $(".heading small").textContent = count;
  body.replaceChildren();
  body.scrollTop = 0;
  active(kind === "grid" || kind === "preview" ? "list" : kind);
}
function el(tag, parent, text, cls) {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text) e.textContent = text;
  parent.append(e);
  return e;
}
function button(parent, label, click, cls) {
  const b = el("button", parent, label, cls);
  b.onclick = click;
  return b;
}
function settings() {
  panel("settings", "桌面连接", true);
  el(
    "p",
    body,
    "输入 Windows 主机启动时显示的配对码。摄像头测试请使用 localhost 端口映射或受信任的 HTTPS。",
  );
  const input = el("input", body, "", "field");
  input.placeholder = "主机配对码";
  input.type = "password";
  const connect = button(
    body,
    "连接主机",
    () => {
      if (!input.value.trim()) return toast("请输入配对码");
      if (loading) return;
      key = input.value.trim();
      sync(true);
    },
    "primary",
  );
  input.onkeydown = (e) => {
    if (e.key === "Enter") connect.click();
  };
  if (key) button(body, real ? "刷新桌面" : "重新连接", () => sync(true));
  button(body, "使用演示桌面", () => {
    if (loading) return;
    real = control = false;
    key = "";
    delete sessionStorage.keyHD;
    files = demo;
    alerts = [];
    $("#bell").classList.remove("new");
    showSpace();
    home();
  });
}
function grid(id = "") {
  category = id;
  const q = query.value.trim().toLowerCase();
  const matches = files.filter(
    (f) => (!id || f.Kind === id) && f.Name.toLowerCase().includes(q),
  );
  panel(
    "grid",
    q ? "搜索结果" : types.find((t) => t[0] === id)?.[1] || "全部文件",
    false,
    matches.length + " 个项目",
  );
  if (!matches.length) {
    el("p", body, q ? "没有找到匹配的文件" : "这个星云暂时没有文件");
    button(
      body,
      "查看全部文件",
      () => {
        query.value = "";
        grid();
      },
      "primary",
    );
    return;
  }
  function card(g, f) {
    const b = button(
        g,
        "",
        () => preview(f, b.getBoundingClientRect()),
        "card",
      ),
      type = types.find((t) => t[0] === f.Kind);
    b.title = f.Name;
    b.style.setProperty("--ink", type[3]);
    if (f.Kind === "images") {
      const img = el("img", b);
      img.loading = "lazy";
      img.src = f.URL;
    } else el("i", b).dataset.lucide = type[2];
    el("span", b, f.Name);
    return b;
  }
  if (id && !q)
    carousel = ring(
      body,
      matches,
      (g, f) => {
        const b = card(g, f);
        icons();
        return b;
      },
      selected,
    );
  else {
    const g = el("div", body, "", "grid");
    for (const f of matches) card(g, f);
    icons();
  }
}
function preview(f, origin) {
  selected = f;
  zoom = 1;
  angle = 0;
  panel("preview", "文件预览");
  if (!f.URL) {
    el("h3", body, f.Name);
    el(
      "p",
      body,
      f.Time
        ? Math.ceil(f.Size / 1024) +
            " KB · " +
            new Date(f.Time).toLocaleString()
        : "演示项目",
    );
    el("p", body, "当前仅支持图片、视频和音频的内容预览。");
    return;
  }
  const stage = el("div", body, "", "stage"),
    tag = { images: "img", videos: "video", audio: "audio" }[f.Kind];
  const media = el(tag, stage);
  media.src = f.URL;
  const rect = stage.getBoundingClientRect();
  if (origin && tag !== "audio") {
    media.style.animation = "none";
    media.animate(
      [
        {
          transform:
            "translate(" +
            (origin.x + origin.width / 2 - rect.x - rect.width / 2) +
            "px," +
            (origin.y + origin.height / 2 - rect.y - rect.height / 2) +
            "px) scale(.15)",
          opacity: 0.5,
        },
        { transform: "none", opacity: 1 },
      ],
      { duration: 470, easing: "cubic-bezier(.2,.8,.2,1)" },
    );
  }
  media.onerror = () => toast("浏览器无法解码该媒体，或文件已移动");
  const bar = el("div", body, "", "bar");
  if (tag !== "img") {
    media.controls = true;
    media.loop = true;
    media.muted = tag === "video";
    media.playsInline = true;
    media.play().catch(() => toast("点击播放开始预览"));
    button(bar, "播放 / 暂停", () =>
      media.paused
        ? media.play().catch(() => toast("无法播放"))
        : media.pause(),
    );
    if (tag === "video")
      button(bar, "声音", () => (media.muted = !media.muted));
  }
  if (tag !== "audio") {
    button(bar, "−", () => scale(0.8));
    el("small", bar, "100%");
    button(bar, "+", () => scale(1.25));
    button(bar, "旋转", () => {
      angle += 90;
      scale(1);
    });
  }
  $(".heading small").textContent = f.Name;
}
function scale(delta) {
  if (page === "preview" && $(".bar small")) {
    zoom = Math.min(8, Math.max(0.4, zoom * delta));
    $(".stage>*").style.transform =
      "scale(" + zoom + ") rotate(" + angle + "deg)";
    $(".bar small").textContent = Math.round(zoom * 100) + "%";
  } else if (!page) {
    spaceZoom = Math.min(1.15, Math.max(0.72, spaceZoom * delta));
    space.scale(spaceZoom);
  }
}
function back() {
  if (page === "preview") grid(category);
  else home();
}
async function windows() {
  panel("windows", "主机窗口");
  if (!control) {
    el(
      "p",
      body,
      "窗口控制未开启。请在主机使用 HoloDesk.exe -control 启动，随后重新配对。",
    );
    return;
  }
  try {
    const list = await api("windows");
    if (page !== "windows") return;
    if (!list.length) el("p", body, "没有可用的窗口");
    for (const w of list) {
      const row = el("div", body, "", "row");
      el("span", row, w.Title);
      async function act(Action) {
        try {
          await api("windows", { ID: w.ID, Action });
          toast("已发送操作");
        } catch (e) {
          toast(e.message);
        }
        setTimeout(() => {
          if (["windows", "confirm"].includes(page)) windows();
        }, 450);
      }
      button(row, "切换", () => act("focus"));
      button(row, "最小化", () => act("minimize"));
      button(row, "关闭", () => {
        panel("confirm", "确认关闭窗口", true);
        el("p", body, w.Title);
        button(body, "取消", windows);
        button(body, "确认关闭", () => act("close"), "primary");
      });
    }
  } catch (e) {
    toast(e.message);
  }
}
function help() {
  panel("help", "空间操作指南", true);
  for (const s of [
    "点击星云查看文件，拖动旋转星云，滚轮缩放。按 / 搜索，Esc 返回。",
    "开启手势后，食指指向目标，拇指和食指短捏再松开进行选择。持续捏合并左右移动可旋转星云、文件环或媒体，列表中上下拖动可滚动。",
    "指向星云或文件，两手分别捏合并拉开可展开。预览中双手拉开或合拢缩放，收至最小返回。",
    "点麦克风可语音搜索。识别服务由浏览器提供，可能联网处理语音。",
    "点击左上角切换桌面。演示空间含图片、视频和音频样本。",
  ])
    el("p", body, s);
}
function move(x, y, down) {
  aim?.classList.remove("aim");
  cursor.hidden = x == null;
  if (x == null) return;
  approach(y);
  cursor.style.left = x + "px";
  cursor.style.top = y + "px";
  cursor.classList.toggle("down", down);
  aim = document.elementFromPoint(x, y)?.closest("button");
  aim?.classList.add("aim");
  return aim;
}
function stretchBy(delta, target, stretch) {
  if (page === "preview") {
    scale(delta);
    if (zoom <= 0.41 && delta < 1) back();
  } else if (
    stretch > 1.24 &&
    target?.isConnected &&
    ((!page && target.matches(".galaxy")) ||
      (page === "grid" && target.matches(".card")))
  ) {
    target.click();
  } else if (!page && !target) scale(delta);
}
$("#hand").onclick = async () => {
  const b = $("#hand");
  if (stopCam) {
    stopCam();
    stopCam = null;
    move();
    $("aside").hidden = true;
    b.lastChild.textContent = "开启手势";
    b.classList.remove("active");
    $("#cameraState").lastChild.textContent = "摄像头未开启";
    return;
  }
  b.disabled = true;
  b.lastChild.textContent = "加载中…";
  try {
    stopCam = await camera({
      move,
      tap: (t) => t?.click(),
      drag: (x, y) => {
        if (!page) space.rotate(x * 0.014);
        else if (page === "preview") {
          angle += x * 0.4;
          scale(1);
        } else if (carousel) carousel.drag(x);
        else body.scrollTop -= y;
      },
      scale: stretchBy,
      status: (s) => ($("aside small").textContent = s),
    });
    $("aside").hidden = false;
    b.classList.add("active");
    b.lastChild.textContent = "停止手势";
    $("#cameraState").lastChild.textContent = "本地识别中";
  } catch (e) {
    toast(
      e.name === "NotAllowedError"
        ? "请允许摄像头权限"
        : e.name === "NotFoundError"
          ? "未检测到摄像头"
          : e.message,
    );
    b.lastChild.textContent = "开启手势";
  } finally {
    b.disabled = false;
  }
};
$("#voice").onclick = () => {
  const Speech = window.SpeechRecognition || window.webkitSpeechRecognition;
  if (!Speech) return toast("当前浏览器不支持语音识别");
  const start = () => {
    const s = new Speech();
    s.lang = "zh-CN";
    s.onresult = (e) => {
      query.value = e.results[0][0].transcript.replace(/[。！？]$/, "");
      grid();
    };
    s.onerror = () => toast("语音不可用，请检查权限和网络");
    s.onstart = () => toast("请说出文件名…");
    s.start();
  };
  if (sessionStorage.speech) return start();
  panel("voice", "语音搜索", true);
  el(
    "p",
    body,
    "浏览器可能将语音发送给其识别服务。是否开启本次会话的语音搜索？",
  );
  button(
    body,
    "允许并开始",
    () => {
      sessionStorage.speech = "yes";
      home();
      start();
    },
    "primary",
  );
};
$("#bell").onclick = () => {
  panel("bell", "空间通知", true);
  $("#bell").classList.remove("new");
  for (const s of alerts.length
    ? alerts
    : ["暂无新通知。连接主机后会在这里提示新增文件。"])
    el("p", body, s);
};
$("#settings").onclick = $("#switch").onclick = settings;
$("#refresh").onclick = () => (real ? sync(true) : toast("演示桌面已刷新"));
$("#help").onclick = help;
$("#home").onclick = $("#exit").onclick = home;
$("#back").onclick = back;
$("#windows").onclick = windows;
$("#list").onclick = () => {
  query.value = "";
  grid();
};
$("#full").onclick = () =>
  document.fullscreenElement
    ? document.exitFullscreen()
    : document.documentElement
        .requestFullscreen()
        .catch(() => toast("请点击全屏按钮"));
query.oninput = () => grid();
window.onkeydown = (e) => {
  if (e.key === "Escape") {
    if (layer && !page) window.chrome.webview.postMessage("dismiss");
    else back();
  }
  if (carousel && e.key === "ArrowLeft") carousel.step(-1);
  if (carousel && e.key === "ArrowRight") carousel.step(1);
  if (e.key === "/" && e.target.tagName !== "INPUT") {
    e.preventDefault();
    query.focus();
  }
};
window.onwheel = (e) => {
  if (!page || page === "preview") scale(Math.exp(-e.deltaY * 0.001));
};
window.onresize = () => carousel?.draw();
icons();
showSpace();
if (key) sync();
setInterval(() => {
  if (real && !document.hidden) sync();
}, 12000);
