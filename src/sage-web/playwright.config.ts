import { defineConfig } from '@playwright/test';
export default defineConfig({ testDir: './e2e', workers: 1, use: { channel: 'chrome', baseURL: 'https://localhost:7243', ignoreHTTPSErrors: false }, reporter: 'list' });
