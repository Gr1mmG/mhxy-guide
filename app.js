const reader = document.querySelector('#reader');
const catalog = document.querySelector('#catalog');
const count = document.querySelector('#catalog-count');
const search = document.querySelector('#search');
const directory = document.querySelector('#directory');
const directoryToggle = document.querySelector('#toggle-directory');
const compactLayout = matchMedia('(max-width: 760px)');
const importButton = document.querySelector('#import-button');
const importFile = document.querySelector('#import-file');
const status = document.querySelector('#status');
const dialog = document.querySelector('#image-dialog');
const fullImage = document.querySelector('#full-image');
const imageError = document.querySelector('#image-error');
const imageCaption = document.querySelector('#image-caption');
const originalImage = document.querySelector('#original-image');

let collections = [];
let active = null;
let statusTimer;
let directoryOpen = false;
const expandedCollections = new Set();
const collectionOrderKey = 'mhxy-guide.collection-order';
let collectionOrder = [];
let collectionDrag = null;

try {
  const savedOrder = JSON.parse(localStorage.getItem(collectionOrderKey));
  if (Array.isArray(savedOrder)) collectionOrder = savedOrder.filter(name => typeof name === 'string');
} catch {
  // The directory still works when browser storage is unavailable.
}

function element(tag, className, ...children) {
  const result = document.createElement(tag);
  if (className) result.className = className;
  result.append(...children);
  return result;
}

function button(className, ...children) {
  const result = element('button', className, ...children);
  result.type = 'button';
  return result;
}

function safeUrl(value) {
  if (typeof value !== 'string' || !URL.canParse(value)) return null;
  const url = new URL(value);
  return ['http:', 'https:'].includes(url.protocol) ? url.href : null;
}

function externalLink(label, href) {
  const link = element('a', 'source-link', label);
  link.href = href;
  link.target = '_blank';
  link.rel = 'noopener noreferrer';
  return link;
}

function textList(items, className) {
  return element('ul', className, ...items.map(text => element('li', '', text)));
}

function preparationPriority(text) {
  // Ordinary admission tickets and team composition are not special supplies.
  if (/^随机需求|无需提前准备/.test(text)) {
    return { label: '随机需求', kind: 'suggested' };
  }
  if (/随机.*(?:购买|准备|携带)|(?:购买|准备).*随机要求/.test(text)) {
    return { label: '随机需求', kind: 'suggested' };
  }
  if (/(?:建议|可)(?:提前)?(?:准备|备好|携带|带上)/.test(text)) {
    return { label: '建议准备', kind: 'suggested' };
  }
  if (/(?:^|[，；。])\s*(?:请|务必|需要|需|必须)?(?:提前(?:准备|备好|备|购买|购置|携带|带上)|备(?:好|齐|一份|一个|一张|一瓶|一些)|准备|携带|带上)/.test(text)) {
    return { label: '提前准备', kind: 'advance' };
  }
  return null;
}

function preparationItem(text) {
  const priority = preparationPriority(text);
  if (!priority) return element('li', '', text);
  return element('li', `prep-priority prep-${priority.kind}`,
    element('span', 'prep-highlight', element('strong', 'prep-tag', priority.label), text),
  );
}

function showStatus(message, isError = false) {
  clearTimeout(statusTimer);
  status.classList.toggle('status-error', isError);
  status.hidden = false;
  status.textContent = message;
  if (!isError) statusTimer = setTimeout(() => { status.hidden = true; }, 4600);
}

async function requestJson(url, options) {
  const response = await fetch(url, options);
  const result = await response.json();
  if (!response.ok) throw new Error(result.error);
  return result;
}

function findGuide(collectionName, guideId) {
  const collection = collections.find(item => item.collection === collectionName);
  const guide = collection?.guides.find(item => item.id === guideId);
  return guide ? { collection, guide } : null;
}

function activeFromUrl() {
  const params = new URLSearchParams(location.search);
  return findGuide(params.get('collection'), params.get('guide'))
    ?? (collections.length ? { collection: collections[0], guide: collections[0].guides[0] } : null);
}

function setActive(collection, guide) {
  active = { collection, guide };
  const url = new URL(location.href);
  url.searchParams.set('collection', collection.collection);
  url.searchParams.set('guide', guide.id);
  history.replaceState(null, '', url);
  if (compactLayout.matches) setDirectory(false);
  renderCatalog();
  renderGuide();
  reader.focus({ preventScroll: true });
}

