// A Windows tool card can link straight into an embedded browser module.
(()=>{
 const id=new URLSearchParams(location.hash.slice(1)).get('tool');
 if(!id)return;
 try{history.replaceState(null,'',location.href.split('#')[0])}catch{}
 if(id==='about'||[window.OfficeFiles,window.OfficeImages,window.OfficeDocs].some(set=>Object.prototype.hasOwnProperty.call(set,id)))window.Desk.open(id);
})();
