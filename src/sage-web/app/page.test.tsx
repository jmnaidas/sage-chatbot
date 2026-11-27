import React from 'react';
import { afterEach, expect, test, vi } from 'vitest';
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import Home from './page';
afterEach(()=>{cleanup();vi.unstubAllGlobals();delete window.chrome;});
function mockApi() {
 let stream: ReadableStreamDefaultController<Uint8Array>; let sends=0;
 vi.stubGlobal('fetch',vi.fn(async (path:string)=>{
  if(path.endsWith('/csrf'))return new Response(JSON.stringify({token:'test'}));
  if(path==='/api/stream'){sends++;return new Response(new ReadableStream<Uint8Array>({start(c){stream=c;}}));}
  return new Response(null,{status:path.endsWith('/cancel')||path.endsWith('/logout')?204:200});
 }));
 return {emit:(event:string,data:unknown)=>act(()=>{stream.enqueue(new TextEncoder().encode(`event: ${event}\ndata: ${JSON.stringify(data)}\n\n`));}),close:()=>act(()=>stream.close()),sends:()=>sends};
}
test('browser works without a native bridge and preserves an editable draft',async()=>{mockApi();render(<Home/>);await screen.findByLabelText('Message Sage');expect(screen.queryByText('Collapse')).toBeNull();fireEvent.change(screen.getByLabelText('Message Sage'),{target:{value:'draft'}});expect((screen.getByLabelText('Message Sage') as HTMLTextAreaElement).value).toBe('draft');});
test('one conversation and draft survive Mini/Full messages during incremental streaming',async()=>{
 const api=mockApi();let receive:(e:MessageEvent)=>void=()=>{};
 window.chrome={webview:{postMessage:vi.fn(),addEventListener:(_,fn)=>{receive=fn;},removeEventListener:vi.fn()}};
 render(<Home/>);fireEvent.change(screen.getByLabelText('Local owner password'),{target:{value:'test'}});fireEvent.click(screen.getByText('Unlock Sage'));await screen.findByLabelText('Message Sage');
 fireEvent.change(screen.getByLabelText('Message Sage'),{target:{value:'test prompt'}});fireEvent.click(screen.getByText('Send'));await waitFor(()=>expect(api.sends()).toBe(1));
 api.emit('delta',{text:'First words'});await screen.findByText('First words');fireEvent.change(screen.getByLabelText('Message Sage'),{target:{value:'next draft'}});
 act(()=>receive(new MessageEvent('message',{data:{version:1,type:'presentation',mode:'mini'}})));expect(document.querySelector('.shell.mini')).toBeTruthy();expect(screen.queryByRole('button',{name:'Expand'})).toBeNull();
 act(()=>receive(new MessageEvent('message',{data:{version:1,type:'presentation',mode:'full'}})));expect((screen.getByLabelText('Message Sage') as HTMLTextAreaElement).value).toBe('next draft');
 api.emit('delta',{text:' continue'});api.emit('completed',{});api.close();await screen.findByText('First words continue');expect(api.sends()).toBe(1);
});
test('Stop calls the session cancellation endpoint',async()=>{const api=mockApi();render(<Home/>);await screen.findByLabelText('Message Sage');fireEvent.change(screen.getByLabelText('Message Sage'),{target:{value:'stop me'}});fireEvent.click(screen.getByText('Send'));await waitFor(()=>expect(api.sends()).toBe(1));fireEvent.click(screen.getByText('Stop'));await waitFor(()=>expect(vi.mocked(fetch).mock.calls.some(c=>String(c[0]).endsWith('/cancel'))).toBe(true));api.emit('cancelled',{});api.close();});
test('network errors produce a visible failed state',async()=>{mockApi();render(<Home/>);await screen.findByLabelText('Message Sage');vi.mocked(fetch).mockRejectedValueOnce(Error('offline'));fireEvent.change(screen.getByLabelText('Message Sage'),{target:{value:'hello'}});fireEvent.click(screen.getByText('Send'));expect((await screen.findByRole('alert')).textContent).toContain('offline');});
test('lock clears content immediately but does not offer sign-in before revocation completes',async()=>{
 mockApi();render(<Home/>);await screen.findByLabelText('Message Sage');let finish:()=>void=()=>{};
 vi.mocked(fetch).mockImplementation(async(path)=>String(path).endsWith('/csrf')?new Response(JSON.stringify({token:'test'})):new Promise<Response>(resolve=>{finish=()=>resolve(new Response(null,{status:204}));}));
 fireEvent.click(screen.getByRole('button',{name:'Lock'}));const pending=await screen.findByText('Revoking session…');expect((pending as HTMLButtonElement).disabled).toBe(true);expect(screen.queryByLabelText('Message Sage')).toBeNull();expect(window.sageLocked).toBe(false);
 await act(async()=>finish());await screen.findByText('Unlock Sage');expect(window.sageLocked).toBe(true);
});
