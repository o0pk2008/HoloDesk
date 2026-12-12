const dist = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
export const actions = {
  files: "文件搜索",
  windows: "展开窗口",
  back: "返回",
  off: "不执行",
};
export const builtins = [
  { id: "open", name: "张开手掌", count: 1, action: "off" },
  { id: "victory", name: "V 手势", count: 1, action: "off" },
  { id: "fist", name: "握拳", count: 1, action: "off" },
  { id: "twoOpen", name: "双手张开", count: 2, action: "off" },
  { id: "twoFists", name: "双手握拳", count: 2, action: "off" },
];
export function basic(p) {
  const len = (i, j) => dist(p[i], p[j]);
  const extended = [8, 12, 16, 20].map((i) => len(i, 0) > len(i - 2, 0) * 1.16);
  const n = extended.filter(Boolean).length;
  if (n === 4 && len(4, 8) > len(0, 9) * 0.59) return "open";
  if (
    n === 2 &&
    extended[0] &&
    extended[1] &&
    len(8, 12) > len(0, 9) * 0.38 &&
    len(4, 8) > len(0, 9) * 0.5
  )
    return "victory";
  if (!n && [8, 12, 16, 20].every((i) => len(i, 0) < len(i - 2, 0)))
    return "fist";
  return "";
}
export function standard(hands) {
  if (hands.length === 1) return basic(hands[0]);
  if (hands.length !== 2) return "";
  const a = basic(hands[0]),
    b = basic(hands[1]);
  return a === b
    ? a === "open"
      ? "twoOpen"
      : a === "fist"
        ? "twoFists"
        : ""
    : "";
}
// Wrist origin, palm span and local finger axis make the template independent of
// hand size, position and handedness. For two hands the mirrored left hand is first.
export const stride = 36;
export function features(hands) {
  if (!hands.length || hands.length > 2) return null;
  const v = [];
  const sorted = [...hands].sort((a, b) => b[0].x - a[0].x);
  for (const p of sorted) {
    if (p.length !== 21 || p.some((q) => !Number.isFinite(q.x + q.y)))
      return null;
    const size = dist(p[0], p[9]);
    if (size < 0.045 || dist(p[5], p[17]) < 0.025) return null;
    const dx = (p[9].x - p[0].x) / size,
      dy = (p[9].y - p[0].y) / size;
    const side =
      Math.sign((p[5].x - p[17].x) * dy - (p[5].y - p[17].y) * dx) || 1;
    for (const i of [3, 4, 6, 7, 8, 10, 11, 12, 14, 15, 16, 18, 19, 20]) {
      const x = (p[i].x - p[0].x) / size,
        y = (p[i].y - p[0].y) / size;
      v.push((x * dy - y * dx) * side, x * dx + y * dy);
    }
    for (const [i, j] of [
      [4, 8],
      [8, 12],
      [12, 16],
      [16, 20],
    ])
      v.push(dist(p[i], p[j]) / size);
    // Keep enough direction to distinguish raised and inverted signs.
    v.push(0.85 * dx, 0.85 * dy);
    if (sorted.length === 2) {
      const [a, b] = sorted;
      const scale = Math.max(0.045, (dist(a[0], a[9]) + dist(b[0], b[9])) / 2);
      v.push(
        (0.45 * dist(a[8], b[8])) / scale,
        (0.45 * dist(a[4], b[4])) / scale,
      );
    } else v.push(0, 0);
  }
  return v;
}
export function difference(a, b) {
  if (!a || !b || a.length !== b.length) return Infinity;
  let worst = 0;
  for (let j = 0; j < a.length; j += stride) {
    let sum = 0;
    for (let i = j; i < j + stride; i++) sum += (a[i] - b[i]) ** 2;
    worst = Math.max(worst, Math.sqrt(sum / stride));
  }
  return worst;
}
export function match(hands, custom, threshold) {
  const vector = features(hands);
  if (!vector) return { id: "", score: 0 };
  const ranked = custom
    .filter((c) => c.count === hands.length)
    .map((c) => ({
      id: c.id,
      score: Math.max(0, Math.round(100 - difference(c.vector, vector) * 135)),
    }))
    .sort((a, b) => b.score - a.score);
  const first = ranked[0];
  if (first?.score >= threshold) {
    if (first.score - (ranked[1]?.score ?? 0) < 4)
      return { id: "", score: first.score, ambiguous: true };
    return first;
  }
  const id = standard(hands);
  return { id, score: id ? null : first?.score || 0 };
}
export function capture(count) {
  let buffer = [],
    start = 0,
    last = 0;
  return (hands, now) => {
    const v = hands.length === count && features(hands);
    if (!v || now - last > 300 || difference(buffer[0], v) > 0.115) {
      buffer = [];
      start = now;
    }
    last = now;
    if (!v) return { progress: 0 };
    buffer.push(v);
    const progress = Math.min(1, buffer.length / 12, (now - start) / 950);
    if (progress < 1) return { progress };
    return {
      progress,
      vector: v.map(
        (_, i) => buffer.reduce((s, p) => s + p[i], 0) / buffer.length,
      ),
    };
  };
}
export function gate() {
  let id = "",
    since = 0,
    last = -Infinity,
    latched = false,
    absent = null;
  return (pose, now, hold) => {
    if (now - last > 350) {
      id = "";
      latched = false;
      absent = null;
    }
    last = now;
    if (!pose) {
      absent ??= now;
      if (now - absent >= 180) {
        latched = false;
        id = "";
      }
      return { progress: 0 };
    }
    if (absent !== null && now - absent >= 180) {
      latched = false;
      id = "";
    }
    absent = null;
    if (pose !== id) {
      id = pose;
      since = now;
      latched = false;
    }
    const progress = Math.min(1, (now - since) / hold);
    const fire = progress === 1 && !latched;
    if (fire) latched = true;
    return { progress, fire, latched };
  };
}
export function trial(expected, start) {
  return (actual, now) => {
    if (now - start >= 5000) return { type: "timeout", ms: 5000 };
    if (actual)
      return {
        type: expected === actual ? "hit" : "miss",
        ms: Math.round(now - start),
        actual,
      };
    return null;
  };
}