function setDirectory(open) {
  directoryOpen = open;
  directory.hidden = compactLayout.matches && !open;
  if (directory.hidden) clearCollectionDrag();
  directoryToggle.hidden = !compactLayout.matches;
  directoryToggle.setAttribute('aria-expanded', String(!directory.hidden));
}

function moveCollection(section, before) {
  if (before === section || section.nextElementSibling === before) return false;
  const handle = section.querySelector('.collection-handle');
  const hadFocus = document.activeElement === handle;
  catalog.insertBefore(section, before);
  if (hadFocus) handle.focus({ preventScroll: true });
  collectionOrder = Array.from(catalog.children, item => item.dataset.collection);
  try {
    localStorage.setItem(collectionOrderKey, JSON.stringify(collectionOrder));
  } catch {
    // Keep the new order for the current page even without browser storage.
  }
  return true;
}

function markCollectionDrop(drag, target, side) {
  if (target === drag.target && side === drag.side) return;
  drag.target?.classList.remove('collection-drop-before', 'collection-drop-after');
  drag.target = target;
  drag.side = side;
  if (target) target.classList.add(`collection-drop-${side}`);
}

function updateCollectionDrop(drag, x, y) {
  const bounds = catalog.getBoundingClientRect();
  const inside = x >= bounds.left && x <= bounds.right && y >= bounds.top && y <= bounds.bottom;
  if (!inside) {
    markCollectionDrop(drag, null);
    return;
  }

  const sections = Array.from(catalog.children).filter(section => section !== drag.section);
  const next = sections.find(section => {
    const bounds = section.getBoundingClientRect();
    return y < bounds.top + bounds.height / 2;
  });
  const before = next ?? null;
  if (drag.section.nextElementSibling === before) markCollectionDrop(drag, null);
  else if (next) markCollectionDrop(drag, next, 'before');
  else markCollectionDrop(drag, sections.at(-1), 'after');

  const edge = Math.min(34, bounds.height / 4);
  const distance = Math.max(0, bounds.top + edge - y) - Math.max(0, y - bounds.bottom + edge);
  const scrollTop = catalog.scrollTop;
  catalog.scrollTop -= distance / 3;
  if (catalog.scrollTop !== scrollTop) {
    drag.frame = requestAnimationFrame(() => updateCollectionDrop(drag, x, y));
  }
}

function clearCollectionDrag() {
  const drag = collectionDrag;
  if (!drag) return;
  collectionDrag = null;
  cancelAnimationFrame(drag.frame);
  drag.section.classList.remove('collection-dragging');
  markCollectionDrop(drag, null);
  if (drag.handle.hasPointerCapture(drag.pointerId)) drag.handle.releasePointerCapture(drag.pointerId);
}

function addCollectionHandle(section, header) {
  const name = section.dataset.collection;
  const dots = element('span', 'collection-handle-dots', ...Array.from({ length: 6 }, () => element('span')));
  dots.setAttribute('aria-hidden', 'true');
  const handle = button('collection-handle', dots);
  handle.title = '上下拖拽排序，也可用方向键';
  handle.setAttribute('aria-label', `移动「${name}」`);
  handle.setAttribute('aria-keyshortcuts', 'ArrowUp ArrowDown');
  header.prepend(handle);

  handle.addEventListener('pointerdown', event => {
    if (!event.isPrimary || event.button !== 0 || collectionDrag) return;
    handle.setPointerCapture(event.pointerId);
    collectionDrag = { section, handle, pointerId: event.pointerId, startY: event.clientY };
  });
  handle.addEventListener('pointermove', event => {
    const drag = collectionDrag;
    if (drag?.pointerId !== event.pointerId) return;
    if (!drag.started && Math.abs(event.clientY - drag.startY) < 5) return;
    drag.started = true;
    section.classList.add('collection-dragging');
    cancelAnimationFrame(drag.frame);
    updateCollectionDrop(drag, event.clientX, event.clientY);
  });
  handle.addEventListener('pointerup', event => {
    const drag = collectionDrag;
    if (drag?.pointerId !== event.pointerId) return;
    const { target, side } = drag;
    clearCollectionDrag();
    if (target) moveCollection(section, side === 'before' ? target : target.nextElementSibling);
  });
  handle.addEventListener('lostpointercapture', event => {
    if (collectionDrag?.pointerId === event.pointerId) clearCollectionDrag();
  });
  handle.addEventListener('keydown', event => {
    if (event.key === 'Escape') clearCollectionDrag();
    if (!['ArrowUp', 'ArrowDown'].includes(event.key) || collectionDrag) return;
    event.preventDefault();
    const previous = section.previousElementSibling;
    const next = section.nextElementSibling;
    const before = event.key === 'ArrowUp' ? previous : next?.nextElementSibling;
    if (event.key === 'ArrowUp' ? !previous : !next) return;
    if (moveCollection(section, before)) {
      handle.scrollIntoView({ block: 'nearest' });
      const position = Array.from(catalog.children).indexOf(section) + 1;
      showStatus(`已将「${name}」移至第 ${position} 位。`);
    }
  });
}

