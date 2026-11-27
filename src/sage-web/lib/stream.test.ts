import { expect, test } from 'vitest';
import { readEvents } from './stream';
test('parses fragmented UTF-8 and multiple SSE events incrementally', async () => {
 const bytes=new TextEncoder().encode('event: delta\ndata: {"text":"🌿"}\n\nevent: completed\ndata: {}\n\n');
 const events: unknown[]=[]; const body=new ReadableStream<Uint8Array>({start(c){ for(const b of bytes)c.enqueue(new Uint8Array([b]));c.close();}});
 await readEvents(body,e=>events.push(e)); expect(events).toEqual([{event:'delta',data:{text:'🌿'}},{event:'completed',data:{}}]);
});
test('rejects malformed event data',async()=>{const body=new ReadableStream<Uint8Array>({start(c){c.enqueue(new TextEncoder().encode('event: delta\ndata: bad\n\n'));c.close();}});await expect(readEvents(body,()=>{})).rejects.toThrow();});
test('handles CRLF split between transport chunks',async()=>{const events:unknown[]=[];const bytes=new TextEncoder().encode('event: completed\r\ndata: {}\r\n\r\n');await readEvents(new ReadableStream({start(c){for(const b of bytes)c.enqueue(new Uint8Array([b]));c.close();}}),e=>events.push(e));expect(events).toEqual([{event:'completed',data:{}}]);});
