import { populate, pose } from "./miniatures";
import * as T from "three";

export const types = [
  ["images", "图片", "image", "#bc86ff", 0.188, 0.28, 0.97, -0.33],
  ["apps", "应用", "blocks", "#50dfff", 0.5, 0.325, 1.34, 0.23],
  ["docs", "文档", "file-text", "#ffba61", 0.809, 0.26, 0.94, -0.26],
  ["audio", "音频", "music", "#43f5c0", 0.246, 0.695, 0.8, 0.29],
  ["videos", "视频", "film", "#ff79b9", 0.548, 0.772, 0.89, -0.23],
  ["other", "其他", "folder", "#749aff", 0.837, 0.655, 0.78, 0.39],
];
let seed = 313;
const rand = () =>
  (seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296;
const tau = Math.PI * 2;
function cloud() {
  const c = document.createElement("canvas");
  c.width = c.height = 128;
  const g = c.getContext("2d"),
    a = g.createRadialGradient(64, 64, 0, 64, 64, 64);
  for (const [p, o] of [
    [0, 1],
    [0.09, 0.85],
    [0.22, 0.53],
    [0.5, 0.17],
    [1, 0],
  ])
    a.addColorStop(p, "rgba(255,255,255," + o + ")");
  g.fillStyle = a;
  g.fillRect(0, 0, 128, 128);
  return new T.CanvasTexture(c);
}
function starfield() {
  const c = document.querySelector("#stars"),
    g = c.getContext("2d");
  c.width = 2048;
  c.height = 1280;
  g.globalCompositeOperation = "source-over";
  for (let i = 0; i < 2600; i++) {
    const x = rand() * 2048,
      y =
        790 -
        x * 0.21 +
        Math.sin(x * 0.005) * 90 +
        (rand() + rand() + rand() - 1.5) * 370,
      r = rand() * 100 + 20;
    const a = g.createRadialGradient(x, y, 0, x, y, r);
    a.addColorStop(0, i % 3 ? "rgba(23,64,128,.033)" : "rgba(82,34,155,.033)");
    a.addColorStop(1, "transparent");
    g.fillStyle = a;
    g.fillRect(x - r, y - r, r * 2, r * 2);
  }
  for (let i = 0; i < 4600; i++) {
    const x = rand() * 2048,
      y = rand() * 1280,
      r = rand() ** 6 * 1.6 + 0.4;
    g.fillStyle = "rgba(176,213,255," + (rand() * 0.65 + 0.13) + ")";
    g.fillRect(x, y, r, r);
    if (i % 43 === 0) {
      g.shadowBlur = 8;
      g.shadowColor = "#5cbaff";
      g.fillRect(x - 3, y, 7, 1);
      g.fillRect(x, y - 3, 1, 7);
      g.shadowBlur = 0;
    }
  }
}
export function initSpace(open) {
  starfield();
  const area = document.querySelector("#space"),
    canvas = document.querySelector("#galaxies");
  const context = canvas.getContext("webgl2", { alpha: true, antialias: true });
  const renderer =
    context &&
    new T.WebGLRenderer({ canvas, context, alpha: true, antialias: true });
  const scene = new T.Scene(),
    cam = new T.PerspectiveCamera(45, 1, 1, 5000);
  const texture = cloud();
  const groups = types.map(
    ([id, label, icon, color, x, y, s, angle], index) => {
      const btn = document.createElement("button");
      area.append(btn);
      btn.className = "galaxy";
      btn.dataset.type = id;
      btn.style.setProperty("--ink", color);
      btn.innerHTML =
        '<span><i data-lucide="' + icon + '"></i>' + label + "<b>0</b></span>";
      btn.onclick = () => open(id);
      const obj = new T.Group(),
        tilt = new T.Group(),
        disk = new T.Group();
      obj.add(tilt);
      tilt.add(disk);
      scene.add(obj);
      const plane = new T.Group();
      obj.add(plane);
      plane.add(tilt);
      plane.rotation.z = -angle;
      tilt.rotation.x = 1.02 + (index % 3) * 0.062;
      const base = new T.Color(color);
      for (const mist of [true, false]) {
        const pos = [],
          rgb = [],
          n = mist ? 1900 : 12500;
        for (let j = 0; j < n; j++) {
          let r = rand() ** 0.98,
            theta =
              r * 4.65 +
              (tau * (j % 3)) / 3 +
              (rand() + rand() - 1) * (0.31 + r * 0.31);
          const scatter = j % 6 === 0;
          if (scatter) {
            theta = rand() * tau;
            r *= 1.28;
          }
          const z =
            (rand() + rand() + rand() - 1.5) *
            (scatter ? 0.32 : 0.07) *
            (1.25 - r * 0.55);
          pos.push(r * Math.cos(theta), r * Math.sin(theta), z);
          const col = base
            .clone()
            .lerp(new T.Color(1, 1, 1), rand() ** 5 * 0.78)
            .multiplyScalar((1 - r * 0.42) * (0.4 + rand() ** 3 * 1.7));
          rgb.push(...col.toArray());
        }
        const geo = new T.BufferGeometry();
        geo.setAttribute("position", new T.Float32BufferAttribute(pos, 3));
        geo.setAttribute("color", new T.Float32BufferAttribute(rgb, 3));
        disk.add(
          new T.Points(
            geo,
            new T.PointsMaterial({
              map: texture,
              size: mist ? 0.23 : 0.052,
              opacity: mist ? 0.16 : 0.72,
              blending: T.AdditiveBlending,
              transparent: true,
              vertexColors: true,
              depthWrite: false,
            }),
          ),
        );
      }
      for (let j = 0; j < 3; j++) {
        const ring = new T.EllipseCurve(
          0,
          0,
          1.12 + j * 0.097,
          1.12 + j * 0.097,
        ).getPoints(180);
        const line = new T.Line(
          new T.BufferGeometry().setFromPoints(ring),
          new T.LineBasicMaterial({
            color,
            opacity: j === 0 ? 0.19 : 0.06,
            transparent: true,
          }),
        );
        line.rotation.x = j * 0.09 - 0.07;
        tilt.add(line);
        const orb = new T.Sprite(
          new T.SpriteMaterial({
            map: texture,
            color,
            blending: T.AdditiveBlending,
          }),
        );
        orb.scale.setScalar(0.104);
        orb.position.copy(ring[(index * 33 + j * 69 + 12) % 180]);
        orb.position.z = 0;
        line.add(orb);
      }
      for (const [size, opacity, tint] of [
        [2.65, 0.19, color],
        [0.85, 0.88, color],
        [0.3, 1, "white"],
      ]) {
        const sprite = new T.Sprite(
          new T.SpriteMaterial({
            map: texture,
            color: tint,
            opacity,
            transparent: true,
            blending: T.AdditiveBlending,
            depthWrite: false,
          }),
        );
        sprite.scale.setScalar(size);
        obj.add(sprite);
      }
      if (!context) btn.classList.add("fallback");
      return { obj, disk, btn, x, y, s, angle };
    },
  );
  let w,
    h,
    r,
    spin = 0,
    zoom = 1,
    px = 0,
    py = 0;
  function resize() {
    w = area.clientWidth;
    h = area.clientHeight;
    r = Math.min(w * 0.102, h * 0.193);
    renderer?.setPixelRatio(Math.min(devicePixelRatio, 1.6));
    renderer?.setSize(w, h);
    cam.aspect = w / h;
    cam.position.z = h / (2 * Math.tan(Math.PI / 8));
    cam.updateProjectionMatrix();
  }
  new ResizeObserver(resize).observe(area);
  resize();
  function frame(t) {
    requestAnimationFrame(frame);
    if (document.hidden || area.classList.contains("dim")) return;
    groups.forEach(({ obj, disk, btn, x, y, s }, i) => {
      const narrow = w < 680;
      if (narrow) {
        x = i % 2 ? 0.747 : 0.253;
        y = 0.145 + Math.floor(i / 2) * 0.33;
        s = i === 1 ? 1.15 : 1;
      }
      const rad = (narrow ? Math.min(w * 0.158, h * 0.127) : r) * s * zoom;
      const dx = (x - 0.5) * w + px * s * 9,
        dy = (y - 0.5) * h + py * s * 6 + Math.sin(t * 0.00062 + i) * 3;
      obj.position.set(dx, -dy, 0);
      obj.lookAt(cam.position);
      obj.scale.setScalar(rad * (btn.matches(":hover,.aim") ? 1.09 : 1));
      disk.rotation.z = t * 0.000055 + spin + i;
      pose(groups[i], -disk.rotation.z, rad, btn.matches(":hover,.aim"));
      obj.visible =
        !btn.classList.contains("empty") || btn.matches(":hover,.aim");
      btn.style.transform =
        "translate(" + dx + "px," + dy + "px) translate(-50%,-50%)";
      btn.style.width = rad * 2.23 + "px";
      btn.style.height = rad * 1.39 + "px";
    });
    renderer?.render(scene, cam);
  }
  frame(0);
  let dragged = 0;
  area.onpointerdown = () => (dragged = 0);
  area.addEventListener(
    "click",
    (e) => {
      if (e.detail && dragged > 8) e.stopPropagation();
    },
    true,
  );
  area.onpointermove = (e) => {
    px = e.clientX / w - 0.5;
    py = e.clientY / h - 0.5;
    if (e.buttons === 1) {
      spin += e.movementX * 0.012;
      dragged += Math.abs(e.movementX);
    }
  };
  return {
    rotate: (d) => (spin += d),
    scale: (z) => (zoom = Math.min(1.15, Math.max(0.72, z))),
    counts: (files) => groups.forEach((g) => populate(g, files)),
  };
}
