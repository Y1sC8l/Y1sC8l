function WorkerMain(){
 const host=ImageHost();
 self.onmessage=async event=>{
  let {id,job,files}=event.data;
  try{
   const data=await host.run(job,files,(s,p)=>self.postMessage({id,step:s,p}),()=>false);
   self.postMessage({id,data},data.warped?[data.warped.buffer]:[]);
  }catch(err){self.postMessage({id,fail:String(err&&err.message||err||'识别失败')})}
 };
 self.postMessage({available:true});
}
WorkerMain();