// Test only the local browser source, on a new headless Chromium page.
const { chromium } = require('playwright-core');
const { execFileSync } = require('node:child_process');
const { mkdirSync } = require('node:fs');
const { setTimeout: delay } = require('node:timers/promises');
function move(x,y) {
  execFileSync('powershell.exe', ['-NoProfile','-Command',
    'Add-Type -AssemblyName System.Windows.Forms; ' +
    'Add-Type -TypeDefinition \'using System;using System.Runtime.InteropServices;public class WakePointer{[DllImport("user32.dll")]public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);}\'; ' +
    '[System.Windows.Forms.Cursor]::Position = New-Object Drawing.Point(' + x + ',' + y + '); ' +
    '[WakePointer]::mouse_event(1,1,1,0,[UIntPtr]::Zero)']);
}
async function check(){
  mkdirSync("screens",{recursive:true});
  const browser = await chromium.launch({channel:"chrome",headless:true});
  try {
    const page = await browser.newPage({viewport:{width:1280,height:720}});
    page.on('pageerror', e=>console.error("Canvas error", e.message));
    page.on('console',m=>{if(m.type()==="error" && !m.text().includes("favicon")) console.log(m.text())});
    await page.goto(process.env.PREVIEW, {timeout:20000});
    const size = await page.evaluate(async()=>{
      for(let i=0;i<90;i++){
        const r=await fetch("frame");
        if(r.status===200) {
          const f=await r.json();
          if (f) return [f.width,f.height];
        }
        await new Promise(r=>setTimeout(r,125));
      }
    });
    if (!size) throw Error("No current frame");
    console.log("source dimensions",size);
    for (let [key,ratio] of [['left',0.22],['right',0.78]]) {
      move(Math.round(size[0]*ratio),Math.round(size[1]*.56));
      await delay(1950);
      const stats=await page.evaluate(()=>{
        const c=document.querySelector("canvas");
        const d=c.getContext("2d").getImageData(0,0,c.width,c.height).data;
        let solid=0,x=0,y=0,partial=0;
        for(let i=0;i<d.length;i+=4) {
          if(d[i+3]>180) {solid++;x+=(i/4)%c.width;y+=Math.floor(i/(4*c.width))}
          else if(d[i+3]>0) partial++;
        }
        return {solid,partial,x:x/solid/c.width,y:y/solid/c.height};
      });
      console.log(key, stats);
      await page.screenshot({omitBackground:true,path:"screens/"+key+".png"});
      if(!(stats.solid>100 && stats.solid<60000 && stats.partial>5 && Math.abs(stats.x-ratio)<.12 && Math.abs(stats.y-.56)<.16))
        throw Error('Live layer is missing, opaque or out of position');
    }
    console.log('PASS live transparent cat follows both sides of the game canvas');
  } finally { await browser.close() }
}
check().catch(e=>{console.error(e);process.exitCode=1})
