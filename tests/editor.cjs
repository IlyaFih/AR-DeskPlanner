// Optional smoke test: node tests/editor.cjs with Playwright and Chrome.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const path=require('node:path');
const url=require('node:url').pathToFileURL(path.resolve(__dirname,'../web/index.html')).href;
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true,
    args:['--enable-unsafe-swiftshader','--use-angle=swiftshader']});
  const errors=[];
  try {
    const p=await browser.newPage({viewport:{width:1280,height:720}});
    p.setDefaultTimeout(5000);
    p.on('pageerror',err=>errors.push(err.message));
    await p.goto(url);
    await p.click('footer .main');
    const expect=async (id,re)=>assert.match(await p.textContent(id),re);
    await expect('#clearance',/7,5/);
    await p.mouse.click(670,252);
    await expect('#title',/Системный/);
    await p.mouse.click(450,204);
    await expect('#title',/Монитор/);
    await p.click('[data-size="27"]');await expect('#clearance',/4 см/);
    await p.click('[data-size="32"]');await expect('#clearance',/1,5 см/);
    assert.ok(await p.isDisabled('#save'));
    await p.click('#fix');await expect('#clearance',/2,5 см/);
    await p.click('[data-view="top"]');
    await p.waitForFunction(()=>document.querySelector('[data-view="top"]').classList.contains('on'));
    await p.mouse.move(590,445);await p.mouse.down();
    await p.mouse.move(590,567,{steps:6});await p.mouse.up();
    await expect('#notice',/Возврат/);await expect('#clearance',/свободна/);
    await p.click('[data-finish="2"]');await p.click('#save');
    await p.fill('#name','Домашний стол');await p.click('footer .main');
    await p.reload();await p.click('#load');await p.click('.slot');
    await expect('#surface',/Иней/);await expect('#clearance',/2,5 см/);
    console.log('PASS editor: selection, conflict, movement limits, recovery, local persistence');
    // UI contract only. Simulated status messages do not test ARCore, a camera or a physical phone.
    await p.setViewportSize({width:800,height:360});
    await p.addInitScript(()=>{
      let state='scan',time=0;
      window.fixture=s=>state=s;
      window.DeskAR={
        start:()=>state='scan',reset:()=>state='scan',stop:()=>state='scan',
        place:()=>state='placed',
        frame:()=>JSON.stringify({status:state,frame:++time,
          m:['ready','placed'].includes(state)?SceneMath.studio(innerWidth/innerHeight,0,.4,.7,.25,0):null})
      };
    });
    await p.reload();
    await p.click('#enterAR');await p.click('footer .main');
    await p.waitForSelector('#scan');
    assert.ok(await p.isHidden('#place'));
    await p.evaluate(()=>fixture('ready'));
    await p.click('#place');await p.waitForSelector('#tools');
    await p.click('[data-size="32"]');assert.ok(await p.isDisabled('#arSave'));
    await p.click('#fix');
    await p.evaluate(()=>fixture('paused'));await p.waitForSelector('#tools',{state:'hidden'});
    await p.evaluate(()=>fixture('placed'));await p.waitForSelector('#tools');
    await expect('#clearance',/2,5 см/);
    await p.click('#replace');await p.waitForSelector('#scan');
    await p.click('#leaveAR');await p.waitForSelector('#views');
    assert.deepEqual(errors,[]);
    console.log('PASS simulated bridge: scan, preview, placement, tracking loss, resume and reset');
  } finally {await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=1;});
