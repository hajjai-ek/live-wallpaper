// Shared by both Emil scenes: a small matrix kit and how Emil flies — the gentle bobbing, leaning towards the mouse,
// a surprise stunt when clicked, and now and then (about once a minute) one of his own. All stunts come round before any repeats.

const Mx = {
  mul(a, b) { const o = new Float32Array(16); for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) { let s = 0; for (let k = 0; k < 4; k++) s += a[k * 4 + r] * b[c * 4 + k]; o[c * 4 + r] = s; } return o; },
  id: () => new Float32Array([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]),
  T(x, y, z) { const m = Mx.id(); m[12] = x; m[13] = y; m[14] = z; return m; },
  S(x, y, z) { const m = Mx.id(); m[0] = x; m[5] = y; m[10] = z; return m; },
  R(axis, a) { const m = Mx.id(), c = Math.cos(a), s = Math.sin(a), [i, j] = axis === 'x' ? [5, 10] : axis === 'y' ? [0, 10] : [0, 5];
    m[i] = c; m[j] = c; if (axis === 'x') { m[6] = s; m[9] = -s; } else if (axis === 'y') { m[2] = -s; m[8] = s; } else { m[1] = s; m[4] = -s; } return m; },
  chain: (...ms) => ms.reduce((a, b) => Mx.mul(a, b)),
  point(m, p) { return [0, 1, 2].map(r => m[r] * p[0] + m[4 + r] * p[1] + m[8 + r] * p[2] + m[12 + r]); },
  persp(fov, asp, n, f) { const t = 1 / Math.tan(fov / 2), m = new Float32Array(16); m[0] = t / asp; m[5] = t; m[10] = (f + n) / (n - f); m[11] = -1; m[14] = 2 * f * n / (n - f); return m; },
  look(e, t, u) {
    const sub = (a, b) => a.map((v, i) => v - b[i]), norm = a => { const l = Math.hypot(...a); return a.map(v => v / l); }, cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    const z = norm(sub(e, t)), x = norm(cross(u, z)), y = cross(z, x);
    return new Float32Array([x[0], y[0], z[0], 0, x[1], y[1], z[1], 0, x[2], y[2], z[2], 0, -dot(x, e), -dot(y, e), -dot(z, e), 1]);
  },
  invert(a) {
    const i = new Float32Array(16);
    i[0] = a[5]*a[10]*a[15]-a[5]*a[11]*a[14]-a[9]*a[6]*a[15]+a[9]*a[7]*a[14]+a[13]*a[6]*a[11]-a[13]*a[7]*a[10];
    i[4] = -a[4]*a[10]*a[15]+a[4]*a[11]*a[14]+a[8]*a[6]*a[15]-a[8]*a[7]*a[14]-a[12]*a[6]*a[11]+a[12]*a[7]*a[10];
    i[8] = a[4]*a[9]*a[15]-a[4]*a[11]*a[13]-a[8]*a[5]*a[15]+a[8]*a[7]*a[13]+a[12]*a[5]*a[11]-a[12]*a[7]*a[9];
    i[12] = -a[4]*a[9]*a[14]+a[4]*a[10]*a[13]+a[8]*a[5]*a[14]-a[8]*a[6]*a[13]-a[12]*a[5]*a[10]+a[12]*a[6]*a[9];
    i[1] = -a[1]*a[10]*a[15]+a[1]*a[11]*a[14]+a[9]*a[2]*a[15]-a[9]*a[3]*a[14]-a[13]*a[2]*a[11]+a[13]*a[3]*a[10];
    i[5] = a[0]*a[10]*a[15]-a[0]*a[11]*a[14]-a[8]*a[2]*a[15]+a[8]*a[3]*a[14]+a[12]*a[2]*a[11]-a[12]*a[3]*a[10];
    i[9] = -a[0]*a[9]*a[15]+a[0]*a[11]*a[13]+a[8]*a[1]*a[15]-a[8]*a[3]*a[13]-a[12]*a[1]*a[11]+a[12]*a[3]*a[9];
    i[13] = a[0]*a[9]*a[14]-a[0]*a[10]*a[13]-a[8]*a[1]*a[14]+a[8]*a[2]*a[13]+a[12]*a[1]*a[10]-a[12]*a[2]*a[9];
    i[2] = a[1]*a[6]*a[15]-a[1]*a[7]*a[14]-a[5]*a[2]*a[15]+a[5]*a[3]*a[14]+a[13]*a[2]*a[7]-a[13]*a[3]*a[6];
    i[6] = -a[0]*a[6]*a[15]+a[0]*a[7]*a[14]+a[4]*a[2]*a[15]-a[4]*a[3]*a[14]-a[12]*a[2]*a[7]+a[12]*a[3]*a[6];
    i[10] = a[0]*a[5]*a[15]-a[0]*a[7]*a[13]-a[4]*a[1]*a[15]+a[4]*a[3]*a[13]+a[12]*a[1]*a[7]-a[12]*a[3]*a[5];
    i[14] = -a[0]*a[5]*a[14]+a[0]*a[6]*a[13]+a[4]*a[1]*a[14]-a[4]*a[2]*a[13]-a[12]*a[1]*a[6]+a[12]*a[2]*a[5];
    i[3] = -a[1]*a[6]*a[11]+a[1]*a[7]*a[10]+a[5]*a[2]*a[11]-a[5]*a[3]*a[10]-a[9]*a[2]*a[7]+a[9]*a[3]*a[6];
    i[7] = a[0]*a[6]*a[11]-a[0]*a[7]*a[10]-a[4]*a[2]*a[11]+a[4]*a[3]*a[10]+a[8]*a[2]*a[7]-a[8]*a[3]*a[6];
    i[11] = -a[0]*a[5]*a[11]+a[0]*a[7]*a[9]+a[4]*a[1]*a[11]-a[4]*a[3]*a[9]-a[8]*a[1]*a[7]+a[8]*a[3]*a[5];
    i[15] = a[0]*a[5]*a[10]-a[0]*a[6]*a[9]-a[4]*a[1]*a[10]+a[4]*a[2]*a[9]+a[8]*a[1]*a[6]-a[8]*a[2]*a[5];
    const det = a[0] * i[0] + a[1] * i[4] + a[2] * i[8] + a[3] * i[12];
    return i.map(v => v / det);
  }
};

