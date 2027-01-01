import { createStepMatcher } from './guide-progress.mjs';
import { bindAppearance } from './appearance.mjs';
import { bindWindowMotion } from './window-motion.mjs';

const reader = document.querySelector('#reader');
const catalog = document.querySelector('#catalog');
const count = document.querySelector('#catalog-count');
const search = document.querySelector('#search');
const clearSearch = document.querySelector('#clear-guide-search');
const directory = document.querySelector('#directory');
const directoryToggle = document.querySelector('#toggle-directory');
const directoryDismiss = document.querySelector('#directory-dismiss');
const compactLayout = matchMedia('(max-width: 760px)');
const importButton = document.querySelector('#import-button');
const importFile = document.querySelector('#import-file');
const status = document.querySelector('#status');
const dialog = document.querySelector('#image-dialog');
const fullImage = document.querySelector('#full-image');
const imageError = document.querySelector('#image-error');
const imageCaption = document.querySelector('#image-caption');
const originalImage = document.querySelector('#original-image');
const watchParams = new URLSearchParams(location.search);
const watchMode = Boolean(window.mhxyDesktop && watchParams.get('watch') === '1');

if (!watchMode) {
  bindAppearance();
  if (window.mhxyDesktop?.motion) bindWindowMotion(window.mhxyDesktop.motion);
}

let collections = [];
let active = null;
let statusTimer;

const desktopTools = document.querySelector('#desktop-tools');
async function openActiveGuideWatch() {
  if (!active) return showStatus('请先选择一篇攻略。', true);
  try {
    const result = await window.mhxyDesktop.openGuideWatch(active.collection.collection, active.guide.id);
    if (result.error) showStatus(result.error, true);
  } catch (error) {
    showStatus('无法打开攻略监听小窗。', true);
    console.error(error);
  }
}

if (window.mhxyDesktop && !watchMode) {
  const summary = desktopTools.querySelector('summary');
  const closeToolsMenu = () => {
    desktopTools.open = false;
    summary.focus();
  };
  desktopTools.hidden = false;
  document.querySelector('#open-guide-watch').addEventListener('click', () => {
    closeToolsMenu();
    void openActiveGuideWatch();
  });
  for (const button of desktopTools.querySelectorAll('[data-desktop-tool]')) {
    button.addEventListener('click', async () => {
      closeToolsMenu();
      try {
        const result = await window.mhxyDesktop.openTool(button.dataset.desktopTool);
        if (result.error) {
          showStatus(`无法打开「${button.textContent}」：${result.error}`, true);
        } else {
          showStatus(`已启动「${button.textContent}」。`);
        }
      } catch (error) {
        console.error(error);
        showStatus(`无法打开「${button.textContent}」：桌面工具服务无响应。`, true);
      }
    });
  }
  desktopTools.addEventListener('keydown', event => {
    if (event.key === 'Escape' && desktopTools.open) {
      closeToolsMenu();
    }
  });
  document.addEventListener('click', event => {
    if (!desktopTools.contains(event.target)) desktopTools.open = false;
  });
}
let directoryOpen = false;
const expandedCollections = new Set();
const collectionOrderKey = 'mhxy-guide.collection-order';
const lastGuideKey = 'mhxy-guide.last-selection';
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
  const linked = findGuide(params.get('collection'), params.get('guide'));
  if (linked) return linked;
  try {
    const saved = JSON.parse(localStorage.getItem(lastGuideKey));
    const recent = saved && findGuide(saved.collection, saved.guide);
    if (recent) return recent;
  } catch {
    // The first guide is available when browser storage is unavailable.
  }
  return collections.length ? { collection: collections[0], guide: collections[0].guides[0] } : null;
}

