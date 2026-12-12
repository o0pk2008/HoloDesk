import { build } from "vite";
import { execFileSync } from "node:child_process";
import { cpSync, mkdirSync } from "node:fs";
import "./prepare.js";
const output = process.env.HOLODESK_OUT || "release";
mkdirSync(output, { recursive: true });
await build({
  root: "sensor",
  publicDir: false,
  build: { outDir: "../bridge/dist", emptyOutDir: true },
});
cpSync("public/wasm", "bridge/dist/wasm", { recursive: true });
cpSync("public/hand.task", "bridge/dist/hand.task");
execFileSync(
  "dotnet",
  [
    "publish",
    "native",
    "-c",
    "Release",
    "-r",
    "win-x64",
    "--self-contained",
    "true",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true",
    "-p:DebugType=None",
    "-o",
    output,
  ],
  { stdio: "inherit" },
);
