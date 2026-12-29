(function files(){
 'use strict';
 const {esc,save,run,status,image,stem,docText,surface}=window.Desk,$=id=>document.getElementById(id);
 const bookIO=Workbooks(Shared()),words=WordKit(Shared(),bookIO);
 function fail(s){throw new Error(s)}
 const bytes=id=>Uint8Array.from(atob($(id).textContent.trim()),c=>c.charCodeAt(0));
 const blobURL=id=>URL.createObjectURL(new Blob([bytes(id)],{type:'text/javascript'}));
 let reader,dataPack;
 async function initPdf(){
  if(!reader){
   const src=blobURL('oPdfJs');try{reader=await import(src)}finally{URL.revokeObjectURL(src)}
   reader.GlobalWorkerOptions.workerSrc=blobURL('oPdfWorker');
  }return reader
 }
 class BundledFont {
  async fetch({filename}){const z=await(dataPack??=JSZip.loadAsync(bytes('oPdfFonts')));return z.file('standard_fonts/'+filename).async('uint8array')}
 }
 class BundledMap {
  async fetch({name}){const z=await(dataPack??=JSZip.loadAsync(bytes('oPdfFonts')));return {cMapData:await z.file('cmaps/'+name+'.bcmap').async('uint8array'),compressionType:1}}
 }
 async function withPdf(file,fn){
  const lib=await initPdf();
  const task=lib.getDocument({data:new Uint8Array(await file.arrayBuffer()),isEvalSupported:false,useWorkerFetch:false,useSystemFonts:true,enableXfa:false,disableAutoFetch:true,StandardFontDataFactory:BundledFont,CMapReaderFactory:BundledMap});
  try{return await fn(await task.promise)}
  catch(e){if(e.name==='PasswordException')fail('请先选择未加密的 PDF。');throw e}
  finally{await task.destroy()}
 }
 function pages(str,n,requireRange=false){
  if(!str.trim()){
   if(requireRange)fail('请先填写需要操作的页码。');
   return Array.from({length:n},(_,i)=>i+1)
  }
  const set=new Set();
  for(let x of str.trim().replace(/[，、]/g,',').split(',')){
   const m=x.match(/^\s*(\d+)\s*(?:[-—–至]\s*(\d+))?\s*$/);
   if(!m)fail('页码请按 1,3-5 这样的格式填写。');
   let a=+m[1],b=+(m[2]||m[1]);if(!a||a>b||b>n)fail('请检查页码，当前文档共 '+n+' 页。');
   for(let k=a;k<=b;k++)set.add(k)
  }
  return [...set].sort((a,b)=>a-b)
 }
 async function drawPage(page){
  const box=page.getViewport({scale:1});
  const k=Math.min(2.5,3300/Math.max(box.width,box.height),Math.sqrt(8500000/(box.width*box.height)));
  const v=page.getViewport({scale:k}),canvas=surface(Math.ceil(v.width),Math.ceil(v.height));
  const g=canvas.getContext('2d',{willReadFrequently:true});g.fillStyle='white';g.fillRect(0,0,canvas.width,canvas.height);
  await page.render({canvasContext:g,viewport:v,background:'white'}).promise;return canvas
 }
 async function recognize(c,fmt,label){
  let k=Math.min(1,5600/Math.max(c.width,c.height),Math.sqrt(10500000/(c.width*c.height)));
  const copy=surface(Math.max(1,Math.round(c.width*k)),Math.max(1,Math.round(c.height*k))),g=copy.getContext('2d',{willReadFrequently:true});
  g.fillStyle='white';g.fillRect(0,0,copy.width,copy.height);g.drawImage(c,0,0,copy.width,copy.height);
  const b=await window.OBridge.read(copy,fmt==='xlsx'?'auto':'document',(s,p)=>status(label+' · '+s+' '+p+'%'));
  copy.width=copy.height=1;return b
 }
 function joinedWord(scans){
  let doc,parts=[];
  for(const item of scans){
   const b=item.book,plan=words.pagePlan(b,undefined,null,true);
   const pkg=words.parts(plan,null),xml=pkg['word/document.xml'];
   let body=xml.split('<w:body>')[1].split('</w:body>')[0],i=body.lastIndexOf('<w:sectPr>');
   if(i<0)fail('文档页面格式有误。');
   parts.push(body.slice(0,i)+(item===scans.at(-1)?body.slice(i):'<w:p><w:pPr>'+body.slice(i)+'</w:pPr></w:p>'));doc=pkg
  }
  doc['word/document.xml']=doc['word/document.xml'].replace(/<w:body>[\s\S]*?<\/w:body>/,()=>'<w:body>'+parts.join('')+'</w:body>');
  return new Blob([bookIO.zip(doc)],{type:'application/vnd.openxmlformats-officedocument.wordprocessingml.document'})
 }
 function joinedExcel(scans){
  if(scans.length===1)return new Blob([bookIO.make(scans[0].book,'识别结果',{original:true})],{type:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'});
  const wb=XLSX.utils.book_new();
  for(const [idx,{book:b,label}] of scans.entries()){
   const sheet={'!ref':XLSX.utils.encode_range({r:0,c:0},{r:b.rows-1,c:b.cols-1}),'!merges':[]};
   const {wide,heights}=bookIO.autoLayout(b,true);sheet['!cols']=wide.map(wch=>({wch}));sheet['!rows']=heights.map(hpt=>({hpt}));
   const border=Object.fromEntries(['top','left','bottom','right'].map(k=>[k,{style:'thin',color:{rgb:'B8C7C5'}}]));
   const idCols=new Set();
   for(let r=0;r<b.rows;r++)for(let c=0;c<b.cols;c++){
    const t=b.cells[r][c];if(!t)continue;
    if(r<5&&/编号|编码|证件|身份证|电话|账号|工号|学号|卡号|手机/.test(t.v))idCols.add(c);
    if(t.cs>1||t.rs>1)sheet['!merges'].push({s:{r,c},e:{r:r+t.rs-1,c:c+t.cs-1}});
    const val=bookIO.encode(t.v,idCols.has(c));
    const style={font:{name:'宋体',sz:11,color:{rgb:t.fg||'182B28'},bold:t.weight>36},alignment:{vertical:'center',horizontal:t.align===1?'center':t.align===2?'right':'left',wrapText:true},fill:{patternType:'solid',fgColor:{rgb:t.bg||'FFFFFF'}},border};
    const out={t:val.type==='text'?'s':'n',v:val.value,s:style};if(val.format)out.z=val.format;
    sheet[XLSX.utils.encode_cell({r,c})]=out
   }
   const name=(String(idx+1)+' '+label.replace(/[\[\]*\/\\?:']/g,' ')).slice(0,30);
   XLSX.utils.book_append_sheet(wb,sheet,name)
  }
  return new Blob([XLSX.write(wb,{type:'array',bookType:'xlsx',compression:true})])
 }
 function output(scans,fmt){
  if(fmt==='docx')return joinedWord(scans);
  if(fmt==='xlsx')return joinedExcel(scans);
  return new Blob(['\uFEFF'+scans.map(s=>words.plain(s.book)).join('\r\n\r\n')],{type:'text/plain;charset=utf-8'})
 }
 const zipBlob=z=>z.generateAsync({type:'blob',compression:'DEFLATE',compressionOptions:{level:3}});
 async function convert(files,fmt,range,separate,log,check,pdf){
  const scans=[],archive=separate?new JSZip():null;let count=0,ok=0;
  const read=async(c,label)=>{
   check();count++;
   let b;try{b=await recognize(c,fmt,label)}finally{c.width=c.height=1}
   check();const content=words.plain(b).trim();
   if(!content){log(label+' · 未识别到文字，导出时保留空页或空表。')}
   else {ok++;log(label+' · '+(fmt==='xlsx'?b.rows+' 行 × '+b.cols+' 列':content.length+' 个字符')+'　'+content.replace(/\s+/g,' ').slice(0,88))}
   const item={book:b,label};
   if(separate)archive.file(String(count).padStart(3,'0')+' '+label+'.'+fmt,output([item],fmt));else scans.push(item)
  };
  for(const f of files){
   check();if(pdf)await withPdf(f,async doc=>{
    for(const n of pages(range,doc.numPages)){
     check();const p=await doc.getPage(n);try{await read(await drawPage(p),stem(f)+' 第'+n+'页')}finally{p.cleanup()}
    }
   });else await read(await image(f),stem(f))
  }
  if(!ok)fail('未读到可导出的内容，请换用清晰的图片。');
  status('正在整理 '+count+' 份结果…');check();
  const title=files.length===1?stem(files[0]):'批量转换';
  const out=separate?await zipBlob(archive):output(scans,fmt);
  check();save(out,title+(separate?' 分开导出.zip':' 识别结果.'+fmt))
 }
 async function pdfTools(files,mode,range,angle,log,check){
  const {PDFDocument,degrees}=PDFLib,create=()=>PDFDocument.create(),load=async f=>{
   try{return await PDFDocument.load(await f.arrayBuffer(),{updateMetadata:false})}
   catch{fail('无法读取 '+f.name+'，请选择未加密的有效 PDF。')}
  };
  const pdf=await create();
  if(mode==='images'){
   for(const f of files){
    check();const im=await image(f),bytes=await new Promise(r=>im.toBlob(r,'image/png'));
    if(!bytes)fail('无法转换图片。');
    const picture=await pdf.embedPng(await bytes.arrayBuffer());
    let {width:w,height:h}=picture;const scale=Math.min(1,14000/Math.max(w,h));
    w*=scale;h*=scale;const page=pdf.addPage([w,h]);page.drawImage(picture,{x:0,y:0,width:w,height:h});
    im.width=im.height=1;log('已添加 '+f.name)
   }
  }else if(mode==='merge'){
   for(const f of files){
    check();const doc=await load(f);
    for(const page of await pdf.copyPages(doc,doc.getPageIndices()))pdf.addPage(page);
    log(f.name+' · '+doc.getPageCount()+' 页')
   }
  }else{
   const input=await load(files[0]),n=input.getPageCount(),select=pages(range,n,mode==='delete');
   log('共 '+n+' 页，选中 '+select.length+' 页');
   if(mode==='split'){
    const zip=new JSZip();
    for(const i of select){
     check();const doc=await create(),[p]=await doc.copyPages(input,[i-1]);doc.addPage(p);zip.file('第'+String(i).padStart(3,'0')+'页.pdf',await doc.save())
    }
    const out=await zipBlob(zip);check();save(out,stem(files[0])+' 拆分.zip');return
   }
   if(mode==='delete'&&select.length===n)fail('至少保留一页。');
   const chosen=new Set(select);
   for(const [i,page] of (await pdf.copyPages(input,input.getPageIndices())).entries()){
    if(chosen.has(i+1)){if(mode==='delete')continue;if(mode==='rotate')page.setRotation(degrees((page.getRotation().angle+angle)%360))}
    pdf.addPage(page)
   }
  }
  check();if(!pdf.getPageCount())fail('PDF 没有可用页面。');
  const data=await pdf.save();check();save(new Blob([data],{type:'application/pdf'}),(files.length===1?stem(files[0])+' ':'')+({merge:'合并文档',images:'图片合集',rotate:'旋转页面',delete:'删除页面'}[mode])+'.pdf')
 }

 async function search(files,key,ocr,log,check){
  const norm=s=>String(s||'').normalize('NFKC').replace(/\s/g,'').toLowerCase();
  const q=norm(key);if(!q)fail('请填写要搜索的关键词。');
  let count=0,skipped=0,errs=0;
  for(let i=0;i<files.length;i++){
   check();let f=files[i];status('正在搜索 '+(i+1)+' / '+files.length+'　'+f.name);
   function match(loc,t){
    if(!norm(t).includes(q))return;
    count++;if(count>500)return;
    const flat=String(t).replace(/\s+/g,' '),pos=Math.max(0,flat.toLowerCase().indexOf(key.toLowerCase()));
    log(f.name+'　'+loc+'\n'+(pos>60?'…':'')+flat.slice(Math.max(0,pos-60),pos+key.length+100)+(flat.length>pos+key.length+100?'…':''),key)
   }
   try{
    if(/\.(docx|txt|csv)$/i.test(f.name)){
     const lines=(/\.docx$/i.test(f.name)?await docText(f):await f.text()).split(/\r?\n/);
     lines.forEach((s,j)=>match('第 '+(j+1)+' 行',s))
    }else if(/\.(xlsx|xls|xlsm)$/i.test(f.name)){
     const wb=XLSX.read(await f.arrayBuffer(),{type:'array',cellHTML:false,bookVBA:false});
     for(const s of wb.SheetNames){
      const ws=wb.Sheets[s];
      for(const k of Object.keys(ws))if(!k.startsWith('!'))match(s+' · '+k,ws[k].w??ws[k].v)
     }
    }else if(/\.pdf$/i.test(f.name)){
     await withPdf(f,async doc=>{
      for(let i=1;i<=doc.numPages;i++){
       check();const p=await doc.getPage(i);try{
        let txt=(await p.getTextContent()).items.map(t=>t.str||'').join('');
        if(!txt.trim()&&!ocr){skipped++;continue}
        if(!txt.trim()&&ocr)txt=words.plain(await recognize(await drawPage(p),'txt',f.name+' 第'+i+'页'));
        match('第 '+i+' 页',txt)
       }finally{p.cleanup()}
      }
     })
    }else if(ocr&&/\.(png|jpe?g|webp|gif|bmp)$/i.test(f.name))match('图片',words.plain(await recognize(await image(f),'txt',f.name)));
    else skipped++;
   }catch(e){check();errs++;log(f.name+'　读取失败　'+e.message)}
  }
  const summary='搜索完成，找到 '+count+' 处'+(count>500?'，仅显示前 500 处':'')+(skipped?'。跳过 '+skipped+' 张图片、无文字页或不支持的文件，可勾选图片识别后重试。':'')+(errs?'　读取失败 '+errs+' 份':'');
  log(summary);status(summary)
 }
 const formats={docx:'Word 文档 (.docx)',xlsx:'Excel 工作簿 (.xlsx)',txt:'纯文字 (.txt)'};
 const actions={merge:'合并 PDF',split:'逐页拆分为 ZIP',rotate:'旋转页面',delete:'删除页面',images:'图片转 PDF'};
 const acceptImages='.png,.jpg,.jpeg,.webp,.bmp,.gif';
 function mount(root,kind){
  const searchMode=kind==='search',pdf=kind==='pdf',fromPDF=kind==='pdfRead';
  root.innerHTML=`<div class="panel">
   <div class="row">${searchMode?'<label>关键词　<input type="text" id="fxKey" placeholder="输入文字、金额或编号"></label><label><input type="checkbox" id="fxOcr"> 同时识别图片和扫描页（较慢）</label>':`<label>${pdf?'操作':'导出为'}　<select id="fxMode">${Object.entries(pdf?actions:formats).map(([v,l])=>`<option value="${v}">${l}</option>`).join('')}</select></label>
   ${pdf?'<label id="fxTurn" hidden>顺时针旋转　<select id="fxAngle"><option value="90">90°</option><option value="180">180°</option><option value="270">270°</option></select></label>':'<label><input id="fxSeparate" type="checkbox"> 各自导出，打包为 ZIP</label>'}`}</div>
   <div class="row"><label id="fxLabel" for="fxFiles"></label><input type="file" id="fxFiles" multiple></div>
   <div id="fxList" class="oList preview"></div>
   <div class="row" id="fxPages" hidden><label>页码范围　<input type="text" id="fxRange" placeholder="例如 1,3-5"></label><span class="hint" id="fxRangeInfo"></span></div>
   <p class="hint" id="fxHint"></p>
   <div class="row"><button class="primary" id="fxGo">${searchMode?'开始搜索':pdf?'开始处理':'开始转换'}</button><button id="fxClear">清空文件</button><button id="fxStop" hidden>停止处理</button></div>
   </div><div class="panel" id="fxResults" hidden><b>${searchMode?'搜索结果':'处理记录'}</b><div id="fxLog" class="oLog"></div></div>`;
  const pick=$('fxFiles'),mode=$('fxMode'),out=$('fxLog'),stop=$('fxStop');
  let files=[],stopped=false;
  function check(){if(stopped)throw new DOMException('已停止','AbortError')}
  function log(s,key=''){
   $('fxResults').hidden=false;
   const row=document.createElement('div');
   if(key&&s.toLowerCase().includes(key.toLowerCase())){
    const i=s.toLowerCase().indexOf(key.toLowerCase()),mark=document.createElement('mark');
    mark.textContent=s.slice(i,i+key.length);
    row.append(s.slice(0,i),mark,s.slice(i+key.length))
   }else row.textContent=s;
   out.append(row)
  }
  function show(){
   $('fxList').innerHTML=files.map((f,i)=>`<div><span>${i+1}. ${esc(f.name)}　<small>${Math.max(1,Math.round(f.size/1024))} KB</small></span>${files.length>1&&!searchMode?`<button title="上移" data-i="${i}" data-step="-1" ${i?'':'disabled'}>↑</button><button title="下移" data-i="${i}" data-step="1" ${i===files.length-1?'disabled':''}>↓</button>`:''}<button data-i="${i}" data-step="0">移除</button></div>`).join('');
   $('fxResults').hidden=true;out.replaceChildren()
  }
  function config(clear=true){
   const op=mode?.value,images=op==='images'||kind==='batch',single=pdf&&!['images','merge'].includes(op);
   pick.multiple=!single;
   pick.accept=searchMode?'.docx,.txt,.csv,.xlsx,.xls,.xlsm,.pdf,'+acceptImages:images?acceptImages:'.pdf';
   $('fxLabel').textContent=searchMode?'选择文件（可多选）':images?'选择图片（可多选）':single?'选择 PDF':'选择 PDF（可多选）';
   $('fxPages').hidden=!(single||fromPDF);
   $('fxRangeInfo').textContent=op==='delete'?'填写要删除的页码，至少保留一页。':fromPDF?'留空处理全部页面。每个文件使用相同范围。':'留空处理全部页面。';
   if(pdf)$('fxTurn').hidden=op!=='rotate';
   $('fxHint').textContent=searchMode?'支持 DOCX 正文、Excel 单元格、PDF、TXT 和 CSV。识别扫描件时请勾选上方选项。':pdf?(images?'每张图为一页，使用上下箭头调整顺序。':'适用于未加密 PDF。按页面处理，复杂表单、书签和签名可能无法保留。'):(fromPDF?'PDF 将逐页按图像识别，支持扫描件。':'可分次添加图片，使用上下箭头调整顺序。')+(op==='xlsx'?'默认每页一张工作表，导出后请核对数字。':op==='docx'?'默认分页合并为可编辑文档，去除底色。':'默认按顺序合并为一个文字文件。');
   if(clear){files=[];pick.value='';$('fxRange').value='';show()}
  }
  if(mode)mode.onchange=()=>config(pdf);
  config();
  pick.onchange=()=>{if(pick.files.length){files=pick.multiple?files.concat([...pick.files]):[pick.files[0]];pick.value='';show()}};
  $('fxList').onclick=e=>{const b=e.target.closest('button');if(!b)return;const i=+b.dataset.i,d=+b.dataset.step;
   if(!d)files.splice(i,1);else [files[i],files[i+d]]=[files[i+d],files[i]];show()};
  $('fxClear').onclick=()=>config();
  stop.onclick=()=>{stopped=true;status('本次操作完成后将停止…')};
  $('fxGo').onclick=()=>run(async()=>{
   if(!files.length)fail('请先选择文件。');
   const input=files.slice(),op=mode?.value,range=$('fxRange').value;
   if(pdf&&op==='merge'&&files.length<2)fail('合并时请选择至少两份 PDF。');
   stopped=false;stop.hidden=false;out.replaceChildren();
   for(const c of root.querySelectorAll('button,input,select'))if(c!==stop&&!c.disabled){c.disabled=true;c.dataset.fxl='1'}
   try{
    if(searchMode)await search(input,$('fxKey').value.trim(),$('fxOcr').checked,log,check);
    else if(pdf)await pdfTools(input,op,range,Number($('fxAngle').value),log,check);
    else await convert(input,op,range,$('fxSeparate').checked,log,check,fromPDF)
   }catch(e){log(e.name==='AbortError'?'已停止':e.message);throw e}
   finally{stop.hidden=true;for(const c of root.querySelectorAll('[data-fxl]')){c.disabled=false;delete c.dataset.fxl}}
  })
 }
 window.OfficeFiles=Object.fromEntries(['pdfRead','batch','pdf','search'].map(id=>[id,root=>mount(root,id)]))
})();