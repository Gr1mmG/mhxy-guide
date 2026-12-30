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
const progressKey = 'mhxy-guide:progress:v1';

let collections = [];
let active = null;
let statusTimer;
let directoryOpen = false;
const collapsedCollections = new Set();
const savedProgress = loadProgress();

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

function loadProgress() {
  try {
    const entries = JSON.parse(localStorage.getItem(progressKey) ?? '[]');
    return new Map(entries.map(([key, steps]) => [key, new Set(steps)]));
  } catch {
    return new Map();
  }
}

function saveProgress() {
  try {
    localStorage.setItem(progressKey, JSON.stringify(
      [...savedProgress].map(([key, steps]) => [key, [...steps]]),
    ));
  } catch {
    showStatus('浏览器无法保存进度，本次勾选仍可使用。', true);
  }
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
  directoryToggle.hidden = !compactLayout.matches;
  directoryToggle.setAttribute('aria-expanded', String(!directory.hidden));
}

function renderCatalog() {
  const query = search.value.trim().toLocaleLowerCase();
  count.textContent = `${collections.length} 个大项`;
  const sections = [];
  for (const collection of collections) {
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
    list.hidden = !query && collapsedCollections.has(collection.collection);
    toggle.setAttribute('aria-controls', list.id);
    toggle.setAttribute('aria-expanded', String(!list.hidden));
    toggle.addEventListener('click', () => {
      list.hidden = !list.hidden;
      toggle.setAttribute('aria-expanded', String(!list.hidden));
      if (list.hidden) collapsedCollections.add(collection.collection);
      else collapsedCollections.delete(collection.collection);
    });
    sections.push(element('section', 'collection', toggle, list));
  }
  catalog.replaceChildren(...(sections.length ? sections : [
    element('p', 'directory-message', query ? '没有找到匹配的攻略。' : '暂无攻略'),
  ]));
}

function openImage(picture) {
  const url = safeUrl(picture.url);
  if (!url) return;
  const caption = picture.caption || '攻略配图';
  imageCaption.textContent = caption;
  fullImage.alt = caption;
  imageError.hidden = true;
  fullImage.hidden = false;
  fullImage.src = picture.local_url ?? url;
  originalImage.href = url;
  dialog.showModal();
  dialog.querySelector('.image-dialog-body').scrollTop = 0;
}

function pictureButton(picture, large = false) {
  const caption = picture.caption || '攻略配图';
  const item = button(large ? 'gallery-picture' : 'step-picture');
  if (large) {
    const thumbnail = element('span', 'thumbnail', '查看配图');
    const image = element('img', '');
    image.loading = 'lazy';
    image.alt = '';
    image.referrerPolicy = 'no-referrer';
    image.addEventListener('error', () => { image.hidden = true; });
    image.src = picture.local_url ?? safeUrl(picture.url);
    thumbnail.append(image);
    item.append(thumbnail);
  } else {
    const mark = element('span', 'picture-icon');
    mark.setAttribute('aria-hidden', 'true');
    item.append(mark);
  }
  item.append(element('span', 'picture-label', caption), element('span', 'picture-arrow', '↗'));
  item.addEventListener('click', () => openImage(picture));
  return item;
}

function groupStages(steps) {
  const stages = [];
  for (const step of steps) {
    const name = step.stage?.trim() || '攻略步骤';
    if (stages.at(-1)?.name !== name) stages.push({ name, steps: [] });
    stages.at(-1).steps.push(step);
  }
  return stages;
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

  const guideKey = JSON.stringify([collection.collection, guide.id]);
  const completed = savedProgress.get(guideKey) ?? new Set();
  const progressLabel = element('span', 'progress-value');
  const progressBar = element('progress', 'progress-bar');
  progressBar.max = guide.steps.length;
  progressBar.setAttribute('aria-label', '攻略进度');
  const reset = button('text-button', '重置');
  const progressCard = element('div', 'progress-card',
    element('div', 'progress-heading', element('span', '', '攻略进度'), reset),
    progressLabel, progressBar,
  );
  const updateProgress = () => {
    const done = guide.steps.filter(step => completed.has(step.number)).length;
    progressLabel.textContent = `${done} / ${guide.steps.length} 步`;
    progressBar.value = done;
    reset.disabled = done === 0;
  };
  reset.addEventListener('click', () => {
    completed.clear();
    savedProgress.delete(guideKey);
    saveProgress();
    for (const checkbox of reader.querySelectorAll('.step-check')) checkbox.checked = false;
    updateProgress();
  });

  const pictures = new Map((guide.images ?? []).map(picture => [picture.id, picture]));
  const stages = groupStages(guide.steps);
  const stageLinks = element('nav', 'stage-links');
  stageLinks.setAttribute('aria-label', '阶段跳转');
  const stageSections = [];
  for (const [index, stage] of stages.entries()) {
    const stageId = `stage-${index + 1}`;
    const jump = button('stage-jump', stage.name);
    stageLinks.append(jump);
    const stageHeading = element('h3', 'stage-heading', stage.name);
    stageHeading.tabIndex = -1;
    const stageSection = element('section', 'stage', stageHeading);
    stageSection.id = stageId;
    jump.addEventListener('click', () => {
      stageSection.scrollIntoView({ block: 'start' });
      stageHeading.focus({ preventScroll: true });
    });
    const list = element('ol', 'steps');
    for (const step of stage.steps) {
      const checkbox = element('input', 'step-check');
      checkbox.type = 'checkbox';
      checkbox.checked = completed.has(step.number);
      checkbox.addEventListener('change', () => {
        if (checkbox.checked) completed.add(step.number);
        else completed.delete(step.number);
        if (completed.size) savedProgress.set(guideKey, completed);
        else savedProgress.delete(guideKey);
        saveProgress();
        updateProgress();
      });
      const number = element('span', 'step-number', String(step.number).padStart(2, '0'));
      const instruction = element('span', 'step-instruction', step.instruction);
      const stepItem = element('li', 'step', element('label', 'step-label', checkbox, number, instruction));
      const notes = step.notes?.length ? textList(step.notes, 'step-notes') : null;
      const links = (step.image_ids ?? []).map(id => pictureButton(pictures.get(id)));
      if (notes || links.length) {
        const extra = element('div', 'step-extra');
        if (notes) extra.append(notes);
        if (links.length) extra.append(element('div', 'step-pictures', ...links));
        stepItem.append(extra);
      }
      list.append(stepItem);
    }
    stageSection.append(list);
    stageSections.push(stageSection);
  }

  const article = element('article', 'guide',
    element('header', 'guide-header', titleBlock, progressCard),
  );
  if (guide.preparation?.length) {
    article.append(element('section', 'preparation',
      element('h2', 'section-heading', '准备事项'),
      element('ol', 'preparation-list', ...guide.preparation.map(text => element('li', '', text))),
    ));
  }
  if (guide.notes?.length) {
    const details = element('details', 'guide-notes',
      element('summary', '', '注意事项'),
      textList(guide.notes, 'general-notes'),
    );
    article.append(details);
  }
  article.append(
    element('section', 'guide-steps', element('h2', 'section-heading', '攻略步骤'), stageLinks, ...stageSections),
  );
  if (pictures.size) {
    article.append(element('section', 'guide-gallery',
      element('h2', 'section-heading', '攻略配图'),
      element('div', 'gallery', ...[...pictures.values()].map(picture => pictureButton(picture, true))),
    ));
  }

  updateProgress();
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
