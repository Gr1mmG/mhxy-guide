import { createServer } from 'node:http';
import { createHash, randomUUID } from 'node:crypto';
import { existsSync, readFileSync, readdirSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { basename, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('.', import.meta.url));
const dataDir = join(root, 'data');
const imageDir = join(root, 'images');
const maxImportBytes = 5 * 1024 * 1024;
const assets = new Map([
  ['/', ['index.html', 'text/html']],
  ['/app.js', ['app.js', 'text/javascript']],
  ['/styles.css', ['styles.css', 'text/css']],
]);

class ImportError extends Error {}

function requireField(condition, message) {
  if (!condition) throw new ImportError(message);
}

const isObject = value => value !== null && typeof value === 'object' && !Array.isArray(value);
const isText = value => typeof value === 'string' && value.trim().length > 0;
const isTextList = value => Array.isArray(value) && value.every(item => typeof item === 'string');
const isLocalImage = value => typeof value === 'string' && /^[a-f0-9]{64}\.png$/.test(value);
const isRemoteImage = value => isText(value) && URL.canParse(value) && ['https:', 'http:'].includes(new URL(value).protocol);

function validateDocument(document) {
  requireField(isObject(document), 'JSON 根节点必须是对象。');
  requireField(document.schema_version === 1, 'schema_version 必须为 1。');
  requireField(isText(document.collection), '缺少攻略大项名称 collection。');
  requireField(Array.isArray(document.guides) && document.guides.length > 0, 'guides 必须包含至少一篇攻略。');

  const ids = new Set();
  for (const [index, guide] of document.guides.entries()) {
    requireField(isObject(guide) && isText(guide.id) && isText(guide.title),
      `第 ${index + 1} 篇攻略缺少 id 或 title。`);
    requireField(!ids.has(guide.id), `攻略 ID 重复：${guide.id}。`);
    ids.add(guide.id);
    requireField(Array.isArray(guide.steps) && guide.steps.length > 0, `《${guide.title}》缺少步骤。`);
    for (const field of ['preparation', 'notes']) {
      requireField(guide[field] === undefined || isTextList(guide[field]), `《${guide.title}》的 ${field} 必须是文字列表。`);
    }

    const imageIds = new Set();
    requireField(guide.images === undefined || Array.isArray(guide.images), `《${guide.title}》的 images 必须是列表。`);
    for (const picture of guide.images ?? []) {
      requireField(isObject(picture) && isText(picture.id) && !imageIds.has(picture.id),
        `《${guide.title}》有配图缺少 ID 或使用了重复 ID。`);
      requireField(isRemoteImage(picture.url) || isLocalImage(picture.local_file),
        `《${guide.title}》的配图需要有效的 HTTP/HTTPS 链接或本地 PNG 文件名。`);
      requireField(picture.url === undefined || isRemoteImage(picture.url), `《${guide.title}》的配图链接无效。`);
      requireField(picture.local_file === undefined || isLocalImage(picture.local_file), `《${guide.title}》的本地配图文件名无效。`);
      imageIds.add(picture.id);
    }

    const stepNumbers = new Set();
    for (const step of guide.steps) {
      requireField(isObject(step) && Number.isSafeInteger(step.number) && step.number > 0 &&
        !stepNumbers.has(step.number) && isText(step.instruction), `《${guide.title}》有步骤缺少内容、编号无效或重复。`);
      requireField(step.stage === undefined || typeof step.stage === 'string', `《${guide.title}》的阶段名称必须是文字。`);
      requireField(step.notes === undefined || isTextList(step.notes), `《${guide.title}》的步骤备注必须是文字列表。`);
      requireField(step.image_ids === undefined || (isTextList(step.image_ids) && step.image_ids.every(id => imageIds.has(id))),
        `《${guide.title}》有步骤引用了不存在的配图。`);
      stepNumbers.add(step.number);
    }
  }

  return { ...document, collection: document.collection.trim() };
}

function parseDocument(source) {
  let document;
  try {
    document = JSON.parse(source.replace(/^\uFEFF/, ''));
  } catch {
    throw new ImportError('文件内容不是有效的 JSON。');
  }
  return validateDocument(document);
}

function mergeDocuments(previous, incoming) {
  const guides = new Map(previous.guides.map(guide => [guide.id, guide]));
  for (const guide of incoming.guides) guides.set(guide.id, guide);
  return { ...previous, ...incoming, guides: [...guides.values()] };
}

function readCatalog() {
  const catalog = new Map();
  const files = readdirSync(dataDir, { withFileTypes: true })
    .filter(file => file.isFile() && file.name.endsWith('.json'))
    .map(file => file.name)
    .sort();

  for (const filename of files) {
    const path = join(dataDir, filename);
    let document;
    try {
      document = parseDocument(readFileSync(path, 'utf8'));
    } catch (error) {
      throw new Error(`${filename} 无法读取：${error.message}`);
    }
    const previous = catalog.get(document.collection);
    catalog.set(document.collection, {
      path,
      document: previous ? mergeDocuments(previous.document, document) : document,
    });
  }
  return catalog;
}

function importDocument(incoming) {
  const catalog = readCatalog();
  const existing = catalog.get(incoming.collection);
  const knownIds = new Set(existing?.document.guides.map(guide => guide.id));
  const added = incoming.guides.filter(guide => !knownIds.has(guide.id)).length;
  const document = existing ? mergeDocuments(existing.document, incoming) : incoming;
  const fileKey = createHash('sha256').update(document.collection).digest('hex');
  const path = existing?.path ?? join(dataDir, `collection-${fileKey}.json`);
  const temporaryPath = join(dataDir, `.${randomUUID()}.tmp`);
  try {
    writeFileSync(temporaryPath, `${JSON.stringify(document, null, 2)}\n`, { flag: 'wx' });
    renameSync(temporaryPath, path);
  } finally {
    rmSync(temporaryPath, { force: true });
  }
  catalog.set(document.collection, { path, document });
  return { collection: document.collection, added, updated: incoming.guides.length - added, ...catalogView(catalog) };
}

function catalogView(catalog) {
  const entries = [...catalog.values()];
  entries.sort((left, right) => {
    const leftIsDefault = basename(left.path) === 'guides.json';
    const rightIsDefault = basename(right.path) === 'guides.json';
    if (leftIsDefault !== rightIsDefault) return leftIsDefault ? -1 : 1;
    return left.document.collection.localeCompare(right.document.collection, 'zh-CN');
  });
  const localImages = new Set(existsSync(imageDir) ? readdirSync(imageDir) : []);
  const collections = entries.map(({ document }) => ({
    ...document,
    guides: document.guides.map(guide => ({
      ...guide,
      images: guide.images?.map(picture => {
        const filename = picture.local_file ?? (picture.url ? createHash('sha256').update(picture.url).digest('hex') + '.png' : null);
        return { ...picture, local_url: localImages.has(filename) ? '/images/' + filename : undefined };
      }),
    })),
  }));
  return { collections };
}

function send(response, status, body, type = 'application/json') {
  response.writeHead(status, {
    'Content-Type': type.startsWith('image/') ? type : `${type}; charset=utf-8`,
    'Cache-Control': 'no-store',
    'X-Content-Type-Options': 'nosniff',
    'Content-Security-Policy': "default-src 'self'; img-src 'self' https: http:; object-src 'none'; base-uri 'none'; frame-ancestors 'none'",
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
    if (request.method === 'GET' && assets.has(path)) {
      const [file, type] = assets.get(path);
      return send(response, 200, readFileSync(join(root, file)), type);
    }
    if (request.method === 'GET' && /^\/images\/[a-f0-9]{64}\.png$/.test(path)) {
      const imagePath = join(imageDir, basename(path));
      if (existsSync(imagePath)) return send(response, 200, readFileSync(imagePath), 'image/png');
    }
    if (request.method === 'GET' && path === '/api/catalog') {
      return send(response, 200, catalogView(readCatalog()));
    }
    if (request.method === 'POST' && path === '/api/import') {
      if ((request.headers.origin && request.headers.origin !== `http://${request.headers.host}`) ||
          request.headers['content-type']?.split(';')[0].trim() !== 'application/json') {
        return send(response, 403, { error: '请从本地攻略页面导入 JSON。' });
      }
      const document = await readImport(request);
      return send(response, 200, importDocument(document));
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
