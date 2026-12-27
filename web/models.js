// Local coordinates are in metres. The top of the desk is the origin of the workspace.
function buildModels(api) {
  const box = (...args) => api.box(...args);
  const cyl = (...args) => api.cylinder(...args);
  const ball = (...args) => api.ball(...args);
  const pi = Math.PI;
  const sides = [-1, 1];
  const black = '#131C23', graphite = '#27343D', steel = '#42505B';
  const silver = '#96A6AB', ice = '#EFF1ED', mint = '#85E5C8', teal = '#168B83';
  const frontDisk = (x,y,z,r,h,c,n=32) => cyl(x,y,z,r,h,c,n,pi/2);
  const sideDisk = (x,y,z,r,h,c,n=24) => cyl(x,y,z,r,h,c,n,0,pi/2);

  api.group('desk');
  // Solid top, narrow lipping and interrupted lines of grain.
  box(0,-.018125,-.00075,1.20,.03275,.5985,'edge');
  box(0,-.001,0,1.20,.0015,.60,'wood');
  box(0,-.015,.299,1.196,.024,.002,'wood');
  for (let k=0;k<23;k++) {
    const w=.08+((k*137)%429)/1000;
    const x=(.59-w/2)*Math.sin(7.7*k);
    box(x,-.00015,-.28+k*.0254,w,.00030,.00065+(k%4)*.00026,'grain');
  }
  box(0,-.063,-.075,1.022,.052,.082,graphite);
  box(0,-.095,-.205,.87,.045,.089,steel);
  box(0,-.095,-.158,.862,.036,.006,graphite);
  for (const sign of sides) {
    const x=.503*sign;
    box(x,-.051,0,.094,.033,.488,graphite);
    box(x,-.249,0,.074,.37,.075,graphite);
    box(x,-.428,0,.078,.018,.079,black);
    box(x,-.573,0,.064,.272,.063,steel);
    box(x,-.698,0,.078,.04,.078,black);
    box(x,-.715,0,.086,.036,.538,graphite);
    for (const a of sides) {
      box(x,-.716,a*.269,.082,.031,.024,black);
      cyl(x,-.7415,a*.221,.027,.017,black,16);
      frontDisk(x+a*.022,-.079,.039,.004,.004,silver,10);
    }
    box(x,-.124,.038,.036,.004,.002,'glow');
  }
  box(.36,-.05,.247,.116,.031,.071,black);
  box(.36,-.049,.284,.111,.022,.005,graphite);
  box(.333,-.049,.287,.037,.008,.001,'glow');
  for (const x of [.372,.393]) frontDisk(x,-.049,.287,.006,.003,silver,16);

  for (const [inches,w,depth] of [[24,.55,.18],[27,.62,.22],[32,.73,.24]]) {
    api.group('monitor'+inches);
    const h=w*.5625, cy=.105+h/2;
    box(0,.004,0,.232,.008,depth-.008,black);
    box(0,.0095,0,.24,.009,depth,steel);
    box(0,.015,0,.237,.003,depth-.003,graphite);
    box(0,.017,0,.086,.002,.062,black);
    box(0,.0615,0,.040,.087,.039,graphite);
    box(0,.0615,-.0196,.022,.081,.0008,steel);
    box(0,.061,.0196,.024,.021,.0008,black);
    box(0,cy,-.00775,w-.012,h-.012,.0195,graphite);
    box(0,cy,.006,w,h,.021,black);
    box(0,cy+.003,.017,w-.014,h-.020,.002,'screen');
    box(0,.111,.0168,w-.002,.012,.0013,graphite);
    box(0,.111,.0178,.024,.002,.0004,silver);
    box(w/2-.014,.111,.0178,.004,.002,.0004,'glow');
    for (const sign of sides) {
      box(sign*w*.314,cy,-.0177,w*.20,.005,.0006,steel);
      box(sign*w*.314,cy+.01,-.0177,w*.20,.005,.0006,steel);
    }
  }

  api.group('pc');
  // Framed front panel with recessed turbines.
  for (const x of [-.082,.082]) for (const z of [-.176,.176])
    box(x,.012,z,.036,.024,.05,black);
  box(0,.231,-.010,.20,.423,.419,graphite);
  box(0,.231,.201,.217,.423,.022,black);
  for (const x of [-.101,.101]) box(x,.231,.214,.015,.422,.012,graphite);
  for (const y of [.105,.232,.359]) {
    frontDisk(0,y,.213,.062,.002,steel,40);
    frontDisk(0,y,.2145,.059,.002,'glow',40);
    frontDisk(0,y,.216,.054,.002,black,40);
    for (let i=0;i<9;i++) {
      const a=i*2*pi/9;
      box(.032*Math.cos(a),y+.032*Math.sin(a),.217,.035,.013,.002,
          i%3===0 ? '#466969' : '#354B52',0,0,a+.36);
    }
    frontDisk(0,y,.218,.019,.002,graphite);
    frontDisk(0,y,.219,.009,.0015,'glow',20);
  }
  box(0,.4455,0,.219,.007,.44,graphite);
  box(0,.447,-.018,.16,.0045,.328,steel);
  for(let i=0;i<16;i++)
    box(0,.4495,-.177+i*.019,.144,.001,.008,black);
  for(const x of [-.05,-.027]) box(x,.4494,.183,.015,.0012,.006,black);
  cyl(.056,.4495,.182,.011,.001,'glow',20);
  // Left viewing window, cooling fan, memory and graphics card.
  box(-.101,.248,-.009,.004,.373,.385,'#17252E');
  box(-.104,.282,-.065,.003,.257,.231,'#263941');
  sideDisk(-.106,.322,-.097,.064,.002,'glow',32);
  sideDisk(-.107,.322,-.097,.060,.002,black,32);
  for (let i=0;i<8;i++){
    const a=pi*i/4;
    box(-.108,.322+.035*Math.cos(a),-.097+.035*Math.sin(a),.002,.039,.016,steel,0,a+.32);
  }
  sideDisk(-.109,.322,-.097,.019,.002,graphite);
  for (let i=0;i<3;i++) box(-.107,.324,.008+i*.018,.006,.116,.009,'glow');
  box(-.106,.184,-.038,.006,.046,.289,steel);
  box(-.109,.185,-.04,.002,.007,.244,'glow');
  box(-.106,.067,-.01,.007,.092,.408,graphite);
  for (const sign of sides) {
    box(-.106,.236,sign*.204-.005,.008,.421,.021,black);
    for(const y of [.044,.418]) sideDisk(-.109,y,sign*.203-.005,.004,.002,silver,12);
  }
  box(.1045,.229,-.009,.010,.419,.413,steel);
  for(let i=0;i<8;i++) box(.1095,.158+.025*i,.151,.001,.012,.044,black);

  api.group('keyboard');
  // Full-size six-row layout. Widths are expressed in keyboard units.
  box(0,.005,0,.434,.010,.144,graphite);
  box(0,.012,0,.44,.012,.15,'#CBCFCB');
  box(0,.018,0,.437,.006,.147,ice);
  box(0,.021,0,.426,.002,.132,'#899695');
  const unit=.0186;
  function row(x,z,keys,accent=[],special=[]) {
    keys.forEach((size,i)=>{
      if(size<0){ x-=size*unit; return; }
      const w=size*unit, cx=x+w/2;
      const c=accent.includes(i)?mint:special.includes(i)?'#BDC9CB':'#FAFAF5';
      box(cx,.024,z,w-.0012,.006,.0174,'#C6CDCC');
      box(cx,.028,z,w-.0025,.005,.016,c);
      if(size<3) box(cx-.002,.0307,z-.002,.003,.0004,.0014,'#546773');
      x+=w;
    });
  }
  const ones=n=>Array(n).fill(1);
  row(-.207,-.054,[1,-1,...ones(4),-.5,...ones(4),-.5,...ones(4)],[0]);
  row(-.207,-.026,[...ones(13),2],[],[13]);
  row(-.207,-.006,[1.5,...ones(12),1.5],[],[0,13]);
  row(-.207,.014,[1.75,...ones(11),2.25],[12],[0]);
  row(-.207,.034,[2.25,...ones(10),2.75],[],[0,11]);
  row(-.207,.054,[1.25,1.25,1.25,6.25,1.25,1.25,1.25,1.25],[],[0,1,2,4,5,6,7]);
  for (const z of [-.054,-.026,-.006,.054]) row(.078,z,ones(3),z===.054?[0,1,2]:[]);
  row(.078+unit,.034,[1],[0]);
  for (const z of [-.026,-.006,.014,.034,.054])
    row(.138,z,z===.054?[2,1,1]:ones(4),[],[3]);
  for (const x of [.147,.163,.179]) cyl(x,.0225,-.054,.002,.002,teal,12);
  cyl(.201,.025,-.054,.009,.008,graphite,24);
  cyl(.201,.029,-.054,.0075,.002,silver,24);

  api.group('mouse');
  ball(0,.011,0,.066,.022,.112,graphite);
  ball(0,.019,.005,.068,.035,.105,'#D6DEDC');
  ball(0,.020,.008,.067,.034,.099,ice);
  for(const sign of sides) ball(.015*sign,.022,-.024,.033,.023,.067,'#F9FAF6');
  ball(0,.029,-.025,.009,.013,.027,black);
  sideDisk(0,.033,-.025,.008,.006,teal);
  box(0,.037,.025,.009,.001,.003,teal);
  box(-.033,.018,-.005,.002,.004,.021,steel);

  // Preview only. The AR renderer omits this group.
  api.group('room');
  const plaster='#EAE5DC', chalk='#FAF7ED', oak='#C59265', bark='#7E5D43';
  box(0,.749,-1.082,4.84,3.006,.064,plaster);
  for (const s of sides) box(s*2.43,.749,1,.06,3.006,4.2,'#E0DDD4');
  box(0,-.70,-1.038,4.8,.104,.024,chalk);
  for(let i=0;i<23;i++){
    const z=-.96+i*.18;
    box(0,-.775,z,4.8,.046,.18,['#CFAB87','#D8B793','#D5B48D','#E4C29F'][i%4]);
    box((-1+i%3)*1.13,-.752,z,.002,.0003,.18,'#AF9173');
  }
  // Woven rug with two border stripes.
  box(0,-.751,.233,1.53,.002,1.43,'#B7B6A8');
  for(const s of sides){
    box(s*.73,-.750,.233,.018,.001,1.43,'#969F93');
    box(s*.70,-.750,.233,.006,.001,1.43,'#969F93');
    box(s*.505,-.750,.006,.119,.001,.568,'#848D83');
  }
  // Bright window and a low-contrast distant skyline.
  box(-1.14,.91,-1.032,1.87,1.61,.045,'#D9EDF0');
  box(-1.14,.312,-1.004,1.86,.403,.012,'#F9F1DD');
  for(let i=0;i<12;i++){
    const h=.07+(i*17%11)*.024;
    box(-1.99+i*.154,.11+h/2,-.99,.155,h,.012,i%2?'#C5D6D6':'#D4DEDE');
  }
  for(const x of [-2.08,-1.45,-.82,-.19]) box(x,.91,-.964,.044,1.63,.068,chalk);
  for(const y of [.108,.86,1.71]) box(-1.135,y,-.957,1.94,.048,.083,chalk);
  box(-1.135,.076,-.931,2,.044,.229,chalk);
  // Graphic print, dark oak frame and warm paper mat.
  box(.39,.722,-1.017,.615,.848,.059,bark);
  box(.39,.722,-.984,.589,.822,.012,chalk);
  box(.39,.722,-.974,.495,.730,.01,'#EDDAC1');
  frontDisk(.462,.838,-.965,.120,.008,'#ED8757',48);
  frontDisk(.33,.555,-.957,.181,.009,'#6DAFA2',48);
  box(.33,.465,-.951,.362,.19,.008,'#6DAFA2');
  frontDisk(.481,.506,-.943,.149,.01,'#28645F',48);
  box(.481,.436,-.937,.298,.148,.008,'#28645F');
  box(.39,.390,-.928,.495,.068,.011,'#163C40');
  // Small sideboard and books, clear of the main working volume.
  box(1.364,-.377,-.763,.925,.526,.414,oak);
  box(1.364,-.10,-.763,.96,.04,.44,'#D6AB7E');
  for(const s of sides) {
    box(1.364+.23*s,-.38,-.55,.454,.502,.024,'#C49262');
    frontDisk(1.364+.042*s,-.337,-.529,.011,.018,graphite,16);
    for(const z of [-.636,-.881]) cyl(1.364+s*.372,-.695,z,.024,.114,bark,14);
  }
  for(let i=0;i<5;i++){
    const h=.178+(i*7%5)*.02;
    box(1.42+i*.045,h/2-.08,-.738,.042,h,.156,[teal,ice,bark,'#DEA472',graphite][i]);
    box(1.42+i*.045,h-.117,-.659,.029,.006,.004,chalk);
  }
  ball(1.132,.026,-.748,.177,.212,.177,'#DFD8C8');
  cyl(1.132,.127,-.748,.038,.078,'#DFD8C8');
  cyl(1.132,.165,-.748,.031,.004,bark);
  // A potted plant on a low stand. Leaves point radially from the stem.
  const px=-.975, pz=-.485;
  for(let i=0;i<3;i++) {
    const a=i*2*pi/3;
    cyl(px+.106*Math.cos(a),-.603,pz+.106*Math.sin(a),.018,.298,bark,12);
  }
  cyl(px,-.455,pz,.162,.024,oak);
  cyl(px,-.315,pz,.132,.256,'#F1E9D7');
  cyl(px,-.197,pz,.14,.037,'#FAF3E2');
  cyl(px,-.18,pz,.123,.012,'#654838');
  cyl(px,.046,pz,.014,.47,'#446855',12);
  for(let i=0;i<12;i++){
    const a=i*2.4, y=-.086+i*.034;
    const r=.123-.045*i/11;
    const c=['#39755D','#4E9269','#216B59','#6FA16D'][i%4];
    box(px+r*.45*Math.cos(a),y,pz+r*.45*Math.sin(a),r,.009,.01,'#427458',-a,0,.38);
    box(px+r*Math.cos(a),y+.045,pz+r*Math.sin(a),.161-i*.004,.02,.075,c,-a,0,.5);
    ball(px+r*Math.cos(a),y+.047,pz+r*Math.sin(a),.089,.066,.095,c);
  }
}
