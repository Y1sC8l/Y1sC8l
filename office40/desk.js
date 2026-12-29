(function Office(){
 'use strict';
 const $=id=>document.getElementById(id),app=$('oDesk'),home=$('oHome'),pane=$('oPane'),root=$('oTool'),note=$('oInfo'),field=$('oFind');
 const esc=s=>String(s??'').replace(/[&<>"']/g,a=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[a]));
 const safe=s=>String(s).replace(/[\u0000-\u001f<>:"/\\|?*]/g,'_').replace(/[. ]+$/,'').trim();
 const stem=f=>safe((f?.name||String(f)).replace(/\.[^.]+$/,'')).slice(0,70)||'文档';
 let locked=false,timer,latest=null,current='',cancelled=false;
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
 const tiles=$('oTiles'), buttons=Array.from(tiles.querySelectorAll('[data-tool]'));
 const clean=s=>s.normalize('NFKC').replace(/\s+/g,'').toLowerCase();
 const lookup=buttons.map(el=>({
   el, match:clean([el.querySelector('b').textContent,el.querySelector('small').textContent,
     el.dataset.keys,el.closest('section').querySelector('h2').textContent].join('|'))
 }));
 const nativeTasks=new Set(['excel','word','text','snap']);
 const details={
   pdf:'合并、拆分、旋转、删除页面，或将图片转成 PDF',
   search:'在 Word、Excel、PDF、TXT、CSV 和图片中查找关键词',
   batch:'把多张图片转成 Word、Excel 或文字，可合并或分别导出',
   pdfRead:'识别 PDF 中的扫描页，导出 Word、Excel 或文字',
   convert:'批量压缩、调整尺寸、转换格式或统一命名',
   annotate:'用箭头、方框、文字或马赛克标注图片',
   compareExcel:'按关键列或位置比对两张表格，标出新增、删除和修改的内容',
   compareWord:'比较两份文档的文字内容，导出差异'
 };
 function render(){
   const key=clean(field.value);
   let n=0;
   for(const {el,match} of lookup){
     el.hidden=!!key&&!match.includes(key);
     if(!el.hidden)n++;
   }
   tiles.classList.toggle('oFiltered',!!key);
   $('oHeading').textContent=key?'搜索结果':'全部工具';
   $('oCount').textContent=n;
   $('oReset').hidden=!field.value;
   $('oSlash').hidden=!!field.value;
   $('oEmpty').hidden=!!n;
   home.querySelector('.oBottom').hidden=!!key;
 }
 function resetSearch(){field.value='';render();field.focus()}
 function open(id=''){
   if(locked||window.OBridge?.busy())return;
   const to=buttons.find(b=>b.dataset.tool===id);
   if(id&&id!=='about'&&!to)return;
   if(nativeTasks.has(id)&&!window.OBridge)return status('当前浏览器无法载入图片识别，请更新浏览器。',true);
   const previous=current;
   const label=to?to.querySelector('b').textContent:'使用说明与许可';
   document.title=(id?label+' · ':'')+'工具包离线版 4.0';
   current=id;status('');app.scrollTop=0;$('oDrop').hidden=true;
   root.replaceChildren();
   if(nativeTasks.has(id)){
     app.hidden=true;
     document.body.classList.remove('oActive');
     window.OBridge.go(id);
     if(id!=='snap'&&!$('start').hidden)$('choose').focus({preventScroll:true});
     return;
   }
   document.body.classList.add('oActive');app.hidden=false;
   pane.hidden=!id;home.hidden=!!id;$('oAbout').hidden=!!id;
   if(!id){
     $('oResume').hidden=!window.OBridge?.resumeTask?.();
     field.value='';render();
     if(previous){
       const last=buttons.find(b=>b.dataset.tool===previous)||$('oAbout');
       last.focus({preventScroll:true});
       if(last.getBoundingClientRect().bottom>innerHeight)last.scrollIntoView({block:'center'});
     }
     return;
   }
   $('oBadge').replaceChildren();
   if(to)$('oBadge').append(to.querySelector('.oIcon').cloneNode(true));
   $('oName').textContent=label;
   $('oDetail').textContent=to?(details[id]||to.querySelector('small').textContent):'工具包离线版 4.0';
   $('oName').focus({preventScroll:true});
   if(id==='about'){
     root.innerHTML='<div class="panel oHelp">'+
       '<h3>快速找到工具</h3><p>点击首页的工具卡片即可开始。按 / 搜索工具名称或用途，按回车打开第一项。点击分类名称可以只看这一组，按 Esc 清除筛选。</p>'+
       '<h3>截图与识别</h3><p>在首页拖入或粘贴一张图片即可识别表格。需要 Word 或纯文字时，请先选择“图片转 Word”或“提取文字”。直接截图需要浏览器和系统允许屏幕共享，也可以先用系统截图再粘贴。</p>'+
       '<h3>保存结果</h3><p>切换工具前请先保存本次工作。导出的文件可在浏览器下载记录或你选择的保存位置找到。请保留原文件，核对识别结果与排版。PDF 处理适用于未加密文件。</p>'+
       '<h3>离线使用</h3><p>请用较新的 Chrome、Edge 或 Firefox 打开本地文件。识别模型 PP-OCRv4 和处理组件均已内置，文件只在本机处理。</p>'+
       '<button id="oLic">保存第三方许可说明</button></div>';
     $('oLic').onclick=()=>save(new Blob(['\uFEFF',...['oLicenses','paddle-permission','ort-permission','ort-notices'].map(key=>new TextDecoder().decode(Uint8Array.from(atob($(key).textContent.trim()),c=>c.charCodeAt(0)))+'\n')]),'第三方许可.txt');
     return;
   }
   try{
     const fn=window.OfficeFiles[id]||window.OfficeImages[id]||window.OfficeDocs[id];
     fn(root);
   }catch(e){status('工具未能加载。'+e.message,true)}
 }
 window.Desk={open,run,save,esc,status,stem,image,docText,capture,surface,lastShot:()=>latest||window.OBridge.last(),get current(){return current}};
 $('oBrand').onclick=$('oBack').onclick=$('oReturn').onclick=()=>open();
 $('oAbout').onclick=()=>open('about');
 $('oResume').onclick=()=>open(window.OBridge.resumeTask());
 $('oReset').onclick=$('oShowAll').onclick=resetSearch;
 tiles.addEventListener('click',e=>{
   const t=e.target.closest('button');
   if(!t)return;
   if(t.dataset.tool)open(t.dataset.tool);
   else if(t.hasAttribute('data-group')){field.value=t.textContent;render();field.focus();field.select();app.scrollTop=0}
 });
 note.onclick=()=>{if(!locked)status('')};
 field.oninput=render;
 document.addEventListener('keydown',e=>{
   if(app.hidden||locked||e.isComposing||e.defaultPrevented||e.altKey)return;
   if(!current&&(e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='f'){
     e.preventDefault();field.focus();field.select();return;
   }
   if(e.target===field){
     if(e.key==='Escape'){e.preventDefault();if(field.value)resetSearch();else field.blur()}
     else if(e.key==='Enter'){e.preventDefault();buttons.find(b=>!b.hidden)?.click()}
     else if(e.key==='ArrowDown'){e.preventDefault();buttons.find(b=>!b.hidden)?.focus()}
     return;
   }
   if(e.target.matches('input,textarea,select,[contenteditable=true]'))return;
   if(!current&&e.key==='/'&&!e.ctrlKey&&!e.metaKey){e.preventDefault();field.focus();field.select()}
   if(!current&&(e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='o'){
     e.preventDefault();if(!e.repeat){open('excel');$('choose').click()}
   }
   if(e.key==='Escape'){
     if(current)open();
     else if(field.value)resetSearch();
   }
 });
 function useImage(files,mode='excel'){
   if(files.length!==1||!/^image\//.test(files[0].type)){
     status(files.length>1?'请拖入一张图片。多张图片请使用“批量图片转换”。':'请拖入 PNG、JPG 等格式的图片。',true);
     return;
   }
   open(mode);
   if(app.hidden)window.OBridge.load(files[0]);
 }
 document.addEventListener('paste',e=>{
   if(app.hidden||current||locked||e.target.matches('input,textarea'))return;
   const images=Array.from(e.clipboardData?.files||[]).filter(f=>f.type.startsWith('image/'));
   if(images.length){e.preventDefault();useImage(images)}
 });
 let dragDepth=0;
 const dropMode=e=>{
   const id=e.target.closest?.('[data-tool]')?.dataset.tool;
   return id==='word'||id==='text'?id:'excel';
 };
 app.addEventListener('dragenter',e=>{
   if(!current&&!locked&&Array.from(e.dataTransfer?.types||[]).includes('Files')){
     e.preventDefault();dragDepth++;$('oDrop').hidden=false;
   }
 });
 app.addEventListener('dragover',e=>{
   e.preventDefault();
   if(!$('oDrop').hidden){
     const msg={word:'松开鼠标，图片转 Word',text:'松开鼠标，提取文字',excel:'松开鼠标，图片转 Excel'}[dropMode(e)];
     if($('oDrop').textContent!==msg)$('oDrop').textContent=msg;
   }
 });
 app.addEventListener('dragleave',()=>{if(--dragDepth<=0){dragDepth=0;$('oDrop').hidden=true}});
 app.addEventListener('drop',e=>{
   e.preventDefault();dragDepth=0;$('oDrop').hidden=true;
   if(!current&&!locked)useImage([...(e.dataTransfer?.files||[])],dropMode(e));
 });
 open();
})();
