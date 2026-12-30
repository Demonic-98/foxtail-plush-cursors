$ErrorActionPreference = "Stop"
$root = "e:\反重力项目\Working\foxtail_plush_cursors"
$artDir = "C:\Users\it\.gemini\antigravity\brain\ba0da114-5ae4-48de-b0e8-e41793304972"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# 1. Compile & run GhibliCursorBuilder.cs
$csBuild = [System.IO.File]::ReadAllText("$root\GhibliCursorBuilder.cs", [System.Text.Encoding]::UTF8)
Add-Type -TypeDefinition $csBuild -ReferencedAssemblies System.Drawing
[GhibliCursorBuilder]::BuildAll($root)

# 2. Rebuild self-contained single-file preview.html with Studio Ghibli copy & base64 inline strips!
$metaJson = [System.IO.File]::ReadAllText("$root\previews\cursors_meta.json", [System.Text.Encoding]::UTF8)
$strips = Get-ChildItem "$root\previews" -Filter "*_strip.png"
foreach ($s in $strips) {
    $rel = "previews/" + $s.Name
    $b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($s.FullName))
    $metaJson = $metaJson.Replace($rel, "data:image/png;base64," + $b64)
}

$html = @"
<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="UTF-8" />
<meta name="viewport" content="width=device-width, initial-scale=1.0" />
<title>宫崎骏治愈系 · 狗尾巴草动态鼠标预览</title>
<style>
  :root {
    --bg: #1e211c;
    --card: #282c25;
    --card-border: #3d4437;
    --text: #faf6eb;
    --muted: #b8bfa8;
    --accent: #cbe08e;
    --warm: #f6dca0;
  }
  * { box-sizing: border-box; }
  body {
    margin: 0;
    font-family: "Microsoft YaHei UI", "PingFang SC", system-ui, sans-serif;
    background: var(--bg);
    color: var(--text);
    line-height: 1.5;
  }
  #playground.playground-active, #playground.playground-active * { cursor: none !important; }
  header {
    max-width: 1240px;
    margin: 0 auto;
    padding: 28px 24px 14px;
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    align-items: center;
    gap: 16px;
  }
  h1 { margin: 0; font-size: 24px; display: flex; align-items: center; gap: 10px; }
  .badge {
    font-size: 12px; padding: 3px 10px; border-radius: 999px;
    background: rgba(203, 224, 142, 0.16); color: var(--accent);
    border: 1px solid rgba(203, 224, 142, 0.35); font-weight: 600;
  }
  .subtitle { margin: 6px 0 0; color: var(--muted); font-size: 13.5px; }
  .controls { display: flex; flex-wrap: wrap; gap: 8px; }
  .btn {
    background: var(--card); color: var(--text); border: 1px solid var(--card-border);
    padding: 7px 14px; border-radius: 8px; font-size: 13px; cursor: pointer;
    transition: transform .12s, border-color .15s;
  }
  .btn:hover { border-color: var(--accent); transform: translateY(-1px); }
  .btn.active { background: rgba(203, 224, 142, 0.2); border-color: var(--accent); color: var(--accent); font-weight: 600; }
  main { max-width: 1240px; margin: 0 auto; padding: 0 24px 60px; }
  section {
    margin-top: 22px; background: rgba(255,250,238,0.02);
    border: 1px solid var(--card-border); border-radius: 16px; padding: 20px;
  }
  section h2 { margin: 0 0 12px; font-size: 17px; }
  .playground {
    display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
    gap: 14px; padding: 18px; border-radius: 14px;
    background: linear-gradient(135deg, #2d3328, #22261e);
    border: 1px dashed rgba(203, 224, 142, 0.4);
  }
  .zone {
    background: rgba(255,250,238,0.04); border: 1px solid rgba(255,250,238,0.09);
    border-radius: 12px; padding: 16px; min-height: 112px;
    display: flex; flex-direction: column; justify-content: space-between; gap: 10px;
  }
  .zone:hover { border-color: rgba(203, 224, 142, 0.55); background: rgba(255,250,238,0.07); }
  .zone-title { font-size: 13px; font-weight: 700; color: var(--warm); }
  .zone-desc { font-size: 12px; color: var(--muted); }
  .play-btn {
    align-self: flex-start; padding: 8px 16px; border-radius: 8px; border: none;
    background: var(--accent); color: #242d16; font-weight: 700; font-size: 13px;
  }
  .play-btn.soft-warn { background: #46352e; color: #ffd4b8; border: 1px solid rgba(255, 180, 140, 0.4); }
  .play-btn.secondary { background: #364032; color: #f6f2e4; border: 1px solid #526149; }
  .play-input {
    width: 100%; padding: 8px 10px; border-radius: 8px;
    border: 1px solid #4e5946; background: #191c17; color: #faf6eb; font-size: 13px; outline: none;
  }
  .drag-card {
    background: linear-gradient(135deg, #424d3a, #313a2b);
    border: 1px solid #637357; border-radius: 10px; padding: 10px 12px; font-size: 12.5px; user-select: none;
  }
  .resize-grid { display: grid; grid-template-columns: repeat(2, 1fr); gap: 8px; }
  .resize-pill {
    text-align: center; padding: 7px 6px; border-radius: 8px;
    background: rgba(246, 220, 160, 0.12); border: 1px solid rgba(246, 220, 160, 0.35);
    font-size: 12px; color: var(--warm); font-weight: 600;
  }
  .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 14px; }
  .card {
    background: var(--card); border: 1px solid var(--card-border); border-radius: 14px;
    padding: 14px; display: flex; flex-direction: column; gap: 10px;
  }
  .card:hover { border-color: var(--accent); transform: translateY(-2px); }
  .stage { height: 152px; border-radius: 10px; display: flex; align-items: center; justify-content: center; border: 1px solid rgba(255,255,255,0.06); }
  .stage.bg-dark { background: #181b16; }
  .stage.bg-light { background: #faf6ec; }
  .stage.bg-wallpaper { background: radial-gradient(circle at 25% 25%, #86a873, #3c5442 62%, #1d2822); }
  .stage.bg-checker {
    background-image: linear-gradient(45deg, #d7d7d7 25%, transparent 25%), linear-gradient(-45deg, #d7d7d7 25%, transparent 25%), linear-gradient(45deg, transparent 75%, #d7d7d7 75%), linear-gradient(-45deg, transparent 75%, #d7d7d7 75%);
    background-size: 20px 20px; background-position: 0 0, 0 10px, 10px -10px, -10px 0; background-color: #ececec;
  }
  .card-title { font-weight: 700; font-size: 14px; }
  .card-gimmick { font-size: 12px; color: var(--muted); min-height: 36px; }
  .card-meta { display: flex; justify-content: space-between; font-size: 11px; color: #96a08a; border-top: 1px solid rgba(255,255,255,0.06); padding-top: 8px; }
  #follower { position: fixed; top: 0; left: 0; width: 64px; height: 64px; pointer-events: none; z-index: 99999; display: none; image-rendering: pixelated; will-change: transform; }
  .status-pill {
    position: fixed; right: 18px; bottom: 18px; background: rgba(28, 32, 24, 0.94);
    border: 1px solid rgba(203, 224, 142, 0.45); padding: 8px 14px; border-radius: 999px;
    font-size: 12.5px; color: var(--accent); z-index: 99998; box-shadow: 0 8px 24px rgba(0,0,0,0.4);
  }
</style>
</head>
<body>
<canvas id="follower" width="64" height="64"></canvas>
<div class="status-pill" id="statusPill">当前状态：默认指针 (森林小步探险)</div>

<header>
  <div>
    <h1>🍃 宫崎骏治愈系 · 狗尾巴草动态鼠标 <span class="badge">16 个多分辨率 .ani (32/48/64/96px)</span></h1>
    <p class="subtitle">每帧内嵌 4 套原生清晰尺寸 (32/48/64/96px) · 安装请双击 <code>一键安装并启用.bat</code> · 安装后可直接在 Windows「设置 → 辅助功能 → 鼠标指针和触控」拖动「大小」滑块自由缩放！</p>
  </div>
  <div class="controls">
    <button class="btn active" id="bgDark" onclick="setBg('bg-dark', this)">深色</button>
    <button class="btn" id="bgLight" onclick="setBg('bg-light', this)">奶油浅色</button>
    <button class="btn" id="bgWall" onclick="setBg('bg-wallpaper', this)">草地壁纸</button>
    <button class="btn" id="bgChecker" onclick="setBg('bg-checker', this)">棋盘格</button>
    <button class="btn active" id="zoomBtn" onclick="toggleZoom()">放大: 2×</button>
    <button class="btn active" id="crossBtn" onclick="toggleCross()">热区红十字: 开</button>
    <button class="btn active" id="liveCursorBtn" onclick="toggleLiveCursor()">游乐场跟随: 开</button>
  </div>
</header>

<main>
  <section>
    <h2>🌿 治愈系互动游乐场（移入体验悬停；在非输入框区域点击左键体验「双手居中大幅摆草 + 眼神追随」！）</h2>
    <div class="playground" id="playground">
      <div class="zone" data-cursor="02_link.ani">
        <div class="zone-title">1. 可点击按钮（经典毛绒指手）</div>
        <div class="zone-desc">模仿 Windows 默认指向手型（纯静态、无晃动无涟漪），保留毛绒小手、贝雷帽与圆框眼镜元素。</div>
        <button class="play-btn" type="button" onclick="flashStatus('哇！发现亮晶晶的宝物啦～')">悬停看看！</button>
      </div>
      <div class="zone" data-cursor="05_text.ani">
        <div class="zone-title">2. 文本输入框（靠草右侧审阅）</div>
        <div class="zone-desc">竖直狗尾巴草在左侧当指示线，小家伙靠在右侧温柔眨眼！</div>
        <input class="play-input" type="text" value="写点什么温柔的字吧…" />
      </div>
      <div class="zone" data-cursor="06_no.ani">
        <div class="zone-title">3. 禁止区（哎呀浮帽）</div>
        <div class="zone-desc">软萌一惊 + 可爱小 O 嘴 + 贝雷帽轻飘半空！</div>
        <button class="play-btn soft-warn" type="button">这里不能过呀</button>
      </div>
      <div class="zone" data-cursor="03_wait.ani">
        <div class="zone-title">4. 加载等待（晃头蚊香眼）</div>
        <div class="zone-desc">流动环绕微风圈 + 身体重心随头晃动 + 蚊香眼与星星！</div>
        <button class="play-btn secondary" type="button" onclick="triggerWorking()">点我体验后台忙 3 秒</button>
      </div>
      <div class="zone" data-cursor="07_move.ani">
        <div class="zone-title">5. 拖拽卡片（拔草头较量）</div>
        <div class="zone-desc">按住拖动看他双手死拽毛茸茸的草头连根拔出土！</div>
        <div class="drag-card" id="dragCard">✊ 按住拖我试试</div>
      </div>
      <div class="zone" data-cursor="08_help.ani">
        <div class="zone-title">6. 帮助提示（歪头问号）</div>
        <div class="zone-desc">好奇歪头眨眼 + 奶油小问号飘呀飘。</div>
        <span class="badge" style="align-self:flex-start;font-size:14px;">？ 有啥问题呀</span>
      </div>
      <div class="zone" data-cursor="09_precision.ani">
        <div class="zone-title">7. 精准指向（眯眼胖手指）</div>
        <div class="zone-desc">去掉草与准星！眯起一只眼伸出放大胖手指指向左上角。</div>
        <div style="font-size:12px;color:#cbe08e;">👆 纯净手指精准指路</div>
      </div>
      <div class="zone" data-cursor="01_normal.ani">
        <div class="zone-title">8. 四个缩放方向（软萌拉拉草）</div>
        <div class="resize-grid">
          <div class="resize-pill" data-cursor="10_resize_ns.ani">↕ 垂直 NS</div>
          <div class="resize-pill" data-cursor="11_resize_ew.ani">↔ 水平 EW</div>
          <div class="resize-pill" data-cursor="12_resize_nwse.ani">⤢ 斜向 NWSE</div>
          <div class="resize-pill" data-cursor="13_resize_nesw.ani">⤡ 斜向 NESW</div>
        </div>
      </div>
    </div>
  </section>

  <section>
    <h2>🎬 全部 16 个动态光标画廊</h2>
    <div class="grid" id="gallery"></div>
  </section>
</main>

<script>
const CURSORS = $metaJson;
let bgClass = 'bg-dark', zoom = 2, showCross = true, liveCursor = true;
let activeCursorKey = '01_normal.ani', hoveredCursorKey = '01_normal.ani', workingOverrideUntil = 0;
let clickOverrideUntil = 0, clickStartTime = 0;
let mouseX = -200, mouseY = -200, inPlayground = false, mouseDirty = false;
let prevShowFollower = false, prevStatus = '';
let lastFollowerKey = '', lastFollowerFrame = -1;
let rafId = 0;

const cursorMap = {};
const gallery = document.getElementById('gallery');
const playgroundEl = document.getElementById('playground');
const follower = document.getElementById('follower');
const fCtx = follower.getContext('2d');
const statusPill = document.getElementById('statusPill');

function totalDuration(c) {
  if (c._totalMs == null) c._totalMs = c.durationsMs.reduce((a, b) => a + b, 0);
  return c._totalMs;
}
function frameAt(c, now) {
  const t = now % totalDuration(c);
  let acc = 0;
  for (let i = 0; i < c.durationsMs.length; i++) {
    acc += c.durationsMs[i];
    if (t < acc) return c.seq ? c.seq[i] : (i % c.frames);
  }
  return c.seq ? c.seq[0] : 0;
}

const visObserver = ('IntersectionObserver' in window) ? new IntersectionObserver(entries => {
  for (const en of entries) {
    const c = cursorMap[en.target.dataset.cursor];
    if (c) {
      c.visible = en.isIntersecting;
      if (c.visible) c.dirty = true;
    }
  }
}, { rootMargin: '80px' }) : null;

CURSORS.forEach(c => {
  const img = new Image();
  img.onload = () => { c.dirty = true; if (c.file === activeCursorKey) lastFollowerFrame = -1; };
  img.src = c.strip;
  c.img = img;
  c.lastFrame = -1;
  c.dirty = true;
  c.visible = true;
  cursorMap[c.file] = c;

  const card = document.createElement('div'); card.className = 'card'; card.dataset.cursor = c.file;
  const stage = document.createElement('div'); stage.className = 'stage ' + bgClass;
  const cvs = document.createElement('canvas'); cvs.width = 64 * zoom; cvs.height = 64 * zoom; cvs.style.imageRendering = 'pixelated';
  stage.appendChild(cvs);
  c.canvas = cvs;
  c.ctx = cvs.getContext('2d');
  c.stage = stage;
  const title = document.createElement('div'); title.className = 'card-title'; title.textContent = c.name;
  const gimmick = document.createElement('div'); gimmick.className = 'card-gimmick'; gimmick.textContent = c.gimmick;
  const meta = document.createElement('div'); meta.className = 'card-meta';
  meta.innerHTML = '<span>' + c.file + '</span><span>' + c.slot + ' · hot(' + c.hotX + ',' + c.hotY + ')</span>';
  card.appendChild(stage); card.appendChild(title); card.appendChild(gimmick); card.appendChild(meta);
  gallery.appendChild(card);
  if (visObserver) visObserver.observe(card);
});

function setBg(cls, btn) {
  bgClass = cls;
  ['bgDark','bgLight','bgWall','bgChecker'].forEach(id => document.getElementById(id).classList.remove('active'));
  btn.classList.add('active');
  CURSORS.forEach(c => c.stage.className = 'stage ' + bgClass);
}
function toggleZoom() {
  zoom = (zoom === 2) ? 1 : 2;
  document.getElementById('zoomBtn').textContent = '放大: ' + zoom + '×';
  CURSORS.forEach(c => { c.canvas.width = 64 * zoom; c.canvas.height = 64 * zoom; c.dirty = true; });
}
function toggleCross() {
  showCross = !showCross;
  document.getElementById('crossBtn').textContent = '热区红十字: ' + (showCross ? '开' : '关');
  document.getElementById('crossBtn').classList.toggle('active', showCross);
  CURSORS.forEach(c => { c.dirty = true; });
}
function setStatus(msg) {
  if (msg !== prevStatus) { statusPill.textContent = msg; prevStatus = msg; }
}
function setFollowerVisible(show) {
  if (show !== prevShowFollower) {
    playgroundEl.classList.toggle('playground-active', show);
    follower.style.display = show ? 'block' : 'none';
    prevShowFollower = show;
  }
}
function toggleLiveCursor() {
  liveCursor = !liveCursor;
  document.getElementById('liveCursorBtn').textContent = '游乐场跟随: ' + (liveCursor ? '开' : '关');
  document.getElementById('liveCursorBtn').classList.toggle('active', liveCursor);
  if (!liveCursor) setFollowerVisible(false);
}
function flashStatus(msg) { setStatus(msg); }
function triggerWorking() { workingOverrideUntil = performance.now() + 3000; setStatus('已触发「04_working.ani 后台忙」3 秒！'); }

window.addEventListener('mousemove', e => {
  mouseX = e.clientX; mouseY = e.clientY; mouseDirty = true;
  const tgt = e.target;
  inPlayground = Boolean(tgt && tgt.closest && tgt.closest('#playground'));
  const holder = (tgt && tgt.closest) ? tgt.closest('[data-cursor]') : null;
  hoveredCursorKey = holder ? holder.dataset.cursor : '01_normal.ani';
  const now = performance.now();
  if (hoveredCursorKey === '05_text.ani') clickOverrideUntil = 0;
  if (now < workingOverrideUntil) {
    activeCursorKey = '04_working.ani';
  } else if (now < clickOverrideUntil && hoveredCursorKey !== '05_text.ani') {
    activeCursorKey = '16_click.ani';
  } else {
    activeCursorKey = hoveredCursorKey;
  }
  const ac = cursorMap[activeCursorKey];
  const ready = Boolean(ac && ac.img.complete && ac.img.naturalWidth > 0);
  setFollowerVisible(liveCursor && inPlayground && ready);
  if (ac && now >= workingOverrideUntil && now >= clickOverrideUntil) setStatus('当前状态：' + ac.name);
}, { passive: true });
playgroundEl.addEventListener('mousedown', e => {
  if (e.button !== 0 || !liveCursor) return;
  const tgt = e.target;
  const holder = (tgt && tgt.closest) ? tgt.closest('[data-cursor]') : null;
  const cur = holder ? holder.dataset.cursor : hoveredCursorKey;
  if (cur === '05_text.ani' || (tgt && tgt.closest && tgt.closest('input, textarea, [contenteditable="true"]'))) return;
  const now = performance.now();
  clickStartTime = now;
  clickOverrideUntil = now + 980;
  activeCursorKey = '16_click.ani';
  lastFollowerFrame = -1;
  mouseDirty = true;
  setStatus('已触发「16_click.ani 左键双手大幅摆草」');
});
window.addEventListener('mouseleave', () => { inPlayground = false; setFollowerVisible(false); });

const dragCard = document.getElementById('dragCard');
let dragging = false, ox = 0, oy = 0, tx = 0, ty = 0;
dragCard.addEventListener('pointerdown', e => { dragging = true; ox = e.clientX - tx; oy = e.clientY - ty; dragCard.setPointerCapture(e.pointerId); });
dragCard.addEventListener('pointermove', e => {
  if (!dragging) return;
  tx = Math.max(-24, Math.min(24, e.clientX - ox)); ty = Math.max(-18, Math.min(18, e.clientY - oy));
  dragCard.style.transform = 'translate3d(' + tx + 'px,' + ty + 'px,0)';
});
dragCard.addEventListener('pointerup', () => { dragging = false; tx = 0; ty = 0; dragCard.style.transform = ''; });

function tick(now) {
  if (document.hidden) { rafId = 0; return; }
  for (let i = 0; i < CURSORS.length; i++) {
    const c = CURSORS[i];
    if (!c.visible || !c.img.complete || c.img.naturalWidth === 0) continue;
    const fi = frameAt(c, now);
    if (!c.dirty && fi === c.lastFrame) continue;
    c.lastFrame = fi;
    c.dirty = false;
    const ctx = c.ctx;
    const sz = 64 * zoom;
    ctx.clearRect(0, 0, sz, sz);
    ctx.imageSmoothingEnabled = false;
    ctx.drawImage(c.img, fi * 64, 0, 64, 64, 0, 0, sz, sz);
    if (showCross) {
      const hx = c.hotX * zoom + (zoom > 1 ? 1 : 0.5), hy = c.hotY * zoom + (zoom > 1 ? 1 : 0.5);
      ctx.strokeStyle = 'rgba(255,68,68,0.85)'; ctx.lineWidth = zoom > 1 ? 1.5 : 1;
      ctx.beginPath(); ctx.moveTo(hx - 6 * zoom * 0.7, hy); ctx.lineTo(hx + 6 * zoom * 0.7, hy); ctx.moveTo(hx, hy - 6 * zoom * 0.7); ctx.lineTo(hx, hy + 6 * zoom * 0.7); ctx.stroke();
    }
  }
  if (liveCursor && inPlayground && mouseX >= 0) {
    if (clickOverrideUntil > 0 && now >= clickOverrideUntil) {
      clickOverrideUntil = 0;
      activeCursorKey = (now < workingOverrideUntil) ? '04_working.ani' : hoveredCursorKey;
      lastFollowerFrame = -1;
      const rc = cursorMap[activeCursorKey];
      if (rc && now >= workingOverrideUntil) setStatus('当前状态：' + rc.name);
    }
    const ac = cursorMap[activeCursorKey] || cursorMap['01_normal.ani'];
    if (ac && ac.img.complete && ac.img.naturalWidth > 0) {
      const fi = (activeCursorKey === '16_click.ani') ? frameAt(ac, Math.max(0, now - clickStartTime)) : frameAt(ac, now);
      if (activeCursorKey !== lastFollowerKey || fi !== lastFollowerFrame) {
        lastFollowerKey = activeCursorKey;
        lastFollowerFrame = fi;
        fCtx.clearRect(0, 0, 64, 64);
        fCtx.drawImage(ac.img, fi * 64, 0, 64, 64, 0, 0, 64, 64);
        mouseDirty = true;
      }
      if (mouseDirty) {
        mouseDirty = false;
        follower.style.transform = 'translate3d(' + (mouseX - ac.hotX) + 'px,' + (mouseY - ac.hotY) + 'px,0)';
      }
    }
  }
  rafId = requestAnimationFrame(tick);
}

document.addEventListener('visibilitychange', () => {
  if (document.hidden) {
    if (rafId) { cancelAnimationFrame(rafId); rafId = 0; }
  } else if (!rafId) {
    CURSORS.forEach(c => { c.dirty = true; });
    lastFollowerFrame = -1;
    rafId = requestAnimationFrame(tick);
  }
});
rafId = requestAnimationFrame(tick);
</script>
</body>
</html>
"@
[System.IO.File]::WriteAllText("$root\preview.html", $html, $utf8NoBom)
Write-Output ("HTML_PACKED_BYTES=" + (Get-Item "$root\preview.html").Length)

# 3. Render updated showcase_clean.png with LARGE master_ghibli_holding hero + all 15 DrawIconEx-rendered cursors!
$csShow = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class GhibliShowcase
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, uint step, IntPtr hbr, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyCursor(IntPtr h);

    static void Box(Graphics g, Rectangle r, int rad, Color fill, Color border)
    {
        using (var gp = new GraphicsPath())
        {
            int d = rad * 2;
            gp.AddArc(r.X, r.Y, d, d, 180, 90); gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            using (var br = new SolidBrush(fill)) g.FillPath(br, gp);
            using (var pen = new Pen(border, 1.5f)) g.DrawPath(pen, gp);
        }
    }

    static Bitmap RenderStep(string ani, uint step)
    {
        var bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
        IntPtr h = LoadImageW(IntPtr.Zero, ani, 2, 64, 64, 0x0010);
        if (h != IntPtr.Zero)
        {
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); IntPtr hdc = g.GetHdc(); DrawIconEx(hdc, 0, 0, h, 64, 64, step, IntPtr.Zero, 0x0003); g.ReleaseHdc(hdc); }
            DestroyCursor(h);
        }
        return bmp;
    }

    public static void Build(string rootDir, string out1, string out2)
    {
        string curDir = Path.Combine(rootDir, "cursors");
        string masterPath = Path.Combine(rootDir, "cutouts", "master_ghibli_holding.png");

        using (var canvas = new Bitmap(1320, 1120, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(canvas))
        using (var fH1 = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold))
        using (var fH2 = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold))
        using (var fSm = new Font("Microsoft YaHei UI", 9.5f))
        using (var bText = new SolidBrush(Color.FromArgb(250, 246, 235)))
        using (var bAcc = new SolidBrush(Color.FromArgb(203, 224, 142)))
        using (var bMut = new SolidBrush(Color.FromArgb(184, 191, 168)))
        {
            g.Clear(Color.FromArgb(255, 28, 32, 26));
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            g.DrawString("宫崎骏治愈系 · 狗尾巴草动态鼠标实渲染总览 (DrawIconEx 直出)", fH1, bText, 28, 18);
            g.DrawString("双手稳握自然比例狗尾巴草母图驱动 · 保留「2B 转草蚊香眼」· 精准指向已彻底去掉准星", fSm, bMut, 30, 54);

            // Top Hero Band: Master Ghibli holding image on dark & cream backgrounds!
            Box(g, new Rectangle(28, 84, 1264, 290), 14, Color.FromArgb(255, 38, 44, 35), Color.FromArgb(255, 68, 78, 60));
            g.DrawString("宫崎骏手绘握草母图（深底 / 奶油浅底 · 抠图零残留）", fH2, bAcc, 46, 98);
            using (var master = new Bitmap(masterPath))
            {
                var b1 = new Rectangle(46, 130, 300, 230);
                var b2 = new Rectangle(366, 130, 300, 230);
                Box(g, b1, 10, Color.FromArgb(255, 20, 23, 19), Color.FromArgb(255, 78, 90, 68));
                Box(g, b2, 10, Color.FromArgb(255, 250, 245, 232), Color.FromArgb(255, 208, 198, 178));
                float sc = Math.Min(270f / master.Width, 210f / master.Height);
                float dw = master.Width * sc, dh = master.Height * sc;
                g.DrawImage(master, b1.X + (b1.Width - dw) * 0.5f, b1.Y + (b1.Height - dh) * 0.5f, dw, dh);
                g.DrawImage(master, b2.X + (b2.Width - dw) * 0.5f, b2.Y + (b2.Height - dh) * 0.5f, dw, dh);
            }
            g.DrawString("✓ 自然手持比例（玩偶为主体，狗尾巴草为趁手小花枝）", fH2, bText, 704, 152);
            g.DrawString("✓ 双手小胖爪真实环抱握住草杆，不再有悬空/多余手臂", fH2, bText, 704, 188);
            g.DrawString("✓ 治愈温暖棕褐手绘描边、腮红、亮眼与小门牙", fH2, bText, 704, 224);
            g.DrawString("✓ 09_precision.ani 已彻底去掉红白圆圈准星", fH2, bAcc, 704, 260);
            g.DrawString("✓ 缩放箭头改为柔和奶油棕手绘小箭头，融入整体画风", fH2, bText, 704, 296);

            // Middle: 8 core states
            g.DrawString("8 个核心动态状态（Windows 原生 DrawIconEx 实渲染 · 3 帧动态对比）", fH2, bAcc, 30, 392);
            var core = new[]
            {
                Tuple.Create("01_normal.ani",  "1. 默认 · 森林小步探险",  new uint[]{0,3,6}),
                Tuple.Create("02_link.ani",    "2. 悬停 · 经典毛绒指手",  new uint[]{0,0,0}),
                Tuple.Create("03_wait.ani",    "3. 加载 · 晃头蚊香眼",    new uint[]{0,2,4}),
                Tuple.Create("04_working.ani", "4. 后台忙 · 嫩绿微风圈",  new uint[]{0,3,6}),
                Tuple.Create("05_text.ani",    "5. 文本 · 靠草右侧",      new uint[]{0,3,6}),
                Tuple.Create("06_no.ani",      "6. 禁止 · 哎呀浮帽 O 嘴", new uint[]{1,3,5}),
                Tuple.Create("07_move.ani",    "7. 移动 · 拔草头较量",    new uint[]{0,3,5}),
                Tuple.Create("08_help.ani",    "8. 帮助 · 歪头奶油问号",  new uint[]{0,2,5})
            };
            for (int i = 0; i < core.Length; i++)
            {
                int cx = 28 + (i % 2) * 640;
                int cy = 420 + (i / 2) * 124;
                Box(g, new Rectangle(cx, cy, 624, 114), 12, Color.FromArgb(255, 38, 44, 35), Color.FromArgb(255, 68, 78, 60));
                g.DrawString(core[i].Item2, fH2, bText, cx + 16, cy + 28);
                g.DrawString(core[i].Item1, fSm, bMut, cx + 16, cy + 56);
                for (int s = 0; s < 3; s++)
                {
                    var slot = new Rectangle(cx + 258 + s * 118, cy + 9, 96, 96);
                    Color bg = (s == 2) ? Color.FromArgb(255, 250, 245, 232) : Color.FromArgb(255, 20, 23, 19);
                    Box(g, slot, 9, bg, Color.FromArgb(255, 82, 94, 72));
                    using (var f = RenderStep(Path.Combine(curDir, core[i].Item1), core[i].Item3[s]))
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(f, slot.X + 8, slot.Y + 8, 80, 80);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    }
                }
            }

            // Bottom: Remaining 7 states
            g.DrawString("其余 7 个扩展状态（09 精准指向已彻底去掉准星！）", fH2, bAcc, 30, 932);
            var ext = new[]
            {
                Tuple.Create("09_precision.ani",   "眯眼胖手指"),
                Tuple.Create("10_resize_ns.ani",   "垂直缩放"),
                Tuple.Create("11_resize_ew.ani",   "水平缩放"),
                Tuple.Create("12_resize_nwse.ani", "左上-右下"),
                Tuple.Create("13_resize_nesw.ani", "右上-左下"),
                Tuple.Create("14_alt.ani",         "举草欢呼"),
                Tuple.Create("15_pen.ani",         "执草涂鸦")
            };
            for (int i = 0; i < ext.Length; i++)
            {
                int cx = 28 + i * 182, cy = 960;
                Box(g, new Rectangle(cx, cy, 170, 136), 12, Color.FromArgb(255, 38, 44, 35), Color.FromArgb(255, 68, 78, 60));
                var slot = new Rectangle(cx + 39, cy + 12, 92, 92);
                Box(g, slot, 9, Color.FromArgb(255, 20, 23, 19), Color.FromArgb(255, 82, 94, 72));
                using (var f = RenderStep(Path.Combine(curDir, ext[i].Item1), 2))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(f, slot.X + 6, slot.Y + 6, 80, 80);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                }
                var sf = new StringFormat { Alignment = StringAlignment.Center };
                g.DrawString(ext[i].Item2, fSm, bText, new RectangleF(cx, cy + 109, 170, 22), sf);
            }
            canvas.Save(out1, ImageFormat.Png);
            canvas.Save(out2, ImageFormat.Png);
            Console.WriteLine("GHIBLI_SHOWCASE_OK " + out1);
        }
    }
}
'@
Add-Type -TypeDefinition $csShow -ReferencedAssemblies System.Drawing
[GhibliShowcase]::Build($root, "$root\previews\showcase_clean.png", "$artDir\showcase_clean.png")
