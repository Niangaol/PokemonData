#!/usr/bin/env node
/**
 * UI 冒烟测试（L5）：浏览器无头走查前端页面。
 *
 * 前置：
 *   - 后端已在 http://127.0.0.1:5000 运行（由 run_all.ps1 启动共享夹具后端）
 *   - 前端已构建：npm run build（输出到 src/PokemonDex.Web/wwwroot）
 *
 * 自动起停 `vite preview`（5173）；后端 CORS 放行 127.0.0.1:5173。
 * 走查：图鉴列表 → 详情抽屉 → 伤害/配队 → 设置 → 无 JS 报错。
 */
const fs = require('fs');
const path = require('path');
const { spawn, execFileSync } = require('child_process');
const http = require('http');

const REPO = path.join(__dirname, '..');
const FRONTEND = path.join(REPO, 'web-frontend');
const BUILD_INDEX = path.join(REPO, 'src', 'PokemonDex.Web', 'wwwroot', 'index.html');
const { chromium } = require(path.join(REPO, 'node_modules', 'playwright'));

const BACKEND = 'http://127.0.0.1:5000';
const FRONT = 'http://127.0.0.1:5173';
const EXPECTED = Number(process.env.E2E_EXPECTED_COUNT || 9);
const IMPORTED = Number(process.env.E2E_IMPORTED_COUNT || EXPECTED);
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

async function launchBrowser() {
  try {
    return await chromium.launch({ headless: true });
  } catch {
    const candidates = [
      'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
      'C:/Program Files/Google/Chrome/Application/chrome.exe',
    ];
    const found = candidates.find(p => fs.existsSync(p));
    if (found) return chromium.launch({ headless: true, executablePath: found });
    throw new Error('找不到可用浏览器（Playwright chromium / Edge / Chrome）');
  }
}

async function main() {
  if ((await get(BACKEND + '/api/settings/status')) === 0) {
    console.error('后端未运行：请先执行 python tests/smoke_api.py（它会自动起停后端）。');
    return 2;
  }
  if (!fs.existsSync(BUILD_INDEX)) {
    console.error('前端未构建：请先 npm run build（run_all.ps1 会自动构建）。');
    return 2;
  }

  console.log('启动 vite preview (5173) ...');
  const isWin = process.platform === 'win32';
  const preview = spawn('npm.cmd run preview -- --host 127.0.0.1 --port 5173 --strictPort',
    { cwd: FRONTEND, stdio: 'ignore', shell: isWin });
  try {
    await waitFor(FRONT, 30000, 'vite preview');
    const browser = await launchBrowser();
    const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
    const pageErrors = [];
    page.on('pageerror', (e) => pageErrors.push(String(e)));

    // 1. 图鉴列表
    await page.goto(FRONT + '/#pokedex', { waitUntil: 'networkidle' });
    await page.waitForSelector('.mon-card', { timeout: 15000 });
    await page.waitForFunction(n => document.querySelectorAll('.mon-card').length >= n, EXPECTED, { timeout: 15000 });
    const cardCount = await page.locator('.mon-card').count();
    check(`图鉴列表渲染 ${EXPECTED} 张卡片`, cardCount === EXPECTED, `实际 ${cardCount}`);
    check('页头显示总数', (await page.locator('.page-sub').innerText()).includes(`共 ${EXPECTED} 只`));
    const firstName = (await page.locator('.mon-card .names h3').first().innerText()).trim();
    check('图鉴卡片带名称', firstName.length > 0, firstName);

    // 2. 详情抽屉
    await page.locator('.mon-card').first().click();
    await page.waitForSelector('.drawer', { timeout: 10000 });
    const drawerTitle = (await page.locator('.drawer h1').innerText()).trim();
    check('详情抽屉打开并显示名称', drawerTitle === firstName, `实际 "${drawerTitle}" vs "${firstName}"`);
    await page.locator('.drawer .close-btn').click();

    // 3. 伤害计算 + 配队工具
    await page.locator('.nav-btn', { hasText: '伤害' }).click();
    await page.waitForSelector('.duel select', { timeout: 10000 });
    check('伤害计算页渲染攻守选择器', (await page.locator('.duel select').count()) === 2);
    await page.locator('button', { hasText: '配队工具' }).first().click();
    await page.waitForSelector('.team-panel textarea', { timeout: 10000 });
    check('配队工具页渲染 Showdown 导入框', await page.locator('.team-panel textarea').isVisible());

    // 4. 设置页
    await page.locator('.gear').click();
    await page.waitForSelector('.settings-grid', { timeout: 10000 });
    await page.waitForFunction(() => document.body.innerText.includes('已导入'), null, { timeout: 10000 });
    check('设置页显示导入数', (await page.locator('body').innerText()).includes(`已导入 ${IMPORTED} 只宝可梦`));

    // 5. 无 JS 运行时错误
    check('无未捕获 JS 异常', pageErrors.length === 0, pageErrors.join(' | ').slice(0, 300));
    await browser.close();
  } finally {
    try {
      if (process.platform === 'win32') execFileSync('taskkill', ['/PID', String(preview.pid), '/T', '/F'], { stdio: 'ignore' });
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
