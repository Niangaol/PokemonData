#!/usr/bin/env node
/**
 * 对话流式输出回归测试（可选层，需真实 AI 配置）。
 *
 * 背景：曾出现"后端 SSE 逐 token 推送正常，但前端整条回复最后才整段蹦出来"的 bug——
 * 根因是 ChatView.send() 把增量写进了 push 之前持有的原始对象，绕过了 Vue 响应式
 * 代理的 set 陷阱，直到流结束（sending=false 触发重渲染）才一次性显示。
 * 本脚本用真实浏览器采样对话气泡的字数增长次数，守住这条链路。
 *
 * 前置：
 *   - 后端已在 http://localhost:5000 运行，且「设置 → AI 助手」已配好 Key（否则 SKIP）
 *   - 前端 dev server 已在 http://localhost:5173 运行（vite dev，非 dist 构建）
 *
 * 运行：node tests/e2e_chat_stream.cjs
 * 退出码：0 = PASS 或 SKIP；1 = FAIL
 */
const fs = require('fs');
const os = require('os');
const path = require('path');
const REPO = path.join(__dirname, '..');
const { chromium } = require(path.join(REPO, 'node_modules', 'playwright'));

const BASE = 'http://localhost:5000/api';
const FRONT = 'http://localhost:5173';
const QUESTION = '详细介绍一下烈空坐的种族值、特性和在对战中的定位'; // 走工具 + 长回答，增长次数多、判定稳
const MIN_GROWTH = 8;   // 正文至少这么多次字数增长
const MIN_CHARS = 100;  // 最终正文至少这么长

async function launchBrowser() {
  try {
    return await chromium.launch();
  } catch {
    // 本机已装浏览器版本与 playwright 期望版本不一致时，直接指定 executablePath
    const dir = path.join(os.homedir(), 'AppData', 'Local', 'ms-playwright');
    const cand = fs.readdirSync(dir)
      .filter(d => /^chromium-\d+$/.test(d))
      .sort()
      .map(d => path.join(dir, d, 'chrome-win64', 'chrome.exe'))
      .find(p => fs.existsSync(p));
    if (cand) return chromium.launch({ executablePath: cand });
    const system = [
      'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
      'C:/Program Files/Google/Chrome/Application/chrome.exe',
    ].find(p => fs.existsSync(p));
    if (!system) throw new Error('找不到可用的浏览器');
    return chromium.launch({ executablePath: system });
  }
}

(async () => {
  // 0) 前置检查：后端/前端可达 + AI 已配置，任一不满足则 SKIP（不算失败）
  try {
    const status = await (await fetch(BASE + '/chat/status')).json();
    if (!status?.available) {
      console.log('SKIP: AI 助手未配置（/api/chat/status available=false）');
      process.exit(0);
    }
    await (await fetch(FRONT + '/#chat')).text();
  } catch (e) {
    console.log('SKIP: 前后端未就绪（' + e.message + '）');
    process.exit(0);
  }

  // 1) 备份历史，测完还原，不污染用户对话记录
  const before = await (await fetch(BASE + '/chat/history')).json();
  console.log('历史消息条数(测前):', before.length);

  const browser = await launchBrowser();
  try {
    const page = await browser.newPage({ viewport: { width: 1280, height: 900 } });
    const pageErrors = [];
    page.on('pageerror', e => pageErrors.push(String(e)));
    await page.goto(FRONT + '/#chat', { waitUntil: 'networkidle' });
    await page.waitForSelector('.composer textarea', { timeout: 15000 });
    await page.waitForTimeout(600);

    const t0 = Date.now();
    await page.fill('.composer textarea', QUESTION);
    await page.press('.composer textarea', 'Enter');

    // 2) 50ms 采样最后一条 assistant 的思考/正文字数
    let growth = 0, tools = 0, samples = 0;
    let prevContent = 0;
    while (Date.now() - t0 < 120000) {
      const s = await page.evaluate(() => {
        const msgs = [...document.querySelectorAll('.msg.assistant')];
        const last = msgs[msgs.length - 1];
        if (!last) return { content: 0, tools: 0, busy: true };
        return {
          content: last.querySelector('.answer')?.textContent?.length || 0,
          tools: last.querySelectorAll('.tool-entry').length,
          busy: !!document.querySelector('.send-btn.stop'),
        };
      });
      samples++;
      if (s.content > prevContent) growth++;
      prevContent = s.content;
      tools = Math.max(tools, s.tools);
      const done = Date.now() - t0 > 4000 && !s.busy && (s.content > 0 || s.tools > 0);
      if (done) break;
      await page.waitForTimeout(50);
    }
    const total = Date.now() - t0;

    const ok = growth >= MIN_GROWTH && prevContent >= MIN_CHARS && pageErrors.length === 0;
    console.log('采样 ' + samples + ' 次 / ' + total + 'ms：正文增长 ' + growth +
      ' 次（阈值 ' + MIN_GROWTH + '），最终 ' + prevContent + ' 字（阈值 ' + MIN_CHARS +
      '），工具 ' + tools + ' 个，JS 报错 ' + pageErrors.length + ' 个');
    console.log(ok ? 'PASS: 对话流式输出正常（逐段增长）' : 'FAIL: 正文未逐段增长，疑似又变成了整段蹦出');
    if (pageErrors.length) console.log('pageerror:', pageErrors.join(' | '));
    if (!ok) process.exitCode = 1;
  } finally {
    await browser.close();
    // 3) 还原历史
    await fetch(BASE + '/chat/history', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ messages: before }),
    });
    console.log('历史消息条数(测后，应已还原):', (await (await fetch(BASE + '/chat/history')).json()).length);
  }
})().catch(e => { console.error('FAIL', e); process.exit(1); });
