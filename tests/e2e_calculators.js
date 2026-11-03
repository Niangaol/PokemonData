#!/usr/bin/env node
/**
 * 真实数据集 UI 验收：资料库、伤害计算、打击面、配队导入、速度线/排行榜密度、移动端布局。
 *
 * 前置：
 *   - 后端在 http://127.0.0.1:5000 运行，且 POKEMON_DATA_DIR 指向完整数据集
 *     （run_all.ps1 的夹具后端只有 9 只宝可梦，不足以验证 >24 招式与形态）
 *   - 前端已构建：npm run build
 *
 * 自动起停 `vite preview`（5173）；不依赖 Playwright 自带浏览器，找不到时回退 Edge/Chrome。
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
    console.error('后端未运行：请先启动完整数据集后端（见 tests/README.md）。');
    return 2;
  }
  const ref = await get(BACKEND + '/api/reference/moves?pageSize=1');
  const roster = await get(BACKEND + '/api/battle/roster');
  if (ref === 0 || roster === 0) {
    console.error('后端缺少资料目录或名单接口，请确认后端已更新。');
    return 2;
  }
  if (!fs.existsSync(BUILD_INDEX)) {
    console.error('前端未构建：请先 npm run build。');
    return 2;
  }

  const alreadyRunning = (await get(FRONT, 1000)) !== 0;
  let preview = null;
  if (!alreadyRunning) {
    console.log('启动 vite preview (5173) ...');
    const isWin = process.platform === 'win32';
    preview = spawn('npm.cmd run preview -- --host 127.0.0.1 --port 5173 --strictPort',
      { cwd: FRONTEND, stdio: 'ignore', shell: isWin });
    await waitFor(FRONT, 30000, 'vite preview');
  }

  const browser = await launchBrowser();
  try {
    const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
    const pageErrors = [];
    const serverErrors = [];
    page.on('pageerror', e => pageErrors.push(String(e)));
    page.on('response', r => { if (r.status() >= 500) serverErrors.push(r.url() + ' ' + r.status()); });

    // ---------- 资料库 ----------
    await page.goto(FRONT + '/#library', { waitUntil: 'networkidle' });
    await page.waitForSelector('.lib-row', { timeout: 20000 });
    check('资料库渲染招式列表', (await page.locator('.lib-row').count()) > 10);
    await page.locator('.lib-search input').fill('十万伏特');
    await page.waitForTimeout(700);
    check('招式搜索命中唯一结果', (await page.locator('.lib-row').count()) === 1);
    await page.locator('.lib-row').first().click();
    await page.waitForTimeout(400);
    const moveDetail = await page.locator('.lib-detail').innerText();
    check('招式详情展示追加效果', moveDetail.includes('追加效果'));
    check('招式详情展示判定标签', moveDetail.includes('判定标签'));
    check('招式详情展示可学习宝可梦', moveDetail.includes('可学习宝可梦'));
    check('招式详情 PP 不重复', !moveDetail.includes('（最大 24） / 24'));

    await page.locator('.tab-seg button', { hasText: '特性' }).click();
    await page.waitForTimeout(700);
    check('特性页签有资料', (await page.locator('.lib-row').count()) > 10);
    const abilityDetail = await page.locator('.lib-detail').innerText();
    check('特性详情展示完整机制', abilityDetail.includes('完整机制'));

    await page.locator('.tab-seg button', { hasText: '道具' }).click();
    await page.waitForTimeout(700);
    check('道具页签有资料', (await page.locator('.lib-row').count()) > 10);

    // ---------- 伤害计算 ----------
    await page.goto(FRONT + '/#battle', { waitUntil: 'networkidle' });
    await page.waitForSelector('.fighter select');
    const battleSelects = page.locator('.fighter select');
    await battleSelects.nth(0).selectOption({ label: '皮卡丘' });
    await page.waitForSelector('.move-option');
    const moveCount = await page.locator('.move-option').count();
    check('伤害计算器不再截断到 24 招', moveCount > 24, `实际 ${moveCount}`);
    check('变化招式保留但禁用', (await page.locator('.move-option.status').count()) > 0);
    const defaultSp = await page.locator('.ev-block').first().locator('input').evaluateAll(ins => ins.map(i => Number(i.value) || 0));
    check('默认 SP 使用 66 点预算', defaultSp.reduce((a, b) => a + b, 0) === 66);
    check('默认 SP 按物/特二选一', (defaultSp[1] === 32) !== (defaultSp[3] === 32));
    await battleSelects.nth(1).selectOption({ label: '水箭龟' });
    await page.waitForSelector('.result-card', { timeout: 20000 });
    check('伤害结果渲染', (await page.locator('.result-card').count()) > 0);

    const spInputs = page.locator('.ev-block').first().locator('input');
    for (let i = 0; i < 6; i++) {
      await spInputs.nth(i).fill('32');
      await spInputs.nth(i).blur();
      await page.waitForTimeout(80);
    }
    check('SP 超预算阻止计算', await page.locator('.sp-warning').isVisible());
    check('SP 超预算清空旧结果', (await page.locator('.result-card').count()) === 0);

    // ---------- 配队导入 ----------
    await page.goto(FRONT + '/#battle', { waitUntil: 'networkidle' });
    await page.locator('.page-actions button', { hasText: '配队工具' }).click();
    await page.waitForSelector('.team-input');
    await page.locator('.team-input').fill(
      'Pikachu @ Light Ball\nAbility: Static\nTera Type: Electric\n- Thunderbolt\n- Volt Switch\n\nVenusaur @ Leftovers\nAbility: Overgrow\n- Sludge Bomb');
    await page.locator('button', { hasText: '解析队伍' }).click();
    await page.waitForSelector('.team-card', { timeout: 20000 });
    const team1 = await page.locator('.team-card').first().innerText();
    check('配队解析出 2 只', (await page.locator('.team-card').count()) === 2);
    check('配队默认 50 级', team1.includes('Lv.50'));
    check('配队道具中英对照', team1.includes('电气球') && team1.includes('Light Ball'));
    check('配队特性中英对照', team1.includes('静电') && team1.includes('Static'));
    check('配队显示 Tera 与招式', team1.includes('Tera') && team1.includes('十万伏特'));

    // ---------- 打击面 ----------
    await page.goto(FRONT + '/#coverage', { waitUntil: 'networkidle' });
    await page.waitForSelector('.config select');
    await page.locator('.config select').first().selectOption({ label: '皮卡丘' });
    await page.waitForSelector('.move-picker .move-option');
    check('打击面招式列表完整', (await page.locator('.move-picker .move-option').count()) > 24);
    await page.locator('.page-actions button', { hasText: /计算打击面/ }).click();
    await page.waitForSelector('.ledger-row', { timeout: 30000 });
    check('打击面返回目标', (await page.locator('.ledger-row').count()) > 100);
    check('打击面结果无详情抽屉遮挡', (await page.locator('.drawer').count()) === 0);

    const preset = page.locator('.config select').filter({ has: page.locator('option[value="bulky"]') }).first();
    await preset.selectOption('hp32');
    await page.waitForTimeout(300);
    check('参数变化显示过期提示', await page.locator('.dirty-note').isVisible());
    await page.locator('.config select').first().selectOption({ label: '妙蛙花' });
    await page.waitForTimeout(700);
    check('切换攻击方清空旧榜单', (await page.locator('.ledger-row').count()) === 0);
    check('切换攻击方显示空态', (await page.locator('.empty-state .big').first().innerText()).includes('尚未计算'));

    // ---------- 速度线 / 排行榜密度 ----------
    await page.goto(FRONT + '/#speed', { waitUntil: 'networkidle' });
    await page.waitForSelector('.st-row');
    const speedHead = await page.locator('.st-head').innerText();
    check('速度线展示基础速度列', speedHead.includes('基础'));
    check('速度线展示英文名', (await page.locator('.st-en').first().innerText()).length > 0);
    const speedApi = await page.evaluate(async () => (await (await fetch('/api/battle/clab-speed')).json()).items);
    check('速度线名称全部匹配本地图鉴', speedApi.every(x => x.nameZh && x.nameZh !== x.nameEn),
      speedApi.filter(x => !x.nameZh || x.nameZh === x.nameEn).map(x => x.nameEn).join(','));
    check('速度线图片全部可用', speedApi.every(x => x.image));
    check('Meganium 不被误判为 Mega', speedApi.find(x => x.nameEn === 'Meganium')?.isMega === false);

    await page.goto(FRONT + '/#rank', { waitUntil: 'networkidle' });
    await page.waitForSelector('.ladder-row');
    const rankHead = await page.locator('.ladder-head').innerText();
    check('排行榜展示上场/首发/前八率', rankHead.includes('上场率') && rankHead.includes('首发率') && rankHead.includes('前八率'));
    check('排行榜展示英文名', (await page.locator('.ladder-en').first().innerText()).length > 0);
    const rankApi = await page.evaluate(async () => (await (await fetch('/api/battle/clab-rank')).json()).items);
    check('排行榜名称全部匹配本地图鉴', rankApi.every(x => x.nameZh && x.nameZh !== x.nameEn),
      rankApi.filter(x => !x.nameZh || x.nameZh === x.nameEn).map(x => x.nameEn).join(','));
    check('排行榜地区形态属性完整', rankApi.every(x => x.types));
    const alolan = rankApi.find(x => x.nameEn === 'Alolan Ninetales');
    check('阿罗拉九尾使用冰/妖精属性', alolan?.types === '冰,妖精', alolan?.types);

    check('桌面无未捕获 JS 异常', pageErrors.length === 0, pageErrors.join(' | ').slice(0, 300));
    check('桌面无 API 5xx', serverErrors.length === 0, serverErrors.join(' | ').slice(0, 300));

    // ---------- 移动端 ----------
    const mobile = await browser.newPage({ viewport: { width: 390, height: 844 } });
    const mobileErrors = [];
    mobile.on('pageerror', e => mobileErrors.push(String(e)));
    await mobile.goto(FRONT + '/#library', { waitUntil: 'networkidle' });
    await mobile.waitForSelector('.lib-row');
    check('移动端资料库初始不弹抽屉', !(await mobile.locator('.lib-detail-wrap').evaluate(e => e.classList.contains('open'))));
    await mobile.locator('.lib-row').first().click();
    await mobile.waitForTimeout(400);
    const drawerBox = await mobile.locator('.lib-detail-wrap').boundingBox();
    check('移动端资料详情全宽抽屉', !!drawerBox && drawerBox.width >= 389);
    await mobile.locator('.detail-close').click();

    for (const [name, sel] of [['pokedex', '.mon-card'], ['library', '.lib-row'], ['battle', '.fighter select'], ['coverage', '.config select'], ['speed', '.st-row'], ['rank', '.ladder-row'], ['settings', '.settings-grid']]) {
      await mobile.goto(FRONT + '/#' + name, { waitUntil: 'networkidle' });
      await mobile.waitForSelector(sel, { timeout: 20000 }).catch(() => {});
      await mobile.waitForTimeout(350);
      const dims = await mobile.evaluate(() => ({ doc: document.documentElement.scrollWidth, win: innerWidth }));
      check(`移动端 ${name} 无横向溢出`, dims.doc <= dims.win + 1, JSON.stringify(dims));
    }
    check('移动端无未捕获 JS 异常', mobileErrors.length === 0, mobileErrors.join(' | ').slice(0, 300));
  } finally {
    await browser.close();
    if (preview) {
      try {
        if (process.platform === 'win32') execFileSync('taskkill', ['/PID', String(preview.pid), '/T', '/F'], { stdio: 'ignore' });
        else preview.kill();
      } catch { /* 已退出 */ }
    }
  }

  console.log(`\n结果: ${pass} 通过, ${fail} 失败`);
  return fail ? 1 : 0;
}

main().then(code => process.exit(code)).catch(e => {
  console.error('E2E 执行失败:', e.message);
  process.exit(1);
});
