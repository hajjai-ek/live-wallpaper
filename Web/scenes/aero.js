// Shared GLSL for the realistic "Aero" scenes: a physically-flavoured sky, a cloud layer, filmic tone mapping,
// and soap-bubble optics (thin-film interference). Colours are worked out in linear light; aeroOut() turns
// them into screen colours at the end.
const AERO = `
vec3 aces(vec3 x){ return clamp((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14),0.,1.); }
vec3 aeroOut(vec3 c){ return pow(aces(c),vec3(1./2.2)); }
vec3 skyCol(vec3 rd,vec3 sun){
  float y=max(rd.y,0.);
  vec3 c=mix(vec3(.42,.62,.88),vec3(.035,.15,.55),pow(y,.55));      // horizon to zenith
  float s=max(dot(rd,sun),0.);
  c+=vec3(1.,.85,.62)*(pow(s,5.)*.22+pow(s,48.)*.55);                // glow round the sun
  c=mix(c,vec3(.66,.78,.92),exp(-y*20.)*.45);                         // milky haze low down
  return c;
}
vec3 sunDisk(vec3 rd,vec3 sun){ return vec3(1.,.93,.82)*smoothstep(.99990,.99996,dot(rd,sun))*60.; }
// a layer of fair-weather clouds high above; returns colour and coverage
vec4 cloudLayer(vec3 ro,vec3 rd,vec3 sun,float cover){
  if(rd.y<.012) return vec4(0.);
  vec2 p=(ro.xz+rd.xz*(1100.-ro.y)/rd.y)*.00105-vec2(iTime*.0045,iTime*.0015); // with the wind that bends the grass and carries the bubbles
  float d=fbm(p)+.35*(noise(p*5.3)-.5);
  float a=smoothstep(cover,cover+.20,d);
  if(a<=0.) return vec4(0.);
  float l=fbm(p+sun.xz*.045)+.35*(noise((p+sun.xz*.045)*5.3)-.5);
  float lit=clamp(.55+(d-l)*5.,.18,1.);                               // sides facing the sun are brighter
  vec3 c=mix(vec3(.34,.42,.56),vec3(1.25,1.2,1.12),lit);
  c*=mix(1.,.78,smoothstep(cover+.15,cover+.45,d));                   // thick cores are greyer underneath
  c+=vec3(1.,.85,.6)*pow(max(dot(rd,sun),0.),10.)*(1.-a)*1.5;         // silver lining
  a*=smoothstep(.012,.10,rd.y);
  return vec4(c,a);
}
`;
// Soap bubbles. The scene must define  vec3 env(vec3 dir)  (what a mirror pointing that way would show) before this.
const AERO_BUBBLE = `
// film thickness in nanometres: slow swirls, draining under gravity so the top is thinnest
float filmThick(vec3 q,float seed){
  float t=iTime*.22+seed*17.;
  float sw=noise(vec2(q.x*1.7+t*.6+q.y*1.3,q.y*2.6-t*.35+seed*5.))*.55
          +noise(vec2(q.z*2.1-t*.5,q.y*3.4+q.x*1.4+t*.4))*.30
          +noise(vec2(q.x*5.+q.z*4.,q.y*6.-t*.8))*.15;
  float th=260.+640.*sw+520.*(.5-.5*q.y);
  return th*mix(.10,1.,smoothstep(1.,.55,q.y));
}
// light reflected by a soap film: two reflections that interfere, giving the swirling rainbow colours
vec3 filmRefl(float cosI,float th){
  float n=1.33, cosT=sqrt(max(1.-(1.-cosI*cosI)/(n*n),0.));
  vec3 ph=6.2831853*2.*n*th*cosT/vec3(640.,535.,455.);
  vec3 I=.5-.5*cos(ph);
  float F=.02+.98*pow(1.-cosI,5.);
  return clamp(I*(4.*F+.06),0.,1.);
}
// draws a bubble of radius r at c over the colour already seen along the ray (and in front of tmax)
vec3 soapBubble(vec3 col,vec3 ro,vec3 rd,vec3 c,float r,float seed,float px,float tmax){
  vec3 oc=ro-c; float b=dot(oc,rd), tc=-b; if(tc<0.||tc-r>tmax) return col;
  float dr=sqrt(max(dot(oc,oc)-b*b,0.));
  float cov=clamp((r-dr)/(px*tc)+.5,0.,1.); if(cov<=0.) return col;
  float k=sqrt(max(r*r-dr*dr,0.)), t0=tc-k, t1=tc+k; if(t0>tmax) return col;
  vec3 n0=(ro+rd*t0-c)/r, n1=(c-(ro+rd*t1))/r;
  float c0=clamp(dot(-rd,n0),0.,1.), c1=clamp(dot(-rd,n1),0.,1.);
  vec3 R0=filmRefl(c0,filmThick(n0,seed)), R1=filmRefl(c1,filmThick(-n1,seed));
  if(t1>tmax) R1=vec3(0.);
  vec3 res=col*(1.-R0)*(1.-R1)+env(reflect(rd,n0))*R0+env(reflect(rd,n1))*R1*(1.-R0)*.9;
  return mix(col,res,cov);
}
`;
