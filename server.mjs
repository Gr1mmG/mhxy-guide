import { createServer } from 'node:http';
import { existsSync, readFileSync } from 'node:fs';
import { basename, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createGuideStore, guideAssets, guidePolicy, ImportError, maxImportBytes, parseDocument, requireField } from './guide-service.mjs';

const root = fileURLToPath(new URL('.', import.meta.url));
const dataDir = join(root, 'data');
const imageDir = join(root, 'images');
const store = createGuideStore({ dataDir, imageDir });

function send(response, status, body, type = 'application/json') {
  response.writeHead(status, {
    'Content-Type': type.startsWith('image/') ? type : `${type}; charset=utf-8`,
    'Cache-Control': 'no-store',
    'X-Content-Type-Options': 'nosniff',
    'Content-Security-Policy': guidePolicy,
  });
  response.end(type === 'application/json' ? JSON.stringify(body) : body);
}

async function readImport(request) {
  let size = 0;
  const chunks = [];
  for await (const chunk of request) {
    size += chunk.length;
    if (size > maxImportBytes) {
      chunks.length = 0;
      continue;
    }
    chunks.push(chunk);
  }
  requireField(size <= maxImportBytes, 'JSON 文件大小不能超过 5 MB。');
  return parseDocument(Buffer.concat(chunks).toString('utf8'));
}

const server = createServer(async (request, response) => {
  try {
    const port = server.address().port;
    const host = request.headers.host;
    if (host !== `127.0.0.1:${port}` && host !== `localhost:${port}`) {
      return send(response, 403, { error: '请通过本机地址打开攻略。' });
    }
    const path = request.url.split('?')[0];
    if (request.method === 'GET' && guideAssets.has(path)) {
      const [file, type] = guideAssets.get(path);
      return send(response, 200, readFileSync(join(root, file)), type);
    }
    if (request.method === 'GET' && /^\/images\/[a-f0-9]{64}\.png$/.test(path)) {
      const imagePath = join(imageDir, basename(path));
      if (existsSync(imagePath)) return send(response, 200, readFileSync(imagePath), 'image/png');
    }
    if (request.method === 'GET' && path === '/api/catalog') {
      return send(response, 200, store.getCatalog());
    }
    if (request.method === 'POST' && path === '/api/import') {
      if ((request.headers.origin && request.headers.origin !== `http://${request.headers.host}`) ||
          request.headers['content-type']?.split(';')[0].trim() !== 'application/json') {
        return send(response, 403, { error: '请从本地攻略页面导入 JSON。' });
      }
      const document = await readImport(request);
      return send(response, 200, store.importDocument(document));
    }
    return send(response, 404, { error: '找不到该页面。' });
  } catch (error) {
    if (error instanceof ImportError) return send(response, 400, { error: error.message });
    console.error(error);
    return send(response, 500, { error: error.code === undefined ? error.message : '读取或写入攻略文件失败，请检查项目目录。' });
  }
});

const port = Number(process.env.MHXY_GUIDE_PORT ?? 4173);
server.listen(port, '127.0.0.1', () => {
  console.log(`梦幻西游攻略已启动：http://127.0.0.1:${server.address().port}`);
});
