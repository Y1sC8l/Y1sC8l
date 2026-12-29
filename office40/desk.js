(function Office(){
 'use strict';
 const $=id=>document.getElementById(id),app=$('oDesk'),home=$('oHome'),pane=$('oPane'),root=$('oTool'),note=$('oInfo'),field=$('oFind');
 const cats=['全部工具','文档','表格','图片','PDF'];
 const palette=['','#e9f0fd:#315f9f','#e1f4ea:#0c774e','#eeeafa:#6652a0','#fceee2:#a24f1d'];
 const tools=[
 ['pdfRead','PDF 转文档','扫描件转 Word、Excel 或文字',4,'M5 3h10l4 4v14H5zM14 3v6h5M8 13h8m-8 4h5'],
 ['batch','批量图片转换','多图合并，或分别导出文档',3,'M7 3h14v14H7zM3 7v14h14M7 14l5-5 4 4 2-2 3 3M16 7h1'],
 ['compareExcel','Excel 对比','按关键列或位置标出增删和修改',2,'M3 4h18v16H3zM3 9h18M9 9v11M15 9v11M3 15h18'],
 ['compareWord','Word 对比','比较两份文档，导出文字差异',1,'M3 4h8v16H3zM14 4h7v16h-7M6 9h2m-2 4h2m8-4h2m-2 7h2'],
 ['pdf','PDF 工具箱','合并、拆分、旋转、删页或图片转 PDF',4,'M8 3h12v14H8zM4 7v14h12M11 10h6m-3-3v6'],
 ['organize','Excel 整理','多表合并、去重、拆分与查重',2,'M3 4h18l-7 9v6l-4 2v-8z'],
 ['official','公文排版','套用标题、字体、行距与首行缩进',1,'M4 6V4h16v2M12 4v9M9 13h6M4 17h16M4 21h12'],
 ['search','文件内容搜索','跨 Word、Excel、PDF 查找关键词',1,'M4 3h12v4M4 3v18h8M8 8h3M18 17l4 4M19 13a5 5 0 1 1-10 0 5 5 0 0 1 10 0'],
 ['convert','图片处理','压缩、改尺寸、转格式与批量命名',3,'M3 4h18v16H3zM3 17l5-5 4 4 4-6 5 6M8 8h1'],
 ['enhance','扫描件美化','自动纠偏、去灰底、减轻阴影',3,'M3 8V3h5M16 3h5v5M3 16v5h5m8 0h5v-5M12 6l1.6 4.4L18 12l-4.4 1.6L12 18l-1.6-4.4L6 12l4.4-1.6z'],
 ['redact','敏感信息遮盖','框选姓名、证件号等，导出打码图片',3,'M4 10h16v11H4zM7 10V7a5 5 0 0110 0v3M9 15h6M12 15v2'],
 ['annotate','截图标注','箭头、方框、文字和马赛克',3,'M14 5l5 5M4 20l5-1L21 7l-4-4L5 15zM13 20h8']
 ];
 const fast=[['snap','直接截图','M3 9V4h5M16 4h5v5M3 15v5h5m8 0h5v-5M6 12h12M12 6v12'],['excel','转 Excel',tools[2][4]],['word','转 Word',tools[0][4]],['text','提取文字',tools[6][4]]];
 const svg=d=>`<svg aria-hidden="true" viewBox="0 0 24 24"><path d="${d}"/></svg>`;
 const icon=t=>`<span class="oIcon" style="background:${palette[t[3]].replace(':',';color:')}">${svg(t[4])}</span>`;
 const esc=s=>String(s??'').replace(/[&<>"']/g,a=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[a]));
 const safe=s=>String(s).replace(/[\u0000-\u001f<>:"/\\|?*]/g,'_').replace(/[. ]+$/,'').trim();
 const stem=f=>safe((f?.name||String(f)).replace(/\.[^.]+$/,'')).slice(0,70)||'文档';
 let locked=false,timer,filter=0,latest=null,current='',cancelled=false;
 function status(msg='',error=false){
  clearTimeout(timer);note.textContent=msg;note.classList.toggle('oError',error);
  if(msg&&!locked)timer=setTimeout(()=>{note.textContent=''},error?13500:5500);
 }
 function save(blob,name){
  if(!(blob instanceof Blob))blob=new Blob([blob]);
  if(!blob.size)throw Error('生成的文件为空，请检查内容。');
  const a=document.createElement('a'),url=URL.createObjectURL(blob);
  a.href=url;a.download=safe(name)||'文件';document.body.append(a);a.click();a.remove();
  setTimeout(()=>URL.revokeObjectURL(url),90000);status('已生成 '+a.download+'，请查看浏览器下载记录。')
 }
 async function run(fn){
  if(locked)return;
  locked=true;cancelled=false;root.setAttribute('aria-busy','true');field.disabled=true;
  let bad=false;
  try{status('正在本机处理…');await fn();if(note.textContent==='正在本机处理…')status('')}
  catch(e){bad=true;status(e.name==='AbortError'||e.name==='NotAllowedError'?'已取消操作。':String(e.message||e).slice(0,550),true)}
  finally{locked=false;field.disabled=false;root.removeAttribute('aria-busy');status(note.textContent,bad)}
 }
 function surface(w,h){
  if(!w||!h||w*h>48000000||w>24000||h>24000)throw Error('图片尺寸过大或无法读取，请选用较小的图片。');
  const c=document.createElement('canvas');c.width=w;c.height=h;return c
 }
 async function image(f){
  const url=URL.createObjectURL(f),im=new Image();
  try{im.src=url;await im.decode();const c=surface(im.naturalWidth,im.naturalHeight);c.getContext('2d').drawImage(im,0,0);return c}
  catch(e){throw Error('无法读取图片 '+f.name+'，请使用 PNG、JPG 或 WebP。')}
  finally{URL.revokeObjectURL(url)}
 }
 async function capture(){
  if(!navigator.mediaDevices?.getDisplayMedia)throw Error('当前浏览器不支持直接截图。可以用系统截图保存后选择图片。');
  let src,v=document.createElement('video'),stream;
  try{
   stream=await navigator.mediaDevices.getDisplayMedia({video:true,audio:false});v.muted=true;v.srcObject=stream;v.playsInline=true;
   await v.play();if(v.requestVideoFrameCallback)await Promise.race([new Promise(r=>v.requestVideoFrameCallback(r)),new Promise(r=>setTimeout(r,400))]);
   src=surface(v.videoWidth,v.videoHeight);src.getContext('2d').drawImage(v,0,0)
  }finally{stream?.getTracks().forEach(t=>t.stop());v.srcObject=null}
  const box=document.createElement('div');box.className='oMask';box.innerHTML='<div>拖动鼠标框选，或直接使用整张截图</div><canvas></canvas><div class="row"><button>取消 Esc</button><button>使用整张</button><button class="primary" disabled>使用选区</button></div>';
  app.append(box);const c=box.querySelector('canvas'),g=c.getContext('2d'),[no,all,ok]=box.querySelectorAll('button');
  c.width=src.width;c.height=src.height;g.drawImage(src,0,0);
  let anchor,rect;
  const p=e=>{const b=c.getBoundingClientRect();return [Math.round(Math.max(0,Math.min(1,(e.clientX-b.x)/b.width))*c.width),Math.round(Math.max(0,Math.min(1,(e.clientY-b.y)/b.height))*c.height)]};
  c.onpointerdown=e=>{anchor=p(e);c.setPointerCapture(e.pointerId);ok.disabled=true;g.drawImage(src,0,0)};
  c.onpointermove=e=>{
   if(!anchor)return;const [x,y]=p(e),[a,b]=anchor;
   rect=[Math.min(a,x),Math.min(b,y),Math.abs(x-a),Math.abs(y-b)];g.drawImage(src,0,0);
   g.fillStyle='#0008';g.fillRect(0,0,c.width,c.height);
   if(rect[2]&&rect[3])g.drawImage(src,...rect,...rect);
   g.lineWidth=2;g.strokeStyle='#68e3c2';g.strokeRect(...rect);ok.disabled=Math.min(rect[2],rect[3])<4;
  };
  c.onpointerup=e=>{c.onpointermove(e);anchor=null};
  return new Promise(resolve=>{
   function finish(pic){box.remove();document.removeEventListener('keydown',keys);if(pic)latest=pic;resolve(pic)}
   function keys(e){if(e.key==='Escape')no.click();if(e.key==='Enter'&&!ok.disabled)ok.click()}
   document.addEventListener('keydown',keys);
   no.onclick=()=>finish(null);all.onclick=()=>finish(src);ok.onclick=()=>{let r=surface(rect[2],rect[3]);r.getContext('2d').drawImage(src,...rect,0,0,r.width,r.height);finish(r)}
  })
 }
 async function docText(file){
  if(/\.txt$/i.test(file.name))return file.text();
  const z=await JSZip.loadAsync(await file.arrayBuffer()),part=z.file('word/document.xml');
  if(!part||part._data.uncompressedSize>50000000)throw Error('无法解析 DOCX，文件可能已加密、损坏或过大。');
  const xml=await part.async('string');if(/<!DOCTYPE/i.test(xml))throw Error('文档格式无法读取。');
  const doc=new DOMParser().parseFromString(xml,'application/xml');
  if(doc.querySelector('parsererror'))throw Error('文档格式无法读取。');
  let lines=[];
  for(const p of doc.getElementsByTagNameNS('*','p')){
   let line='';for(const x of p.getElementsByTagNameNS('*','*')){
    if(x.localName==='t')line+=x.textContent;else if(x.localName==='tab')line+='\t';else if(['br','cr'].includes(x.localName))line+='\n'
   }lines.push(line)
  }
  return lines.join('\n')
 }
 function render(){
  const key=field.value.trim().toLowerCase();
  const list=tools.filter(t=>(!filter||filter===t[3])&&(!key||(t[1]+t[2]+cats[t[3]]+t[0]).toLowerCase().includes(key)));
  $('oNav').innerHTML=cats.map((s,i)=>`<button data-fl="${i}" aria-pressed="${filter===i}">${s}</button>`).join('')+`<small>${list.length} 项工具</small>`;
  $('oTiles').innerHTML=list.map(t=>`<button class="oTile" data-tool="${t[0]}"><b>${icon(t)}${t[1]}</b><small>${t[2]}</small>${svg('m9 5 7 7-7 7')}</button>`).join('')||'<div class="hint">没有找到工具，试试其他关键词。</div>';
 }
 function open(id=''){
  if(locked||window.OBridge?.busy())return;
  if(fast.some(t=>t[0]===id)){
   if(!window.OBridge)return status('当前浏览器无法载入图片识别，请升级浏览器。',true);
   app.hidden=true;document.body.classList.remove('oActive');window.OBridge.go(id);return
  }
  document.body.classList.add('oActive');app.hidden=false;
  app.scrollTop=0;pane.hidden=!id;home.hidden=!!id;status('');current=id;
  root.replaceChildren();
  if(!id){render();return}
  field.value='';filter=0;
  const item=tools.find(t=>t[0]===id)||['about','使用说明与许可','工具包离线版 4.0',1,tools[0][4]];
  $('oBadge').innerHTML=icon(item);$('oName').textContent=item[1];$('oDetail').textContent=item[2];
  if(id==='about'){
   root.innerHTML='<div class="panel"><h3>本机使用</h3><p>选择工具后按提示打开文件，处理结果会另存到浏览器下载目录。切换工具前请先保存本次工作。请使用较新的 Chrome、Edge 或 Firefox。直接截图需要浏览器和系统允许屏幕共享。</p><p>图片识别使用随文件附带的 PP-OCRv4 模型。识别结果和自动排版需要人工核对。PDF 处理适用于未加密文件，导出后请保留源文件。</p><button id="oLic">保存第三方许可说明</button></div>';
   $('oLic').onclick=()=>save(new Blob(['\uFEFF',...['oLicenses','paddle-permission','ort-permission','ort-notices'].map(id=>new TextDecoder().decode(Uint8Array.from(atob($(id).textContent.trim()),c=>c.charCodeAt(0)))+'\n')]),'第三方许可.txt');return
  }
  try{const fn=window.OfficeFiles[id]||window.OfficeImages[id]||window.OfficeDocs[id];fn(root)}catch(e){status('工具未能加载。'+e.message,true)}
 }
 window.Desk={open,run,save,esc,status,stem,image,docText,capture,surface,lastShot:()=>latest||window.OBridge.last(),get current(){return current}};
 $('oBrand').onclick=$('oBack').onclick=$('oReturn').onclick=()=>{field.value='';filter=0;open()};
 $('oAbout').onclick=()=>open('about');
 $('oFast').innerHTML=fast.map(([id,label,d])=>`<button data-tool="${id}">${svg(d)}${label}</button>`).join('');
 app.addEventListener('click',e=>{const t=e.target.closest('[data-tool]'),f=e.target.closest('[data-fl]');if(t)open(t.dataset.tool);if(f){filter=Number(f.dataset.fl);render()}});
 note.onclick=()=>{if(!locked)status('')};
 field.oninput=()=>{filter=0;if(current)open();else render()};
 document.addEventListener('keydown',e=>{
  if(app.hidden||locked||e.isComposing)return;
  if(e.key==='Escape'&&field===document.activeElement){field.value='';field.blur();render();return}
  if(e.target.matches('input,textarea,select,[contenteditable=true]')){if(e.target===field&&e.key==='Enter')$('oTiles').querySelector('button')?.click();return}
  if(e.key==='/'){e.preventDefault();field.focus()}
  if(e.key==='Escape'&&current)open()
 });
 document.addEventListener('paste',e=>{if(!app.hidden&&!current&&!locked&&!e.target.matches('input,textarea')){let f=Array.from(e.clipboardData?.files||[]).find(f=>f.type.startsWith('image/'));if(f){e.preventDefault();open('excel');window.OBridge.load(f)}}});
 app.addEventListener('dragover',e=>e.preventDefault());
 app.addEventListener('drop',e=>{e.preventDefault();const fs=[...(e.dataTransfer?.files||[])];if(!current&&!locked&&fs.length===1&&fs[0].type.startsWith('image/')){open('excel');window.OBridge.load(fs[0])}});
 open();
})();