function renderCatalog() {
  clearCollectionDrag();
  const query = search.value.trim().toLocaleLowerCase();
  count.textContent = `${collections.length} 个大项`;
  const positions = new Map(collectionOrder.map((name, index) => [name, index]));
  const ordered = collections.toSorted((left, right) =>
    (positions.get(left.collection) ?? collectionOrder.length) -
    (positions.get(right.collection) ?? collectionOrder.length),
  );
  const sections = [];
  for (const collection of ordered) {
    const matches = collection.guides.filter(guide => guide.title.toLocaleLowerCase().includes(query));
    if (!matches.length) continue;

    const toggle = button('collection-toggle',
      element('span', 'collection-title', collection.collection),
      element('span', 'collection-count', `${matches.length === collection.guides.length ? '' : `${matches.length} / `}${collection.guides.length} 篇`),
      element('span', 'chevron'),
    );
    const list = element('ul', 'guide-list', ...matches.map(guide => {
      const isCurrent = active?.collection === collection && active.guide === guide;
      const item = button('guide-item', guide.title);
      if (isCurrent) item.setAttribute('aria-current', 'true');
      item.addEventListener('click', () => setActive(collection, guide));
      return element('li', '', item);
    }));
    list.id = `collection-${sections.length + 1}`;
    list.hidden = !query && !expandedCollections.has(collection.collection);
    toggle.setAttribute('aria-controls', list.id);
    toggle.setAttribute('aria-expanded', String(!list.hidden));
    toggle.addEventListener('click', () => {
      list.hidden = !list.hidden;
      toggle.setAttribute('aria-expanded', String(!list.hidden));
      if (!query) {
        if (list.hidden) expandedCollections.delete(collection.collection);
        else expandedCollections.add(collection.collection);
      }
    });
    const header = element('div', 'collection-header', toggle);
    const section = element('section', 'collection', header, list);
    section.dataset.collection = collection.collection;
    if (!query && collections.length > 1) addCollectionHandle(section, header);
    sections.push(section);
  }
  catalog.replaceChildren(...(sections.length ? sections : [
    element('p', 'directory-message', query ? '没有找到匹配的攻略。' : '暂无攻略'),
  ]));
}

function openImage(picture) {
  const url = safeUrl(picture.url);
  const src = picture.local_url ?? url;
  if (!src) return;
  const caption = picture.caption || '攻略配图';
  imageCaption.textContent = caption;
  fullImage.alt = caption;
  imageError.hidden = true;
  fullImage.hidden = false;
  fullImage.src = src;
  originalImage.href = url ?? src;
  dialog.showModal();
  dialog.querySelector('.image-dialog-body').scrollTop = 0;
}

function stepRange(numbers) {
  const ranges = [];
  for (const number of numbers) {
    const last = ranges.at(-1);
    if (last && number === last[1] + 1) last[1] = number;
    else ranges.push([number, number]);
  }
  return ranges.map(([start, end]) => start === end ? `${start}` : `${start}–${end}`).join('、');
}

