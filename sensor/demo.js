// Illustrative landmarks for the offline practice surface, never sent to the host.
export function sample(name) {
  const pair = name.startsWith("two");
  function hand(cx, flip, shape) {
    const points = [
      [0, 1],
      [0.37, 0.88],
      [0.63, 0.63],
      [0.84, 0.42],
      [1, 0.18],
    ];
    const spread = [0.43, 0.09, -0.23, -0.51];
    for (let f = 0; f < 4; f++) {
      const x = spread[f],
        y = [0.05, 0, 0.08, 0.2][f],
        length = [0.9, 1.08, 0.9, 0.68][f];
      const folded =
        shape === "fist" ||
        shape === "twoFists" ||
        (shape === "victory" && f > 1) ||
        (shape === "point" && f > 0);
      points.push([x, y]);
      if (folded)
        points.push([x * 1.1, y - 0.24], [x, y + 0.02], [x * 0.85, y + 0.32]);
      else {
        const offset =
          shape === "victory" ? (f === 0 ? 0.21 : -0.16) : x * 0.29;
        for (const a of [0.46, 0.76, 1])
          points.push([x + offset * a, y - length * a]);
      }
    }
    if (shape === "fist" || shape === "twoFists") {
      points[3] = [0.4, 0.25];
      points[4] = [0.1, 0.22];
    }
    if (shape === "point") {
      points[3] = [0.51, 0.48];
      points[4] = [0.45, 0.29];
    }
    const size = pair ? 0.23 : 0.31;
    return points.map(([x, y]) => ({
      x: cx + x * flip * size * 0.75,
      y: 0.5 + y * size,
      z: 0,
    }));
  }
  return pair
    ? [
        hand(0.735, 1, name),
        hand(0.265, -1, name === "twoMixed" ? "fist" : name),
      ]
    : [hand(0.53, 1, name)];
}
