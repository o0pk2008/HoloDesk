const dist = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
export function measure(p, aspect = 1) {
  const length = (a, b) =>
    Math.hypot((p[a].x - p[b].x) * aspect, p[a].y - p[b].y);
  const palm = Math.max(0.01, length(0, 9), p[5] && p[17] ? length(5, 17) : 0);
  return { x: 1 - p[8].x, y: p[8].y, ratio: length(4, 8) / palm };
}
export function skeleton(ctx, hands) {
  const { width, height } = ctx.canvas;
  ctx.clearRect(0, 0, width, height);
  ctx.lineCap = "round";
  ctx.lineJoin = "round";
  const size = Math.max(1, width / 640);
  for (const p of hands) {
    const color = p[4].x > p[17].x ? "#5ff3dd" : "#baa2ff";
    const pt = (i) => [p[i].x * width, p[i].y * height];
    ctx.beginPath();
    for (const [first, ...rest] of [
      [0, 1, 2, 3, 4],
      [0, 5, 6, 7, 8],
      [5, 9, 10, 11, 12],
      [9, 13, 14, 15, 16],
      [13, 17, 18, 19, 20],
      [17, 0],
    ]) {
      ctx.moveTo(...pt(first));
      for (const i of rest) ctx.lineTo(...pt(i));
    }
    ctx.strokeStyle = "#001223aa";
    ctx.lineWidth = 5 * size;
    ctx.stroke();
    ctx.strokeStyle = color;
    ctx.lineWidth = 2.6 * size;
    ctx.stroke();
    const aspect = width / height;
    const reach = (i) => Math.hypot((p[i].x-p[0].x)*aspect,p[i].y-p[0].y);
    if ([8,12,16,20].every(i => reach(i) < reach(i-2)*1.02)) continue;
    for (let i = 0; i < p.length; i++) {
      const tip = i !== 0 && i % 4 === 0;
      ctx.beginPath();
      ctx.arc(...pt(i), (tip ? 5 : 3.4) * size, 0, Math.PI * 2);
      ctx.fillStyle = i === 4 ? "#ffd700" : i === 8 ? "#5ff3dd" : tip ? color : "#edffff";
      ctx.fill();
      ctx.lineWidth = 1.25 * size;
      ctx.strokeStyle = "#08132a";
      ctx.stroke();
      if (tip) {
        ctx.beginPath();
        ctx.arc(...pt(i), 8 * size, 0, Math.PI * 2);
        ctx.strokeStyle = ctx.fillStyle;
        ctx.stroke();
      }
    }
  }
}
export async function camera({
  move,
  tap,
  drag,
  scale,
  status,
  observe,
  ended,
  limits,
}) {
  if (!isSecureContext || !navigator.mediaDevices)
    throw Error("无法访问摄像头，请检查 Windows 摄像头权限。");
  const video = document.querySelector("aside video"),
    canvas = document.querySelector("aside canvas"),
    ctx = canvas.getContext("2d");
  const stream = await navigator.mediaDevices.getUserMedia({
    video: { width: 640, height: 480 },
    audio: false,
  });
  let detector,
    raf,
    prev = -1,
    last = 0;
  function stop() {
    cancelAnimationFrame(raf);
    window.chrome?.webview?.removeEventListener("message", onHostTick);
    stream.getTracks().forEach((t) => t.stop());
    video.srcObject = null;
    detector?.close();
    ctx.clearRect(0, 0, canvas.width, canvas.height);
  }
  try {
    video.srcObject = stream;
    await video.play();
    canvas.width = video.videoWidth;
    canvas.height = video.videoHeight;
    const { FilesetResolver, HandLandmarker } =
      await import("@mediapipe/tasks-vision");
    const files = await FilesetResolver.forVisionTasks("/wasm");
    detector = await HandLandmarker.createFromOptions(files, {
      baseOptions: { modelAssetPath: "/hand.task" },
      runningMode: "VIDEO",
      numHands: 2,
    });
  } catch (e) {
    stop();
    throw e;
  }
  const reset = () => createTracker({ move, tap, drag, scale, status, limits });
  let track = reset();
  stream.getVideoTracks()[0].onended = () => ended?.("摄像头已断开");
  let interval = 35;
  function onHostTick(e) {
    if (e.data === "idle") interval = 250;
    if (e.data === "active") interval = 35;
    if (e.data === "tick") processFrame(performance.now());
  }
  function frame(now) {
    raf = requestAnimationFrame(frame);
    processFrame(now);
  }
  function processFrame(now) {
    if (video.readyState < 2 || prev === video.currentTime || now - last < interval)
      return;
    prev = video.currentTime;
    last = now;
    let landmarks;
    try {
      ({ landmarks } = detector.detectForVideo(video, now));
    } catch (e) {
      cancelAnimationFrame(raf);
      if (ended) ended("识别中断，请重新开启摄像头");
      else stop();
      return;
    }
    skeleton(ctx, landmarks);
    if (observe?.(landmarks, now) === false) {
      track = reset();
      return;
    }
    track(landmarks, now, innerWidth, innerHeight, video.videoWidth / video.videoHeight);
  }
  window.chrome?.webview?.addEventListener("message", onHostTick);
  raf = requestAnimationFrame(frame);
  return stop;
}

