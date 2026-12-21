// Runs one GLSL fragment shader over the whole screen.
// A scene defines  vec3 scene(vec2 uv)  where uv.y is -1..1 and uv.x is wider by the aspect ratio.
// Available: iTime, iRes (pixels), iMouse (same space as uv, smoothed), iAspect, and the helpers below.
const LIB = `#version 300 es
precision highp float;
uniform float iTime; uniform vec2 iRes; uniform vec2 iMouse; uniform float iAspect;
out vec4 outColor;
#define PI 3.14159265
float hash(vec2 p){ vec3 q=fract(vec3(p.xyx)*.1031); q+=dot(q,q.yzx+33.33); return fract((q.x+q.y)*q.z); }
vec2 hash2(vec2 p){ vec3 q=fract(vec3(p.xyx)*vec3(.1031,.1030,.0973)); q+=dot(q,q.yzx+33.33); return fract((q.xx+q.yz)*q.zy); }
float noise(vec2 p){ vec2 i=floor(p),f=p-i; f=f*f*(3.-2.*f); // p-i, not fract(p): those can round apart and leave specks
  return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+1.),f.x),f.y); }
float fbm(vec2 p){ float a=.5,s=0.; mat2 m=mat2(1.6,1.2,-1.2,1.6); for(int i=0;i<5;i++){ s+=a*noise(p); p=m*p; a*=.5; } return s; }
mat2 rot(float a){ float c=cos(a),s=sin(a); return mat2(c,-s,s,c); }
// Round twinkling stars on a jittered grid.
vec3 stars(vec2 p,float scale,float density){
  p*=scale; vec2 c=floor(p),f=p-c; float h=hash(c+7.3); if(h>density) return vec3(0);
  vec2 o=.25+.5*hash2(c); float d=length(f-o), b=hash(c+19.7);
  float tw=.75+.25*sin(iTime*(.6+2.*b)+b*40.), px=scale*2./iRes.y;
  float r=mix(.02,.07,b*b*b), g=smoothstep(r+px,max(r-px,0.),d)+.12*b*exp(-d*d*60.);
  return g*tw*(.25+.75*b*b)*mix(vec3(1.,.82,.65),vec3(.7,.83,1.),hash(c+3.1));
}
`;
// opts.still = { scale, linear }: the scene also defines  vec4 still(vec2 uv)  for everything that never moves. It is
// drawn once (in strips, so no frame is slow) into the texture uStill, which scene() then reads.
// opts.frame(set, time, dt, aspect, mouse) may set extra uniforms: set(name, ...numbers) or set(name, array, size).
// opts.canvas is a 2D canvas offered to the shader as uTex; set canvas.dirty = true after drawing on it.
// Keeps a wallpaper from hogging the graphics chip: times the drawing and, when it would take more than `share` of the
// chip, first lowers the frame rate (to 30 at least) and then the resolution (to 65% at least). Several screens share it.
// This is settled in the first seconds from the fastest frames. Later timings mislead: a chip with little to do slows
// its clock, so frames seem to get costlier and the picture would be made worse and worse for nothing. After that (and
// always on a separate graphics card) detail only drops if frames really come late.
function gpuBudget(gl, share = .4, most = 0) { // most: frames per second a slow, calm scene is content with
  const ext = gl.getExtension('EXT_disjoint_timer_query_webgl2');
  const info = gl.getExtension('WEBGL_debug_renderer_info');
  const card = /NVIDIA|GeForce|Radeon (RX|Pro)|Arc\(/i.test(info ? gl.getParameter(info.UNMASKED_RENDERER_WEBGL) : '');
  let rate = 0, slower = 1, last = 0, warm = 0, times = [], open = false, gaps = 0, gapCount = 0, rounds = 0;
  const waiting = [];
  const b = {
    scale: 1, ms: 0, frames: 0, get rate() { return rate; },
    due() { // is it time for another frame? (Date.now, because performance.now follows the speed setting)
      let cap = window.wallpaper?.settings.fps ?? 60; if (most) cap = Math.min(cap || 165, most); rate = Math.max(Math.min(30, cap || 165), (cap || 165) / slower);
      const now = Date.now(); if (now - last < 1000 / rate - 4) return false;
      if (now - last < 500) { gaps += now - last; gapCount++; } // (longer gaps are pauses)
      last = now; b.frames++; return true;
    },
    begin() {
      if (!ext || waiting.length > 3) return;
      const q = gl.createQuery(); gl.beginQuery(ext.TIME_ELAPSED_EXT, q); waiting.push(q); open = true;
    },
    end() {
      if (open) { gl.endQuery(ext.TIME_ELAPSED_EXT); open = false; }
      while (waiting.length && gl.getQueryParameter(waiting[0], gl.QUERY_RESULT_AVAILABLE)) {
        const q = waiting.shift(), ms = gl.getQueryParameter(q, gl.QUERY_RESULT) / 1e6; gl.deleteQuery(q);
        if (!gl.getParameter(ext.GPU_DISJOINT_EXT) && ++warm > 8) times.push(ms);
      }
      if (times.length < 20) return;
      b.ms = times.sort((x, y) => x - y)[1]; times = []; rounds++;
      const late = gapCount > 9 && gaps / gapCount > 1.35 * 1000 / rate; gaps = gapCount = 0;
      let load = b.ms * rate / 1000 / share * (window.wallpaper?.settings.screens || 1); // 1 = exactly on budget
      if (card || rounds > 5) load = late ? 1.5 : .8; // .8 = leave it as it is
      if (load > 1 && rate > 30) { slower *= 2; warm = 0; }
      else if (load > 1.15 && b.scale > .65) { b.scale = Math.max(.65, b.scale / Math.sqrt(load)); warm = 0; }
    }
  };
  return b;
}
function runShader(body, opts = {}) {
  const canvas = document.createElement('canvas');
  canvas.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;display:block';
  document.body.style.cssText = 'margin:0;background:#000;overflow:hidden';
  document.body.append(canvas);
  const gl = canvas.getContext('webgl2', { antialias: false, alpha: false, powerPreference: 'low-power' });
  if (!gl) { window.__shaderError = 'WebGL2 is not available'; return; }
  canvas.addEventListener('webglcontextlost', () => setTimeout(() => location.reload(), 1500));

  const build = main => {
  const prog = gl.createProgram();
  const add = (type, src) => {
    const sh = gl.createShader(type);
    gl.shaderSource(sh, src); gl.compileShader(sh);
    if (!gl.getShaderParameter(sh, gl.COMPILE_STATUS)) window.__shaderError = gl.getShaderInfoLog(sh);
    gl.attachShader(prog, sh);
  };
  add(gl.VERTEX_SHADER, `#version 300 es
    void main(){ gl_Position=vec4(gl_VertexID==1?3.:-1., gl_VertexID==2?3.:-1., 0, 1); }`);
  add(gl.FRAGMENT_SHADER, LIB + (opts.still ? 'uniform sampler2D uStill;\n' : '') + body + `
    void main(){
      vec2 uv=(2.*gl_FragCoord.xy-iRes)/iRes.y;
      ${main}
    }`);
  gl.linkProgram(prog);
  if (!gl.getProgramParameter(prog, gl.LINK_STATUS)) window.__shaderError ||= gl.getProgramInfoLog(prog);
  return prog;
  };
  const prog = build(`vec3 c=scene(uv);
      c+=(hash(gl_FragCoord.xy+fract(iTime)*61.)-.5)/255.; // dithering hides colour banding
      outColor=vec4(clamp(c,0.,1.),1);`);
  let stillProg = null, stillTex = null, stillFb = null, sw = 0, sh = 0, strip = 0;
  const STRIPS = 30;
  if (opts.still) {
    if (!gl.getExtension('EXT_color_buffer_float')) window.__shaderError ||= 'float textures are not available';
    stillProg = build('outColor=still(uv);');
  }
  function drawStill() { // returns true once the whole layer is there
    const k = devicePixelRatio * (window.wallpaper?.settings.quality || 1) * (opts.still.scale || 1);
    const w = Math.max(1, Math.round(innerWidth * k)), h = Math.max(1, Math.round(innerHeight * k));
    gl.activeTexture(gl.TEXTURE1);
    if (w !== sw || h !== sh) {
      sw = w; sh = h; strip = 0;
      gl.deleteTexture(stillTex); gl.deleteFramebuffer(stillFb);
      stillTex = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, stillTex);
      gl.texStorage2D(gl.TEXTURE_2D, 1, opts.still.linear ? gl.RGBA16F : gl.RGBA32F, w, h);
      const fl = opts.still.linear ? gl.LINEAR : gl.NEAREST;
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, fl); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, fl);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      stillFb = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, stillFb);
      gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, stillTex, 0);
    }
    if (strip < STRIPS) {
      gl.bindTexture(gl.TEXTURE_2D, null); gl.bindFramebuffer(gl.FRAMEBUFFER, stillFb); gl.useProgram(stillProg);
      const S = n => gl.getUniformLocation(stillProg, n);
      gl.uniform1f(S('iTime'), 20); gl.uniform2f(S('iRes'), w, h); gl.uniform1f(S('iAspect'), w / h);
      const y0 = Math.floor(h * strip / STRIPS), y1 = Math.floor(h * ++strip / STRIPS);
      gl.viewport(0, 0, w, h); gl.enable(gl.SCISSOR_TEST); gl.scissor(0, y0, w, y1 - y0);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      gl.disable(gl.SCISSOR_TEST); gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.useProgram(prog);
    }
    gl.bindTexture(gl.TEXTURE_2D, stillTex); gl.activeTexture(gl.TEXTURE0);
    return strip >= STRIPS;
  }
  if (window.__shaderError) { console.error(window.__shaderError); return; }
  gl.useProgram(prog);
  const U = n => gl.getUniformLocation(prog, n);
  if (opts.still) gl.uniform1i(U('uStill'), 1);
  const uT = U('iTime'), uR = U('iRes'), uM = U('iMouse'), uA = U('iAspect');

  // Inside the picker's preview there is no app runtime, so fall back to ordinary mouse events.
  const mouse = window.wallpaper?.mouse || { x: .5, y: .5 };
  if (!window.wallpaper) addEventListener('mousemove', e => { mouse.x = e.clientX / innerWidth; mouse.y = e.clientY / innerHeight; });

  const locs = {};
  const set = (name, v, ...rest) => {
    const l = locs[name] ??= U(name);
    if (Array.isArray(v)) gl['uniform' + rest[0] + 'fv'](l, v);
    else gl['uniform' + (rest.length + 1) + 'f'](l, v, ...rest);
  };
  if (opts.canvas) {
    gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    opts.canvas.dirty = true;
  }

  const budget = window.__budget = gpuBudget(gl, .4, opts.fps);
  let mx = 0, my = 0, prev = 0, time = +new URLSearchParams(location.search).get('time') || 20; // (?time= is for tests)
  requestAnimationFrame(function frame(t) {
    requestAnimationFrame(frame);
    if (!budget.due()) return;
    if (opts.still && !drawStill()) return;
    const dt = prev ? Math.min(t - prev, 100) / 1000 : 0; prev = t;
    time += dt;
    if (time > 7200) time = 20; // keep the number small enough for precise float maths on the GPU
    const k = devicePixelRatio * (window.wallpaper?.settings.quality || 1) * (opts.scale || 1) * budget.scale; // opts.scale < 1 for costly scenes
    const w = Math.max(1, Math.round(innerWidth * k)), h = Math.max(1, Math.round(innerHeight * k));
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
    const asp = w / h, ease = 1 - Math.exp(-dt * 4);
    mx += ((mouse.x * 2 - 1) * asp - mx) * ease;
    my += ((1 - mouse.y * 2) - my) * ease;
    gl.viewport(0, 0, w, h);
    gl.uniform1f(uT, time); gl.uniform2f(uR, w, h); gl.uniform2f(uM, mx, my); gl.uniform1f(uA, asp);
    opts.frame?.(set, time, dt, asp, { x: mx, y: my });
    if (opts.canvas?.dirty) {
      opts.canvas.dirty = false;
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, opts.canvas);
      gl.generateMipmap(gl.TEXTURE_2D);
    }
    budget.begin();
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    budget.end();
  });
}
