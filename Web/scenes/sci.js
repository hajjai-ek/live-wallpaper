// Shared look for the science wallpapers (Helix, Atom, Molecule): a dark gradient with a faint dot grid,
// slow glowing light streaks, drifting specks, and a glossy glass-like material with a soft halo.
const SCI = `
vec3 sciBack(vec2 uv,vec3 c1,vec3 c2,vec3 accent){
  float g=smoothstep(-1.3,1.3,uv.y*.75-uv.x*.35);
  vec3 c=mix(c2,c1,g);
  vec2 f=fract(uv*40.)-.5; c+=accent*smoothstep(.2,.1,length(f))*.03*(.4+.6*g);            // dot grid
  for(int i=0;i<3;i++){ float k=float(i);                                                    // light streaks
    float y=.5*sin(uv.x*(.8+.3*k)+iTime*(.04+.015*k)+k*2.1)+(k-1.)*.38+.2*sin(uv.x*2.1+k*4.);
    float d=abs(uv.y-y); c+=accent*(exp(-d*d*6000.)*.30+exp(-d*d*120.)*.05)*(.55+.45*sin(uv.x*1.2+iTime*.15+k*3.)); }
  for(int i=0;i<2;i++){ float k=float(i);                                                    // drifting specks
    vec2 p=uv*(3.+k*2.5)+vec2(sin(iTime*.05+k)*.3,iTime*(.025+.02*k)); vec2 id=floor(p), o=hash2(id+k*7.);
    float d=length(fract(p)-.2-.6*o); c+=accent*exp(-d*d*700.)*step(.62,hash(id+3.))*(.25+.25*sin(iTime+hash(id)*20.)); }
  return c*(1.-.3*dot(uv*.5,uv*.5));
}
// glossy, slightly see-through shading: diffuse, sharp highlight, bright rim
vec3 glass(vec3 base,vec3 n,vec3 v,vec3 accent){
  vec3 l=normalize(vec3(-.55,.65,-.55)), l2=normalize(vec3(.7,-.2,-.3));
  float dif=max(dot(n,l),0.), fr=pow(1.-max(dot(n,v),0.),2.5);
  float sp=pow(max(dot(reflect(-l,n),v),0.),48.), sp2=pow(max(dot(reflect(-l2,n),v),0.),24.);
  return base*(.20+.85*dif+.22*max(dot(n,l2),0.))+accent*fr*.85+vec3(1.)*sp*.9+accent*sp2*.25;
}
vec3 sciTone(vec3 c){ return 1.-exp(-c*1.35); }
`;
