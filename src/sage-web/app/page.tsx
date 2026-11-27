'use client';
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { readEvents } from '../lib/stream';
type Bridge = { postMessage: (data: unknown) => void; addEventListener: (name: string, fn: (e: MessageEvent) => void) => void; removeEventListener: (name: string, fn: (e: MessageEvent) => void) => void };
declare global { interface Window { chrome?: { webview?: Bridge }; sageLock?: () => Promise<void>; sageLocked?: boolean } }
type Message = { id: string; prompt: string; answer: string };
export default function Home() {
  const [mode, setMode] = useState('full'); const [desktop, setDesktop] = useState(false);
  const [authenticated, setAuthenticated] = useState(false); const [password, setPassword] = useState('');
  const [draft, setDraft] = useState(''); const [messages, setMessages] = useState<Message[]>([]);
  const [status, setStatus] = useState('idle'); const [error, setError] = useState(''); const [busy, setBusy] = useState(false);
  const [locking, setLocking] = useState(false);
  const active = useRef<{ id: string; abort: AbortController } | null>(null); const epoch = useRef(0);
  const csrf = async () => { const r = await fetch('/api/auth/csrf', { cache: 'no-store' }); if (!r.ok) throw Error('Cannot establish a secure session.'); return (await r.json()).token as string; };
  const post = async (path: string, data?: unknown, signal?: AbortSignal) => fetch(path, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrf() }, body: JSON.stringify(data ?? {}), signal });
  const lock = useCallback(async () => {
    window.sageLocked = false; setLocking(true); epoch.current++; active.current?.abort.abort(); active.current = null;
    setAuthenticated(false); setMessages([]); setDraft(''); setPassword(''); setStatus('idle'); setError('');
    try { const r = await post('/api/auth/logout'); if (!r.ok) throw Error(); window.sageLocked = true; }
    catch { setError('Content cleared. Session revocation could not be confirmed. Restore the API and lock again.'); }
    finally { setLocking(false); }
  }, []);
  useEffect(() => {
    const bridge = window.chrome?.webview; setDesktop(!!bridge); window.sageLock = lock;
    const receive = (e: MessageEvent) => { const d = e.data; if (d?.version === 1 && d.type === 'presentation') { if (d.mode === 'mini' || d.mode === 'full') setMode(d.mode); } };
    if (bridge) { bridge.addEventListener('message', receive); bridge.postMessage({ version: 1, command: 'ready' }); }
    else { fetch('/api/auth/session').then(r => setAuthenticated(r.ok)).catch(() => setError('Start the local API to continue.')); }
    return () => { bridge?.removeEventListener('message', receive); delete window.sageLock; };
  }, [lock]);
  async function login(e: React.FormEvent) {
    e.preventDefault(); if (busy || locking) return; setBusy(true); setError(''); const revision = epoch.current;
    try { const r = await post('/api/auth/login', { userName: 'owner', password }); if (!r.ok) throw Error(r.status === 429 ? 'Too many attempts. Wait one minute.' : 'Sign-in failed. Check the owner password.'); if (revision === epoch.current) { setAuthenticated(true); window.sageLocked = false; } else await post('/api/auth/logout'); }
    catch (e) { setError((e as Error).message); } finally { setPassword(''); setBusy(false); }
  }
  async function send(e: React.FormEvent) {
    e.preventDefault(); if (!draft.trim() || active.current || !authenticated) return;
    const id = crypto.randomUUID(); const abort = new AbortController(); active.current = { id, abort }; const revision = epoch.current;
    const prompt = draft.trim(); setDraft(''); setMessages(m => [...m, { id, prompt, answer: '' }]); setStatus('running'); setError(''); let terminal = false;
    try {
      const response = await post('/api/stream', { requestId: id, prompt }, abort.signal);
      if (!response.ok || !response.body) throw Error(response.status === 401 ? 'Session expired. Lock and sign in again.' : `Stream unavailable (${response.status}).`);
      await readEvents(response.body, ({ event, data }) => {
        if (revision !== epoch.current) return;
        if (event === 'delta') setMessages(m => m.map(x => x.id === id ? { ...x, answer: x.answer + (data.text ?? '') } : x));
        if (['completed', 'cancelled', 'failed'].includes(event)) { terminal = true; setStatus(event); }
      });
      if (!terminal && revision === epoch.current) setStatus('interrupted');
    } catch (e) { if (revision === epoch.current) { setStatus(abort.signal.aborted ? 'cancelled' : 'failed'); if (!abort.signal.aborted) setError((e as Error).message); } }
    finally { if (active.current?.id === id) active.current = null; }
  }
  async function stop() { const run = active.current; if (!run) return; try { const r = await post(`/api/stream/${run.id}/cancel`); if (!r.ok) throw Error('Cancellation could not be confirmed.'); } catch (e) { setError((e as Error).message); } finally { run.abort.abort(); } }
  return <main className={`shell ${mode}`}>
    {mode === 'full' && <aside><strong className="wordmark">sage.</strong><p>Your go-to for knowledge.</p><div className="selected">Current conversation</div><small>M1A technical prototype<br/>Temporary session only</small></aside>}
    <section className="workspace">
      {!desktop && <header><div className="brand"><img src="/brand/chat-emblem.svg" width="28" height="28" alt=""/><strong className="wordmark">sage.</strong></div><nav aria-label="Session">
        <button className="icon-button" aria-label="Lock" title="Lock session" onClick={() => void lock()}><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" aria-hidden="true"><rect x="5" y="10" width="14" height="11" rx="2"/><path d="M8 10V7a4 4 0 018 0v3M12 14v3"/></svg></button>
      </nav></header>}
      <div className="session"><span className="simulation-label">SIMULATED</span> {locking ? 'Locking · revoking session' : authenticated ? 'Signed in as owner' : 'Locked · owner sign-in required'} · {status}</div>
      {error && <p role="alert" className="error">{error}</p>}
      {!authenticated ? <form className="login" onSubmit={login}><img className="buddy-portrait" src="/brand/sage-buddy.svg" width="64" height="64" alt="Sage Buddy"/><h1>A little space to think.</h1><p>Sign in to test your desktop companion. Responses are deterministic simulations, with no AI service connected.</p><label htmlFor="password">Local owner password</label><input id="password" type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} required maxLength={256}/><button className="primary" disabled={busy || locking}>{locking ? 'Revoking session…' : busy ? 'Signing in…' : 'Unlock Sage'}</button></form> : <>
        <div className="conversation" role="log" aria-label="Conversation" aria-live="polite">{messages.length === 0 && <div className="empty"><img src="/brand/sage-buddy.svg" width="72" height="72" alt="Sage Buddy"/><h1>What’s on your mind?</h1><p>Try a message, then switch between Mini and Full while the simulated reply arrives.</p></div>}{messages.map(m => <article key={m.id}><p className="prompt">{m.prompt}</p><span className="label assistant-label"><img src="/brand/sage-buddy.svg" width="24" height="24" alt=""/>Sage · simulated response</span><p className="answer">{m.answer || 'Preparing simulation…'}</p></article>)}</div>
        <form className="composer" onSubmit={send}><label htmlFor="draft">Message Sage</label><textarea id="draft" value={draft} onChange={e => setDraft(e.target.value)} maxLength={2000} placeholder="Write a test message…" rows={2}/><div className="composer-actions"><small>Simulation · Not saved after lock or reload</small>{status === 'running' ? <button type="button" onClick={stop}>Stop</button> : <button className="primary" disabled={!draft.trim()}>Send</button>}</div></form>
      </>}
    </section>
  </main>;
}
