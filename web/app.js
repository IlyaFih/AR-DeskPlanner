(()=>{
'use strict';
const $=id=>document.getElementById(id);
const all=s=>[...document.querySelectorAll(s)];
const {point,inverse,studio}=SceneMath;
const {create,parse,serialize,pick,validate}=DeskLayout;
const names={monitor:'Монитор',pc:'Системный блок',keyboard:'Клавиатура',mouse:'Мышь',desk:'Стол'};
const finishes=['Дуб','Орех','Иней'];
const widths={24:55,27:62,32:73};
const clamp=(x,a,b)=>Math.max(a,Math.min(x,b));
const number=x=>(Math.round(x*10)/10).toString().replace('.',',');
const canvas=$('scene');
let render;
try{render=setupRenderer(canvas);}catch(e){$('notice').hidden=false;$('notice').textContent=e.message;throw e;}
let state=create(), selected='monitor', footprints=false, result=validate(state);
let view='front', angle=-.23,tilt=.40,zoom=1,screen,dirty=true;
let ar=false, status='studio',arMatrix=null,previousPacket='',lastAR=0;
let messageTimer, audio, measuring=false,frames=0,start=0;
const key='DeskPlanner.plans.v1';
function sound(kind=0) {
  try {
    if(!audio)audio=new AudioContext();
    if(audio.state==='suspended')audio.resume();
    const osc=audio.createOscillator(),gain=audio.createGain(),t=audio.currentTime;
    osc.frequency.value=kind<0?215:kind>0?910:635;
    osc.frequency.exponentialRampToValueAtTime(kind<0?115:kind>0?1160:495,t+.08);
    gain.gain.setValueAtTime(.065,t);gain.gain.exponentialRampToValueAtTime(.0001,t+.11);
    osc.connect(gain);gain.connect(audio.destination);osc.start(t);osc.stop(t+.115);
  }catch(e){ /* Visual feedback remains available if audio is muted. */ }
}
function toast(text,bad=false) {
  clearTimeout(messageTimer);
  $('notice').textContent=text;$('notice').hidden=false;
  $('notice').classList.toggle('bad',bad);
  messageTimer=setTimeout(()=>$('notice').hidden=true,2400);
}
function report(err){
  if(err.kind==='zone')return 'Освободите 20 × 20 см для мыши';
  if(err.kind==='edge')return names[err.ids[0]]+' за краем на '+number(err.cm)+' см';
  return err.ids.map(i=>names[i]).join(' и ').toLowerCase().replace(/^./,s=>s.toUpperCase())+' пересекаются';
}
function caption(){
  if(!result.ok) {
    const err=result.errors[0];
    if(err.kind==='overlap'&&err.ids.join()==='monitor,pc')return 'Пересечение на '+number(-result.gap)+' см';
    return report(err);
  }
  if(selected==='mouse')return 'Зона 20 × 20 см свободна';
  if(selected==='keyboard')return 'Клавиатура в границах стола';
  if(selected==='desk')return 'Высота стола 75 см';
  return result.gap===0?'Монитор касается корпуса':'До корпуса ПК '+number(result.gap)+' см';
}
function sync() {
  result=validate(state);
  $('title').textContent=names[selected];
  $('spec').textContent={monitor:widths[state.size]+' см',pc:'22 × 44 см',keyboard:'44 × 15 см',mouse:'6,8 × 11,5 см',desk:'120 × 60 см'}[selected];
  $('surface').textContent=finishes[state.finish];
  $('angle').textContent=Math.round((selected==='desk'?state.yaw:state.items[selected].a)*180/Math.PI)+'°';
  $('sizes').hidden=selected!=='monitor';
  $('shift').hidden=selected==='desk';
  $('fix').hidden=selected!=='monitor'||state.size!==32;
  $('clearance').textContent=caption();$('clearance').classList.toggle('bad',!result.ok);
  $('label').classList.toggle('bad',!result.ok);
  $('label').textContent=!result.ok?caption():selected==='monitor'?state.size+'″   ·   '+number(result.gap)+' см до ПК':
    selected==='mouse'?'Зона мыши   ·   20 × 20 см':names[selected]+'   ·   '+$('spec').textContent;
  for(const [key,val] of Object.entries({item:selected,size:state.size,finish:state.finish,view})) {
    all('[data-'+key+']').forEach(el=>{
      const active=el.dataset[key]===String(val);el.classList.toggle('on',active);
      el.setAttribute('aria-pressed',String(active));
    });
  }
  $('save').disabled=$('arSave').disabled=!result.ok;
  $('bounds').classList.toggle('on',footprints);
  dirty=true;
}
function change(mutator,rollback=false) {
  const before=JSON.stringify(state);
  mutator();sync();
  if(rollback&&result.errors.some(e=>e.kind==='edge'||(e.kind==='zone'&&e.ids.length===1))) {
    toast(caption(),true);state=JSON.parse(before);sync();sound(-1);return;
  }
  sound(result.ok?0:-1);
}
function projected(x,y,z) {
  const [a,b,,w]=point(screen,[x,y,z]);
  return [(a+1)*innerWidth/2,(1-b)*innerHeight/2,w];
}
function paint(){
  dirty=false;
  let vp=arMatrix;
  if(!ar){
    const portrait=innerWidth<innerHeight, aspect=innerWidth/innerHeight;
    const inset=portrait?0:($('tools').offsetWidth+20)/innerWidth;
    const k=portrait?1.06:Math.min(innerHeight<490?.73:.80,(1-inset)*aspect*.82);
    vp=studio(aspect,angle,tilt,zoom*k,inset,portrait?-.39:.042);
  }
  screen=render(vp,state,result,selected,status,footprints);
  const label=$('label');
  label.hidden=!screen||!['studio','placed'].includes(status);
  if(label.hidden)return;
  const p=state.items[selected]||{x:0,z:.28};
  const height={monitor:.105+widths[state.size]*.005625,keyboard:.04,mouse:.05,pc:.46,desk:.005}[selected];
  const [x,y,w]=projected(p.x,height,p.z);
  const maxX=ar||innerWidth<innerHeight?innerWidth:$('tools').getBoundingClientRect().left;
  const pad=label.offsetWidth*.5+7;
  label.hidden=w<0||x<0||x>innerWidth||y<0||y>innerHeight;
  label.style.left=clamp(x,pad,maxX-pad)+'px';
  const lift=selected==='mouse'||selected==='keyboard'?clamp(.068*innerHeight,26,63):12;
  label.style.top=clamp(y-lift,ar?43:$('bar').getBoundingClientRect().bottom+label.offsetHeight+6,innerHeight-4)+'px';
  if(ar) {
    // The control palette follows the projected desk edge, including when walking around it.
    const [tx,ty]=projected(.63,.14,0);
    const tools=$('tools');
    tools.style.left=clamp(tx+10,6,innerWidth-tools.offsetWidth-6)+'px';
    tools.style.top=clamp(ty-tools.offsetHeight*.47,6,innerHeight-tools.offsetHeight-6)+'px';
  }
}
function track(next,matrix){
  arMatrix=matrix||null;dirty=true;
  if(status===next)return;
  status=next;
  if(status!=='placed'){cancelDrag();$('tools').hidden=true;}
  else $('tools').hidden=false;
  $('scan').hidden=status==='placed';$('target').hidden=status==='placed';
  $('place').hidden=status!=='ready';
  $('hint').textContent={scan:'Медленно наведите камеру на свободный участок пола',ready:'Проверьте контур 120 × 60 см',paused:'Ищу ориентиры. Медленно перемещайте телефон',waiting:'Подключаю камеру…'}[next]||'';
  if(next==='ready'||next==='placed')sound(1);
}
function frame(t) {
  let fresh=false;
  if(ar){
    const data=DeskAR.frame();
    if(data&&data!=='null'&&data!==previousPacket) {
      previousPacket=data;lastAR=t;
      const packet=JSON.parse(data);
      track(packet.status,packet.m);
      fresh=!!packet.m;
    } else if(t-lastAR>1700&&status==='placed')track('paused');
  }
  if(dirty||(measuring&&!ar)) { paint();if(measuring&&(!ar||fresh))frames++; }
  if(measuring&&t-start>=1000) {
    $('fps').textContent=Math.round(1000*frames/(t-start))+' FPS';frames=0;start=t;
  }
  requestAnimationFrame(frame);
}
function leaveAR(){
  ar=false;DeskAR.stop();arMatrix=null;status='studio';previousPacket='';
  $('tools').style.left=$('tools').style.top='';
  $('tools').hidden=$('enterAR').hidden=false;
  $('leaveAR').hidden=$('arActions').hidden=$('target').hidden=$('scan').hidden=true;
  document.body.classList.remove('ar');sync();
}
window.arError=message=>{leaveAR();toast(message,true);sound(-1);};
function beginAR() {
  ar=true;lastAR=performance.now();previousPacket='';
  document.body.classList.add('ar');
  $('enterAR').hidden=true;$('leaveAR').hidden=$('arActions').hidden=false;
  track('waiting');DeskAR.start();
}
function select(id){selected=id;sync();}
function shift(cm){change(()=>{const p=state.items[selected];p.x=Math.round((p.x+cm/100)*1e5)/1e5;},true);}
function rotate(degrees) {
  change(()=>{
    if(selected==='desk')state.yaw+=degrees*Math.PI/180;
    else state.items[selected].a+=degrees*Math.PI/180;
  },true);
}
function setView(id) {
  view=id;
  [angle,tilt,zoom]={front:[-.23,.40,1],side:[-.91,.46,1],top:[0,1.36,1.21]}[id];
  sync();
}
function dialog(title,content,actions=[]) {
  $('heading').textContent=title;$('body').innerHTML=content;
  const foot=document.querySelector('footer');foot.replaceChildren();
  actions.forEach(([text,fn,primary])=>{
    const button=document.createElement('button');button.textContent=text;
    if(primary)button.className='main';
    button.onclick=()=>{if(fn()!==false)close();};foot.append(button);
  });
  $('sheet').hidden=false;document.querySelector('article').scrollTop=0;
}
function close(){$('sheet').hidden=true;}
function intro() {
  const mobile=!!window.DeskAR;
  dialog('Поместится ли монитор 32″?',
    '<p><b>1. Выберите монитор.</b> Сравните три размера. Красная метка покажет пересечение с корпусом.</p>'+
    '<p><b>2. Переместите предмет.</b> Потяните его по столу или используйте стрелки. Для поворота проведите двумя пальцами по кругу.</p>'+
    '<p><b>3. Проверьте результат.</b> Оставьте для мыши 20 × 20 см, выберите отделку и сохраните план.</p>'+
    (mobile?'<p>Для AR направьте телефон на пол и подтвердите контур стола. Осматривайтесь, пока идёте.</p>'+privacy:
    '<small>Сейчас открыт 3D-редактор. Поверните вид, потянув за фон. Масштаб просмотра меняется колёсиком. Камера доступна в Android-приложении.</small>'),
    [...(mobile&&!ar?[['В комнате',beginAR]]:[]),[ar?'Продолжить':'К столу',()=>{},true]]);
}
const privacy='<small>Режим AR использует сервисы Google Play для AR (ARCore). Обработка данных описана в <a href="https://policies.google.com/privacy">политике конфиденциальности Google</a>.</small>';
function readPlans(){
  const raw=JSON.parse(localStorage.getItem(key)||'[]');
  if(!Array.isArray(raw))throw Error();
  return raw;
}
function save(){
  if(!result.ok){toast(caption(),true);return;}
  dialog('Сохранить расстановку','<p>План останется на этом устройстве. После нового запуска AR выберите место на полу заново.</p><input id="name" maxlength="36" aria-label="Название комплекта">',[
    ['Отмена',()=>{}],['Сохранить',()=>{
      try{
        const plans=readPlans(),name=$('name').value.trim();
        if(!name){$('name').focus();return false;}
        if(plans.some(p=>p.name===name)){toast('Такое имя уже есть. Введите другое',true);$('name').select();return false;}
        plans.unshift({name,data:serialize(state)});
        localStorage.setItem(key,JSON.stringify(plans));toast('Сохранено • '+name);sound(1);
      }catch(e){toast('Не удалось записать план. Проверьте хранилище.',true);}
    },true]]);
  let index=1;
  try {const plans=readPlans();while(plans.some(p=>p.name==='Вариант '+index))index++;}catch(e){}
  $('name').value='Вариант '+index;
}
function load(){
  let plans;
  try{plans=readPlans();}catch(e){toast('Хранилище недоступно',true);return;}
  dialog('Мои расстановки',plans.length?'<p>Выберите комплект для текущего стола.</p>':'<p>Пока нет сохранённых вариантов. Настройте стол и нажмите «Сохранить».</p>');
  plans.forEach(p=>{
    const button=document.createElement('button');button.className='slot';
    button.textContent=p.name;
    let data;
    try{data=parse(p.data);}catch(e){button.disabled=true;button.textContent+=' • повреждён';}
    if(data) {
      const tag=document.createElement('span');tag.textContent=data.size+'″  ·  '+finishes[data.finish];button.append(tag);
      button.onclick=()=>{state=data;select('monitor');close();toast('Открыт план «'+p.name+'»');sound(1);};
    }
    $('body').append(button);
  });
}
function bind(id,fn){$(id).onclick=fn;}
bind('close',close);bind('help',intro);
bind('load',load);bind('arLoad',load);bind('save',save);bind('arSave',save);
bind('fps',()=>{measuring=!measuring;start=performance.now();frames=0;$('fps').textContent=measuring?'… FPS':'FPS';$('fps').classList.toggle('on',measuring);});
bind('bounds',()=>{footprints=!footprints;sync();});
bind('fix',()=>shift(-4));
bind('reset',()=>dialog('Вернуть исходный комплект?','<p>Несохранённые изменения пропадут. Ранее сохранённые планы останутся на устройстве.</p>',
 [['Отмена',()=>{}],['Сбросить',()=>{state=create();selected='monitor';footprints=false;setView('front');},true]]));
bind('enterAR',()=>dialog('Примерка в комнате','<p>Освободите место. Медленно наведите камеру на пол. Фиксируйте стол, когда увидите зелёный прямоугольник на нужной поверхности.</p>'+privacy,[['Запустить AR',beginAR,true]]));
bind('leaveAR',leaveAR);bind('place',()=>DeskAR.place());
bind('replace',()=>{DeskAR.reset();track('scan');});
$('enterAR').hidden=!window.DeskAR;
all('[data-item]').forEach(b=>b.onclick=()=>select(b.dataset.item));
all('[data-size]').forEach(b=>b.onclick=()=>change(()=>state.size=+b.dataset.size));
all('[data-finish]').forEach(b=>b.onclick=()=>change(()=>state.finish=+b.dataset.finish));
all('[data-view]').forEach(b=>b.onclick=()=>setView(b.dataset.view));
all('[data-x]').forEach(b=>b.onclick=()=>shift(+b.dataset.x));
all('[data-angle]').forEach(b=>b.onclick=()=>rotate(+b.dataset.angle));
document.addEventListener('click',e=>{if(e.target.closest('button')&&!e.target.closest('[data-size],[data-x],[data-angle],[data-finish],#fix'))sound();},true);
document.addEventListener('keydown',e=>{if(e.key==='Escape')close();});
const pointers=new Map();
let drag=null;
function ray(x,y) {
  if(!screen)return null;
  const inv=inverse(screen);if(!inv)return null;
  const ndc=[2*x/innerWidth-1,1-2*y/innerHeight];
  const a=point(inv,[...ndc,-1]).slice(0,3),b=point(inv,[...ndc,1]);
  return [a,a.map((v,i)=>b[i]-v)];
}
function plane(r,h=0) {
  if(!r)return;
  const [p,d]=r;
  if(Math.abs(d[1])<1e-8)return;
  const t=(h-p[1])/d[1];if(t<0)return;
  return {x:p[0]+t*d[0],z:p[2]+t*d[2]};
}
function twist(){const [a,b]=[...pointers.values()];return Math.atan2(b.y-a.y,b.x-a.x);}
function cancelDrag(){if(drag&&drag.before)state=JSON.parse(drag.before);drag=null;pointers.clear();sync();}
canvas.onpointerdown=e=>{
  if(!screen||!['placed','studio'].includes(status)||!$('sheet').hidden)return;
  canvas.setPointerCapture(e.pointerId);
  const x=e.clientX,y=e.clientY;
  pointers.set(e.pointerId,{x,y});
  if(pointers.size===2) {
    drag={before:drag?.before||JSON.stringify(state),kind:'rotate',a:twist(),angle:selected==='desk'?state.yaw:state.items[selected].a};
    sound();return;
  }
  if(pointers.size>2)return;
  const r=ray(x,y);if(!r)return;
  const id=pick(state,...r),start=plane(r);
  if(id) {select(id);sound();}
  drag={before:JSON.stringify(state),x,y,start,id,kind:id?'move':'view',orig:id?{...state.items[id]}:null,angle,tilt};
};
canvas.onpointermove=e=>{
  if(!drag||!pointers.has(e.pointerId))return;
  const x=e.clientX,y=e.clientY;
  pointers.set(e.pointerId,{x,y});
  if(drag.kind==='rotate'){
    if(pointers.size!==2)return;
    const a=drag.angle-(twist()-drag.a);
    if(selected==='desk')state.yaw=a;else state.items[selected].a=a;
  } else if(drag.kind==='move') {
    const p=plane(ray(x,y));if(!drag.start||!p)return;
    for(const k of ['x','z'])state.items[drag.id][k]=Math.round((drag.orig[k]+p[k]-drag.start[k])*200)/200;
  } else if(!ar) {
    angle=clamp(drag.angle-(x-drag.x)*.005,-1.12,1.12);
    tilt=clamp(drag.tilt+(y-drag.y)*.005,.13,1.49);
    view='';
  }
  sync();
};
canvas.onpointerup=e=>{
  pointers.delete(e.pointerId);if(!drag)return;
  if(drag.kind==='view'&&Math.hypot(e.clientX-drag.x,e.clientY-drag.y)<5){
    const p=plane(ray(e.clientX,e.clientY));
    if(p&&Math.abs(p.x)<.60&&Math.abs(p.z)<.30){select('desk');sound();}
  } else if(drag.kind!=='view'){
    if(result.errors.some(e=>e.kind==='edge'||(e.kind==='zone'&&e.ids.length===1))) {
      toast(caption()+'. Возврат на место',true);state=JSON.parse(drag.before);sync();sound(-1);
    }else sound(result.ok?1:-1);
  }
  pointers.clear();drag=null;
};
canvas.onpointercancel=cancelDrag;
canvas.onwheel=e=>{if(ar)return;zoom=clamp(zoom*Math.exp(-e.deltaY*.0009),.91,1.45);dirty=true;};
canvas.addEventListener('webglcontextrestored',()=>{render=setupRenderer(canvas);dirty=true;});
canvas.addEventListener('webglcontextlost',e=>e.preventDefault());
window.addEventListener('resize',()=>{dirty=true;});
sync();
try{if(!localStorage.getItem('desk-intro')){intro();localStorage.setItem('desk-intro','1');}}catch(e){intro();}
requestAnimationFrame(frame);
})();
