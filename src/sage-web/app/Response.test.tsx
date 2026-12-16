import React from 'react';
import {render} from '@testing-library/react';
import {expect,test} from 'vitest';
import {ResponseBody} from './Response';
test('untrusted Markdown has no active content, image or links',()=>{
 const {container}=render(<ResponseBody text={'[label](javascript:alert) ![secret](https://example.test/x) https://example.test\n\n<iframe src="/"></iframe>\n<script>alert(1)</script>\n\n<img onerror=alert(1)>'}/>);
 expect(container.querySelector('a,iframe,script,img,svg,[src],[href],[onerror]')).toBeNull();
 expect(container.textContent).toContain('label');
});
test('code is literal, tables scroll and structural nodes survive',()=>{
 const {container}=render(<ResponseBody text={'# Summary\n\n- **first**\n\n|A|B|\n|-|-|\n|1|2|\n\n~~~html\n<img src=x>\n~~~'}/>);
 for(const selector of ['h1','li strong','.grid-scroll table td','.listing button','pre code'])expect(container.querySelector(selector)).toBeTruthy();
 expect(container.querySelector('pre')?.textContent).toContain('<img src=x>');
});
test('safe code spans and bounded formulas',()=>{
 const {container}=render(<ResponseBody text={'$x^2 = \\frac{1}{2}$\n\n~~~js\nconst n = 42\n~~~'}/>);
 expect(container.querySelector('sup')?.textContent).toBe('2');
 expect(container.querySelector('.fraction')?.textContent).toBe('12');
 expect(container.querySelector('.keyword')?.textContent).toBe('const');
 expect(container.querySelector('pre')?.textContent).toBe('const n = 42\n');
});
