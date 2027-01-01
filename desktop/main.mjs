import { app, BrowserWindow, ipcMain, protocol, screen, shell } from 'electron';
import { spawn } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import { appendFileSync, existsSync, mkdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { createInterface } from 'node:readline';
import { createGuideStore, guideAssets, guidePolicy, ImportError, maxImportBytes, parseDocument } from '../guide-service.mjs';

const guideUrl = 'mhxy://guide/';
const tools = new Map([
  ['timer', ['MhxyTimer-v7.exe', '.local/timer/bin']],
  ['quiz', ['MhxyQuiz.exe', '.local/quiz/bin']],
  ['tracker', ['MhxyGuideTracker.exe', '.local/guide-tracker/bin']],
]);

protocol.registerSchemesAsPrivileged([
  { scheme: 'mhxy', privileges: { standard: true, secure: true, supportFetchAPI: true } },
]);

function guideResponse(body, type, status = 200) {
  return new Response(body, {
    status,
    headers: {
      'Content-Type': type === 'image/png' ? type : type + '; charset=utf-8',
      'Cache-Control': 'no-store',
      'Content-Security-Policy': guidePolicy,
      'X-Content-Type-Options': 'nosniff',
    },
  });
}

function jsonResponse(data, status) {
  return guideResponse(JSON.stringify(data), 'application/json', status);
}

async function parseImport(request) {
  if (request.headers.get('content-type')?.split(';')[0].trim() !== 'application/json' || !request.body) {
    throw new ImportError('请选择 JSON 文件。');
  }
  const reader = request.body.getReader();
  const chunks = [];
  let size = 0;
  try {
    for (;;) {
      const { value, done } = await reader.read();
      if (done) break;
      size += value.length;
      if (size > maxImportBytes) {
        await reader.cancel();
        throw new ImportError('JSON 文件大小不能超过 5 MB。');
      }
      chunks.push(value);
    }
  } finally {
    reader.releaseLock();
  }
  return parseDocument(Buffer.concat(chunks).toString('utf8'));
}

function registerGuide() {
  const root = app.getAppPath();
  const imageDir = join(root, 'images');
  const store = createGuideStore({
    bundledDataDir: join(root, 'data'),
    dataDir: join(app.getPath('userData'), 'guides'),
    imageDir,
  });

  protocol.handle('mhxy', async request => {
    const url = new URL(request.url);
    if (url.host !== 'guide') return jsonResponse({ error: '找不到该页面。' }, 404);
    const path = url.pathname;
    const origin = request.headers.get('origin');
    if (origin && origin !== 'mhxy://guide') return jsonResponse({ error: '请从本地攻略页面访问。' }, 403);
    try {
      if (request.method === 'GET') {
        const asset = guideAssets.get(path);
        if (asset) return guideResponse(readFileSync(join(root, asset[0])), asset[1]);
        if (path === '/api/catalog') return jsonResponse(store.getCatalog());
        if (/^\/images\/[a-f0-9]{64}\.png$/.test(path)) {
          const image = join(imageDir, basename(path));
          if (existsSync(image)) return guideResponse(readFileSync(image), 'image/png');
        }
      }

      if (request.method === 'POST' && path === '/api/import') {
        return jsonResponse(store.importDocument(await parseImport(request)));
      }
      return jsonResponse({ error: '找不到该页面。' }, 404);
    } catch (error) {
      if (error instanceof ImportError) return jsonResponse({ error: error.message }, 400);
      console.error(error);
      return jsonResponse({ error: '读取或写入攻略失败，请检查本机应用数据目录。' }, 500);
    }
  });
}

function installTool(id) {
  const [name, developmentDir] = tools.get(id);
  const source = app.isPackaged
    ? join(process.resourcesPath, 'tools', name)
    : join(app.getAppPath(), developmentDir, name);

  // Keep the independent window runnable after the portable host exits and its temporary files are removed.
  const binary = readFileSync(source);
  const revision = createHash('sha256').update(binary).digest('hex');
  const directory = join(app.getPath('userData'), 'tools', id, revision);
  const target = join(directory, name);
  if (!existsSync(target) || !readFileSync(target).equals(binary)) {
    mkdirSync(directory, { recursive: true });
    const temporary = join(directory, randomUUID() + '.tmp');
    try {
      writeFileSync(temporary, binary, { flag: 'wx' });
      renameSync(temporary, target);
    } finally {
      rmSync(temporary, { force: true });
    }
  }
  return target;
}

function launchTool(executable) {
  return new Promise((resolve, reject) => {
    const child = spawn(executable, [], {
      cwd: dirname(executable),
      detached: true,
      stdio: 'ignore',
    });
    child.once('error', reject);
    child.once('spawn', () => {
      child.unref();
      resolve();
    });
  });
}

function logToolError(id, error) {
  console.error(error);
  try {
    appendFileSync(join(app.getPath('userData'), 'tool-launch.log'),
      `[${new Date().toISOString()}] ${id}: ${error.stack ?? error}\n`);
  } catch (logError) {
    console.error(logError);
  }
}

let mainWindow, watchWindow, tracker;
let appQuitting = false;

function fromWindow(event, win) {
  const frame = event.senderFrame;
  return win && !win.isDestroyed() && event.sender === win.webContents && frame &&
    !frame.parent && frame.url.startsWith(guideUrl);
}

function protectWindow(win) {
  win.removeMenu();
  win.webContents.on('will-navigate', event => event.preventDefault());
  win.webContents.on('will-attach-webview', event => event.preventDefault());
  win.webContents.setWindowOpenHandler(({ url }) => {
    if (/^mhxy:\/\/guide\/images\/[a-f0-9]{64}\.png$/.test(url)) {
      return { action: 'allow', overrideBrowserWindowOptions: { autoHideMenuBar: true } };
    }
    if (/^https?:\/\//i.test(url)) {
      void shell.openExternal(url).catch(error => console.error(error));
    }
    return { action: 'deny' };
  });
}

function stopTracker() {
  const child = tracker;
  if (!child) return;
  tracker = null;
  child.stdin.end();
  const deadline = setTimeout(() => child.kill(), 3000);
  deadline.unref();
  child.once('close', () => clearTimeout(deadline));
}

function startTracker(win) {
  if (tracker) return;
  const executable = installTool('tracker');
  const child = spawn(executable, [], {
    cwd: dirname(executable),
    windowsHide: true,
    stdio: ['pipe', 'pipe', 'ignore'],
  });
  tracker = child;
  let reportedError = false;
  const publish = data => {
    if (tracker === child && !win.isDestroyed()) win.webContents.send('guide-tracker', data);
  };
  child.stdin.on('error', () => {});
  createInterface({ input: child.stdout }).on('line', line => {
    const end = line.indexOf('\t');
    if (end < 0 || line.length > 16384) return;
    const kind = line.slice(0, end);
    const value = Buffer.from(line.slice(end + 1), 'base64').toString('utf8');
    if (kind === 'frame') {
      const split = value.indexOf('\n');
      if (split < 0) return;
      publish({ kind, role: value.slice(0, split), text: value.slice(split + 1) });
    } else if (kind === 'status' || kind === 'issue' || kind === 'error') {
      if (kind === 'error') reportedError = true;
      publish({ kind, text: value });
    }
  });
  child.on('error', error => {
    reportedError = true;
    logToolError('tracker', error);
    publish({ kind: 'error', text: '无法启动攻略监听程序。' });
  });
  child.on('close', () => {
    if (tracker !== child) return;
    if (!reportedError) publish({ kind: 'error', text: '攻略监听已停止。' });
    tracker = null;
  });
}

async function openWatchWindow(collection, guide) {
  if (watchWindow && !watchWindow.isDestroyed()) {
    if (watchWindow.isMinimized()) watchWindow.restore();
    watchWindow.focus();
  } else {
    const { x, y } = screen.getDisplayMatching(mainWindow.getBounds()).workArea;
    watchWindow = new BrowserWindow({
      title: '攻略监听',
      width: 345,
      height: 405,
      minWidth: 290,
      minHeight: 260,
      frame: false,
      x: x + 15,
      y: y + 45,
      alwaysOnTop: true,
      autoHideMenuBar: true,
      backgroundColor: '#1b222a',
      webPreferences: {
        preload: join(app.getAppPath(), 'desktop', 'preload.cjs'),
        sandbox: true,
        contextIsolation: true,
        nodeIntegration: false,
      },
    });
    protectWindow(watchWindow);
    watchWindow.webContents.on('did-start-navigation', details => {
      if (details.isMainFrame && !details.isSameDocument) stopTracker();
    });
    watchWindow.on('closed', () => {
      stopTracker();
      watchWindow = null;
    });
  }
  const url = new URL(guideUrl);
  url.search = new URLSearchParams({ watch: '1', collection, guide });
  if (watchWindow.webContents.getURL() === url.href) return;
  stopTracker();
  watchWindow.setAlwaysOnTop(true);
  await watchWindow.loadURL(url.href);
}

function bindMainWindowClose(win) {
  let canAnimate = false;
  let closing = false;
  let allowClose = false;
  let fallback;

  const ready = (event, enabled) => {
    if (fromWindow(event, win) && typeof enabled === 'boolean') canAnimate = enabled;
  };
  const finish = () => {
    if (!closing || allowClose || win.isDestroyed()) return;
    clearTimeout(fallback);
    allowClose = true;
    win.close();
  };
  const finished = event => {
    if (fromWindow(event, win)) finish();
  };
  ipcMain.on('window-motion-ready', ready);
  ipcMain.on('window-motion-finished', finished);

  win.webContents.on('did-start-navigation', details => {
    if (details.isMainFrame && !details.isSameDocument) canAnimate = false;
  });
  win.webContents.on('render-process-gone', () => {
    canAnimate = false;
    finish();
  });
  win.on('close', event => {
    if (allowClose || appQuitting || !canAnimate || !win.isVisible() || win.isMinimized()) return;
    event.preventDefault();
    if (closing) {
      setImmediate(finish);
      return;
    }
    closing = true;
    fallback = setTimeout(finish, 350);
    win.webContents.send('window-motion-exit');
  });
  win.on('closed', () => {
    clearTimeout(fallback);
    ipcMain.removeListener('window-motion-ready', ready);
    ipcMain.removeListener('window-motion-finished', finished);
  });
}

async function openMainWindow() {
  const win = new BrowserWindow({
    title: '梦幻工具',
    width: 1240,
    height: 880,
    minWidth: 420,
    minHeight: 520,
    show: false,
    autoHideMenuBar: true,
    backgroundColor: '#f6f5ef',
    webPreferences: {
      preload: join(app.getAppPath(), 'desktop', 'preload.cjs'),
      additionalArguments: ['--mhxy-main-window'],
      sandbox: true,
      contextIsolation: true,
      nodeIntegration: false,
    },
  });
  mainWindow = win;
  protectWindow(win);
  bindMainWindowClose(win);
  win.once('ready-to-show', () => win.show());
  await win.loadURL(guideUrl).catch(error => {
    if (error.code !== 'ERR_ABORTED') throw error;
  });
}

if (!app.requestSingleInstanceLock()) {
  app.quit();
} else {
  app.on('second-instance', () => {
    if (!app.isReady()) return;
    if (!mainWindow || mainWindow.isDestroyed()) {
      void openMainWindow().catch(error => console.error(error));
      return;
    }
    if (mainWindow.isMinimized()) mainWindow.restore();
    mainWindow.focus();
  });
  app.on('window-all-closed', () => app.quit());
  app.on('before-quit', () => {
    appQuitting = true;
    stopTracker();
  });

  app.whenReady().then(() => {
    registerGuide();
    ipcMain.handle('open-guide-watch', async (event, collection, guide) => {
      if (!fromWindow(event, mainWindow) || typeof collection !== 'string' ||
          typeof guide !== 'string' || !collection || !guide || collection.length > 256 || guide.length > 256) {
        return { error: '请先选择要监听的攻略。' };
      }
      try {
        await openWatchWindow(collection, guide);
        return {};
      } catch (error) {
        if (error.code === 'ERR_ABORTED') return {};
        console.error(error);
        return { error: '无法打开攻略监听小窗。' };
      }
    });

    ipcMain.handle('set-guide-watching', (event, enabled) => {
      if (!fromWindow(event, watchWindow) || typeof enabled !== 'boolean') return { error: '无效的监听请求。' };
      if (!enabled) {
        stopTracker();
        return {};
      }
      try {
        startTracker(watchWindow);
        return {};
      } catch (error) {
        logToolError('tracker', error);
        return { error: '无法准备攻略监听程序。' };
      }
    });

    ipcMain.on('guide-watch-window', (event, action) => {
      if (!fromWindow(event, watchWindow)) return;
      if (action === 'minimize') watchWindow.minimize();
      if (action === 'close') watchWindow.close();
      if (action === 'pin' || action === 'unpin') watchWindow.setAlwaysOnTop(action === 'pin');
    });

    ipcMain.handle('open-desktop-tool', async (event, id) => {
      if (!fromWindow(event, mainWindow) || (id !== 'timer' && id !== 'quiz')) {
        return { error: '请从主窗口的「桌面工具」菜单启动。' };
      }
      let executable;
      try {
        executable = installTool(id);
        await launchTool(executable);
        return {};
      } catch (error) {
        logToolError(id, error);
        const stage = executable ? 'Windows 启动失败' : '准备工具文件失败';
        return { error: error.code ? `${stage}（${error.code}）` : stage };
      }
    });

    return openMainWindow();
  }).catch(error => {
    console.error(error);
    app.exit(1);
  });
}
