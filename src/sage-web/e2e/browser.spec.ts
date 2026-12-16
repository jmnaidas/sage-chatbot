import { test, expect } from '@playwright/test';
test('exported UI: trusted HTTPS, session isolation, streaming, Stop and lock', async ({page,browser})=>{
 const password=process.env.Sage__OwnerPassword;
 if(!password) throw Error('Set Sage__OwnerPassword to the running API test owner password.');
 const errors:string[]=[];page.on('pageerror',e=>errors.push(e.message));
 await page.goto('/');await expect(page.getByLabel('Local owner password')).toBeVisible();await expect(page.getByText('Collapse',{exact:true})).toHaveCount(0);
 await page.getByLabel('Local owner password').fill(password);await page.getByText('Unlock Sage',{exact:true}).click();await expect(page.getByLabel('Message Sage')).toBeVisible();
 const cookies=await page.context().cookies();const auth=cookies.find(c=>c.name==='__Host-Sage.Spike');expect(auth?.secure).toBe(true);expect(auth?.httpOnly).toBe(true);expect(auth?.sameSite).toBe('Strict');
 const other=await browser.newContext();const otherPage=await other.newPage();await otherPage.goto('https://localhost:7243');await expect(otherPage.getByLabel('Local owner password')).toBeVisible();await other.close();
 await page.getByLabel('Message Sage').fill('Browser transport validation');await page.getByText('Send',{exact:true}).click();await expect(page.getByText('Stop',{exact:true})).toBeVisible();await expect(page.locator('.answer')).toContainText('deterministic');await expect(page.locator('article').last()).toHaveAttribute('data-state','completed',{timeout:20000});
 const count=await page.evaluate(async()=> (await (await fetch('/api/stream/status')).json()).requests);expect(count).toBe(1);
 await page.getByLabel('Message Sage').fill('Cancel this response');await page.getByText('Send',{exact:true}).click();await expect(page.getByText('Stop',{exact:true})).toBeVisible();await page.getByText('Stop',{exact:true}).click();await expect(page.locator('article').last()).toHaveAttribute('data-state','cancelled');
 await page.getByRole('button',{name:'Lock',exact:true}).click();await expect(page.getByLabel('Local owner password')).toBeVisible();await expect(page.getByText('Unlock Sage',{exact:true})).toBeEnabled();expect(await page.evaluate(async()=> (await fetch('/api/auth/session')).status)).toBe(401);await expect(page.locator('article')).toHaveCount(0);expect(errors).toEqual([]);
});
