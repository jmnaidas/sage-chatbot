import React,{useEffect,useRef,useState} from 'react';

type Topic={id:string;name:string;preference:string;language:string;pinned:boolean;rank:number;uses:number;last_used:string;preset:boolean;library_id?:string};
type DocumentRow={id:string;filename:string;state:string;stage:string;bytes:number;active:string;reason:string;tries:number;versions:{id:string;number:number;filename:string}[]};
type Library={id:string;name:string;description:string;documents:DocumentRow[]};
export type Catalog={manifest?:string;exhausted?:number;topics:Topic[];libraries:Library[];suggestions:boolean};
export const empty:Catalog={topics:[],libraries:[],suggestions:false};
export const scopeOf=(id:string)=>'kb:'+id.replaceAll('-','');
type Preview={name:string;version:number;current:boolean;passages:{locator:string;body:string}[]};
export function LibraryPanel({root,catalog,initial,close,update,csrf,start}:{
 root:string;catalog:Catalog;initial:string;close:()=>void;update:(c:Catalog)=>void;csrf:()=>Promise<string>;start:(scope:string,topic:string)=>void
}){
 const dialog=useRef<HTMLDialogElement>(null);
 const [tab,setTab]=useState(initial);
 const [view,setView]=useState<Preview>();
 const [notice,setNotice]=useState('');
 const [working,setWorking]=useState(false);
 const [query,setQuery]=useState('');
 const mounted=useRef(true);
 const transfer=useRef<AbortController|null>(null);
 useEffect(()=>{mounted.current=true;dialog.current?.showModal();const node=dialog.current;return()=>{node?.close();mounted.current=false;transfer.current?.abort()}},[]);
 async function run(task:()=>Promise<void>){
   if(working)return;
   setWorking(true);setNotice('');
   try{await task()}catch(e){setNotice(e instanceof Error&&e.name==='AbortError'?'Transfer stopped. Refresh to check if the server saved it.':e instanceof Error?e.message:'Storage unavailable.')}
   finally{transfer.current=null;setWorking(false)}
 }
 async function read(path:string){
   const r=await fetch(root+path,{cache:'no-store'});
   if(!r.ok)throw Error('Unavailable. Check access and processing status.');
   return r.json();
 }
 async function reload(){const data=await read('');if(mounted.current)update(data)}
 useEffect(()=>{
   if(!['Knowledge','Topics'].includes(initial))void run(async()=>setView(await read('/preview/'+initial)));
 },[initial]);
 useEffect(()=>{
   if(working||!catalog.libraries.some(l=>l.documents.some(d=>['processing','queued'].includes(d.state))))return;
   const timer=setInterval(()=>void reload().catch(()=>setNotice('Refresh unavailable.')),3500);
   return()=>clearInterval(timer);
 },[working,catalog]);
 function save(body:Record<string,unknown>,path='',file?:File,confirmId=''){
   if(confirmId&&!window.confirm('Remove this item and make its sources unavailable? This cannot be undone.'))return;
   void run(async()=>{
     const controller=new AbortController();
     transfer.current=controller;
     const r=await fetch(root+path,{signal:controller.signal,method:confirmId?'DELETE':'POST',headers:{'Content-Type':file?'application/octet-stream':'application/json','X-CSRF-TOKEN':await csrf(),'X-Sage-Confirm':confirmId},body:file??JSON.stringify(body)});
     if(!r.ok)throw Error((await r.json().catch(()=>null))?.code??'Could not save. Check the name, size and access.');
     await reload();setNotice(file?'Queued for local processing.':confirmId?'Removed.':'Saved.');
   });
 }
 function edit(t?:Topic,l?:Library){
   const topic=tab==='Topics',item=t??l;
   return <details><summary>{item?'Edit':'＋ Create '+(topic?'topic':'knowledge base')}</summary>
    <form key={JSON.stringify(item)} onSubmit={e=>{
      e.preventDefault();const data=Object.fromEntries(new FormData(e.currentTarget));
      save({...data,id:item?.id,action:topic?'topic':'library',association:data.association||null,enabled:!!data.enabled,rank:Number(data.rank||0)});
    }}>
      <label>Name<input required maxLength={100} name="name" defaultValue={item?.name}/></label>
      {topic?<><label>General chat style, detail and terminology<input name="preference" maxLength={300} defaultValue={t?.preference}/></label>
      <label>Preferred language<input name="language" maxLength={32} defaultValue={t?.language}/></label>
      <label>Optional knowledge shortcut<select name="association" defaultValue={t?.library_id??''}><option value="">None</option>{catalog.libraries.map(b=><option key={b.id} value={b.id}>{b.name}</option>)}</select></label>
      <label><input type="checkbox" name="enabled" defaultChecked={t?.pinned}/> Pin topic</label>
      <label>Order<input name="rank" type="number" min={0} max={9999} defaultValue={t?.rank??0}/></label></>:<label>Description<input name="description" maxLength={500} defaultValue={l?.description}/></label>}
      <button className="primary">Save</button>
    </form></details>
 }
 function upload(l:Library,d?:DocumentRow){
   const send=(f:File)=>save({},'/'+l.id+'/upload?name='+encodeURIComponent(f.name)+(d?'&replace='+d.id:''),f);
   return <details><summary>{d?'Replace with new version':'Add file or note'}</summary>
    <label>PDF, DOCX, MD, TXT or NOTE · up to 20 MiB<input type="file" accept=".pdf,.docx,.md,.txt,.note" onChange={e=>{const f=e.target.files?.[0];if(f)send(f);e.target.value=''}}/></label>
    <form onSubmit={e=>{e.preventDefault();const f=new FormData(e.currentTarget);send(new File([String(f.get('body'))],String(f.get('name'))+'.note'))}}>
     <label>Note name<input name="name" required maxLength={90}/></label><label>Note text<textarea name="body" required rows={4}/></label><button>Save note</button>
    </form></details>
 }
 const matches=(s:string)=>s.toLowerCase().includes(query.toLowerCase());
 return <dialog className="library" ref={dialog} aria-label="Workspace collections" onCancel={close}>
  <div className="tools">{['Knowledge','Topics'].map(x=><button key={x} aria-pressed={tab===x&&!view} onClick={()=>{setTab(x);setView(undefined);setQuery('');setNotice('')}}>{x}</button>)}
   <button onClick={()=>void run(reload)}>Refresh</button><button onClick={close}>Close</button></div>
  <p role="status">{working?'Working…':notice}</p>
  {working&&transfer.current&&<button onClick={()=>transfer.current?.abort()}>Stop transfer</button>}
  <fieldset disabled={working}>
  {view?<><h2>{view.name} · v{view.version}</h2><p>{view.current?'Active':'Historical'} · untrusted source text · first 100 passages</p>{view.passages?.map((p,i)=><section key={i}><small>{p.locator}</small><pre>{p.body}</pre></section>)}</>:<>
  <input aria-label="Filter collections" placeholder="Find by name" value={query} onChange={e=>setQuery(e.target.value)}/>
  {tab==='Topics'?<>
   <h2>Topics</h2><p>Choosing a topic opens a new conversation. Only an explicit knowledge choice searches a collection.</p>
   <label><input type="checkbox" checked={catalog.suggestions} onChange={e=>save({action:'suggestions',enabled:e.target.checked})}/> Suggest topics locally</label>
   <p>Recent · {[...catalog.topics].filter(t=>t.last_used).sort((a,b)=>Date.parse(b.last_used)-Date.parse(a.last_used)).slice(0,3).map(t=><button key={t.id} onClick={()=>start('general',t.id)}>{t.name}</button>)}</p>
   <button onClick={()=>{if(confirm('Clear recent and frequent topic history?'))save({action:'clear'})}}>Clear usage</button>
   {edit()}
   {catalog.topics.filter(t=>matches(t.name)).map(t=><section key={t.id}><strong>{t.pinned?'★ ':''}{t.name}</strong> · {t.uses} uses {t.last_used&&new Date(t.last_used).toLocaleDateString()}
    <div><button onClick={()=>start('general',t.id)}>New General chat</button>
    {t.library_id&&<button onClick={()=>start(scopeOf(t.library_id!),t.id)}>Ask {catalog.libraries.find(l=>l.id===t.library_id)?.name}</button>}
    <button onClick={()=>save({action:'reset',id:t.id})}>Reset preferences</button>
    {!t.preset&&<button onClick={()=>{if(confirm('Remove topic?'))save({action:'remove',id:t.id})}}>Remove</button>}</div>{edit(t)}</section>)}
  </>:<>
   <h2>Knowledge</h2><p>Private to this workspace · 100 MiB total. Keep the local worker running during processing.</p>
   {edit()}
   {!catalog.libraries.length&&<p>Create a collection to ask questions about your files.</p>}
   {catalog.libraries.filter(l=>matches(l.name)||l.documents.some(d=>matches(d.filename))).map(l=><section key={l.id}>
    <h3>{l.name}</h3><small>{l.documents.length} documents · {l.documents.reduce((n,d)=>n+d.bytes,0).toLocaleString()} bytes across versions</small><p>{l.description}</p><button className="primary" onClick={()=>start(scopeOf(l.id),'')}>New Knowledge chat</button>
    <button onClick={()=>save({},'/library/'+l.id,undefined,l.id)}>Delete collection</button>
    {edit(undefined,l)}{upload(l)}
    {l.documents.map(d=><details key={d.id}><summary>{d.filename} · {d.state} {d.active&&d.state!=='ready'?'· prior build active':''}</summary>
     <p>{d.bytes.toLocaleString()} bytes · {d.stage} · {d.tries} attempts {d.reason}</p>
     {d.versions.map(v=><button key={v.id} onClick={()=>void run(async()=>setView(await read('/preview/'+v.id)))}>View v{v.number} · {v.filename}</button>)}
     {upload(l,d)}
     {(['queued','processing'].includes(d.state)?['cancel']:d.state==='ready'?['rebuild']:['retry']).map(action=><button key={action} onClick={()=>save({action,id:d.id})}>{action}</button>)}
     <button onClick={()=>save({},'/document/'+d.id,undefined,d.id)}>Delete document</button>
    </details>)}
   </section>)}
  </>}
  </>}
  </fieldset>
 </dialog>
}
