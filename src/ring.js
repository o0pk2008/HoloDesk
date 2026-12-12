// Project the nearest cards onto an arc. Only the visible cards request thumbnails.
export function ring(container, files, makeCard, initial) {
  const stage = document.createElement("div"),
    controls = document.createElement("div");
  container.append(stage, controls);
  stage.className = "ring";
  controls.className = "bar";
  controls.innerHTML =
    '<button aria-label="上一个">←</button><small></small><button aria-label="下一个">→</button>';
  const cards = new Map();
  let current = Math.max(0, files.indexOf(initial)),
    offset = 0,
    dragged = false;
  function draw() {
    const radius = stage.clientWidth * 0.39;
    const limit = stage.clientWidth < 600 ? 1 : 3;
    for (const [i, node] of cards)
      if (Math.abs(i - current) > limit) {
        node.remove();
        cards.delete(i);
      }
    for (
      let i = Math.max(0, current - limit);
      i <= Math.min(current + limit, files.length - 1);
      i++
    ) {
      const d = i - current;
      if (!cards.has(i)) cards.set(i, makeCard(stage, files[i]));
      const node = cards.get(i);
      const theta = d * (limit === 1 ? 1.1 : 0.48);
      node.style.transform =
        "translate(-50%,-50%) translate3d(" +
        Math.sin(theta) * radius +
        "px," +
        (Math.cos(theta) - 0.85) * stage.clientHeight * 0.26 +
        "px," +
        (Math.cos(theta) - 1) * 220 +
        "px) rotateY(" +
        -theta * 29 +
        "deg) scale(" +
        (d === 0 ? 1.14 : 0.89) +
        ")";
      node.style.opacity = 1 - Math.abs(d) * 0.17;
      node.style.zIndex = 10 - Math.abs(d);
      node.classList.toggle("front", !d);
    }
    controls.querySelector("small").textContent =
      current + 1 + " / " + files.length;
    controls.hidden = files.length < 2;
  }
  function step(n) {
    current = (current + n + files.length) % files.length;
    draw();
  }
  function drag(x) {
    offset += x;
    if (Math.abs(offset) > 56) {
      step(-Math.sign(offset));
      offset = 0;
    }
  }
  controls.firstChild.onclick = () => step(-1);
  controls.lastChild.onclick = () => step(1);
  stage.onpointerdown = () => {
    offset = 0;
    dragged = false;
  };
  stage.onpointermove = (e) => {
    if (e.buttons === 1) {
      drag(e.movementX);
      if (Math.abs(offset) > 6) dragged = true;
    }
  };
  stage.addEventListener(
    "click",
    (e) => {
      if (e.detail && dragged) e.stopPropagation();
    },
    true,
  );
  stage.onwheel = (e) => {
    e.preventDefault();
    drag(-e.deltaY);
  };
  draw();
  return { drag, draw, step };
}