function inlinePicture(picture, numbers = []) {
  const caption = picture.caption || '攻略配图';
  const image = element('img', 'inline-image');
  image.loading = 'lazy';
  image.decoding = 'async';
  image.alt = caption;
  image.referrerPolicy = 'no-referrer';
  const url = safeUrl(picture.url);
  const fallback = element('p', 'picture-fallback', '图片加载失败。');
  if (url) fallback.append(externalLink('打开原图', url));
  fallback.hidden = true;
  let retried = false;
  image.addEventListener('error', () => {
    if (!retried && picture.local_url && url) {
      retried = true;
      image.src = url;
      return;
    }
    image.hidden = true;
    fallback.hidden = false;
  });
  const zoom = button('inline-image-button', image);
  zoom.setAttribute('aria-label', `放大图片：${caption}`);
  zoom.addEventListener('click', () => openImage(picture));
  const src = picture.local_url ?? url;
  if (src) image.src = src;
  else {
    image.hidden = true;
    fallback.hidden = false;
    zoom.disabled = true;
  }
  const label = element('figcaption', 'inline-caption');
  if (numbers.length) label.append(element('span', 'picture-range', `步骤 ${stepRange(numbers)}`));
  label.append(element('span', '', caption));
  const figure = element('figure', 'inline-picture', zoom, fallback, label);
  figure.dataset.pictureId = picture.id;
  return figure;
}

// A group covers the complete range of every screenshot it contains, even
// when screenshots overlap or the same screenshot crosses a stage boundary.
function planPictures(guide) {
  const unique = new Map();
  const byId = new Map();
  for (const picture of guide.images ?? []) {
    const key = picture.local_file ?? safeUrl(picture.url) ?? picture.local_url ?? picture.id;
    if (!unique.has(key)) unique.set(key, { picture, numbers: [], last: -1, group: null });
    byId.set(picture.id, unique.get(key));
  }
  const refs = guide.steps.map((step, index) => {
    const items = [...new Set((step.image_ids ?? []).map(id => byId.get(id)).filter(Boolean))];
    for (const item of items) {
      item.numbers.push(step.number);
      item.last = index;
    }
    return items;
  });
  const groups = [];
  for (let start = 0; start < guide.steps.length;) {
    let end = start;
    const items = new Set();
    for (let index = start; index <= end; index++) {
      for (const item of refs[index]) {
        items.add(item);
        end = Math.max(end, item.last);
      }
    }
    // Keep consecutive text-only steps in a stage together.
    if (!items.size) {
      while (end + 1 < guide.steps.length && !refs[end + 1].length &&
        guide.steps[end + 1].stage === guide.steps[start].stage) end++;
    }
    const group = { steps: guide.steps.slice(start, end + 1), pictures: [...items] };
    for (const item of items) item.group = group;
    groups.push(group);
    start = end + 1;
  }
  const before = [], after = [];
  const ordered = [...unique.values()];
  const first = ordered.findIndex(item => item.group);
  const last = ordered.findLastIndex(item => item.group);
  for (const [index, item] of ordered.entries()) {
    if (item.group) continue;
    if (first === -1 || index < first) before.push(item);
    else if (index > last) after.push(item);
    else {
      const next = ordered.slice(index + 1).find(candidate => candidate.group);
      next.group.pictures.push(item);
    }
  }
  // Preserve the source's order for multiple screenshots in the same group.
  const order = new Map(ordered.map((item, index) => [item, index]));
  for (const group of groups) group.pictures.sort((a, b) => order.get(a) - order.get(b));
  return { groups, before, after };
}

