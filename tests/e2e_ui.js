#!/usr/bin/env node
/**
 * UI 冒烟测试（L5）：chromium 无头走查前端页面。
 *
 * 前置：
 *   - 后端已在 http://localhost:5000 运行（先跑 tests/smoke_api.py，或由 run_all.ps1 编排）
 *   - web-frontend/dist 已构建（npm run build）
 *
 * 自动起停 `vite preview --port 5173 --strictPort`（后端 CORS 只放行 5173）。
 * 走查：图鉴列表渲染 → 详情抽屉 → 对战页 → 设置页 → 无 JS 报错。
 */
const path = require('path');
const { spawn, execSync } = require('child_process');
const http = require('http');

const REPO = path.join(__dirname, '..');
const FRONTEND = path.join(REPO, 'web-frontend');
const { chromium } = require(path.join(REPO, 'node_modules', 'playwright'));

const BACKEND = 'http://localhost:5000';
const FRONT = 'http://localhost:5173';
let pass = 0, fail = 0;

function check(name, ok, detail = '') {
  console.log(`  [${ok ? 'PASS' : 'FAIL'}] ${name}${ok ? '' : '  (' + detail + ')'}`);
  ok ? pass++ : fail++;
  return ok;
}

function get(url, timeoutMs = 3000) {
  return new Promise((resolve) => {
    const req = http.get(url, { timeout: timeoutMs }, (res) => { res.resume(); resolve(res.statusCode); });
    req.on('error', () => resolve(0));
    req.on('timeout', () => { req.destroy(); resolve(0); });
  });
}

async function waitFor(url, timeoutMs, what) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if ((await get(url)) !== 0) return true;
    await new Promise(r => setTimeout(r, 500));
  }
  throw new Error(`${what} 在 ${timeoutMs}ms 内未就绪`);
}

async function main() {
  if ((await get(BACKEND + '/api/settings/status')) === 0) {
    console.error('后端未运行：请先执行 python tests/smoke_api.py（它会自动起停后端）。');
    return 2;
  }
  if (!require('fs').existsSync(path.join(FRONTEND, 'dist', 'index.html'))) {
    console.error('web-frontend/dist 不存在：请先 npm run build（run_all.ps1 会自动构建）。');
    return 2;
  }

  console.log('启动 vite preview (5173) ...');
  const isWin = process.platform === 'win32';
  // Windows 上 npm 是 .cmd，Node 24 出于安全要求 shell:true；用整串命令避免 DEP0190
  const preview = spawn('npm.cmd run preview -- --port 5173 --strictPort',
    { cwd: FRONTEND, stdio: 'ignore', shell: isWin });
  try {
    await waitFor(FRONT, 30000, 'vite preview');

    const browser = await chromium.launch({ headless: true });
    const page = await browser.newPage();
    const pageErrors = [];
    page.on('pageerror', (e) => pageErrors.push(String(e)));

    // 1. 图鉴列表
    await page.goto(FRONT, { waitUntil: 'domcontentloaded' });
    await page.waitForSelector('.card', { timeout: 15000 });
    await page.waitForFunction(() => document.querySelectorAll('.card').length >= 9, null, { timeout: 15000 });
    const cardCount = await page.locator('.card').count();
    check('图鉴列表渲染 9 张卡片', cardCount === 9, `实际 ${cardCount}`);
    check('状态栏显示总数', (await page.locator('.status').innerText()).includes('共 9 只'));
    check('列表包含妙蛙种子', await page.locator('.card-name', { hasText: '妙蛙种子' }).count() > 0);

    // 2. 详情抽屉
    await page.locator('.card', { hasText: '妙蛙种子' }).first().click();
    await page.waitForSelector('.drawer', { timeout: 10000 });
    const drawerTitle = await page.locator('.drawer h1').innerText();
    check('详情抽屉打开并显示妙蛙种子', drawerTitle === '妙蛙种子', `实际 "${drawerTitle}"`);
    await page.locator('.drawer .close').click();

    // 3. 对战页（默认“伤害计算器”子页，含计算器控件；“配队工具”子页含导入框）
    await page.locator('nav button', { hasText: '对战' }).click();
    await page.waitForSelector('select', { timeout: 10000 });
    check('对战页渲染（伤害计算器控件）', (await page.locator('select').count()) > 0);
    await page.locator('button', { hasText: '配队工具' }).first().click();
    await page.waitForSelector('textarea', { timeout: 10000 });
    check('配队工具页渲染（Showdown 导入框）', await page.locator('textarea').isVisible());

    // 4. 设置页
    await page.locator('nav button', { hasText: '设置' }).click();
    await page.waitForFunction(() => document.body.innerText.includes('已导入'), null, { timeout: 10000 });
    check('设置页显示导入数', (await page.locator('body').innerText()).includes('已导入 9 只宝可梦'));

    // 5. 无 JS 运行时错误
    check('无未捕获 JS 异常', pageErrors.length === 0, pageErrors.join(' | ').slice(0, 300));

    await browser.close();
  } finally {
    try {
      if (process.platform === 'win32') execSync(`taskkill /PID ${preview.pid} /T /F`, { stdio: 'ignore' });
      else preview.kill();
    } catch { /* 已退出 */ }
  }

  console.log(`\n结果: ${pass} 通过, ${fail} 失败`);
  return fail ? 1 : 0;
}

main().then((code) => process.exit(code)).catch((e) => {
  console.error('E2E 执行失败:', e.message);
  process.exit(1);
});
