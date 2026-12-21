// For scenes drawn with an ordinary 2D canvas:  sketch((ctx, w, h, time, dt) => { ... }, { fps, pixel })
// pixel = height in fat pixels for pixel art; otherwise the canvas has the screen's own resolution.
function sketch(draw, { fps = 30, pixel = 0 } = {}) {
  const cv = document.createElement('canvas'), ctx = cv.getContext('2d', { alpha: false });
  cv.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;display:block' + (pixel ? ';image-rendering:pixelated' : '');
  document.body.style.cssText = 'margin:0;background:#000;overflow:hidden'; document.body.append(cv);
  let prev = 0, last = 0, time = 0;
  requestAnimationFrame(function frame(t) {
    requestAnimationFrame(frame);
    const now = Date.now(); if (now - last < 1000 / fps - 4) return; last = now;
    const k = devicePixelRatio * (window.wallpaper?.settings.quality || 1);
    const h = pixel || Math.round(innerHeight * k), w = pixel ? Math.round(pixel * innerWidth / innerHeight) : Math.round(innerWidth * k);
    if (cv.width !== w || cv.height !== h) { cv.width = w; cv.height = h; }
    const dt = prev ? Math.min(t - prev, 100) / 1000 : 0; prev = t; time += dt;
    try { draw(ctx, w, h, time, dt); } catch (e) { window.__shaderError = String(e.stack); throw e; }
  });
}
// A picture that is drawn once and used again and again.
const sheet = (w, h, paint) => { const c = document.createElement('canvas'); c.width = Math.max(1, Math.ceil(w)); c.height = Math.max(1, Math.ceil(h)); paint(c.getContext('2d'), c.width, c.height); return c; };
