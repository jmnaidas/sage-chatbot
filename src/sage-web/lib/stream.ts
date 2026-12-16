export type StreamEvent = { event: string; data: { phase?:string; text?: string; simulated?:boolean; model?:string; requestId?: string; conversationId?: string; responseId?: string; code?: string; evidence?: { chunkId: string; title: string; text: string }[] } };
export async function readEvents(body: ReadableStream<Uint8Array>, receive: (event: StreamEvent) => void) {
  const reader = body.getReader(); const decoder = new TextDecoder(); let buffer = '';
  function consume() {
    let boundary: number;
    while ((boundary = buffer.indexOf('\n\n')) >= 0) {
      const frame = buffer.slice(0, boundary); buffer = buffer.slice(boundary + 2);
      const lines = frame.split('\n'); const event = lines.find(x => x.startsWith('event:'))?.slice(6).trim();
      const data = lines.filter(x => x.startsWith('data:')).map(x => x.slice(5).trimStart()).join('\n');
      if (event && data) receive({ event, data: JSON.parse(data) });
    }
  }
  try { while (true) { const { value, done } = await reader.read(); buffer = (buffer + decoder.decode(value, { stream: !done })).replace(/\r\n/g, '\n'); consume(); if (done) break; } }
  finally { reader.releaseLock(); }
}
