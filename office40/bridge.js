window.OBridge={
 resumeTask:()=>page?task:null,
 busy:()=>busy,
 last:()=>latestGrab?.pic,
 load:f=>guard(loadFile)(f),
 go:id=>{
   if(mode)beginMode('');
   if(id==='snap')$(page?'snapNew':'snap').click();
   else switchTask(id);
   if(page)requestAnimationFrame(fit);
 },
 read:async(c,kind,notify)=>{
   if(busy)throw Error('请等待当前识别完成。');
   const job=()=>({w:c.width,h:c.height,rgba:pixels(c),kind,careful:false});
   try {return (await bridge.request(job(),notify)).book}
   catch(e){
    if(bridge.fastAvailable()&&/wasm|memory|WebAssembly|session|simd|backend|runtime|buffer/i.test(e.message||'')){
     bridge.useCompatibility();return (await bridge.request(job(),notify)).book
    }
    throw e
   }
 }
};