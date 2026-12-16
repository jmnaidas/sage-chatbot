'use client';
import {LibraryPanel,empty,scopeOf} from './LibraryPanel';
import {ResponseBody} from './Response';
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { readEvents } from '../lib/stream';
type Bridge = { postMessage: (data: unknown) => void; addEventListener: (name: string, fn: (e: MessageEvent) => void) => void; removeEventListener: (name: string, fn: (e: MessageEvent) => void) => void };
declare global { interface Window { chrome?: { webview?: Bridge }; sageLock?: () => Promise<void>; sageLocked?: boolean } }
type Evidence = { edition?:string;build?:string;historical?:boolean; source?:string; version?:string; chunkId: string; title: string; text: string };
type Chat = {id:string;title:string;mode:string;revision:number};
type Row = {simulated:boolean;model:string;origin:string;role:string;ordinal:number;requestId:string;state:string;body:string;createdAt:string;evidence:Evidence[]};
type Message = { source?:string; created?:string; id: string; prompt: string; answer: string; state: string; evidence?: Evidence[] };
export default function Home() {
  const [mode, setMode] = useState('full'); const [desktop, setDesktop] = useState(false);
  const [authenticated, setAuthenticated] = useState(false); const [password, setPassword] = useState('');
  const [draft, setDraft] = useState(''); const [messages, setMessages] = useState<Message[]>([]);
  const [stopping,setStopping]=useState(false);
  const [status, setStatus] = useState('idle'); const [error, setError] = useState(''); const [busy, setBusy] = useState(false);
  const [locking, setLocking] = useState(false);
  const [conversationMode, setConversationMode] = useState('general');
  const [providerInfo, setProviderInfo] = useState({ provider: 'unknown', model: '', availability:"", simulated: false });
  useEffect(() => { if (authenticated) fetch('/api/ai').then(r => r.ok ? r.json() : Promise.reject()).then(setProviderInfo).catch(() => setError('Provider configuration unavailable.')); }, [authenticated]);
  const active = useRef<{ id: string; abort: AbortController; admitted?:boolean; pendingStop?:boolean } | null>(null); const epoch = useRef(0);
  const [chats, setChats] = useState<Chat[]>([]);
  const [selected, select] = useState('');
  const [filter,setFilter]=useState('');
  const [offset, setOffset] = useState(0);
  const [space, setSpace] = useState('');
  const [catalog,setCatalog]=useState(empty);
  const [panel,setPanel]=useState('');
  const [topic,setTopic]=useState('');
  const [phase,setPhase]=useState('');
  const libraryRoot='/api/workspaces/'+space+'/library';
  const collection=catalog.libraries.find(l=>scopeOf(l.id)===conversationMode);
  const [dismissed,dismiss]=useState(false);
  const detected=catalog.suggestions?catalog.topics.find(t=>t.name.length>=3&&draft.toLowerCase().includes(t.name.toLowerCase())):undefined;
  const suggestions=[...catalog.topics].filter(t=>t.uses).sort((a,b)=>b.uses-a.uses||Date.parse(b.last_used)-Date.parse(a.last_used));
  useEffect(()=>{
    if(!space||!authenticated)return;
    const controller=new AbortController();
    fetch(libraryRoot,{cache:'no-store',signal:controller.signal}).then(r=>{if(!r.ok)throw Error();return r.json()}).then(c=>{if(!controller.signal.aborted)setCatalog(c)}).catch(()=>{if(!controller.signal.aborted)setError('Collections unavailable.')});
    return()=>controller.abort();
  },[space,authenticated,libraryRoot,status]);
  const [older, setOlder] = useState(0);
  const [drawer, setDrawer] = useState(false);
  const [dialog, setDialog] = useState('');
  const [name, setName] = useState('');
  const [theme, setTheme] = useState('system');
  const [motion, setMotion] = useState(false);
  const [jump, setJump] = useState(false);
  const [topmost,setTopmost] = useState(false);
  const scroll=useRef<HTMLDivElement>(null);
  const drafts=useRef(new Map<string,string>());
  const selectedRef=useRef('');
  const current=chats.find(c=>c.id===selected);
  const refresh=useRef(0);
  const lastRevision=useRef(0);
  function reset(value='general'){
    if(active.current)return;
    drafts.current.set(selected,draft);
    epoch.current++; selectedRef.current=''; select('');setMessages([]);setStatus('idle');
    dismiss(false);setTopic('');setDraft('');setConversationMode(value);setOlder(0);setDrawer(false);setError('');setJump(false);
    lastRevision.current=0;
  }
  function changeMode(value:string){if(!busy && !active.current){reset(value);setDraft(draft);}}
  function erase(){
    setPanel('');setFilter('');setCatalog(empty);setTopic('');drafts.current.clear();selectedRef.current='';select('');setChats([]);setSpace('');setOlder(0);
    setDialog('');setDrawer(false);setName('');setConversationMode('general');setBusy(false);setJump(false);
  }
  async function list(workspace:string,skip=0){
    const version=epoch.current;
    const nonce=++refresh.current;
    const r=await fetch('/api/workspaces/'+workspace+'/chats?offset='+skip,{cache:'no-store'});
    if(!r.ok)throw Error('History unavailable. Check local storage.');
    const batch:Chat[]=await r.json();
    if(version!==epoch.current||nonce!==refresh.current)return;
    setChats(previous=>skip?[...previous,...batch.filter(row=>!previous.some(c=>c.id===row.id))]:batch);
    setOffset(batch.length===50?skip+50:0);
  }
  async function openChat(id:string,before=0,passive=false){
    if(active.current || !id)return;
    const version=passive||before?epoch.current:++epoch.current;
    if(!passive){setBusy(true);setError('');}
    try{
      const r=await fetch('/api/chats/'+id+(before?'?before='+before:''),{cache:'no-store'});
      if(version!==epoch.current||active.current)return;
      if(r.status===401){await lock();return;}
      if(r.status===404){reset();setError('This conversation is no longer available.');await list(space);return;}
      if(!r.ok)throw Error('History unavailable. Try again after storage recovers.');
      const data:Chat & {scope:string;topic?:string;messages:Row[]}=await r.json();
      if(version!==epoch.current||active.current)return;
      if(passive && lastRevision.current===data.revision && status!=='running')return;
      const turns:Message[]=[];
      for(let i=0;i<data.messages.length;i+=2){
        const u=data.messages[i], a=data.messages[i+1];
        if(!a || u.role!=='user'||a.role!=='assistant'||a.requestId!==u.requestId)throw Error('History order could not be verified.');
        turns.push({source:a.simulated?'Simulation':a.origin==='scalar'?'Calculation':a.origin==='live_refusal'?'Live data unavailable':a.model,id:u.requestId,prompt:u.body,answer:a.body,state:a.state==='accepted'?'running':a.state,evidence:a.evidence,created:u.createdAt});
      }
      if(before){
        const height=scroll.current?.scrollHeight??0;
        setMessages(items=>[...turns,...items]);
        requestAnimationFrame(()=>{if(scroll.current)scroll.current.scrollTop+=scroll.current.scrollHeight-height;});
      }else{
        if(!passive){drafts.current.set(selected,draft);setDraft(drafts.current.get(id)??'');setDrawer(false);setJump(false);}
        setMessages(turns);select(id);selectedRef.current=id;setTopic(data.topic??'');setConversationMode(data.scope?.startsWith('kb:')?data.scope:data.mode);
        lastRevision.current=data.revision;
        setStatus(turns.at(-1)?.state??'idle');
        setChats(items=>[data,...items.filter(x=>x.id!==id)].map(({id,title,mode,revision})=>({id,title,mode,revision})));
      }
      setOlder(data.messages[0]?.ordinal>1?data.messages[0].ordinal:0);
    }catch(e){if(version===epoch.current)setError((e as Error).message);}
    finally{if(!passive&&version===epoch.current)setBusy(false);}
  }
  useEffect(()=>{
    if(!authenticated)return;
    let alive=true;
    fetch('/api/workspaces',{cache:'no-store'}).then(r=>r.json()).then(rows=>{
      const id=rows.find((w:{kind:string})=>w.kind==='personal')?.id;
      if(alive&&id){setSpace(id);return list(id);}
    }).catch(()=>{if(alive)setError('History unavailable. Check local storage.');});
    return ()=>{alive=false;};
  },[authenticated]);
  useEffect(()=>{
    if(!authenticated)return;
    let alive=true;
    const timer=setInterval(async()=>{
      try{
        const r=await fetch('/api/auth/session',{cache:'no-store'});
        if(!alive)return;
        if(r.status===401){await lock();setError('Session expired. Sign in again.');return;}
        if(!r.ok)throw Error();
        if(!busy && !active.current && !dialog && !panel){
          if(selected)await openChat(selected,0,true);
          else if(space && !offset)await list(space);
        }
      }catch{if(alive)setError('Local storage is unavailable. Your saved messages will remain on this device.');}
    },status==='running'&&!active.current?1800:12000);
    return ()=>{alive=false;clearInterval(timer);};
  },[authenticated,selected,busy,status,dialog,panel,space,offset]);
  useEffect(()=>{
    if(!jump&&scroll.current)scroll.current.scrollTop=scroll.current.scrollHeight;
  },[messages,jump]);
  useEffect(()=>{
    setTheme(localStorage.getItem('sage-theme')??'dark');
    setMotion(localStorage.getItem('sage-motion')==='reduce');
  },[]);
  async function edit(e:React.FormEvent<HTMLFormElement>){
    e.preventDefault();const version=epoch.current;
    const fields=new FormData(e.currentTarget);setBusy(true);setError('');
    try{
      if(dialog==='settings'){
        const response=await post('/api/auth/password',{current:fields.get('current'),next:fields.get('next')});
        if(!response.ok)throw Error('Password change failed. Check your current password and the new password requirements.');
        await lock();return;
      }
      const deleting=dialog==='delete';
      const r=await fetch('/api/chats/'+selected,{method:deleting?'DELETE':'PUT',headers:{'Content-Type':'application/json','X-CSRF-TOKEN':await csrf(),'X-Sage-Confirm':deleting?selected:''},body:JSON.stringify({title:name,revision:current?.revision})});
      if(!r.ok)throw Error(r.status===409?'This conversation changed. Reopen it before editing.':'Change could not be confirmed.');
      if(version!==epoch.current)return;
      if(deleting){reset();drafts.current.delete(selected);}
      setDialog('');await list(space);
    }catch(e){if(version===epoch.current)setError((e as Error).message);}
    finally{setBusy(false);}
  }
  const csrf = async (signal?: AbortSignal) => { const r = await fetch('/api/auth/csrf', { cache: 'no-store', signal }); if (!r.ok) throw Error('Cannot establish a secure session.'); return (await r.json()).token as string; };
  const post = async (path: string, data?: unknown, signal?: AbortSignal) => fetch(path, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrf(signal) }, body: JSON.stringify(data ?? {}), signal });
  const lock = useCallback(async () => {
    window.sageLocked = false; setLocking(true); epoch.current++; active.current?.abort.abort(); active.current = null; setStopping(false);
    erase(); setAuthenticated(false); setMessages([]); setDraft(''); setPassword(''); setStatus('idle'); setError('');
    try { const r = await post('/api/auth/logout'); if (!r.ok) throw Error(); window.sageLocked = true; }
    catch { setError('Content cleared. Session revocation could not be confirmed. Restore the API and lock again.'); }
    finally { setLocking(false); }
  }, []);
  useEffect(() => {
    const bridge = window.chrome?.webview; setDesktop(!!bridge); window.sageLock = lock;
    const receive = (e: MessageEvent) => { const d = e.data; if (d?.version === 1 && d.type === 'presentation') { if (d.mode === 'mini' || d.mode === 'full') setMode(d.mode); setTopmost(!!d.topmost); } };
    if (bridge) { bridge.addEventListener('message', receive); bridge.postMessage({ version: 1, command: 'ready' }); }
    else { fetch('/api/auth/session').then(r => setAuthenticated(r.ok)).catch(() => setError('Start the local API to continue.')); }
    return () => { bridge?.removeEventListener('message', receive); delete window.sageLock; };
  }, [lock]);
  async function login(e: React.FormEvent) {
    e.preventDefault(); if (busy || locking) return; setBusy(true); setError(''); const revision = epoch.current;
    try { const r = await post('/api/auth/login', { userName: 'owner', password }); if (!r.ok) throw Error(r.status === 503 ? 'Sage is temporarily unavailable. Check the local database and try again.' : r.status === 429 ? 'Too many attempts. Wait one minute.' : 'Sign-in failed. Check the owner password.'); if (revision === epoch.current) { setAuthenticated(true); window.sageLocked = false; } else await post('/api/auth/logout'); }
    catch (e) { setError((e as Error).message); } finally { setPassword(''); setBusy(false); }
  }
  async function send(e: React.FormEvent) {
    e.preventDefault(); if (!draft.trim() || active.current || !authenticated || busy) return;
    const id = crypto.randomUUID(); const abort = new AbortController(); active.current = { id, abort }; const revision = epoch.current;
    const prompt = draft.trim(); setDraft(''); setMessages(m => [...m, { id, prompt, answer: '', state: 'running' }]); setStatus('running'); setError(''); let terminal = false;
    setJump(false);
    let answer = '';
    const deadline = window.setTimeout(() => abort.abort('timeout'), 150000);
    function finish(state: string, evidence?: Evidence[]) {
      if (terminal || revision !== epoch.current) return;
      terminal = true;
      if (state === 'completed' && !answer.trim()) state = 'failed';
      setMessages(items => items.map(item => item.id === id
        ? { ...item, state, evidence: state === 'completed' ? evidence : undefined } : item));
      setStatus(state);
    }
    try {
      const response = await post('/api/stream', { requestId: id, conversationId:selected||undefined, prompt, topic:topic||undefined, mode: conversationMode==='general'?'general':'knowledge', scope: conversationMode === 'knowledge' ? 'synthetic-m1b-v1' : conversationMode==='general'?'':conversationMode }, abort.signal);
      if(response.status===401){await lock();setError('Session expired. Sign in again.');return;}
      if (!response.ok || !response.body) throw Error(response.status === 503 ? 'Sage is temporarily unavailable. Check the local database before sending again.' : response.status === 409 ? 'Another response is active. Reopen its conversation to check progress.' : response.status === 401 ? 'Session expired. Lock and sign in again.' : `Stream unavailable (${response.status}).`);
      await readEvents(response.body, ({ event, data }) => {
        if (terminal || revision !== epoch.current) return;
        if (data.requestId && data.requestId !== id) throw Error('Unexpected response identifier.');
        if(event==='accepted' && active.current?.id===id){
          active.current.admitted=true;
          if(active.current.pendingStop)void requestStop(active.current);
        }
        if(event==='accepted' && data.conversationId){setMessages(items=>items.map(m=>m.id===id?{...m,source:data.simulated?'Simulation':data.model,created:new Date().toISOString()}:m));select(data.conversationId);selectedRef.current=data.conversationId;lastRevision.current=0;}
        if(event==='phase')setPhase(data.phase??""); if (event === 'delta') {
          answer += data.text ?? '';
          const snapshot = answer;
          setMessages(items => items.map(item => item.id === id ? { ...item, answer: snapshot } : item));
        }
        if (event === 'failed') setError(data.code?.includes("provider")?'Local provider unavailable. Check Ollama and the installed model.':data.code ?? 'Generation failed.');
        if (['completed', 'cancelled', 'failed', 'interrupted'].includes(event)) finish(event, data.evidence);
      });
      finish('interrupted');
    } catch (e) {
      if (!terminal && revision === epoch.current) {
        const timedOut = abort.signal.reason === 'timeout';
        finish(abort.signal.aborted && !timedOut ? 'cancelled' : 'failed');
        if (timedOut || !abort.signal.aborted) setError(timedOut ? 'Response timed out.' : (e as Error).message);
      }
    } finally {
      window.clearTimeout(deadline);
      if (active.current?.id === id) {active.current = null;setPhase('');setStopping(false);if(space)void list(space).catch(()=>setError("History refresh failed."));}
    }
  }
  function stop(){
    const run=active.current;
    if(!run||run.pendingStop)return;
    run.pendingStop=true;
    setStopping(true);
    if(run.admitted)void requestStop(run);
  }
  async function requestStop(run:NonNullable<typeof active.current>){
    try { const r = await post(`/api/stream/${run.id}/cancel`, {}, AbortSignal.timeout(5000)); if (!r.ok) throw Error('Cancellation could not be confirmed.'); } catch (e) { if(active.current===run){run.pendingStop=false;setError((e as Error).message);setStopping(false);} } }
  const bridge=(command:string)=>window.chrome?.webview?.postMessage({version:1,command});
  function manage(view:string){if(desktop&&mode==='mini')bridge('full');setPanel(view)}
  const buddy=!authenticated?'locked':stopping?'cancelling':status==='running'?(messages.at(-1)?.answer?'generating':'thinking'):error?'error':'idle';
  useEffect(()=>{if(desktop){bridge('buddy-'+buddy);bridge(motion?'motion-off':'motion-auto');}},[desktop,buddy,motion]);
  const blocked=busy || status==='running';
  return <main className={'shell '+mode+(drawer?' show-drawer':'')+(motion?' reduce':'')} data-theme={theme} data-buddy={buddy}>
    {authenticated && <aside>
      <div className="brand"><img alt="" src="/brand/chat-emblem.svg" width="32" height="32"/><strong className="wordmark">sage.</strong><button className="close" onClick={()=>setDrawer(false)} aria-label="Close history">×</button></div>
      <button className="primary new" disabled={blocked} onClick={()=>reset()}>＋　New conversation</button>
      <div className="section-label">Sage Personal</div>
      <input type="search" aria-label="Filter loaded conversations" placeholder="Filter loaded chats" value={filter} onChange={e=>setFilter(e.target.value)}/>
        <nav aria-label="Saved conversations" className="history">
        {!chats.length && <small>Saved conversations will appear here.</small>}
        {chats.filter(c=>c.title.toLowerCase().includes(filter.trim().toLowerCase())).map(c=><button disabled={blocked} aria-current={selected===c.id?'page':undefined} key={c.id} title={c.title} onClick={()=>void openChat(c.id)}>{c.title}</button>)}
        {!!offset&&<button onClick={()=>void list(space,offset).catch(()=>setError('History unavailable.'))}>Load more</button>}
      </nav>
      <button onClick={()=>{setDialog('settings');setDrawer(false);}}>⚙　Settings</button>
      <small>Internal technical preview</small>
    </aside>}
    <section className="workspace">
      {authenticated&&space&&panel&&<LibraryPanel catalog={catalog} root={libraryRoot} initial={panel} close={()=>setPanel('')} csrf={csrf} update={c=>{setCatalog(c);if(selected)void openChat(selected)}} start={(scope,t)=>{reset(scope);setTopic(t);setPanel('')}}/>}
      {(!desktop||authenticated)&&<header>
        {!authenticated?<div className="brand"><img alt="" src="/brand/chat-emblem.svg" width="28" height="28"/><strong className="wordmark">sage.</strong></div>:<>
          <button className="history-toggle" aria-label="Conversation history" onClick={()=>setDrawer(!drawer)}>☰</button>
          <strong className="thread-title">{current?.title??messages[0]?.prompt.slice(0,60)??'New conversation'}</strong>
          <button disabled={blocked||!space} onClick={()=>manage('Knowledge')}>Library</button>
          <button className="quick-new" aria-label="New conversation" disabled={blocked} onClick={()=>reset()}>＋</button>
          {current&&<><button disabled={blocked} aria-label="Rename conversation" onClick={()=>{setName(current.title);setDialog('rename');}}><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 16 17 3 21 7 8 20 3 21Z M14 6 18 10"/></svg></button><button disabled={blocked} aria-label="Delete conversation" onClick={()=>setDialog('delete')}><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 6H21 M9 6V3H15V6 M6 6 7 21H17L18 6 M10 10V17 M14 10V17"/></svg></button></>}
          <button className="quiet" aria-label="Settings" onClick={()=>setDialog('settings')}><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 7H7 M11 7H21 M3 17H13 M17 17H21"/><circle cx="9" cy="7" r="2.5"/><circle cx="15" cy="17" r="2.5"/></svg></button>
          {!desktop&&<button aria-label="Lock" onClick={()=>void lock()}>Lock</button>}
        </>}
      </header>}
      {error && !dialog && <div className="error" role="alert">{error}</div>}
      {!authenticated?<form className="login" onSubmit={login}>
        <img className="buddy-portrait" src="/brand/sage-buddy.svg" width="88" height="88" alt="Sage Buddy"/>
        <h1>Your go-to for knowledge</h1>
        <p>Your conversations stay on this device. Unlock Sage to continue.</p>
        <label htmlFor="password">Local owner password</label>
        <input id="password" type="password" autoComplete="current-password" value={password} onChange={e=>setPassword(e.target.value)} required maxLength={256}/>
        <button className="primary" disabled={busy||locking}>{locking?'Revoking session…':busy?'Signing in…':'Unlock Sage'}</button>
        <small>First time here? Use the local Sage launcher to create your owner password.</small>
      </form>:<>
        <div className="session"><span>{providerInfo.simulated?'Simulation':providerInfo.provider==='ollama'?(providerInfo.availability==='available'?'Local ready · '+providerInfo.model:'Provider unavailable'):'Checking provider'}</span><span role="status">{status==='running'?stopping?'Cancelling…':messages.at(-1)?.answer?'Generating…':providerInfo.simulated?'Responding…':phase?phase+'…':'Waiting for local model…':conversationMode==='general'?'General' :collection?.name??(conversationMode==='knowledge'?'Knowledge · synthetic':'Unavailable collection')}</span></div>
        <div className="conversation" ref={scroll} role="log" aria-label="Conversation" aria-live="polite" onScroll={e=>{const x=e.currentTarget;setJump(x.scrollHeight-x.scrollTop-x.clientHeight>90);}}>
          {!!older&&<button disabled={blocked} onClick={()=>void openChat(selected,older)}>Earlier messages</button>}
          {!messages.length&&<div className="empty">
            <img src="/brand/sage-buddy.svg" width="92" height="92" alt="Sage Buddy"/>
            <h1>What’s on your mind?</h1>
            <p>{conversationMode==='general'?'Just ask Sage.':collection?'Answers use published sources in '+collection.name+'.':'Answers here use only the synthetic preview collection.'}</p>
            <div className="ideas">{(conversationMode==='general'?['Plan a focused workday','Explain a concept simply','Help me outline a project']:collection?[]:['How many seats are in the Birch workshop?','How many seats are in the Cedar workshop?']).map(text=><button key={text} onClick={()=>{setDraft(text);document.getElementById('draft')?.focus();}}>{text}</button>)}</div>
          </div>}
          {messages.map(m=><article key={m.id} data-state={m.state}>
            <p className="prompt">{m.prompt}</p>
            <div className="assistant-label"><img alt="" src="/brand/sage-buddy.svg" width="28" height="28"/> Sage {m.source&&<small>{m.source}</small>} {m.created&&<time>{new Date(m.created).toLocaleTimeString([],{hour:'2-digit',minute:'2-digit'})}</time>}</div>
            <div className="answer">{m.state==='running'?(m.answer||'Preparing response…'):m.answer?m.evidence?.some(e=>e.edition)?<span style={{whiteSpace:'pre-wrap'}}>{m.answer}</span>:<ResponseBody text={m.answer}/>:null}{!['running','completed'].includes(m.state)&&<span> Response {m.state}.</span>}</div>
            {m.evidence?.map((item,index)=><details key={item.chunkId}><summary>{item.edition?'['+(index+1)+'] ':item.chunkId+' · '}{item.title} · {item.historical?'Historical · '+item.version:item.version}</summary><small>{item.source} · {item.version}</small><p>{item.text}</p>{item.edition&&item.text&&<button disabled={blocked} onClick={()=>manage(item.edition!+(item.build?'?build='+item.build:''))}>View source</button>}</details>)}
            {m.answer&&m.state!=='running'&&<button className="copy" onClick={()=>navigator.clipboard.writeText(m.answer).catch(()=>setError('Copy unavailable. Select the response to copy it.'))}>Copy</button>}
          </article>)}
        </div>
        {jump&&<button className="jump" onClick={()=>setJump(false)}>↓ Latest</button>}
        <form className="composer" onSubmit={send}>
          <label htmlFor="draft">Message Sage</label>
          <textarea id="draft" value={draft} onChange={e=>setDraft(e.target.value)} maxLength={2000} placeholder="Ask Sage anything…" rows={2} onKeyDown={e=>{if(e.key==='Enter'&&!e.shiftKey&&!e.nativeEvent.isComposing){e.preventDefault();e.currentTarget.form?.requestSubmit();}}}/>
          <div className="composer-actions">
            <select aria-label="Conversation mode" disabled={blocked} value={conversationMode} onChange={e=>changeMode(e.target.value)}>
              <option value="general">General</option><option value="knowledge">Knowledge · synthetic</option>
              {catalog.libraries.map(l=><option key={l.id} value={scopeOf(l.id)}>{l.name}</option>)}
              {conversationMode.startsWith('kb:')&&!collection&&<option value={conversationMode}>Removed</option>}
            </select>
            <select aria-label="Topic" disabled={blocked} value={topic} onChange={e=>{changeMode(conversationMode);setTopic(e.target.value)}}>
              <option value="">No topic</option>{catalog.topics.map(t=><option key={t.id} value={t.id}>{t.pinned?'★ ':''}{t.name}</option>)}
            </select>
            <button type="button" disabled={blocked||!space} onClick={()=>manage('Topics')}>Topics</button>
            {active.current&&status==='running'?<button type="button" disabled={stopping} onClick={stop}>{stopping?"Cancelling…":"Stop"}</button>:<button className="primary" disabled={!draft.trim()||blocked||(conversationMode.startsWith('kb:')&&(!collection||providerInfo.simulated))}>Send</button>}
          </div>
        </form>
        <small className="note">Saved locally · {collection&&providerInfo.simulated?'Library chat needs Ollama':'Changing scope or topic starts a new chat'}</small>
        {!selected&&!topic&&!dismissed&&catalog.suggestions&&(detected||suggestions.length>0)&&<div className="ideas">{detected?'Mentioned in draft':'Frequent'} · {(detected?[detected]:suggestions.slice(0,2)).map(t=><button key={t.id} onClick={()=>setTopic(t.id)}>{t.name}</button>)}<button onClick={()=>dismiss(true)}>Dismiss</button></div>}
        {dialog&&<dialog ref={d=>{if(d&&!d.open)d.showModal();}} onCancel={()=>setDialog('')} aria-label={dialog}>
          <form onSubmit={edit}>
            {dialog==='settings'?<>
              <h2>Settings</h2>
              <small>Sage · Your Personal AI Desktop Companion · Technical preview</small>
              <details><summary>Storage and privacy</summary>
                <p>Private sources · {catalog.libraries.flatMap(l=>l.documents).reduce((total,d)=>total+d.bytes,0).toLocaleString()} bytes</p>
                <p>Latest backup manifest · {catalog.manifest?new Date(catalog.manifest).toLocaleString():'Unavailable'}</p>
                <small>Timestamp only. The launcher verifies backups. Lock to clear your draft and hide history.</small>
              </details>
              <button type="button" disabled={blocked} onClick={()=>{setDialog('');manage('Topics')}}>Topics and personalization</button>
              {!!catalog.exhausted&&<p role="alert">Cleanup needs attention. {catalog.exhausted} deletion jobs exhausted their retries. Preserve your backups and journal.</p>}
              <label>Theme <select value={theme} onChange={e=>{setTheme(e.target.value);localStorage.setItem('sage-theme',e.target.value);}}><option value="system">System</option><option value="light">Light</option><option value="dark">Dark</option></select></label>
              <label><input type="checkbox" checked={motion} onChange={e=>{setMotion(e.target.checked);localStorage.setItem('sage-motion',e.target.checked?'reduce':'auto');}}/> Reduce motion</label>
              <small>{providerInfo.simulated?'Deterministic simulation':providerInfo.model+' · provisional · '+providerInfo.availability}</small>
              {desktop&&<div><button type="button" onClick={()=>bridge('topmost')}>{topmost?'Unpin':'Always on top'}</button> <button type="button" onClick={()=>bridge('reset')}>Reset position</button></div>}
              <button type="button" onClick={()=>void lock()}>Lock and sign out</button>
              <details><summary>Change password</summary>
                <label>Current password<input type="password" autoComplete="current-password" name="current" required/></label>
                <label>New password<input type="password" autoComplete="new-password" name="next" required minLength={12} maxLength={256}/></label>
                <small>Use uppercase, lowercase, a number and a symbol. All sessions will end.</small>
                <button>Update password</button>
              </details>
            </>:dialog==='rename'?<><h2>Rename conversation</h2><input aria-label="Conversation title" value={name} onChange={e=>setName(e.target.value)} required maxLength={120}/><button className="primary" disabled={busy||!name.trim()}>Save</button></>:<>
              <h2>Delete conversation?</h2><p>“{current?.title}” will be removed from your history. This cannot be undone.</p><button className="danger" disabled={busy}>Delete permanently</button></>}
            {error&&<div role="alert" className="error">{error}</div>}
            <button type="button" onClick={e=>{e.currentTarget.closest("dialog")?.close();setDialog('');setError('');}}>Close</button>
          </form>
        </dialog>}
      </>}
    </section>
  </main>;
}