function setActive(collection, guide) {
  active = { collection, guide };
  expandedCollections.add(collection.collection);
  try {
    localStorage.setItem(lastGuideKey, JSON.stringify({ collection: collection.collection, guide: guide.id }));
  } catch {
    // The selected URL continues to work without browser storage.
  }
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
  const overlay = compactLayout.matches && open;
  directory.hidden = compactLayout.matches && !overlay;
  directoryDismiss.hidden = !overlay;
  reader.inert = overlay;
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
  const query = search.value.trim().normalize('NFKC').toLocaleLowerCase();
  const terms = query.split(/\s+/u).filter(Boolean);
  const normalized = value => value.normalize('NFKC').toLocaleLowerCase();
  clearSearch.hidden = search.value.length === 0;
  let matchCount = 0;
  const positions = new Map(collectionOrder.map((name, index) => [name, index]));
  const ordered = collections.toSorted((left, right) =>
    (positions.get(left.collection) ?? collectionOrder.length) -
    (positions.get(right.collection) ?? collectionOrder.length),
  );
  const sections = [];
  for (const collection of ordered) {
    const matches = collection.guides.filter(guide => {
      const name = normalized(`${collection.collection} ${guide.title}`);
      return terms.every(term => name.includes(term));
    });
    if (!matches.length) continue;
    matchCount += matches.length;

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
  count.textContent = query ? `${matchCount} 篇匹配` : `${collections.length} 个大项`;
  if (sections.length) {
    catalog.replaceChildren(...sections);
  } else if (query) {
    const reset = button('toolbar-button', '清空搜索');
    reset.addEventListener('click', resetGuideSearch);
    catalog.replaceChildren(element('div', 'directory-message',
      element('p', '', `未找到「${search.value.trim()}」`), reset));
  } else {
    catalog.replaceChildren(element('p', 'directory-message', '暂无攻略'));
  }
}

function resetGuideSearch() {
  search.value = '';
  renderCatalog();
  search.focus();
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

let updateReadingStage;
let stageUpdateFrame = 0;

function scrollToHeading(heading) {
  heading.scrollIntoView({ block: 'start' });
  heading.focus({ preventScroll: true });
}

function renderGuide() {
  updateReadingStage = null;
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

  const picturePlan = planPictures(guide);
  const stepGroups = [];
  const stages = [];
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
        stages.push({ name, heading: stageHeading, start: step.number });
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

  const stepsHeading = element('h2', 'section-heading', '攻略步骤');
  stepsHeading.tabIndex = -1;
  const readSteps = button('toolbar-button', '查看步骤');
  readSteps.addEventListener('click', () => scrollToHeading(stepsHeading));
  const actions = element('div', 'guide-actions');
  if (window.mhxyDesktop) {
    const follow = button('import-button', '监听本篇');
    follow.addEventListener('click', () => void openActiveGuideWatch());
    actions.append(follow);
  }
  actions.append(readSteps);
  const header = element('header', 'guide-header', titleBlock, actions);
  if (guide.review_status === 'ocr-draft') {
    header.append(element('p', 'review-notice', '文字为截图识别整理稿，坐标、数字及专有名词请以配图原文为准。'));
  }
  const article = element('article', 'guide', header);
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
  const stageSelect = element('select', 'stage-select');
  stageSelect.setAttribute('aria-label', '跳到攻略阶段');
  for (const [index, stage] of stages.entries()) {
    const option = element('option', '', `${stage.name} · 第 ${stage.start} 步`);
    option.value = String(index);
    stageSelect.append(option);
  }
  stageSelect.addEventListener('change', () => {
    // Keep focus in the select so keyboard users can continue choosing another stage.
    stages[stageSelect.selectedIndex].heading.scrollIntoView({ block: 'start' });
  });
  const back = button('toolbar-button reader-top', '回顶部');
  back.addEventListener('click', () => {
    reader.scrollTop = 0;
    heading.focus({ preventScroll: true });
  });
  heading.tabIndex = -1;
  const stageBar = element('div', 'stage-bar', element('div', 'stage-picker',
    element('span', 'stage-picker-label', '阶段'), stageSelect), back);
  article.append(element('section', 'guide-steps', stepsHeading, stageBar, ...stepGroups));
  if (picturePlan.after.length) {
    article.append(element('section', 'guide-summary',
      element('h2', 'section-heading', '任务小结与奖励'),
      element('div', 'summary-pictures', ...picturePlan.after.map(item => inlinePicture(item.picture))),
    ));
  }

  reader.replaceChildren(article);
  reader.scrollTop = 0;
  updateReadingStage = () => {
    const boundary = Math.max(reader.getBoundingClientRect().top, stageBar.getBoundingClientRect().bottom) + 16;
    let current = 0;
    for (const [index, stage] of stages.entries()) {
      if (stage.heading.getBoundingClientRect().top > boundary) break;
      current = index;
    }
    if (stageSelect.selectedIndex !== current && document.activeElement !== stageSelect)
      stageSelect.selectedIndex = current;
  };
  document.title = `${guide.title} · 梦幻西游攻略`;
}

function renderGuideWatch({ guide }) {
  const matchStep = createStepMatcher(guide);
  const { groups } = planPictures(guide);
  let selected = guide.steps[0].number;
  let groupOnScreen = null;
  let pending = null;
  let listening = false;

  const range = element('p', 'watch-range');
  const hint = element('p', 'watch-hint');
  hint.setAttribute('role', 'status');
  const listen = button('watch-listen', '开启监听');
  listen.title = '开启监听（F8）';
  listen.setAttribute('aria-pressed', 'false');
  const previous = button('watch-nav', '上一步');
  const next = button('watch-nav', '下一步');
  const pin = button('watch-window-control', '置顶');
  pin.setAttribute('aria-pressed', 'true');
  pin.addEventListener('click', () => {
    const pinned = pin.getAttribute('aria-pressed') !== 'true';
    pin.setAttribute('aria-pressed', String(pinned));
    window.mhxyDesktop.guideWatchWindow(pinned ? 'pin' : 'unpin');
  });
  const minimize = button('watch-window-control', '—');
  minimize.setAttribute('aria-label', '最小化攻略浮窗');
  minimize.addEventListener('click', () => window.mhxyDesktop.guideWatchWindow('minimize'));
  const close = button('watch-window-control', '×');
  close.setAttribute('aria-label', '关闭攻略浮窗');
  close.addEventListener('click', () => window.mhxyDesktop.guideWatchWindow('close'));
  const groupContent = element('div', 'watch-content');
  const currentStep = element('div', 'watch-current-step');
  const pictures = element('div', 'group-pictures');
  groupContent.append(currentStep, pictures);
  reader.replaceChildren(
    element('header', 'watch-header',
      element('div', 'watch-titlebar', element('h1', '', guide.title), listen, pin, minimize, close),
      element('div', 'watch-toolbar', range, element('div', 'watch-actions', previous, next)),
    ),
    groupContent,
    hint,
  );
  reader.setAttribute('aria-busy', 'false');
  document.title = `${guide.title} · 攻略监听`;

  function showStep(number) {
    const group = groups.find(candidate => candidate.steps.some(step => step.number === number));
    if (!group) return;
    const hasChanged = selected !== number || !currentStep.firstElementChild;
    selected = number;
    if (group !== groupOnScreen) {
      groupOnScreen = group;
      pictures.replaceChildren(...group.pictures.map(item => inlinePicture(item.picture, item.numbers)));
      pictures.hidden = group.pictures.length === 0;
    }
    if (hasChanged) {
      const step = group.steps.find(item => item.number === selected);
      const instruction = element('p', 'watch-instruction', step.instruction);
      instruction.dataset.watchStep = step.number;
      instruction.setAttribute('aria-current', 'step');
      currentStep.replaceChildren(instruction);
      if (step.notes?.length) currentStep.append(textList(step.notes, 'watch-notes'));
      currentStep.scrollTop = 0;
    }
    const text = `第 ${selected} 步 · 图文 ${stepRange(group.steps.map(step => step.number))}`;
    if (range.textContent !== text) range.textContent = text;
    const index = guide.steps.findIndex(step => step.number === selected);
    previous.disabled = index === 0;
    next.disabled = index === guide.steps.length - 1;
  }

  function setListeningState(enabled) {
    listening = enabled;
    pending = null;
    listen.textContent = enabled ? '暂停监听' : '开启监听';
    listen.title = `${listen.textContent}（F8）`;
    listen.setAttribute('aria-pressed', String(enabled));
  }

  function showWatchStatus(state, detail = '') {
    const label = { paused: '监听已暂停', waiting: '等待游戏窗口', active: '监听中', error: '监听异常' }[state];
    const message = detail ? `${label} · ${detail}` : label;
    if (hint.textContent !== message) hint.textContent = message;
    hint.dataset.monitorState = state;
    hint.title = message;
  }

  async function setListening(enabled, manual = false) {
    setListeningState(enabled);
    showWatchStatus(enabled ? 'waiting' : 'paused', manual ? '手动切换步骤' : '');
    listen.disabled = true;
    previous.disabled = next.disabled = true;
    try {
      const result = await window.mhxyDesktop.setGuideWatching(enabled);
      if (result.error) {
        setListeningState(false);
        showWatchStatus('error', result.error);
      }
    } catch (error) {
      setListeningState(false);
      showWatchStatus('error', '攻略监听服务无响应。');
      console.error(error);
    } finally {
      listen.disabled = false;
      showStep(selected);
    }
  }

  function move(offset) {
    const index = guide.steps.findIndex(step => step.number === selected);
    const target = guide.steps[index + offset];
    if (!target) return;
    if (listening) void setListening(false, true);
    else showWatchStatus('paused', '手动切换步骤');
    showStep(target.number);
  }

  listen.addEventListener('click', () => void setListening(!listening));
  previous.addEventListener('click', () => move(-1));
  next.addEventListener('click', () => move(1));
  document.addEventListener('keydown', event => {
    if (event.key !== 'F8' || event.repeat || event.altKey || event.ctrlKey || event.shiftKey ||
        event.metaKey || dialog.open || listen.disabled) return;
    event.preventDefault();
    void setListening(!listening);
  });
  window.mhxyDesktop.onGuideTracker(observation => {
    if (!listening) return;
    if (observation.kind === 'error') {
      setListeningState(false);
      showWatchStatus('error', observation.text);
    } else if (observation.kind === 'status' || observation.kind === 'issue') {
      pending = null;
      showWatchStatus(observation.kind === 'issue' ? 'error' : 'waiting',
        observation.text === '未找到游戏窗口' ? '' : observation.text);
    } else {
      const step = matchStep(observation.text);
      if (step == null) {
        pending = null;
        showWatchStatus('active', '暂未确认步骤，保留当前图文');
      } else if (pending?.step === step && pending.role === observation.role) {
        if (step !== selected) showStep(step);
        showWatchStatus('active', '已确认当前步骤');
      } else {
        pending = { step, role: observation.role };
        showWatchStatus('active', `正在确认第 ${step} 步`);
      }
    }
  });
  showWatchStatus('paused');
  showStep(selected);
}

if (watchMode) document.body.classList.add('guide-watch');

search.addEventListener('input', renderCatalog);
clearSearch.addEventListener('click', resetGuideSearch);
search.addEventListener('keydown', event => {
  if (event.isComposing || event.keyCode === 229) return;
  if (event.key === 'Enter' && search.value.trim()) {
    const match = catalog.querySelector('.guide-item');
    if (match) { event.preventDefault(); match.click(); }
  } else if (event.key === 'Escape' && search.value) {
    event.preventDefault();
    event.stopPropagation();
    resetGuideSearch();
  }
});

function closeDirectory() {
  setDirectory(false);
  if (compactLayout.matches) directoryToggle.focus();
}

directoryToggle.addEventListener('click', () => {
  if (directoryOpen) closeDirectory();
  else {
    setDirectory(true);
    search.focus();
  }
});
directoryDismiss.addEventListener('click', closeDirectory);
document.addEventListener('keydown', event => {
  if (watchMode || event.isComposing || event.defaultPrevented || dialog.open) return;
  if (event.key === 'Escape' && directoryOpen && compactLayout.matches) {
    event.preventDefault();
    closeDirectory();
  } else if ((event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === 'k') {
    event.preventDefault();
    if (compactLayout.matches) setDirectory(true);
    search.focus();
    search.select();
  }
});
reader.addEventListener('scroll', () => {
  if (!updateReadingStage || stageUpdateFrame) return;
  stageUpdateFrame = requestAnimationFrame(() => {
    stageUpdateFrame = 0;
    updateReadingStage?.();
  });
}, { passive: true });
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
  if (watchMode) {
    const selectedGuide = findGuide(watchParams.get('collection'), watchParams.get('guide'));
    if (!selectedGuide) throw new Error('找不到选中的攻略。');
    renderGuideWatch(selectedGuide);
  } else {
    active = activeFromUrl();
    if (active) expandedCollections.add(active.collection.collection);
    renderCatalog();
    renderGuide();
  }
} catch (error) {
  reader.setAttribute('aria-busy', 'false');
  reader.replaceChildren(element('p', 'reader-message', `读取攻略失败：${error.message}`));
}
