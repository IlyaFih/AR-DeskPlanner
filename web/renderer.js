// Column-major matrices. All rendering, projected labels and hit tests share the same transform.
const SceneMath = (()=>{
  const mul=(a,b)=>Array.from({length:16},(_,i)=>{
    const r=i%4,c=i-r;
    return a[r]*b[c]+a[4+r]*b[c+1]+a[8+r]*b[c+2]+a[12+r]*b[c+3];
  });
  const point=(m,[x,y,z])=>{
    const v=[0,1,2,3].map(i=>m[i]*x+m[i+4]*y+m[i+8]*z+m[i+12]);
    return [v[0]/v[3],v[1]/v[3],v[2]/v[3],v[3]];
  };
  function inverse(m) {
    const rows=[0,1,2,3].map(r=>[0,1,2,3].map(c=>m[c*4+r]).concat([0,1,2,3].map(c=>Number(c===r))));
    for(let i=0;i<4;i++) {
      let best=i;
      for(let j=i+1;j<4;j++) if(Math.abs(rows[j][i])>Math.abs(rows[best][i]))best=j;
      [rows[i],rows[best]]=[rows[best],rows[i]];
      const k=rows[i][i]; if(Math.abs(k)<1e-10)return null;
      rows[i]=rows[i].map(n=>n/k);
      for(let j=0;j<4;j++)if(j!==i) {
        const f=rows[j][i]; rows[j]=rows[j].map((n,t)=>n-f*rows[i][t]);
      }
    }
    return m.map((_,i)=>rows[i%4][4+Math.floor(i/4)]);
  }
  function model(x=0,z=0,a=0,y=0) {
    const c=Math.cos(a), s=Math.sin(a);
    return [c,0,-s,0,0,1,0,0,s,0,c,0,x,y,z,1];
  }
  function studio(aspect,angle,tilt,zoom,offsetX,offsetY) {
    const c=Math.cos(angle),s=Math.sin(angle),t=Math.sin(tilt),v=Math.cos(tilt);
    const dist=1.94/zoom;
    const view=[c,-s*t,s*v,0, 0,v,t,0, -s,-c*t,c*v,0, 0,.048*v,.048*t-dist,1];
    const f=Math.min(2.58,1.63*aspect);
    const projection=[f/aspect,0,0,0,0,f,0,0,offsetX,offsetY,-1.005,-1,0,0,-.10025,0];
    return mul(projection,view);
  }
  return {mul,point,inverse,model,studio};
})();

