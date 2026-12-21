// Shared by the scenes: mouse input, the real clock, and where the Sun and Moon are.

// On the desktop the app feeds this object; in the picker's preview it listens to ordinary events.
const mouse = window.wallpaper?.mouse || { x: .5, y: .5, down: false, inside: false };
if (!window.wallpaper) {
  addEventListener('mousemove', e => Object.assign(mouse, { x: e.clientX / innerWidth, y: e.clientY / innerHeight, inside: true }));
  addEventListener('mousedown', () => mouse.down = true);
  addEventListener('mouseup', () => mouse.down = false);
}
const grab = v => window.wallpaper?.grab?.(v);

// The real time. For trying things out, a scene can be opened with ?t=2026-06-21T21:00
const testTime = new URLSearchParams(location.search).get('t');
const clock = () => testTime ? new Date(testTime) : new Date();

// Sun and Moon position, good to about a degree. No location is asked for: the longitude is taken from the
// PC's time zone and the latitude is assumed to be 50° north (central Europe).
const D = Math.PI / 180, LATITUDE = 50;
function skyAt(date) {
  const jan = new Date(date.getFullYear(), 0, 1), jul = new Date(date.getFullYear(), 6, 1);
  const lon = -Math.max(jan.getTimezoneOffset(), jul.getTimezoneOffset()) / 4;
  const d = date / 864e5 - 10957.5; // days since J2000
  const sidereal = (280.46062 + 360.98564737 * d + lon) % 360;
  const tilt = (23.439 - 4e-7 * d) * D;
  const place = (l, b) => {
    l *= D; b *= D;
    const ra = Math.atan2(Math.sin(l) * Math.cos(tilt) - Math.tan(b) * Math.sin(tilt), Math.cos(l));
    const dec = Math.asin(Math.sin(b) * Math.cos(tilt) + Math.cos(b) * Math.sin(tilt) * Math.sin(l));
    const h = sidereal * D - ra, f = LATITUDE * D;
    const alt = Math.asin(Math.sin(f) * Math.sin(dec) + Math.cos(f) * Math.cos(dec) * Math.cos(h));
    const az = Math.atan2(Math.sin(h), Math.cos(h) * Math.sin(f) - Math.tan(dec) * Math.cos(f)); // 0 = south, + = west
    return { alt: alt / D, az: az / D };
  };
  const g = (357.529 + .98560028 * d) * D;
  const sunL = 280.459 + .98564736 * d + 1.915 * Math.sin(g) + .02 * Math.sin(2 * g);
  const m = (134.963 + 13.064993 * d) * D, f = (93.272 + 13.22935 * d) * D;
  const moonL = 218.316 + 13.176396 * d + 6.289 * Math.sin(m);
  const phase = (((moonL - sunL) % 360) + 360) % 360; // 0 new, 180 full
  const start = new Date(date.getFullYear(), 0, 0);
  return { sun: place(sunL, 0), moon: place(moonL, 5.128 * Math.sin(f)), phase, day: Math.floor((date - start) / 864e5) };
}
const smooth = (a, b, x) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
