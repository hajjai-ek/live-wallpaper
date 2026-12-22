// Injected into every wallpaper before its own code. Gives the app control over any page:
// pause, speed, frame-rate limit, brightness, volume and mouse input (the desktop gets no real mouse events).
(() => {
  if (window.__wp) return;
  const realRAF = window.requestAnimationFrame.bind(window);
  const realNow = performance.now.bind(performance);
  const s = { speed: 1, brightness: 1, volume: 0, quality: 1, fps: 60, fit: 'cover', paused: false };

  // ---- virtual clock + frame scheduling ----
  let vt = realNow(), last = vt, queue = new Map(), nextId = 1, scheduled = false, due = 0;
  const now = () => { const r = realNow(); if (!s.paused) vt += (r - last) * s.speed; last = r; return vt; };
  // Even while paused, a new page gets a few frames so there is a picture to freeze on.
  let frames = 0;
  const frozen = () => s.paused && frames >= 5;
  const schedule = () => { if (!scheduled && !frozen() && queue.size) { scheduled = true; realRAF(tick); } };
  function tick(rt) {
    scheduled = false;
    if (frozen()) return;
    if (s.fps) {
      if (rt < due - 2) return schedule();
      due = Math.max(due + 1000 / s.fps, rt);
    }
    if (++frames === 3) window.chrome?.webview?.postMessage({ drawn: true }); // the page has a picture to show
    const t = now();
    for (const id of [...queue.keys()]) {
      const cb = queue.get(id);
      if (!cb) continue;
      queue.delete(id);
      try { cb(t); } catch (e) { console.error(e); }
    }
    schedule();
  }
  window.requestAnimationFrame = cb => { queue.set(nextId, cb); schedule(); return nextId++; };
  window.cancelAnimationFrame = id => { queue.delete(id); };
  performance.now = now;

  // ---- audio/video and CSS animations ----
  const held = new Set();
  const tune = m => {
    m.volume = s.volume; m.muted = s.volume === 0; m.playbackRate = s.speed;
    if (s.paused && !m.paused) { held.add(m); m.pause(); }
  };
  document.addEventListener('play', e => tune(e.target), true);
  function applyMedia() {
    document.querySelectorAll('video,audio').forEach(tune);
    if (!s.paused) { held.forEach(m => m.play().catch(() => {})); held.clear(); }
    for (const a of document.getAnimations()) {
      a.playbackRate = s.speed;
      if (s.paused && a.playState === 'running') { a.__held = true; a.pause(); }
      else if (!s.paused && a.__held) { a.__held = false; a.play(); }
    }
  }

  // ---- brightness ----
  let shade;
  function applyShade() {
    if (!document.body) return;
    if (!shade) {
      shade = document.createElement('div');
      shade.style.cssText = 'position:fixed;inset:0;background:#000;pointer-events:none;z-index:2147483647';
    }
    if (s.brightness >= 1) shade.remove();
    else { shade.style.opacity = 1 - s.brightness; document.body.append(shade); }
  }

  // ---- public API for wallpapers ----
  const mouse = { x: .5, y: .5, down: false, inside: false };
  // A built-in scene calls grab(true) while the mouse is over something that can be clicked or dragged;
  // the app then keeps those clicks away from the desktop, so no selection box appears.
  let grabbing = false;
  const grab = v => {
    if (grabbing === !!v) return;
    grabbing = !!v;
    window.chrome?.webview?.postMessage({ grab: grabbing });
  };
  window.wallpaper = { settings: s, mouse, grab };

  window.__wp = {
    apply(n) {
      now(); // settle the clock before speed or pause changes
      Object.assign(s, n);
      applyMedia(); applyShade();
      window.dispatchEvent(new CustomEvent('wallpapersettings', { detail: s }));
      schedule();
    },
    pointer(x, y, inside, down) {
      if (s.paused && inside) return; // (letting go still counts while paused)
      const was = mouse.down;
      Object.assign(mouse, { x, y, inside, down });
      const px = x * innerWidth, py = y * innerHeight;
      const target = document.elementFromPoint(px, py) || document;
      const o = { clientX: px, clientY: py, screenX: px, screenY: py, bubbles: true, cancelable: true, view: window, buttons: down ? 1 : 0 };
      const fire = (p, m) => {
        target.dispatchEvent(new PointerEvent(p, { ...o, pointerId: 1, pointerType: 'mouse', isPrimary: true }));
        target.dispatchEvent(new MouseEvent(m, o));
      };
      if (inside) fire('pointermove', 'mousemove');
      if (down && !was) fire('pointerdown', 'mousedown');
      if (!down && was) { fire('pointerup', 'mouseup'); target.dispatchEvent(new MouseEvent('click', o)); }
    }
  };
})();
