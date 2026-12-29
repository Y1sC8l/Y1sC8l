(()=>{

 const [save,run,esc,status,docText,stem]=['save','run','esc','status','docText','stem'].map(name=>(...args)=>window.Desk[name](...args));
 const $=(root,id)=>root.querySelector('#'+id);
 const node=(root,id,action)=>$(root,id).addEventListener('click',()=>run(action));
 const label=(target,text,inner)=>`<label for="${target}">${text} ${inner}</label>`;
 const picker=(id,text,ext,multi=false)=>label(id,text,`<input id="${id}" type="file" accept="${ext}" ${multi?'multiple':''}>`);
 const bookExt='.xlsx,.xls,.xlsm';
 const single=(root,id)=>{let f=$(root,id).files[0]; if(!f)throw Error('请先选择文件。');return f};
 const small=s=>String(s??'').replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f\ufffe\uffff]/g,'');
 const trim=s=>small(s).trim();
 const plain=v=>v&&typeof v==='object'?String(v.w??v.v??''):String(v??'');
 const col=i=>XLSX.utils.encode_col(i);
 const norm=s=>trim(s).toLowerCase();
 const tone={'新增':'D9F4E4','删除':'FDE1DB','变更':'FFF0BD','表头':'DBEAEF','重复':'FFEDBA'};
 function table(root,head,rows,message){
  const show=v=>esc(plain(v).slice(0,180)+(plain(v).length>180?'…':''));
  $(root,'odResult').innerHTML=`<strong>${esc(message)}</strong><div style="overflow:auto;max-height:320px;margin-top:10px"><table style="border-collapse:collapse;width:100%;font-size:13px"><thead><tr>${head.slice(0,24).map(x=>`<th style="text-align:left;white-space:nowrap;padding:7px;background:#e7f0f2">${show(x)}</th>`).join('')}</tr></thead><tbody>${rows.slice(0,80).map(r=>`<tr style="background:#${tone[plain(r[0])]||'FFFFFF'}">${r.slice(0,24).map(x=>`<td style="min-width:66px;padding:7px;border-bottom:1px solid #dfebe9;white-space:pre-wrap;overflow-wrap:anywhere">${show(x)}</td>`).join('')}</tr>`).join('')}</tbody></table></div>${rows.length>80||head.length>24?'<div class="hint">预览仅显示前 80 行、24 列，导出包含全部结果。</div>':''}`;
 }
 function exportBook(sheets,name){
  const wb=XLSX.utils.book_new(), names=new Set();
  for(const s of sheets){
   const a=[s.head,...s.rows],width=s.head.length;
   const ws={'!ref':`A1:${col(width-1)}${a.length}`,'!cols':Array.from({length:width},(_,j)=>({wch:Math.max(12,...a.slice(0,140).map(row=>Math.min(54,plain(row[j]).replace(/[^\x00-\xff]/g,'aa').length+4)))}))};
   if(a.length>1)ws['!autofilter']={ref:ws['!ref']};
   for(let i=0;i<a.length;i++){
    let color=i===0?'195E58':s.color?tone[plain(a[i][0])]:null;
    for(let j=0;j<width;j++){
     const v=a[i][j];if((v==null||v==='')&&!color)continue;
     const cell=v&&typeof v==='object'?{v:v.v,t:v.t,z:v.z}:{t:typeof v==='number'?'n':'s',v:typeof v==='number'?v:small(v)};
     if(cell.t==='s'&&cell.v.length>32767)throw Error('有单元格内容超过 Excel 的长度限制，请先拆分。');
     if(color)cell.s={fill:{patternType:'solid',fgColor:{rgb:color}},font:{name:'微软雅黑',bold:!i,color:{rgb:i?'18312C':'FFFFFF'}},alignment:{vertical:'center',wrapText:true}};
     ws[col(j)+(i+1)]=cell;
    }
   }
   let base=trim(s.title).replace(/[\\\/?*:\[\]\x00-\x1f]/g,'_').replace(/^'+|'+$/g,'')||'空白';
   if(/^history$/i.test(base))base='分组 '+base;
   const cut=(s,n)=>s.slice(0,n).replace(/[\ud800-\udbff]'?$|'+$/g,'')||'组';
   let sheet=cut(base,31);
   for(let i=2;names.has(norm(sheet));i++)sheet=cut(base,30-String(i).length)+'_'+i;
   names.add(norm(sheet));XLSX.utils.book_append_sheet(wb,ws,sheet);
  }
  let bytes=XLSX.write(wb,{bookType:'xlsx',type:'array',compression:true});
  save(new Blob([bytes],{type:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'}),name+'.xlsx');
 }
 async function readBook(f){
  if(!f)throw Error('请选择 Excel 工作簿。');
  if(f.size>80*1024*1024)throw Error('单个工作簿请控制在 80 MB 以内。');
  status('正在读取 '+f.name);
  const wb=XLSX.read(await f.arrayBuffer(),{type:'array',cellNF:true,cellText:true,cellFormula:true,bookVBA:false});
  if(!wb.SheetNames?.length)throw Error('找不到工作表，请检查文件格式。');
  return wb;
 }
 function data(wb,name,header){
  const ws=wb.Sheets[name],ref=ws?.['!ref'];
  if(!ref)throw Error('工作表“'+name+'”没有数据。');
  const range=XLSX.utils.decode_range(ref);
  if(range.e.r<header-1||range.e.c>=16384||header<1||!Number.isInteger(header))throw Error('请检查表头行号。');
  const width=range.e.c+1;
  if((range.e.r-header+2)*width>650000)throw Error('工作表“'+name+'”范围过大，请先缩小使用范围。');
  const rows=[];let head;
  for(let i=header-1;i<=range.e.r;i++){
   let r=Array(width);let filled=false;
   for(let j=0;j<width;j++){
    const cell=ws[col(j)+(i+1)];if(!cell)continue;
    if(cell.f&&cell.v==null)throw Error('“'+name+'”含没有计算结果的公式，请先在办公软件中重新计算并保存。');
    if(cell.v==null||cell.v==='')continue;
    const w=String(cell.w??cell.v);filled=true;
    r[j]=cell.t==='n'||cell.t==='b'?{v:cell.v,t:cell.t,z:cell.z||'General',w}:w;
   }
   if(i===header-1)head=Array.from(r,plain);
   else if(filled)rows.push({r,index:i+1});
  }
  const counts=new Map();
  const ids=head.map((h,i)=>{let k=norm(h);let n=(counts.get(k)||0)+1;counts.set(k,n);return JSON.stringify(k?[k,n]:[null,i])});
  return {name,head,ids,rows,header};
 }
 function keys(line,head){
  if(!trim(line))return [];
  return [...new Set(line.split(/[,，、]/).map(s=>{
    s=trim(s);
    let i=/^[A-Za-z]{1,3}$/.test(s)?XLSX.utils.decode_col(s.toUpperCase()):head.findIndex(h=>norm(h)===norm(s));
    if(i>=head.length)i=head.findIndex(h=>norm(h)===norm(s));
    if(!s||i<0||i>=head.length)throw Error('找不到列“'+s+'”，请填写列字母，例如 A,C。');
    return i;
  }))];
 }
 function resultManager(root){
  let ready=null;
  const btn=$(root,'odDownload');
  function clear(){ready=null;btn.disabled=true;$(root,'odResult').innerHTML=''}
  root.querySelectorAll('input,select,textarea').forEach(el=>['input','change'].forEach(t=>el.addEventListener(t,clear)));
  node(root,'odDownload',async()=>{if(ready)await ready()});
  return fn=>{ready=fn;btn.disabled=!fn};
 }
 const tools=(id,title,download)=>`<div class="row"><button class="primary" id="${id}">${title}</button><button id="odDownload" disabled>${download}</button></div><div class="preview" id="odResult" aria-live="polite"></div>`;
 function compareExcel(root){
  const side=(id,t)=>`<div class="panel">${picker('odFile'+id,t,bookExt)}<div class="row">${label('odSheet'+id,'工作表',`<select id="odSheet${id}"><option>首张工作表</option></select>`)}</div></div>`;
  root.innerHTML=`<div class="row">${side('A','原工作簿')}${side('B','新工作簿')}</div><div class="panel"><div class="row"><label>对比方式 <select id="odMode"><option value="position">按原始行列位置</option><option value="key">按关键列匹配</option></select></label><label>表头行 <input id="odHead" type="number" min="1" value="1" style="width:68px"></label><label id="odKeyLine" hidden>关键列 <input id="odKey" value="A" style="width:130px"></label></div><p class="hint">比较显示值，不比较字体与公式。关键列可用 A 或 A,C，列名相同会自动对齐。重复键按出现顺序匹配，空键按行号匹配。</p>${tools('odCompare','开始对比','导出标色差异表')}</div>`;
  const ready=resultManager(root),cache={};
  $(root,'odMode').onchange=()=>{$(root,'odKeyLine').hidden=$(root,'odMode').value!=='key'};
  for(const id of ['A','B']){
   const pick=$(root,'odFile'+id),sel=$(root,'odSheet'+id);
   pick.addEventListener('change',()=>{
    sel.innerHTML='<option>首张工作表</option>';delete cache[id];
    if(!pick.files.length)return;
    const f=pick.files[0];
    run(async()=>{const wb=await readBook(f);if(f!==pick.files[0])return;cache[id]={f,wb};
     sel.innerHTML=wb.SheetNames.map((name,i)=>`<option value="${i}">${esc(name)}</option>`).join('');status('已读取 '+f.name)});
   });
  }
  node(root,'odCompare',async()=>{
   const header=+$(root,'odHead').value;
   async function sheet(id){const f=single(root,'odFile'+id);const wb=cache[id]?.f===f?cache[id].wb:await readBook(f);return data(wb,wb.SheetNames[$(root,'odSheet'+id).selectedIndex<0?0:$(root,'odSheet'+id).selectedIndex],header)}
   const a=await sheet('A'),b=await sheet('B'),byKey=$(root,'odMode').value==='key';
   const k=byKey?keys($(root,'odKey').value,a.head):[];
   if(byKey&&!k.length)throw Error('请填写关键列。');
   const m=new Map(b.ids.map((id,i)=>[id,i])),kb=k.map(i=>m.get(a.ids[i]));
   if(kb.some(i=>i==null))throw Error('新表缺少对应的关键列表头，请检查列名或使用按位置对比。');
   const pairs=a.head.map((_,i)=>[i,byKey?m.get(a.ids[i]):i<b.head.length?i:null]);
   const used=new Set(pairs.map(p=>p[1]));
   b.head.forEach((_,j)=>{if(!used.has(j))pairs.push([null,j])});
   const out=[];
   function compare(x,y,key,isHead=false){
    const type=!x?'新增':!y?'删除':'变更';
    let printed=false;
    for(const [i,j] of pairs){
     const u=i==null?'':plain(x?.r[i]),v=j==null?'':plain(y?.r[j]);
     if(u===v)continue;
     const why=isHead?(i==null?'新增':j==null?'删除':'变更'):type;
     out.push([why,key,x&&i!=null?col(i)+x.index:'',y&&j!=null?col(j)+y.index:'',isHead?'表头':a.head[i]||b.head[j]||col(i??j),u,v]);printed=true;
     if(out.length>110000)throw Error('差异较多，请分段比较。');
    }
    return printed;
   }
   compare({r:a.head,index:header},{r:b.head,index:header},'表头',true);
   let added=0,removed=0,changed=0,dup=0,empty=0;
   function index(table,ks){
    const cnt=new Map(),result=new Map();
    for(const obj of table.rows){
     const fields=ks.map(i=>trim(plain(obj.r[i]))),blank=fields.some(s=>!s);
     const base=blank||!byKey?'r'+obj.index:'k'+JSON.stringify(fields);
     const rank=(cnt.get(base)||0)+1;cnt.set(base,rank);
     if(blank)empty++;if(rank>1)dup++;
     obj.key=blank||!byKey?'第 '+obj.index+' 行':fields.join(' / ')+(rank>1?'（'+rank+'）':'');
     result.set(JSON.stringify([base,rank]),obj);
    }return result;
   }
   const old=index(a,k),fresh=index(b,kb);
   for(const [id,x] of old){
    const y=fresh.get(id);if(compare(x,y,x.key)){if(!y)removed++;else changed++}
    fresh.delete(id);
   }
   for(const y of fresh.values())if(compare(null,y,y.key))added++;
   const head=['类型','关键值或行号','原表位置','新表位置','列名','原值','新值'];
   const msg=`新增 ${added} 行，删除 ${removed} 行，变更 ${changed} 行。含表头共 ${out.length} 处差异。`+((empty||dup)?` 两表中有 ${dup} 条重复键、${empty} 条空键记录，请核对。`:'');
   table(root,head,out,msg);ready(()=>exportBook([{title:'差异明细',head,rows:out,color:true}],'Excel差异对比'));status(msg);
  });
 }


 function organize(root){
  root.innerHTML=`<div class="panel">${picker('odBooks','选择一个或多个工作簿',bookExt,true)}<div class="row"><label>整理方式 <select id="odTask"><option value="merge">合并多个文件</option><option value="unique">去重，保留第一条</option><option value="duplicates">查重复，含第一条</option><option value="split">按列拆到不同工作表</option><option value="batch">按行数拆分</option></select></label><label>表头行 <input type="number" id="odHeader" value="1" min="1" style="width:65px"></label><label><input type="checkbox" id="odAll"> 包含全部工作表</label></div><div class="row"><label id="odColumnsLine" hidden>依据列 <input type="text" id="odColumns" placeholder="例如 A,C" style="width:135px"></label><label hidden id="odBatchLine">每张表的行数 <input type="number" id="odBatch" value="100" min="1"></label><label><input type="checkbox" id="odTrace"> 附来源文件、工作表和行号</label></div><p class="hint">默认取每个文件的首张工作表，表头同名自动对齐。空行跳过，公式按已有结果导出。去重和查重复时，依据列留空会比较整行。拆分结果保存在同一工作簿中。</p>${tools('odBuild','开始整理','导出 Excel')}</div>`;
  const ready=resultManager(root);
  $(root,'odTask').onchange=()=>{
   const task=$(root,'odTask').value;
   $(root,'odColumnsLine').hidden=!['unique','duplicates','split'].includes(task);
   $(root,'odBatchLine').hidden=task!=='batch';
  };
  node(root,'odBuild',async()=>{
   const files=Array.from($(root,'odBooks').files),task=$(root,'odTask').value;
   if(!files.length)throw Error('请选择要整理的工作簿。');
   const list=[],columns=new Map(),head=[];let count=0;
   for(const f of files){
    const wb=await readBook(f);
    for(const name of wb.SheetNames.slice(0,$(root,'odAll').checked?undefined:1)){
     if(!wb.Sheets[name]?.['!ref'])continue;
     const d=data(wb,name,+$(root,'odHeader').value);
     d.map=d.ids.map((id,j)=>{if(!columns.has(id)){columns.set(id,head.length);head.push(d.head[j]||('未命名 '+col(j)))}return columns.get(id)});
     list.push({d,f});count+=d.rows.length;
     if(count*head.length>650000||head.length>16380)throw Error('结果较大，请分组整理。');
    }
   }
   if(!count)throw Error('没有可整理的数据，请检查表头行。');
   let ks=['merge','batch'].includes(task)?[]:keys($(root,'odColumns').value,head);
   if(task==='split'&&!ks.length)throw Error('请填写一列或多列作为拆分依据。');
   if(ks.some(i=>list.some(item=>!item.d.map.includes(i))))throw Error('部分工作表缺少依据列，请确认表头是否一致。');
   if(!ks.length&&['unique','duplicates'].includes(task))ks=head.map((_,i)=>i);
   const trace=$(root,'odTrace').checked,all=[],freq=new Map();
   for(const {d,f} of list){
    for(const {r,index} of d.rows){
     const vals=Array(head.length).fill('');
     d.map.forEach((dest,src)=>{vals[dest]=r[src]??''});
     const parts=ks.map(i=>trim(plain(vals[i]))),key=JSON.stringify(parts);
     if(trace)vals.push(f.name,d.name,index);
     freq.set(key,(freq.get(key)||0)+1);
     all.push({vals,key,name:parts.join(' - ')||'空白'});
    }
   }
   if(trace)head.push('来源文件','来源工作表','来源行号');
   const fresh=new Set(),sheets=[],batch=+$(root,'odBatch').value;
   if(task==='batch'&&(!Number.isInteger(batch)||batch<1))throw Error('每张表的行数应为正整数。');
   const title={merge:'合并结果',unique:'去重结果',duplicates:'重复记录',batch:'分批结果',split:'拆分结果'}[task];
   const buckets=new Map();let output=0;
   if(task==='duplicates')head.unshift('出现次数');
   for(const {vals,key,name} of all){
    if(task==='unique'&&fresh.has(key))continue;
    fresh.add(key);
    if(task==='duplicates'){if(freq.get(key)<2)continue;vals.unshift(freq.get(key))}
    const id=task==='split'?key:task==='batch'?Math.floor(output/batch):0;
    if(!buckets.has(id)){
     if(sheets.length>=256)throw Error('拆分结果超过 256 张工作表，请修改依据列或分批数量。');
     const sheet={title:task==='split'?name:task==='batch'?'第 '+(id+1)+' 批':title,head,rows:[]};
     buckets.set(id,sheet);sheets.push(sheet);
    }
    buckets.get(id).rows.push(vals);output++;
   }
   if(!sheets.length)sheets.push({title,head,rows:[]});
   const msg=`共读取 ${files.length} 个文件、${count} 行数据，整理后 ${output} 行、${sheets.length} 张工作表。`+(sheets.length>1?' 当前预览第一张。':'');
   table(root,head,sheets[0].rows,msg);ready(()=>exportBook(sheets,title));status(msg);
  });
 }
 const wns='http://schemas.openxmlformats.org/wordprocessingml/2006/main',rns='http://schemas.openxmlformats.org/officeDocument/2006/relationships',pk='http://schemas.openxmlformats.org/package/2006/relationships';
 const xe=s=>small(s).replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;');
 function wr(text,style={}){
  const {size=24,font='宋体',color='17222C',bold=false,mark=''}=style;
  const content=String(text).split(/\t/).map(t=>`<w:t xml:space="preserve">${xe(t)}</w:t>`).join('<w:tab/>');
  return `<w:r><w:rPr><w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman" w:eastAsia="${font}"/>${bold?'<w:b/>':''}${mark==='del'?'<w:strike/>':''}<w:color w:val="${color}"/><w:sz w:val="${size}"/><w:szCs w:val="${size}"/>${mark==='ins'?'<w:u w:val="single"/>':''}</w:rPr>${content}</w:r>`;
 }
 function wp(runs,style={}){
  const {align='left',indent=0,right=0,before=0,after=0,lead=400,keep=false}=style;
  return `<w:p><w:pPr>${keep?'<w:keepNext/><w:keepLines/>':''}<w:snapToGrid w:val="0"/><w:spacing w:line="${lead}" w:lineRule="exact" w:before="${before}" w:after="${after}"/><w:ind w:firstLine="${indent}" w:right="${right}"/><w:jc w:val="${align}"/></w:pPr>${runs}</w:p>`;
 }
 async function writeDoc(body,filename,official=false,footer=false){
  const zip=new JSZip();
  zip.file('[Content_Types].xml',`<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>${footer?'<Override PartName="/word/footer1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml"/>':''}</Types>`);
  zip.file('_rels/.rels',`<Relationships xmlns="${pk}"><Relationship Id="rId1" Type="${rns}/officeDocument" Target="word/document.xml"/></Relationships>`);
  if(footer){
   zip.file('word/_rels/document.xml.rels',`<Relationships xmlns="${pk}"><Relationship Id="rId1" Type="${rns}/footer" Target="footer1.xml"/></Relationships>`);
   zip.file('word/footer1.xml',`<w:ftr xmlns:w="${wns}">${wp(wr('— ')+`<w:fldSimple w:instr=" PAGE ">${wr('1')}</w:fldSimple>`+wr(' —'),{align:'center'})}</w:ftr>`);
  }
  const mar=official?[2098,1474,1984,1587]:[1250,1300,1250,1300];
  zip.file('word/document.xml',`<w:document xmlns:w="${wns}" xmlns:r="${rns}"><w:body>${body}<w:sectPr>${footer?'<w:footerReference w:type="default" r:id="rId1"/>':''}<w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="${mar[0]}" w:right="${mar[1]}" w:bottom="${mar[2]}" w:left="${mar[3]}" w:header="850" w:footer="1020" w:gutter="0"/></w:sectPr></w:body></w:document>`);
  const blob=await zip.generateAsync({type:'blob',compression:'DEFLATE',mimeType:'application/vnd.openxmlformats-officedocument.wordprocessingml.document'});
  save(blob,filename+'.docx');
 }
 function linesOf(s){return String(s??'').replace(/\r\n?/g,'\n').split('\n')}
 // Limit the dynamic programming matrix; identical prefix and suffix are never discarded.
 function alignPairs(a,b,key){
  let start=0,m=a.length,n=b.length;const out=[];
  while(start<m&&start<n&&key(a[start])===key(b[start])){out.push([a[start],b[start]]);start++}
  while(m>start&&n>start&&key(a[m-1])===key(b[n-1])){m--;n--}
  let i=start,j=start;const width=n-start+1;
  if((m-start+1)*width<=2200000){
   const matrix=new Uint32Array((m-start+1)*width),u=a.slice(start,m).map(key),v=b.slice(start,n).map(key);
   for(let x=u.length-1;x>=0;x--)for(let y=v.length-1;y>=0;y--){
    let p=x*width+y;matrix[p]=u[x]===v[y]?1+matrix[p+width+1]:Math.max(matrix[p+width],matrix[p+1]);
   }
   while(i<m&&j<n){
    let p=(i-start)*width+j-start;
    if(u[i-start]===v[j-start])out.push([a[i++],b[j++]]);
    else if(matrix[p+width]>=matrix[p+1])out.push([a[i++],null]);
    else out.push([null,b[j++]]);
   }
  }
  while(i<m)out.push([a[i++],null]);
  while(j<n)out.push([null,b[j++]]);
  while(i<a.length)out.push([a[i++],b[j++]]);
  return out;
 }


 function compareWord(root){
  root.innerHTML=`<div class="panel"><div class="row">${picker('odOld','原文档','.docx')}${picker('odNew','新文档','.docx')}</div><p class="hint">比较 DOCX 正文文字，不比较字体、图片或页眉。红色删除线表示原文删去，绿色下划线表示新文新增。导出为可编辑的标注版，不含 Word 修订记录。</p><label><input type="checkbox" id="odIgnore"> 忽略空格与空白段落</label>${tools('odDiff','开始对比','导出 Word 对比稿')}</div>`;
  const ready=resultManager(root);
  node(root,'odDiff',async()=>{
   const f=single(root,'odOld'),g=single(root,'odNew'),ignore=$(root,'odIgnore').checked;
   const key=t=>ignore?t.replace(/\s+/gu,''):t;
   const lines=async f=>{let t=await docText(f);if(!trim(t))throw Error('文档“'+f.name+'”中未读到正文文字。');return linesOf(t).filter(s=>!ignore||key(s))};
   const a=await lines(f),b=await lines(g);
   if(a.length+b.length>24000||a.concat(b).join('').length>1200000)throw Error('文档较大，请分章比较。');
   const pairs=alignPairs(a,b,key);
   let plus=0,minus=0,edits=0,html='',body='',paragraphs=0;
   const old=[],fresh=[];
   function addLine(chunks){
    let rich='',visible='',pending='',prior='';
    const show=paragraphs<280;
    function flush(){
     if(!pending)return;
     const line=show?esc(pending):'',role=prior;
     if(role==='del'){
      rich+=wr(pending,{color:'B22A27',mark:'del'});if(show)visible+='<del style="background:#fff0eb;color:#a82b25">'+line+'</del>';
     }else if(role==='ins'){
      rich+=wr(pending,{color:'007551',mark:'ins'});if(show)visible+='<ins style="background:#e2f6ed;color:#08694d">'+line+'</ins>';
     }else{rich+=wr(pending);if(show)visible+=line}
     pending='';
    }
    for(const [left,right] of chunks){
     let role=left===null?'ins':right===null?'del':'same';
     if(role!==prior)flush();
     prior=role;pending+=(right??left);
    }
    flush();
    body+=wp(rich,{after:90});
    if(show)html+='<p style="white-space:pre-wrap;overflow-wrap:anywhere;margin:8px 0">'+(visible||'<br>')+'</p>';
    paragraphs++;
   }
   function changed(){
    for(let k=0;k<Math.max(old.length,fresh.length);k++){
     const left=old[k],right=fresh[k];
     if(left==null){plus++;addLine([[null,right||'〔空行〕']])}
     else if(right==null){minus++;addLine([[left||'〔空行〕',null]])}
     else if(key(left)===key(right))addLine([[left,right]]);
     else{
      edits++;
      const chars=alignPairs(Array.from(left),Array.from(right),c=>c);
      addLine(chars);
     }
    }
    old.length=fresh.length=0;
   }
   for(const [left,right] of pairs){
    if(left!==null&&right!==null){changed();addLine([[left,right]])}
    else if(left!==null)old.push(left);else fresh.push(right);
   }
   changed();
   const msg=`新增 ${plus} 段，删除 ${minus} 段，修改 ${edits} 段。`;
   $(root,'odResult').innerHTML=`<strong>${esc(msg)}</strong><div style="overflow:auto;max-height:410px">${html}</div>${paragraphs>280?'<p>仅预览前 280 段，导出包含全部对比结果。</p>':''}`;
   const intro=wp(wr('文档对比结果',{size:34,bold:true}),{lead:560,keep:true})+wp(wr(f.name+'  →  '+g.name,{size:20}))+wp(wr(msg),{after:180,keep:true});
   ready(()=>writeDoc(intro+body,'Word对比稿'));status(msg);
  });
 }
 function official(root){
  root.innerHTML=`<div class="panel"><div class="row">${picker('odSource','从 Word 导入','.docx')}<button id="odImport">读取正文</button></div><p class="hint">也可以直接粘贴。首个非空段落作为标题，回车分段。导入仅提取文字，图片、表格和原页眉不会保留。</p><textarea id="odDraft" rows="10" style="width:100%;box-sizing:border-box" placeholder="第一行输入标题&#10;第二行开始输入正文" aria-label="待排版正文"></textarea><div class="row"><label><input type="checkbox" id="odFirst" checked> 首段为标题</label><label><input type="checkbox" id="odPage" checked> 插入页码</label><label>末尾右对齐 <select id="odSign"><option value="0">无</option><option value="1">末 1 段</option><option value="2">末 2 段</option><option value="3">末 3 段</option></select></label><label>固定行距 <select id="odLead"><option>28</option><option>26</option><option>30</option><option>32</option></select> 磅</label></div><p class="hint">A4 纵向，标题二号小标宋，正文三号仿宋，自动区分一、二级标题。实际显示受电脑字体影响，请按单位要求核对。</p>${tools('odFormat','预览排版','导出排版 Word')}</div>`;
  const ready=resultManager(root);
  let source='公文';
  node(root,'odImport',async()=>{
   const f=single(root,'odSource');
   const input=$(root,'odDraft');
   if(trim(input.value)&&!window.confirm('读取新文档会替换编辑框中的文字，继续吗？'))return;
   const value=await docText(f);if(!trim(value))throw Error('没有读取到正文文字。');
   source=stem(f);
   input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));status('已读取正文，可在编辑框中修改。');
  });
  let generated=null;
  function compose(){
   const draft=$(root,'odDraft').value;
   if(!trim(draft))throw Error('请粘贴正文，或选择 DOCX 后点击“读取正文”。');
   const rows=linesOf(draft.trim()).map(x=>x.trim()),first=$(root,'odFirst').checked,foot=$(root,'odPage').checked,sign=+$(root,'odSign').value,lead=+$(root,'odLead').value;
   const notEmpty=rows.map((s,i)=>s?i:-1).filter(i=>i>=0),end=new Set(sign?notEmpty.slice(first?1:0).slice(-sign):[]);
   let html='',body='',headings=0;
   if(rows.length>16000||draft.length>1200000)throw Error('文稿过大，请分篇排版。');
   rows.forEach((t,i)=>{
    let title=first&&i===0,tail=end.has(i);
    let h1=!title&&!tail&&/^[一二三四五六七八九十百零〇]+、/.test(t);
    let h2=!title&&!tail&&/^[（(][一二三四五六七八九十百零〇]+[）)]/.test(t);
    let recipient=!tail&&!title&&i===notEmpty[first?1:0]&&t.length<65&&/[：:]$/.test(t);
    let special=recipient||/^附件[：:]/.test(t);
    const left=title||tail||special||!t?0:640;
    const align=title?'center':tail?'right':'left';
    const font=title?'方正小标宋简体':h1?'黑体':h2?'楷体_GB2312':'仿宋_GB2312';
    const size=title?44:32;
    const rich=t?wr(t,{size,font,bold:h2,color:'000000'}):'';
    body+=wp(rich,{keep:title||h1||h2,indent:left,right:tail?640:0,lead:title?Math.max(660,lead*20):lead*20,after:title?lead*20:0,align});
    if(h1||h2)headings++;
    if(i<150)html+=`<p style="margin:0 ${tail?'2em':0} ${title?'1em':0} 0;text-align:${align};text-indent:${left?'2em':0};font-family:'${font}','宋体',serif;font-size:${title?'23':'17'}px;font-weight:${h2?'bold':'normal'};line-height:${title?1.6:lead/16};white-space:pre-wrap;overflow-wrap:anywhere">${esc(t)||'<br>'}</p>`;
   });
   $(root,'odResult').innerHTML=`<strong>${notEmpty.length} 个非空段落，识别 ${headings} 处层级标题</strong><div style="max-height:410px;overflow:auto;background:white;color:#111;padding:26px 7%;border:1px solid #dde5e5;margin-top:9px">${html}</div>${rows.length>150?'<p>仅预览前 150 段。</p>':''}`;
   generated={body,foot};ready(()=>writeDoc(generated.body,source+'排版稿',true,generated.foot));status('排版完成，可以下载 Word。');
  }
  node(root,'odFormat',async()=>compose());
 }
 window.OfficeDocs={compareExcel,compareWord,organize,official};

})();