(function(){
'use strict';
const styles='<style>'+
'.oimg{display:grid;gap:14px;min-width:0}.oimg .oiTools{display:flex;gap:10px;flex-wrap:wrap;align-items:center}.oimg .oiTools label{display:inline-flex;align-items:center;gap:5px;white-space:nowrap}.oimg .oiTools input,.oimg .oiTools select{width:auto;max-width:100%}.oimg input[type=number]{width:82px}.oimg input[type=range]{width:120px;accent-color:#077964}.oimg input[type=color]{width:40px;height:33px;padding:3px}.oimg input[type=text]{max-width:185px}.oimg [hidden]{display:none!important}.oimg .oiZone{overflow:auto;max-height:62vh;background:#e9eff0;border:1px solid #d6e1df;border-radius:10px;padding:14px;min-height:90px;overscroll-behavior:contain}.oimg .oiZone canvas{display:block;width:auto;height:auto;max-width:100%;max-height:none;margin:auto;box-shadow:0 2px 10px #0a2f3118;background:white}.oimg .oiZone.oiFull canvas{max-width:none}.oimg .oiEdit canvas{touch-action:none;cursor:crosshair;user-select:none}.oimg .oiNote{font-size:13px;line-height:1.65;overflow-wrap:anywhere;color:#526866}.oimg .oiWarning{color:#894716;background:#fff4d9;border-radius:8px;padding:9px 12px}.oimg .oiTools button[aria-pressed=true]{background:#dff5ec;color:#076c52;border-color:#67ad99}.oimg .oiInfo{flex:1 1 155px;overflow-wrap:anywhere;font-size:13px}.oimg .oiQueue{max-height:120px;overflow:auto;white-space:pre-line;overflow-wrap:anywhere;font-size:13px}.oimg .oiEmpty{padding:28px 8px;text-align:center;color:#516864}.oimg .oiTools input[type=checkbox]{accent-color:#077964}</style>';
function canvas(w,h){
 if(w<1||h<1||w*h>48000000||w>24000||h>24000)throw Error('图片尺寸超出处理范围，请先缩小图片。');
 const c=document.createElement('canvas');c.width=w;c.height=h;return c;
}
function page(root,fields,desc,multi,saveText,edit){
 const D=window.Desk;
 root.innerHTML=styles+'<div class="oimg"><div class="panel oimg"><div class="oiTools">'+
 '<input hidden type="file" id="oi-files" accept="image/*" '+(multi?'multiple':'')+'>'+
 '<button id="oi-pick" class="primary">'+(multi?'选择多张图片':'选择图片')+'</button>'+
 '<button id="oi-shot">直接截图</button><button id="oi-reuse">使用上次截图</button><button id="oi-reset" disabled>清空</button>'+
 '<span class="oiInfo" id="oi-info" role="status">尚未选择图片</span></div>'+
 '<div class="oiNote">'+desc+'</div>'+fields+
 '<div class="oiTools"><button class="primary" id="oi-out" disabled>'+saveText+'</button>'+
 '<button id="oi-zoom" disabled>原始大小</button><span id="oi-msg" class="oiInfo" role="status"></span></div></div>'+
 '<div class="oiZone '+(edit?'oiEdit':'')+'" id="oi-zone"><div id="oi-empty" class="oiEmpty">选择图片或直接截图后，在这里预览</div><canvas hidden id="oi-canvas"></canvas></div></div>';
 const el=k=>root.querySelector('#oi-'+k),c=el('canvas'),ctx=c.getContext('2d');
 const ui={D,el,c,ctx,src:null,list:[],name:'截图',say:s=>el('msg').textContent=s};
 ui.show=(src,white)=>{
   c.width=src.width;c.height=src.height;
   if(white){ctx.fillStyle='#fff';ctx.fillRect(0,0,c.width,c.height)}
   ctx.drawImage(src,0,0);c.hidden=false;el('empty').hidden=true;
 };
 function live(on){el('out').disabled=el('zoom').disabled=el('reset').disabled=!on}
 function fit(){el('zone').classList.remove('oiFull');el('zoom').textContent='原始大小'}
 function last(){el('reuse').hidden=!D.lastShot()}
 last();
 async function load(files,picture){
   if(!picture&&!files.length)return;
   const src=picture||await D.image(files[0]);
   if(!src||!src.width||!src.height)return;
   if(c!==el('canvas'))return;
   ui.list=files;ui.src=src;ui.name=files.length?D.stem(files[0]):'截图';
   ui.show(src,true);fit();ui.say('');live(true);last();
   el('info').textContent=(files.length>1?'共 '+files.length+' 张，预览首张 · ':'')+(files[0]?files[0].name:'截图')+' · '+src.width+' × '+src.height;
   if(ui.changed)ui.changed();
 }
 el('pick').onclick=()=>el('files').click();
 el('files').onchange=e=>{const a=Array.from(e.target.files);e.target.value='';if(a.length)D.run(()=>load(a))};
 el('shot').onclick=()=>D.run(async()=>{const pic=await D.capture();if(pic)await load([],pic)});
 el('reuse').onclick=()=>D.run(async()=>{const pic=D.lastShot();if(pic)await load([],pic);else last()});
 el('reset').onclick=()=>{
   ui.src=null;ui.list=[];ui.name='截图';c.width=c.height=1;c.hidden=true;el('empty').hidden=false;
   el('info').textContent='尚未选择图片';ui.say('');live(false);fit();
   if(ui.changed)ui.changed();
 };
 el('zoom').onclick=()=>{el('zoom').textContent=el('zone').classList.toggle('oiFull')?'适应宽度':'原始大小'};
 el('out').onclick=()=>{if(ui.src)D.run(()=>ui.output())};
 return ui;
}
function cleanImageName(x){
 x=String(x||'').replace(/[<>:"/\\|?*\x00-\x1f]/g,' ').trim().replace(/[. ]+$/,'').slice(0,98).replace(/[\ud800-\udbff]$/,'');
 return /^(con|prn|aux|nul|lpt\d|com\d)([.]|$)/i.test(x)?'图片_'+x:(x||'图片');
}
function blob(c,format='png',quality=.9){
 const mime='image/'+format;
 return new Promise((ok,bad)=>c.toBlob(b=>{
   if(!b||b.type!==mime)bad(Error('当前浏览器无法保存这种图片，请尝试 PNG 或 JPEG。'));else ok(b)
 },mime,quality));
}
function bytes(n){return n>=1048576?(n/1048576).toFixed(2)+' MB':(n/1024).toFixed(1)+' KB'}
function convert(root){
 const ui=page(root,'<div class="oiTools"><label>格式<select id="oi-format"><option value="jpeg">JPEG</option><option value="png">PNG</option><option value="webp">WebP</option></select></label>'+
 '<label>质量<input id="oi-quality" type="range" min="15" max="100" value="85"><span id="oi-q"></span></label>'+
 '<label>最大宽度<input id="oi-w" type="number" min="1" max="24000" placeholder="不限"></label>'+
 '<label>最大高度<input id="oi-h" type="number" min="1" max="24000" placeholder="不限"></label></div>'+
 '<div class="oiTools"><label>统一命名<input type="text" id="oi-prefix" placeholder="留空保留原名" maxlength="60"></label>'+
 '<label><input type="checkbox" id="oi-zip">单张也打包 ZIP</label></div><div class="oiQueue" id="oi-list"></div>',
 '等比缩小，尺寸单位为像素。JPEG 使用白色底，PNG 保留透明度且无损。统一命名会自动追加序号，多张图片合并为 ZIP。',true,'转换并下载');
 const {el,D}=ui;
 function update(){
   const png=el('format').value==='png';el('quality').disabled=png;
   el('q').textContent=png?'无损':el('quality').value+'%';
   el('list').textContent=ui.list.length>1?ui.list.map((f,i)=>(i+1)+' · '+f.name+'  '+bytes(f.size)).join('\n'):'';
   el('out').textContent=ui.list.length>1||el('zip').checked?'转换并下载 ZIP':'转换并下载';
 }
 ui.changed=update;el('format').onchange=el('quality').oninput=el('zip').onchange=update;update();
 ui.output=async()=>{
   const n=Math.max(1,ui.list.length),format=el('format').value,ext=format==='jpeg'?'jpg':format,q=Number(el('quality').value)/100;
   for(let key of ['w','h'])if(!el(key).checkValidity())throw Error('宽度和高度须为 1 到 24000 之间的整数。');
   const W=+el('w').value||Infinity,H=+el('h').value||Infinity,prefix=el('prefix').value.trim();
   const zip=n>1||el('zip').checked?new window.JSZip():null,used=new Set();
   let total=0,info='';
   for(let i=0;i<n;i++){
      D.status('正在转换第 '+(i+1)+' 张，共 '+n+' 张');
      const f=ui.list[i],src=i===0?ui.src:await D.image(f),k=Math.min(1,W/src.width,H/src.height);
      const c=canvas(Math.max(1,Math.round(src.width*k)),Math.max(1,Math.round(src.height*k))),g=c.getContext('2d');
      if(format==='jpeg'){g.fillStyle='white';g.fillRect(0,0,c.width,c.height)}
      g.imageSmoothingQuality='high';g.drawImage(src,0,0,c.width,c.height);
      const b=await blob(c,format,q);total+=b.size;
      if(total>450000000)throw Error('转换后的图片总量过大，请分批导出。');
      const base=cleanImageName(prefix?prefix+'_'+String(i+1).padStart(3,'0'):f?D.stem(f):ui.name);
      let name=base+'.'+ext,num=1;
      while(used.has(name.toLowerCase()))name=base+'_'+(++num)+'.'+ext;
      used.add(name.toLowerCase());
      if(zip)zip.file(name,b);else await D.save(b,name);
      if(i===0){ui.show(c,false);info=c.width+' × '+c.height+' 像素'}
      c.width=c.height=1;
   }
   if(zip){D.status('正在打包图片');await D.save(await zip.generateAsync({type:'blob',compression:'STORE'}),cleanImageName(prefix||'图片合集')+'.zip')}
   ui.say((n===1?info:n+' 张图片')+' · 转换后 '+bytes(total));
 };
}
function tilt(src){
 const k=Math.min(1,1100/Math.max(src.width,src.height)),w=Math.max(1,Math.round(src.width*k)),h=Math.max(1,Math.round(src.height*k));
 if(w<64||h<32)return 0;
 const c=canvas(w,h),g=c.getContext('2d');g.fillStyle='#fff';g.fillRect(0,0,w,h);g.drawImage(src,0,0,w,h);
 const a=g.getImageData(0,0,w,h).data;
 const xs=[],ys=[];
 for(let y=Math.max(2,Math.ceil(h*.04));y<h*.96;y++)for(let x=Math.ceil(w*.04);x<w*.96;x++){
   const i=4*(y*w+x),j=i-8*w;
   if((a[j]+2*a[j+1]+a[j+2]-a[i]-2*a[i+1]-a[i+2])>168){xs.push(x);ys.push(y)}
 }
 if(xs.length<Math.max(32,w/5))return 0;
 const step=Math.max(1,Math.floor(xs.length/30000)),bins=new Int32Array(h+w+3);
 function score(angle){
   bins.fill(0);let sum=0,t=Math.tan(angle*Math.PI/180);
   for(let i=0;i<xs.length;i+=step){let p=Math.round(ys[i]+t*xs[i]+w*.5);sum+=bins[p]++}
   return sum;
 }
 let normal=score(0),best=normal,angle=0;
 for(let a=-9;a<=9;a+=.5){let v=score(a);if(v>best){best=v;angle=a}}
 let center=angle;
 for(let i=-9;i<=9;i++){let a=center+i*.05,v=score(a);if(v>best){best=v;angle=a}}
 return best>normal*1.045&&Math.abs(angle)>.12?angle:0;
}
function enhance(root){
 const ui=page(root,'<div class="oiTools"><label><input type="checkbox" id="oi-auto" checked>自动纠偏</label>'+
 '<label>角度微调<input type="number" id="oi-degree" min="-45" max="45" value="0" step="0.1">°</label>'+
 '<label><input type="checkbox" id="oi-shadow" checked>去阴影</label><label><input type="checkbox" id="oi-paper" checked>去灰底</label>'+
 '<label><input type="checkbox" id="oi-sharp" checked>文字增强</label><label><input type="checkbox" id="oi-gray">黑白灰度</label></div>'+
 '<div class="oiTools"><button id="oi-refresh" disabled>更新预览</button><button id="oi-before" disabled>对比原图</button></div>',
 '适合纸质文档。自动纠偏参考文字行和横线，手动正角度为顺时针。再次处理总从原图开始。',false,'处理并保存 PNG');
 const {el,D}=ui;
 let finished=null,before=false;
 function changed(){
   finished=null;before=false;el('before').textContent='对比原图';el('before').disabled=true;el('refresh').disabled=!ui.src;
   if(ui.src){ui.show(ui.src,true);ui.say('当前显示原图，点击“更新预览”查看效果。')}
 }
 ui.changed=changed;
 for(const key of ['auto','degree','shadow','paper','sharp','gray'])el(key).oninput=changed;
 async function make(){
   if(!ui.src)return;
   if(!el('degree').checkValidity())throw Error('微调角度请设在 -45° 到 45° 之间，保留一位小数。');
   D.status('正在调整角度和纸面亮度');
   await new Promise(r=>setTimeout(r,15));
   const src=ui.src,deg=(el('auto').checked?tilt(src):0)+Number(el('degree').value),rad=deg*Math.PI/180;
   const cs=Math.abs(Math.cos(rad)),ss=Math.abs(Math.sin(rad));
   const w=Math.ceil(cs*src.width+ss*src.height),h=Math.ceil(ss*src.width+cs*src.height);
   const c=canvas(w,h),g=c.getContext('2d');
   g.fillStyle='white';g.fillRect(0,0,w,h);g.save();g.translate(w/2,h/2);g.rotate(rad);g.drawImage(src,-src.width/2,-src.height/2);g.restore();
   const pix=g.getImageData(0,0,w,h),data=pix.data;
   const shadow=el('shadow').checked,gray=el('gray').checked,paper=el('paper').checked,sharp=el('sharp').checked;
   const lum=new Uint8Array(w*h),tile=Math.max(32,Math.round(Math.min(w,h)/18)),nx=Math.ceil(w/tile),ny=Math.ceil(h/tile),bg=new Uint8Array(nx*ny),hist=new Int32Array(256);
   for(let i=0,j=0;i<lum.length;i++,j+=4)lum[i]=(77*data[j]+150*data[j+1]+29*data[j+2])>>8;
   if(shadow)for(let b=0;b<ny;b++)for(let a=0;a<nx;a++){
     hist.fill(0);let stopX=Math.min(w,(a+1)*tile),stopY=Math.min(h,(b+1)*tile),count=0;
     for(let y=b*tile;y<stopY;y+=2)for(let x=a*tile;x<stopX;x+=2){hist[lum[y*w+x]]++;count++}
     let t=255,n=0;while(t>90&&(n+=hist[t])<count*.15)t--;
     bg[b*nx+a]=t;
   }
   for(let y=0;y<h;y++){
    let yt=Math.max(0,y/tile-.5),b=Math.floor(yt),v=yt-b,upper=b*nx,lower=Math.min(b+1,ny-1)*nx;
    for(let x=0;x<w;x++){
     const i=y*w+x,j=i*4,l=lum[i];let gain=1;
     if(shadow){
      const xt=Math.max(0,x/tile-.5),a=Math.floor(xt),u=xt-a,d=Math.min(nx-1,a+1);
      let bgY=(bg[upper+a]*(1-u)+bg[upper+d]*u)*(1-v)+(bg[lower+a]*(1-u)+bg[lower+d]*u)*v;
      gain=Math.min(2.3,255/bgY);
     }
     let add=0;
     if(sharp&&x>0&&y>0&&x<w-1&&y<h-1)add=Math.max(-34,Math.min(22,.6*(l-(lum[i-1]+lum[i+1]+lum[i-w]+lum[i+w])/4)));
     if(paper){gain*=1.22;add-=24}
     if(sharp){gain*=1.10;add-=20}
     for(let ch=0;ch<3;ch++)data[j+ch]=(gray?l:data[j+ch])*gain+add;
    }
   }
   g.putImageData(pix,0,0);finished=c;ui.show(c,true);before=false;el('before').disabled=false;el('before').textContent='对比原图';
   ui.say('效果预览 · 旋转 '+deg.toFixed(2)+'° · '+w+' × '+h);
 }
 el('refresh').onclick=()=>D.run(make);
 el('before').onclick=()=>{if(!finished)return;before=!before;ui.show(before?ui.src:finished,true);el('before').textContent=before?'返回处理效果':'对比原图';ui.say(before?'正在对比原图，导出仍使用处理效果。':'效果预览')};
 ui.output=async()=>{if(!finished)await make();await D.save(await blob(finished),cleanImageName(ui.name)+'_增强.png')};
}
function editor(root,secure){
 const ui=page(root,'<div class="oiTools">'+(secure?
 '<label>遮盖颜色<select id="oi-mask"><option value="#000000">纯黑</option><option value="#ffffff">纯白</option></select></label>':
 '<label>标注工具<select id="oi-mode"><option value="arrow">箭头</option><option value="rect">矩形</option><option value="text">文字</option><option value="mosaic">马赛克</option></select></label>'+
 '<label id="oi-colors">颜色<input type="color" id="oi-color" value="#d3362a"></label>'+
 '<label><span id="oi-sizeName">线宽</span><input type="number" id="oi-size" value="4" min="1" max="300">像素</label>'+
 '<label id="oi-textLabel" hidden>文字<input id="oi-text" type="text" placeholder="输入后点图放置" maxlength="200"></label>')+
 '<button id="oi-undo" disabled>撤销</button><button id="oi-redo" disabled>重做</button><button id="oi-clean" disabled>清除全部</button></div>',
 secure?'<div class="oiWarning">拖动框选要保密的内容，可多次框选。请覆盖完整字符及边缘。保存时会替换框内像素，只导出扁平 PNG。请勿把原图一起发出。</div>':
 '箭头、矩形和马赛克可在图片上拖动绘制。文字请先输入再点击放置。马赛克仅用于标注，涉及隐私请用“敏感信息遮盖”。',
 false,secure?'保存遮盖后的 PNG':'保存标注图 PNG',true);
 const {el,D,c,ctx}=ui,history=[],redo=[];
 let pending=null,frame=0,lastSizes={arrow:4,rect:4,text:30,mosaic:18},mode=secure?'mask':'arrow';
 function repaint(){
   frame=0;
   if(!ui.src)return;
   ctx.fillStyle='#fff';ctx.fillRect(0,0,c.width,c.height);ctx.drawImage(ui.src,0,0);
   for(const action of history)paint(action);
   if(pending)paint(pending);
 }
 function paint(a){
  const x=Math.min(a.x,a.u),y=Math.min(a.y,a.v),w=Math.abs(a.x-a.u)+1,h=Math.abs(a.y-a.v)+1;
  const n=a.n;
  ctx.save();ctx.strokeStyle=ctx.fillStyle=a.color;
  ctx.lineWidth=n;ctx.lineJoin='round';ctx.lineCap='round';
  if(a.mode==='mask'){
    ctx.fillRect(x-1,y-1,w+2,h+2);
  }else if(a.mode==='rect'){
    ctx.strokeRect(x,y,w-1,h-1);
  }else if(a.mode==='mosaic'){
    const piece=canvas(Math.ceil(w/n),Math.ceil(h/n)),g=piece.getContext('2d');
    g.imageSmoothingQuality='high';g.drawImage(c,x,y,w,h,0,0,piece.width,piece.height);
    ctx.imageSmoothingEnabled=false;ctx.drawImage(piece,x,y,w,h);piece.width=piece.height=1;
  }else if(a.mode==='text'){
    ctx.font='600 '+n+'px "Microsoft YaHei","Noto Sans CJK SC",sans-serif';ctx.textBaseline='top';
    const left=Math.max(0,Math.min(x,c.width-ctx.measureText(a.text).width-1)),top=Math.max(0,Math.min(y,c.height-1.2*n));
    ctx.fillText(a.text,left,top,Math.max(1,c.width-left));
  }else{
    const dx=a.u-a.x,dy=a.v-a.y,angle=Math.atan2(dy,dx),len=Math.hypot(dx,dy);
    const head=Math.min(len*.65,Math.max(n*4,9));
    ctx.translate(a.x,a.y);ctx.rotate(angle);ctx.beginPath();ctx.moveTo(0,0);ctx.lineTo(Math.max(0,len-head*.55),0);ctx.stroke();
    ctx.beginPath();ctx.moveTo(len,0);ctx.lineTo(len-head,-head*.46);ctx.lineTo(len-head*.73,0);ctx.lineTo(len-head,head*.46);ctx.closePath();ctx.fill();
  }
  ctx.restore();
 }
 function refresh(){
   if(frame)cancelAnimationFrame(frame);
   repaint();
   el('undo').disabled=el('clean').disabled=!history.length;
   el('redo').disabled=!redo.length;el('out').disabled=!ui.src||secure&&!history.length;
   if(ui.src)ui.say(history.length?'已'+(secure?'遮盖 ':'标注 ')+history.length+' 处，导出前请检查。':mode==='text'?'输入文字后，在图片上点击放置。':'在下方图片上按住并拖动。');
 }
 function cancel(){
   let a=pending;pending=null;
   if(a&&c.hasPointerCapture(a.id))c.releasePointerCapture(a.id);
 }
 ui.changed=()=>{
   cancel();history.length=redo.length=0;
   if(!secure&&ui.src){
     const s=Math.max(2,Math.min(24,Math.round(Math.max(c.width,c.height)/390)));
     lastSizes={arrow:s,rect:s,text:Math.max(15,s*7),mosaic:s*5};
     el('size').value=lastSizes[mode];el('text').value='';
   }
   refresh();
 };
 if(!secure)el('mode').onchange=()=>{
   cancel();if(el('size').checkValidity()&&el('size').value)lastSizes[mode]=+el('size').value;
   mode=el('mode').value;el('size').value=lastSizes[mode];
   el('colors').hidden=mode==='mosaic';el('textLabel').hidden=mode!=='text';
   el('sizeName').textContent=mode==='mosaic'?'色块大小':mode==='text'?'字号':'线宽';refresh();
   if(mode==='text')el('text').focus();
 };
 function xy(e){
   const r=c.getBoundingClientRect();
   return [Math.max(0,Math.min(c.width-1,Math.floor((e.clientX-r.left)*c.width/r.width))),
           Math.max(0,Math.min(c.height-1,Math.floor((e.clientY-r.top)*c.height/r.height)))];
 }
 c.onpointerdown=e=>{
   if(!ui.src||e.button!==0||pending||!e.isPrimary)return;
   if(!secure&&(!el('size').value||!el('size').checkValidity()||mode==='mosaic'&&+el('size').value<2)){
      ui.say('请输入有效的整数尺寸，马赛克色块至少 2 像素。');return;
   }
   const [x,y]=xy(e),text=secure?'':el('text').value.trim();
   if(mode==='text'&&!text){ui.say('请先输入要标注的文字。');el('text').focus();return}
   e.preventDefault();c.setPointerCapture(e.pointerId);
   pending={x,y,u:x,v:y,mode,id:e.pointerId,text,n:secure?1:+el('size').value,color:secure?el('mask').value:el('color').value};
 };
 c.onpointermove=e=>{
   if(!pending||e.pointerId!==pending.id||mode==='text')return;
   [pending.u,pending.v]=xy(e);
   if(!frame)frame=requestAnimationFrame(repaint);
 };
 c.onpointerup=e=>{
    if(!pending||pending.id!==e.pointerId)return;
    const a=pending;
    if(mode!=='text')[a.u,a.v]=xy(e);
    cancel();
    if(mode==='text'||Math.abs(a.u-a.x)+Math.abs(a.v-a.y)>2){history.push(a);redo.length=0}
    refresh();
 };
 c.onpointercancel=c.onlostpointercapture=e=>{if(pending&&pending.id===e.pointerId){cancel();refresh()}};
 el('undo').onclick=()=>{cancel();if(history.length)redo.push(history.pop());refresh()};
 el('redo').onclick=()=>{cancel();if(redo.length)history.push(redo.pop());refresh()};
 el('clean').onclick=()=>{cancel();while(history.length)redo.push(history.pop());refresh()};
 ui.output=async()=>{
    if(pending)throw Error('请先完成当前框选。');
    if(secure&&!history.length)throw Error('请先拖动框选要遮盖的区域。');
    refresh();
    const out=await blob(c);
    await D.save(out,cleanImageName(ui.name)+(secure?'_已遮盖.png':'_已标注.png'));
 };
}
window.OfficeImages={convert,enhance,redact:root=>editor(root,true),annotate:root=>editor(root,false)};
})();
