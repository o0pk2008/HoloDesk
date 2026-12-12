import { cpSync, existsSync, readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
cpSync("node_modules/@mediapipe/tasks-vision/wasm", "public/wasm", {
  recursive: true,
});
const model = "public/hand.task";
if (!existsSync(model))
  execFileSync("curl.exe", [
    "-fsSL",
    "https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task",
    "-o",
    model,
  ]);
if (
  createHash("sha256").update(readFileSync(model)).digest("hex") !==
  "fbc2a30080c3c557093b5ddfc334698132eb341044ccee322ccf8bcf3607cde1"
)
  throw Error("hand.task SHA256 mismatch");