function setupRenderer(canvas) {
  const {mul,model}=SceneMath;
  const gl=canvas.getContext('webgl',{antialias:true,alpha:true,premultipliedAlpha:true});
  if(!gl)throw Error('Для просмотра нужен WebGL. Включите аппаратное ускорение.');
  const vertex=`
  attribute vec3 p,n,c;
  attribute float mat;
  attribute vec2 coord;
  uniform mat4 world,vp;
  varying vec3 normal,col,pos;
  varying vec2 uv;
  varying float kind;
  void main() {
    vec4 wp=world*vec4(p,1.);
    normal=mat3(world)*n;
    pos=wp.xyz;
    col=c;
    kind=mat;
    uv=coord;
    gl_Position=vp*wp;
  }`;
  const fragment=`
  precision highp float;
  varying vec3 normal,col,pos;
  varying vec2 uv;
  varying float kind;
  uniform vec3 wood,tint;
  uniform float room;
  float hill(float y){return smoothstep(-.003,.003,y);}
  void main() {
    vec3 n=normalize(normal);
    float diffuse=max(0.,dot(n,normalize(vec3(-.6,.98,.44))));
    vec3 base=col;
    if(kind>0.5 && kind<3.5) {
      float g=sin(pos.z*515.+sin(pos.x*10.)*1.35+sin(pos.z*81.+.3)*2.);
      base=wood*(1.+g*.014)*(kind<1.5?1.:(kind<2.5?.92:.78));
    }
    vec3 color=base*(.74+.12*n.y+.31*diffuse)+vec3(.012,.017,.024)*(1.-diffuse);
    if(room>.5) {
      float window=1.-smoothstep(.42,2.0,length((pos.xy-vec2(-1.,.34))*vec2(.65,1.)));
      color=base*(.88+.09*n.y+.1*diffuse+window*.10);
      if(pos.y<-.743) {
        float ao=1.-smoothstep(.55,1.22,length((pos.xz-vec2(.14,-.07))*vec2(1.05,1.65)));
        color*=1.-.21*ao;
      }
    }
    if(kind>3.5)color=vec3(.28,.92,.79);
    if(kind>4.5) {
      vec2 q=uv;
      float sun=1.-smoothstep(.138,.143,length((q-vec2(.715,.653))*vec2(1.77,1.)));
      color=mix(vec3(1.,.796,.60),vec3(.44,.77,.79),q.y);
      color=mix(color,vec3(1.,.98,.83),sun);
      float a=.51+.116*sin(q.x*5.+.6)+.065*cos(q.x*11.+2.);
      float b=.36+.108*cos(q.x*5.+1.8)+.026*sin(q.x*14.);
      float d=.20+.105*sin(q.x*5.+.49);
      color=mix(color,vec3(.40,.69,.66),hill(a-q.y));
      color=mix(color,vec3(.115,.47,.49),hill(b-q.y));
      color=mix(color,vec3(.047,.255,.292),hill(d-q.y));
      color=mix(color,vec3(.035,.16,.22),hill(.085-.081*sin(q.x*4.+.55)-q.y));
    }
    if(kind>5.5) {
      vec2 a=abs(2.*uv-1.);
      if(kind<6.5) {
        float alpha=.33*(1.-smoothstep(.48,1.,max(a.x,a.y)));
        gl_FragColor=vec4(vec3(.016,.039,.048),alpha); return;
      }
      float edge=smoothstep(.925,.95,max(a.x,a.y));
      gl_FragColor=vec4(col,.135+edge*.84); return;
    }
    gl_FragColor=vec4(mix(color,tint,.24*step(.01,length(tint))),1.);
  }`;
  const program=gl.createProgram();
  for(const [type,src] of [[gl.VERTEX_SHADER,vertex],[gl.FRAGMENT_SHADER,fragment]]) {
    const shader=gl.createShader(type);
    gl.shaderSource(shader,src); gl.compileShader(shader);
    if(!gl.getShaderParameter(shader,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(shader));
    gl.attachShader(program,shader);
  }
  gl.linkProgram(program);
  if(!gl.getProgramParameter(program,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(program));
  gl.useProgram(program);
  const u={};
  for(const k of ['vp','world','room','tint','wood'])u[k]=gl.getUniformLocation(program,k);
  const batches={}; let geom;
  const group=id=>{geom=batches[id]=[];};
  const specials=['','wood','grain','edge','glow','screen','shadow','zone'];
  const rgb=color=>[1,3,5].map(i=>parseInt(color.slice(i,i+2),16)/255);
  function shape(x,y,z,color,ry,rx,rz,kind=0) {
    const type=kind||Math.max(0,specials.indexOf(color));
    const col=color[0]==='#'?rgb(color):[0,0,0];
    const [cy,cx,cz]=[ry,rx,rz].map(Math.cos),[sy,sx,sz]=[ry,rx,rz].map(Math.sin);
    function rot([a,b,c]) {
      const i=cz*a-sz*b,j=sz*a+cz*b,k=j*sx+c*cx;
      return [i*cy+k*sy,j*cx-c*sx,k*cy-i*sy];
    }
    return (p,n,s=0,t=0)=>{
      const [a,b,c]=rot(p);
      geom.push(a+x,b+y,c+z,...rot(n),...col,type,s,t);
    };
  }
  function face(v,a,b,c,d,n) {
    v(a,n);v(b,n,1,0);v(c,n,1,1);v(a,n);v(c,n,1,1);v(d,n,0,1);
  }
  function box(x,y,z,w,h,d,color,ry=0,rx=0,rz=0) {
    const v=shape(x,y,z,color,ry,rx,rz),a=w/2,b=h/2,c=d/2;
    for(const s of [-1,1]) {
      face(v,[-a,-b,c*s],[a,-b,c*s],[a,b,c*s],[-a,b,c*s],[0,0,s]);
      face(v,[a*s,-b,-c],[a*s,-b,c],[a*s,b,c],[a*s,b,-c],[s,0,0]);
      face(v,[-a,b*s,-c],[a,b*s,-c],[a,b*s,c],[-a,b*s,c],[0,s,0]);
    }
  }
  function cylinder(x,y,z,r,h,color,count=32,rx=0,rz=0) {
    const v=shape(x,y,z,color,0,rx,rz);
    for(let i=0;i<count;i++) {
      const a=i*2*Math.PI/count,b=(i+1)*2*Math.PI/count;
      const X=r*Math.cos(a),Z=r*Math.sin(a),U=r*Math.cos(b),V=r*Math.sin(b),t=h/2;
      face(v,[X,-t,Z],[U,-t,V],[U,t,V],[X,t,Z],[Math.cos((a+b)*.5),0,Math.sin((a+b)*.5)]);
      for(const s of [-1,1]) {
        const n=[0,s,0];v([0,t*s,0],n);v([X,t*s,Z],n);v([U,t*s,V],n);
      }
    }
  }
  function ball(x,y,z,w,h,d,color) {
    const v=shape(x,y,z,color,0,0,0);
    function emit(i,j) {
      const a=i*Math.PI/9,b=j*Math.PI/10;
      const m=Math.cos(a)*Math.sin(b),n=Math.cos(b),l=Math.sin(a)*Math.sin(b);
      v([m*w*.5,n*h*.5,l*d*.5],[m/w,n/h,l/d]);
    }
    for(let i=0;i<18;i++)for(let j=0;j<10;j++) {
      emit(i,j);emit(i+1,j);emit(i,j+1);emit(i+1,j);emit(i+1,j+1);emit(i,j+1);
    }
  }
  buildModels({group,box,cylinder,ball});
  for(const [name,col] of [['shadow','#000000'],['focus','#009c81'],['issue','#ff4b32'],['floor','#29dbc1']]) {
    group(name);
    face(shape(0,0,0,col,0,0,0,name==='shadow'?6:7),[-.5,0,-.5],[.5,0,-.5],[.5,0,.5],[-.5,0,.5],[0,1,0]);
  }
  // One static vertex buffer, one draw call per model, irrespective of how many keys or fan blades it contains.
  const ranges={}; let count=0;
  for(const [key,data] of Object.entries(batches)){ranges[key]=[count/12,data.length/12];count+=data.length;}
  const buf=new Float32Array(count);
  for(const [key,data] of Object.entries(batches)){buf.set(data,ranges[key][0]*12);delete batches[key];}
  gl.bindBuffer(gl.ARRAY_BUFFER,gl.createBuffer());
  gl.bufferData(gl.ARRAY_BUFFER,buf,gl.STATIC_DRAW);
  for(const [attr,len,offset] of [['p',3,0],['n',3,3],['c',3,6],['mat',1,9],['coord',2,10]]) {
    const id=gl.getAttribLocation(program,attr);
    gl.enableVertexAttribArray(id); gl.vertexAttribPointer(id,len,gl.FLOAT,false,48,offset*4);
  }
  gl.enable(gl.DEPTH_TEST);
  gl.blendFuncSeparate(gl.SRC_ALPHA,gl.ONE_MINUS_SRC_ALPHA,gl.ONE,gl.ONE_MINUS_SRC_ALPHA);
  function draw(name,world,err=false) {
    gl.uniform1f(u.room,name==='room'?1:0);
    gl.uniform3fv(u.tint,err?[1,.12,.02]:[0,0,0]);
    gl.uniformMatrix4fv(u.world,false,world);
    gl.drawArrays(gl.TRIANGLES,...ranges[name]);
  }
  return function render(vp,state,result,selected,mode,footprints) {
    const ratio=Math.min(window.devicePixelRatio||1,2,2048/canvas.clientWidth);
    const w=Math.round(canvas.clientWidth*ratio),h=Math.round(canvas.clientHeight*ratio);
    if(canvas.width!==w||canvas.height!==h){canvas.width=w;canvas.height=h;}
    gl.viewport(0,0,w,h);
    gl.clearColor(0,0,0,0);
    gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
    if(!vp)return null;
    const desk=model(0,0,state.yaw);
    const screen=mul(vp,desk);
    gl.uniformMatrix4fv(u.vp,false,vp);
    gl.uniform3fv(u.wood,rgb(['#DEAC76','#825540','#D1DAD9'][state.finish]));
    function patch(type,m,width,depth) {
      const mat=m.slice();
      for(let i=0;i<3;i++){mat[i]*=width;mat[i+8]*=depth;}
      draw(type,mul(desk,mat));
    }
    if(mode==='ready'){
      gl.enable(gl.BLEND);
      patch('floor',model(0,0,0,-.749),1.20,.60);
      gl.disable(gl.BLEND);
      return screen;
    }
    if(mode==='studio')draw('room',model());
    draw('desk',desk);
    const issue=id=>result.errors.some(e=>e.ids.includes(id));
    for(const [id,p] of Object.entries(state.items))
      draw(id==='monitor'?id+state.size:id,mul(desk,model(p.x,p.z,p.a)),issue(id));
    gl.enable(gl.BLEND);
    gl.depthMask(false);
    patch('shadow',model(0,0,0,-.747),1.48,.93);
    const sizes={monitor:[.24,{24:.18,27:.22,32:.24}[state.size]],pc:[.22,.44],keyboard:[.44,.15],mouse:[.068,.115]};
    for(const [id,p] of Object.entries(state.items)) {
      let [w,d]=sizes[id];
      patch('shadow',model(p.x+.009,p.z+.004,p.a,.0007),w*1.32,d*1.31);
      if(selected===id||issue(id)||footprints) {
        const mouse=id==='mouse';
        patch(issue(id)?'issue':'focus',model(p.x,p.z,mouse?0:p.a,.0012),mouse?.2:w+.022,mouse?.2:d+.022);
      }
    }
    gl.depthMask(true);gl.disable(gl.BLEND);
    return screen;
  };
}