const ease = u => u < 0 ? 0 : u > 1 ? 1 : u * u * (3 - 2 * u);
const bump = u => Math.sin(Math.PI * Math.min(1, Math.max(0, u)));
const TAU = Math.PI * 2;
const hold = (u, k = .16) => ease(u / k) * ease((1 - u) / k); // 0, up to 1, stays there, back to 0
// Each stunt gives, for 0..1 through it: roll (about his flight line), pitch (nose up is negative), yaw (nose to the side),
// off = a shift away from his usual place, and arms = [left out, left forward, right out, right forward], angles that bring
// them out of the Superman pose. look = how far the camera turns after him; boom = the moment of a sonic boom.
const STUNTS = {
  roll: { len: 1.4, at: u => ({ roll: ease(u) * TAU, off: [0, bump(u) * .5, 0] }) },
  loop: { len: 3, at: u => { const a = ease(u) * TAU; return { pitch: -a, off: [0, 1.25 * (1 - Math.cos(a)), 1.1 * Math.sin(a)] }; } },
  dive: { len: 3.6, at: u => { const d = bump(u) ** 2; return { roll: Math.sin(u * TAU) * .25, pitch: Math.sin(u * TAU) * .75, off: [0, -2.4 * d, 0] }; } },
  corkscrew: { len: 3, at: u => { const a = ease(u) * TAU * 2; return { roll: a, off: [Math.sin(a) * .9 * bump(u), (1 - Math.cos(a)) * .5 * bump(u), 0] }; } },
  swoop: { len: 4.2, at: u => { const s = Math.sin(u * TAU); return { roll: -s * .9, yaw: Math.cos(u * TAU) * .4 * bump(u), off: [s * 2 * bump(u), 0, 0] }; } },
  // straight up out of the picture, over the top, and back down into his place
  rocket: { len: 5, look: .25, at: u => {
    const up = ease(u / .5), down = ease((u - .5) / .42);
    return u < .5 ? { pitch: -1.45 * ease(u / .16), roll: up * up * TAU * 2, off: [0, 9 * up * up, 0] }
      : { pitch: 1.3 * (1 - ease((u - .68) / .32)), off: [0, 9 * (1 - down), -3 * (1 - down)] }; } },
  // rushes past the camera, then catches up again from far behind
  flypast: { len: 5, look: 0, boom: .16, at: u => {
    if (u < .34) { const k = ease(u / .34) ** 2; return { roll: -k * 1.1, off: [1.1 * Math.min(1, k * 2.2), -.15 + .15 * (1 - k), 9 * k] }; }
    const k = 1 - Math.pow(1 - (u - .34) / .66, 3); return { roll: (1 - k) * TAU, off: [-9 * (1 - k), 5 * (1 - k), -75 * (1 - k)] }; } },
  // rears up like a fighter jet, brakes, and tips back into flight
  cobra: { len: 3, at: u => { const k = ease(u / .3) * (1 - ease((u - .5) / .4)); return { pitch: -1.9 * k, off: [0, .7 * k, -1.8 * k], arms: [1.4 * k, 0, 1.2 * k, 0] }; } },
  // a flat spin with his arms out, like a helicopter
  helicopter: { len: 3.6, at: u => { const k = hold(u); return { yaw: ease(u) * TAU * 4, off: [0, .8 * k, 0], arms: [1.5 * k, 0, 1.45 * k, 0] }; } },
  somersaults: { len: 2.6, at: u => ({ pitch: ease(u) * TAU * 3, off: [0, 1.1 * bump(u), 0] }) },
  // turns over and floats along on his back for a while, doing a lazy backstroke
  backstroke: { len: 7, at: u => { const k = hold(u, .13); return { roll: Math.PI * (ease(u / .13) + ease((u - .87) / .13)), off: [0, .15 * Math.sin(u * TAU * 3) * k, 0],
    arms: [0, -ease((u - .13) / .74) * TAU * 3, 0, -ease((u - .13) / .74) * TAU * 3] }; } },
  // a wide circle, away to one side and round again
  circle: { len: 6, look: .5, at: u => { const a = ease(u) * TAU; return { yaw: a, roll: -.95 * hold(u), off: [3.2 * (1 - Math.cos(a)), .4 * Math.sin(a), 1.5 * Math.sin(a) - 2.5 * (1 - Math.cos(a))] }; } },
  eight: { len: 7, look: .4, at: u => { const a = ease(u) * TAU, e = bump(u); return { yaw: 1.1 * Math.cos(a) * hold(u), roll: -1.1 * Math.sin(a) - .3 * e * Math.cos(a), off: [2.4 * Math.sin(a), .9 * Math.sin(a * 2), -1.4 * e] }; } },
  // up and down through the air like a dolphin
  dolphin: { len: 5, at: u => { const k = hold(u), a = u * TAU * 3; return { pitch: -.75 * Math.cos(a) * k, off: [0, .95 * Math.sin(a) * k, 0] }; } },
  // on his side, first one way and then the other
  knife: { len: 4.4, at: u => { const s = ease(u / .18) - 2 * ease((u - .42) / .16) + ease((u - .82) / .18); return { roll: s * Math.PI / 2, off: [-s * .9, 0, 0] }; } },
  // climbs until he runs out of speed, tumbles down with flailing arms, and catches himself
  stall: { len: 6, look: .45, at: u => {
    const up = ease(u / .3), fall = ease((u - .36) / .34), back = ease((u - .7) / .3), k = up * (1 - ease((u - .66) / .2)), fl = bump((u - .34) / .38);
    return { pitch: -1.35 * up * (1 - fall) + fall * TAU * 2 + .6 * bump((u - .68) / .32), roll: Math.sin(fall * 9) * .6 * fl,
      off: [.3 * fl * Math.sin(u * 40), 2.3 * up - 4 * fall + 1.7 * back, -.8 * k], arms: [fl * (1.4 + .6 * Math.sin(u * 95)), 0, fl * (1.5 + .6 * Math.cos(u * 88)), 0] }; } },
  // turns to you, waves, and flies on
  wave: { len: 4.4, at: u => { const k = hold(u); return { pitch: -.95 * k, yaw: .1 * k, off: [0, .15 * k, .5 * k], arms: [2.75 * k, 0, k * (2.55 + .38 * Math.sin(u * TAU * 7)), 0] }; } },
  // holds back, then breaks the sound barrier
  boom: { len: 3.8, boom: .42, at: u => { const b = ease(u / .34) * (1 - ease((u - .38) / .1)), g = ease((u - .38) / .1) * (1 - ease((u - .6) / .4)); return { roll: ease((u - .4) / .3) * TAU, pitch: -.15 * b, off: [0, 0, -2.6 * b + 1.7 * g] }; } },
  // stands up in the air, one fist raised, and turns once round to be admired
  hero: { len: 4.6, at: u => { const k = hold(u, .2); return { pitch: -1.47 * k, yaw: ease(u / .8) * TAU, off: [0, -.25 * k, -.4 * k], arms: [0, 0, .75 * k, 0] }; } }
};
class Flight {
  constructor({ headY = 1.53 } = {}) {
    this.headY = headY; this.lookX = 0; this.lookY = 0; this.pressed = false; this.screenPos = [0, 0, .55];
    this.camK = +new URLSearchParams(location.search).get('camk') || 1; // closer camera, for checking details
    this.stunt = null; this.next = 35 + Math.random() * 40; // seconds until he does something on his own
    const q = new URLSearchParams(location.search).get('stunt'); this.held = new URLSearchParams(location.search).has('hold'); if (q && STUNTS[q]) this.start(q, +new URLSearchParams(location.search).get('at') || 0);
  }
  start(name, u = 0) { this.stunt = { name, u }; }
  startAny() {
    if (!this.bag?.length) { this.bag = Object.keys(STUNTS); for (let i = this.bag.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [this.bag[i], this.bag[j]] = [this.bag[j], this.bag[i]]; } }
    this.start(this.bag.pop());
  }
  update(dt, time) {
    const mx = mouse.inside ? mouse.x * 2 - 1 : 0, my = mouse.inside ? 1 - mouse.y * 2 : 0, k = 1 - Math.exp(-dt * 2.5);
    this.lookX += (mx - this.lookX) * k; this.lookY += (my - this.lookY) * k;
    const [sx, sy, sr] = this.screenPos, over = mouse.inside && Math.hypot((mx - sx) * innerWidth / innerHeight, my - sy) < sr;
    grab(over);
    if (over && mouse.down && !this.pressed && !this.stunt) this.startAny();
    this.pressed = mouse.down;
    if (!this.stunt && (this.next -= dt) <= 0) {
      this.startAny(); this.next = 30 + Math.random() * 40;
    }
    let s = {}, look = .6; this.boomed = false;
    if (this.stunt) {
      const st = STUNTS[this.stunt.name], u = this.stunt.u; s = st.at(u); look = st.look ?? .6; if (!this.held) this.stunt.u += dt / st.len;
      this.boomed = st.boom > u && st.boom <= this.stunt.u; // the camera is told the moment it happens
      if (this.stunt.u >= 1) this.stunt = null;
    }
    const { roll = 0, pitch = 0, yaw = 0, off = [0, 0, 0], arms = [0, 0, 0, 0] } = s;
    const bob = Math.sin(time * 1.1) * .35 + Math.sin(time * .37) * .5;
    const base = [Math.sin(time * .21) * 1.2, 128 + bob, 0];
    const emil = base.map((v, i) => v + off[i]);
    const bank = -this.lookX * .35 + Math.sin(time * .5) * .06;
    // the camera follows his usual line, not the stunt, so you see him leave it and come back
    const ck = this.camK, cam = [base[0] + (1.05 + Math.sin(time * .13) * .25) * ck, base[1] - .12 * ck - bob * .4, base[2] + 4.7 * ck];
    const target = [base[0] - .1 + off[0] * look, base[1] + .1 + off[1] * look, base[2] + .3 + off[2] * Math.min(.3, look)];
    const body = Mx.chain(Mx.T(...emil), Mx.R('y', yaw), Mx.R('x', pitch), Mx.R('z', bank + roll),
      Mx.R('x', Math.PI / 2 - .10 + this.lookY * .08 + Math.sin(time * 1.1) * .03), Mx.T(0, -1.1, 0));
    // lying flat he bends his head back to look ahead; the more upright he is, the less he has to
    const head = Mx.chain(body, Mx.T(0, this.headY, 0), Mx.R('y', -this.lookX * .35), Mx.R('x', -1.18 * (1 - .95 * Math.max(0, -Math.sin(pitch))) - this.lookY * .15));
    const speed = this.stunt ? 1.6 : 1;
    const tie = [.55 + .2 * Math.sin(time * 11 * speed), .14 * Math.sin(time * 7.3 * speed)];
    this.emil = emil;
    return { arms, off, cam, target, body, head, tie, emil, base, time };
  }
  screen(VP) { // where he is on the screen, for clicks
    const e = this.emil, c = Mx.point(VP, e), w = VP[3] * e[0] + VP[7] * e[1] + VP[11] * e[2] + VP[15];
    this.screenPos = [c[0] / w, c[1] / w, .55];
  }
}
