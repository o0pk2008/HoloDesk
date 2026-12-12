// One miniature per file, with a bounded preview set for large folders.
export function populate(group, files) {
  const { btn } = group;
  const members = files.filter((f) => f.Kind === btn.dataset.type);
  btn.querySelector("b").textContent = members.length;
  const signature = JSON.stringify(members.slice(0, 36));
  if (signature === group.signature) return;
  group.signature = signature;
  group.tiles?.forEach((tile) => tile.remove());
  btn.classList.toggle("empty", !members.length);
  group.tiles = members.slice(0, 36).map((f, i) => {
    const node = document.createElement("div");
    node.className = "tile " + f.Kind;
    node.setAttribute("aria-hidden", "true");
    node.style.setProperty("--hue", (i * 73 + 208) % 360);
    if (f.Kind === "images") {
      const img = new Image();
      img.src = f.URL;
      node.append(img);
    } else if (f.Kind === "docs") {
      node.textContent = f.Name.split(".").pop().toUpperCase().slice(0, 4);
    } else if (f.Kind === "apps") {
      node.textContent = f.Name.slice(0, 1).toUpperCase();
    } else {
      node.append(btn.querySelector("span svg, span i").cloneNode(true));
    }
    btn.append(node);
    return node;
  });
}
export function pose(group, angle, radius, focus) {
  const { tiles = [] } = group;
  const size = Math.min(64, Math.max(28, radius * 0.39));
  const n = tiles.length;
  const step = (2 * Math.PI) / Math.min(10, Math.max(1, n - 1));
  for (let i = 0; i < n; i++) {
    const tile = tiles[i],
      theta = angle + step * (i - 1) + Math.floor((i - 1) / 10) * 0.33;
    const orbit =
      i === 0
        ? 0
        : radius *
          (0.73 + Math.floor((i - 1) / 10) * 0.17) *
          (focus ? 1.14 : 1);
    const depth = Math.sin(theta);
    const x = Math.cos(theta) * orbit,
      y = depth * orbit * 0.47;
    const a = group.angle;
    const scale =
      i === 0
        ? focus
          ? 1.45
          : 1.12
        : (0.58 + depth * 0.21) * (focus ? 1.26 : 1) * (i > 10 ? 0.67 : 1);
    tile.style.transform =
      "translate(-50%,-50%) translate(" +
      (x * Math.cos(a) - y * Math.sin(a)) +
      "px," +
      (y * Math.cos(a) + x * Math.sin(a)) +
      "px) rotate(" +
      (i === 0 ? -5 : Math.cos(theta) * 13) +
      "deg) scale(" +
      (scale * size) / 48 +
      ")";
    tile.style.opacity = i === 0 ? 1 : 0.81 + 0.19 * depth;
    tile.style.zIndex = i === 0 ? 15 : Math.round(10 + depth * 9);
  }
}