function renderGuide() {
  reader.setAttribute('aria-busy', 'false');
  if (!active) {
    reader.replaceChildren(element('p', 'reader-message', '暂无攻略。点击右上角导入 JSON。'));
    return;
  }
  const { collection, guide } = active;
  const heading = element('h1', '', guide.title);
  const sourceUrl = safeUrl(guide.source_url);
  const author = typeof guide.source_author === 'string' ? guide.source_author : '';
  const date = typeof guide.published_date === 'string' ? guide.published_date : '';
  const attribution = element('div', 'attribution');
  if (author) attribution.append(element('span', '', author));
  if (date) attribution.append(element('span', '', date));
  if (sourceUrl) attribution.append(externalLink('查看原文 ↗', sourceUrl));
  const titleBlock = element('div', 'title-block', element('p', 'breadcrumb', collection.collection), heading, attribution);
  if (guide.review_status === 'ocr-draft') {
    titleBlock.append(element('p', 'review-notice', '文字为截图识别整理稿，坐标、数字及专有名词请以配图原文为准。'));
  }

  const picturePlan = planPictures(guide);
  const stageLinks = element('nav', 'stage-links');
  stageLinks.setAttribute('aria-label', '阶段跳转');
  const stepGroups = [];
  let currentStage = null;
  for (const group of picturePlan.groups) {
    const text = element('div', 'group-text');
    const block = element('div', `step-group${group.pictures.length ? ' with-pictures' : ''}`, text);
    let list;
    for (const step of group.steps) {
      const name = step.stage?.trim() || '攻略步骤';
      if (currentStage !== name) {
        currentStage = name;
        const stageHeading = element('h3', 'stage-heading', name);
        stageHeading.tabIndex = -1;
        stageHeading.id = `stage-${stageLinks.children.length + 1}`;
        const jump = button('stage-jump', name);
        jump.addEventListener('click', () => {
          stageHeading.scrollIntoView({ block: 'start' });
          stageHeading.focus({ preventScroll: true });
        });
        stageLinks.append(jump);
        text.append(stageHeading);
        list = null;
      }
      if (!list) {
        list = element('ol', 'steps');
        text.append(list);
      }
      const number = element('span', 'step-number', String(step.number).padStart(2, '0'));
      const instruction = element('span', 'step-instruction', step.instruction);
      const stepItem = element('li', 'step', element('div', 'step-label', number, instruction));
      const notes = step.notes?.length ? textList(step.notes, 'step-notes') : null;
      if (notes) stepItem.append(element('div', 'step-extra', notes));
      list.append(stepItem);
    }
    if (group.pictures.length) block.append(element('div', 'group-pictures',
      ...group.pictures.map(item => inlinePicture(item.picture, item.numbers)),
    ));
    stepGroups.push(block);
  }

  const article = element('article', 'guide',
    element('header', 'guide-header', titleBlock),
  );
  if (guide.preparation?.length || picturePlan.before.length) {
    const prep = element('section', 'preparation', element('h2', 'section-heading', '准备事项'));
    const prepBody = element('div', `preparation-body${guide.preparation?.length && picturePlan.before.length ? ' with-pictures' : ''}`);
    if (guide.preparation?.length) prepBody.append(element('ol', 'preparation-list',
      ...guide.preparation.map(preparationItem),
    ));
    if (picturePlan.before.length) prepBody.append(element('div', 'group-pictures',
      ...picturePlan.before.map(item => inlinePicture(item.picture)),
    ));
    prep.append(prepBody);
    article.append(prep);
  }
  if (guide.notes?.length) {
    const details = element('details', 'guide-notes',
      element('summary', '', '注意事项'),
      textList(guide.notes, 'general-notes'),
    );
    article.append(details);
  }
  article.append(
    element('section', 'guide-steps', element('h2', 'section-heading', '攻略步骤'), stageLinks, ...stepGroups),
  );
  if (picturePlan.after.length) {
    article.append(element('section', 'guide-summary',
      element('h2', 'section-heading', '任务小结与奖励'),
      element('div', 'summary-pictures', ...picturePlan.after.map(item => inlinePicture(item.picture))),
    ));
  }

  reader.replaceChildren(article);
  reader.scrollTop = 0;
  document.title = `${guide.title} · 梦幻西游攻略`;
}

search.addEventListener('input', renderCatalog);
directoryToggle.addEventListener('click', () => {
  setDirectory(!directoryOpen);
  if (directoryOpen) search.focus();
});
compactLayout.addEventListener('change', () => setDirectory(false));
setDirectory(false);

fullImage.addEventListener('error', () => {
  fullImage.hidden = true;
  imageError.hidden = false;
});
dialog.addEventListener('click', event => {
  if (event.target === dialog) dialog.close();
});

importButton.addEventListener('click', () => importFile.click());
importFile.addEventListener('change', async () => {
  const [file] = importFile.files;
  if (!file) return;
  importButton.disabled = true;
  try {
    const result = await requestJson('/api/import', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: file,
    });
    const current = active;
    collections = result.collections;
    active = (current && findGuide(current.collection.collection, current.guide.id)) ?? activeFromUrl();
    renderCatalog();
    renderGuide();
    const total = collections.find(item => item.collection === result.collection).guides.length;
    showStatus(`已导入「${result.collection}」：新增 ${result.added} 篇，更新 ${result.updated} 篇，共 ${total} 篇。`);
  } catch (error) {
    showStatus(`导入失败：${error.message}`, true);
  } finally {
    importButton.disabled = false;
    importFile.value = '';
  }
});

try {
  const result = await requestJson('/api/catalog');
  collections = result.collections;
  active = activeFromUrl();
  renderCatalog();
  renderGuide();
} catch (error) {
  reader.setAttribute('aria-busy', 'false');
  reader.replaceChildren(element('p', 'reader-message', `读取攻略失败：${error.message}`));
}
