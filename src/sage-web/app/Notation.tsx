import React from 'react';

// Only constant class names and text nodes. Never interpret the language tag as markup.
export function CodeText({children,className}:React.PropsWithChildren<{className?:string}>){
  if(!className || typeof children!=='string'||children.length>32000)return <code>{children}</code>;
  const tokens=children.split(/(\/\/[^\n]*|#[^\n]*|"[^"\n]*"|'[^'\n]*'|\b(?:const|var|using|let|function|class|async|await|import|from|def|return|if|else|for|while|public|static|void|true|false|null|select|where|print)\b|\b\d+(?:\.\d+)?\b)/gi);
  return <code>{tokens.map((t,i)=>i%2?<span key={i} className={/^[#/]/.test(t)?'comment':/^["']/.test(t)?'literal':/^\d/.test(t)?'number':'keyword'}>{t}</span>:t)}</code>;
}

function formula(expr:string){
  const text=expr.replace(/\\(alpha|beta|pi|theta|times|pm|leq|geq|infty|sum)\b/g,(_,k:string)=>(
    ({alpha:'α',beta:'β',pi:'π',theta:'θ',times:'×',pm:'±',leq:'≤',geq:'≥',infty:'∞',sum:'∑'} as Record<string,string>)[k]));
  return text.split(/(\\frac\{[^{}]+\}\{[^{}]+\}|\\sqrt\{[^{}]+\}|[\^_](?:\{[^{}]+\}|[a-z0-9]))/gi).map((v,i)=>{
    if(!(i%2))return v;
    if(v.startsWith('\\frac')){
      const [a,b]=v.slice(6,-1).split('}{');
      return <span key={i} className="fraction"><span>{a}</span><span>{b}</span></span>
    }
    if(v.startsWith('\\sqrt'))return <span key={i}>√<span className="radical">{v.slice(6,-1)}</span></span>;
    const body=v.slice(1).replace(/[{}]/g,'');
    return v[0]==='^'?<sup key={i}>{body}</sup>:<sub key={i}>{body}</sub>;
  });
}
export function notation(children:React.ReactNode){
  return React.Children.map(children,node=>typeof node!=='string'?node:node.split(/(\$\$[^$]{1,512}\$\$|\$[^$\n]{1,256}\$)/g).map((v,i)=>
    i%2 && /[a-zA-Z^_=]/.test(v)?<span role="math" key={i} className={v.startsWith('$$')?'formula display':'formula'} aria-label={v.replaceAll('$','')}>{formula(v.replaceAll('$',''))}</span>:v));
}
