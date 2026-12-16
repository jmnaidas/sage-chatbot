import React, {useRef, useState} from 'react';
import {CodeText,notation} from './Notation';
import Markdown from 'react-markdown';
import gfm from 'remark-gfm';

function Listing({children}:React.PropsWithChildren) {
  const block=useRef<HTMLPreElement>(null);
  const [result,show]=useState('');
  async function copy(){
    try { await navigator.clipboard.writeText(block.current?.textContent??'');show('Copied'); }
    catch { show('Select code to copy'); }
  }
  return <div className="listing"><button onClick={copy}>{result||'Copy code'}</button>
    <pre ref={block} tabIndex={0}>{children}</pre></div>;
}

// Only structural nodes. No model-controlled attributes on interactive or network elements.
export const ResponseBody=React.memo(function ResponseBody({text}:{text:string}){
  return <div className="rich"><Markdown skipHtml remarkPlugins={[gfm]}
    allowedElements={['p','h1','h2','h3','h4','h5','h6','em','strong','del','ul','ol','li','blockquote','pre','code','table','thead','tbody','th','tr','td','hr','br','a']}
    components={{code:CodeText,p:({children})=><p>{notation(children)}</p>,li:({children})=><li>{notation(children)}</li>,a:({children})=><span>{children}</span>,
      pre:({children})=><Listing>{children}</Listing>,
      table:({children})=><div className="grid-scroll" tabIndex={0}><table>{children}</table></div>}}>
    {text}
  </Markdown></div>;
});