export function createTracker({ move, tap, drag, scale, status, limits = { close: 0.30, open: 0.55 } }) {
  let pressed = false,
    dual = false,
    span = 0,
    start,
    x,
    y,
    target,
    oldX,
    initialSpan;
  return function track(landmarks, now, innerWidth, innerHeight, aspect = 1) {
    const [a, b] = landmarks.map((p) => measure(p, aspect));
    if (!a) {
      pressed = dual = false;
      target = x = y = undefined;
      move();
      status("请举起手");
      return;
    }
    const clamp = (n) => Math.min(0.998, Math.max(0.001, (n - 0.13) / 0.74));
    const tx = clamp(a.x) * innerWidth,
      ty = clamp(a.y) * innerHeight;
    x = x === undefined ? tx : x * 0.56 + tx * 0.44;
    y = y === undefined ? ty : y * 0.56 + ty * 0.44;
    const down = pressed || dual ? a.ratio < limits.open : a.ratio <= limits.close;
    if (b && down && (dual ? b.ratio < limits.open : b.ratio <= limits.close)) {
      const d = Math.max(0.06, dist(a, b));
      if (dual) scale(d / span, target, d / initialSpan);
      else if (!target)
        target = move(
          clamp((a.x + b.x) / 2) * innerWidth,
          clamp((a.y + b.y) / 2) * innerHeight,
          false,
        );
      if (!dual) initialSpan = d;
      span = d;
      dual = true;
      pressed = false;
      status("双手缩放");
      return;
    }
    if (dual) {
      if (a.ratio >= limits.open && (!b || b.ratio >= limits.open)) {
        dual = false;
        target = x = y = undefined;
      }
      return;
    }
    if (!pressed && !down) target = move(x, y, false);
    if (down && !pressed) {
      start = { x, y, now, dragged: false };
      oldX = x;
      pressed = true;
    }
    if (down) {
      move(x, y, true);
      if (start.dragged || Math.hypot(x - start.x, y - start.y) > 36) {
        start.dragged = true;
        drag(x - oldX, y - start.y);
        start.y = y;
      }
      oldX = x;
    }
    if (!down && pressed) {
      move(x, y, false);
      if (!start.dragged && now - start.now >= 25) tap(target, now - start.now >= (limits.rightDelay ?? 700));
      pressed = false;
    }
    status(!down ? "食指移动鼠标" : start.dragged ? "拖动中" :
      now - start.now >= (limits.rightDelay ?? 700) ? "松开为右键" : "短捏为左键");
  };
}
