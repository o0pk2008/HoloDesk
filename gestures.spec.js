import { test, expect } from "@playwright/test";
import { createTracker } from "./src/hands.js";

function hand(x, pinched) {
  const points = [];
  points[0] = { x, y: 0.8 };
  points[9] = { x, y: 0.6 };
  points[8] = { x, y: 0.4 };
  points[4] = { x: x + (pinched ? 0.02 : 0.15), y: 0.4 };
  return points;
}
function record() {
  const events = [];
  const track = createTracker({
    move: () => 42,
    tap: (t) => events.push(["tap", t]),
    status: () => {},
    drag: () => events.push(["drag"]),
    scale: (d, t, s) => events.push(["scale", t, s]),
  });
  let time = 0;
  return { events, frame: (...hands) => track(hands, (time += 55), 1200, 800) };
}
test("short pinch selects once, loss of tracking cancels", () => {
  const { events, frame } = record();
  frame(hand(0.4, false));
  frame(hand(0.4, true));
  frame(hand(0.4, false));
  frame(hand(0.4, true));
  frame();
  frame(hand(0.4, false));
  expect(events).toEqual([["tap", 42]]);
});
test("drag suppresses tap", () => {
  const { events, frame } = record();
  frame(hand(0.4, false));
  frame(hand(0.4, true));
  frame(hand(0.7, true));
  frame(hand(0.7, false));
  expect(events).toEqual([["drag"]]);
});
test("camera pinch needs closer contact and honors adjusted release distance", () => {
  const limits = { close: 0.3, open: 0.55 };
  let taps = 0;
  const track = createTracker({
    move: () => 1, tap: () => taps++, drag() {}, scale() {}, status() {}, limits,
  });
  function send(ratio, ms) {
    const points = hand(0.4, false);
    points[4].x = 0.4 + 0.2 * ratio;
    track([points], ms, 1200, 800);
  }
  send(0.8, 0); send(0.35, 50); send(0.8, 110);
  expect(taps).toBe(0);
  limits.close = 0.37;
  limits.open = 0.65;
  send(0.35, 200); send(0.6, 300);
  expect(taps).toBe(0);
  send(0.7, 400);
  expect(taps).toBe(1);
});
test("two hands zoom without accidental click", () => {
  const { events, frame } = record();
  frame(hand(0.4, false));
  frame(hand(0.4, true), hand(0.6, true));
  frame(hand(0.3, true), hand(0.7, true));
  frame(hand(0.3, false), hand(0.7, false));
  frame(hand(0.3, false));
  expect(events.length).toBe(1);
  expect(events[0][0]).toBe("scale");
  expect(events[0][2]).toBeCloseTo(2);
});

import {
  gate,
  capture,
  match,
  features,
  trial,
  standard,
  builtins,
} from "./sensor/poses.js";
import { sample } from "./sensor/demo.js";
test("recognizes five built-ins, single-hand scale and position invariance", () => {
  for (const p of builtins) expect(standard(sample(p.id))).toBe(p.id);
  const points = sample("point");
  const custom = [{ id: "one", count: 1, vector: features(points) }];
  const shifted = points.map((hand) =>
    hand.map(({ x, y }) => ({ x: x * 0.8 + 0.1, y: y * 0.8 + 0.1 })),
  );
  expect(match(shifted, custom, 80).id).toBe("one");
  const inverted = points.map((hand) =>
    hand.map(({ x, y }) => ({ x: 1 - x, y: 1 - y })),
  );
  expect(match(inverted, custom, 80).id).not.toBe("one");
});
test("two-hand capture needs both stable, matches in either detector order and rejects a changed hand", () => {
  const read = capture(2);
  const pair = sample("twoMixed");
  for (let t = 0; t <= 800; t += 80)
    expect(read(pair, t).vector).toBeUndefined();
  expect(read(sample("open"), 880).progress).toBe(0);
  expect(read(pair, 960).progress).toBe(0);
  let result;
  for (let t = 1040; t <= 1920; t += 80) result = read(pair, t);
  const custom = [{ id: "mixed", count: 2, vector: result.vector }];
  expect(match(pair.slice().reverse(), custom, 80).id).toBe("mixed");
  expect(match(sample("twoOpen"), custom, 80).id).not.toBe("mixed");
  expect(match(pair, [...custom, ...custom], 80).ambiguous).toBe(true);
});
test("hold fires once until release and trials count misses and timeouts", () => {
  const read = gate();
  const triggers = [];
  for (let t = 0; t <= 3000; t += 100) {
    if (read(t >= 1300 && t < 1700 ? "" : "open", t, 950).fire)
      triggers.push(t);
  }
  expect(triggers).toEqual([1000, 2700]);
  expect(trial("open", 0)("open", 1100).type).toBe("hit");
  expect(trial("open", 0)("fist", 1100).type).toBe("miss");
  expect(trial("open", 0)(null, 5001).type).toBe("timeout");
});
